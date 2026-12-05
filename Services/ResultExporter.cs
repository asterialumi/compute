using System.Globalization;
using System.Text;
using System.Text.Json;
using Compute.Models;

namespace Compute.Services;

public static class ResultExporter
{
    public static string NormalizeFormat(string? format) =>
        format?.Trim().ToLowerInvariant() switch
        {
            "csv" => "csv",
            "plaintext" => "plaintext",
            // "binary" was dropped; old rows fall back to json.
            _ => "json"
        };

    public static string GetExtension(string format) => NormalizeFormat(format) switch
    {
        "csv" => "csv",
        "plaintext" => "txt",
        _ => "json"
    };

    public static string GetMimeType(string format) => NormalizeFormat(format) switch
    {
        "csv" => "text/csv;charset=utf-8",
        "plaintext" => "text/plain;charset=utf-8",
        _ => "application/json;charset=utf-8"
    };

    public static string GetFileName(Job job, string format) =>
        $"compute-job-{job.Id}-{job.JobType}.{GetExtension(format)}";

    public static string BuildContent(
        Job job,
        IReadOnlyList<WorkChunk> chunks,
        CombinedResult combined,
        ResultVerification? verification,
        string format)
    {
        var ordered = chunks.OrderBy(c => c.ChunkIndex).ToList();
        return NormalizeFormat(format) switch
        {
            "csv" => BuildCsv(job, ordered, combined),
            "plaintext" => BuildPlaintext(job, ordered, combined, verification),
            _ => BuildJson(job, ordered, combined, verification)
        };
    }

    private static string BuildJson(
        Job job,
        List<WorkChunk> ordered,
        CombinedResult combined,
        ResultVerification? verification)
    {
        object? parsedValue = null;
        if (!string.IsNullOrWhiteSpace(combined.RawValue))
        {
            try
            {
                parsedValue = JsonSerializer.Deserialize<JsonElement>(combined.RawValue);
            }
            catch
            {
                parsedValue = combined.RawValue;
            }
        }

        var payload = new
        {
            job = new
            {
                id = job.Id,
                title = job.Title,
                job_type = job.JobType,
                input_range = job.InputRange,
                job_params = job.JobParams,
                status = job.Status,
                output_format = NormalizeFormat(job.OutputFormat),
                created_at = job.CreatedAt
            },
            result = new
            {
                status = combined.IsPartial ? "partial" : "final",
                summary = combined.SummaryText,
                has_result = combined.HasResult,
                value = parsedValue,
                n = job.JobType == "n_queens" ? JobDisplayHelper.TryGetNQueensBoardSize(job.JobParams, job.InputRange) : null,
                verification = verification == null ? null : new
                {
                    hex = verification.Hex,
                    hash_match = verification.HashMatch,
                    prefix_match = verification.PrefixMatch,
                    error = verification.Error
                }
            },
            stats = new
            {
                total_chunks = ordered.Count,
                done_chunks = ordered.Count(c => c.Status == "done"),
                distinct_volunteers = combined.DistinctVolunteers,
                elapsed_seconds = combined.TotalElapsed?.TotalSeconds
            },
            chunks = ordered.Select(c => new
            {
                chunk_index = c.ChunkIndex,
                input_slice = c.InputSlice,
                status = c.Status,
                volunteer_label = c.VolunteerLabel,
                claimed_at = c.ClaimedAt,
                completed_at = c.CompletedAt,
                result_data = c.ResultData
            })
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string BuildCsv(Job job, List<WorkChunk> ordered, CombinedResult combined)
    {
        var sb = new StringBuilder();
        sb.AppendLine("chunk_index,input_slice,status,volunteer_label,completed_at,result_data");

        foreach (var c in ordered)
        {
            sb.Append(c.ChunkIndex.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(CsvEscape(c.InputSlice)).Append(',')
              .Append(CsvEscape(c.Status)).Append(',')
              .Append(CsvEscape(c.VolunteerLabel)).Append(',')
              .Append(CsvEscape(c.CompletedAt?.ToString("O", CultureInfo.InvariantCulture))).Append(',')
              .Append(CsvEscape(c.ResultData))
              .AppendLine();
        }

        var totalStatus = combined.IsPartial ? "partial" : "final";
        var totalVolunteers = $"{combined.DistinctVolunteers} volunteers";
        var totalResult = combined.SummaryText;
        var rangeOrBoard = JobDisplayHelper.FormatRangeOrBoard(job.JobType, job.InputRange, job.JobParams);

        sb.Append("TOTAL").Append(',')
          .Append(CsvEscape(rangeOrBoard)).Append(',')
          .Append(CsvEscape(totalStatus)).Append(',')
          .Append(CsvEscape(totalVolunteers)).Append(',')
          .Append(CsvEscape(null)).Append(',')
          .Append(CsvEscape(totalResult))
          .AppendLine();

        return sb.ToString();
    }

    private static string BuildPlaintext(
        Job job,
        List<WorkChunk> ordered,
        CombinedResult combined,
        ResultVerification? verification)
    {
        var doneCount = ordered.Count(c => c.Status == "done");
        var sb = new StringBuilder();
        sb.AppendLine($"Compute Job #{job.Id}: {job.Title}");
        sb.AppendLine($"Type: {JobDisplayHelper.GetFriendlyName(job.JobType)} ({job.JobType})");
        if (job.JobType == "n_queens" && JobDisplayHelper.TryGetNQueensBoardSize(job.JobParams, job.InputRange) is int boardN)
        {
            sb.AppendLine($"Board: {boardN} x {boardN}");
            if (JobDisplayHelper.GetKnownNQueensCount(boardN) is long knownCount)
            {
                sb.AppendLine($"Known Count ({boardN} x {boardN}): {knownCount.ToString("N0", CultureInfo.InvariantCulture)}");
            }
        }
        else
        {
            sb.AppendLine($"Range: {job.InputRange}");
        }
        sb.AppendLine($"Result Status: {(combined.IsPartial ? "PARTIAL (incomplete)" : "FINAL")}");
        sb.AppendLine($"Result: {combined.SummaryText}");
        if (verification != null)
        {
            var verifyText = verification.Error != null
                ? $"ERROR ({verification.Error})"
                : (verification.HashMatch && verification.PrefixMatch ? $"VERIFIED ({verification.Hex})" : $"MISMATCH ({verification.Hex})");
            sb.AppendLine($"Verification: {verifyText}");
        }
        sb.AppendLine($"Chunks Done: {doneCount} / {ordered.Count}");
        sb.AppendLine($"Distinct Volunteers: {combined.DistinctVolunteers}");
        sb.AppendLine($"Elapsed: {FormatElapsed(combined.TotalElapsed)}");
        sb.AppendLine();
        sb.AppendLine("Chunks:");
        sb.AppendLine(new string('-', 72));

        foreach (var c in ordered)
        {
            var completed = c.CompletedAt?.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? "—";
            sb.AppendLine($"#{c.ChunkIndex,-4} {c.InputSlice,-22} {c.Status,-8} {(c.VolunteerLabel ?? "—"),-10} {completed,-24} {c.ResultData ?? "—"}");
        }

        return sb.ToString();
    }

    private static string CsvEscape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }

    private static string FormatElapsed(TimeSpan? elapsed)
    {
        if (!elapsed.HasValue) return "—";
        var ts = elapsed.Value;
        return ts.TotalMinutes >= 1
            ? $"{(int)ts.TotalMinutes}m {ts.Seconds:00}s"
            : $"{ts.TotalSeconds:0.0}s";
    }
}
