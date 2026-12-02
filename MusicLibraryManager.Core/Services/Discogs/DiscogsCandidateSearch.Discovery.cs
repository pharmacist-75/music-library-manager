using MusicLibraryManager.Core.Models.Discogs;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services.Discogs;

internal sealed partial class DiscogsCandidateSearch
{
    private const int MaxVersionsPerMatchedMaster = 10;
    private const int MaxAlbumHintVersions = 25;
    private readonly Dictionary<(string Artist, string Album), string> _albumRules = new();

    internal void SetAlbumRules(IReadOnlyDictionary<(string Artist, string Album), string> rules)
    {
        _albumRules.Clear();
        foreach (KeyValuePair<(string Artist, string Album), string> entry in rules)
        {
            _albumRules[(MusicTextNormalizer.Normalize(entry.Key.Artist), MusicTextNormalizer.Normalize(entry.Key.Album))] = entry.Value;
        }
    }

    private async Task FindAlbumHintEditionsAsync(List<Track> tracks, Dictionary<Track, List<Edition>> matches)
    {
        Track first = tracks[0];
        string album = first.AlbumHint;
        string artist = first.AlbumArtist.Length > 0 ? first.AlbumArtist : first.Artist;

        IEnumerable<string> searches = GetAlbumSearchNames(album);

        HashSet<int> seenMasters = [];
        int checkedMasters = 0;
        foreach (string searchAlbum in searches)
        {
            string url = $"https://api.discogs.com/database/search?type=master&per_page=50&release_title={Uri.EscapeDataString(searchAlbum)}&artist={Uri.EscapeDataString(artist)}";
            using JsonDocument searchDoc = await _client.GetJsonAsync(url);
            JsonElement results = Get(searchDoc.RootElement, "results");
            if (results.ValueKind != JsonValueKind.Array)
            {
                continue;
            }
            foreach (JsonElement result in results.EnumerateArray())
            {
                if (checkedMasters >= 8)
                {
                    break;
                }
                int masterId = Number(result, "id");
                if (masterId <= 0 || !seenMasters.Add(masterId) || !DiscogsMatchingEngine.AlbumTitleMatches(Str(result, "title"), album))
                {
                    continue;
                }
                checkedMasters++;
                using JsonDocument masterDoc = await _client.GetJsonAsync($"https://api.discogs.com/masters/{masterId}");
                JsonElement master = masterDoc.RootElement;
                if (!ArtistMatches(master, artist))
                {
                    continue;
                }
                int mainReleaseId = Number(master, "main_release");
                if (mainReleaseId <= 0)
                {
                    continue;
                }
                int masterYear = Number(master, "year");
                string masterTitle = Str(master, "title");
                using JsonDocument releaseDoc = await _client.GetJsonAsync($"https://api.discogs.com/releases/{mainReleaseId}");
                foreach (Track track in tracks)
                {
                    AddMatchesFromRelease(releaseDoc.RootElement, track, matches[track], masterYear, masterTitle);
                }
                // Inspect editions even when a shorter selection already contains all known titles.
                // Coverage across the whole folder determines the best edition later.
                using JsonDocument versionsDoc = await _client.GetJsonAsync($"https://api.discogs.com/masters/{masterId}/versions?per_page=100&page=1&sort=released&sort_order=asc");
                JsonElement versions = Get(versionsDoc.RootElement, "versions");
                if (versions.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }
                HashSet<int> loadedReleaseIds = [mainReleaseId];
                int inspected = 0;
                foreach (JsonElement version in versions.EnumerateArray())
                {
                    if (inspected >= MaxAlbumHintVersions)
                    {
                        break;
                    }
                    int releaseId = Number(version, "id");
                    if (releaseId <= 0 || !LooksLikeAlbumFormat(Str(version, "format")) || !loadedReleaseIds.Add(releaseId))
                    {
                        continue;
                    }
                    inspected++;
                    using JsonDocument editionDoc = await _client.GetJsonAsync($"https://api.discogs.com/releases/{releaseId}");
                    foreach (Track track in tracks)
                    {
                        AddMatchesFromRelease(editionDoc.RootElement, track, matches[track], masterYear, masterTitle);
                    }
                }
            }
        }
    }

    internal async Task<Dictionary<Track, List<Edition>>> FindArtistEditionsAsync(List<Track> tracks)
    {
        Dictionary<Track, List<Edition>> matches = tracks.ToDictionary(track => track, _ => new List<Edition>());
        HashSet<int> loadedReleases = [];
        // Search the explicitly identified album before crawling the artist catalogue.
        foreach (IGrouping<string, Track> albumGroup in tracks.Where(track => track.AlbumHint.Length > 0).GroupBy(track => MusicTextNormalizer.Normalize(track.AlbumArtist + "|" + track.AlbumHint)))
        {
            try
            {
                await FindAlbumHintEditionsAsync(albumGroup.ToList(), matches);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
            {
                System.Diagnostics.Trace.TraceWarning($"Discogs album hint failed: {exception.Message}");
            }
        }
        List<Track> remaining = tracks.Where(track => !track.MissingTitle && !HasEligibleMatch(track, matches[track])).ToList();
        if (remaining.Count == 0)
        {
            return matches;
        }
        try
        {
            int artistId = await FindArtistIdAsync(remaining[0].AlbumArtist.Length > 0 ? remaining[0].AlbumArtist : remaining[0].Artist);
            if (artistId > 0)
            {
                List<int> masters = await FindArtistMastersAsync(artistId);

                foreach (int masterId in masters)
                {
                    try
                    {
                        await InspectMasterForTracksAsync(masterId, remaining, matches, loadedReleases);
                    }
                    catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
                    {
                        System.Diagnostics.Trace.TraceWarning($"Discogs master {masterId} failed: {exception.Message}");
                    }
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning($"Discogs artist catalogue failed: {exception.Message}");
        }

        // Fallback searches recover bonus tracks absent from a master's canonical tracklist.
        foreach (Track track in tracks.Where(track => !track.MissingTitle && !HasEligibleMatch(track, matches[track])))
        {
            try
            {
                List<Edition> found = await FindEditionsAsync(track);
                matches[track].AddRange(found);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
            {
                System.Diagnostics.Trace.TraceWarning($"Discogs fallback for {track.Title} failed: {exception.Message}");
            }
        }
        foreach (Track track in tracks)
        {
            matches[track] = matches[track].DistinctBy(item => (item.Id, item.Position, item.TrackTitle)).ToList();
        }
        return matches;
    }

    private static bool HasEligibleMatch(Track track, IEnumerable<Edition> editions)
    {
        if (track.MissingTitle)
        {
            return editions.Any(item => item.Classification == "ALBUM"
                && item.Evidence.Contains("POSITION_MATCH", StringComparison.Ordinal)
                && DiscogsMatchingEngine.AlbumTitleMatches(item.Album, track.AlbumHint));
        }
        bool wantsLive = IsLiveVersion(track.Title);
        return editions.Any(item => item.Evidence.Contains("EXACT_TITLE", StringComparison.Ordinal)
            && (wantsLive
                ? item.Classification == "LIVE_ALBUM" || IsLiveVersion(item.TrackTitle)
                : item.Classification == "ALBUM" && !IsLiveVersion(item.TrackTitle)));
    }

    private async Task InspectMasterForTracksAsync(int masterId, List<Track> tracks, Dictionary<Track, List<Edition>> matches, HashSet<int> loadedReleases)
    {
        using JsonDocument masterDoc = await _client.GetJsonAsync($"https://api.discogs.com/masters/{masterId}");
        JsonElement root = masterDoc.RootElement;
        if (!ArtistMatches(root, tracks[0].AlbumArtist.Length > 0 ? tracks[0].AlbumArtist : tracks[0].Artist))
        {
            return;
        }
        JsonElement tracklist = Get(root, "tracklist");
        if (tracklist.ValueKind != JsonValueKind.Array)
        {
            return;
        }
        List<Track> relevant = tracks.Where(track => tracklist.EnumerateArray().Any(row => TitleMatches(Str(row, "title"), track.Title))).ToList();
        if (relevant.Count == 0)
        {
            return;
        }
        int mainRelease = Number(root, "main_release");
        int year = Number(root, "year");
        string title = Str(root, "title");
        if (mainRelease <= 0)
        {
            return;
        }
        using JsonDocument mainDoc = await _client.GetJsonAsync($"https://api.discogs.com/releases/{mainRelease}");
        JsonElement main = mainDoc.RootElement;
        string classification = Classify(main, tracks[0].Artist, title);
        if (classification is "SINGLE_OR_EP" or "COMPILATION")
        {
            return;
        }
        // Compare the canonical edition and early versions, including possible bonus tracks.
        foreach (Track track in relevant)
        {
            AddMatchesFromRelease(main, track, matches[track], year, title);
        }
        loadedReleases.Add(mainRelease);

        using JsonDocument versionsDoc = await _client.GetJsonAsync($"https://api.discogs.com/masters/{masterId}/versions?per_page=100&page=1&sort=released&sort_order=asc");
        JsonElement versions = Get(versionsDoc.RootElement, "versions");
        if (versions.ValueKind != JsonValueKind.Array)
        {
            return;
        }
        int inspected = 0;
        foreach (JsonElement version in versions.EnumerateArray())
        {
            if (inspected >= MaxVersionsPerMatchedMaster)
            {
                break;
            }
            int id = Number(version, "id");
            if (id <= 0 || !loadedReleases.Add(id))
            {
                continue;
            }
            string format = Str(version, "format");
            if (!LooksLikeAlbumFormat(format))
            {
                continue;
            }
            inspected++;
            using JsonDocument editionDoc = await _client.GetJsonAsync($"https://api.discogs.com/releases/{id}");
            foreach (Track track in relevant)
            {
                AddMatchesFromRelease(editionDoc.RootElement, track, matches[track], year, title);
            }
        }
    }

    private static bool TitleMatches(string found, string wanted)
    {
        (string foundTitle, string? foundVersion, _) = MusicTitleParser.Parse(found);
        (string wantedTitle, string? wantedVersion, _) = MusicTitleParser.Parse(wanted);

        if (foundVersion is not null && wantedVersion is not null && MusicTextNormalizer.Normalize(foundVersion) != MusicTextNormalizer.Normalize(wantedVersion))
        {
            return false;
        }

        string a = MusicTextNormalizer.Normalize(foundTitle);
        string b = MusicTextNormalizer.Normalize(wantedTitle);

        return a == b || (b.Length >= 10 && a.StartsWith(b, StringComparison.Ordinal));
    }

    internal void AddMatchesFromRelease(JsonElement root, Track track, List<Edition> matches, int masterYear = 0, string masterTitle = "")
    {
        bool artistExact = ArtistMatchesExact(root, track.Artist);
        if (!ArtistMatches(root, track.AlbumArtist.Length > 0 ? track.AlbumArtist : track.Artist))
        {
            return;
        }
        string classification = Classify(root, track.Artist, masterTitle.Length > 0 ? masterTitle : Str(root, "title"));
        int editionYear = Number(root, "year");
        string album = masterTitle.Length > 0 ? masterTitle : Str(root, "title");
        int year = masterYear > 0 ? masterYear : editionYear;
        int masterId = Number(root, "master_id");
        int id = Number(root, "id");
        JsonElement rows = Get(root, "tracklist");
        if (rows.ValueKind != JsonValueKind.Array)
        {
            return;
        }
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (Str(row, "type_") == "heading")
            {
                continue;
            }
            string foundTitle = Str(row, "title");
            bool positionMatch = track.MissingTitle && track.TrackNumber > 0 && PositionMatches(Str(row, "position"), track.TrackNumber, track.DiscNumber);
            if (!positionMatch && !TitleMatches(foundTitle, track.Title))
            {
                continue;
            }
            if (positionMatch && track.AlbumHint.Length > 0 && !DiscogsMatchingEngine.AlbumTitleMatches(album, track.AlbumHint))
            {
                continue;
            }
            int discogsDuration = ParseDurationSeconds(Str(row, "duration"));
            if (positionMatch && track.DurationSeconds > 0 && discogsDuration > 0 && Math.Abs(track.DurationSeconds - discogsDuration) > 8)
            {
                continue;
            }
            bool exact = !positionMatch && MusicTextNormalizer.Normalize(foundTitle) == MusicTextNormalizer.Normalize(track.Title);
            bool liveWanted = IsLiveVersion(track.Title);
            bool liveListed = IsLiveVersion(foundTitle) || classification == "LIVE_ALBUM";
            string evidence = $"{year}|{(positionMatch ? "POSITION_MATCH" : exact ? "EXACT_TITLE" : "PARTIAL_TITLE")}|{(liveWanted ? "LIVE_REQUEST" : "STUDIO_REQUEST")}|{(liveListed ? "LIVE_LISTED" : "NO_LIVE_EVIDENCE")}|{(artistExact ? "ARTIST_EXACT" : "ARTIST_VARIANT")}";
            string performanceHint = PerformanceHint(root, track.Title);
            matches.Add(new Edition(id, masterId, album, editionYear, Str(row, "position"), foundTitle, classification, evidence, Str(root, "uri"), performanceHint));
        }
    }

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

    private static int ParseDurationSeconds(string duration)
    {
        string[] parts = duration.Split(':');
        if (parts.Length is < 2 or > 3 || parts.Any(part => !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return 0;
        }
        int[] values = parts.Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        return parts.Length == 2 ? values[0] * 60 + values[1] : values[0] * 3600 + values[1] * 60 + values[2];
    }

    private async Task<List<Edition>> FindEditionsAsync(Track track)
    {
        string title = MusicTitleParser.Parse(track.Title).Title;
        List<Edition> matches = [];
        HashSet<int> masters = [];
        HashSet<int> loadedReleases = [];
        foreach (string searchArtist in ArtistSearchNames(track.Artist))
        {
            string search = $"https://api.discogs.com/database/search?type=release&per_page=50&artist={Uri.EscapeDataString(searchArtist)}&track={Uri.EscapeDataString(title)}";
            using JsonDocument searchDoc = await _client.GetJsonAsync(search);
            JsonElement items = Get(searchDoc.RootElement, "results");
            if (items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }
            List<JsonElement> ordered = items.EnumerateArray().Take(50).OrderByDescending(item => LooksLikeAlbumFormat(Str(item, "format"))).ToList();
            foreach (JsonElement item in ordered)
            {
                int masterId = Number(item, "master_id");
                if (masterId > 0 && masters.Add(masterId))
                {
                    await InspectMasterAsync(masterId, track, matches, loadedReleases);
                }
                else if (masterId == 0)
                {
                    int releaseId = Number(item, "id");
                    if (releaseId > 0 && loadedReleases.Add(releaseId))
                    {
                        await InspectReleaseAsync(releaseId, track, matches);
                    }
                }
                if (masters.Count >= 20 || loadedReleases.Count >= 40)
                {
                    break;
                }
            }
            if (matches.Any(item => item.Classification is "ALBUM" or "LIVE_ALBUM"))
            {
                break;
            }
        }
        return matches.DistinctBy(item => (item.Id, item.Position)).ToList();
    }

    private async Task InspectMasterAsync(int masterId, Track track, List<Edition> matches, HashSet<int> loaded)
    {
        using JsonDocument masterDoc = await _client.GetJsonAsync($"https://api.discogs.com/masters/{masterId}");
        JsonElement root = masterDoc.RootElement;
        if (!ArtistMatches(root, track.Artist))
        {
            return;
        }

        int masterYear = Number(root, "year");
        string masterTitle = Str(root, "title");
        int mainRelease = Number(root, "main_release");
        if (mainRelease > 0 && loaded.Add(mainRelease))
        {
            await InspectReleaseAsync(mainRelease, track, matches, masterYear, masterTitle);
        }

        // Compare earliest editions, not only the representative tracklist of a master.
        using JsonDocument versionsDoc = await _client.GetJsonAsync($"https://api.discogs.com/masters/{masterId}/versions?per_page=50&page=1&sort=released&sort_order=asc");
        JsonElement versions = Get(versionsDoc.RootElement, "versions");
        if (versions.ValueKind != JsonValueKind.Array)
        {
            return;
        }
        int inspectedVersions = 0;
        foreach (JsonElement version in versions.EnumerateArray())
        {
            if (inspectedVersions >= MaxVersionsPerMatchedMaster)
            {
                break;
            }
            string format = Str(version, "format");
            if (!LooksLikeAlbumFormat(format) && !LooksLikeAlbumFormat(Str(version, "title")))
            {
                continue;
            }
            int id = Number(version, "id");
            if (id <= 0 || !loaded.Add(id))
            {
                continue;
            }
            inspectedVersions++;
            await InspectReleaseAsync(id, track, matches, masterYear, masterTitle);
        }
    }

    private async Task InspectReleaseAsync(int id, Track track, List<Edition> matches, int masterYear = 0, string masterTitle = "")
    {
        using JsonDocument doc = await _client.GetJsonAsync($"https://api.discogs.com/releases/{id}");
        AddMatchesFromRelease(doc.RootElement, track, matches, masterYear, masterTitle);
    }

    private static string RequestedPerformanceHint(string title)
    {
        Match match = Regex.Match(title, @"[\(\[]\s*Live\s*@\s*(?<venue>[^\)\]]+)[\)\]]", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["venue"].Value.Trim() : "";
    }

    private static string PerformanceHint(JsonElement release, string fileTitle)
    {
        string venue = RequestedPerformanceHint(fileTitle);
        if (venue.Length == 0)
        {
            return "";
        }
        string releaseText = Str(release, "title") + " " + Str(release, "notes");
        // Look for the complete venue phrase, not isolated tokens like 'The'.
        return releaseText.Contains(venue, StringComparison.OrdinalIgnoreCase)
            ? "VENUE_MENTIONED_IN_RELEASE_METADATA (not audio-verified)"
            : "VENUE_NOT_MENTIONED";
    }

    private string Classify(JsonElement root, string artist, string album)
    {
        JsonElement formats = Get(root, "formats");
        bool isAlbum = false;
        bool live = false;
        bool compilation = false;
        bool single = false;
        if (formats.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement format in formats.EnumerateArray())
            {
                JsonElement descriptions = Get(format, "descriptions");
                if (descriptions.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }
                foreach (JsonElement item in descriptions.EnumerateArray())
                {
                    string value = item.GetString() ?? "";
                    isAlbum |= value.Equals("Album", StringComparison.OrdinalIgnoreCase);
                    live |= value.Equals("Live", StringComparison.OrdinalIgnoreCase);
                    compilation |= value.Equals("Compilation", StringComparison.OrdinalIgnoreCase);
                    single |= value.Equals("Single", StringComparison.OrdinalIgnoreCase) || value.Equals("EP", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        string detected = compilation ? "COMPILATION" : single ? "SINGLE_OR_EP" : !isAlbum ? "UNKNOWN_FORMAT" : live ? "LIVE_ALBUM" : "ALBUM";
        if (_albumRules.TryGetValue((MusicTextNormalizer.Normalize(artist), MusicTextNormalizer.Normalize(album)), out string? rule))
        {
            return rule;
        }
        if (formats.ValueKind == JsonValueKind.Array && formats.EnumerateArray().Any(format =>
            Get(format, "descriptions").ValueKind == JsonValueKind.Array &&
            Get(format, "descriptions").EnumerateArray().Any(description =>
                description.ValueKind == JsonValueKind.String &&
                (description.GetString() ?? "").Equals("Unofficial Release", StringComparison.OrdinalIgnoreCase))))
        {
            return "UNOFFICIAL";
        }
        return detected;
    }

    private static bool ArtistMatchesExact(JsonElement root, string artist)
    {
        JsonElement artists = Get(root, "artists");
        return artists.ValueKind == JsonValueKind.Array && artists.EnumerateArray().Any(item => MusicTextNormalizer.Normalize(Regex.Replace(Str(item, "name"), @"\s*\(\d+\)$", "")) == MusicTextNormalizer.Normalize(artist));
    }

    private bool ArtistMatches(JsonElement root, string artist) => ArtistSearchNames(artist).Any(candidate => ArtistMatchesExact(root, candidate));

    private static bool LooksLikeAlbumFormat(string text) => text.Contains("Album", StringComparison.OrdinalIgnoreCase);

    private static bool IsLiveVersion(string title) => Regex.IsMatch(title, @"(?:[\(\[]\s*Live\b[^\)\]]*[\)\]]|\s[-–]\s*Live\b)", RegexOptions.IgnoreCase);

    private static JsonElement Get(JsonElement item, string key) => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out JsonElement value) ? value : default;

    private static string Str(JsonElement item, string key)
    {
        JsonElement value = Get(item, key);
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.ToString(),
            _ => ""
        };
    }

    private static int Number(JsonElement item, string key)
    {
        JsonElement value = Get(item, key);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : 0;
    }

    internal static IEnumerable<string> GetAlbumSearchNames(string album)
    {
        yield return album;

        if (!DiscogsSeasonTitle.TryParse(album, out string series, out int season))
        {
            yield break;
        }

        string simplified = $"{series} Season {season}";

        if (!string.Equals(album, simplified, StringComparison.OrdinalIgnoreCase))
        {
            yield return simplified;
        }
    }
}
