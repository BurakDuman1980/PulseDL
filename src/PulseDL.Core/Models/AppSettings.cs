namespace PulseDL.Core.Models;

public sealed class AppSettings
{
    public static readonly string[] SupportedLanguages =
    [
        "en", "tr", "es", "pt", "it", "de", "fr", "zh", "ja", "ko"
    ];

    public string Language { get; set; } = "en";
    public string Theme { get; set; } = "dark";
    public string OutputDirectory { get; set; } = GetDefaultOutputDirectory();
    public DownloadFormat DefaultFormat { get; set; } = DownloadFormat.Mp4;
    public VideoQuality DefaultVideoQuality { get; set; } = VideoQuality.Best;
    public AudioQuality DefaultAudioQuality { get; set; } = AudioQuality.Kbps320;
    public int MaxConcurrentDownloads { get; set; } = 2;
    public bool EmbedThumbnail { get; set; } = true;
    public bool EmbedMetadata { get; set; } = true;
    public bool AutoAnalyzeClipboard { get; set; } = false;

    public static string GetDefaultOutputDirectory()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = Path.Combine(userProfile, "Downloads", "PulseDL");
        return downloads;
    }

    public void Normalize()
    {
        if (!SupportedLanguages.Contains(Language, StringComparer.OrdinalIgnoreCase))
        {
            Language = "en";
        }
        else
        {
            Language = Language.ToLowerInvariant();
        }

        Theme = string.Equals(Theme, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        MaxConcurrentDownloads = Math.Clamp(MaxConcurrentDownloads, 1, 4);

        if (string.IsNullOrWhiteSpace(OutputDirectory))
        {
            OutputDirectory = GetDefaultOutputDirectory();
        }
    }
}
