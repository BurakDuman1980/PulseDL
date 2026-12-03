using PulseDL.Core.Models;
using PulseDL.Core.Services;
using Xunit;

namespace PulseDL.Tests;

public class DownloadManagerTests : IDisposable
{
    private readonly DownloadManager _manager;

    public DownloadManagerTests()
    {
        var engineManager = new EngineManager(Path.Combine(Path.GetTempPath(), "PulseDLEmptyBin_" + Guid.NewGuid().ToString("N")));
        var ytDlpService = new YtDlpService();
        _manager = new DownloadManager(engineManager, ytDlpService, maxConcurrent: 1);
    }

    [Fact]
    public void EnqueueRemoveAndClearCompleted_UpdatesQueueCorrectly()
    {
        var item = new DownloadItem
        {
            Url = "https://www.youtube.com/watch?v=test1",
            Title = "Test Video",
            Format = DownloadFormat.Mp4,
            OutputDirectory = Path.GetTempPath()
        };

        var added = _manager.Enqueue(item);
        Assert.Equal(item.Id, added.Id);
        Assert.Single(_manager.GetItemsSnapshot());

        _manager.Cancel(item.Id);
        var afterCancel = _manager.FindById(item.Id);
        Assert.NotNull(afterCancel);
        Assert.True(afterCancel.Status is DownloadStatus.Cancelled or DownloadStatus.Failed);

        _manager.ClearCompleted();
        Assert.Empty(_manager.GetItemsSnapshot());
    }

    public void Dispose()
    {
        _manager.Dispose();
    }
}
