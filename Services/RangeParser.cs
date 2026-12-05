using System.Globalization;

namespace Compute.Services;

public static class RangeParser
{
    public const int MinChunks = 1;
    public const int MaxChunks = 500;
    public const long MaxJsSafeInteger = 9_007_199_254_740_991L;
    public const long MaxPrimesEnd = 50_000_000L;
    public const long MaxCollatzEnd = 10_000_000L;
    public const long MaxHashSpan = 100_000_000L;

    public static long GetDefaultFrom(string jobType) => jobType switch
    {
        "count_primes" => 2L,
        "collatz_longest" => 1L,
        _ => 0L
    };

    public static long GetDefaultTo(string jobType) => jobType switch
    {
        "count_primes" => 1_000_000L,
        "collatz_longest" => 100_000L,
        "n_queens" => 143L,
        _ => 1_048_575L
    };

    public static long GetPresetTo(string jobType, long presetValue)
    {
        var defaultFrom = GetDefaultFrom(jobType);
        var maxTo = jobType switch
        {
            "count_primes" => MaxPrimesEnd,
            "collatz_longest" => MaxCollatzEnd,
            "hash_search" => defaultFrom + MaxHashSpan - 1,
            _ => MaxJsSafeInteger
        };
        return Math.Clamp(presetValue, defaultFrom, maxTo);
    }

    public static bool TryParseRange(string? input, out long start, out long end, out string? error)
    {
        start = 0;
        end = 0;
        error = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "Input range is required (e.g. 2..1000000 or 0x000000..0x0FFFFF).";
            return false;
        }

        var parts = input.Split("..", StringSplitOptions.None);
        if (parts.Length != 2)
        {
            error = "Input range must use the format start..end.";
            return false;
        }

        return TryParseBounds(parts[0], parts[1], out start, out end, out error);
    }

    public static bool TryParseBounds(string? fromRaw, string? toRaw, out long start, out long end, out string? error)
    {
        start = 0;
        end = 0;
        error = null;

        if (!TryParseBound(fromRaw, out start, out var startErr))
        {
            error = $"Invalid From value: {startErr}";
            return false;
        }

        if (!TryParseBound(toRaw, out end, out var endErr))
        {
            error = $"Invalid To value: {endErr}";
            return false;
        }

        if (start > end)
        {
            error = "From must be less than or equal to To.";
            return false;
        }

        return true;
    }

    public static string FormatBound(long value) =>
        value.ToString("N0", CultureInfo.InvariantCulture);

    public static bool TryParseBound(string? raw, out long value, out string? error)
    {
        value = 0;
        error = null;
        var s = raw?.Trim() ?? "";

        if (string.IsNullOrEmpty(s))
        {
            error = "bound cannot be empty.";
            return false;
        }

        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            var hex = s[2..];
            if (string.IsNullOrEmpty(hex) || !long.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) || value < 0)
            {
                error = $"'{s}' is not a valid non-negative hex integer.";
                return false;
            }
            return true;
        }

        if (!long.TryParse(s, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value) || value < 0)
        {
            error = $"'{s}' is not a valid non-negative integer.";
            return false;
        }

        return true;
    }

    public static bool ValidateForJobType(string jobType, long start, long end, out string? error)
    {
        error = null;
        if (end > MaxJsSafeInteger)
        {
            error = $"Range end exceeds JavaScript safe integer limit ({MaxJsSafeInteger:N0}).";
            return false;
        }

        var span = end - start + 1;

        switch (jobType)
        {
            case "count_primes":
                if (end > MaxPrimesEnd)
                {
                    error = $"For prime counting, range end cannot exceed {MaxPrimesEnd:N0}.";
                    return false;
                }
                break;

            case "collatz_longest":
                if (start < 1)
                {
                    error = "For Collatz longest chain, range start must be at least 1.";
                    return false;
                }
                if (end > MaxCollatzEnd)
                {
                    error = $"For Collatz longest chain, range end cannot exceed {MaxCollatzEnd:N0}.";
                    return false;
                }
                break;

            case "hash_search":
                if (span > MaxHashSpan)
                {
                    error = $"For SHA-256 prefix search, total nonces in range cannot exceed {MaxHashSpan:N0}.";
                    return false;
                }
                break;

            case "n_queens":
                if (start != 0 || end < 15 || end > 255)
                {
                    error = "For N-Queens, range must cover 0..(N*N-1) for N between 4 and 16.";
                    return false;
                }
                break;

            default:
                error = $"Unsupported job type '{jobType}'.";
                return false;
        }

        return true;
    }

    public static List<string> SplitRange(long start, long end, int requestedChunks)
    {
        var total = end - start + 1;
        var count = (int)Math.Min(Math.Clamp(requestedChunks, MinChunks, MaxChunks), total);
        var baseSize = total / count;
        var remainder = total % count;

        var slices = new List<string>(count);
        var cursor = start;

        for (int i = 0; i < count; i++)
        {
            var size = baseSize + (i < remainder ? 1 : 0);
            var sliceEnd = cursor + size - 1;
            slices.Add($"{cursor}..{sliceEnd}");
            cursor = sliceEnd + 1;
        }

        return slices;
    }
}
