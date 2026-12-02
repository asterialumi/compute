using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Compute.Models;

/// <summary>
/// Read-only projection backed by public.job_overview (chunk counts, last activity, and derived display_status).
/// Writes must still target Job (public.jobs).
/// </summary>
[Table("job_overview")]
public class JobOverview : BaseModel
{
    [PrimaryKey("id", false)]
    public long Id { get; set; }

    [Column("title")]
    public string Title { get; set; } = "";

    [Column("job_type")]
    public string JobType { get; set; } = "count_primes";

    [Column("job_params")]
    public string? JobParams { get; set; }

    [Column("input_range")]
    public string InputRange { get; set; } = "";

    [Column("max_file_size_mb")]
    public decimal? MaxFileSizeMb { get; set; }

    [Column("output_format")]
    public string OutputFormat { get; set; } = "json";

    [Column("status")]
    public string Status { get; set; } = "open";

    [Column("deleted_at")]
    public DateTime? DeletedAt { get; set; }

    [Column("archived_at")]
    public DateTime? ArchivedAt { get; set; }

    [Column("owner_label")]
    public string? OwnerLabel { get; set; }

    [Column("completed_at")]
    public DateTime? CompletedAt { get; set; }

    [Column("restored_at")]
    public DateTime? RestoredAt { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }

    [Column("total_chunks")]
    public int TotalChunks { get; set; }

    [Column("done_chunks")]
    public int DoneChunks { get; set; }

    [Column("running_chunks")]
    public int RunningChunks { get; set; }

    [Column("pending_chunks")]
    public int PendingChunks { get; set; }

    [Column("last_activity_at")]
    public DateTime LastActivityAt { get; set; }

    [Column("idle_seconds")]
    public int IdleSeconds { get; set; }

    [Column("display_status")]
    public string DisplayStatus { get; set; } = "open";

    public Job ToJob() => new()
    {
        Id = Id,
        Title = Title,
        JobType = JobType,
        JobParams = JobParams,
        InputRange = InputRange,
        MaxFileSizeMb = MaxFileSizeMb,
        OutputFormat = OutputFormat,
        Status = Status,
        DeletedAt = DeletedAt,
        ArchivedAt = ArchivedAt,
        OwnerLabel = OwnerLabel,
        CompletedAt = CompletedAt,
        RestoredAt = RestoredAt,
        CreatedAt = CreatedAt
    };
}
