using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services.Discogs;

internal static class DiscogsTrackPositionParser
{
    private static readonly Regex MultiDiscPattern = new(
        @"^(?:CD)?(?<disc>\d{1,2})[-.](?<track>\d{1,3})$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal static (int? Track, int? Disc) Parse(string? position)
    {
        if (string.IsNullOrWhiteSpace(position))
        {
            return (null, null);
        }

        string value = position.Trim();
        Match match = MultiDiscPattern.Match(value);

        if (match.Success && int.TryParse(match.Groups["disc"].Value, out int disc) && int.TryParse(match.Groups["track"].Value, out int track) && disc > 0 && track > 0)
        {
            return (track, disc);
        }

        if (Regex.IsMatch(value, @"^\d{1,3}$") && int.TryParse(value, out int singleTrack) && singleTrack > 0)
        {
            return (singleTrack, 1);
        }

        return (null, null);
    }
}
