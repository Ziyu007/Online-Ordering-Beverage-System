using System;
using System.Collections.Generic;

namespace Mini_Project.ViewModels
{
    // Request model for sales report
    public class SalesReportRequest
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
    }

    // Dashboard statistics cards view model
    public class DashboardStatsViewModel
    {
        public decimal TodayRevenue { get; set; }
        public int NewOrders { get; set; }
        public int TotalCustomers { get; set; }
        public int LowStockItems { get; set; }
        public TrendData RevenueTrend { get; set; }
        public TrendData OrdersTrend { get; set; }
        public TrendData CustomersTrend { get; set; }
        public TrendData StockTrend { get; set; }
    }

    // Trend data for statistics cards
    public class TrendData
    {
        public decimal Value { get; set; }
        public string Label { get; set; }
        public bool IsPositive { get; set; }
        public bool IsNeutral { get; set; } // NEW: For no change/neutral state
        public bool IsWarning { get; set; } // NEW: For warning state (>5 low stock)
    }

    // Chart data for all visualization charts
    public class ChartDataViewModel
    {
        public List<string> Labels { get; set; }
        public List<decimal> Data { get; set; }
    }

    // Summary statistics for the table
    public class SummaryStatistics
    {
        public decimal TotalRevenue { get; set; }
        public int TotalOrders { get; set; }
        public decimal AverageOrderValue { get; set; }
        public string BestProduct { get; set; }
        public string PeakTime { get; set; }

        // Change percentages as numbers
        public double RevenueChange { get; set; }
        public double OrdersChange { get; set; }
        public double AvgChange { get; set; }

        // Formatted strings for display
        public string RevenueChangeFormatted { get; set; }
        public string OrdersChangeFormatted { get; set; }
        public string AvgChangeFormatted { get; set; }

        public int BestProductUnits { get; set; }
        public int PeakOrders { get; set; }

        // Constructor to initialize properties
        public SummaryStatistics()
        {
            RevenueChangeFormatted = "N/A";
            OrdersChangeFormatted = "N/A";
            AvgChangeFormatted = "N/A";
        }
    }

    // Complete sales report response
    public class SalesReportResponse
    {
        public DashboardStatsViewModel Stats { get; set; }
        public ChartDataViewModel DailyRevenue { get; set; }
        public ChartDataViewModel CategorySales { get; set; }
        public ChartDataViewModel TopProducts { get; set; }
        public ChartDataViewModel TimeOfDaySales { get; set; }
        public SummaryStatistics Summary { get; set; } // FIXED: Changed to SummaryStatistics
    }

    // Helper classes for internal calculations
    public class BestSellingProduct
    {
        public string ProductName { get; set; }
        public int UnitsSold { get; set; }
    }

    public class PeakSalesTime
    {
        public int Hour { get; set; }
        public int OrderCount { get; set; }
        public string TimeSlot { get; set; }
    }

    // Additional view models for other dashboard-related features
    public class DailySalesData
    {
        public DateTime Date { get; set; }
        public decimal Revenue { get; set; }
        public int OrderCount { get; set; }
    }

    public class CategorySalesData
    {
        public string CategoryName { get; set; }
        public decimal SalesAmount { get; set; }
        public decimal Percentage { get; set; }
    }

    public class ProductSalesData
    {
        public string ProductName { get; set; }
        public int UnitsSold { get; set; }
        public decimal Revenue { get; set; }
    }

    public class TimeSlotSalesData
    {
        public string TimeSlot { get; set; }
        public int OrderCount { get; set; }
        public decimal Revenue { get; set; }
    }

    // Export data model for Excel export
    public class ExportDataViewModel
    {
        public string ReportTitle { get; set; }
        public DateTime GeneratedDate { get; set; }
        public DateTime PeriodFrom { get; set; }
        public DateTime PeriodTo { get; set; }
        public List<SummaryRow> SummaryRows { get; set; }
        public List<DailySalesData> DailySales { get; set; }
        public List<CategorySalesData> CategorySales { get; set; }
        public List<ProductSalesData> TopProducts { get; set; }
        public List<TimeSlotSalesData> TimeSlotSales { get; set; }
    }

    public class SummaryRow
    {
        public string Metric { get; set; }
        public string Value { get; set; }
        public string Change { get; set; }
    }

    public class DateRequest
    {
        public DateTime Date { get; set; }
    }
}