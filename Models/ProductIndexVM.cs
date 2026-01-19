using System.Collections.Generic;
using Mini_Project.Models;

namespace Mini_Project.ViewModels
{
    public class ProductIndexVM
    {
        public string SearchTerm { get; set; } = "";
        public string CategoryId { get; set; } = "all";
        public string StatusFilter { get; set; } = "all";
        public string StockFilter { get; set; } = "all";
        public string ViewMode { get; set; } = "list";
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalCount { get; set; }
        public List<Product> Items { get; set; } = new List<Product>();
    }
}