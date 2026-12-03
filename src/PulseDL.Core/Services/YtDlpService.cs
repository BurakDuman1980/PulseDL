using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PulseDL.Core.Models;

namespace PulseDL.Core.Services;

public sealed class YtDlpService
{
    public async Task<MediaInfo> InspectAsync(
        string ytDlpPath,
        string url,
        bool allowPlaylist,
        CancellationToken ct = default)
    {
        if (!PlatformDetector.TryNormalizeHttpUrl(url, out var normalizedUrl))
        {
            throw new ArgumentException("Invalid HTTP/HTTPS URL.", nameof(url));
        }

        var psi = CreateStartInfo(ytDlpPath, ArgumentBuilder.BuildInspectArguments(normalizedUrl, allowPlaylist));

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start yt-dlp process.");

        using var registration = ct.Register(() => TryKillProcessTree(process));

        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);

        await process.WaitForExitAsync(ct);
        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            var errMsg = ExtractMeaningfulError(stderr) ?? $"yt-dlp exited with code {process.ExitCode}.";
            throw new InvalidOperationException(errMsg);
        }

        return ParseMediaInfoJson(stdout, normalizedUrl);
    }

    public async Task DownloadAsync(
        DownloadItem item,
        string ytDlpPath,
        string? ffmpegDirectory,
        Action<DownloadItem> onChanged,
        Action<Process> onProcessStarted,
        Action<Process> onProcessExited,
        CancellationToken ct)
    {
        Directory.CreateDirectory(item.OutputDirectory);

        var args = ArgumentBuilder.BuildDownloadArguments(item, ffmpegDirectory);
        var psi = CreateStartInfo(ytDlpPath, args);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start yt-dlp process.");

        onProcessStarted(process);
        using var registration = ct.Register(() => TryKillProcessTree(process));

        string? lastErrorLine = null;
        var lastUiEmitUtc = DateTime.MinValue;
        var stateLock = new object();

        void HandleLine(string? line, bool isErrorStream)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            var trimmed = line.Trim();
            if (isErrorStream && trimmed.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            {
                lock (stateLock)
                {
                    lastErrorLine = trimmed["ERROR:".Length..].Trim();
                }
            }

            var parsed = ProgressParser.ParseLine(trimmed);
            if (parsed is null)
            {
                return;
            }

            var shouldEmit = false;
            lock (stateLock)
            {
                if (parsed.SuggestedStatus.HasValue)
                {
                    // Never downgrade from Processing back to Downloading unless a new playlist item starts
                    if (!(item.Status == DownloadStatus.Processing && parsed.SuggestedStatus == DownloadStatus.Downloading && parsed.Percent is null or >= 99.9))
                    {
                        item.Status = parsed.SuggestedStatus.Value;
                    }
                }

                if (parsed.Percent.HasValue)
                {
                    item.Progress = parsed.Percent.Value;
                }

                if (!string.IsNullOrEmpty(parsed.SpeedText))
                {
                    item.SpeedText = parsed.SpeedText;
                }

                if (!string.IsNullOrEmpty(parsed.EtaText))
                {
                    item.EtaText = parsed.EtaText;
                }

                if (!string.IsNullOrEmpty(parsed.SizeText))
                {
                    item.SizeText = parsed.SizeText;
                }

                if (!string.IsNullOrEmpty(parsed.OutputFilePath))
                {
                    item.OutputFilePath = parsed.OutputFilePath;
                    shouldEmit = true;
                }

                var now = DateTime.UtcNow;
                if (shouldEmit || (now - lastUiEmitUtc).TotalMilliseconds >= 100)
                {
                    lastUiEmitUtc = now;
                    shouldEmit = true;
                }
            }

            if (shouldEmit)
            {
                onChanged(item);
            }
        }

        var readOut = ConsumeStreamLinesAsync(process.StandardOutput, l => HandleLine(l, false), ct);
        var readErr = ConsumeStreamLinesAsync(process.StandardError, l => HandleLine(l, true), ct);

        try
        {
            await Task.WhenAll(readOut, readErr, process.WaitForExitAsync(ct));
        }
        finally
        {
            onProcessExited(process);
        }

        if (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(lastErrorLine ?? $"yt-dlp failed with exit code {process.ExitCode}.");
        }
    }

    public static MediaInfo ParseMediaInfoJson(string json, string fallbackUrl)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var type = GetString(root, "_type");
        var isPlaylist = string.Equals(type, "playlist", StringComparison.OrdinalIgnoreCase) ||
                         root.TryGetProperty("entries", out _);

        var title = GetString(root, "title");
        var uploader = GetString(root, "uploader");
        if (string.IsNullOrEmpty(uploader))
        {
            uploader = GetString(root, "channel");
        }

        var thumbnail = GetString(root, "thumbnail");
        var duration = GetDouble(root, "duration");
        var id = GetString(root, "id");
        var extractorKey = GetString(root, "extractor_key");
        var playlistCount = 0;
        string? playlistTitle = null;

        var heights = new SortedSet<int>(Comparer<int>.Create((a, b) => b.CompareTo(a)));

        if (isPlaylist && root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
        {
            playlistTitle = title;
            playlistCount = entries.GetArrayLength();
            if (string.IsNullOrEmpty(thumbnail) && playlistCount > 0)
            {
                var first = entries[0];
                thumbnail = GetString(first, "thumbnail");
                if (string.IsNullOrEmpty(thumbnail) &&
                    first.TryGetProperty("thumbnails", out var thumbs) &&
                    thumbs.ValueKind == JsonValueKind.Array &&
                    thumbs.GetArrayLength() > 0)
                {
                    thumbnail = GetString(thumbs[thumbs.GetArrayLength() - 1], "url");
                }
            }
        }
        else if (root.TryGetProperty("formats", out var formats) && formats.ValueKind == JsonValueKind.Array)
        {
            foreach (var fmt in formats.EnumerateArray())
            {
                if (fmt.TryGetProperty("height", out var hProp) &&
                    hProp.ValueKind == JsonValueKind.Number &&
                    hProp.TryGetInt32(out var h) &&
                    h >= 144)
                {
                    var vcodec = GetString(fmt, "vcodec");
                    if (!string.Equals(vcodec, "none", StringComparison.OrdinalIgnoreCase))
                    {
                        heights.Add(h);
                    }
                }
            }
        }

        if (string.IsNullOrEmpty(thumbnail) &&
            root.TryGetProperty("thumbnails", out var rootThumbs) &&
            rootThumbs.ValueKind == JsonValueKind.Array &&
            rootThumbs.GetArrayLength() > 0)
        {
            thumbnail = GetString(rootThumbs[rootThumbs.GetArrayLength() - 1], "url");
        }

        return new MediaInfo
        {
            Id = id,
            Url = fallbackUrl,
            Title = string.IsNullOrWhiteSpace(title) ? fallbackUrl : title,
            Uploader = uploader,
            ThumbnailUrl = thumbnail,
            DurationSeconds = duration,
            DurationFormatted = PlatformDetector.FormatDuration(duration),
            Platform = PlatformDetector.DetectPlatform(fallbackUrl),
            ExtractorKey = extractorKey,
            IsPlaylist = isPlaylist,
            PlaylistCount = playlistCount,
            PlaylistTitle = playlistTitle,
            AvailableHeights = [.. heights]
        };
    }

    private static ProcessStartInfo CreateStartInfo(string exePath, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };

        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        return psi;
    }

    private static async Task ConsumeStreamLinesAsync(StreamReader reader, Action<string> onLine, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null)
            {
                break;
            }
            onLine(line);
        }
    }

    private static string? ExtractMeaningfulError(string stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
        {
            return null;
        }

        var lines = stderr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i].Trim();
            if (line.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
            {
                return line["ERROR:".Length..].Trim();
            }
        }

        return lines.Length > 0 ? lines[^1].Trim() : null;
    }

    private static string GetString(JsonElement el, string prop)
    {
        return el.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static double GetDouble(JsonElement el, string prop)
    {
        if (el.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var d))
        {
            return d;
        }
        return 0;
    }

    internal static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore race if process already exited
        }
    }
}
