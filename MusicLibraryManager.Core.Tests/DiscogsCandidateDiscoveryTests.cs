using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Core.Services.Discogs;
using System.Text.Json;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public sealed class DiscogsCandidateDiscoveryTests
{
    private string _directory = null!;
    private DiscogsCacheService _cache = null!;
    private HttpClient _httpClient = null!;
    private DiscogsApiClient _apiClient = null!;
    private DiscogsCandidateSearch _search = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"mlm-discovery-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _cache = new DiscogsCacheService(Path.Combine(_directory, "cache.sqlite"));
        _httpClient = new HttpClient(new NoNetworkHandler());
        _apiClient = new DiscogsApiClient(_httpClient, "test-token");
        _search = new DiscogsCandidateSearch(new DiscogsCachedClient(_apiClient, _cache));
    }

    [TearDown]
    public void TearDown()
    {
        _apiClient.Dispose();
        _httpClient.Dispose();
        _cache.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public void AlbumRule_OverridesDiscogsFormat()
    {
        _search.SetAlbumRules(new Dictionary<(string Artist, string Album), string>
        {
            [("Evanescence", "Origin")] = "DEMO"
        });

        using JsonDocument release = JsonDocument.Parse("""
            {
                "id": 12,
                "master_id": 34,
                "title": "Origin",
                "year": 2000,
                "artists": [{ "name": "Evanescence" }],
                "formats": [{ "descriptions": ["Album"] }],
                "tracklist": [{ "title": "My Immortal", "position": "4" }]
            }
            """);
        Track track = new("Evanescence", "My Immortal");
        List<Edition> matches = [];

        _search.AddMatchesFromRelease(release.RootElement, track, matches);

        Assert.That(matches, Has.Count.EqualTo(1));
        Assert.That(matches[0].Classification, Is.EqualTo("DEMO"));
    }

    [Test]
    public async Task AlbumHintSearch_LoadsMainReleaseAndAlbumVersions()
    {
        string searchUrl = "https://api.discogs.com/database/search?type=master&per_page=50&release_title=Fallen&artist=Evanescence";
        _cache.StoreResponse(searchUrl, """{"results":[{"id":50,"title":"Fallen"}]}""");
        _cache.StoreResponse("https://api.discogs.com/masters/50", """{"id":50,"title":"Fallen","year":2003,"main_release":100,"artists":[{"name":"Evanescence"}]}""");
        _cache.StoreResponse("https://api.discogs.com/releases/100", Release(100, "Album"));
        _cache.StoreResponse("https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc", """{"versions":[{"id":100,"format":"Album"},{"id":101,"format":"Album"}]}""");
        _cache.StoreResponse("https://api.discogs.com/releases/101", Release(101, "Album"));

        Track track = new("Evanescence", "My Immortal", "Fallen", "Evanescence");
        Dictionary<Track, List<Edition>> result = await _search.FindArtistEditionsAsync([track]);

        Assert.That(result[track].Select(item => item.Id), Is.EquivalentTo(new[] { 100, 101 }));
    }

    private static string Release(int id, string format) => $$"""
        {
            "id": {{id}},
            "master_id": 50,
            "title": "Fallen",
            "year": 2003,
            "artists": [{ "name": "Evanescence" }],
            "formats": [{ "descriptions": ["{{format}}"] }],
            "tracklist": [{ "title": "My Immortal", "position": "4", "duration": "4:28" }]
        }
        """;

    private sealed class NoNetworkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException($"Unexpected network request: {request.RequestUri}");
        }
    }

    [Test]
    public async Task FindArtistEditionsAsync_FallbackSearch_FindsStandaloneRelease()
    {
        string artistUrl = "https://api.discogs.com/database/search?type=artist&per_page=50&q=Evanescence";
        string fallbackUrl = "https://api.discogs.com/database/search?type=release&per_page=50&artist=Evanescence&track=My%20Immortal";

        _cache.StoreResponse(artistUrl, """{"results":[]}""");
        _cache.StoreResponse(fallbackUrl, """
        {
            "results": [
                { "id": 200, "master_id": 0, "format": ["Album"] }
            ]
        }
        """);
        _cache.StoreResponse("https://api.discogs.com/releases/200", Release(200, "Album"));

        Track track = new("Evanescence", "My Immortal");

        Dictionary<Track, List<Edition>> result = await _search.FindArtistEditionsAsync([track]);

        Assert.Multiple(() =>
        {
            Assert.That(result[track], Has.Count.EqualTo(1));
            Assert.That(result[track][0].Id, Is.EqualTo(200));
            Assert.That(result[track][0].Evidence, Does.Contain("EXACT_TITLE"));
        });
    }

    [Test]
    public async Task FindArtistEditionsAsync_ArtistCatalogue_FindsMasterAndVersions()
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=artist&per_page=50&q=Evanescence",
            """{"results":[{"id":42,"title":"Evanescence"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/artists/42/releases?sort=year&sort_order=asc&per_page=100&page=1",
            """{"pagination":{"pages":1},"releases":[{"id":50,"type":"master","role":"Main"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50",
            """
        {
            "id":50,
            "title":"Fallen",
            "year":2003,
            "main_release":100,
            "artists":[{"name":"Evanescence"}],
            "tracklist":[{"title":"My Immortal","position":"4"}]
        }
        """);

        _cache.StoreResponse("https://api.discogs.com/releases/100", Release(100, "Album"));

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            """{"versions":[{"id":100,"format":"Album"},{"id":101,"format":"Album"}]}""");

        _cache.StoreResponse("https://api.discogs.com/releases/101", Release(101, "Album"));

        Track track = new("Evanescence", "My Immortal");

        Dictionary<Track, List<Edition>> result = await _search.FindArtistEditionsAsync([track]);

        Assert.That(result[track].Select(item => item.Id), Is.EquivalentTo(new[] { 100, 101 }));
    }

    [Test]
    public async Task AlbumHintSearch_InspectsAtMost25AdditionalEditions()
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=master&per_page=50&release_title=Fallen&artist=Evanescence",
            """{"results":[{"id":50,"title":"Fallen"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50",
            """{"id":50,"title":"Fallen","year":2003,"main_release":100,"artists":[{"name":"Evanescence"}]}""");

        _cache.StoreResponse("https://api.discogs.com/releases/100", Release(100, "Album"));

        string versions = string.Join(",", Enumerable.Range(101, 30).Select(id => $$"""{"id":{{id}},"format":"Album"}"""));

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            $$"""{"versions":[{{versions}}]}""");

        foreach (int id in Enumerable.Range(101, 25))
        {
            _cache.StoreResponse($"https://api.discogs.com/releases/{id}", Release(id, "Album"));
        }

        Track track = new("Evanescence", "My Immortal", "Fallen", "Evanescence");
        Dictionary<Track, List<Edition>> result = await _search.FindArtistEditionsAsync([track]);

        Assert.That(result[track].Select(item => item.Id), Is.EquivalentTo(Enumerable.Range(100, 26)));
    }

    [Test]
    public async Task ArtistCatalogue_InspectsAtMost10AdditionalEditions()
    {
        _cache.StoreResponse("https://api.discogs.com/database/search?type=artist&per_page=50&q=Evanescence",
            """{"results":[{"id":42,"title":"Evanescence"}]}""");

        _cache.StoreResponse("https://api.discogs.com/artists/42/releases?sort=year&sort_order=asc&per_page=100&page=1",
            """{"pagination":{"pages":1},"releases":[{"id":50,"type":"master","role":"Main"}]}""");

        _cache.StoreResponse("https://api.discogs.com/masters/50", """
        {
            "id":50,"title":"Fallen","year":2003,"main_release":100,
            "artists":[{"name":"Evanescence"}],
            "tracklist":[{"title":"My Immortal","position":"4"}]
        }
        """);

        _cache.StoreResponse("https://api.discogs.com/releases/100", Release(100, "Album"));

        string versions = string.Join(",", Enumerable.Range(101, 15)
            .Select(id => $$"""{"id":{{id}},"format":"Album"}"""));

        _cache.StoreResponse("https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            $$"""{"versions":[{{versions}}]}""");

        foreach (int id in Enumerable.Range(101, 10))
        {
            _cache.StoreResponse($"https://api.discogs.com/releases/{id}", Release(id, "Album"));
        }

        Track track = new("Evanescence", "My Immortal");
        Dictionary<Track, List<Edition>> result = await _search.FindArtistEditionsAsync([track]);

        Assert.That(result[track].Select(item => item.Id), Is.EquivalentTo(Enumerable.Range(100, 11)));
    }

    [Test]
    public async Task ArtistCatalogue_DuplicateVersionIds_AreDeduplicated()
    {
        _cache.StoreResponse("https://api.discogs.com/database/search?type=artist&per_page=50&q=Evanescence",
            """{"results":[{"id":42,"title":"Evanescence"}]}""");

        _cache.StoreResponse("https://api.discogs.com/artists/42/releases?sort=year&sort_order=asc&per_page=100&page=1",
            """{"pagination":{"pages":1},"releases":[{"id":50,"type":"master","role":"Main"}]}""");

        _cache.StoreResponse("https://api.discogs.com/masters/50", """
        {
            "id":50,"title":"Fallen","year":2003,"main_release":100,
            "artists":[{"name":"Evanescence"}],
            "tracklist":[{"title":"My Immortal","position":"4"}]
        }
        """);

        _cache.StoreResponse("https://api.discogs.com/releases/100", Release(100, "Album"));

        _cache.StoreResponse("https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc", """
        {
            "versions":[
                {"id":100,"format":"Album"},
                {"id":101,"format":"Album"},
                {"id":101,"format":"Album"},
                {"id":102,"format":"Album"}
            ]
        }
        """);

        _cache.StoreResponse("https://api.discogs.com/releases/101", Release(101, "Album"));
        _cache.StoreResponse("https://api.discogs.com/releases/102", Release(102, "Album"));

        Track track = new("Evanescence", "My Immortal");
        Dictionary<Track, List<Edition>> result = await _search.FindArtistEditionsAsync([track]);

        Assert.That(result[track].Select(item => item.Id), Is.EquivalentTo(new[] { 100, 101, 102 }));
    }

    [TestCase("Westworld - Season 1 (Original Soundtrack)", "Westworld Season 1")]
    [TestCase("The Mandalorian Season 2 (Original Score)", "The Mandalorian Season 2")]
    [TestCase("Dark - Season 3", "Dark Season 3")]
    public void GetAlbumSearchNames_SeasonSoundtrack_IncludesSimplifiedTitle(string album, string expected)
    {
        Assert.That(DiscogsCandidateSearch.GetAlbumSearchNames(album), Does.Contain(expected));
    }

    [Test]
    public void GetAlbumSearchNames_AlreadySimplified_DoesNotDuplicate()
    {
        Assert.That(DiscogsCandidateSearch.GetAlbumSearchNames("Westworld Season 1"), Is.EqualTo(new[] { "Westworld Season 1" }));
    }

    [Test]
    public void AddMatchesFromRelease_RockVersion_FindsCandidateWithoutExactEvidence()
    {
        using JsonDocument document = JsonDocument.Parse("""
        {
            "id": 100,
            "master_id": 50,
            "title": "Verschwende Deine Zeit",
            "year": 2004,
            "artists": [{ "name": "Silbermond" }],
            "formats": [{ "descriptions": ["Album"] }],
            "tracklist": [{ "position": "3", "title": "Symphonie" }]
        }
        """);

        Track track = new("Silbermond", "Symphonie [Rock-Version]");
        List<Edition> candidates = [];

        _search.AddMatchesFromRelease(document.RootElement, track, candidates);

        Assert.That(candidates, Has.Count.EqualTo(1));
        Assert.That(candidates[0].Evidence, Does.Contain("PARTIAL_TITLE"));
    }
}
