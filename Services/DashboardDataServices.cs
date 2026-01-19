using Microsoft.EntityFrameworkCore;
using Mini_Project.Models;
using Mini_Project.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Mini_Project.Services
{
    public class DashboardDataService
    {
        private readonly DB _context;

        public DashboardDataService(DB context)
        {
            _context = context;
        }

        public async Task<DashboardStatsViewModel> GetDashboardStatsAsync(DateTime fromDate, DateTime toDate)
        {
            var today = DateTime.UtcNow.Date;

            // Today's revenue
            var todayRevenue = await _context.Payment
                .Where(p => p.PaymentDate.Date == today && p.PaymentStatus == PaymentStatus.Completed)
                .SumAsync(p => (decimal?)p.AmountPaid) ?? 0;

            // Yesterday's revenue for comparison
            var yesterday = today.AddDays(-1);
            var yesterdayRevenue = await _context.Payment
                .Where(p => p.PaymentDate.Date == yesterday && p.PaymentStatus == PaymentStatus.Completed)
                .SumAsync(p => (decimal?)p.AmountPaid) ?? 0;

            // New orders today
            var newOrders = await _context.Order
                .CountAsync(o => o.OrderDate.Date == today);

            // NEW: Today's new customers (customers registered TODAY)
            var newCustomersToday = await _context.Customers
                .CountAsync(c => c.RegistrationDate.Date == today);

            // Low stock items (stock <= 10) - CHANGED FROM < 10 to <= 10
            var lowStockItems = await _context.Products
                .CountAsync(p => p.StockQuantity <= 10);

            // Calculate trends
            var revenueTrend = CalculateTrend(todayRevenue, yesterdayRevenue, "from yesterday");
            var ordersTrend = await CalculateOrdersTrendAsync(today, yesterday);
            var customersTrend = await CalculateCustomersTrendAsync();
            var stockTrend = await CalculateStockTrendAsync();

            return new DashboardStatsViewModel
            {
                TodayRevenue = todayRevenue,
                NewOrders = newOrders,
                TotalCustomers = newCustomersToday, // CHANGED: This is now TODAY'S new customers
                LowStockItems = lowStockItems,
                RevenueTrend = revenueTrend,
                OrdersTrend = ordersTrend,
                CustomersTrend = customersTrend,
                StockTrend = stockTrend
            };
        }

        public async Task<ChartDataViewModel> GetDailyRevenueDataAsync(DateTime fromDate, DateTime toDate)
        {
            var revenueData = await _context.Payment
                .Where(p => p.PaymentDate.Date >= fromDate &&
                           p.PaymentDate.Date <= toDate &&
                           p.PaymentStatus == PaymentStatus.Completed)
                .GroupBy(p => p.PaymentDate)
                .Select(g => new DailySalesData
                {
                    Date = g.Key,
                    Revenue = g.Sum(p => p.AmountPaid)
                })
                .OrderBy(g => g.Date)
                .ToListAsync();

            // Fill missing dates
            var labels = new List<string>();
            var data = new List<decimal>();

            for (var date = fromDate; date <= toDate; date = date.AddDays(1))
            {
                labels.Add(date.ToString("MMM dd"));

                var dailyRevenue = revenueData
                    .FirstOrDefault(r => r.Date.Date == date.Date)?
                    .Revenue ?? 0;

                data.Add(dailyRevenue);
            }

            return new ChartDataViewModel
            {
                Labels = labels,
                Data = data
            };
        }

        public async Task<ChartDataViewModel> GetCategorySalesDataAsync(DateTime fromDate, DateTime toDate)
        {
            var categorySales = await _context.OrderedItem
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                    .ThenInclude(p => p.Category)
                .Where(oi => oi.Order.OrderDate.Date >= fromDate &&
                            oi.Order.OrderDate.Date <= toDate)
                .GroupBy(oi => oi.Product.Category.CategoryName)
                .Select(g => new CategorySalesData
                {
                    CategoryName = g.Key,
                    SalesAmount = g.Sum(oi => oi.FinalPrice)
                })
                .OrderByDescending(g => g.SalesAmount)
                .Take(5) // Top 5 categories
                .ToListAsync();

            var totalSales = categorySales.Sum(c => c.SalesAmount);

            var labels = categorySales.Select(c => c.CategoryName).ToList();
            var data = totalSales > 0 ?
                categorySales.Select(c => (c.SalesAmount / totalSales) * 100).ToList() :
                new List<decimal>();

            return new ChartDataViewModel
            {
                Labels = labels,
                Data = data
            };
        }

        public async Task<ChartDataViewModel> GetTopProductsDataAsync(DateTime fromDate, DateTime toDate)
        {
            var topProducts = await _context.OrderedItem
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                .Where(oi => oi.Order.OrderDate.Date >= fromDate &&
                            oi.Order.OrderDate.Date <= toDate)
                .GroupBy(oi => new { oi.Product.ProductID, oi.Product.ProductName })
                .Select(g => new ProductSalesData
                {
                    ProductName = g.Key.ProductName,
                    UnitsSold = g.Sum(oi => oi.Quantity),
                    Revenue = g.Sum(oi => oi.FinalPrice)
                })
                .OrderByDescending(g => g.UnitsSold)
                .Take(10) // Top 10 products
                .ToListAsync();

            return new ChartDataViewModel
            {
                Labels = topProducts.Select(p => p.ProductName).ToList(),
                Data = topProducts.Select(p => (decimal)p.UnitsSold).ToList()
            };
        }

        public async Task<ChartDataViewModel> GetTimeOfDaySalesDataAsync(DateTime fromDate, DateTime toDate)
        {
            var timeSlots = new[]
            {
                "8AM", "9AM", "10AM", "11AM", "12PM",
                "1PM", "2PM", "3PM", "4PM", "5PM", "6PM", "7PM"
            };

            var ordersByHour = await _context.Order
                .Where(o => o.OrderDate.Date >= fromDate &&
                           o.OrderDate.Date <= toDate)
                .ToListAsync();

            var hourGroups = ordersByHour
                .GroupBy(o => o.OrderTime.Hours)
                .ToDictionary(g => g.Key, g => g.Count());

            var data = new List<decimal>();
            foreach (var timeSlot in timeSlots)
            {
                var hour = ParseHourFromTimeSlot(timeSlot);
                var orderCount = hourGroups.ContainsKey(hour) ? hourGroups[hour] : 0;
                data.Add(orderCount);
            }

            return new ChartDataViewModel
            {
                Labels = timeSlots.ToList(),
                Data = data
            };
        }

        public async Task<SummaryStatistics> GetSummaryStatisticsAsync(DateTime fromDate, DateTime toDate)
        {
            // Previous period for comparison
            var periodDays = (toDate - fromDate).Days + 1;
            var previousFromDate = fromDate.AddDays(-periodDays);
            var previousToDate = fromDate.AddDays(-1);

            // Current period data
            var currentOrders = await _context.Order
                .Where(o => o.OrderDate.Date >= fromDate && o.OrderDate.Date <= toDate)
                .Include(o => o.OrderedItems)
                .ToListAsync();

            var currentPayments = await _context.Payment
                .Where(p => p.PaymentDate.Date >= fromDate &&
                           p.PaymentDate.Date <= toDate &&
                           p.PaymentStatus == PaymentStatus.Completed)
                .ToListAsync();

            // Previous period data
            var previousPayments = await _context.Payment
                .Where(p => p.PaymentDate.Date >= previousFromDate &&
                           p.PaymentDate.Date <= previousToDate &&
                           p.PaymentStatus == PaymentStatus.Completed)
                .ToListAsync();

            var previousOrders = await _context.Order
                .Where(o => o.OrderDate.Date >= previousFromDate &&
                           o.OrderDate.Date <= previousToDate)
                .ToListAsync();

            // Calculate current period stats
            var totalRevenue = currentPayments.Sum(p => p.AmountPaid);
            var totalOrders = currentOrders.Count;
            var avgOrderValue = totalOrders > 0 ? totalRevenue / totalOrders : 0;

            // Best selling product
            var bestProduct = await GetBestSellingProductAsync(fromDate, toDate);

            // Peak sales time
            var peakTime = await GetPeakSalesTimeAsync(fromDate, toDate);

            // Calculate changes from previous period
            var previousRevenue = previousPayments.Sum(p => p.AmountPaid);
            var previousOrdersCount = previousOrders.Count;
            var previousAvgValue = previousOrdersCount > 0 ? previousRevenue / previousOrdersCount : 0;

            // FIXED: Calculate percentage changes - CAN GO OVER 100%
            double CalculatePercentageChange(decimal current, decimal previous)
            {
                if (previous == 0)
                {
                    // If previous is 0 and current is positive, it's 100% increase (or more)
                    // If both are 0, no change
                    return current > 0 ? 100 : 0;
                }

                return (double)((current - previous) / previous * 100);
            }

            var revenueChange = CalculatePercentageChange(totalRevenue, previousRevenue);
            var ordersChange = CalculatePercentageChange(totalOrders, previousOrdersCount);
            var avgChange = CalculatePercentageChange(avgOrderValue, previousAvgValue);

            // Format the changes
            string FormatPercentageChange(double percentage)
            {
                if (percentage == 0)
                {
                    // Check if it's actually 0% or no comparison
                    if (previousRevenue == 0 && totalRevenue > 0)
                        return "+100%";
                    return "0%";
                }

                string sign = percentage > 0 ? "+" : "";
                return $"{sign}{Math.Abs(percentage):F1}%";
            }

            return new SummaryStatistics
            {
                TotalRevenue = totalRevenue,
                TotalOrders = totalOrders,
                AverageOrderValue = avgOrderValue,
                BestProduct = bestProduct?.ProductName ?? "N/A",
                PeakTime = peakTime?.TimeSlot ?? "N/A",

                // Raw percentage values (can be over 100%)
                RevenueChange = revenueChange,
                OrdersChange = ordersChange,
                AvgChange = avgChange,

                // Formatted strings for display
                RevenueChangeFormatted = FormatPercentageChange(revenueChange),
                OrdersChangeFormatted = FormatPercentageChange(ordersChange),
                AvgChangeFormatted = FormatPercentageChange(avgChange),

                BestProductUnits = bestProduct?.UnitsSold ?? 0,
                PeakOrders = peakTime?.OrderCount ?? 0
            };
        }

        // Helper Methods - UPDATED VERSION
        private TrendData CalculateTrend(decimal currentValue, decimal previousValue, string label)
        {
            if (previousValue == 0)
            {
                // If no previous data, but we have current value, it's an increase
                if (currentValue > 0)
                    return new TrendData
                    {
                        Value = 100,
                        Label = label,
                        IsPositive = true,
                        IsNeutral = false
                    };

                // If both are 0, it's neutral
                return new TrendData
                {
                    Value = 0,
                    Label = label,
                    IsPositive = false,
                    IsNeutral = true
                };
            }

            var percentage = ((currentValue - previousValue) / previousValue) * 100;
            return new TrendData
            {
                Value = Math.Round(Math.Abs(percentage), 1),
                Label = label,
                IsPositive = percentage >= 0,
                IsNeutral = percentage == 0
            };
        }

        private async Task<TrendData> CalculateOrdersTrendAsync(DateTime today, DateTime yesterday)
        {
            var todayOrders = await _context.Order
                .CountAsync(o => o.OrderDate.Date == today);

            var yesterdayOrders = await _context.Order
                .CountAsync(o => o.OrderDate.Date == yesterday);

            if (yesterdayOrders == 0)
            {
                // No orders yesterday
                if (todayOrders > 0)
                    return new TrendData
                    {
                        Value = 100,
                        Label = "from yesterday",
                        IsPositive = true,
                        IsNeutral = false
                    };

                return new TrendData
                {
                    Value = 0,
                    Label = "from yesterday",
                    IsPositive = false,
                    IsNeutral = true
                };
            }

            var percentage = ((decimal)(todayOrders - yesterdayOrders) / yesterdayOrders) * 100;
            return new TrendData
            {
                Value = Math.Round(Math.Abs(percentage), 1),
                Label = "from yesterday",
                IsPositive = percentage >= 0,
                IsNeutral = percentage == 0
            };
        }

        // UPDATED: Changed to show NEW CUSTOMERS TODAY vs YESTERDAY
        private async Task<TrendData> CalculateCustomersTrendAsync()
        {
            var today = DateTime.UtcNow.Date;
            var yesterday = today.AddDays(-1);

            // Count customers registered TODAY
            var todayCustomers = await _context.Customers
                .CountAsync(c => c.RegistrationDate.Date == today);

            // Count customers registered YESTERDAY
            var yesterdayCustomers = await _context.Customers
                .CountAsync(c => c.RegistrationDate.Date == yesterday);

            if (yesterdayCustomers == 0)
            {
                // No customers yesterday
                if (todayCustomers > 0)
                    return new TrendData
                    {
                        Value = 100,
                        Label = "from yesterday",
                        IsPositive = true,
                        IsNeutral = false
                    };

                return new TrendData
                {
                    Value = 0,
                    Label = "from yesterday",
                    IsPositive = false,
                    IsNeutral = true
                };
            }

            // Calculate percentage change: ((today - yesterday) / yesterday) * 100
            var percentage = ((decimal)(todayCustomers - yesterdayCustomers) / yesterdayCustomers) * 100;

            return new TrendData
            {
                Value = Math.Round(Math.Abs(percentage), 1),
                Label = "from yesterday",
                IsPositive = percentage >= 0,
                IsNeutral = percentage == 0
            };
        }

        // UPDATED: Stock trend now shows warning when more than 5 low stock items
        private async Task<TrendData> CalculateStockTrendAsync()
        {
            // UPDATED: Changed from < 10 to <= 10 to include products with 10 stock
            var lowStockItems = await _context.Products
                .CountAsync(p => p.StockQuantity <= 10);

            string label = lowStockItems >= 5 ?
                $"⚠️ {lowStockItems} items need attention" :
                $"{lowStockItems} low stock items";

            return new TrendData
            {
                Value = lowStockItems,
                Label = label,
                IsPositive = false, // Always negative for low stock
                IsNeutral = lowStockItems == 0,
                IsWarning = lowStockItems >= 5
            };
        }

        private int ParseHourFromTimeSlot(string timeSlot)
        {
            var parts = timeSlot.ToUpper().Replace("AM", "").Replace("PM", "").Trim();
            if (int.TryParse(parts, out int hour))
            {
                if (timeSlot.Contains("PM") && hour < 12) hour += 12;
                if (timeSlot.Contains("AM") && hour == 12) hour = 0;
                return hour;
            }
            return 0;
        }

        private async Task<BestSellingProduct> GetBestSellingProductAsync(DateTime fromDate, DateTime toDate)
        {
            var bestProduct = await _context.OrderedItem
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                .Where(oi => oi.Order.OrderDate.Date >= fromDate &&
                            oi.Order.OrderDate.Date <= toDate)
                .GroupBy(oi => new { oi.Product.ProductID, oi.Product.ProductName })
                .Select(g => new BestSellingProduct
                {
                    ProductName = g.Key.ProductName,
                    UnitsSold = g.Sum(oi => oi.Quantity)
                })
                .OrderByDescending(g => g.UnitsSold)
                .FirstOrDefaultAsync();

            return bestProduct;
        }

        private async Task<PeakSalesTime> GetPeakSalesTimeAsync(DateTime fromDate, DateTime toDate)
        {
            var ordersByHour = await _context.Order
                .Where(o => o.OrderDate.Date >= fromDate &&
                           o.OrderDate.Date <= toDate)
                .GroupBy(o => o.OrderTime.Hours)
                .Select(g => new PeakSalesTime
                {
                    Hour = g.Key,
                    OrderCount = g.Count()
                })
                .OrderByDescending(g => g.OrderCount)
                .FirstOrDefaultAsync();

            if (ordersByHour == null) return null;

            // Convert hour to time slot format
            var hour = ordersByHour.Hour;
            var period = hour >= 12 ? "PM" : "AM";
            var displayHour = hour > 12 ? hour - 12 : hour;
            if (displayHour == 0) displayHour = 12;

            ordersByHour.TimeSlot = $"{displayHour}:00 {period}";
            return ordersByHour;
        }

        // Method to get export data
        public async Task<ExportDataViewModel> GetExportDataAsync(DateTime fromDate, DateTime toDate)
        {
            var dailySales = await GetDailySalesForExportAsync(fromDate, toDate);
            var categorySales = await GetCategorySalesForExportAsync(fromDate, toDate);
            var topProducts = await GetTopProductsForExportAsync(fromDate, toDate);
            var timeSlotSales = await GetTimeSlotSalesForExportAsync(fromDate, toDate);
            var summary = await GetSummaryStatisticsAsync(fromDate, toDate);

            var summaryRows = new List<SummaryRow>
            {
                new SummaryRow {
                    Metric = "Total Revenue",
                    Value = $"RM {summary.TotalRevenue:F2}",
                    Change = summary.RevenueChangeFormatted
                },
                new SummaryRow {
                    Metric = "Total Orders",
                    Value = summary.TotalOrders.ToString(),
                    Change = summary.OrdersChangeFormatted
                },
                new SummaryRow {
                    Metric = "Average Order Value",
                    Value = $"RM {summary.AverageOrderValue:F2}",
                    Change = summary.AvgChangeFormatted
                },
                new SummaryRow {
                    Metric = "Best Selling Product",
                    Value = summary.BestProduct,
                    Change = $"{summary.BestProductUnits} units"
                },
                new SummaryRow {
                    Metric = "Peak Sales Time",
                    Value = summary.PeakTime,
                    Change = $"{summary.PeakOrders} orders"
                }
            };

            return new ExportDataViewModel
            {
                ReportTitle = "The Mystery Leaf - Sales Report",
                GeneratedDate = DateTime.UtcNow,
                PeriodFrom = fromDate,
                PeriodTo = toDate,
                SummaryRows = summaryRows,
                DailySales = dailySales,
                CategorySales = categorySales,
                TopProducts = topProducts,
                TimeSlotSales = timeSlotSales
            };
        }

        private async Task<List<DailySalesData>> GetDailySalesForExportAsync(DateTime fromDate, DateTime toDate)
        {
            return await _context.Payment
                .Where(p => p.PaymentDate.Date >= fromDate &&
                           p.PaymentDate.Date <= toDate &&
                           p.PaymentStatus == PaymentStatus.Completed)
                .GroupBy(p => p.PaymentDate)
                .Select(g => new DailySalesData
                {
                    Date = g.Key,
                    Revenue = g.Sum(p => p.AmountPaid),
                    OrderCount = g.Select(p => p.OrderID).Distinct().Count()
                })
                .OrderBy(g => g.Date)
                .ToListAsync();
        }

        private async Task<List<CategorySalesData>> GetCategorySalesForExportAsync(DateTime fromDate, DateTime toDate)
        {
            return await _context.OrderedItem
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                    .ThenInclude(p => p.Category)
                .Where(oi => oi.Order.OrderDate.Date >= fromDate &&
                            oi.Order.OrderDate.Date <= toDate)
                .GroupBy(oi => oi.Product.Category.CategoryName)
                .Select(g => new CategorySalesData
                {
                    CategoryName = g.Key,
                    SalesAmount = g.Sum(oi => oi.FinalPrice)
                })
                .OrderByDescending(g => g.SalesAmount)
                .ToListAsync();
        }

        private async Task<List<ProductSalesData>> GetTopProductsForExportAsync(DateTime fromDate, DateTime toDate)
        {
            return await _context.OrderedItem
                .Include(oi => oi.Order)
                .Include(oi => oi.Product)
                .Where(oi => oi.Order.OrderDate.Date >= fromDate &&
                            oi.Order.OrderDate.Date <= toDate)
                .GroupBy(oi => new { oi.Product.ProductID, oi.Product.ProductName })
                .Select(g => new ProductSalesData
                {
                    ProductName = g.Key.ProductName,
                    UnitsSold = g.Sum(oi => oi.Quantity),
                    Revenue = g.Sum(oi => oi.FinalPrice)
                })
                .OrderByDescending(g => g.UnitsSold)
                .Take(10)
                .ToListAsync();
        }

        private async Task<List<TimeSlotSalesData>> GetTimeSlotSalesForExportAsync(DateTime fromDate, DateTime toDate)
        {
            var timeSlots = new[]
            {
                "8AM", "9AM", "10AM", "11AM", "12PM",
                "1PM", "2PM", "3PM", "4PM", "5PM", "6PM", "7PM"
            };

            var orders = await _context.Order
                .Where(o => o.OrderDate.Date >= fromDate &&
                           o.OrderDate.Date <= toDate)
                .ToListAsync();

            var payments = await _context.Payment
                .Where(p => p.PaymentDate.Date >= fromDate &&
                           p.PaymentDate.Date <= toDate &&
                           p.PaymentStatus == PaymentStatus.Completed)
                .ToListAsync();

            var result = new List<TimeSlotSalesData>();

            foreach (var timeSlot in timeSlots)
            {
                var hour = ParseHourFromTimeSlot(timeSlot);
                var orderCount = orders.Count(o => o.OrderTime.Hours == hour);
                var revenue = payments
                    .Where(p => p.PaymentTime.Hours == hour)
                    .Sum(p => p.AmountPaid);

                result.Add(new TimeSlotSalesData
                {
                    TimeSlot = timeSlot,
                    OrderCount = orderCount,
                    Revenue = revenue
                });
            }

            return result;
        }
    }
}