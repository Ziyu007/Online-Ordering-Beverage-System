using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Mini_Project.Models
{
    public class AccountManagementViewModel
    {
        public List<object> Accounts { get; set; } = new List<object>();
        public string Search { get; set; } = "";
        public string SelectedStatus { get; set; } = "All";
        public string ViewType { get; set; } = "card";
        public string SelectedAccountType { get; set; } = "staff"; // "staff" or "customer"
        public List<string> Statuses { get; set; } = new List<string>();
        public List<string> AccountTypes { get; set; } = new List<string>();
        public string SelectedPermission { get; set; } = "all";
        public List<string> Permissions { get; set; } = new List<string>();

        // Pagination properties
        public int TotalCount { get; set; }
        public int CurrentPage { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalPages { get; set; }

        // ADD THESE PROPERTIES FOR TOTAL COUNTS
        public int TotalStaffCount { get; set; }
        public int ActiveStaffCount { get; set; }
        public int InactiveStaffCount { get; set; }
        public int TotalCustomerCount { get; set; }
    }

    public class CreateStaffViewModel
    {
        [Required(ErrorMessage = "Name is required")]
        [StringLength(100, ErrorMessage = "Name cannot exceed 100 characters")]
        public string Name { get; set; }

        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email address")]
        [StringLength(100, ErrorMessage = "Email cannot exceed 100 characters")]
        public string Email { get; set; }

        [Required(ErrorMessage = "Phone number is required")]
        [StringLength(12, ErrorMessage = "Phone number cannot exceed 12 characters")]
        [Phone(ErrorMessage = "Invalid phone number")]
        public string Phone { get; set; }

        [Required(ErrorMessage = "Password is required")]
        [StringLength(255, MinimumLength = 6, ErrorMessage = "Password must be at least 6 characters")]
        public string Password { get; set; }

        [Required(ErrorMessage = "Please confirm your password")]
        [Compare("Password", ErrorMessage = "Passwords do not match")]
        public string ConfirmPassword { get; set; }

        // Permissions field - can be empty for default permissions
        [Display(Name = "Additional Permissions")]
        public string? Permissions { get; set; } = "";

        public StaffStatus StaffStatus { get; set; } = StaffStatus.Active;

        [Display(Name = "Registration Date")]
        [DataType(DataType.Date)]
        public DateTime RegistrationDate { get; set; } = DateTime.Now.Date;
    }
}