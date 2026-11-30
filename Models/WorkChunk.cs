using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Compute.Models;

[Table("work_chunks")]
public class WorkChunk : BaseModel
{
    [PrimaryKey("id", false)]
    public long Id { get; set; }

    [Column("job_id")]
    public long JobId { get; set; }

    [Column("chunk_index")]
    public int ChunkIndex { get; set; }

    [Column("input_slice")]
    public string InputSlice { get; set; } = "";

    [Column("status")]
    public string Status { get; set; } = "pending";

    [Column("result_data")]
    public string? ResultData { get; set; }

    [Column("volunteer_label")]
    public string? VolunteerLabel { get; set; }

    [Column("claimed_at")]
    public DateTime? ClaimedAt { get; set; }

    [Column("completed_at")]
    public DateTime? CompletedAt { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
