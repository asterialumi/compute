using Compute.Models;

namespace Compute.Services;

public sealed record JobLifecycleResult(bool Succeeded, string Message);

/// <summary>
/// Owner-checked Archive, Restore, and Soft Delete mutations on public.jobs.
/// Ownership is cosmetic (localStorage volunteer ID) and relies on conditional WHERE updates.
/// </summary>
public sealed class JobLifecycleService
{
    private readonly Supabase.Client _db;

    public JobLifecycleService(Supabase.Client db)
    {
        _db = db;
    }

    public async Task<JobLifecycleResult> ArchiveJobAsync(long jobId, string ownerLabel)
    {
        if (string.IsNullOrWhiteSpace(ownerLabel))
        {
            return new JobLifecycleResult(false, "Missing volunteer identity; cannot verify ownership.");
        }

        // Archive guard: re-check fresh job_overview row right before updating so active in_progress jobs are blocked.
        var freshRes = await _db.From<JobOverview>()
            .Where(j => j.Id == jobId && j.DeletedAt == null && j.ArchivedAt == null)
            .Range(0, 0)
            .Get();

        var fresh = freshRes.Models.FirstOrDefault();
        if (fresh == null)
        {
            return new JobLifecycleResult(false, $"Job #{jobId} was not found or is already archived.");
        }

        if (!string.Equals(fresh.OwnerLabel, ownerLabel, StringComparison.Ordinal))
        {
            return new JobLifecycleResult(false, $"Only the job owner ({fresh.OwnerLabel ?? "unknown"}) can archive job #{jobId}.");
        }

        if (fresh.DisplayStatus == "in_progress")
        {
            return new JobLifecycleResult(false, $"Job #{jobId} is actively in progress and cannot be archived until it completes or becomes idle.");
        }

        var res = await _db.From<Job>()
            .Where(j => j.Id == jobId && j.OwnerLabel == ownerLabel && j.ArchivedAt == null && j.DeletedAt == null)
            .Set(j => j.ArchivedAt!, DateTime.UtcNow)
            .Update();

        if (res.Models.Count == 0)
        {
            return new JobLifecycleResult(false, $"Could not archive job #{jobId}; its state changed before updating.");
        }

        return new JobLifecycleResult(true, $"Archived job #{jobId}.");
    }

    public async Task<JobLifecycleResult> RestoreJobAsync(long jobId, string ownerLabel)
    {
        if (string.IsNullOrWhiteSpace(ownerLabel))
        {
            return new JobLifecycleResult(false, "Missing volunteer identity; cannot verify ownership.");
        }

        var res = await _db.From<Job>()
            .Where(j => j.Id == jobId && j.OwnerLabel == ownerLabel && j.ArchivedAt != null && j.DeletedAt == null)
            .Set(j => j.ArchivedAt!, null!)
            .Set(j => j.RestoredAt!, DateTime.UtcNow)
            .Update();

        if (res.Models.Count == 0)
        {
            return new JobLifecycleResult(false, $"Could not restore job #{jobId}; check ownership or archive state.");
        }

        return new JobLifecycleResult(true, $"Restored job #{jobId} to Active.");
    }

    public async Task<JobLifecycleResult> DeleteJobAsync(long jobId, string ownerLabel)
    {
        if (string.IsNullOrWhiteSpace(ownerLabel))
        {
            return new JobLifecycleResult(false, "Missing volunteer identity; cannot verify ownership.");
        }

        var res = await _db.From<Job>()
            .Where(j => j.Id == jobId && j.OwnerLabel == ownerLabel && j.ArchivedAt != null && j.DeletedAt == null)
            .Set(j => j.DeletedAt!, DateTime.UtcNow)
            .Update();

        if (res.Models.Count == 0)
        {
            return new JobLifecycleResult(false, $"Could not delete job #{jobId}; only archived jobs owned by you can be deleted.");
        }

        return new JobLifecycleResult(true, $"Deleted job #{jobId}.");
    }
}
