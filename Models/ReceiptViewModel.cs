using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace TheMysteryLeaf.Models
{
    public class ReceiptViewModel
    {
        public string OrderNumber { get; set; }
        public DateTime OrderDate { get; set; }
        public string CustomerName { get; set; }
        public string CashierName { get; set; }
        public List<ReceiptItem> Items { get; set; }
        public decimal Subtotal { get; set; }
        public decimal ServiceTax { get; set; }
        public decimal Discount { get; set; }
        public decimal Total { get; set; }
        public string PaymentMethod { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal Change { get; set; }
        public string StoreAddress { get; set; }
        public string StorePhone { get; set; }
        public string StoreWebsite { get; set; }

        public ReceiptViewModel()
        {
            Items = new List<ReceiptItem>();
            StoreAddress = "123 Victorian Street, Kuala Lumpur";
            StorePhone = "+60 3-1234 5678";
            StoreWebsite = "mysteryleaf.com";
        }

        public string FormattedOrderDate => OrderDate.ToString("dd MMM yyyy, hh:mm tt");
        public decimal TaxRate => 0.06m; // 6% Service Tax
    }

    public class ReceiptItem
    {
        public string ItemName { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal TotalPrice => Quantity * UnitPrice;

        public string FormattedUnitPrice => $"RM{UnitPrice:F2}";
        public string FormattedTotalPrice => $"RM{TotalPrice:F2}";
    }
}