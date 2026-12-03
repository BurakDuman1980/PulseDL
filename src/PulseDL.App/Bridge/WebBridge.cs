using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using PulseDL.Core.Models;
using PulseDL.Core.Services;

namespace PulseDL.App.Bridge;

public sealed class WebBridge : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<CoreWebView2?> _getWebView;
    private readonly Window _ownerWindow;
    private readonly SettingsService _settingsService;
    private readonly EngineManager _engineManager;
    private readonly YtDlpService _ytDlpService;
    private readonly DownloadManager _downloadManager;
    private CancellationTokenSource? _inspectCts;
    private readonly object _inspectLock = new();

    public WebBridge(
        Dispatcher dispatcher,
        Func<CoreWebView2?> getWebView,
        Window ownerWindow,
        SettingsService settingsService,
        EngineManager engineManager,
        YtDlpService ytDlpService,
        DownloadManager downloadManager)
    {
        _dispatcher = dispatcher;
        _getWebView = getWebView;
        _ownerWindow = ownerWindow;
        _settingsService = settingsService;
        _engineManager = engineManager;
        _ytDlpService = ytDlpService;
        _downloadManager = downloadManager;

        _downloadManager.ItemUpdated += item => PostEvent("downloadUpdated", item);
        _downloadManager.QueueChanged += items => PostEvent("queueChanged", items);
    }

    public void HandleMessage(string rawJson)
    {
        _ = HandleMessageAsync(rawJson);
    }

    private async Task HandleMessageAsync(string rawJson)
    {
        string? requestId = null;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;

            if (root.TryGetProperty("id", out var idProp))
            {
                requestId = idProp.GetString();
            }

            var action = root.GetProperty("action").GetString() ?? string.Empty;
            var payload = root.TryGetProperty("payload", out var p) ? p : default;

            object? result = action switch
            {
                "init" => await HandleInitAsync(),
                "setSettings" => HandleSetSettings(payload),
                "browseFolder" => await HandleBrowseFolderAsync(payload),
                "openFolder" => HandleOpenFolder(payload),
                "revealFile" => HandleRevealFile(payload),
                "openFile" => HandleOpenFile(payload),
                "readClipboard" => await HandleReadClipboardAsync(),
                "inspectUrl" => await HandleInspectUrlAsync(payload),
                "startDownload" => HandleStartDownload(payload),
                "cancelDownload" => _downloadManager.Cancel(GetRequiredString(payload, "id")),
                "retryDownload" => _downloadManager.Retry(GetRequiredString(payload, "id")),
                "removeDownload" => _downloadManager.Remove(GetRequiredString(payload, "id")),
                "clearCompleted" => HandleClearCompleted(),
                "checkEngines" => await _engineManager.GetStatusAsync(),
                "installEngines" => await HandleInstallEnginesAsync(payload),
                _ => throw new InvalidOperationException($"Unknown action: {action}")
            };

            if (!string.IsNullOrEmpty(requestId))
            {
                PostResponse(requestId, true, result, null);
            }
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(requestId))
            {
                PostResponse(requestId, false, null, ex.Message);
            }
        }
    }

    private async Task<object> HandleInitAsync()
    {
        var settings = _settingsService.Load();
        var engineStatus = await _engineManager.GetStatusAsync();
        var downloads = _downloadManager.GetItemsSnapshot();
        return new
        {
            settings,
            engineStatus,
            downloads
        };
    }

    private AppSettings HandleSetSettings(JsonElement payload)
    {
        var current = _settingsService.Load();

        if (payload.ValueKind == JsonValueKind.Object)
        {
            if (payload.TryGetProperty("language", out var lang) && lang.ValueKind == JsonValueKind.String)
                current.Language = lang.GetString() ?? current.Language;
            if (payload.TryGetProperty("theme", out var theme) && theme.ValueKind == JsonValueKind.String)
                current.Theme = theme.GetString() ?? current.Theme;
            if (payload.TryGetProperty("outputDirectory", out var outDir) && outDir.ValueKind == JsonValueKind.String)
                current.OutputDirectory = outDir.GetString() ?? current.OutputDirectory;
            if (payload.TryGetProperty("defaultFormat", out var fmt) && fmt.ValueKind == JsonValueKind.String &&
                Enum.TryParse<DownloadFormat>(fmt.GetString(), true, out var parsedFmt))
                current.DefaultFormat = parsedFmt;
            if (payload.TryGetProperty("defaultVideoQuality", out var vq) && TryParseVideoQuality(vq, out var parsedVq))
                current.DefaultVideoQuality = parsedVq;
            if (payload.TryGetProperty("defaultAudioQuality", out var aq) && TryParseAudioQuality(aq, out var parsedAq))
                current.DefaultAudioQuality = parsedAq;
            if (payload.TryGetProperty("maxConcurrentDownloads", out var maxC) && maxC.TryGetInt32(out var parsedMax))
                current.MaxConcurrentDownloads = parsedMax;
            if (payload.TryGetProperty("embedThumbnail", out var embThumb) && embThumb.ValueKind is JsonValueKind.True or JsonValueKind.False)
                current.EmbedThumbnail = embThumb.GetBoolean();
            if (payload.TryGetProperty("embedMetadata", out var embMeta) && embMeta.ValueKind is JsonValueKind.True or JsonValueKind.False)
                current.EmbedMetadata = embMeta.GetBoolean();
            if (payload.TryGetProperty("autoAnalyzeClipboard", out var autoClip) && autoClip.ValueKind is JsonValueKind.True or JsonValueKind.False)
                current.AutoAnalyzeClipboard = autoClip.GetBoolean();
        }

        var saved = _settingsService.Save(current);
        _downloadManager.SetMaxConcurrent(saved.MaxConcurrentDownloads);
        return saved;
    }

    private async Task<string?> HandleBrowseFolderAsync(JsonElement payload)
    {
        var initialDir = payload.ValueKind == JsonValueKind.Object &&
                         payload.TryGetProperty("initialDirectory", out var prop) &&
                         prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

        return await _dispatcher.InvokeAsync(() =>
        {
            var dialog = new OpenFolderDialog
            {
                Multiselect = false
            };

            if (!string.IsNullOrWhiteSpace(initialDir) && Directory.Exists(initialDir))
            {
                dialog.InitialDirectory = initialDir;
            }

            return dialog.ShowDialog(_ownerWindow) == true ? dialog.FolderName : null;
        });
    }

    private static bool HandleOpenFolder(JsonElement payload)
    {
        var path = GetRequiredString(payload, "path");
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{path}\"",
            UseShellExecute = true
        });
        return true;
    }

    private bool HandleRevealFile(JsonElement payload)
    {
        var id = GetRequiredString(payload, "id");
        var item = _downloadManager.FindById(id)
            ?? throw new InvalidOperationException("Download item not found.");

        if (!string.IsNullOrWhiteSpace(item.OutputFilePath) && File.Exists(item.OutputFilePath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{item.OutputFilePath}\"",
                UseShellExecute = true
            });
            return true;
        }

        if (Directory.Exists(item.OutputDirectory))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{item.OutputDirectory}\"",
                UseShellExecute = true
            });
            return true;
        }

        return false;
    }

    private bool HandleOpenFile(JsonElement payload)
    {
        var id = GetRequiredString(payload, "id");
        var item = _downloadManager.FindById(id)
            ?? throw new InvalidOperationException("Download item not found.");

        if (string.IsNullOrWhiteSpace(item.OutputFilePath) || !File.Exists(item.OutputFilePath))
        {
            return HandleRevealFile(payload);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = item.OutputFilePath,
            UseShellExecute = true
        });
        return true;
    }

    private async Task<string> HandleReadClipboardAsync()
    {
        return await _dispatcher.InvokeAsync(() =>
        {
            try
            {
                return Clipboard.ContainsText() ? Clipboard.GetText().Trim() : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        });
    }

    private async Task<MediaInfo> HandleInspectUrlAsync(JsonElement payload)
    {
        var rawUrl = GetRequiredString(payload, "url");
        var allowPlaylist = payload.TryGetProperty("allowPlaylist", out var plProp) &&
                            plProp.ValueKind == JsonValueKind.True;

        var ytDlpPath = _engineManager.FindYtDlpExecutable()
            ?? throw new InvalidOperationException("ENGINE_MISSING_YTDLP");

        CancellationTokenSource cts;
        lock (_inspectLock)
        {
            _inspectCts?.Cancel();
            _inspectCts?.Dispose();
            _inspectCts = new CancellationTokenSource();
            cts = _inspectCts;
        }

        return await _ytDlpService.InspectAsync(ytDlpPath, rawUrl, allowPlaylist, cts.Token);
    }

    private DownloadItem HandleStartDownload(JsonElement payload)
    {
        var rawUrl = GetRequiredString(payload, "url");
        if (!PlatformDetector.TryNormalizeHttpUrl(rawUrl, out var normalizedUrl))
        {
            throw new InvalidOperationException("INVALID_URL");
        }

        var settings = _settingsService.Load();

        var format = settings.DefaultFormat;
        if (payload.TryGetProperty("format", out var fmtProp) &&
            fmtProp.ValueKind == JsonValueKind.String &&
            Enum.TryParse<DownloadFormat>(fmtProp.GetString(), true, out var parsedFmt))
        {
            format = parsedFmt;
        }

        var videoQuality = settings.DefaultVideoQuality;
        if (payload.TryGetProperty("videoQuality", out var vqProp) && TryParseVideoQuality(vqProp, out var parsedVq))
        {
            videoQuality = parsedVq;
        }

        var audioQuality = settings.DefaultAudioQuality;
        if (payload.TryGetProperty("audioQuality", out var aqProp) && TryParseAudioQuality(aqProp, out var parsedAq))
        {
            audioQuality = parsedAq;
        }

        var outputDir = payload.TryGetProperty("outputDirectory", out var dirProp) &&
                        dirProp.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(dirProp.GetString())
            ? dirProp.GetString()!
            : settings.OutputDirectory;

        var title = payload.TryGetProperty("title", out var titleProp) && titleProp.ValueKind == JsonValueKind.String
            ? titleProp.GetString() ?? normalizedUrl
            : normalizedUrl;

        var uploader = payload.TryGetProperty("uploader", out var upProp) && upProp.ValueKind == JsonValueKind.String
            ? upProp.GetString() ?? string.Empty
            : string.Empty;

        var thumbnailUrl = payload.TryGetProperty("thumbnailUrl", out var thumbProp) && thumbProp.ValueKind == JsonValueKind.String
            ? thumbProp.GetString() ?? string.Empty
            : string.Empty;

        var downloadPlaylist = payload.TryGetProperty("downloadPlaylist", out var plProp) &&
                               plProp.ValueKind == JsonValueKind.True;

        var item = new DownloadItem
        {
            Url = normalizedUrl,
            Title = string.IsNullOrWhiteSpace(title) ? normalizedUrl : title,
            Uploader = uploader,
            ThumbnailUrl = thumbnailUrl,
            Platform = PlatformDetector.DetectPlatform(normalizedUrl),
            Format = format,
            VideoQuality = videoQuality,
            AudioQuality = audioQuality,
            DownloadPlaylist = downloadPlaylist,
            EmbedThumbnail = settings.EmbedThumbnail,
            EmbedMetadata = settings.EmbedMetadata,
            OutputDirectory = outputDir
        };

        return _downloadManager.Enqueue(item);
    }

    private bool HandleClearCompleted()
    {
        _downloadManager.ClearCompleted();
        return true;
    }

    private async Task<EngineStatus> HandleInstallEnginesAsync(JsonElement payload)
    {
        var forceUpdate = payload.ValueKind == JsonValueKind.Object &&
                          payload.TryGetProperty("forceUpdate", out var prop) &&
                          prop.ValueKind == JsonValueKind.True;

        return await _engineManager.InstallOrUpdateAsync(
            forceUpdate,
            status => PostEvent("engineProgress", status));
    }

    private void PostResponse(string id, bool ok, object? data, string? error)
    {
        var message = JsonSerializer.Serialize(new
        {
            type = "response",
            id,
            ok,
            data,
            error
        }, SettingsService.JsonOptions);

        PostRawJson(message);
    }

    private void PostEvent(string eventName, object? data)
    {
        var message = JsonSerializer.Serialize(new
        {
            type = "event",
            @event = eventName,
            data
        }, SettingsService.JsonOptions);

        PostRawJson(message);
    }

    private void PostRawJson(string json)
    {
        _dispatcher.InvokeAsync(() =>
        {
            try
            {
                _getWebView()?.PostWebMessageAsJson(json);
            }
            catch
            {
                // Window or WebView may be closing
            }
        });
    }

    private static string GetRequiredString(JsonElement payload, string propName)
    {
        if (payload.ValueKind != JsonValueKind.Object ||
            !payload.TryGetProperty(propName, out var prop) ||
            prop.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(prop.GetString()))
        {
            throw new ArgumentException($"Missing required property '{propName}'.");
        }
        return prop.GetString()!;
    }

    private static bool TryParseVideoQuality(JsonElement el, out VideoQuality result)
    {
        result = VideoQuality.Best;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var num) && Enum.IsDefined(typeof(VideoQuality), num))
        {
            result = (VideoQuality)num;
            return true;
        }
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString()?.Trim().ToLowerInvariant();
            if (int.TryParse(s, out var parsedInt) && Enum.IsDefined(typeof(VideoQuality), parsedInt))
            {
                result = (VideoQuality)parsedInt;
                return true;
            }
            if (s == "best") { result = VideoQuality.Best; return true; }
            if (s is "4k" or "2160p" or "uhd4k") { result = VideoQuality.Uhd4K; return true; }
            if (s is "2k" or "1440p" or "qhd2k") { result = VideoQuality.Qhd2K; return true; }
            if (s is "1080p" or "fhd1080") { result = VideoQuality.Fhd1080; return true; }
            if (s is "720p" or "hd720") { result = VideoQuality.Hd720; return true; }
            if (s is "480p" or "sd480") { result = VideoQuality.Sd480; return true; }
            if (s is "360p" or "low360") { result = VideoQuality.Low360; return true; }
        }
        return false;
    }

    private static bool TryParseAudioQuality(JsonElement el, out AudioQuality result)
    {
        result = AudioQuality.Kbps320;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var num) && Enum.IsDefined(typeof(AudioQuality), num))
        {
            result = (AudioQuality)num;
            return true;
        }
        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString()?.Trim().ToLowerInvariant().Replace("kbps", "").Replace("k", "").Trim();
            if (int.TryParse(s, out var parsedInt) && Enum.IsDefined(typeof(AudioQuality), parsedInt))
            {
                result = (AudioQuality)parsedInt;
                return true;
            }
        }
        return false;
    }

    public void Dispose()
    {
        lock (_inspectLock)
        {
            _inspectCts?.Cancel();
            _inspectCts?.Dispose();
            _inspectCts = null;
        }
    }
}
