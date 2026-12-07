using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace BookMyMovie.Web.Services;

/// <summary>Only a YouTube video id is stored, never a raw URL, so trailers always embed from youtube-nocookie.com.</summary>
public static partial class YouTube
{
    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdPattern();

    /// <summary>Accepts a watch/share/embed/shorts URL or a bare id. Empty input is valid and means "no trailer".</summary>
    public static bool TryGetVideoId(string? input, out string? videoId)
    {
        videoId = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return true;
        }

        input = input.Trim();
        if (VideoIdPattern().IsMatch(input))
        {
            videoId = input;
            return true;
        }

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (host.StartsWith("m.", StringComparison.Ordinal)) host = host[2..];
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        var candidate = host switch
        {
            "youtu.be" => segments.FirstOrDefault(),
            "youtube.com" or "youtube-nocookie.com" when uri.AbsolutePath == "/watch" =>
                QueryHelpers.ParseQuery(uri.Query).TryGetValue("v", out var value) ? value.ToString() : null,
            "youtube.com" or "youtube-nocookie.com" when segments.Length >= 2 && segments[0] is "embed" or "shorts" or "live" =>
                segments[1],
            _ => null,
        };

        if (candidate is not null && VideoIdPattern().IsMatch(candidate))
        {
            videoId = candidate;
            return true;
        }

        return false;
    }
}
