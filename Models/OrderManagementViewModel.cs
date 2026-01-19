using System;
using System.Collections.Generic;

namespace Mini_Project.Models
{
    public class UpdateStatusRequest
    {
        public string OrderId { get; set; }
        public string NewStatus { get; set; } // Changed to string
    }

    public class OrderManagementViewModel
    {
        public List<Order> Orders { get; set; }
        public OrderStatistics Statistics { get; set; }
    }

    public class OrderStatistics
    {
        public int TotalOrders { get; set; }
        public int PendingOrders { get; set; }
        public int PreparingOrders { get; set; }
        public int ReadyOrders { get; set; }
        public int CompletedToday { get; set; }
        public int CompletedOrders { get; set; }
        public int CancelledOrders { get; set; }
        public decimal TotalRevenueToday { get; set; }
    }
}