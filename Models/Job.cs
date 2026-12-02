using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Compute.Models;

[Table("jobs")]
public class Job : BaseModel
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
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
