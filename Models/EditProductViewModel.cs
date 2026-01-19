using Microsoft.AspNetCore.Http;
using Mini_Project.Models;
using System.ComponentModel.DataAnnotations;

namespace Mini_Project.ViewModels
{
    public class EditProductViewModel
    {
        [Required]
        public string ProductID { get; set; }

        [Required(ErrorMessage = "Product Name is required")]
        [StringLength(100, ErrorMessage = "Product Name cannot exceed 100 characters")]
        public string ProductName { get; set; }

        [Required(ErrorMessage = "Category is required")]
        public string CategoryID { get; set; }

        [Required(ErrorMessage = "Price is required")]
        [Range(0.01, 10000, ErrorMessage = "Price must be between RM 0.01 and RM 10,000")]
        public decimal Price { get; set; }

        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters")]
        public string Description { get; set; }

        [Required(ErrorMessage = "Recipe is required")]
        [StringLength(500, ErrorMessage = "Recipe cannot exceed 500 characters")]
        public string Recipe { get; set; }

        [Required(ErrorMessage = "Stock is required")]
        [Range(0, 10000, ErrorMessage = "Stock must be between 0 and 10,000")]
        public int StockQuantity { get; set; }

        public ProductBadge Badge { get; set; }
        public string Image { get; set; }
        public IFormFile ImageFile { get; set; }

        // Added CategoryName for display purposes
        public string CategoryName { get; set; }
    }
}