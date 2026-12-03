using PulseDL.Core.Models;
using PulseDL.Core.Services;
using Xunit;

namespace PulseDL.Tests;

public class YtDlpServiceJsonTests
{
    [Fact]
    public void ParseMediaInfoJson_ExtractsUnicodeTitleFormatsAndDuration()
    {
        const string json = """
        {
          "id": "abc123",
          "title": "Türkçe Şarkı & 日本語テスト 한국어",
          "uploader": "TestChannel",
          "thumbnail": "https://img.example.com/thumb.jpg",
          "duration": 185,
          "extractor_key": "Youtube",
          "formats": [
            { "height": 360, "vcodec": "avc1" },
            { "height": 1080, "vcodec": "avc1" },
            { "height": 720, "vcodec": "vp9" },
            { "height": null, "vcodec": "none" }
          ]
        }
        """;

        var info = YtDlpService.ParseMediaInfoJson(json, "https://www.youtube.com/watch?v=abc123");

        Assert.Equal("abc123", info.Id);
        Assert.Equal("Türkçe Şarkı & 日本語テスト 한국어", info.Title);
        Assert.Equal("TestChannel", info.Uploader);
        Assert.Equal("3:05", info.DurationFormatted);
        Assert.Equal(PlatformType.YouTube, info.Platform);
        Assert.False(info.IsPlaylist);
        Assert.Equal([1080, 720, 360], info.AvailableHeights);
    }

    [Fact]
    public void ParseMediaInfoJson_ParsesPlaylistMetadataAndFallbackThumbnail()
    {
        const string json = """
        {
          "_type": "playlist",
          "id": "PL999",
          "title": "My Favorites",
          "uploader": "Curator",
          "entries": [
            { "id": "v1", "thumbnail": "https://img.example.com/first.jpg" },
            { "id": "v2" }
          ]
        }
        """;

        var info = YtDlpService.ParseMediaInfoJson(json, "https://www.youtube.com/playlist?list=PL999");

        Assert.True(info.IsPlaylist);
        Assert.Equal(2, info.PlaylistCount);
        Assert.Equal("My Favorites", info.PlaylistTitle);
        Assert.Equal("https://img.example.com/first.jpg", info.ThumbnailUrl);
    }
}
