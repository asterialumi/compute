using System.Text.Json;

namespace Compute.Services;

public static class JobDisplayHelper
{
    public const int NQueensMinBoardSize = 4;
    public const int NQueensMaxBoardSize = 16;
    public const int NQueensDefaultBoardSize = 12;

    private static readonly IReadOnlyDictionary<int, long> KnownNQueensCounts = new Dictionary<int, long>
    {
        [4] = 2L,
        [5] = 10L,
        [6] = 4L,
        [7] = 40L,
        [8] = 92L,
        [9] = 352L,
        [10] = 724L,
        [11] = 2680L,
        [12] = 14200L,
        [13] = 73712L,
        [14] = 365596L,
        [15] = 2279184L,
        [16] = 14772512L
    };

    public static string GetFriendlyName(string? jobType) => jobType switch
    {
        "count_primes" => "Count primes",
        "collatz_longest" => "Collatz longest",
        "hash_search" => "SHA-256 search",
        "n_queens" => "N-Queens",
        _ => jobType ?? ""
    };

    public static string GetShortLabel(string? jobType) => GetFriendlyName(jobType);

    public static int? TryGetNQueensBoardSize(string? jobParamsJson, string? inputRange = null)
    {
        if (!string.IsNullOrWhiteSpace(jobParamsJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(jobParamsJson);
                if (doc.RootElement.TryGetProperty("n", out var nEl) && nEl.TryGetInt32(out var n) &&
                    n is >= NQueensMinBoardSize and <= NQueensMaxBoardSize)
                {
                    return n;
                }
            }
            catch { }
        }

        if (!string.IsNullOrWhiteSpace(inputRange) &&
            RangeParser.TryParseRange(inputRange, out var start, out var end, out _) &&
            start == 0 && end >= NQueensMinBoardSize * NQueensMinBoardSize - 1)
        {
            var count = end + 1;
            var root = (int)Math.Round(Math.Sqrt(count));
            if ((long)root * root == count && root is >= NQueensMinBoardSize and <= NQueensMaxBoardSize)
            {
                return root;
            }
        }

        return null;
    }

    public static long? GetKnownNQueensCount(int n) =>
        KnownNQueensCounts.TryGetValue(n, out var count) ? count : null;

    public static string FormatRangeOrBoard(string? jobType, string? inputRange, string? jobParamsJson)
    {
        if (jobType == "n_queens" && TryGetNQueensBoardSize(jobParamsJson, inputRange) is int n)
        {
            return $"{n} x {n} board";
        }

        return string.IsNullOrWhiteSpace(inputRange) ? "—" : inputRange;
    }
}
