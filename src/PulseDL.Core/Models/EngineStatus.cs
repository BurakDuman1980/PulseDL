namespace PulseDL.Core.Models;

public sealed class EngineStatus
{
    public bool YtDlpAvailable { get; init; }
    public string? YtDlpPath { get; init; }
    public string? YtDlpVersion { get; init; }
    public bool FfmpegAvailable { get; init; }
    public string? FfmpegPath { get; init; }
    public string? FfmpegVersion { get; init; }
    public bool IsBusy { get; init; }
    public double Progress { get; init; }
    public string Stage { get; init; } = string.Empty;
    public string? Error { get; init; }
}
