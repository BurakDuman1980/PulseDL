using PulseDL.Core.Models;
using PulseDL.Core.Services;
using Xunit;

namespace PulseDL.Tests;

public class PlatformDetectorTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", true, PlatformType.YouTube)]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", true, PlatformType.YouTube)]
    [InlineData("youtube.com/shorts/abc123", true, PlatformType.YouTube)]
    [InlineData("https://www.tiktok.com/@creator/video/71234567890", true, PlatformType.TikTok)]
    [InlineData("https://vm.tiktok.com/ZM8xyz/", true, PlatformType.TikTok)]
    [InlineData("https://www.instagram.com/reel/CxYz123/", true, PlatformType.Instagram)]
    [InlineData("https://x.com/user/status/12345", true, PlatformType.TwitterX)]
    [InlineData("https://twitter.com/user/status/12345", true, PlatformType.TwitterX)]
    [InlineData("https://fb.watch/abc123/", true, PlatformType.Facebook)]
    [InlineData("https://soundcloud.com/artist/track", true, PlatformType.SoundCloud)]
    [InlineData("https://vimeo.com/123456", true, PlatformType.Vimeo)]
    [InlineData("https://example.org/video.mp4", true, PlatformType.Other)]
    [InlineData("file:///C:/test.mp4", false, PlatformType.Unknown)]
    [InlineData("javascript:alert(1)", false, PlatformType.Unknown)]
    [InlineData("not a url", false, PlatformType.Unknown)]
    [InlineData("", false, PlatformType.Unknown)]
    public void TryNormalizeAndDetectPlatform_WorksAsExpected(string input, bool expectedValid, PlatformType expectedPlatform)
    {
        var valid = PlatformDetector.TryNormalizeHttpUrl(input, out var normalized);
        Assert.Equal(expectedValid, valid);
        if (expectedValid)
        {
            Assert.StartsWith("http", normalized);
        }

        Assert.Equal(expectedPlatform, PlatformDetector.DetectPlatform(input));
    }

    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PL12345", true)]
    [InlineData("https://www.youtube.com/watch?v=abc&list=PL12345", true)]
    [InlineData("https://www.youtube.com/watch?v=abc", false)]
    [InlineData("https://www.tiktok.com/@creator/video/123?list=1", false)]
    public void IsLikelyPlaylistUrl_DetectsYouTubePlaylists(string url, bool expected)
    {
        Assert.Equal(expected, PlatformDetector.IsLikelyPlaylistUrl(url));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(45, "0:45")]
    [InlineData(125, "2:05")]
    [InlineData(3665, "1:01:05")]
    public void FormatDuration_FormatsCleanly(double seconds, string expected)
    {
        Assert.Equal(expected, PlatformDetector.FormatDuration(seconds));
    }
}
