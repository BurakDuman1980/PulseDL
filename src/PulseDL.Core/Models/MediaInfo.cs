namespace PulseDL.Core.Models;

public sealed class MediaInfo
{
    public string Id { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Uploader { get; init; } = string.Empty;
    public string ThumbnailUrl { get; init; } = string.Empty;
    public double DurationSeconds { get; init; }
    public string DurationFormatted { get; init; } = string.Empty;
    public PlatformType Platform { get; init; } = PlatformType.Unknown;
    public string ExtractorKey { get; init; } = string.Empty;
    public bool IsPlaylist { get; init; }
    public int PlaylistCount { get; init; }
    public string? PlaylistTitle { get; init; }
    public List<int> AvailableHeights { get; init; } = [];
}
