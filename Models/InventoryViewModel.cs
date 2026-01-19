using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Mini_Project.Models;

namespace Mini_Project.ViewModels
{
    // ========== INVENTORY PAGE ==========
    public class InventoryIndexVM
    {
        // Filters
        public string SearchTerm { get; set; }
        public string CategoryId { get; set; }
        public string StockFilter { get; set; }

        // Paging
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 30;
        public int TotalCount { get; set; }

        // Stats
        public int TotalProducts { get; set; }
        public int LowStockCount { get; set; }
        public int OutOfStockCount { get; set; }
        public int HealthyStockCount { get; set; }

        // Data
        public List<InventoryProductVM> Items { get; set; } = new();
    }

    // Simple product view for inventory table
    public class InventoryProductVM
    {
        public string ProductID { get; set; }
        public string ProductName { get; set; }
        public string Description { get; set; }
        public string CategoryName { get; set; }
        public int StockQuantity { get; set; }
    }

    // ========== VIEWMODEL FOR LISTING TRANSACTIONS ==========
    public class TransactionListVM
    {
        // For display only
        public string TransactionID { get; set; }
        public string ProductID { get; set; }
        public string ProductName { get; set; }
        public string AdminName { get; set; }
        public DateTime TransactionDate { get; set; }
        public TimeSpan TransactionTime { get; set; }
        public TransactionType Type { get; set; }
        public int Quantity { get; set; }
        public string TransactionName { get; set; }
        public string Description { get; set; }

        // For filtering
        public string SearchTerm { get; set; }
        public TransactionType? TypeFilter { get; set; }
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }

        // Paging
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 30;
        public int TotalCount { get; set; }

        // List of transactions
        public List<TransactionListVM> Items { get; set; } = new();
    }

    // ========== VIEWMODEL FOR CREATING STOCK ADJUSTMENTS ==========
    public class CreateStockAdjustmentVM
    {
        [Required(ErrorMessage = "Please add at least one item")]
        public List<TransactionItemVM> Items { get; set; } = new();
    }

    // ========== VIEWMODEL FOR SINGLE TRANSACTION ITEM ==========
    // ========== VIEWMODEL FOR SINGLE TRANSACTION ITEM ==========
    public class TransactionItemVM
    {
        [Required(ErrorMessage = "Product is required")]
        public string ProductID { get; set; }

        // Read-only from database - NO VALIDATION NEEDED
        public string? ProductName { get; set; }

        // Read-only from database - NO VALIDATION NEEDED
        public int CurrentStock { get; set; }

        [Required(ErrorMessage = "Quantity is required")]
        [Range(1, 9999, ErrorMessage = "Quantity must be between 1 and 9999")]
        public int QuantityChange { get; set; }

        [Required(ErrorMessage = "Type is required")]
        public TransactionType Type { get; set; }

        [Required(ErrorMessage = "Transaction name is required")]
        [StringLength(200, ErrorMessage = "Transaction name is too long")]
        public string TransactionName { get; set; }

        [StringLength(500, ErrorMessage = "Description is too long")]
        public string? Description { get; set; }
    }

    // ========== PRODUCT STATS (simple) ==========
    public class ProductStatsVM
    {
        public int TotalProducts { get; set; }
        public int AvailableProducts { get; set; }
        public int OutOfStockProducts { get; set; }
        public int LowStockProducts { get; set; }
    }

    // ========== INVENTORY STATS (for partial view) ==========
    public class InventoryStatsVM
    {
        public int TotalAdjustments { get; set; }
        public int IncomingCount { get; set; }
        public int OutgoingCount { get; set; }
        public int TodayCount { get; set; }
    }
}