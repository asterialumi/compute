using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Compute.Models;

[Table("online_volunteers")]
public class OnlineVolunteers : BaseModel
{
    [Column("online_count")]
    public int OnlineCount { get; set; }
}
