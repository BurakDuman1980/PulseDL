using PulseDL.Core.Models;

namespace PulseDL.Core.Services;

public static class ArgumentBuilder
{
    public const string ProgressTemplate =
        "download:PULSE_PROG|%(progress.status)s|%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s|%(progress._total_bytes_estimate_str)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s";

    public const string AfterMovePrintTemplate = "after_move:PULSE_FILE|%(filepath)s";

    public static IReadOnlyList<string> BuildInspectArguments(string url, bool allowPlaylist)
    {
        var args = new List<string>
        {
            "--dump-single-json",
            "--no-warnings",
            "--encoding", "utf-8",
            "--skip-download",
            "--flat-playlist"
        };

        if (!allowPlaylist)
        {
            args.Add("--no-playlist");
        }
        else
        {
            args.Add("--yes-playlist");
        }

        args.Add("--");
        args.Add(url);
        return args;
    }

    public static IReadOnlyList<string> BuildDownloadArguments(DownloadItem item, string? ffmpegDirectory)
    {
        var args = new List<string>
        {
            "--newline",
            "--encoding", "utf-8",
            "--no-warnings",
            "--windows-filenames",
            "--progress-template", ProgressTemplate,
            "--print", AfterMovePrintTemplate
        };

        var hasFfmpeg = !string.IsNullOrWhiteSpace(ffmpegDirectory);
        if (hasFfmpeg)
        {
            args.Add("--ffmpeg-location");
            args.Add(ffmpegDirectory!);
        }

        if (item.DownloadPlaylist)
        {
            args.Add("--yes-playlist");
            args.Add("-o");
            args.Add(Path.Combine(item.OutputDirectory, "%(playlist_title).80B", "%(playlist_index)03d - %(title).140B [%(id)s].%(ext)s"));
        }
        else
        {
            args.Add("--no-playlist");
            args.Add("-o");
            args.Add(Path.Combine(item.OutputDirectory, "%(title).160B [%(id)s].%(ext)s"));
        }

        if (item.Format == DownloadFormat.Mp3)
        {
            args.Add("-x");
            args.Add("--audio-format");
            args.Add("mp3");
            args.Add("--audio-quality");
            args.Add($"{(int)item.AudioQuality}K");
        }
        else
        {
            if (hasFfmpeg)
            {
                if (item.VideoQuality == VideoQuality.Best)
                {
                    args.Add("-f");
                    args.Add("bv*+ba/b");
                    args.Add("--merge-output-format");
                    args.Add("mp4");
                    args.Add("-S");
                    args.Add("res,ext:mp4:m4a,vcodec:h264");
                }
                else
                {
                    var maxH = (int)item.VideoQuality;
                    args.Add("-f");
                    args.Add($"bv*[height<={maxH}]+ba/b[height<={maxH}]/bv*+ba/b");
                    args.Add("--merge-output-format");
                    args.Add("mp4");
                    args.Add("-S");
                    args.Add($"res:{maxH},ext:mp4:m4a,vcodec:h264");
                }
            }
            else
            {
                if (item.VideoQuality == VideoQuality.Best)
                {
                    args.Add("-f");
                    args.Add("b[ext=mp4]/b");
                }
                else
                {
                    var maxH = (int)item.VideoQuality;
                    args.Add("-f");
                    args.Add($"b[height<={maxH}][ext=mp4]/b[ext=mp4]/b");
                }
            }
        }

        if (item.EmbedMetadata)
        {
            args.Add("--add-metadata");
        }

        if (item.EmbedThumbnail && hasFfmpeg)
        {
            args.Add("--embed-thumbnail");
        }

        args.Add("--");
        args.Add(item.Url);
        return args;
    }
}
