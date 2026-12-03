namespace PulseDL.Core.Models;

public sealed class DownloadItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public required string Url { get; init; }
    public string Title { get; set; } = string.Empty;
    public string Uploader { get; set; } = string.Empty;
    public string ThumbnailUrl { get; set; } = string.Empty;
    public PlatformType Platform { get; set; } = PlatformType.Unknown;
    public DownloadFormat Format { get; init; } = DownloadFormat.Mp4;
    public VideoQuality VideoQuality { get; init; } = VideoQuality.Best;
    public AudioQuality AudioQuality { get; init; } = AudioQuality.Kbps320;
    public bool DownloadPlaylist { get; init; }
    public bool EmbedThumbnail { get; init; } = true;
    public bool EmbedMetadata { get; init; } = true;
    public required string OutputDirectory { get; init; }
    public string? OutputFilePath { get; set; }
    public DownloadStatus Status { get; set; } = DownloadStatus.Queued;
    public double Progress { get; set; }
    public string SpeedText { get; set; } = string.Empty;
    public string EtaText { get; set; } = string.Empty;
    public string SizeText { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }

    public string QualityBadge => Format == DownloadFormat.Mp3
        ? $"{(int)AudioQuality} kbps"
        : VideoQuality == VideoQuality.Best
            ? "BEST"
            : $"{(int)VideoQuality}p";
}
