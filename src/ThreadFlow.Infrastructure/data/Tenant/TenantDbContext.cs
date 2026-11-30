using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Manufacturing;

namespace ThreadFlow.Infrastructure.data.Tenant;

/// <summary>Business data for exactly one tenant, including both ERP and CRM tables.</summary>
public sealed class TenantDbContext(DbContextOptions<TenantDbContext> options) : DbContext(options)
{
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerInteraction> CustomerInteractions => Set<CustomerInteraction>();
    public DbSet<LoyaltyAccount> LoyaltyAccounts => Set<LoyaltyAccount>();
    public DbSet<LoyaltyTransaction> LoyaltyTransactions => Set<LoyaltyTransaction>();
    public DbSet<LoyaltyReward> LoyaltyRewards => Set<LoyaltyReward>();
    public DbSet<LoyaltyRewardClaim> LoyaltyRewardClaims => Set<LoyaltyRewardClaim>();
    public DbSet<LoyaltyPolicy> LoyaltyPolicies => Set<LoyaltyPolicy>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<BranchProductStock> BranchProductStocks => Set<BranchProductStock>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<SupplierProduct> SupplierProducts => Set<SupplierProduct>();
    public DbSet<InventoryStockReceipt> InventoryStockReceipts => Set<InventoryStockReceipt>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<InventoryStockMovement> InventoryStockMovements => Set<InventoryStockMovement>();
    public DbSet<InventoryMaterial> InventoryMaterials => Set<InventoryMaterial>();
    public DbSet<BranchMaterialStock> BranchMaterialStocks => Set<BranchMaterialStock>();
    public DbSet<SupplierMaterial> SupplierMaterials => Set<SupplierMaterial>();
    public DbSet<MaterialPurchaseOrder> MaterialPurchaseOrders => Set<MaterialPurchaseOrder>();
    public DbSet<MaterialPurchaseOrderLine> MaterialPurchaseOrderLines => Set<MaterialPurchaseOrderLine>();
    public DbSet<MaterialRequest> MaterialRequests => Set<MaterialRequest>();
    public DbSet<MaterialRequestLine> MaterialRequestLines => Set<MaterialRequestLine>();
    public DbSet<MaterialStockMovement> MaterialStockMovements => Set<MaterialStockMovement>();
    public DbSet<SalePayment> SalePayments => Set<SalePayment>();
    public DbSet<CashierShift> CashierShifts => Set<CashierShift>();
    public DbSet<HeldSale> HeldSales => Set<HeldSale>();
    public DbSet<HeldSaleLine> HeldSaleLines => Set<HeldSaleLine>();
    public DbSet<SaleReturn> SaleReturns => Set<SaleReturn>();
    public DbSet<SaleReturnLine> SaleReturnLines => Set<SaleReturnLine>();
    public DbSet<ProductRecipe> ProductRecipes => Set<ProductRecipe>();
    public DbSet<ProductRecipeLine> ProductRecipeLines => Set<ProductRecipeLine>();
    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();
    public DbSet<ProductionOrderRequirement> ProductionOrderRequirements => Set<ProductionOrderRequirement>();
    public DbSet<BranchOperationalRequest> BranchOperationalRequests => Set<BranchOperationalRequest>();
    public DbSet<BranchOperationalRequestEvent> BranchOperationalRequestEvents => Set<BranchOperationalRequestEvent>();
    public DbSet<SaleApprovalRequest> SaleApprovalRequests => Set<SaleApprovalRequest>();
    public DbSet<SaleApprovalRequestEvent> SaleApprovalRequestEvents => Set<SaleApprovalRequestEvent>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<RetentionAction> RetentionActions => Set<RetentionAction>();
    public DbSet<RetentionActionCustomer> RetentionActionCustomers => Set<RetentionActionCustomer>();
    public DbSet<RetentionActionEvent> RetentionActionEvents => Set<RetentionActionEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Branch>(entity =>
        {
            entity.ToTable("Branches");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(254);
            entity.Property(x => x.Phone).HasMaxLength(32);
            entity.HasIndex(x => x.Name);
        });

        modelBuilder.Entity<CustomerInteraction>(entity =>
        {
            entity.ToTable("CustomerInteractions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(x => x.Subject).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Details).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.ResolutionNotes).HasMaxLength(2000).IsRequired();
            entity.HasIndex(x => new { x.Type, x.Status, x.SubmittedAtUtc });
            entity.HasIndex(x => new { x.CustomerId, x.SubmittedAtUtc });
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LoyaltyAccount>(entity =>
        {
            entity.ToTable("LoyaltyAccounts");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.CustomerId).IsUnique();
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LoyaltyTransaction>(entity =>
        {
            entity.ToTable("LoyaltyTransactions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasConversion<string>().HasMaxLength(24).IsRequired();
            entity.Property(x => x.Source).HasMaxLength(48).IsRequired();
            entity.Property(x => x.Reference).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasIndex(x => new { x.CustomerId, x.OccurredAtUtc });
            // One sale earns points once. Adjustment rows (refunds, discounts, voids) also carry
            // the sale id so they stay auditable, so only the earning row is unique per sale.
            entity.HasIndex(x => x.SaleId).IsUnique()
                .HasFilter("[SaleId] IS NOT NULL AND [Type] = 'Earned'");
            entity.HasOne<LoyaltyAccount>().WithMany().HasForeignKey(x => x.LoyaltyAccountId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<LoyaltyReward>().WithMany().HasForeignKey(x => x.RewardId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(x => x.RewardClaimId);
            entity.HasOne<LoyaltyRewardClaim>().WithMany().HasForeignKey(x => x.RewardClaimId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LoyaltyReward>(entity =>
        {
            entity.ToTable("LoyaltyRewards");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => x.Name).IsUnique();
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<LoyaltyRewardClaim>(entity =>
        {
            entity.ToTable("LoyaltyRewardClaims");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.RewardName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            entity.HasIndex(x => new { x.CustomerId, x.Status, x.CreatedAtUtc });
            // One sale may take several rewards, so SaleId is indexed but not unique: the claim
            // rows themselves are what prove which rewards a sale consumed.
            entity.HasIndex(x => x.SaleId);
            entity.HasIndex(x => x.ReservationId);
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<LoyaltyReward>().WithMany().HasForeignKey(x => x.RewardId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<LoyaltyPolicy>(entity =>
        {
            entity.ToTable("LoyaltyPolicies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PointsPerCurrencyUnit).HasPrecision(18, 4);
            entity.Property(x => x.MinimumSaleAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("Products");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(48).IsRequired();
            entity.HasIndex(x => x.Sku).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.Property(x => x.UnitPrice).HasPrecision(18, 2);
            entity.Property(x => x.Color).HasMaxLength(48).IsRequired();
            entity.Property(x => x.Size).HasMaxLength(32).IsRequired();
            entity.HasOne<Supplier>()
                .WithMany()
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.ToTable("Suppliers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.Property(x => x.ContactName).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Email).HasMaxLength(254).IsRequired();
            entity.Property(x => x.Phone).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Address).HasMaxLength(300).IsRequired();
            entity.HasIndex(x => x.Name);
        });

        modelBuilder.Entity<SupplierProduct>(entity =>
        {
            entity.ToTable("SupplierProducts");
            entity.HasKey(x => new { x.SupplierId, x.ProductId });
            entity.Property(x => x.UnitCost).HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.UpdatedAtUtc).IsRequired();
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => x.ProductId);
        });

        modelBuilder.Entity<Sale>(entity =>
        {
            entity.ToTable("Sales");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SaleNumber).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.SaleNumber).IsUnique();
            entity.Property(x => x.TotalAmount).HasPrecision(18, 2);
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            entity.Property(x => x.DiscountReason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.RewardDiscountAmount).HasPrecision(18, 2);
            entity.Property(x => x.PromotionDiscountAmount).HasPrecision(18, 2);
            // A sale can carry several rewards, so the joined names need more room than one.
            entity.Property(x => x.RewardName).HasMaxLength(500);
            entity.HasIndex(x => x.RewardClaimId);
            entity.Property(x => x.VoidReason).HasMaxLength(500);
            entity.HasOne<CashierShift>().WithMany().HasForeignKey(x => x.CashierShiftId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SaleId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<SaleLine>(entity =>
        {
            entity.ToTable("SaleLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UnitPrice).HasPrecision(18, 2);
            entity.Property(x => x.LineTotal).HasPrecision(18, 2);
            entity.Property(x => x.PromotionName).HasMaxLength(120);
            entity.Property(x => x.PromotionDiscountPerUnit).HasPrecision(18, 2);
            entity.Property(x => x.PromotionDiscountAmount).HasPrecision(18, 2);
            entity.HasOne<Promotion>().WithMany().HasForeignKey(x => x.PromotionId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SalePayment>(entity =>
        {
            entity.ToTable("SalePayments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Method)
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.PaidAtUtc).IsRequired();

            entity.HasOne<Sale>()
                .WithMany(x => x.Payments)
                .HasForeignKey(x => x.SaleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CashierShift>(entity =>
        {
            entity.ToTable("CashierShifts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.OpeningCash).HasPrecision(18, 2);
            entity.Property(x => x.ClosingCash).HasPrecision(18, 2);
            entity.HasIndex(x => new { x.BranchId, x.OpenedByUserId, x.Status });
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<HeldSale>(entity =>
        {
            entity.ToTable("HeldSales");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.HoldNumber).HasMaxLength(40).IsRequired();
            entity.Property(x => x.CustomerName).HasMaxLength(160);
            entity.HasIndex(x => x.HoldNumber).IsUnique();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.HasIndex(x => new { x.BranchId, x.Status, x.CreatedAtUtc });
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.HeldSaleId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HeldSaleLine>(entity =>
        {
            entity.ToTable("HeldSaleLines");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.HeldSaleId, x.ProductId }).IsUnique();
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SaleReturn>(entity =>
        {
            entity.ToTable("SaleReturns");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ReturnNumber).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.ReturnNumber).IsUnique();
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.RefundAmount).HasPrecision(18, 2);
            entity.HasIndex(x => new { x.BranchId, x.OccurredAtUtc });
            entity.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SaleReturnId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SaleReturnLine>(entity =>
        {
            entity.ToTable("SaleReturnLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UnitPrice).HasPrecision(18, 2);
            entity.HasOne<SaleLine>().WithMany().HasForeignKey(x => x.SaleLineId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BranchProductStock>(entity =>
        {
            entity.ToTable("BranchProductStocks");
            entity.HasKey(x => new { x.BranchId, x.ProductId });
            entity.Property(x => x.QuantityOnHand).IsRequired();

            entity.HasOne<Branch>()
                .WithMany()
                .HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Product>()
                .WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InventoryStockReceipt>(entity =>
        {
            entity.ToTable("InventoryStockReceipts");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Quantity).IsRequired();
            entity.Property(x => x.Reference).HasMaxLength(80).IsRequired();
            entity.Property(x => x.ReceivedAtUtc).IsRequired();
            entity.HasIndex(x => new { x.BranchId, x.ReceivedAtUtc });
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PurchaseOrder>(entity =>
        {
            entity.ToTable("PurchaseOrders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Number).IsUnique();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.Revision).HasDefaultValue(0);
            entity.HasIndex(x => new { x.BranchId, x.CreatedAtUtc });
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PurchaseOrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PurchaseOrderLine>(entity =>
        {
            entity.ToTable("PurchaseOrderLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UnitCost).HasPrecision(18, 2);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InventoryStockMovement>(entity =>
        {
            entity.ToTable("InventoryStockMovements");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Reference).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(500).IsRequired();
            entity.HasIndex(x => new { x.BranchId, x.OccurredAtUtc });
            entity.HasIndex(x => x.OperationId);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.DestinationBranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<InventoryMaterial>(entity =>
        {
            entity.ToTable("InventoryMaterials");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Sku).HasMaxLength(48).IsRequired();
            entity.HasIndex(x => x.Sku).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.Property(x => x.UnitOfMeasure).HasMaxLength(24).IsRequired();
        });

        modelBuilder.Entity<BranchMaterialStock>(entity =>
        {
            entity.ToTable("BranchMaterialStocks");
            entity.HasKey(x => new { x.BranchId, x.MaterialId });
            entity.Property(x => x.QuantityOnHand).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.QuantityReserved).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.ReorderLevel).HasPrecision(18, 3).IsRequired();
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SupplierMaterial>(entity =>
        {
            entity.ToTable("SupplierMaterials");
            entity.HasKey(x => new { x.SupplierId, x.MaterialId });
            entity.Property(x => x.UnitCost).HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.UpdatedAtUtc).IsRequired();
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => x.MaterialId);
        });

        modelBuilder.Entity<MaterialPurchaseOrder>(entity =>
        {
            entity.ToTable("MaterialPurchaseOrders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Number).IsUnique();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.Revision).HasDefaultValue(0);
            entity.HasIndex(x => new { x.BranchId, x.CreatedAtUtc });
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MaterialPurchaseOrderLine>(entity =>
        {
            entity.ToTable("MaterialPurchaseOrderLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.QuantityOrdered).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.QuantityReceived).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.UnitCost).HasPrecision(18, 2).IsRequired();
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MaterialRequest>(entity =>
        {
            entity.ToTable("MaterialRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Number).IsUnique();
            entity.Property(x => x.ProductionOrderReference).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(1000).IsRequired();
            entity.HasIndex(x => new { x.BranchId, x.Status, x.CreatedAtUtc });
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.MaterialRequestId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MaterialRequestLine>(entity =>
        {
            entity.ToTable("MaterialRequestLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.QuantityRequested).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.QuantityReserved).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.QuantityIssued).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.QuantityReturned).HasPrecision(18, 3).IsRequired();
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MaterialStockMovement>(entity =>
        {
            entity.ToTable("MaterialStockMovements");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Type).HasMaxLength(32).IsRequired();
            entity.Property(x => x.Quantity).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.QuantityChange).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.Reference).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(500).IsRequired();
            entity.HasIndex(x => new { x.BranchId, x.OccurredAtUtc });
            entity.HasIndex(x => x.OperationId);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ProductRecipe>(entity =>
        {
            entity.ToTable("ProductRecipes");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.ProductId).IsUnique();
            entity.Property(x => x.Notes).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.Revision).IsRequired();
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ProductRecipeId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductRecipeLine>(entity =>
        {
            entity.ToTable("ProductRecipeLines");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.QuantityPerUnit).HasPrecision(18, 3).IsRequired();
            entity.HasIndex(x => new { x.ProductRecipeId, x.MaterialId }).IsUnique();
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProductionOrder>(entity =>
        {
            entity.ToTable("ProductionOrders");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Number).IsUnique();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.CompletionNotes).HasMaxLength(1000).IsRequired();
            entity.HasIndex(x => new { x.BranchId, x.Status, x.CreatedAtUtc });
            entity.HasIndex(x => x.MaterialRequestId);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Requirements).WithOne().HasForeignKey(x => x.ProductionOrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BranchOperationalRequest>(entity =>
        {
            entity.ToTable("BranchOperationalRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Number).IsUnique();
            entity.Property(x => x.RequestType).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Details).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.RelatedRecordLabel).HasMaxLength(160);
            entity.Property(x => x.DecisionNote).HasMaxLength(1000);
            entity.HasIndex(x => new { x.BranchId, x.Status, x.RequestedAtUtc });
            entity.HasIndex(x => x.RelatedRecordId);
            // One open approval per order: a second submission cannot stack a duplicate request.
            // The filter names only the order approval types, so existing historical request rows
            // of the removed stock-request types can never collide with it.
            entity.HasIndex(x => new { x.RelatedRecordId, x.RequestType })
                .IsUnique()
                .HasFilter("[Status] = 'Pending' AND [RequestType] IN ('PurchaseOrderApproval', 'MaterialOrderApproval')");
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.DestinationBranchId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BranchOperationalRequestEvent>(entity =>
        {
            entity.ToTable("BranchOperationalRequestEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(1000);
            entity.HasIndex(x => new { x.RequestId, x.OccurredAtUtc });
            entity.HasOne<BranchOperationalRequest>().WithMany()
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SaleApprovalRequest>(entity =>
        {
            entity.ToTable("SaleApprovalRequests");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Number).HasMaxLength(40).IsRequired();
            entity.HasIndex(x => x.Number).IsUnique();
            entity.Property(x => x.RequestType).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.RequestedAmount).HasPrecision(18, 2);
            entity.Property(x => x.DecisionNote).HasMaxLength(1000);
            entity.HasIndex(x => new { x.BranchId, x.Status, x.RequestedAtUtc });
            entity.HasIndex(x => x.SaleId);
            // A sale can have only one open request of each kind, so a cashier cannot stack
            // duplicate refunds or voids while the manager is deciding.
            entity.HasIndex(x => new { x.SaleId, x.RequestType })
                .IsUnique()
                .HasFilter("[Status] = 'Pending'");
            entity.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SaleLine>().WithMany().HasForeignKey(x => x.SaleLineId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SaleApprovalRequestEvent>(entity =>
        {
            entity.ToTable("SaleApprovalRequestEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(24).IsRequired();
            entity.Property(x => x.Note).HasMaxLength(1000);
            entity.HasIndex(x => new { x.RequestId, x.OccurredAtUtc });
            entity.HasOne<SaleApprovalRequest>().WithMany()
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.ToTable("Promotions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Description).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Scope).HasMaxLength(24).IsRequired();
            entity.Property(x => x.DiscountType).HasMaxLength(24).IsRequired();
            entity.Property(x => x.DiscountValue).HasPrecision(18, 2);
            entity.Property(x => x.Eligibility).HasMaxLength(24).IsRequired();
            entity.HasIndex(x => new { x.Scope, x.BranchId, x.IsActive });
            entity.HasIndex(x => new { x.EffectiveFromUtc, x.EffectiveToUtc });
            entity.HasIndex(x => x.ProductId);
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RetentionAction>(entity =>
        {
            entity.ToTable("RetentionActions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.TargetSegment).HasMaxLength(200).IsRequired();
            entity.Property(x => x.TargetDescription).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Scope).HasMaxLength(24).IsRequired();
            entity.Property(x => x.SourceInsight).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.PlannedAction).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.ResponsibleTeam).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x => x.OutcomeNotes).HasMaxLength(2000).IsRequired();
            entity.HasIndex(x => new { x.Status, x.DueDateUtc });
            entity.HasIndex(x => new { x.Scope, x.BranchId });
            entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Customers).WithOne().HasForeignKey(x => x.RetentionActionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.RetentionActionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RetentionActionCustomer>(entity =>
        {
            entity.ToTable("RetentionActionCustomers");
            entity.HasKey(x => new { x.RetentionActionId, x.CustomerId });
            entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RetentionActionEvent>(entity =>
        {
            entity.ToTable("RetentionActionEvents");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(24).IsRequired();
            entity.Property(x => x.FromStatus).HasMaxLength(24);
            entity.Property(x => x.ToStatus).HasMaxLength(24);
            entity.Property(x => x.Note).HasMaxLength(1000);
            entity.HasIndex(x => new { x.RetentionActionId, x.OccurredAtUtc });
        });

        modelBuilder.Entity<ProductionOrderRequirement>(entity =>
        {
            entity.ToTable("ProductionOrderRequirements");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.MaterialSku).HasMaxLength(48).IsRequired();
            entity.Property(x => x.MaterialName).HasMaxLength(160).IsRequired();
            entity.Property(x => x.UnitOfMeasure).HasMaxLength(24).IsRequired();
            entity.Property(x => x.QuantityPerUnit).HasPrecision(18, 3).IsRequired();
            entity.Property(x => x.RequiredQuantity).HasPrecision(18, 3).IsRequired();
            entity.HasIndex(x => x.ProductionOrderId);
            entity.HasIndex(x => x.MaterialId);
            entity.HasOne<InventoryMaterial>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
