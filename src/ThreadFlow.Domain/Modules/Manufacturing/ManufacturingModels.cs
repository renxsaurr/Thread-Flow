namespace ThreadFlow.Domain.Modules.Manufacturing;

/// <summary>
/// The raw materials and quantities needed to make one unit of a finished product.
/// A product has at most one current recipe; every explicit save raises <see cref="Revision"/>.
/// </summary>
public sealed class ProductRecipe
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public int Revision { get; set; } = 1;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? UpdatedByUserId { get; set; }
    public string Notes { get; set; } = string.Empty;
    public List<ProductRecipeLine> Lines { get; set; } = [];
}

/// <summary>One material consumed per finished unit, expressed in the material's unit of measure.</summary>
public sealed class ProductRecipeLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductRecipeId { get; set; }
    public Guid MaterialId { get; set; }
    public decimal QuantityPerUnit { get; set; }
}

/// <summary>
/// A run that turns raw materials into a finished product at a branch. The requirements are a
/// snapshot of the recipe at creation time, so later recipe edits never rewrite an existing order.
/// </summary>
public sealed class ProductionOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = string.Empty;
    public Guid BranchId { get; set; }
    public Guid ProductId { get; set; }
    public int RecipeRevision { get; set; }
    public int PlannedQuantity { get; set; }
    public int CompletedQuantity { get; set; }
    public string Status { get; set; } = ProductionOrderStatuses.Draft;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public Guid? CompletedByUserId { get; set; }
    public Guid? MaterialRequestId { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string CompletionNotes { get; set; } = string.Empty;
    public List<ProductionOrderRequirement> Requirements { get; set; } = [];
}

/// <summary>
/// A material requirement frozen onto a production order: the per-unit recipe quantity, the
/// calculated quantity for the planned output, and the material labels as they were at that time.
/// </summary>
public sealed class ProductionOrderRequirement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductionOrderId { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialSku { get; set; } = string.Empty;
    public string MaterialName { get; set; } = string.Empty;
    public string UnitOfMeasure { get; set; } = string.Empty;
    public decimal QuantityPerUnit { get; set; }
    public decimal RequiredQuantity { get; set; }
}

public static class ProductionOrderStatuses
{
    /// <summary>Requirements are calculated; materials have not been requested yet.</summary>
    public const string Draft = "Draft";

    /// <summary>A linked material request is waiting for Inventory/Purchasing to reserve and issue.</summary>
    public const string Requested = "Requested";

    /// <summary>Finished output was added to branch stock. Completion cannot run twice.</summary>
    public const string Completed = "Completed";

    public const string Cancelled = "Cancelled";
}
