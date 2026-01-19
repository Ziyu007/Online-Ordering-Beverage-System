using Mini_Project.Models;
using System.ComponentModel.DataAnnotations;

namespace Mini_Project.ViewModels
{
    public class ProductCreateViewModel
    {
        // Product Name
        [Required(ErrorMessage = "Product Name is required")]
        [StringLength(100, ErrorMessage = "Product Name cannot exceed 100 characters")]
        [Display(Name = "Product Name")]
        public string ProductName { get; set; }

        // Category
        [Required(ErrorMessage = "Category is required")]
        [Display(Name = "Category")]
        public string CategoryID { get; set; }

        // Price
        [Required(ErrorMessage = "Price is required")]
        [Range(0.01, 10000, ErrorMessage = "Price must be between RM 0.01 and RM 10,000")]
        [Display(Name = "Price (RM)")]
        public decimal Price { get; set; }

        // Description
        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters")]
        [Display(Name = "Description")]
        public string Description { get; set; }

        // Recipe
        [Required(ErrorMessage = "Recipe is required")]
        [Display(Name = "Recipe Instructions")]
        public string Recipe { get; set; }

        // Stock
        [Required(ErrorMessage = "Stock Quantity is required")]
        [Range(0, 10000, ErrorMessage = "Stock must be between 0 and 10,000")]
        [Display(Name = "Initial Stock")]
        public int StockQuantity { get; set; }

        // Badge
        [Display(Name = "Product Badge")]
        public ProductBadge Badge { get; set; } = ProductBadge.New;

        // Image File - Make optional for now
        [Display(Name = "Product Image")]
        public IFormFile ImageFile { get; set; }
    }
}