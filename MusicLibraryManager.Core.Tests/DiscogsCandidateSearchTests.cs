using MusicLibraryManager.Core.Services.Discogs;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class DiscogsCandidateSearchTests
{
    private string _directory = null!;
    private DiscogsCacheService _cache = null!;
    private HttpClient _httpClient = null!;
    private DiscogsApiClient _apiClient = null!;
    private DiscogsCandidateSearch _search = null!;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"mlm-search-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);

        _cache = new DiscogsCacheService(Path.Combine(_directory, "cache.sqlite"));
        _httpClient = new HttpClient(new HttpClientHandler());
        _apiClient = new DiscogsApiClient(_httpClient, "test-token");

        DiscogsCachedClient cachedClient = new(_apiClient, _cache);
        _search = new DiscogsCandidateSearch(cachedClient);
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
    public async Task FindArtistIdAsync_ExactMatch_ReturnsArtistId()
    {
        string url = "https://api.discogs.com/database/search?type=artist&per_page=50&q=Evanescence";

        _cache.StoreResponse(url, """
            {
                "results": [
                    { "id": 100, "title": "Evanescence (2)" },
                    { "id": 200, "title": "Evanescence Tribute" }
                ]
            }
            """);

        int result = await _search.FindArtistIdAsync("Evanescence");

        Assert.That(result, Is.EqualTo(100));
    }

    [Test]
    public async Task FindArtistIdAsync_NoExactMatch_ReturnsZero()
    {
        string url = "https://api.discogs.com/database/search?type=artist&per_page=50&q=Nightwish";

        _cache.StoreResponse(url, """
            {
                "results": [
                    { "id": 123, "title": "Nightwish Tribute" }
                ]
            }
            """);

        int result = await _search.FindArtistIdAsync("Nightwish");

        Assert.That(result, Is.Zero);
    }

    [Test]
    public async Task FindArtistMastersAsync_FiltersAndDeduplicatesMasters()
    {
        string url = "https://api.discogs.com/artists/123/releases?sort=year&sort_order=asc&per_page=100&page=1";

        _cache.StoreResponse(url, """
            {
                "pagination": { "pages": 1 },
                "releases": [
                    { "id": 10, "type": "master", "role": "Main" },
                    { "id": 10, "type": "master", "role": "Main" },
                    { "id": 11, "type": "release", "role": "Main" },
                    { "id": 12, "type": "master", "role": "Appearance" },
                    { "id": 13, "type": "master", "role": "Main" }
                ]
            }
            """);

        List<int> result = await _search.FindArtistMastersAsync(123);

        Assert.That(result, Is.EqualTo(new[] { 10, 13 }));
    }

    [Test]
    public void ArtistSearchNames_KnownAlias_IncludesCanonicalName()
    {
        string[] result = _search.ArtistSearchNames("Fanta 4").ToArray();

        Assert.That(result, Is.EqualTo(new[] { "Fanta 4", "Die Fantastischen Vier" }));
    }

    [Test]
    public void ArtistSearchNames_KnownBand_DoesNotSplitName()
    {
        string[] result = _search.ArtistSearchNames("Simon & Garfunkel").ToArray();

        Assert.That(result, Is.EqualTo(new[] { "Simon & Garfunkel" }));
    }

    [Test]
    public void ArtistSearchNames_CustomAlias_IncludesAlias()
    {
        Dictionary<string, string> aliases = new()
        {
            ["GNR"] = "Guns N' Roses"
        };

        DiscogsCandidateSearch search = new(new DiscogsCachedClient(_apiClient, _cache), aliases);

        string[] result = search.ArtistSearchNames("GNR").ToArray();

        Assert.That(result, Is.EqualTo(new[] { "GNR", "Guns N' Roses" }));
    }

    [Test]
    public void ArtistSearchNames_CustomAlias_OverridesDefault()
    {
        Dictionary<string, string> aliases = new()
        {
            ["Beatles"] = "The Beatles UK"
        };

        DiscogsCandidateSearch search = new(new DiscogsCachedClient(_apiClient, _cache), aliases);

        string[] result = search.ArtistSearchNames("Beatles").ToArray();

        Assert.That(result, Is.EqualTo(new[] { "Beatles", "The Beatles UK" }));
    }

    [Test]
    public void ArtistSearchNames_Collaboration_DoesNotSplitArtist()
    {
        string[] result = _search.ArtistSearchNames("Artist A feat. Artist B").ToArray();

        Assert.That(result, Is.EqualTo(new[] { "Artist A feat. Artist B" }));
    }

    [Test]
    public void GetCollaborationArtists_Featuring_ReturnsParticipants()
    {
        string[] result = DiscogsCandidateSearch.GetCollaborationArtists("Artist A feat. Artist B").ToArray();

        Assert.That(result, Is.EqualTo(new[] { "Artist A", "Artist B" }));
    }

    [TestCase("Simon & Garfunkel")]
    [TestCase("Huey Lewis & The News")]
    [TestCase("Ich + Ich")]
    public void GetCollaborationArtists_BandName_ReturnsNoParticipants(string artist)
    {
        Assert.That(DiscogsCandidateSearch.GetCollaborationArtists(artist), Is.Empty);
    }
}
