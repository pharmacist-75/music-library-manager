using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services.Discogs;

internal static class DiscogsSeasonTitle
{
    private static readonly Regex SeasonPattern = new(@"^(?<series>.+?)\s*(?:[-–:]\s*)?(?:Season|Series)\s*(?<number>\d+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal static bool TryParse(string title, out string series, out int season)
    {
        series = "";
        season = 0;

        Match match = SeasonPattern.Match(title);

        if (!match.Success || !int.TryParse(match.Groups["number"].Value, out season))
        {
            return false;
        }

        series = match.Groups["series"].Value.Trim().TrimEnd('-', '–', ':').Trim();
        return series.Length > 0;
    }

    internal static bool Matches(string found, string wanted)
    {
        if (!TryParse(found, out string foundSeries, out int foundSeason) || !TryParse(wanted, out string wantedSeries, out int wantedSeason))
        {
            return false;
        }

        return foundSeason == wantedSeason && NormalizeSeries(foundSeries) == NormalizeSeries(wantedSeries);
    }

    private static string NormalizeSeries(string value)
    {
        return Regex.Replace(value, @"[^\p{L}\p{N}]", "").ToUpperInvariant();
    }
}
