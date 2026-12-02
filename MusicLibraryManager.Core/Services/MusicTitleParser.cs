using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services;

internal static class MusicTitleParser
{
    private static readonly Regex TrailingSuffix = new(
        @"\s*[\(\[](?<version>[^\(\)\[\]]+)[\)\]]\s*$",
        RegexOptions.Compiled);

    private static readonly Regex VersionMarker = new(
        @"\b(?:Live|Unplugged|A[\s-]?Capp?ella|Remix|Mix|Edit|Version|Demo|Instrumental|Acoustic|Radio|Remaster(?:ed)?|Karaoke|Orchestral|Alternate|Alternative|Extended|Session|Rehearsal|Rework|Club)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static (string Title, string? VersionInfo, bool IsLiveVersion) Parse(string title)
    {
        string original = title.Trim();
        Match suffix = TrailingSuffix.Match(original);

        if (!suffix.Success)
        {
            return (original, null, false);
        }

        string version = suffix.Groups["version"].Value.Trim();

        if (!VersionMarker.IsMatch(version))
        {
            return (original, null, false);
        }

        string cleanTitle = original[..suffix.Index].Trim();
        bool isLive = Regex.IsMatch(version, @"\bLive\b", RegexOptions.IgnoreCase);

        return cleanTitle.Length > 0
            ? (cleanTitle, version, isLive)
            : (original, null, false);
    }

    public static (string Artist, string Title) ParseFilename(string filename)
    {
        string name = Path.GetFileNameWithoutExtension(filename).Trim();

        Match numberedTrack = Regex.Match(name, @"^\d{1,3}\s*[-_.]\s*(?<title>.+)$");

        if (numberedTrack.Success)
        {
            return ("", numberedTrack.Groups["title"].Value.Trim());
        }

        int separator = name.IndexOf(" - ", StringComparison.Ordinal);

        if (separator > 0)
        {
            return (name[..separator].Trim(), name[(separator + 3)..].Trim());
        }

        return ("", int.TryParse(name, out _) ? "" : name);
    }
}