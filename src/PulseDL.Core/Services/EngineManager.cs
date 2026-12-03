using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using PulseDL.Core.Models;

namespace PulseDL.Core.Services;

public sealed class EngineManager
{
    public const string YtDlpDownloadUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    public static readonly string[] FfmpegDownloadUrls =
    [
        "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip",
        "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip"
    ];

    private readonly string _localBinDir;
    private readonly SemaphoreSlim _installLock = new(1, 1);

    public EngineManager(string? localBinDir = null)
    {
        _localBinDir = localBinDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PulseDL",
            "bin");
    }

    public string LocalBinDir => _localBinDir;

    public string? FindYtDlpExecutable() => FindExecutable("yt-dlp.exe");
    public string? FindFfmpegExecutable() => FindExecutable("ffmpeg.exe");

    public string? FindFfmpegDirectory()
    {
        var path = FindFfmpegExecutable();
        return string.IsNullOrWhiteSpace(path) ? null : Path.GetDirectoryName(path);
    }

    public async Task<EngineStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var ytDlpPath = FindYtDlpExecutable();
        var ffmpegPath = FindFfmpegExecutable();

        var ytVerTask = ytDlpPath is not null
            ? ReadCommandFirstLineAsync(ytDlpPath, "--version", ct)
            : Task.FromResult<string?>(null);

        var ffVerTask = ffmpegPath is not null
            ? ReadFfmpegVersionAsync(ffmpegPath, ct)
            : Task.FromResult<string?>(null);

        await Task.WhenAll(ytVerTask, ffVerTask);

        return new EngineStatus
        {
            YtDlpAvailable = ytDlpPath is not null,
            YtDlpPath = ytDlpPath,
            YtDlpVersion = await ytVerTask,
            FfmpegAvailable = ffmpegPath is not null,
            FfmpegPath = ffmpegPath,
            FfmpegVersion = await ffVerTask,
            IsBusy = _installLock.CurrentCount == 0
        };
    }

    public async Task<EngineStatus> InstallOrUpdateAsync(
        bool forceUpdateYtDlp,
        Action<EngineStatus> onProgress,
        CancellationToken ct = default)
    {
        if (!await _installLock.WaitAsync(0, ct))
        {
            return await GetStatusAsync(ct);
        }

        try
        {
            Directory.CreateDirectory(_localBinDir);

            using var http = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(15)
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PulseDL/1.0");

            var existingYtDlp = FindYtDlpExecutable();
            if (forceUpdateYtDlp || existingYtDlp is null)
            {
                onProgress(new EngineStatus
                {
                    YtDlpAvailable = existingYtDlp is not null,
                    FfmpegAvailable = FindFfmpegExecutable() is not null,
                    IsBusy = true,
                    Progress = 5,
                    Stage = "downloading_ytdlp"
                });

                var destYtDlp = Path.Combine(_localBinDir, "yt-dlp.exe");
                await DownloadFileAsync(http, YtDlpDownloadUrl, destYtDlp, pct =>
                {
                    onProgress(new EngineStatus
                    {
                        IsBusy = true,
                        Progress = 5 + pct * 0.35,
                        Stage = "downloading_ytdlp"
                    });
                }, ct);
            }

            var existingFfmpeg = FindFfmpegExecutable();
            if (existingFfmpeg is null)
            {
                onProgress(new EngineStatus
                {
                    YtDlpAvailable = true,
                    FfmpegAvailable = false,
                    IsBusy = true,
                    Progress = 42,
                    Stage = "downloading_ffmpeg"
                });

                var tempZip = Path.Combine(_localBinDir, "ffmpeg-download.zip.tmp");
                try
                {
                    Exception? lastEx = null;
                    var downloaded = false;

                    foreach (var url in FfmpegDownloadUrls)
                    {
                        try
                        {
                            await DownloadFileAsync(http, url, tempZip, pct =>
                            {
                                onProgress(new EngineStatus
                                {
                                    YtDlpAvailable = true,
                                    FfmpegAvailable = false,
                                    IsBusy = true,
                                    Progress = 42 + pct * 0.48,
                                    Stage = "downloading_ffmpeg"
                                });
                            }, ct);
                            downloaded = true;
                            break;
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            lastEx = ex;
                        }
                    }

                    if (!downloaded)
                    {
                        throw lastEx ?? new InvalidOperationException("Failed to download FFmpeg archive.");
                    }

                    onProgress(new EngineStatus
                    {
                        YtDlpAvailable = true,
                        FfmpegAvailable = false,
                        IsBusy = true,
                        Progress = 92,
                        Stage = "extracting_ffmpeg"
                    });

                    ExtractFfmpegBinaries(tempZip, _localBinDir);
                }
                finally
                {
                    if (File.Exists(tempZip))
                    {
                        File.Delete(tempZip);
                    }
                }
            }

            var finalStatus = await GetStatusAsync(ct);
            onProgress(finalStatus);
            return finalStatus;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var current = await GetStatusAsync(CancellationToken.None);
            var errStatus = new EngineStatus
            {
                YtDlpAvailable = current.YtDlpAvailable,
                YtDlpPath = current.YtDlpPath,
                YtDlpVersion = current.YtDlpVersion,
                FfmpegAvailable = current.FfmpegAvailable,
                FfmpegPath = current.FfmpegPath,
                FfmpegVersion = current.FfmpegVersion,
                IsBusy = false,
                Progress = 0,
                Stage = "error",
                Error = ex.Message
            };
            onProgress(errStatus);
            return errStatus;
        }
        finally
        {
            _installLock.Release();
        }
    }

    private string? FindExecutable(string fileName)
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "bin", fileName),
            Path.Combine(baseDir, fileName),
            Path.Combine(_localBinDir, fileName)
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var segment in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var fullPath = Path.Combine(segment.Trim(), fileName);
                if (File.Exists(fullPath))
                {
                    return fullPath;
                }
            }
            catch
            {
                // Ignore malformed PATH entries
            }
        }

        return null;
    }

    private static async Task DownloadFileAsync(
        HttpClient http,
        string url,
        string targetPath,
        Action<double> onPercent,
        CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempFile = targetPath + ".part";
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength;
        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var destination = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
        {
            var buffer = new byte[65536];
            long totalRead = 0;
            int read;
            var lastReported = DateTime.MinValue;

            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), ct);
                totalRead += read;

                if (totalBytes.HasValue && totalBytes.Value > 0)
                {
                    var now = DateTime.UtcNow;
                    if ((now - lastReported).TotalMilliseconds >= 120 || totalRead == totalBytes.Value)
                    {
                        lastReported = now;
                        onPercent(Math.Clamp(totalRead * 100.0 / totalBytes.Value, 0, 100));
                    }
                }
            }
        }

        File.Move(tempFile, targetPath, overwrite: true);
        onPercent(100);
    }

    private static void ExtractFfmpegBinaries(string zipPath, string destinationDir)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (entry.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
                entry.Name.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase))
            {
                var target = Path.Combine(destinationDir, entry.Name);
                var temp = target + ".part";
                entry.ExtractToFile(temp, overwrite: true);
                File.Move(temp, target, overwrite: true);
            }
        }

        if (!File.Exists(Path.Combine(destinationDir, "ffmpeg.exe")))
        {
            throw new InvalidOperationException("Downloaded archive did not contain ffmpeg.exe.");
        }
    }

    private static async Task<string?> ReadFfmpegVersionAsync(string ffmpegPath, CancellationToken ct)
    {
        var firstLine = await ReadCommandFirstLineAsync(ffmpegPath, "-version", ct);
        if (string.IsNullOrWhiteSpace(firstLine))
        {
            return null;
        }

        const string prefix = "ffmpeg version ";
        if (firstLine.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            var rest = firstLine[prefix.Length..];
            var spaceIdx = rest.IndexOf(' ');
            return spaceIdx > 0 ? rest[..spaceIdx] : rest;
        }

        return firstLine;
    }

    private static async Task<string?> ReadCommandFirstLineAsync(string exePath, string argument, CancellationToken ct)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(argument);

            using var process = Process.Start(psi);
            if (process is null)
            {
                return null;
            }

            var line = await process.StandardOutput.ReadLineAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);
            return string.IsNullOrWhiteSpace(line) ? null : line.Trim();
        }
        catch
        {
            return null;
        }
    }
}
