using MusicLibraryManager.Core.Models.Discogs;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services.Discogs;

internal static class DiscogsMatchingEngine
{
    // Count distinct local files covered by each release of the same tagged album.
    // This is stronger evidence than a single title occurring on an arbitrary compilation.
    internal static Dictionary<string, AlbumEvidenceContext> BuildAlbumEvidence(List<Track> tracks, Dictionary<Track, List<Edition>> found)
    {
        Dictionary<string, AlbumEvidenceContext> result = new(StringComparer.Ordinal);
        foreach (IGrouping<string, Track> albumGroup in tracks.Where(track => track.AlbumHint.Length > 0).GroupBy(track => MusicTextNormalizer.Normalize(track.AlbumHint)))
        {
            List<Track> albumTracks = albumGroup.ToList();
            Dictionary<int, HashSet<string>> coverage = new();
            foreach (Track track in albumTracks)
            {
                foreach (Edition edition in found.GetValueOrDefault(track) ?? [])
                {
                    if (edition.Id <= 0 || !AlbumTitleMatches(edition.Album, track.AlbumHint) || edition.Classification is not ("ALBUM" or "LIVE_ALBUM" or "UNKNOWN_FORMAT"))
                    {
                        continue;
                    }
                    if (!coverage.TryGetValue(edition.Id, out HashSet<string>? matchedFiles))
                    {
                        matchedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        coverage.Add(edition.Id, matchedFiles);
                    }
                    matchedFiles.Add(track.FilePath.Length > 0 ? track.FilePath : track.Artist + "|" + track.Title);
                }
            }
            result.Add(albumGroup.Key, new AlbumEvidenceContext(albumTracks.Count, coverage.ToDictionary(pair => pair.Key, pair => pair.Value.Count)));
        }
        return result;
    }

    private static bool SupportedUnknownAlbum(Track track, Edition edition, Dictionary<string, AlbumEvidenceContext> evidence)
    {
        return edition.Classification == "UNKNOWN_FORMAT"
            && track.AlbumHint.Length > 0 && AlbumTitleMatches(edition.Album, track.AlbumHint)
            && evidence.TryGetValue(MusicTextNormalizer.Normalize(track.AlbumHint), out AlbumEvidenceContext? context)
            && context.ReleaseCoverage.TryGetValue(edition.Id, out int covered)
            && covered >= 3 && covered * 2 >= context.TrackCount;
    }

    private static int AlbumCoverage(Track track, Edition edition, Dictionary<string, AlbumEvidenceContext> evidence)
    {
        return track.AlbumHint.Length > 0
            && evidence.TryGetValue(MusicTextNormalizer.Normalize(track.AlbumHint), out AlbumEvidenceContext? context)
            && context.ReleaseCoverage.TryGetValue(edition.Id, out int covered) ? covered : 0;
    }

    internal static AlbumChoice Choose(Track track, List<Edition> editions, HashSet<int> verifiedAlbumMasters, Dictionary<string, AlbumEvidenceContext> albumEvidence)
    {
        string wiki = WikipediaSearch(track);
        if (track.MissingTitle)
        {
            List<Edition> options = editions.Where(item => (item.Classification == "ALBUM" || SupportedUnknownAlbum(track, item, albumEvidence))
                                                           && item.Evidence.Contains("POSITION_MATCH", StringComparison.Ordinal)
                                                           && AlbumTitleMatches(item.Album, track.AlbumHint)).ToList();

            List<string> uniqueTitles = options.Select(item => MusicTextNormalizer.Normalize(item.TrackTitle)).Where(value => value.Length > 0).Distinct().ToList();

            if (uniqueTitles.Count != 1 || options.Count == 0 || uniqueTitles[0] == MusicTextNormalizer.Normalize("[Title unavailable in legacy candidate TSV]"))
            {
                return new(track, "UNRESOLVED", "", 0, "", "", 0, 0, 0, editions.Count, "Numbered soundtrack: no unambiguous album edition and track position", wiki, "");
            }

            Edition chosen = options.OrderByDescending(item => AlbumCoverage(track, item, albumEvidence))
                .ThenBy(item => item.Classification == "ALBUM" ? 0 : 1)
                .ThenBy(item => item.Year == 0 ? int.MaxValue : item.Year).First();

            int albumYear = options.Select(item => MasterYear(item.Evidence)).Where(value => value > 0).DefaultIfEmpty(0).Min();

            return new(track, "REVIEW", chosen.Album, albumYear, chosen.Year == 0 ? "" : chosen.Year.ToString(CultureInfo.InvariantCulture), chosen.Position, chosen.MasterId, chosen.Id, 1, editions.Count, "Album and track position match; title inferred from Discogs, audio not verified", wiki, "", chosen.TrackTitle);
        }

        bool wantsLive = IsLiveVersion(track.Title);

        List<Edition> candidates = editions.Where(item => item.Classification is "ALBUM" or "LIVE_ALBUM" || SupportedUnknownAlbum(track, item, albumEvidence))
            .Where(item => wantsLive
                ? item.Classification == "LIVE_ALBUM" || IsLiveVersion(item.TrackTitle)
                : (item.Classification == "ALBUM" || SupportedUnknownAlbum(track, item, albumEvidence))
                    && !IsLiveVersion(item.TrackTitle))
            .ToList();

        // If a credible album tag/folder identifies the soundtrack, restrict ranking to that album.
        if (track.AlbumHint.Length > 0)
        {
            List<Edition> albumMatches = candidates.Where(item => AlbumTitleMatches(item.Album, track.AlbumHint)).ToList();
            if (albumMatches.Count > 0)
            {
                candidates = albumMatches;
            }
            else if (IsSoundtrackAlbum(track.AlbumHint))
            {
                return new(track, "UNRESOLVED", "", 0, "", "", 0, 0, 0, editions.Count, "Soundtrack album hint could not be verified against a release tracklist", wiki, "");
            }
        }

        // Never prefer fuzzy titles to exact titles merely because the fuzzy album is older.
        List<Edition> exact = candidates.Where(item => IsExactTitle(item.TrackTitle, track.Title)).ToList();

        bool isPartial = exact.Count == 0;

        List<Edition> eligible = isPartial ? candidates : exact;
        List<IGrouping<string, Edition>> albumGroups = eligible.GroupBy(item => item.MasterId > 0 ? "M" + item.MasterId : "R" + item.Id).ToList();

        if (albumGroups.Count == 0)
        {
            // Bonus fallback: the unofficial edition must share a master with a separately
            // verified regular studio album. It is never promoted to an official edition.
            List<Edition> bonusCandidates = wantsLive ? [] : editions
                .Where(item => item.Classification == "UNOFFICIAL"
                    && item.MasterId > 0 && verifiedAlbumMasters.Contains(item.MasterId)
                    && IsExactTitle(item.TrackTitle, track.Title))
                .ToList();

            List<IGrouping<int, Edition>> bonusGroups = bonusCandidates.GroupBy(item => item.MasterId).ToList();

            if (bonusGroups.Count == 1)
            {
                IGrouping<int, Edition> group = bonusGroups[0];
                Edition bonus = group.OrderBy(item => item.Year == 0 ? int.MaxValue : item.Year).First();

                int originalYear = group.Select(item => MasterYear(item.Evidence)).Where(year => year > 0).DefaultIfEmpty(0).Min();

                return new(track, "REVIEW", bonus.Album, originalYear,
                    bonus.Year == 0 ? "" : bonus.Year.ToString(CultureInfo.InvariantCulture),
                    bonus.Position, bonus.MasterId, bonus.Id, 1, editions.Count,
                    "Bonus candidate: unofficial edition shares master with a verified studio album; official bonus edition not proven",
                    wiki, "");
            }

            string reason = editions.Count == 0 ? "No Discogs tracklist match" :
                editions.Any(item => item.Classification == "DEMO") ? "Demo/pre-release only; no regular album verified" :
                wantsLive && RequestedPerformanceHint(track.Title).Length > 0
                    ? "Live performance claim in filename not corroborated; no eligible album recording verified" :
                "Only singles/compilations or unverified recording versions";

            return new(track, "UNRESOLVED", "", 0, "", "", 0, 0, 0, editions.Count, reason, wiki, "");
        }

        List<(Edition Best, int OriginalYear)> ranked = albumGroups.Select(group =>
        {
            Edition best = group.OrderByDescending(item => AlbumCoverage(track, item, albumEvidence))
                .ThenByDescending(item => track.TrackNumber > 0 && PositionMatches(item.Position, track.TrackNumber, track.DiscNumber))
                .ThenBy(item => item.Classification == "ALBUM" ? 0 : 1)
                .ThenBy(item => item.Year == 0 ? int.MaxValue : item.Year).First();
            int originalYear = group.Select(item => MasterYear(item.Evidence)).Where(year => year > 0)
                .DefaultIfEmpty(0).Min();
            return (Best: best, OriginalYear: originalYear);
        }).OrderByDescending(item => AlbumCoverage(track, item.Best, albumEvidence))
          .ThenBy(item => item.OriginalYear == 0 ? int.MaxValue : item.OriginalYear)
          .ThenBy(item => item.Best.Year == 0 ? int.MaxValue : item.Best.Year).ToList();

        (Edition winner, int year) = ranked[0];

        bool ambiguous = ranked.Count > 1 && AlbumCoverage(track, ranked[1].Best, albumEvidence) == AlbumCoverage(track, winner, albumEvidence) && (ranked[1].OriginalYear == 0 || year == 0 || ranked[1].OriginalYear == year);
        bool liveRecordingUnverified = wantsLive;
        string requestedHint = RequestedPerformanceHint(track.Title);
        bool requestedSpecificPerformance = wantsLive && requestedHint.Length > 0;
        bool corroboratedVenue = requestedSpecificPerformance && winner.PerformanceHint.Contains("VENUE_MENTIONED", StringComparison.Ordinal);

        // A live album proves a performance context, not the identity of the actual recording.
        bool artistVariant = winner.Evidence.Contains("ARTIST_VARIANT", StringComparison.Ordinal);
        bool albumHintMatched = track.AlbumHint.Length > 0 && AlbumTitleMatches(winner.Album, track.AlbumHint);
        bool unknownFormat = winner.Classification == "UNKNOWN_FORMAT";
        
        string status = isPartial || ambiguous || liveRecordingUnverified || artistVariant || unknownFormat ? "REVIEW" : "TRACKLIST_VERIFIED";

        string reasonText = unknownFormat
            ? $"Unclassified Discogs format; corroborated by {AlbumCoverage(track, winner, albumEvidence)} tracks of the tagged album; edition requires review" : artistVariant ? "Artist alias or collaboration: match requires review" :
            albumHintMatched ? "Album hint corroborated by release tracklist; recording unverified" :
            isPartial ? "Abbreviated title; candidate requires review" :
            requestedSpecificPerformance ? corroboratedVenue
                ? "Venue mentioned in release metadata, but actual audio recording remains unverified"
                : "Filename claims a specific live performance; venue and recording not verified" :
            liveRecordingUnverified ? "Live album contains the song; recording not verified" :
            ambiguous ? "Multiple equally dated album masters" :
            ranked.Count > 1 ? "Earliest eligible album; original recording unverified" :
            "Album edition contains title; original recording unverified";

        return new(track, status, winner.Album, year, winner.Year == 0 ? "" : winner.Year.ToString(CultureInfo.InvariantCulture), winner.Position, winner.MasterId, winner.Id, ranked.Count, editions.Count, reasonText, wiki, "");
    }

    internal static bool AlbumTitleMatches(string found, string wanted)
    {
        string foundNormalized = MusicTextNormalizer.Normalize(found);
        string wantedNormalized = MusicTextNormalizer.Normalize(wanted);

        bool foundIsSeason = DiscogsSeasonTitle.TryParse(found, out _, out _);
        bool wantedIsSeason = DiscogsSeasonTitle.TryParse(wanted, out _, out _);

        if (foundIsSeason || wantedIsSeason)
        {
            return DiscogsSeasonTitle.Matches(found, wanted);
        }

        if (foundNormalized == wantedNormalized || foundNormalized.EndsWith(wantedNormalized, StringComparison.Ordinal))
        {
            return true;
        }

        if (IsSoundtrackAlbum(wanted) && foundNormalized.StartsWith(wantedNormalized, StringComparison.Ordinal))
        {
            string suffix = foundNormalized[wantedNormalized.Length..];

            return suffix is "ORIGINALMOTIONPICTURESOUNDTRACK"
                or "ORIGINALSOUNDTRACK"
                or "MUSICFROMTHEMOTIONPICTURE"
                or "ORIGINALMOTIONPICTURESCORE"
                or "MUSICFROMTHEHBOSERIES";
        }

        return false;
    }

    private static bool IsLiveVersion(string title) => Regex.IsMatch(title, @"(?:[\(\[]\s*Live\b[^\)\]]*[\)\]]|\s[-–]\s*Live\b)", RegexOptions.IgnoreCase);

    private static string StripLiveSuffix(string title) => Regex.Replace(title, @"\s*[\(\[]Live\b[^\)\]]*[\)\]]\s*$", "", RegexOptions.IgnoreCase).Trim();

    private static string WikipediaSearch(Track track) => "https://en.wikipedia.org/w/index.php?search=" + Uri.EscapeDataString(track.Artist + " " + StripLiveSuffix(track.Title));

    private static bool IsExactTitle(string found, string wanted) => MusicTextNormalizer.Normalize(StripLiveSuffix(found)) == MusicTextNormalizer.Normalize(StripLiveSuffix(wanted));

    private static int MasterYear(string evidence)
    {
        string part = evidence.Split('|')[0];
        return int.TryParse(part, out int year) ? year : 0;
    }

    private static bool IsSoundtrackAlbum(string name)
    {
        return name.StartsWith("Westworld", StringComparison.OrdinalIgnoreCase) || name.StartsWith("The Lord of the Rings", StringComparison.OrdinalIgnoreCase);
    }

    // A filename's venue claim is not treated as evidence that its audio comes from that show.
    private static string RequestedPerformanceHint(string title)
    {
        Match match = Regex.Match(title, @"[\(\[]\s*Live\s*@\s*(?<venue>[^\)\]]+)[\)\]]", RegexOptions.IgnoreCase);

        return match.Success ? match.Groups["venue"].Value.Trim() : "";
    }

    // Discogs uses positions like 1, 01, 1-01, 1.01, CD1-01 and A1.
    // Vinyl side positions are deliberately excluded without an explicit disc number.
    private static bool PositionMatches(string position, int trackNumber, int discNumber)
    {
        if (trackNumber <= 0)
        {
            return false;
        }

        Match multiDisc = Regex.Match(position, @"^(?:CD)?(?<disc>\d{1,2})[-.](?<track>\d{1,3})$", RegexOptions.IgnoreCase);

        if (multiDisc.Success)
        {
            int candidateDisc = int.Parse(multiDisc.Groups["disc"].Value, CultureInfo.InvariantCulture);
            int candidateTrack = int.Parse(multiDisc.Groups["track"].Value, CultureInfo.InvariantCulture);

            return candidateTrack == trackNumber && (discNumber == 0 || candidateDisc == discNumber);
        }

        return discNumber <= 1 && int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out int candidate) && candidate == trackNumber;
    }

    internal static IReadOnlyList<AlbumChoice> Rerank(IReadOnlyCollection<Track> tracks, Dictionary<Track, List<Edition>> candidates)
    {
        List<AlbumChoice> results = [];
        Dictionary<Track, List<Edition>> uniqueCandidates = tracks.ToDictionary(
            track => track,
            track => (candidates.GetValueOrDefault(track) ?? [])
                .DistinctBy(item => (item.Id, item.Position, item.TrackTitle))
                .ToList());

        foreach (IGrouping<string, Track> group in tracks.GroupBy(track => MusicTextNormalizer.Normalize(track.AlbumHint.Length > 0 && track.AlbumArtist.Length > 0 ? track.AlbumArtist : track.Artist)))
        {
            List<Track> artistTracks = group.ToList();

            Dictionary<string, AlbumEvidenceContext> albumEvidence = BuildAlbumEvidence(artistTracks, uniqueCandidates);

            HashSet<int> verifiedMasters = artistTracks.SelectMany(track => uniqueCandidates[track])
                .Where(item => item.MasterId > 0 && item.Classification == "ALBUM" && item.Evidence.Contains("EXACT_TITLE", StringComparison.Ordinal))
                .Select(item => item.MasterId)
                .ToHashSet();

            foreach (Track track in artistTracks)
            {
                results.Add(Choose(track, uniqueCandidates[track], verifiedMasters, albumEvidence));
            }
        }

        return results;
    }
}
