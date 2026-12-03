using PulseDL.Core.Models;
using PulseDL.Core.Services;
using Xunit;

namespace PulseDL.Tests;

public class ProgressParserTests
{
    [Fact]
    public void ParseLine_ParsesStructuredProgressLine()
    {
        var parsed = ProgressParser.ParseLine("PULSE_PROG|downloading| 42.7%| 3.45MiB/s|00:14|~50.00MiB|21350000|50000000");

        Assert.NotNull(parsed);
        Assert.Equal(DownloadStatus.Downloading, parsed.SuggestedStatus);
        Assert.Equal(42.7, parsed.Percent!.Value, 1);
        Assert.Equal("3.45MiB/s", parsed.SpeedText);
        Assert.Equal("00:14", parsed.EtaText);
        Assert.Equal("~50.00MiB", parsed.SizeText);
    }

    [Fact]
    public void ParseLine_ComputesPercentFromBytesWhenPercentStrMissing()
    {
        var parsed = ProgressParser.ParseLine("PULSE_PROG|downloading|NA|NA|NA|NA|250|1000");

        Assert.NotNull(parsed);
        Assert.Equal(25.0, parsed.Percent!.Value, 1);
        Assert.Equal(string.Empty, parsed.SpeedText);
        Assert.Equal("1000 B", parsed.SizeText);
    }

    [Fact]
    public void ParseLine_FinishedTransitionsToProcessing()
    {
        var parsed = ProgressParser.ParseLine("PULSE_PROG|finished|100%|NA|NA|12.3MiB|100|100");

        Assert.NotNull(parsed);
        Assert.Equal(DownloadStatus.Processing, parsed.SuggestedStatus);
        Assert.Equal(100.0, parsed.Percent);
    }

    [Fact]
    public void ParseLine_ParsesPulseFileAndPostProcessorLines()
    {
        var fileParsed = ProgressParser.ParseLine(@"PULSE_FILE|C:\Users\Test\Downloads\Şarkı [abc].mp3");
        Assert.NotNull(fileParsed);
        Assert.Equal(@"C:\Users\Test\Downloads\Şarkı [abc].mp3", fileParsed.OutputFilePath);

        var mergerParsed = ProgressParser.ParseLine(@"[Merger] Merging formats into ""C:\Downloads\Video.mp4""");
        Assert.NotNull(mergerParsed);
        Assert.Equal(DownloadStatus.Processing, mergerParsed.SuggestedStatus);
        Assert.Equal(@"C:\Downloads\Video.mp4", mergerParsed.OutputFilePath);

        var audioParsed = ProgressParser.ParseLine(@"[ExtractAudio] Destination: C:\Downloads\Audio.mp3");
        Assert.NotNull(audioParsed);
        Assert.Equal(DownloadStatus.Processing, audioParsed.SuggestedStatus);
        Assert.Equal(@"C:\Downloads\Audio.mp3", audioParsed.OutputFilePath);
    }
}
