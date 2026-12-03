using PulseDL.Core.Models;
using PulseDL.Core.Services;
using Xunit;

namespace PulseDL.Tests;

public class ArgumentBuilderTests
{
    [Fact]
    public void BuildInspectArguments_RespectsPlaylistFlagAndEndsWithSeparatorAndUrl()
    {
        var single = ArgumentBuilder.BuildInspectArguments("https://www.youtube.com/watch?v=abc", allowPlaylist: false);
        Assert.Contains("--no-playlist", single);
        Assert.Contains("--dump-single-json", single);
        Assert.Equal("--", single[^2]);
        Assert.Equal("https://www.youtube.com/watch?v=abc", single[^1]);

        var playlist = ArgumentBuilder.BuildInspectArguments("https://www.youtube.com/playlist?list=PL1", allowPlaylist: true);
        Assert.Contains("--yes-playlist", playlist);
    }

    [Fact]
    public void BuildDownloadArguments_Mp4WithFfmpeg_ConfiguresMergeAndQuality()
    {
        var item = new DownloadItem
        {
            Url = "https://www.youtube.com/watch?v=test",
            Format = DownloadFormat.Mp4,
            VideoQuality = VideoQuality.Fhd1080,
            OutputDirectory = @"C:\Downloads\PulseDL",
            EmbedMetadata = true,
            EmbedThumbnail = true
        };

        var args = ArgumentBuilder.BuildDownloadArguments(item, @"C:\Tools\ffmpeg\bin");

        Assert.Contains("--ffmpeg-location", args);
        Assert.Contains(@"C:\Tools\ffmpeg\bin", args);
        Assert.Contains("--merge-output-format", args);
        Assert.Contains("mp4", args);
        Assert.Contains("bv*[height<=1080]+ba/b[height<=1080]/bv*+ba/b", args);
        Assert.Contains("--windows-filenames", args);
        Assert.Contains("--add-metadata", args);
        Assert.Contains("--embed-thumbnail", args);
        Assert.Equal("--", args[^2]);
        Assert.Equal(item.Url, args[^1]);
    }

    [Fact]
    public void BuildDownloadArguments_Mp3_ConfiguresAudioExtractionAndBitrate()
    {
        var item = new DownloadItem
        {
            Url = "https://www.tiktok.com/@u/video/1",
            Format = DownloadFormat.Mp3,
            AudioQuality = AudioQuality.Kbps320,
            OutputDirectory = @"C:\Music",
            EmbedMetadata = true,
            EmbedThumbnail = true
        };

        var args = ArgumentBuilder.BuildDownloadArguments(item, @"C:\bin");

        Assert.Contains("-x", args);
        Assert.Contains("--audio-format", args);
        Assert.Contains("mp3", args);
        Assert.Contains("--audio-quality", args);
        Assert.Contains("320K", args);
        Assert.Contains("--embed-thumbnail", args);
        Assert.Contains("--add-metadata", args);
    }

    [Fact]
    public void BuildDownloadArguments_PlaylistUsesPlaylistSubfolderTemplate()
    {
        var item = new DownloadItem
        {
            Url = "https://www.youtube.com/playlist?list=PL1",
            Format = DownloadFormat.Mp4,
            VideoQuality = VideoQuality.Best,
            DownloadPlaylist = true,
            OutputDirectory = @"C:\Downloads"
        };

        var args = ArgumentBuilder.BuildDownloadArguments(item, @"C:\bin");
        Assert.Contains("--yes-playlist", args);
        var oIndex = args.ToList().IndexOf("-o");
        Assert.True(oIndex >= 0);
        Assert.Contains("%(playlist_title)", args[oIndex + 1]);
        Assert.Contains("%(playlist_index)", args[oIndex + 1]);
    }
}
