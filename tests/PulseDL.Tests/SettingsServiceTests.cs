using PulseDL.Core.Models;
using PulseDL.Core.Services;
using Xunit;

namespace PulseDL.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "PulseDLTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void Load_WhenFileMissing_DefaultsToEnglish()
    {
        var svc = new SettingsService(Path.Combine(_tempDir, "settings.json"));
        var settings = svc.Load();

        Assert.Equal("en", settings.Language);
        Assert.Equal("dark", settings.Theme);
        Assert.Equal(DownloadFormat.Mp4, settings.DefaultFormat);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    [InlineData("es")]
    [InlineData("pt")]
    [InlineData("it")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("zh")]
    [InlineData("ja")]
    [InlineData("ko")]
    public void SaveAndLoad_PreservesAllTenSupportedLanguages(string lang)
    {
        var path = Path.Combine(_tempDir, $"settings_{lang}.json");
        var svc = new SettingsService(path);

        svc.Save(new AppSettings
        {
            Language = lang,
            Theme = "light",
            MaxConcurrentDownloads = 3,
            DefaultFormat = DownloadFormat.Mp3,
            DefaultAudioQuality = AudioQuality.Kbps256
        });

        var reloaded = svc.Load();
        Assert.Equal(lang, reloaded.Language);
        Assert.Equal("light", reloaded.Theme);
        Assert.Equal(3, reloaded.MaxConcurrentDownloads);
        Assert.Equal(DownloadFormat.Mp3, reloaded.DefaultFormat);
        Assert.Equal(AudioQuality.Kbps256, reloaded.DefaultAudioQuality);
    }

    [Fact]
    public void Save_NormalizesInvalidLanguageAndClampsConcurrency()
    {
        var path = Path.Combine(_tempDir, "invalid.json");
        var svc = new SettingsService(path);

        var saved = svc.Save(new AppSettings
        {
            Language = "xx-invalid",
            MaxConcurrentDownloads = 99
        });

        Assert.Equal("en", saved.Language);
        Assert.Equal(4, saved.MaxConcurrentDownloads);
    }

    [Fact]
    public void Load_WhenCorruptJson_FallsBackGracefully()
    {
        var path = Path.Combine(_tempDir, "corrupt.json");
        File.WriteAllText(path, "{ broken json !!!");
        var svc = new SettingsService(path);

        var loaded = svc.Load();
        Assert.Equal("en", loaded.Language);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
        }
    }
}
