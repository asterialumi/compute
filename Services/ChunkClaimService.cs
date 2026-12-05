using Compute.Models;
using static Supabase.Postgrest.Constants;

namespace Compute.Services;

public sealed class ChunkClaimService
{
    private static readonly TimeSpan StaleClaimAge = TimeSpan.FromMinutes(2);
    private const int MaxClaimAttempts = 5;

    /// <summary>Job types the built-in Web Worker supports. Add here when adding a new type.</summary>
    public static readonly IReadOnlySet<string> SupportedJobTypes =
        new HashSet<string>(StringComparer.Ordinal) { "count_primes", "collatz_longest", "hash_search", "n_queens" };

    private readonly Supabase.Client _db;

    public ChunkClaimService(Supabase.Client db)
    {
        _db = db;
    }

    /// <summary>
    /// Loads either the requested non-archived, non-deleted job or the oldest active open/in_progress job
    /// whose type the built-in worker supports.
    /// </summary>
    public async Task<Job?> GetTargetJobAsync(long? requestedJobId)
    {
        if (requestedJobId.HasValue)
        {
            var res = await _db.From<Job>()
                .Where(j => j.Id == requestedJobId.Value && j.DeletedAt == null && j.ArchivedAt == null)
                .Range(0, 0)
                .Get();
            var job = res.Models.FirstOrDefault();
            // Silently return null for unsupported job types so the volunteer doesn't hang.
            if (job != null && !SupportedJobTypes.Contains(job.JobType ?? ""))
                return null;
            return job;
        }

        // Fetch a small batch of open jobs and pick the first supported one.
        var openRes = await _db.From<Job>()
            .Where(j => j.DeletedAt == null && j.ArchivedAt == null && (j.Status == "open" || j.Status == "in_progress"))
            .Order(j => j.CreatedAt, Ordering.Ascending)
            .Range(0, 9)
            .Get();

        return openRes.Models.FirstOrDefault(j => SupportedJobTypes.Contains(j.JobType ?? ""));
    }

    /// <summary>
    /// Atomically claims one pending chunk (or reclaims a stale running chunk) using conditional updates.
    /// Returns null if the job was archived/deleted or no claimable chunks exist.
    /// </summary>
    public async Task<WorkChunk?> ClaimNextChunkAsync(long jobId, string volunteerLabel)
    {
        // Guard: volunteers must never claim chunks from an archived or deleted job.
        var jobCheck = await _db.From<Job>()
            .Where(j => j.Id == jobId && j.DeletedAt == null && j.ArchivedAt == null)
            .Range(0, 0)
            .Get();
        if (jobCheck.Models.Count == 0)
        {
            return null;
        }

        for (int attempt = 0; attempt < MaxClaimAttempts; attempt++)
        {
            var pendingRes = await _db.From<WorkChunk>()
                .Where(c => c.JobId == jobId && c.Status == "pending")
                .Order(c => c.ChunkIndex, Ordering.Ascending)
                .Range(0, 2)
                .Get();

            if (pendingRes.Models.Count > 0)
            {
                var pick = pendingRes.Models[Random.Shared.Next(pendingRes.Models.Count)];
                var claimRes = await _db.From<WorkChunk>()
                    .Where(c => c.Id == pick.Id && c.Status == "pending")
                    .Set(c => c.Status, "running")
                    .Set(c => c.VolunteerLabel!, volunteerLabel)
                    .Set(c => c.ClaimedAt!, DateTime.UtcNow)
                    .Update();

                var claimed = claimRes.Models.FirstOrDefault();
                if (claimed != null)
                {
                    await _db.From<Job>()
                        .Where(j => j.Id == jobId && j.Status == "open")
                        .Set(j => j.Status, "in_progress")
                        .Update();

                    return claimed;
                }

                continue;
            }

            var staleCutoff = DateTime.UtcNow.Subtract(StaleClaimAge);
            var staleRes = await _db.From<WorkChunk>()
                .Where(c => c.JobId == jobId && c.Status == "running" && c.ClaimedAt != null && c.ClaimedAt < staleCutoff)
                .Order(c => c.ClaimedAt!, Ordering.Ascending)
                .Range(0, 0)
                .Get();

            var stale = staleRes.Models.FirstOrDefault();
            if (stale == null)
            {
                return null;
            }

            var reclaimRes = await _db.From<WorkChunk>()
                .Where(c => c.Id == stale.Id && c.Status == "running" && c.ClaimedAt == stale.ClaimedAt)
                .Set(c => c.Status, "running")
                .Set(c => c.VolunteerLabel!, volunteerLabel)
                .Set(c => c.ClaimedAt!, DateTime.UtcNow)
                .Update();

            var reclaimed = reclaimRes.Models.FirstOrDefault();
            if (reclaimed != null)
            {
                return reclaimed;
            }
        }

        return null;
    }

    /// <summary>
    /// Conditionally submits a chunk result and marks the job completed if no non-done chunks remain.
    /// Returns false if the chunk was already reclaimed by another volunteer.
    /// </summary>
    public async Task<bool> SubmitResultAsync(WorkChunk chunk, string volunteerLabel, string resultData)
    {
        var submitRes = await _db.From<WorkChunk>()
            .Where(c => c.Id == chunk.Id && c.Status == "running" && c.VolunteerLabel == volunteerLabel)
            .Set(c => c.Status, "done")
            .Set(c => c.ResultData!, resultData)
            .Set(c => c.CompletedAt!, DateTime.UtcNow)
            .Update();

        if (submitRes.Models.Count == 0)
        {
            return false;
        }

        var remaining = await _db.From<WorkChunk>()
            .Where(c => c.JobId == chunk.JobId && c.Status != "done")
            .Count(CountType.Exact);

        if (remaining == 0)
        {
            // Stamp completed_at only if not already set so existing completion timestamps are preserved.
            var completeRes = await _db.From<Job>()
                .Where(j => j.Id == chunk.JobId && j.Status != "completed" && j.CompletedAt == null)
                .Set(j => j.Status, "completed")
                .Set(j => j.CompletedAt!, DateTime.UtcNow)
                .Update();

            if (completeRes.Models.Count == 0)
            {
                await _db.From<Job>()
                    .Where(j => j.Id == chunk.JobId && j.Status != "completed")
                    .Set(j => j.Status, "completed")
                    .Update();
            }
        }

        return true;
    }

    /// <summary>
    /// Releases a running chunk back to pending when a volunteer presses Stop or navigates away.
    /// If the update fails (or the browser tab closes), the 2-minute stale-claim rule is the fallback.
    /// </summary>
    public async Task<bool> ReleaseChunkAsync(long chunkId, string volunteerLabel)
    {
        if (string.IsNullOrWhiteSpace(volunteerLabel)) return false;

        try
        {
            var res = await _db.From<WorkChunk>()
                .Where(c => c.Id == chunkId && c.Status == "running" && c.VolunteerLabel == volunteerLabel)
                .Set(c => c.Status, "pending")
                .Set(c => c.VolunteerLabel!, null!)
                .Set(c => c.ClaimedAt!, null!)
                .Update(cancellationToken: CancellationToken.None);

            if (res.Models.Count == 0)
            {
                Console.WriteLine($"ReleaseChunkAsync: 0 rows updated for chunk {chunkId} (volunteer {volunteerLabel}).");
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ReleaseChunkAsync failed for chunk {chunkId}: {ex}");
            // Ignore quietly in the UI; the 2-minute stale-claim rule in ClaimNextChunkAsync is the fallback.
            return false;
        }
    }
}
