using System.Globalization;
using System.Text.Json;
using Compute.Models;

namespace Compute.Services;

public sealed record ResultVerification(string? Hex, bool HashMatch, bool PrefixMatch, string? Error);

public sealed record CombinedResult(
    bool HasResult,
    bool IsPartial,
    string SummaryText,
    string? RawValue,
    int DistinctVolunteers,
    TimeSpan? TotalElapsed,
    string? VerificationHash = null,
    long? VerificationNonce = null,
    string? VerificationSeed = null,
    string? VerificationPrefix = null);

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
            "count_primes" => CombineIntegerSum(doneChunks, isPartial, distinctVolunteers, elapsed, total => $"{total:N0} primes"),
            "collatz_longest" => CombineCollatzLongest(doneChunks, isPartial, distinctVolunteers, elapsed),
            "hash_search" => CombineHashSearch(doneChunks, isPartial, distinctVolunteers, elapsed, job.JobParams),
            "n_queens" => CombineIntegerSum(doneChunks, isPartial, distinctVolunteers, elapsed, total => $"{total:N0} {(total == 1 ? "solution" : "solutions")}"),
            _ => new CombinedResult(false, isPartial, "Unsupported job type.", null, distinctVolunteers, elapsed)
        };
    }

    private static CombinedResult CombineIntegerSum(
        IReadOnlyList<WorkChunk> doneChunks,
        bool isPartial,
        int distinctVolunteers,
        TimeSpan? elapsed,
        Func<long, string> formatSummary)
    {
        if (doneChunks.Count == 0)
        {
            return new CombinedResult(false, isPartial, "Waiting for completed chunks...", null, distinctVolunteers, elapsed);
        }

        long total = 0;
        foreach (var chunk in doneChunks)
        {
            if (long.TryParse(chunk.ResultData?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            {
                total += count;
            }
        }

        return new CombinedResult(
            true,
            isPartial,
            formatSummary(total),
            total.ToString(CultureInfo.InvariantCulture),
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

    private static CombinedResult CombineHashSearch(
        IReadOnlyList<WorkChunk> doneChunks,
        bool isPartial,
        int distinctVolunteers,
        TimeSpan? elapsed,
        string? jobParamsJson)
    {
        if (doneChunks.Count == 0)
        {
            return new CombinedResult(false, isPartial, "Waiting for completed chunks...", null, distinctVolunteers, elapsed);
        }

        // Parse job_params for verification metadata.
        string seed = "compute";
        string prefix = "0000";
        if (!string.IsNullOrWhiteSpace(jobParamsJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(jobParamsJson);
                var root = doc.RootElement;
                if (root.TryGetProperty("seed", out var seedEl)) seed = seedEl.GetString() ?? seed;
                if (root.TryGetProperty("prefix", out var prefEl)) prefix = prefEl.GetString() ?? prefix;
            }
            catch { /* use defaults */ }
        }

        // Find the winning chunk: lowest nonce among found=true results.
        long? bestNonce = null;
        string? bestHash = null;

        foreach (var chunk in doneChunks)
        {
            if (string.IsNullOrWhiteSpace(chunk.ResultData)) continue;
            try
            {
                using var doc = JsonDocument.Parse(chunk.ResultData);
                var root = doc.RootElement;
                if (!root.TryGetProperty("found", out var foundEl) || !foundEl.GetBoolean()) continue;
                if (!root.TryGetProperty("nonce", out var nonceEl)) continue;
                long nonce = nonceEl.GetInt64();
                string hash = root.TryGetProperty("hash", out var hashEl) ? (hashEl.GetString() ?? "") : "";
                if (bestNonce == null || nonce < bestNonce.Value)
                {
                    bestNonce = nonce;
                    bestHash = hash;
                }
            }
            catch { /* skip malformed */ }
        }

        // Check whether any chunk hasn't found it yet (still pending or no match).
        bool anyFound = bestNonce.HasValue;

        if (!anyFound)
        {
            // All done chunks returned found=false; still partial if not all chunks done.
            string msg = isPartial ? "Searching... no match in completed chunks yet." : "No match found in range.";
            return new CombinedResult(false, isPartial, msg, null, distinctVolunteers, elapsed);
        }

        var summary = $"nonce {bestNonce:N0}  (prefix \"{prefix}\" matched)";
        var raw = JsonSerializer.Serialize(new { found = true, nonce = bestNonce!.Value, hash = bestHash });
        // Surface nonce + hash + params for main-thread re-verification in the UI.
        return new CombinedResult(true, isPartial, summary, raw, distinctVolunteers, elapsed,
            VerificationHash: bestHash,
            VerificationNonce: bestNonce,
            VerificationSeed: seed,
            VerificationPrefix: prefix);
    }
}
