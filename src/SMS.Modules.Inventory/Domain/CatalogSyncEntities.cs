namespace SMS.Modules.Inventory.Domain;

internal static class CatalogSyncStatus
{
    public const string Queued = "Queued";
    public const string Running = "Running";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
}

/// <summary>
/// One run of the super admin's sync of catalog products into an organization. A platform record: it names the target
/// organization but is not one of its rows.
/// </summary>
internal class CatalogSyncRun
{
    public int Id { get; set; }
    public Guid TargetOrganizationId { get; set; }
    public int CatalogCategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    /// <summary>What was chosen (JSON of the request's filters).</summary>
    public string Selection { get; set; } = "{}";
    public string Status { get; set; } = CatalogSyncStatus.Queued;
    public int Total { get; set; }
    public int Processed { get; set; }
    public int Created { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Skipped { get; set; }
    /// <summary>The first messages of what was skipped or went wrong (JSON array).</summary>
    public string? Messages { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public int RequestedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
}
