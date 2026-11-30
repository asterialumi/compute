using System.Globalization;
using System.Text.Json;
using Compute.Models;

namespace Compute.Services;

public sealed record CombinedResult(
    bool HasResult,
    bool IsPartial,
    string SummaryText,
    string? RawValue,
    int DistinctVolunteers,
    TimeSpan? TotalElapsed);

public static class ResultCombiner
{
    public static CombinedResult Combine(Job job, IReadOnlyList<WorkChunk> chunks)
    {
        var doneChunks = chunks.Where(c => c.Status == "done").ToList();
        bool isPartial = chunks.Count == 0 || doneChunks.Count < chunks.Count;

        int distinctVolunteers = chunks
            .Where(c => !string.IsNullOrWhiteSpace(c.VolunteerLabel))
            .Select(c => c.VolunteerLabel!)
            .Distinct(StringComparer.Ordinal)
            .Count();

        TimeSpan? elapsed = null;
        var claimedTimes = chunks.Where(c => c.ClaimedAt.HasValue).Select(c => c.ClaimedAt!.Value).ToList();
        var completedTimes = doneChunks.Where(c => c.CompletedAt.HasValue).Select(c => c.CompletedAt!.Value).ToList();
        if (claimedTimes.Count > 0 && completedTimes.Count > 0)
        {
            var firstClaim = claimedTimes.Min();
            var lastComplete = completedTimes.Max();
            if (lastComplete >= firstClaim)
            {
                elapsed = lastComplete - firstClaim;
            }
        }

        return job.JobType switch
        {
            "count_primes" => CombineCountPrimes(doneChunks, isPartial, distinctVolunteers, elapsed),
            "collatz_longest" => CombineCollatzLongest(doneChunks, isPartial, distinctVolunteers, elapsed),
            _ => new CombinedResult(false, isPartial, "Unsupported job type.", null, distinctVolunteers, elapsed)
        };
    }

    private static CombinedResult CombineCountPrimes(
        IReadOnlyList<WorkChunk> doneChunks,
        bool isPartial,
        int distinctVolunteers,
        TimeSpan? elapsed)
    {
        if (doneChunks.Count == 0)
        {
            return new CombinedResult(false, isPartial, "Waiting for completed chunks...", null, distinctVolunteers, elapsed);
        }

        long totalPrimes = 0;
        foreach (var chunk in doneChunks)
        {
            if (long.TryParse(chunk.ResultData?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            {
                totalPrimes += count;
            }
        }

        return new CombinedResult(
            true,
            isPartial,
            $"{totalPrimes:N0} primes",
            totalPrimes.ToString(CultureInfo.InvariantCulture),
            distinctVolunteers,
            elapsed);
    }

    private static CombinedResult CombineCollatzLongest(
        IReadOnlyList<WorkChunk> doneChunks,
        bool isPartial,
        int distinctVolunteers,
        TimeSpan? elapsed)
    {
        if (doneChunks.Count == 0)
        {
            return new CombinedResult(false, isPartial, "Waiting for completed chunks...", null, distinctVolunteers, elapsed);
        }

        long bestN = 0;
        long bestSteps = -1;

        foreach (var chunk in doneChunks)
        {
            if (string.IsNullOrWhiteSpace(chunk.ResultData)) continue;
            try
            {
                using var doc = JsonDocument.Parse(chunk.ResultData);
                var root = doc.RootElement;
                if (!root.TryGetProperty("n", out var nEl) || !root.TryGetProperty("steps", out var stepsEl)) continue;
                long n = nEl.GetInt64();
                long steps = stepsEl.GetInt64();
                if (steps > bestSteps || (steps == bestSteps && n < bestN))
                {
                    bestSteps = steps;
                    bestN = n;
                }
            }
            catch { /* skip malformed */ }
        }

        if (bestSteps < 0)
        {
            return new CombinedResult(false, isPartial, "No valid results yet.", null, distinctVolunteers, elapsed);
        }

        var summary = $"n = {bestN:N0}  ({bestSteps:N0} steps)";
        var raw = JsonSerializer.Serialize(new { n = bestN, steps = bestSteps });
        return new CombinedResult(true, isPartial, summary, raw, distinctVolunteers, elapsed);
    }
}
