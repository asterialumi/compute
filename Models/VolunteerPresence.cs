using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace Compute.Models;

[Table("volunteer_presence")]
public class VolunteerPresence : BaseModel
{
    [PrimaryKey("volunteer_label", true)]
    public string VolunteerLabel { get; set; } = "";

    [Column("last_seen", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTime? LastSeen { get; set; }
}
