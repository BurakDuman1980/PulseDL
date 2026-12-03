using PulseDL.Core.Models;

namespace PulseDL.Core.Services;

public static class PlatformDetector
{
    private static readonly HashSet<string> KnownDomainPrefixes =
    [
        "youtube.com", "youtu.be", "tiktok.com", "instagram.com", "instagr.am",
        "twitter.com", "x.com", "facebook.com", "fb.watch", "soundcloud.com",
        "twitch.tv", "vimeo.com", "reddit.com", "v.redd.it", "dailymotion.com"
    ];

    public static bool TryNormalizeHttpUrl(string? rawInput, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            return false;
        }

        var trimmed = rawInput.Trim();

        if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            var lower = trimmed.ToLowerInvariant();
            if (lower.StartsWith("www.", StringComparison.Ordinal) ||
                KnownDomainPrefixes.Any(d => lower.StartsWith(d + "/", StringComparison.Ordinal) || lower.Equals(d, StringComparison.Ordinal)))
            {
                trimmed = "https://" + trimmed;
            }
            else
            {
                return false;
            }
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(uri.Host) || !uri.Host.Contains('.', StringComparison.Ordinal))
        {
            return false;
        }

        normalizedUrl = uri.AbsoluteUri;
        return true;
    }

    public static PlatformType DetectPlatform(string? url)
    {
        if (!TryNormalizeHttpUrl(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return PlatformType.Unknown;
        }

        var host = uri.Host.ToLowerInvariant();

        if (MatchesDomain(host, "youtube.com") || MatchesDomain(host, "youtu.be") || MatchesDomain(host, "youtube-nocookie.com"))
        {
            return PlatformType.YouTube;
        }

        if (MatchesDomain(host, "tiktok.com"))
        {
            return PlatformType.TikTok;
        }

        if (MatchesDomain(host, "instagram.com") || MatchesDomain(host, "instagr.am"))
        {
            return PlatformType.Instagram;
        }

        if (MatchesDomain(host, "x.com") || MatchesDomain(host, "twitter.com") || MatchesDomain(host, "t.co"))
        {
            return PlatformType.TwitterX;
        }

        if (MatchesDomain(host, "facebook.com") || MatchesDomain(host, "fb.watch") || MatchesDomain(host, "fb.com"))
        {
            return PlatformType.Facebook;
        }

        if (MatchesDomain(host, "soundcloud.com") || MatchesDomain(host, "snd.sc"))
        {
            return PlatformType.SoundCloud;
        }

        if (MatchesDomain(host, "twitch.tv"))
        {
            return PlatformType.Twitch;
        }

        if (MatchesDomain(host, "vimeo.com"))
        {
            return PlatformType.Vimeo;
        }

        if (MatchesDomain(host, "reddit.com") || MatchesDomain(host, "redd.it"))
        {
            return PlatformType.Reddit;
        }

        return PlatformType.Other;
    }

    public static bool IsLikelyPlaylistUrl(string? url)
    {
        if (!TryNormalizeHttpUrl(url, out var normalized) || !Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        if (!MatchesDomain(host, "youtube.com") && !MatchesDomain(host, "youtu.be"))
        {
            return false;
        }

        var path = uri.AbsolutePath.ToLowerInvariant();
        if (path.StartsWith("/playlist", StringComparison.Ordinal))
        {
            return true;
        }

        return uri.Query.Contains("list=", StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatDuration(double totalSeconds)
    {
        if (totalSeconds <= 0 || double.IsNaN(totalSeconds) || double.IsInfinity(totalSeconds))
        {
            return string.Empty;
        }

        var ts = TimeSpan.FromSeconds(Math.Round(totalSeconds));
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }

    private static bool MatchesDomain(string host, string domain)
    {
        return host.Equals(domain, StringComparison.Ordinal) ||
               host.EndsWith("." + domain, StringComparison.Ordinal);
    }
}
