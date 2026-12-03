using System.Collections.Concurrent;
using System.Diagnostics;
using PulseDL.Core.Models;

namespace PulseDL.Core.Services;

public sealed class DownloadManager : IDisposable
{
    private readonly EngineManager _engineManager;
    private readonly YtDlpService _ytDlpService;
    private readonly List<DownloadItem> _items = [];
    private readonly object _itemsLock = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeCts = new();
    private readonly ConcurrentDictionary<string, Process> _activeProcesses = new();
    private readonly SemaphoreSlim _workerGate = new(1, 1);
    private int _maxConcurrent = 2;
    private int _runningCount;
    private bool _disposed;

    public DownloadManager(EngineManager engineManager, YtDlpService ytDlpService, int maxConcurrent = 2)
    {
        _engineManager = engineManager;
        _ytDlpService = ytDlpService;
        _maxConcurrent = Math.Clamp(maxConcurrent, 1, 4);
    }

    public event Action<DownloadItem>? ItemUpdated;
    public event Action<IReadOnlyList<DownloadItem>>? QueueChanged;

    public void SetMaxConcurrent(int maxConcurrent)
    {
        _maxConcurrent = Math.Clamp(maxConcurrent, 1, 4);
        _ = DispatchQueueAsync();
    }

    public IReadOnlyList<DownloadItem> GetItemsSnapshot()
    {
        lock (_itemsLock)
        {
            return _items.Select(CloneItem).ToList();
        }
    }

    public DownloadItem Enqueue(DownloadItem item)
    {
        lock (_itemsLock)
        {
            _items.Insert(0, item);
        }

        NotifyQueueChanged();
        _ = DispatchQueueAsync();
        return CloneItem(item);
    }

    public bool Cancel(string id)
    {
        DownloadItem? target;
        lock (_itemsLock)
        {
            target = _items.FirstOrDefault(x => x.Id == id);
            if (target is null)
            {
                return false;
            }

            if (target.Status is DownloadStatus.Completed or DownloadStatus.Cancelled or DownloadStatus.Failed)
            {
                return false;
            }

            if (target.Status is DownloadStatus.Queued or DownloadStatus.FetchingInfo)
            {
                target.Status = DownloadStatus.Cancelled;
                target.SpeedText = string.Empty;
                target.EtaText = string.Empty;
            }
        }

        if (_activeCts.TryGetValue(id, out var cts))
        {
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        if (_activeProcesses.TryGetValue(id, out var proc))
        {
            YtDlpService.TryKillProcessTree(proc);
        }

        NotifyItemUpdated(target);
        return true;
    }

    public bool Retry(string id)
    {
        DownloadItem? target;
        lock (_itemsLock)
        {
            target = _items.FirstOrDefault(x => x.Id == id);
            if (target is null || target.Status is not (DownloadStatus.Failed or DownloadStatus.Cancelled))
            {
                return false;
            }

            target.Status = DownloadStatus.Queued;
            target.Progress = 0;
            target.SpeedText = string.Empty;
            target.EtaText = string.Empty;
            target.ErrorMessage = null;
            target.CompletedAtUtc = null;
        }

        NotifyItemUpdated(target);
        _ = DispatchQueueAsync();
        return true;
    }

    public bool Remove(string id)
    {
        Cancel(id);
        bool removed;
        lock (_itemsLock)
        {
            removed = _items.RemoveAll(x => x.Id == id) > 0;
        }

        if (removed)
        {
            NotifyQueueChanged();
        }

        return removed;
    }

    public void ClearCompleted()
    {
        int removed;
        lock (_itemsLock)
        {
            removed = _items.RemoveAll(x =>
                x.Status is DownloadStatus.Completed or DownloadStatus.Cancelled or DownloadStatus.Failed);
        }

        if (removed > 0)
        {
            NotifyQueueChanged();
        }
    }

    public DownloadItem? FindById(string id)
    {
        lock (_itemsLock)
        {
            var found = _items.FirstOrDefault(x => x.Id == id);
            return found is null ? null : CloneItem(found);
        }
    }

    private async Task DispatchQueueAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _workerGate.WaitAsync();
        try
        {
            while (!_disposed && Volatile.Read(ref _runningCount) < _maxConcurrent)
            {
                DownloadItem? next = null;
                lock (_itemsLock)
                {
                    next = _items.LastOrDefault(x => x.Status == DownloadStatus.Queued);
                    if (next is not null)
                    {
                        next.Status = DownloadStatus.FetchingInfo;
                        next.Progress = 0;
                        next.ErrorMessage = null;
                    }
                }

                if (next is null)
                {
                    break;
                }

                Interlocked.Increment(ref _runningCount);
                var cts = new CancellationTokenSource();
                _activeCts[next.Id] = cts;
                NotifyItemUpdated(next);
                _ = Task.Run(() => RunDownloadAsync(next, cts));
            }
        }
        finally
        {
            _workerGate.Release();
        }
    }

    private async Task RunDownloadAsync(DownloadItem item, CancellationTokenSource cts)
    {
        try
        {
            cts.Token.ThrowIfCancellationRequested();

            var ytDlpPath = _engineManager.FindYtDlpExecutable()
                ?? throw new InvalidOperationException("ENGINE_MISSING_YTDLP");

            var ffmpegDir = _engineManager.FindFfmpegDirectory();
            if (item.Format == DownloadFormat.Mp3 && string.IsNullOrWhiteSpace(ffmpegDir))
            {
                throw new InvalidOperationException("ENGINE_MISSING_FFMPEG");
            }

            if (string.IsNullOrWhiteSpace(item.Title) || item.Title == item.Url)
            {
                try
                {
                    var info = await _ytDlpService.InspectAsync(ytDlpPath, item.Url, item.DownloadPlaylist, cts.Token);
                    lock (_itemsLock)
                    {
                        item.Title = info.Title;
                        item.Uploader = info.Uploader;
                        item.ThumbnailUrl = info.ThumbnailUrl;
                        item.Platform = info.Platform;
                    }
                    NotifyItemUpdated(item);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Proceed directly to download even if metadata pre-fetch fails
                }
            }

            cts.Token.ThrowIfCancellationRequested();

            lock (_itemsLock)
            {
                if (item.Status == DownloadStatus.Cancelled)
                {
                    return;
                }
                item.Status = DownloadStatus.Downloading;
            }
            NotifyItemUpdated(item);

            await _ytDlpService.DownloadAsync(
                item,
                ytDlpPath,
                ffmpegDir,
                updated => NotifyItemUpdated(updated),
                proc => _activeProcesses[item.Id] = proc,
                proc => _activeProcesses.TryRemove(new KeyValuePair<string, Process>(item.Id, proc)),
                cts.Token);

            lock (_itemsLock)
            {
                item.Status = DownloadStatus.Completed;
                item.Progress = 100.0;
                item.SpeedText = string.Empty;
                item.EtaText = string.Empty;
                item.CompletedAtUtc = DateTime.UtcNow;
            }
        }
        catch (OperationCanceledException)
        {
            lock (_itemsLock)
            {
                item.Status = DownloadStatus.Cancelled;
                item.SpeedText = string.Empty;
                item.EtaText = string.Empty;
            }
        }
        catch (Exception ex)
        {
            lock (_itemsLock)
            {
                if (cts.IsCancellationRequested || item.Status == DownloadStatus.Cancelled)
                {
                    item.Status = DownloadStatus.Cancelled;
                }
                else
                {
                    item.Status = DownloadStatus.Failed;
                    item.ErrorMessage = ex.Message;
                }
                item.SpeedText = string.Empty;
                item.EtaText = string.Empty;
            }
        }
        finally
        {
            _activeCts.TryRemove(new KeyValuePair<string, CancellationTokenSource>(item.Id, cts));
            cts.Dispose();
            _activeProcesses.TryRemove(item.Id, out _);
            NotifyItemUpdated(item);
            Interlocked.Decrement(ref _runningCount);
            _ = DispatchQueueAsync();
        }
    }

    private void NotifyItemUpdated(DownloadItem item)
    {
        ItemUpdated?.Invoke(CloneItem(item));
    }

    private void NotifyQueueChanged()
    {
        QueueChanged?.Invoke(GetItemsSnapshot());
    }

    private static DownloadItem CloneItem(DownloadItem source) => new()
    {
        Id = source.Id,
        Url = source.Url,
        Title = source.Title,
        Uploader = source.Uploader,
        ThumbnailUrl = source.ThumbnailUrl,
        Platform = source.Platform,
        Format = source.Format,
        VideoQuality = source.VideoQuality,
        AudioQuality = source.AudioQuality,
        DownloadPlaylist = source.DownloadPlaylist,
        EmbedThumbnail = source.EmbedThumbnail,
        EmbedMetadata = source.EmbedMetadata,
        OutputDirectory = source.OutputDirectory,
        OutputFilePath = source.OutputFilePath,
        Status = source.Status,
        Progress = source.Progress,
        SpeedText = source.SpeedText,
        EtaText = source.EtaText,
        SizeText = source.SizeText,
        ErrorMessage = source.ErrorMessage,
        CreatedAtUtc = source.CreatedAtUtc,
        CompletedAtUtc = source.CompletedAtUtc
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        foreach (var cts in _activeCts.Values)
        {
            try { cts.Cancel(); } catch { }
        }

        foreach (var proc in _activeProcesses.Values)
        {
            YtDlpService.TryKillProcessTree(proc);
        }

        _workerGate.Dispose();
    }
}
