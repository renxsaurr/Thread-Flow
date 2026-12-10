using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Domain.Modules.Approvals;
using ThreadFlow.Domain.Modules.Crm;
using ThreadFlow.Domain.Modules.Inventory;
using ThreadFlow.Domain.Modules.Management;
using ThreadFlow.Domain.Modules.Manufacturing;
using ThreadFlow.Domain.Modules.Sales;
using ThreadFlow.Infrastructure.data.Master;
using ThreadFlow.Infrastructure.data.Tenant;

const string DefaultTenantCode = "TENANT-B";
const string SeedVersion = "ThreadFlow-TenantB-Demo-v1";
var syntheticActorId = StableId("actor");
var repositoryRoot = FindRepositoryRoot();
var apply = args.Contains("--apply", StringComparer.OrdinalIgnoreCase);
var targetTenantCode = ReadOption(args, "--tenant-code") ?? DefaultTenantCode;

try
{
    var settings = LoadSettings(Path.Combine(repositoryRoot, "src", "ThreadFlow.Api", "appsettings.json"));
    var masterConnection = settings.ConnectionStrings.GetValueOrDefault("MasterErp")
        ?? throw new InvalidOperationException("ConnectionStrings:MasterErp is missing.");

    var masterOptions = new DbContextOptionsBuilder<MasterDbContext>()
        .UseSqlServer(masterConnection)
        .Options;
    await using var master = new MasterDbContext(masterOptions);
    var tenant = await master.Tenants.AsNoTracking()
        .SingleOrDefaultAsync(item => item.Code == targetTenantCode)
        ?? throw new InvalidOperationException($"{targetTenantCode} was not found in the master database.");

    if (!tenant.IsActive || tenant.CompanySize != "Small")
        throw new InvalidOperationException(
            $"Tenant mapping mismatch: {tenant.Code}, {tenant.CompanySize}, {tenant.LocalDatabaseName}.");
    if (tenant.Code == DefaultTenantCode && tenant.LocalDatabaseName != "ThreadFlow_TenantB")
        throw new InvalidOperationException("The sample Tenant B database mapping changed; refusing to seed an unexpected database.");
    if (tenant.Code != DefaultTenantCode)
    {
        var expectedCompanyDatabase = $"ThreadFlow_TenantB_{tenant.Code.Replace("TF-", string.Empty, StringComparison.Ordinal)}";
        var approvedCompanyExists = await master.CompanyApplications.AsNoTracking()
            .AnyAsync(item => item.TenantId == tenant.Id && item.Status == "Approved");
        if (!tenant.Code.StartsWith("TF-", StringComparison.Ordinal) ||
            tenant.LocalDatabaseName != expectedCompanyDatabase || !approvedCompanyExists)
            throw new InvalidOperationException(
                "Company database target is not an active, approved Small-plan Tenant B company; refusing to seed.");
    }

    var tenantBaseConnection = settings.ConnectionStrings.GetValueOrDefault(tenant.LocalConnectionStringName)
        ?? throw new InvalidOperationException(
            $"ConnectionStrings:{tenant.LocalConnectionStringName} is missing.");
    var tenantConnectionBuilder = new SqlConnectionStringBuilder(tenantBaseConnection)
    {
        InitialCatalog = tenant.LocalDatabaseName,
        ApplicationName = "ThreadFlow Tenant B demo data seeder"
    };

    var tenantOptions = new DbContextOptionsBuilder<TenantDbContext>()
        .UseSqlServer(tenantConnectionBuilder.ConnectionString)
        .Options;
    await using var db = new TenantDbContext(tenantOptions);

    var actualDatabase = await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync();
    if (!string.Equals(actualDatabase, tenant.LocalDatabaseName, StringComparison.Ordinal))
        throw new InvalidOperationException($"Connected to {actualDatabase}; refusing to seed.");

    var branchCount = await db.Branches.AsNoTracking().CountAsync();
    var existingMainBranch = await db.Branches.AsNoTracking()
        .SingleOrDefaultAsync(item => item.Code == "MAIN");
    if (existingMainBranch is { IsActive: false } || (existingMainBranch is null && branchCount > 0))
        throw new InvalidOperationException(
            "The target company database does not have the expected active Main Branch. No changes were made.");

    var plan = BuildPlan(DateTime.UtcNow, existingMainBranch);
    var anchorNumber = "TB-DEMO-SALE-0001";
    var alreadySeeded = await db.Sales.AsNoTracking().AnyAsync(item => item.SaleNumber == anchorNumber);
    if (alreadySeeded)
    {
        var existingSaleCount = await db.Sales.AsNoTracking()
            .CountAsync(item => item.SaleNumber.StartsWith("TB-DEMO-SALE-"));
        if (existingSaleCount != plan.Sales.Count)
            throw new InvalidOperationException(
                $"Found the seed anchor but only {existingSaleCount} demo sales. No changes were made; inspect the database before retrying.");
        Console.WriteLine($"{tenant.Code} ({tenant.Name}) is already seeded ({existingSaleCount} demo sales); no changes made.");
        return 0;
    }

    var existingDemoProducts = await db.Products.AsNoTracking()
        .CountAsync(item => item.Sku.StartsWith("TB-DEMO-"));
    var existingDemoCustomers = await db.Customers.AsNoTracking()
        .CountAsync(item => item.Email != null && item.Email.StartsWith("tb.demo."));
    if (existingDemoProducts > 0 || existingDemoCustomers > 0)
        throw new InvalidOperationException(
            "The target company database has some demo marker rows but no seed anchor. No changes were made; inspect the database before retrying.");

    PrintPreview(tenant.Code, tenant.Name, actualDatabase, plan, apply);
    if (!apply)
    {
        Console.WriteLine("Preview only. Rerun with --apply to write the records.");
        return 0;
    }

    await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
    await AddPlanAsync(db, plan);
    await db.SaveChangesAsync();
    await transaction.CommitAsync();

    Console.WriteLine($"Demo data was committed successfully for {tenant.Name} ({tenant.Code}).");
    Console.WriteLine($"Anchor: {anchorNumber}; synthetic actor: {syntheticActorId:D}");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

string? ReadOption(string[] arguments, string option)
{
    var index = Array.FindIndex(arguments, item => string.Equals(item, option, StringComparison.OrdinalIgnoreCase));
    if (index < 0) return null;
    if (index + 1 >= arguments.Length || arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
        throw new ArgumentException($"Provide a value after {option}.");
    return arguments[index + 1];
}

string FindRepositoryRoot()
{
    for (var current = new DirectoryInfo(Directory.GetCurrentDirectory()); current is not null; current = current.Parent)
    {
        if (File.Exists(Path.Combine(current.FullName, "ThreadFlow.slnx")) &&
            Directory.Exists(Path.Combine(current.FullName, "src", "ThreadFlow.Api")))
            return current.FullName;
    }

    throw new DirectoryNotFoundException("Run this utility from inside the ThreadFlow repository.");
}

AppSettings LoadSettings(string path)
{
    using var document = JsonDocument.Parse(File.ReadAllText(path));
    var connectionStrings = document.RootElement.GetProperty("ConnectionStrings");
    return new AppSettings(connectionStrings.EnumerateObject()
        .ToDictionary(item => item.Name, item => item.Value.GetString()!, StringComparer.OrdinalIgnoreCase));
}

Guid StableId(string key)
{
    var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{SeedVersion}:{key}"));
    return new Guid(bytes.AsSpan(0, 16));
}

DemoPlan BuildPlan(DateTime nowUtc, Branch? existingBranch)
{
    var today = nowUtc.Date;
    var start = today.AddDays(-365);
    var demoBranch = existingBranch ?? new Branch
    {
        Id = StableId("branch-main"), Code = "MAIN", Name = "Main Branch", IsActive = true
    };

    var suppliers = new[]
    {
        Supplier("Northstar Apparel Supply", "Avery Santos", "northstar@example.test", "0900-555-0101", "Demo address, Quezon City", 1),
        Supplier("Loom & Line Trading", "Morgan Reyes", "loomline@example.test", "0900-555-0102", "Demo address, Manila", 2),
        Supplier("Everyday Garment Goods", "Taylor Cruz", "everydaygoods@example.test", "0900-555-0103", "Demo address, Pasig", 3),
        Supplier("Blue Thread Wholesale", "Jordan Dizon", "bluethread@example.test", "0900-555-0104", "Demo address, Makati", 4),
        Supplier("Cedar Textile Partners", "Casey Lim", "cedartextile@example.test", "0900-555-0105", "Demo address, Cebu City", 5)
    }.ToList();

    var styles = new[]
    {
        new ProductStyle("Everyday Tee", "Classic shirt", "Cotton jersey", 699m, false),
        new ProductStyle("Pique Polo", "Polo shirt", "Cotton pique", 999m, true),
        new ProductStyle("Relaxed Hoodie", "Fleece hoodie", "Fleece", 1599m, false),
        new ProductStyle("Straight Denim", "Denim pants", "Denim", 1499m, false),
        new ProductStyle("Linen Button-Up", "Button-up shirt", "Linen", 1299m, true),
        new ProductStyle("Twill Chino", "Chino pants", "Cotton twill", 1399m, false)
    };
    var colors = new[] { "Black", "Navy", "Cream" };
    var sizes = new[] { "XS", "S", "M", "L" };
    var products = new List<Product>();
    var productSupplierLinks = new List<SupplierProduct>();
    var styleByProduct = new Dictionary<Guid, ProductStyle>();
    for (var styleIndex = 0; styleIndex < styles.Length; styleIndex++)
    {
        for (var colorIndex = 0; colorIndex < colors.Length; colorIndex++)
        {
            for (var sizeIndex = 0; sizeIndex < sizes.Length; sizeIndex++)
            {
                var index = products.Count + 1;
                var productId = StableId($"product-{index:D3}");
                var supplierId = suppliers[styleIndex % suppliers.Count].Id;
                var product = new Product
                {
                    Id = productId,
                    Sku = $"TB-DEMO-{index:D3}",
                    Name = $"{styles[styleIndex].Name} · {colors[colorIndex]} · {sizes[sizeIndex]}",
                    UnitPrice = styles[styleIndex].Price + (sizeIndex == 3 ? 50m : 0m),
                    Color = colors[colorIndex],
                    Size = sizes[sizeIndex],
                    IsActive = true,
                    SupplierId = supplierId
                };
                products.Add(product);
                styleByProduct.Add(productId, styles[styleIndex]);
                productSupplierLinks.Add(new SupplierProduct
                {
                    SupplierId = supplierId,
                    ProductId = productId,
                    UnitCost = decimal.Round(product.UnitPrice * 0.42m, 2),
                    UpdatedAtUtc = start.AddDays(-40)
                });
            }
        }
    }

    var customers = Enumerable.Range(1, 120).Select(index => new Customer
    {
        Id = StableId($"customer-{index:D3}"),
        Name = $"Demo Customer {index:D3}",
        Email = $"tb.demo.{index:D3}@example.test",
        Phone = $"0900-555-{index:D4}",
        CreatedAtUtc = start.AddDays(index % 180)
    }).ToList();

    var materialDefinitions = new[]
    {
        new MaterialDefinition("FAB-JERSEY", "Cotton jersey fabric", "meter", 2400m, 42m),
        new MaterialDefinition("FAB-PIQUE", "Cotton pique fabric", "meter", 2400m, 58m),
        new MaterialDefinition("FAB-FLEECE", "Fleece fabric", "meter", 2200m, 74m),
        new MaterialDefinition("FAB-DENIM", "Denim fabric", "meter", 2500m, 92m),
        new MaterialDefinition("FAB-LINEN", "Linen fabric", "meter", 2200m, 108m),
        new MaterialDefinition("FAB-TWILL", "Cotton twill fabric", "meter", 2400m, 68m),
        new MaterialDefinition("TRIM-THREAD", "All-purpose thread", "spool", 300m, 55m),
        new MaterialDefinition("TRIM-BUTTON", "Four-hole buttons", "piece", 4000m, 1.25m),
        new MaterialDefinition("TRIM-ZIPPER", "Nylon zipper", "piece", 1600m, 18m),
        new MaterialDefinition("PACK-LABEL", "Woven garment label", "piece", 5000m, 2.5m),
        new MaterialDefinition("PACK-POLY", "Recyclable garment bag", "piece", 5000m, 3.5m)
    };
    var materials = materialDefinitions.Select((definition, index) => new InventoryMaterial
    {
        Id = StableId($"material-{index + 1:D2}"),
        Sku = definition.Sku,
        Name = definition.Name,
        UnitOfMeasure = definition.Unit,
        IsActive = true
    }).ToList();
    var materialBySku = materials.ToDictionary(item => item.Sku, StringComparer.Ordinal);
    var definitionBySku = materialDefinitions.ToDictionary(item => item.Sku, StringComparer.Ordinal);

    var promotions = new List<Promotion>
    {
        new()
        {
            Id = StableId("promotion-summer-clearance"), Name = "Demo Seasonal Refresh", Description = "Synthetic company-wide seasonal promotion.",
            Scope = Promotion.CompanyScope, DiscountType = Promotion.PercentDiscount, DiscountValue = 10m,
            Eligibility = Promotion.AllCustomers, EffectiveFromUtc = start.AddDays(45), EffectiveToUtc = today.AddDays(30),
            IsActive = true, CreatedByUserId = syntheticActorId, CreatedAtUtc = start.AddDays(30), UpdatedAtUtc = today
        },
        new()
        {
            Id = StableId("promotion-loyalty-thanks"), Name = "Demo Loyalty Thank You", Description = "Synthetic promotion for loyalty members.",
            Scope = Promotion.CompanyScope, DiscountType = Promotion.PercentDiscount, DiscountValue = 5m,
            Eligibility = Promotion.LoyaltyMembers, EffectiveFromUtc = start.AddDays(120), EffectiveToUtc = today.AddDays(10),
            IsActive = true, CreatedByUserId = syntheticActorId, CreatedAtUtc = start.AddDays(110), UpdatedAtUtc = today
        },
        new()
        {
            Id = StableId("promotion-expired"), Name = "Demo Archive Weekend Offer", Description = "Synthetic expired promotion for history.",
            Scope = Promotion.CompanyScope, DiscountType = Promotion.AmountDiscount, DiscountValue = 100m,
            Eligibility = Promotion.AllCustomers, EffectiveFromUtc = start.AddDays(-90), EffectiveToUtc = start.AddDays(-60),
            IsActive = true, CreatedByUserId = syntheticActorId, CreatedAtUtc = start.AddDays(-100), UpdatedAtUtc = start.AddDays(-60)
        },
        new()
        {
            Id = StableId("promotion-scheduled"), Name = "Demo New Year Preview", Description = "Synthetic scheduled promotion for the next season.",
            Scope = Promotion.CompanyScope, DiscountType = Promotion.PercentDiscount, DiscountValue = 8m,
            Eligibility = Promotion.AllCustomers, EffectiveFromUtc = today.AddDays(45), EffectiveToUtc = today.AddDays(75),
            IsActive = true, CreatedByUserId = syntheticActorId, CreatedAtUtc = today.AddDays(-5), UpdatedAtUtc = today
        },
        new()
        {
            Id = StableId("promotion-inactive"), Name = "Demo Paused Offer", Description = "Synthetic inactive promotion.",
            Scope = Promotion.CompanyScope, DiscountType = Promotion.PercentDiscount, DiscountValue = 12m,
            Eligibility = Promotion.AllCustomers, EffectiveFromUtc = today.AddDays(-10), EffectiveToUtc = today.AddDays(20),
            IsActive = false, CreatedByUserId = syntheticActorId, CreatedAtUtc = today.AddDays(-20), UpdatedAtUtc = today.AddDays(-12)
        }
    };
    var activePromotions = promotions.Where(item => item.IsActive && item.EffectiveFromUtc <= today && item.EffectiveToUtc >= today)
        .Take(2).ToArray();

    var plan = new DemoPlan
    {
        Branch = demoBranch,
        CreateBranch = existingBranch is null,
        Suppliers = suppliers,
        Products = products,
        SupplierProducts = productSupplierLinks,
        Customers = customers,
        Materials = materials,
        Promotions = promotions
    };

    plan.CashierShifts = Enumerable.Range(0, 12).Select(month =>
    {
        var opened = new DateTime(start.Year, start.Month, 1, 9, 0, 0, DateTimeKind.Utc).AddMonths(month);
        return new CashierShift
        {
            Id = StableId($"cashier-shift-{month + 1:D2}"), BranchId = demoBranch.Id,
            OpenedByUserId = syntheticActorId, ClosedByUserId = syntheticActorId,
            OpenedAtUtc = opened, ClosedAtUtc = opened.AddHours(9), OpeningCash = 5000m,
            ClosingCash = 5000m + 950m + month * 37m, Status = "Closed"
        };
    }).ToList();

    AddProductPurchasing(plan, start);
    AddMaterialPurchasingAndRecipes(plan, start, nowUtc, materialBySku, definitionBySku, styleByProduct);
    AddManufacturing(plan, start, nowUtc);
    AddSalesAndCrm(plan, start, today, activePromotions);
    AddLoyalty(plan, nowUtc);
    AddPendingApprovals(plan, nowUtc);
    AddHeldSales(plan, nowUtc);
    AddRetentionActions(plan, nowUtc);
    return plan;
}

Supplier Supplier(string name, string contact, string email, string phone, string address, int index) => new()
{
    Id = StableId($"supplier-{index:D2}"), Name = name, ContactName = contact, Email = email,
    Phone = phone, Address = address, IsActive = true
};

void AddProductPurchasing(DemoPlan plan, DateTime start)
{
    var orders = new List<PurchaseOrder>();
    var receiptAt = start.AddDays(-30);
    var orderedProducts = plan.Products.ToArray();
    var initial = new PurchaseOrder
    {
        Id = StableId("purchase-order-001"), Number = "TB-DEMO-PO-0001", SupplierId = plan.Suppliers[0].Id,
        BranchId = plan.Branch.Id, Status = "Received", CreatedAtUtc = receiptAt.AddDays(-3),
        OrderedAtUtc = receiptAt.AddDays(-2), ExpectedAtUtc = receiptAt, CreatedByUserId = syntheticActorId,
        Revision = 1, Notes = "Opening demo inventory receipt."
    };
    foreach (var product in orderedProducts)
        initial.Lines.Add(new PurchaseOrderLine
        {
            Id = StableId($"purchase-order-001-line-{product.Sku}"), PurchaseOrderId = initial.Id,
            ProductId = product.Id, QuantityOrdered = 90, QuantityReceived = 90,
            UnitCost = decimal.Round(product.UnitPrice * 0.42m, 2)
        });
    orders.Add(initial);

    for (var batch = 0; batch < 4; batch++)
    {
        var created = start.AddDays(85 + batch * 76);
        var purchase = new PurchaseOrder
        {
            Id = StableId($"purchase-order-{batch + 2:D3}"), Number = $"TB-DEMO-PO-{batch + 2:D4}",
            SupplierId = plan.Suppliers[(batch + 1) % plan.Suppliers.Count].Id, BranchId = plan.Branch.Id,
            Status = "Received", CreatedAtUtc = created, OrderedAtUtc = created.AddDays(1),
            ExpectedAtUtc = created.AddDays(7), CreatedByUserId = syntheticActorId,
            Revision = 1, Notes = "Demo seasonal replenishment."
        };
        var batchProducts = orderedProducts.Skip(batch * 9).Take(9);
        foreach (var product in batchProducts)
        {
            var quantity = 12 + batch * 2;
            purchase.Lines.Add(new PurchaseOrderLine
            {
                Id = StableId($"purchase-order-{batch + 2:D3}-line-{product.Sku}"),
                PurchaseOrderId = purchase.Id, ProductId = product.Id,
                QuantityOrdered = quantity, QuantityReceived = quantity,
                UnitCost = decimal.Round(product.UnitPrice * 0.42m, 2)
            });
        }
        orders.Add(purchase);
    }

    plan.PurchaseOrders = orders;
    var stockByProduct = plan.Products.ToDictionary(item => item.Id, _ => 0);
    foreach (var order in orders)
    {
        foreach (var line in order.Lines)
        {
            stockByProduct[line.ProductId] += line.QuantityReceived;
            var product = plan.Products.Single(item => item.Id == line.ProductId);
            var receivedAt = order.ExpectedAtUtc ?? order.CreatedAtUtc;
            plan.InventoryReceipts.Add(new InventoryStockReceipt
            {
                Id = StableId($"inventory-receipt-{order.Number}-{product.Sku}"), BranchId = plan.Branch.Id,
                ProductId = line.ProductId, SupplierId = order.SupplierId, ReceivedByUserId = syntheticActorId,
                Quantity = line.QuantityReceived, Reference = order.Number, ReceivedAtUtc = receivedAt
            });
            plan.InventoryMovements.Add(new InventoryStockMovement
            {
                Id = StableId($"inventory-movement-receipt-{order.Number}-{product.Sku}"),
                OperationId = StableId($"inventory-operation-receipt-{order.Number}-{product.Sku}"),
                Type = "Purchase receipt", BranchId = plan.Branch.Id, ProductId = line.ProductId,
                SupplierId = order.SupplierId, Quantity = line.QuantityReceived,
                QuantityChange = line.QuantityReceived, Reference = order.Number,
                Notes = "Stock received from a synthetic demo purchase order.",
                PerformedByUserId = syntheticActorId, OccurredAtUtc = receivedAt
            });
        }
    }
    plan.ProductStocks = stockByProduct.Select(item => new BranchProductStock
    {
        BranchId = plan.Branch.Id, ProductId = item.Key, QuantityOnHand = item.Value, ReorderLevel = 10
    }).ToList();
}

void AddMaterialPurchasingAndRecipes(DemoPlan plan, DateTime start, DateTime nowUtc,
    IReadOnlyDictionary<string, InventoryMaterial> materialBySku,
    IReadOnlyDictionary<string, MaterialDefinition> definitionBySku,
    IReadOnlyDictionary<Guid, ProductStyle> styleByProduct)
{
    var orders = new List<MaterialPurchaseOrder>();
    var receivedByMaterial = plan.Materials.ToDictionary(item => item.Id, _ => 0m);
    for (var batch = 0; batch < 3; batch++)
    {
        var created = start.AddDays(-35 + batch * 150);
        var order = new MaterialPurchaseOrder
        {
            Id = StableId($"material-po-{batch + 1:D2}"), Number = $"TB-DEMO-MPO-{batch + 1:D3}",
            SupplierId = plan.Suppliers[(batch + 1) % plan.Suppliers.Count].Id, BranchId = plan.Branch.Id,
            Status = "Received", CreatedAtUtc = created, OrderedAtUtc = created.AddDays(1),
            ExpectedAtUtc = created.AddDays(6), CreatedByUserId = syntheticActorId,
            Revision = 1, Notes = batch == 0 ? "Opening demo raw-material receipt." : "Demo raw-material replenishment."
        };
        foreach (var material in plan.Materials)
        {
            var definition = definitionBySku[material.Sku];
            var qty = batch == 0 ? definition.OpeningQuantity : decimal.Round(definition.OpeningQuantity * 0.12m, 3);
            order.Lines.Add(new MaterialPurchaseOrderLine
            {
                Id = StableId($"material-po-{batch + 1:D2}-line-{material.Sku}"),
                PurchaseOrderId = order.Id, MaterialId = material.Id,
                QuantityOrdered = qty, QuantityReceived = qty, UnitCost = definition.UnitCost
            });
            receivedByMaterial[material.Id] += qty;
            plan.MaterialMovements.Add(new MaterialStockMovement
            {
                Id = StableId($"material-movement-receipt-{batch + 1:D2}-{material.Sku}"),
                OperationId = StableId($"material-operation-receipt-{batch + 1:D2}-{material.Sku}"),
                Type = "Purchase receipt", BranchId = plan.Branch.Id, MaterialId = material.Id,
                SupplierId = order.SupplierId, Quantity = qty, QuantityChange = qty,
                Reference = order.Number, Notes = "Raw material received from a synthetic demo purchase order.",
                PerformedByUserId = syntheticActorId, OccurredAtUtc = order.ExpectedAtUtc!.Value
            });
        }
        orders.Add(order);
    }
    plan.MaterialPurchaseOrders = orders;
    plan.MaterialStocks = receivedByMaterial.Select(item => new BranchMaterialStock
    {
        BranchId = plan.Branch.Id, MaterialId = item.Key, QuantityOnHand = item.Value,
        QuantityReserved = 0m, ReorderLevel = 100m
    }).ToList();
    foreach (var material in plan.Materials)
    {
        var materialIndex = plan.Materials.IndexOf(material);
        var supplier = plan.Suppliers[materialIndex % plan.Suppliers.Count];
        plan.SupplierMaterials.Add(new SupplierMaterial
        {
            SupplierId = supplier.Id, MaterialId = material.Id,
            UnitCost = definitionBySku[material.Sku].UnitCost,
            UpdatedAtUtc = start.AddDays(-40)
        });
    }

    var recipes = new List<ProductRecipe>();
    var recipeLines = new Dictionary<Guid, List<(InventoryMaterial Material, decimal Quantity)>>();
    foreach (var product in plan.Products)
    {
        var style = styleByProduct[product.Id];
        var fabric = materialBySku[style.FabricSku];
        var materials = new List<(InventoryMaterial, decimal)>
        {
            (fabric, style.Name.Contains("Hoodie", StringComparison.Ordinal) ? 2.0m : 1.7m),
            (materialBySku["TRIM-THREAD"], 0.08m),
            (materialBySku["PACK-LABEL"], 1m),
            (materialBySku["PACK-POLY"], 1m)
        };
        if (style.HasButtons)
            materials.Add((materialBySku["TRIM-BUTTON"], 5m));
        else if (style.Name.Contains("Pants", StringComparison.Ordinal) || style.Name.Contains("Chino", StringComparison.Ordinal))
            materials.Add((materialBySku["TRIM-ZIPPER"], 1m));

        var recipe = new ProductRecipe
        {
            Id = StableId($"recipe-{product.Sku}"), ProductId = product.Id, Revision = 1,
            CreatedAtUtc = start.AddDays(-34), UpdatedAtUtc = start.AddDays(-34),
            UpdatedByUserId = syntheticActorId, Notes = "Synthetic demo bill of materials."
        };
        foreach (var (material, perUnit) in materials)
            recipe.Lines.Add(new ProductRecipeLine
            {
                Id = StableId($"recipe-line-{product.Sku}-{material.Sku}"),
                ProductRecipeId = recipe.Id, MaterialId = material.Id, QuantityPerUnit = perUnit
            });
        recipes.Add(recipe);
        recipeLines.Add(product.Id, materials);
    }
    plan.Recipes = recipes;
    plan.RecipeMaterials = recipeLines;
}

void AddManufacturing(DemoPlan plan, DateTime start, DateTime nowUtc)
{
    for (var index = 0; index < 30; index++)
    {
        var product = plan.Products[index];
        var created = start.AddDays(10 + index * 10);
        var number = $"TB-DEMO-PROD-{index + 1:D3}";
        var planned = index < 18 ? 12 + index % 5 : 8 + index % 4;
        var completed = index < 18;
        var requested = index is >= 18 and < 24;
        var cancelled = index >= 27;
        var status = completed ? ProductionOrderStatuses.Completed
            : requested ? ProductionOrderStatuses.Requested
            : cancelled ? ProductionOrderStatuses.Cancelled
            : ProductionOrderStatuses.Draft;
        var requestId = requested || completed ? StableId($"material-request-{index + 1:D3}") : (Guid?)null;
        var order = new ProductionOrder
        {
            Id = StableId($"production-order-{index + 1:D3}"), Number = number,
            BranchId = plan.Branch.Id, ProductId = product.Id, RecipeRevision = 1,
            PlannedQuantity = planned, CompletedQuantity = completed ? planned : 0,
            Status = status, CreatedAtUtc = created, CreatedByUserId = syntheticActorId,
            CompletedAtUtc = completed ? created.AddDays(1) : null,
            CompletedByUserId = completed ? syntheticActorId : null, MaterialRequestId = requestId,
            Notes = "Synthetic demo production run.",
            CompletionNotes = completed ? "Finished goods received into Main Branch stock." : string.Empty
        };
        foreach (var (material, perUnit) in plan.RecipeMaterials[product.Id])
        {
            var needed = decimal.Round(perUnit * planned, 3);
            order.Requirements.Add(new ProductionOrderRequirement
            {
                Id = StableId($"production-requirement-{index + 1:D3}-{material.Sku}"),
                ProductionOrderId = order.Id, MaterialId = material.Id,
                MaterialSku = material.Sku, MaterialName = material.Name,
                UnitOfMeasure = material.UnitOfMeasure, QuantityPerUnit = perUnit,
                RequiredQuantity = needed
            });
        }
        plan.ProductionOrders.Add(order);

        if (requestId is Guid materialRequestId)
        {
            var request = new MaterialRequest
            {
                Id = materialRequestId, Number = $"TB-DEMO-MR-{index + 1:D3}",
                BranchId = plan.Branch.Id, ProductionOrderReference = number,
                Status = completed ? "Issued" : "Reserved", CreatedAtUtc = created,
                RequestedByUserId = syntheticActorId,
                FulfilledByUserId = completed ? syntheticActorId : null,
                Notes = completed ? "Materials issued for completed demo production." : "Materials reserved for demo production."
            };
            foreach (var requirement in order.Requirements)
            {
                request.Lines.Add(new MaterialRequestLine
                {
                    Id = StableId($"material-request-line-{index + 1:D3}-{requirement.MaterialSku}"),
                    MaterialRequestId = materialRequestId, MaterialId = requirement.MaterialId,
                    QuantityRequested = requirement.RequiredQuantity,
                    QuantityReserved = completed || requested ? requirement.RequiredQuantity : 0m,
                    QuantityIssued = completed ? requirement.RequiredQuantity : 0m,
                    QuantityReturned = 0m
                });
                var stock = plan.MaterialStocks.Single(item => item.MaterialId == requirement.MaterialId);
                if (completed)
                {
                    stock.QuantityOnHand -= requirement.RequiredQuantity;
                    plan.MaterialMovements.Add(new MaterialStockMovement
                    {
                        Id = StableId($"material-movement-issue-{index + 1:D3}-{requirement.MaterialSku}"),
                        OperationId = StableId($"material-operation-issue-{index + 1:D3}-{requirement.MaterialSku}"),
                        Type = "Issue to production", BranchId = plan.Branch.Id,
                        MaterialId = requirement.MaterialId, Quantity = requirement.RequiredQuantity,
                        QuantityChange = -requirement.RequiredQuantity, Reference = number,
                        Notes = $"Issued for production order {number}.",
                        PerformedByUserId = syntheticActorId, OccurredAtUtc = created.AddDays(1)
                    });
                }
                else if (requested)
                {
                    stock.QuantityReserved += requirement.RequiredQuantity;
                }
            }
            plan.MaterialRequests.Add(request);
        }

        if (completed)
        {
            var productStock = plan.ProductStocks.Single(item => item.ProductId == product.Id);
            productStock.QuantityOnHand += planned;
            plan.InventoryMovements.Add(new InventoryStockMovement
            {
                Id = StableId($"inventory-movement-output-{index + 1:D3}"),
                OperationId = StableId($"inventory-operation-output-{index + 1:D3}"),
                Type = "Production output", BranchId = plan.Branch.Id, ProductId = product.Id,
                Quantity = planned, QuantityChange = planned, Reference = number,
                Notes = $"Finished goods received from production order {number}.",
                PerformedByUserId = syntheticActorId, OccurredAtUtc = created.AddDays(1)
            });
        }
    }
}

void AddSalesAndCrm(DemoPlan plan, DateTime start, DateTime today, IReadOnlyList<Promotion> activePromotions)
{
    var customers = plan.Customers;
    var products = plan.Products;
    var sales = new List<Sale>();
    for (var index = 0; index < 360; index++)
    {
        var date = start.AddDays((int)Math.Round(361d * index / 359d));
        var occurred = date.AddHours(10 + index % 9).AddMinutes((index * 17) % 60);
        var customer = customers[index % customers.Count];
        var firstProduct = products[(index * 7) % products.Count];
        var secondProduct = products[(index * 7 + 11) % products.Count];
        var quantity1 = 1 + index % 2;
        var quantity2 = 1 + (index / 2) % 2;
        var promotion = (index % 6 == 0 && occurred >= activePromotions[0].EffectiveFromUtc &&
            occurred <= activePromotions[0].EffectiveToUtc) ? activePromotions[0] :
            (index % 11 == 0 && activePromotions.Count > 1 && occurred >= activePromotions[1].EffectiveFromUtc &&
             occurred <= activePromotions[1].EffectiveToUtc) ? activePromotions[1] : null;
        var lines = new List<SaleLine>();
        foreach (var (product, quantity) in new[] { (firstProduct, quantity1), (secondProduct, quantity2) })
        {
            var discountPerUnit = promotion is null ? 0m : decimal.Round(
                promotion.DiscountType == Promotion.PercentDiscount
                    ? product.UnitPrice * promotion.DiscountValue / 100m
                    : Math.Min(product.UnitPrice, promotion.DiscountValue), 2);
            lines.Add(new SaleLine
            {
                Id = StableId($"sale-line-{index + 1:D4}-{product.Sku}"), ProductId = product.Id,
                Quantity = quantity, UnitPrice = product.UnitPrice,
                PromotionId = promotion?.Id, PromotionName = promotion?.Name,
                PromotionDiscountPerUnit = discountPerUnit,
                PromotionDiscountAmount = discountPerUnit * quantity,
                LineTotal = product.UnitPrice * quantity
            });
        }
        var subtotal = lines.Sum(item => item.LineTotal);
        var promotionDiscount = lines.Sum(item => item.PromotionDiscountAmount);
        var manualDiscount = promotion is null && index % 13 == 0 ? 100m : 0m;
        var total = subtotal - promotionDiscount - manualDiscount;
        var saleNumber = $"TB-DEMO-SALE-{index + 1:D4}";
        var shiftIndex = Math.Clamp((occurred.Year - plan.CashierShifts[0].OpenedAtUtc.Year) * 12 +
            occurred.Month - plan.CashierShifts[0].OpenedAtUtc.Month, 0, plan.CashierShifts.Count - 1);
        var sale = new Sale
        {
            Id = StableId($"sale-{index + 1:D4}"), SaleNumber = saleNumber,
            BranchId = plan.Branch.Id, CashierShiftId = plan.CashierShifts[shiftIndex].Id,
            CashierUserId = syntheticActorId, CustomerId = customer.Id,
            OccurredAtUtc = occurred, Status = "Completed",
            DiscountAmount = promotionDiscount + manualDiscount,
            DiscountReason = promotion is not null ? $"Promotions: {promotion.Name}" :
                manualDiscount > 0 ? "Demo customer appreciation discount." : string.Empty,
            TotalAmount = total, PromotionDiscountAmount = promotionDiscount,
            Lines = lines
        };
        var paymentMethod = (index % 3) switch
        {
            0 => PaymentMethod.Cash,
            1 => PaymentMethod.Card,
            _ => PaymentMethod.EWallet
        };
        if (index % 7 == 0)
        {
            var cash = decimal.Round(total * 0.65m, 2);
            sale.Payments.Add(new SalePayment
            {
                Id = StableId($"sale-payment-{index + 1:D4}-1"), Method = PaymentMethod.Cash,
                Amount = cash, PaidAtUtc = occurred
            });
            sale.Payments.Add(new SalePayment
            {
                Id = StableId($"sale-payment-{index + 1:D4}-2"), Method = PaymentMethod.EWallet,
                Amount = total - cash, PaidAtUtc = occurred.AddMinutes(1)
            });
        }
        else
        {
            sale.Payments.Add(new SalePayment
            {
                Id = StableId($"sale-payment-{index + 1:D4}-1"), Method = paymentMethod,
                Amount = total, PaidAtUtc = occurred
            });
        }
        sales.Add(sale);
        foreach (var line in lines)
        {
            var stock = plan.ProductStocks.Single(item => item.ProductId == line.ProductId);
            stock.QuantityOnHand -= line.Quantity;
            plan.InventoryMovements.Add(new InventoryStockMovement
            {
                Id = StableId($"inventory-movement-sale-{index + 1:D4}-{line.ProductId:N}"),
                OperationId = StableId($"inventory-operation-sale-{index + 1:D4}-{line.ProductId:N}"),
                Type = "Sale", BranchId = plan.Branch.Id, ProductId = line.ProductId,
                Quantity = line.Quantity, QuantityChange = -line.Quantity, Reference = saleNumber,
                Notes = "Stock reduced by completed synthetic demo sale.",
                PerformedByUserId = syntheticActorId, OccurredAtUtc = occurred
            });
        }
    }
    plan.Sales = sales;

    for (var index = 0; index < 72; index++)
    {
        var customer = customers[(index * 13) % customers.Count];
        var submitted = start.AddDays(5 + index * 5).AddHours(12 + index % 7);
        var isResolved = index % 3 != 0;
        plan.CustomerInteractions.Add(new CustomerInteraction
        {
            Id = StableId($"interaction-{index + 1:D3}"), CustomerId = customer.Id,
            BranchId = index % 5 == 0 ? null : plan.Branch.Id,
            Type = (InteractionType)(index % 3),
            Status = isResolved ? InteractionStatus.Resolved : (index % 2 == 0 ? InteractionStatus.Open : InteractionStatus.InProgress),
            Subject = new[] { "Sizing question", "Order delivery follow-up", "Product quality feedback", "Exchange request" }[index % 4],
            Details = "Synthetic demo interaction for reviewing customer service history.",
            SubmittedAtUtc = submitted, RecordedByUserId = syntheticActorId,
            ResolutionNotes = isResolved ? "Demo case resolved with sizing or order guidance." : string.Empty,
            UpdatedAtUtc = isResolved ? submitted.AddHours(5) : null,
            ResolvedAtUtc = isResolved ? submitted.AddHours(5) : null
        });
    }
}

void AddLoyalty(DemoPlan plan, DateTime nowUtc)
{
    var policy = new LoyaltyPolicy
    {
        Id = StableId("loyalty-policy"), EarningEnabled = true,
        PointsPerCurrencyUnit = 0.25m, MinimumSaleAmount = 100m,
        UpdatedByUserId = syntheticActorId, UpdatedAtUtc = nowUtc.AddDays(-360)
    };
    plan.LoyaltyPolicy = policy;
    var accounts = plan.Customers.ToDictionary(customer => customer.Id, customer => new LoyaltyAccount
    {
        Id = StableId($"loyalty-account-{customer.Id:N}"), CustomerId = customer.Id,
        PointsBalance = 0, CreatedAtUtc = customer.CreatedAtUtc, UpdatedAtUtc = nowUtc
    });
    plan.LoyaltyAccounts = accounts.Values.ToList();
    var rewards = new[]
    {
        new LoyaltyReward { Id = StableId("reward-250"), Name = "Demo ₱100 discount", Description = "Synthetic reward catalogue item.", PointsCost = 250, DiscountAmount = 100m, IsActive = true },
        new LoyaltyReward { Id = StableId("reward-600"), Name = "Demo ₱250 discount", Description = "Synthetic reward catalogue item.", PointsCost = 600, DiscountAmount = 250m, IsActive = true },
        new LoyaltyReward { Id = StableId("reward-1200"), Name = "Demo ₱600 discount", Description = "Synthetic reward catalogue item.", PointsCost = 1200, DiscountAmount = 600m, IsActive = true },
        new LoyaltyReward { Id = StableId("reward-paused"), Name = "Demo paused reward", Description = "Synthetic inactive reward catalogue item.", PointsCost = 900, DiscountAmount = 350m, IsActive = false }
    };
    foreach (var reward in rewards)
    {
        reward.CreatedByUserId = syntheticActorId;
        reward.CreatedAtUtc = nowUtc.AddDays(-180);
        reward.UpdatedAtUtc = nowUtc.AddDays(-10);
    }
    plan.LoyaltyRewards = rewards.ToList();
    var transactions = new List<LoyaltyTransaction>();
    foreach (var sale in plan.Sales.OrderBy(item => item.OccurredAtUtc))
    {
        if (sale.CustomerId is not Guid customerId || sale.TotalAmount < policy.MinimumSaleAmount)
            continue;
        var points = (int)Math.Floor(sale.TotalAmount * policy.PointsPerCurrencyUnit);
        if (points <= 0) continue;
        var account = accounts[customerId];
        account.PointsBalance += points;
        account.UpdatedAtUtc = sale.OccurredAtUtc;
        transactions.Add(new LoyaltyTransaction
        {
            Id = StableId($"loyalty-earned-{sale.Id:N}"), LoyaltyAccountId = account.Id,
            CustomerId = customerId, Type = LoyaltyTransactionType.Earned,
            Points = points, BalanceAfter = account.PointsBalance, Source = "Sale",
            Reference = sale.SaleNumber, Reason = "Points earned from a completed demo sale.",
            SaleId = sale.Id, PerformedByUserId = syntheticActorId, OccurredAtUtc = sale.OccurredAtUtc
        });
    }

    var redeemReward = rewards[0];
    var redeemableCustomers = plan.Customers.Where(customer => accounts[customer.Id].PointsBalance >= redeemReward.PointsCost)
        .Take(45).ToArray();
    for (var index = 0; index < redeemableCustomers.Length; index++)
    {
        var customer = redeemableCustomers[index];
        var account = accounts[customer.Id];
        var created = nowUtc.AddMinutes(-redeemableCustomers.Length + index);
        var claim = new LoyaltyRewardClaim
        {
            Id = StableId($"loyalty-claim-{customer.Id:N}"), CustomerId = customer.Id,
            RewardId = redeemReward.Id, RewardName = redeemReward.Name, PointsCost = redeemReward.PointsCost,
            DiscountAmount = redeemReward.DiscountAmount, Status = LoyaltyRewardClaim.AvailableStatus,
            CreatedAtUtc = created, CreatedByUserId = syntheticActorId
        };
        plan.LoyaltyRewardClaims.Add(claim);
        account.PointsBalance -= redeemReward.PointsCost;
        account.UpdatedAtUtc = created;
        transactions.Add(new LoyaltyTransaction
        {
            Id = StableId($"loyalty-redeemed-{customer.Id:N}"), LoyaltyAccountId = account.Id,
            CustomerId = customer.Id, Type = LoyaltyTransactionType.Redeemed,
            Points = -redeemReward.PointsCost, BalanceAfter = account.PointsBalance,
            Source = "Reward", Reference = redeemReward.Name,
            Reason = "Demo reward redeemed for a customer reward claim.",
            RewardId = redeemReward.Id, RewardClaimId = claim.Id,
            PerformedByUserId = syntheticActorId, OccurredAtUtc = created
        });
    }
    plan.LoyaltyTransactions = transactions;
}

void AddPendingApprovals(DemoPlan plan, DateTime nowUtc)
{
    for (var index = 0; index < 9; index++)
    {
        var sale = plan.Sales[35 + index * 31];
        var requestType = (index % 3) switch
        {
            0 => SaleApprovalRequest.RefundType,
            1 => SaleApprovalRequest.DiscountType,
            _ => SaleApprovalRequest.VoidType
        };
        var firstLine = sale.Lines[0];
        var request = new SaleApprovalRequest
        {
            Id = StableId($"sale-approval-{index + 1:D2}"), Number = $"TB-DEMO-SA-{index + 1:D3}",
            SaleId = sale.Id, BranchId = plan.Branch.Id, RequestType = requestType,
            Status = SaleApprovalRequest.PendingStatus,
            SaleLineId = requestType == SaleApprovalRequest.RefundType ? firstLine.Id : null,
            Quantity = requestType == SaleApprovalRequest.RefundType ? 1 : 0,
            RequestedAmount = requestType == SaleApprovalRequest.VoidType ? 0m :
                requestType == SaleApprovalRequest.RefundType ? decimal.Round(firstLine.UnitPrice * 0.9m, 2) : 75m,
            Reason = index % 2 == 0 ? "Synthetic demo request for customer follow-up." : "Synthetic demo request awaiting owner review.",
            RequestedByUserId = syntheticActorId, RequestedAtUtc = nowUtc.AddDays(-index - 1)
        };
        plan.SaleApprovalRequests.Add(request);
        plan.SaleApprovalEvents.Add(new SaleApprovalRequestEvent
        {
            Id = StableId($"sale-approval-event-{index + 1:D2}-submitted"),
            RequestId = request.Id, EventType = SaleApprovalRequestEvent.SubmittedEvent,
            ActorUserId = syntheticActorId, OccurredAtUtc = request.RequestedAtUtc,
            Note = "Synthetic demo request submitted."
        });
    }
}

void AddHeldSales(DemoPlan plan, DateTime nowUtc)
{
    for (var index = 0; index < 8; index++)
    {
        var customer = plan.Customers[(index * 11) % plan.Customers.Count];
        var held = new HeldSale
        {
            Id = StableId($"held-sale-{index + 1:D2}"), HoldNumber = $"TB-DEMO-HOLD-{index + 1:D3}",
            BranchId = plan.Branch.Id, CashierUserId = syntheticActorId,
            CustomerId = customer.Id, CustomerName = customer.Name,
            CreatedAtUtc = nowUtc.AddDays(-index - 1), Status = "Held"
        };
        var product = plan.Products[(index * 4) % plan.Products.Count];
        held.Lines.Add(new HeldSaleLine
        {
            Id = StableId($"held-sale-line-{index + 1:D2}"), HeldSaleId = held.Id,
            ProductId = product.Id, Quantity = 1 + index % 2
        });
        plan.HeldSales.Add(held);
    }
}

void AddRetentionActions(DemoPlan plan, DateTime nowUtc)
{
    var actionSpecs = new[]
    {
        ("Welcome-back check-in", "New customers", "Customers with one recent purchase", "Planned", "Review first-purchase customers and consider a personal follow-up."),
        ("Repeat customer thank-you", "Repeat customers", "Customers with multiple purchases in the period", "InProgress", "Review purchase history and choose a suitable appreciation offer."),
        ("Lapsed customer review", "At-risk customers", "Customers whose last purchase is outside their usual interval", "Planned", "Use recent purchase history to prioritize a manual follow-up."),
        ("Service recovery follow-up", "Open service cases", "Customers with an unresolved customer service interaction", "Completed", "Review the case and record the chosen resolution."),
        ("Loyalty engagement review", "Loyalty members", "Customers with loyalty activity in the period", "InProgress", "Review point balances and decide whether to share a relevant reward."),
        ("Product feedback follow-up", "Recent feedback", "Customers who submitted product feedback", "Cancelled", "Use feedback to identify a useful customer follow-up.")
    };
    for (var index = 0; index < actionSpecs.Length; index++)
    {
        var spec = actionSpecs[index];
        var created = nowUtc.AddDays(-45 + index * 4);
        var action = new RetentionAction
        {
            Id = StableId($"retention-action-{index + 1:D2}"), Name = spec.Item1,
            TargetSegment = spec.Item2, TargetDescription = spec.Item3,
            Scope = RetentionAction.CompanyScope, BranchId = null,
            SourceInsight = $"Synthetic CRM demo insight: {spec.Item3}.", PlannedAction = spec.Item5,
            StartDateUtc = created.Date, DueDateUtc = created.Date.AddDays(14 + index),
            ResponsibleTeam = "Customer Service", Status = spec.Item4,
            OutcomeNotes = spec.Item4 == RetentionAction.CompletedStatus
                ? "Demo outcome recorded; next steps remain based on staff judgment." : string.Empty,
            CreatedByUserId = syntheticActorId, CreatedAtUtc = created,
            UpdatedAtUtc = created.AddDays(spec.Item4 == RetentionAction.PlannedStatus ? 0 : 3),
            CompletedAtUtc = spec.Item4 == RetentionAction.CompletedStatus ? created.AddDays(3) : null
        };
        foreach (var customer in plan.Customers.Skip(index * 9).Take(12))
            action.Customers.Add(new RetentionActionCustomer
            {
                RetentionActionId = action.Id, CustomerId = customer.Id
            });
        action.Events.Add(new RetentionActionEvent
        {
            Id = StableId($"retention-event-{index + 1:D2}-created"),
            RetentionActionId = action.Id, EventType = RetentionActionEvent.CreatedEvent,
            ToStatus = RetentionAction.PlannedStatus, ActorUserId = syntheticActorId,
            OccurredAtUtc = created, Note = "Synthetic demo plan created from CRM insight."
        });
        if (spec.Item4 != RetentionAction.PlannedStatus)
            action.Events.Add(new RetentionActionEvent
            {
                Id = StableId($"retention-event-{index + 1:D2}-status"),
                RetentionActionId = action.Id, EventType = RetentionActionEvent.StatusChangedEvent,
                FromStatus = RetentionAction.PlannedStatus, ToStatus = spec.Item4,
                ActorUserId = syntheticActorId, OccurredAtUtc = created.AddDays(3),
                Note = "Synthetic demo status history."
            });
        plan.RetentionActions.Add(action);
    }
}

async Task AddPlanAsync(TenantDbContext db, DemoPlan plan)
{
    if (plan.CreateBranch)
        db.Branches.Add(plan.Branch);
    db.Suppliers.AddRange(plan.Suppliers);
    db.Products.AddRange(plan.Products);
    db.Customers.AddRange(plan.Customers);
    db.InventoryMaterials.AddRange(plan.Materials);
    db.Promotions.AddRange(plan.Promotions);
    db.CashierShifts.AddRange(plan.CashierShifts);
    db.SupplierProducts.AddRange(plan.SupplierProducts);
    db.PurchaseOrders.AddRange(plan.PurchaseOrders);
    db.InventoryStockReceipts.AddRange(plan.InventoryReceipts);
    db.InventoryStockMovements.AddRange(plan.InventoryMovements);
    db.BranchProductStocks.AddRange(plan.ProductStocks);
    db.SupplierMaterials.AddRange(plan.SupplierMaterials);
    db.MaterialPurchaseOrders.AddRange(plan.MaterialPurchaseOrders);
    db.MaterialStockMovements.AddRange(plan.MaterialMovements);
    db.BranchMaterialStocks.AddRange(plan.MaterialStocks);
    db.ProductRecipes.AddRange(plan.Recipes);
    db.MaterialRequests.AddRange(plan.MaterialRequests);
    db.ProductionOrders.AddRange(plan.ProductionOrders);
    db.CustomerInteractions.AddRange(plan.CustomerInteractions);
    db.LoyaltyPolicies.Add(plan.LoyaltyPolicy);
    db.LoyaltyRewards.AddRange(plan.LoyaltyRewards);
    db.LoyaltyAccounts.AddRange(plan.LoyaltyAccounts);
    db.LoyaltyRewardClaims.AddRange(plan.LoyaltyRewardClaims);
    db.LoyaltyTransactions.AddRange(plan.LoyaltyTransactions);
    db.Sales.AddRange(plan.Sales);
    db.SaleApprovalRequests.AddRange(plan.SaleApprovalRequests);
    db.SaleApprovalRequestEvents.AddRange(plan.SaleApprovalEvents);
    db.HeldSales.AddRange(plan.HeldSales);
    db.RetentionActions.AddRange(plan.RetentionActions);
    await db.SaveChangesAsync();
}

void PrintPreview(string tenantCode, string companyName, string actualDatabase, DemoPlan plan, bool apply)
{
    Console.WriteLine($"Target company: {companyName} ({tenantCode}; {actualDatabase})");
    Console.WriteLine($"Mode: {(apply ? "APPLY" : "PREVIEW ONLY")}");
    Console.WriteLine($"Catalog: {plan.Products.Count} products, {plan.Suppliers.Count} suppliers, {plan.Materials.Count} raw materials, {plan.Customers.Count} synthetic customers.");
    Console.WriteLine($"Sales: {plan.Sales.Count} sales, {plan.Sales.Sum(item => item.Lines.Count)} sale lines, {plan.Sales.Sum(item => item.Payments.Count)} payments.");
    Console.WriteLine($"Inventory/purchasing: {plan.PurchaseOrders.Count} product POs, {plan.InventoryReceipts.Count} product receipts, {plan.MaterialPurchaseOrders.Count} material POs.");
    Console.WriteLine($"Manufacturing: {plan.Recipes.Count} recipes, {plan.ProductionOrders.Count} production orders, {plan.MaterialRequests.Count} material requests.");
    Console.WriteLine($"CRM/loyalty: {plan.CustomerInteractions.Count} interactions, {plan.LoyaltyRewards.Count} rewards, {plan.LoyaltyRewardClaims.Count} available reward claims, {plan.LoyaltyTransactions.Count} loyalty ledger entries.");
    Console.WriteLine($"Other demo records: {plan.Promotions.Count} promotions, {plan.RetentionActions.Count} retention plans, {plan.SaleApprovalRequests.Count} pending sale approvals, {plan.HeldSales.Count} held sales.");
    Console.WriteLine($"Data period: {plan.Sales.Min(item => item.OccurredAtUtc):yyyy-MM-dd} to {plan.Sales.Max(item => item.OccurredAtUtc):yyyy-MM-dd} UTC.");
    if (plan.ProductStocks.Any(item => item.QuantityOnHand < 0) ||
        plan.MaterialStocks.Any(item => item.QuantityOnHand < 0 || item.QuantityReserved < 0))
        throw new InvalidOperationException("The planned stock balances are invalid; refusing to continue.");
}

sealed record AppSettings(Dictionary<string, string> ConnectionStrings);
sealed record ProductStyle(string Name, string Category, string FabricName, decimal Price, bool HasButtons)
{
    public string FabricSku => FabricName switch
    {
        "Cotton jersey" => "FAB-JERSEY",
        "Cotton pique" => "FAB-PIQUE",
        "Fleece" => "FAB-FLEECE",
        "Denim" => "FAB-DENIM",
        "Linen" => "FAB-LINEN",
        "Cotton twill" => "FAB-TWILL",
        _ => throw new ArgumentOutOfRangeException(nameof(FabricName))
    };
}
sealed record MaterialDefinition(string Sku, string Name, string Unit, decimal OpeningQuantity, decimal UnitCost);

sealed class DemoPlan
{
    public Branch Branch { get; set; } = new();
    public bool CreateBranch { get; set; }
    public List<Supplier> Suppliers { get; set; } = [];
    public List<Product> Products { get; set; } = [];
    public List<SupplierProduct> SupplierProducts { get; set; } = [];
    public List<Customer> Customers { get; set; } = [];
    public List<InventoryMaterial> Materials { get; set; } = [];
    public List<Promotion> Promotions { get; set; } = [];
    public List<CashierShift> CashierShifts { get; set; } = [];
    public List<PurchaseOrder> PurchaseOrders { get; set; } = [];
    public List<InventoryStockReceipt> InventoryReceipts { get; set; } = [];
    public List<InventoryStockMovement> InventoryMovements { get; set; } = [];
    public List<BranchProductStock> ProductStocks { get; set; } = [];
    public List<MaterialPurchaseOrder> MaterialPurchaseOrders { get; set; } = [];
    public List<MaterialStockMovement> MaterialMovements { get; set; } = [];
    public List<BranchMaterialStock> MaterialStocks { get; set; } = [];
    public List<SupplierMaterial> SupplierMaterials { get; set; } = [];
    public List<ProductRecipe> Recipes { get; set; } = [];
    public Dictionary<Guid, List<(InventoryMaterial Material, decimal Quantity)>> RecipeMaterials { get; set; } = [];
    public List<ProductionOrder> ProductionOrders { get; set; } = [];
    public List<MaterialRequest> MaterialRequests { get; set; } = [];
    public List<Sale> Sales { get; set; } = [];
    public List<CustomerInteraction> CustomerInteractions { get; set; } = [];
    public LoyaltyPolicy LoyaltyPolicy { get; set; } = new();
    public List<LoyaltyAccount> LoyaltyAccounts { get; set; } = [];
    public List<LoyaltyReward> LoyaltyRewards { get; set; } = [];
    public List<LoyaltyRewardClaim> LoyaltyRewardClaims { get; set; } = [];
    public List<LoyaltyTransaction> LoyaltyTransactions { get; set; } = [];
    public List<SaleApprovalRequest> SaleApprovalRequests { get; set; } = [];
    public List<SaleApprovalRequestEvent> SaleApprovalEvents { get; set; } = [];
    public List<HeldSale> HeldSales { get; set; } = [];
    public List<RetentionAction> RetentionActions { get; set; } = [];
}
