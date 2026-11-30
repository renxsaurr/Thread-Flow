namespace ThreadFlow.Domain.Modules.Inventory;

/// <summary>A non-sellable stock item used to make finished products.</summary>
public sealed class InventoryMaterial
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string UnitOfMeasure { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class BranchMaterialStock
{
    public Guid BranchId { get; set; }
    public Guid MaterialId { get; set; }
    public decimal QuantityOnHand { get; set; }
    public decimal QuantityReserved { get; set; }
    public decimal ReorderLevel { get; set; }
}

public sealed class SupplierMaterial
{
    public Guid SupplierId { get; set; }
    public Guid MaterialId { get; set; }
    public decimal UnitCost { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class MaterialPurchaseOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public Guid SupplierId { get; set; }
    public Guid BranchId { get; set; }
    public string Status { get; set; } = "Draft";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExpectedAtUtc { get; set; }
    public DateTime? OrderedAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string Notes { get; set; } = string.Empty;

    /// <summary>Incremented on every edit so an approval only covers the contents it reviewed.</summary>
    public int Revision { get; set; }
    public List<MaterialPurchaseOrderLine> Lines { get; set; } = [];
}

public sealed class MaterialPurchaseOrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PurchaseOrderId { get; set; }
    public Guid MaterialId { get; set; }
    public decimal QuantityOrdered { get; set; }
    public decimal QuantityReceived { get; set; }
    public decimal UnitCost { get; set; }
}

public sealed class MaterialRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public Guid BranchId { get; set; }
    public string ProductionOrderReference { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? RequestedByUserId { get; set; }
    public Guid? FulfilledByUserId { get; set; }
    public string Notes { get; set; } = string.Empty;
    public List<MaterialRequestLine> Lines { get; set; } = [];
}

public sealed class MaterialRequestLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MaterialRequestId { get; set; }
    public Guid MaterialId { get; set; }
    public decimal QuantityRequested { get; set; }
    public decimal QuantityReserved { get; set; }
    public decimal QuantityIssued { get; set; }
    public decimal QuantityReturned { get; set; }
}

public sealed class MaterialStockMovement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OperationId { get; set; } = Guid.NewGuid();
    public string Type { get; set; } = string.Empty;
    public Guid BranchId { get; set; }
    public Guid MaterialId { get; set; }
    public Guid? SupplierId { get; set; }
    public decimal Quantity { get; set; }
    public decimal QuantityChange { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public Guid? PerformedByUserId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
