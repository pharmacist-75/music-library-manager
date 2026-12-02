using System.Text.Json;
using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services.Discogs;

internal sealed partial class DiscogsCandidateSearch
{
    private const int MaxArtistPages = 5;
    private const int MaxArtistMasters = 120;

    private static readonly IReadOnlyDictionary<string, string> DefaultArtistAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Beatles"] = "The Beatles",
            ["Fanta 4"] = "Die Fantastischen Vier",
            ["ACDC"] = "AC/DC"
        };

    private readonly DiscogsCachedClient _client;
    private readonly IReadOnlyDictionary<string, string> _artistAliases;

    public DiscogsCandidateSearch(DiscogsCachedClient client, IReadOnlyDictionary<string, string>? artistAliases = null)
    {
        _client = client;

        Dictionary<string, string> aliases = new(DefaultArtistAliases, StringComparer.OrdinalIgnoreCase);

        if (artistAliases is not null)
        {
            foreach (KeyValuePair<string, string> entry in artistAliases)
            {
                aliases[entry.Key] = entry.Value;
            }
        }

        _artistAliases = aliases;
    }

    public async Task<int> FindArtistIdAsync(string artist, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artist);

        foreach (string searchArtist in ArtistSearchNames(artist))
        {
            string url = $"https://api.discogs.com/database/search?type=artist&per_page=50&q={Uri.EscapeDataString(searchArtist)}";

            using JsonDocument document = await _client.GetJsonAsync(url, cancellationToken);

            if (!document.RootElement.TryGetProperty("results", out JsonElement results) || results.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (JsonElement result in results.EnumerateArray())
            {
                string name = result.GetProperty("title").GetString() ?? "";
                name = Regex.Replace(name, @"\s*\(\d+\)$", "");

                if (MusicTextNormalizer.Normalize(name) == MusicTextNormalizer.Normalize(searchArtist))
                {
                    return result.GetProperty("id").GetInt32();
                }
            }
        }

        return 0;
    }

    public async Task<List<int>> FindArtistMastersAsync(int artistId, CancellationToken cancellationToken = default)
    {
        List<int> ids = [];
        HashSet<int> seen = [];

        for (int page = 1; page <= MaxArtistPages && ids.Count < MaxArtistMasters; page++)
        {
            string url = $"https://api.discogs.com/artists/{artistId}/releases?sort=year&sort_order=asc&per_page=100&page={page}";

            using JsonDocument document = await _client.GetJsonAsync(url, cancellationToken);
            JsonElement root = document.RootElement;

            if (!root.TryGetProperty("releases", out JsonElement releases) || releases.ValueKind != JsonValueKind.Array)
            {
                break;
            }

            foreach (JsonElement release in releases.EnumerateArray())
            {
                string type = release.GetProperty("type").GetString() ?? "";
                string role = release.GetProperty("role").GetString() ?? "";

                if (type != "master" || !role.Equals("Main", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                int id = release.GetProperty("id").GetInt32();

                if (id > 0 && seen.Add(id))
                {
                    ids.Add(id);

                    if (ids.Count >= MaxArtistMasters)
                    {
                        break;
                    }
                }
            }

            if (!root.TryGetProperty("pagination", out JsonElement pagination) || pagination.GetProperty("pages").GetInt32() <= page)
            {
                break;
            }
        }

        return ids;
    }

    internal IEnumerable<string> ArtistSearchNames(string artist)
    {
        yield return artist;

        if (_artistAliases.TryGetValue(artist, out string? alias) && MusicTextNormalizer.Normalize(alias) != MusicTextNormalizer.Normalize(artist))
        {
            yield return alias;
        }
    }

    internal static IEnumerable<string> GetCollaborationArtists(string artist)
    {
        string[] participants = Regex.Split(artist, @"\s+(?:feat\.?|featuring|ft\.?|with)\s+", RegexOptions.IgnoreCase);

        return participants.Length > 1 ? participants.Select(value => value.Trim()).Where(value => value.Length >= 3) : [];
    }
}
