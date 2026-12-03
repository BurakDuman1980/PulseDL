using System.Text.Json.Serialization;

namespace PulseDL.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlatformType
{
    Unknown,
    YouTube,
    TikTok,
    Instagram,
    TwitterX,
    Facebook,
    SoundCloud,
    Twitch,
    Vimeo,
    Reddit,
    Other
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DownloadFormat
{
    Mp4,
    Mp3
}

public enum VideoQuality
{
    Best = 0,
    Uhd4K = 2160,
    Qhd2K = 1440,
    Fhd1080 = 1080,
    Hd720 = 720,
    Sd480 = 480,
    Low360 = 360
}

public enum AudioQuality
{
    Kbps320 = 320,
    Kbps256 = 256,
    Kbps192 = 192,
    Kbps128 = 128
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DownloadStatus
{
    Queued,
    FetchingInfo,
    Downloading,
    Processing,
    Completed,
    Cancelled,
    Failed
}
