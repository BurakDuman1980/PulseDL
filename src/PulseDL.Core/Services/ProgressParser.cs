using System.Globalization;
using System.Text.RegularExpressions;
using PulseDL.Core.Models;

namespace PulseDL.Core.Services;

public sealed class ParsedProgressLine
{
    public DownloadStatus? SuggestedStatus { get; init; }
    public double? Percent { get; init; }
    public string? SpeedText { get; init; }
    public string? EtaText { get; init; }
    public string? SizeText { get; init; }
    public string? OutputFilePath { get; init; }
}

public static partial class ProgressParser
{
    [GeneratedRegex(@"^\[Merger\]\s+Merging formats into\s+""(.+)""$", RegexOptions.CultureInvariant)]
    private static partial Regex MergerRegex();

    [GeneratedRegex(@"^\[ExtractAudio\]\s+Destination:\s+(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ExtractAudioRegex();

    [GeneratedRegex(@"^\[download\]\s+Destination:\s+(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex DownloadDestRegex();

    [GeneratedRegex(@"^\[download\]\s+(.+)\s+has already been downloaded$", RegexOptions.CultureInvariant)]
    private static partial Regex AlreadyDownloadedRegex();

    public static ParsedProgressLine? ParseLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var trimmed = line.Trim();

        if (trimmed.StartsWith("PULSE_PROG|", StringComparison.Ordinal))
        {
            var parts = trimmed.Split('|');
            if (parts.Length < 8)
            {
                return null;
            }

            var statusRaw = parts[1].Trim();
            var percent = ParsePercent(parts[2], parts[6], parts[7]);
            var speed = CleanField(parts[3]);
            var eta = CleanField(parts[4]);
            var size = CleanField(parts[5]);

            if (string.IsNullOrEmpty(size) && long.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var totalBytes) && totalBytes > 0)
            {
                size = FormatBytes(totalBytes);
            }

            var status = statusRaw.Equals("finished", StringComparison.OrdinalIgnoreCase)
                ? DownloadStatus.Processing
                : DownloadStatus.Downloading;

            return new ParsedProgressLine
            {
                SuggestedStatus = status,
                Percent = status == DownloadStatus.Processing ? 100.0 : percent,
                SpeedText = speed,
                EtaText = eta,
                SizeText = size
            };
        }

        if (trimmed.StartsWith("PULSE_FILE|", StringComparison.Ordinal))
        {
            var filePath = trimmed["PULSE_FILE|".Length..].Trim();
            if (!string.IsNullOrWhiteSpace(filePath))
            {
                return new ParsedProgressLine
                {
                    OutputFilePath = filePath
                };
            }
            return null;
        }

        var mergerMatch = MergerRegex().Match(trimmed);
        if (mergerMatch.Success)
        {
            return new ParsedProgressLine
            {
                SuggestedStatus = DownloadStatus.Processing,
                Percent = 100.0,
                OutputFilePath = mergerMatch.Groups[1].Value.Trim()
            };
        }

        var extractMatch = ExtractAudioRegex().Match(trimmed);
        if (extractMatch.Success)
        {
            return new ParsedProgressLine
            {
                SuggestedStatus = DownloadStatus.Processing,
                Percent = 100.0,
                OutputFilePath = extractMatch.Groups[1].Value.Trim()
            };
        }

        if (trimmed.StartsWith("[EmbedThumbnail]", StringComparison.Ordinal) ||
            trimmed.StartsWith("[Metadata]", StringComparison.Ordinal) ||
            trimmed.StartsWith("[VideoRemuxer]", StringComparison.Ordinal) ||
            trimmed.StartsWith("[Fixup", StringComparison.Ordinal))
        {
            return new ParsedProgressLine
            {
                SuggestedStatus = DownloadStatus.Processing,
                Percent = 100.0
            };
        }

        var destMatch = DownloadDestRegex().Match(trimmed);
        if (destMatch.Success)
        {
            return new ParsedProgressLine
            {
                SuggestedStatus = DownloadStatus.Downloading,
                OutputFilePath = destMatch.Groups[1].Value.Trim()
            };
        }

        var alreadyMatch = AlreadyDownloadedRegex().Match(trimmed);
        if (alreadyMatch.Success)
        {
            return new ParsedProgressLine
            {
                SuggestedStatus = DownloadStatus.Processing,
                Percent = 100.0,
                OutputFilePath = alreadyMatch.Groups[1].Value.Trim()
            };
        }

        return null;
    }

    private static double? ParsePercent(string percentField, string downloadedField, string totalField)
    {
        var cleaned = percentField.Replace("%", string.Empty, StringComparison.Ordinal).Trim();
        if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var pct))
        {
            return Math.Clamp(pct, 0.0, 100.0);
        }

        if (long.TryParse(downloadedField, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dl) &&
            long.TryParse(totalField, NumberStyles.Integer, CultureInfo.InvariantCulture, out var total) &&
            total > 0)
        {
            return Math.Clamp(dl * 100.0 / total, 0.0, 100.0);
        }

        return null;
    }

    private static string CleanField(string raw)
    {
        var value = raw.Trim();
        if (string.IsNullOrEmpty(value) ||
            value.Equals("NA", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("N/A", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }
        return value;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double value = bytes;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }
}
