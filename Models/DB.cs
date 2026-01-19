using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Mini_Project.Models
{
    public class DB : DbContext
    {
        public DB(DbContextOptions<DB> options) : base(options) { }

        public DbSet<UserBase> Users { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<Staff> Staffs { get; set; }
        public DbSet<Administrator> Administrators { get; set; }
        public DbSet<Order> Order { get; set; }
        public DbSet<Payment> Payment { get; set; }
        public DbSet<OrderedItem> OrderedItem { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<Category> Category { get; set; }
        public DbSet<InventoryTransaction> InventoryTransactions { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure TPH inheritance for UserBase - Role serves as the discriminator
            modelBuilder.Entity<UserBase>()
                .HasDiscriminator<string>(u => u.Role)
                .HasValue<Customer>("Customer")
                .HasValue<Staff>("Staff")
                .HasValue<Administrator>("Administrator");

            // Configure string IDs
            modelBuilder.Entity<UserBase>(e => e.Property(u => u.UserID).HasMaxLength(10));
            modelBuilder.Entity<Order>(e => e.Property(o => o.OrderID).HasMaxLength(10));
            modelBuilder.Entity<Payment>(e => e.Property(p => p.PaymentID).HasMaxLength(10));
            modelBuilder.Entity<Product>(e => e.Property(p => p.ProductID).HasMaxLength(10));
            modelBuilder.Entity<Category>(e => e.Property(c => c.CategoryID).HasMaxLength(10));
            modelBuilder.Entity<InventoryTransaction>(e => e.Property(it => it.TransactionID).HasMaxLength(10));

            // Configure table names
            modelBuilder.Entity<UserBase>().ToTable("Users");
            modelBuilder.Entity<Order>().ToTable("Order");
            modelBuilder.Entity<Payment>().ToTable("Payment");
            modelBuilder.Entity<OrderedItem>().ToTable("OrderedItem");
            modelBuilder.Entity<Product>().ToTable("Products");
            modelBuilder.Entity<Category>().ToTable("Category");
            modelBuilder.Entity<InventoryTransaction>().ToTable("InventoryTransactions");

            // UserBase configurations (common fields for all users)
            modelBuilder.Entity<UserBase>().Property(u => u.UserID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<UserBase>().Property(u => u.Name).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<UserBase>().Property(u => u.Email).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<UserBase>().Property(u => u.Phone).HasMaxLength(12).IsRequired();
            modelBuilder.Entity<UserBase>().Property(u => u.Password).HasMaxLength(255).IsRequired();
            modelBuilder.Entity<UserBase>().Property(u => u.Profile).HasMaxLength(255).IsRequired(false);
            modelBuilder.Entity<UserBase>().Property(u => u.Role).HasMaxLength(20).IsRequired();

            // ADDED: UserBase RegistrationDate configuration
            modelBuilder.Entity<UserBase>().Property(u => u.RegistrationDate)
                .HasColumnType("date") // YYYY-MM-DD format
                .IsRequired();

            // Staff specific configuration - StaffStatus 
            modelBuilder.Entity<Staff>().Property(s => s.StaffStatus)
                .HasConversion<string>()
                .HasMaxLength(20)
                .IsRequired();

            // ADDED: Staff Permissions configuration
            modelBuilder.Entity<Staff>().Property(s => s.Permissions)
                .HasMaxLength(500)
                .IsRequired(false)
                .HasDefaultValue(""); // Empty by default

            // Order configurations with date formatting
            modelBuilder.Entity<Order>().Property(o => o.OrderID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<Order>().Property(o => o.CustomerID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<Order>().Property(o => o.StaffID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<Order>().Property(o => o.OrderDate)
                .HasColumnType("date") // YYYY-MM-DD format
                .IsRequired();
            modelBuilder.Entity<Order>().Property(o => o.OrderTime).IsRequired();
            modelBuilder.Entity<Order>().Property(o => o.TotalAmount).HasColumnType("decimal(10,2)").IsRequired();
            modelBuilder.Entity<Order>().Property(o => o.Remarks).HasMaxLength(255).IsRequired(false);

            // ADDED: PickUpTime configuration for Order
            modelBuilder.Entity<Order>().Property(o => o.PickUpTime)
                .HasMaxLength(50)
                .IsRequired()
                .HasDefaultValue("ASAP");

            // Payment configurations with date formatting
            modelBuilder.Entity<Payment>().Property(p => p.PaymentID).HasMaxLength(10).IsRequired();

            // CHANGED: OrderID is now nullable in Payment
            modelBuilder.Entity<Payment>().Property(p => p.OrderID).HasMaxLength(10).IsRequired(false);

            modelBuilder.Entity<Payment>().Property(p => p.PaymentDate)
                .HasColumnType("date") //  YYYY-MM-DD format
                .IsRequired();
            modelBuilder.Entity<Payment>().Property(p => p.PaymentTime).IsRequired();
            modelBuilder.Entity<Payment>().Property(p => p.AmountPaid).HasColumnType("decimal(10,2)").IsRequired();

            // OrderedItem configurations
            // CHANGED: OrderItemID is now the primary key instead of composite key
            // REMOVED: .HasDefaultValue("") from OrderItemID
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.OrderItemID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.OrderID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.ProductID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.Quantity).IsRequired();
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.UnitPrice).HasColumnType("decimal(10,2)").IsRequired();
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.FinalPrice).HasColumnType("decimal(10,2)").IsRequired();

            // ADDED: GroupID configuration for OrderedItem
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.GroupID)
                .HasMaxLength(50)
                .IsRequired(false); // Make it optional

            // Product configurations
            modelBuilder.Entity<Product>().Property(p => p.ProductID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<Product>().Property(p => p.CategoryID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<Product>().Property(p => p.ProductName).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<Product>().Property(p => p.Price).HasColumnType("decimal(10,2)").IsRequired();
            modelBuilder.Entity<Product>().Property(p => p.StockQuantity).IsRequired();
            modelBuilder.Entity<Product>().Property(p => p.Description).HasMaxLength(255).IsRequired(false);
            modelBuilder.Entity<Product>().Property(p => p.Image).HasMaxLength(255).IsRequired();

            // ADDED: Product Recipe configuration
            modelBuilder.Entity<Product>().Property(p => p.Recipe).IsRequired(false);

            // Category configurations
            modelBuilder.Entity<Category>().Property(c => c.CategoryID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<Category>().Property(c => c.CategoryName).HasMaxLength(100).IsRequired();

            // InventoryTransaction configurations  
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.TransactionID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.ProductID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.AdminID).HasMaxLength(10).IsRequired();
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.TransactionDate)
                .HasColumnType("date") // YYYY-MM-DD format
                .IsRequired();
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.TransactionTime).IsRequired();
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.Quantity).IsRequired();

            // ADDED: Name and Description for InventoryTransaction
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.Name)
                .HasMaxLength(200)
                .IsRequired();

            modelBuilder.Entity<InventoryTransaction>().Property(it => it.Description)
                .HasMaxLength(500)
                .IsRequired(false);

            // Unique constraints
            modelBuilder.Entity<UserBase>().HasIndex(u => u.Email).IsUnique();

            // Relationships
            modelBuilder.Entity<Order>()
                .HasOne(o => o.Customer)
                .WithMany(c => c.Orders)
                .HasForeignKey(o => o.CustomerID)
                .HasPrincipalKey(c => c.UserID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Order>()
                .HasOne(o => o.Staff)
                .WithMany(s => s.Orders)
                .HasForeignKey(o => o.StaffID)
                .HasPrincipalKey(s => s.UserID)
                .OnDelete(DeleteBehavior.Restrict);

            // CHANGED: Payment to Order relationship now allows null OrderID
            modelBuilder.Entity<Payment>()
                .HasOne(p => p.Order)
                .WithMany(o => o.Payments)
                .HasForeignKey(p => p.OrderID)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull); // Changed from Cascade to SetNull

            modelBuilder.Entity<OrderedItem>()
                .HasOne(oi => oi.Order)
                .WithMany(o => o.OrderedItems)
                .HasForeignKey(oi => oi.OrderID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<OrderedItem>()
                .HasOne(oi => oi.Product)
                .WithMany(p => p.OrderedItems)
                .HasForeignKey(oi => oi.ProductID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Product>()
                .HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<InventoryTransaction>()
                .HasOne(it => it.Product)
                .WithMany(p => p.InventoryTransactions)
                .HasForeignKey(it => it.ProductID)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<InventoryTransaction>()
                .HasOne(it => it.Administrator)
                .WithMany(a => a.InventoryTransactions)
                .HasForeignKey(it => it.AdminID)
                .HasPrincipalKey(a => a.UserID)
                .OnDelete(DeleteBehavior.Restrict);

            // Enum converters
            var orderStatusConverter = new ValueConverter<OrderStatus, string>(
                v => ConvertOrderStatusToString(v),
                s => ConvertStringToOrderStatus(s));
            modelBuilder.Entity<Order>().Property(o => o.OrderStatus).HasConversion(orderStatusConverter).HasMaxLength(30).IsRequired();

            var paymentStatusConverter = new ValueConverter<PaymentStatus, string>(
                v => ConvertPaymentStatusToString(v),
                s => ConvertStringToPaymentStatus(s));
            modelBuilder.Entity<Payment>().Property(p => p.PaymentStatus).HasConversion(paymentStatusConverter).HasMaxLength(20).IsRequired();

            var transactionTypeConverter = new ValueConverter<TransactionType, string>(
                v => ConvertTransactionTypeToString(v),
                s => ConvertStringToTransactionType(s));
            modelBuilder.Entity<InventoryTransaction>().Property(it => it.Type).HasConversion(transactionTypeConverter).HasMaxLength(10).IsRequired();

            var productStatusConverter = new ValueConverter<ProductStatus, string>(
                v => ConvertProductStatusToString(v),
                s => ConvertStringToProductStatus(s));
            modelBuilder.Entity<Product>().Property(p => p.ProductStatus).HasConversion(productStatusConverter).HasMaxLength(30).IsRequired();

            var sugarLevelConverter = new ValueConverter<SugarLevel, string>(
                v => ConvertSugarLevelToString(v),
                s => ConvertStringToSugarLevel(s));
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.SugarLevel).HasConversion(sugarLevelConverter).HasMaxLength(5).IsRequired();

            var iceLevelConverter = new ValueConverter<IceLevel, string>(
                v => ConvertIceLevelToString(v),
                s => ConvertStringToIceLevel(s));
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.IceLevel).HasConversion(iceLevelConverter).HasMaxLength(20).IsRequired();

            var sizeConverter = new ValueConverter<Size, string>(
               v => ConvertSizeToString(v),
               s => ConvertStringToSize(s));
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.Size).HasConversion(sizeConverter).HasMaxLength(10).IsRequired();

            var temperatureConverter = new ValueConverter<Temperature, string>(
               v => ConvertTemperatureToString(v),
               s => ConvertStringToTemperature(s));
            modelBuilder.Entity<OrderedItem>().Property(oi => oi.Temperature).HasConversion(temperatureConverter).HasMaxLength(10).IsRequired();

            var badgeConverter = new ValueConverter<ProductBadge, string>(
               v => ConvertBadgeToString(v),
               s => ConvertStringToBadge(s));
            modelBuilder.Entity<Product>().Property(p => p.Badge).HasConversion(badgeConverter).HasMaxLength(20).IsRequired();
        }

        public override int SaveChanges()
        {
            GenerateFormattedIdsAsync().GetAwaiter().GetResult();
            return base.SaveChanges();
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return SaveChangesAsync(true, cancellationToken);
        }

        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            await GenerateFormattedIdsAsync();
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private async Task GenerateFormattedIdsAsync()
        {
            var addedEntries = ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList();

            foreach (var entry in addedEntries)
            {
                if (entry.Entity is Customer customer)
                {
                    if (string.IsNullOrWhiteSpace(customer.UserID))
                        customer.UserID = await GetNextIdAsync<Customer>("UserID", "CUS");
                    customer.Role = "Customer";
                    // ADDED: Set RegistrationDate for new customers
                    if (customer.RegistrationDate == default)
                        customer.RegistrationDate = DateTime.UtcNow.Date;
                }
                else if (entry.Entity is Staff staff)
                {
                    if (string.IsNullOrWhiteSpace(staff.UserID))
                        staff.UserID = await GetNextIdAsync<Staff>("UserID", "STF");
                    staff.Role = "Staff";
                    if (staff.StaffStatus == 0) // default enum value
                        staff.StaffStatus = StaffStatus.Active;
                    // ADDED: Set RegistrationDate for new staff
                    if (staff.RegistrationDate == default)
                        staff.RegistrationDate = DateTime.UtcNow.Date;
                    // Permissions remain empty by default
                }
                else if (entry.Entity is Administrator admin)
                {
                    if (string.IsNullOrWhiteSpace(admin.UserID))
                        admin.UserID = await GetNextIdAsync<Administrator>("UserID", "ADM");
                    admin.Role = "Administrator";
                    // ADDED: Set RegistrationDate for new administrators
                    if (admin.RegistrationDate == default)
                        admin.RegistrationDate = DateTime.UtcNow.Date;
                }
                else if (entry.Entity is Order o)
                {
                    if (string.IsNullOrWhiteSpace(o.OrderID))
                        o.OrderID = await GetNextIdAsync<Order>("OrderID", "ORD");
                    if (o.OrderDate == default) o.OrderDate = DateTime.UtcNow.Date;
                    if (o.OrderTime == default) o.OrderTime = DateTime.UtcNow.TimeOfDay;
                    // ADDED: Set default PickUpTime to "ASAP" if not provided
                    if (string.IsNullOrWhiteSpace(o.PickUpTime))
                        o.PickUpTime = "ASAP";
                }
                else if (entry.Entity is Payment p)
                {
                    if (string.IsNullOrWhiteSpace(p.PaymentID))
                        p.PaymentID = await GetNextIdAsync<Payment>("PaymentID", "PYM");
                    if (p.PaymentDate == default) p.PaymentDate = DateTime.UtcNow.Date;
                    if (p.PaymentTime == default) p.PaymentTime = DateTime.UtcNow.TimeOfDay;
                }
                else if (entry.Entity is OrderedItem oi)
                {
                    // ADDED: Generate OrderItemID for new OrderedItem
                    if (string.IsNullOrWhiteSpace(oi.OrderItemID))
                        oi.OrderItemID = await GetNextIdAsync<OrderedItem>("OrderItemID", "ODI");
                }
                else if (entry.Entity is Product pr)
                {
                    if (string.IsNullOrWhiteSpace(pr.ProductID))
                        pr.ProductID = await GetNextIdAsync<Product>("ProductID", "PRD");
                }
                else if (entry.Entity is Category ct)
                {
                    if (string.IsNullOrWhiteSpace(ct.CategoryID))
                        ct.CategoryID = await GetNextIdAsync<Category>("CategoryID", "CTG");
                }
                else if (entry.Entity is InventoryTransaction it)
                {
                    if (string.IsNullOrWhiteSpace(it.TransactionID))
                        it.TransactionID = await GetNextIdAsync<InventoryTransaction>("TransactionID", "TST");
                    if (it.TransactionDate == default) it.TransactionDate = DateTime.UtcNow.Date;
                    if (it.TransactionTime == default) it.TransactionTime = DateTime.UtcNow.TimeOfDay;
                }
            }
        }

        private async Task<string> GetNextIdAsync<TEntity>(string pkName, string prefix) where TEntity : class
        {
            try
            {
                var set = Set<TEntity>();
                var maxId = await set
                    .Select(e => EF.Property<string>(e, pkName))
                    .Where(id => id != null && id.StartsWith(prefix))
                    .OrderByDescending(id => id)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(maxId) && maxId.Length > prefix.Length)
                {
                    var numberPart = maxId.Substring(prefix.Length);
                    if (int.TryParse(numberPart, out var current))
                    {
                        nextNumber = current + 1;
                    }
                }

                return prefix + nextNumber.ToString("D7");
            }
            catch
            {
                return prefix + 1.ToString("D7");
            }
        }

        // Enum conversion methods
        private static string ConvertOrderStatusToString(OrderStatus status)
        {
            return status switch
            {
                OrderStatus.Pending => "Pending",
                OrderStatus.Preparing => "Preparing",
                OrderStatus.ReadyForPickup => "Ready for Pick-up",
                OrderStatus.Completed => "Completed",
                OrderStatus.Cancelled => "Cancelled",
                _ => "Pending"
            };
        }

        private static OrderStatus ConvertStringToOrderStatus(string status)
        {
            return status switch
            {
                "Pending" => OrderStatus.Pending,
                "Preparing" => OrderStatus.Preparing,
                "Ready for Pick-up" => OrderStatus.ReadyForPickup,
                "Completed" => OrderStatus.Completed,
                "Cancelled" => OrderStatus.Cancelled,
                _ => OrderStatus.Pending
            };
        }

        private static string ConvertPaymentStatusToString(PaymentStatus status)
        {
            return status switch
            {
                PaymentStatus.Completed => "Completed",
                PaymentStatus.Failed => "Failed",
                _ => "Failed"
            };
        }

        private static PaymentStatus ConvertStringToPaymentStatus(string status)
        {
            return status switch
            {
                "Completed" => PaymentStatus.Completed,
                "Failed" => PaymentStatus.Failed,
                _ => PaymentStatus.Failed
            };
        }

        private static string ConvertTransactionTypeToString(TransactionType type)
        {
            return type switch
            {
                TransactionType.Incoming => "In",
                TransactionType.Outgoing => "Out",
                _ => "In"
            };
        }

        private static TransactionType ConvertStringToTransactionType(string type)
        {
            return type switch
            {
                "In" => TransactionType.Incoming,
                "Out" => TransactionType.Outgoing,
                _ => TransactionType.Incoming
            };
        }

        private static string ConvertProductStatusToString(ProductStatus status)
        {
            return status switch
            {
                ProductStatus.Available => "Available",
                ProductStatus.OutOfStock => "Out of Stock",
                _ => "Available"
            };
        }

        private static ProductStatus ConvertStringToProductStatus(string status)
        {
            return status switch
            {
                "Available" => ProductStatus.Available,
                "Out of Stock" => ProductStatus.OutOfStock,
                _ => ProductStatus.Available
            };
        }

        private static string ConvertStaffStatusToString(StaffStatus status)
        {
            return status switch
            {
                StaffStatus.Active => "Active",
                StaffStatus.Inactive => "Inactive",
                _ => "Active"
            };
        }

        private static StaffStatus ConvertStringToStaffStatus(string status)
        {
            return status switch
            {
                "Active" => StaffStatus.Active,
                "Inactive" => StaffStatus.Inactive,
                _ => StaffStatus.Active
            };
        }

        private static string ConvertSugarLevelToString(SugarLevel level)
        {
            return level switch
            {
                SugarLevel.L0 => "0",
                SugarLevel.L30 => "30",
                SugarLevel.L50 => "50",
                SugarLevel.L70 => "70",
                SugarLevel.L100 => "100",
                _ => "100"
            };
        }

        private static SugarLevel ConvertStringToSugarLevel(string level)
        {
            return level switch
            {
                "0" => SugarLevel.L0,
                "30" => SugarLevel.L30,
                "50" => SugarLevel.L50,
                "70" => SugarLevel.L70,
                "100" => SugarLevel.L100,
                _ => SugarLevel.L100
            };
        }

        private static string ConvertIceLevelToString(IceLevel level)
        {
            return level switch
            {
                IceLevel.NoIce => "No Ice",
                IceLevel.LessIce => "Less Ice",
                IceLevel.HalfIce => "Half Ice",
                IceLevel.Normal => "Normal",
                _ => "Normal"
            };
        }

        private static IceLevel ConvertStringToIceLevel(string level)
        {
            return level switch
            {
                "No Ice" => IceLevel.NoIce,
                "Less Ice" => IceLevel.LessIce,
                "Half Ice" => IceLevel.HalfIce,
                "Normal" => IceLevel.Normal,
                _ => IceLevel.Normal
            };
        }

        private static string ConvertSizeToString(Size size)
        {
            return size switch
            {
                Size.Regular => "Regular",
                Size.Large => "Large",
                _ => "Regular"
            };
        }

        private static Size ConvertStringToSize(string size)
        {
            return size switch
            {
                "Regular" => Size.Regular,
                "Large" => Size.Large,
                _ => Size.Regular
            };
        }

        private static string ConvertTemperatureToString(Temperature temperature)
        {
            return temperature switch
            {
                Temperature.Hot => "Hot",
                Temperature.Cold => "Cold",
                _ => "Cold"
            };
        }

        private static Temperature ConvertStringToTemperature(string temperature)
        {
            return temperature switch
            {
                "Hot" => Temperature.Hot,
                "Cold" => Temperature.Cold,
                _ => Temperature.Cold
            };
        }

        private static string ConvertBadgeToString(ProductBadge badge)
        {
            return badge switch
            {
                ProductBadge.BestSeller => "Best Seller",
                ProductBadge.New => "New",
                ProductBadge.Limited => "Limited",
                ProductBadge.Seasonal => "Seasonal",
                ProductBadge.LowCaffeine => "Low Caffeine",
                ProductBadge.MediumCaffeine => "Medium Caffeine",
                ProductBadge.HighCaffeine => "High Caffeine",
                _ => "New"
            };
        }

        private static ProductBadge ConvertStringToBadge(string badge)
        {
            return badge switch
            {
                "Best Seller" => ProductBadge.BestSeller,
                "New" => ProductBadge.New,
                "Limited" => ProductBadge.Limited,
                "Seasonal" => ProductBadge.Seasonal,
                "Low Caffeine" => ProductBadge.LowCaffeine,
                "Medium Caffeine" => ProductBadge.MediumCaffeine,
                "High Caffeine" => ProductBadge.HighCaffeine,
                _ => ProductBadge.New
            };
        }
    }

    #region Enums
    public enum OrderStatus
    {
        Pending,
        Preparing,
        ReadyForPickup,
        Completed,
        Cancelled
    }

    public enum PaymentStatus
    {
        Completed,
        Failed
    }

    public enum TransactionType
    {
        Incoming,
        Outgoing
    }

    public enum ProductStatus
    {
        Available,
        OutOfStock
    }

    public enum ProductBadge
    {
        BestSeller,
        New,
        Limited,
        Seasonal,
        LowCaffeine,
        MediumCaffeine,
        HighCaffeine
    }

    public enum StaffStatus
    {
        Active,
        Inactive
    }

    public enum SugarLevel
    {
        L0,
        L30,
        L50,
        L70,
        L100
    }

    public enum IceLevel
    {
        NoIce,
        LessIce,
        HalfIce,
        Normal
    }

    public enum Size
    {
        Regular,
        Large
    }

    public enum Temperature
    {
        Hot,
        Cold
    }

    // ADDED: Permission enum
    public enum Permission
    {
        ProductManagement,    // Can add/edit/delete products
        InventoryManagement   // Can manage inventory stock
    }
    #endregion

    #region Entities
    public class UserBase
    {
        [Key, MaxLength(10)]
        public string UserID { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; }

        [Required, MaxLength(100)]
        public string Email { get; set; }

        [Required, MaxLength(12)]
        public string Phone { get; set; }

        [Required, MaxLength(255)]
        public string Password { get; set; }

        [MaxLength(255)]
        public string Profile { get; set; }

        [Required, MaxLength(20)]
        public string Role { get; set; }

        // ADDED: Registration Date for all users
        [Required]
        public DateTime RegistrationDate { get; set; } = DateTime.UtcNow.Date;
    }

    public class Customer : UserBase
    {
        public List<Order> Orders { get; set; } = new();
    }

    public class Staff : UserBase
    {
        // CHANGED: StaffStatus is now required and cannot be null
        [Required]
        public StaffStatus StaffStatus { get; set; } = StaffStatus.Active;

        // ADDED: Permissions column for staff
        [MaxLength(500)]
        public string Permissions { get; set; } = ""; // Comma-separated permissions like "ProductManagement,InventoryManagement"

        public List<Order> Orders { get; set; } = new();
    }

    public class Administrator : UserBase
    {
        public List<InventoryTransaction> InventoryTransactions { get; set; } = new();
    }

    public class Order
    {
        [Key, MaxLength(10)]
        public string OrderID { get; set; }

        [Required, MaxLength(10)]
        public string CustomerID { get; set; }
        public Customer Customer { get; set; }

        [Required, MaxLength(10)]
        public string StaffID { get; set; }
        public Staff Staff { get; set; }

        [Required]
        public DateTime OrderDate { get; set; } = DateTime.UtcNow.Date;

        [Required]
        public TimeSpan OrderTime { get; set; } = DateTime.UtcNow.TimeOfDay;

        [Column(TypeName = "decimal(10,2)")]
        public decimal TotalAmount { get; set; }

        public OrderStatus OrderStatus { get; set; } = OrderStatus.Pending;

        [MaxLength(255)]
        public string Remarks { get; set; }

        // ADDED: PickUpTime attribute with default value "ASAP"
        [Required, MaxLength(50)]
        public string PickUpTime { get; set; } = "ASAP";

        // REMOVED: GroupID from Order

        public List<OrderedItem> OrderedItems { get; set; } = new();
        public List<Payment> Payments { get; set; } = new();
    }

    public class Payment
    {
        [Key, MaxLength(10)]
        public string PaymentID { get; set; }

        // CHANGED: OrderID is now nullable
        [MaxLength(10)]
        public string OrderID { get; set; }
        public Order Order { get; set; }

        [Required]
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow.Date;

        [Required]
        public TimeSpan PaymentTime { get; set; } = DateTime.UtcNow.TimeOfDay;

        [Column(TypeName = "decimal(10,2)")]
        public decimal AmountPaid { get; set; }

        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Failed;
    }

    public class OrderedItem
    {
        // ADDED: Primary key for OrderedItem
        [Key, MaxLength(10)]
        public string OrderItemID { get; set; }

        [Required, MaxLength(10)]
        public string OrderID { get; set; }
        public Order Order { get; set; }

        [Required, MaxLength(10)]
        public string ProductID { get; set; }
        public Product Product { get; set; }

        [Required]
        public int Quantity { get; set; } = 1;

        [Column(TypeName = "decimal(10,2)")]
        public decimal UnitPrice { get; set; }

        public SugarLevel SugarLevel { get; set; } = SugarLevel.L100;

        public IceLevel IceLevel { get; set; } = IceLevel.Normal;

        [Required]
        public Size Size { get; set; } = Size.Regular;

        [Required]
        public Temperature Temperature { get; set; } = Temperature.Cold;

        [Column(TypeName = "decimal(10,2)")]
        public decimal FinalPrice { get; set; }

        // ADDED: GroupID for grouping related ordered items
        [MaxLength(50)]
        public string GroupID { get; set; }
    }

    public class Product
    {
        [Key, MaxLength(10)]
        public string ProductID { get; set; }

        [Required, MaxLength(10)]
        public string CategoryID { get; set; }
        public Category Category { get; set; }

        [Required, MaxLength(100)]
        public string ProductName { get; set; }

        [Column(TypeName = "decimal(10,2)")]
        public decimal Price { get; set; }

        [Required]
        public int StockQuantity { get; set; } = 0;

        public ProductStatus ProductStatus { get; set; } = ProductStatus.Available;

        [MaxLength(255)]
        public string Description { get; set; }

        [Required, MaxLength(255)]
        public string Image { get; set; }

        // UPDATED: Now includes caffeine levels
        public ProductBadge Badge { get; set; } = ProductBadge.New;

        // ADDED: Recipe column for product preparation instructions
        public string Recipe { get; set; }

        public List<OrderedItem> OrderedItems { get; set; } = new();
        public List<InventoryTransaction> InventoryTransactions { get; set; } = new();
    }

    public class Category
    {
        [Key, MaxLength(10)]
        public string CategoryID { get; set; }

        [Required, MaxLength(100)]
        public string CategoryName { get; set; }

        public List<Product> Products { get; set; } = new();
    }

    public class InventoryTransaction
    {
        [Key, MaxLength(10)]
        public string TransactionID { get; set; }

        [Required, MaxLength(10)]
        public string ProductID { get; set; }
        public Product Product { get; set; }

        [Required, MaxLength(10)]
        public string AdminID { get; set; }
        public Administrator Administrator { get; set; }

        [Required]
        public DateTime TransactionDate { get; set; } = DateTime.UtcNow.Date;

        [Required]
        public TimeSpan TransactionTime { get; set; } = DateTime.UtcNow.TimeOfDay;

        public TransactionType Type { get; set; } = TransactionType.Incoming;

        [Required]
        public int Quantity { get; set; }

        [Required, MaxLength(200)]
        public string Name { get; set; }

        [MaxLength(500)]
        public string Description { get; set; }
    }
    #endregion
}