using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Core.Services.Discogs;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public sealed class DiscogsAnalysisServiceTests
{
    private string _directory = null!;
    private DiscogsCacheService _cache = null!;
    private HttpClient _httpClient = null!;
    private DiscogsApiClient _apiClient = null!;
    private DiscogsAnalysisService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"mlm-analysis-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);

        _cache = new DiscogsCacheService(Path.Combine(_directory, "cache.sqlite"));
        _httpClient = new HttpClient(new NoNetworkHandler());
        _apiClient = new DiscogsApiClient(_httpClient, "test-token");

        DiscogsCachedClient cachedClient = new(_apiClient, _cache);
        DiscogsCandidateSearch search = new(cachedClient);
        _service = new DiscogsAnalysisService(search);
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
    public async Task AnalyzeAsync_EmptyTracks_ReturnsEmptyResults()
    {
        IReadOnlyList<DiscogsAnalysisResult> results = await _service.AnalyzeAsync([]);

        Assert.That(results, Is.Empty);
    }

    [Test]
    public async Task AnalyzeAsync_AlbumHint_ReturnsVerifiedAlbumWithCandidates()
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=master&per_page=50&release_title=Fallen&artist=Evanescence",
            """{"results":[{"id":50,"title":"Fallen"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50",
            """{"id":50,"title":"Fallen","year":2003,"main_release":100,"artists":[{"name":"Evanescence"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/releases/100",
            """
            {
                "id":100,
                "master_id":50,
                "title":"Fallen",
                "year":2003,
                "artists":[{"name":"Evanescence"}],
                "formats":[{"descriptions":["Album"]}],
                "tracklist":[{"position":"4","title":"My Immortal","duration":"4:28"}]
            }
            """);

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            """{"versions":[]}""");

        Track track = new("Evanescence", "My Immortal", "Fallen", "Evanescence");

        IReadOnlyList<DiscogsAnalysisResult> results = await _service.AnalyzeAsync([track]);

        Assert.That(results, Has.Count.EqualTo(1));

        DiscogsAnalysisResult result = results[0];

        Assert.Multiple(() =>
        {
            Assert.That(result.Choice.Track, Is.EqualTo(track));
            Assert.That(result.Choice.Status, Is.EqualTo("TRACKLIST_VERIFIED"));
            Assert.That(result.Choice.Album, Is.EqualTo("Fallen"));
            Assert.That(result.Choice.MasterId, Is.EqualTo(50));
            Assert.That(result.Candidates.Select(item => item.Id), Does.Contain(100));
        });
    }

    private sealed class NoNetworkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException($"Unexpected network request: {request.RequestUri}");
        }
    }

    [Test]
    public async Task AnalyzeAsync_MultipleTracksFromSameAlbum_UsesSharedAlbumEvidence()
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=master&per_page=50&release_title=Fallen&artist=Evanescence",
            """{"results":[{"id":50,"title":"Fallen"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50",
            """{"id":50,"title":"Fallen","year":2003,"main_release":100,"artists":[{"name":"Evanescence"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/releases/100",
            """
        {
            "id":100,
            "master_id":50,
            "title":"Fallen",
            "year":2003,
            "artists":[{"name":"Evanescence"}],
            "formats":[{"descriptions":["Album"]}],
            "tracklist":[
                {"position":"1","title":"Going Under","duration":"3:34"},
                {"position":"4","title":"My Immortal","duration":"4:28"}
            ]
        }
        """);

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            """{"versions":[]}""");

        Track first = new("Evanescence", "Going Under", "Fallen", "Evanescence");
        Track second = new("Evanescence", "My Immortal", "Fallen", "Evanescence");

        IReadOnlyList<DiscogsAnalysisResult> results = await _service.AnalyzeAsync([first, second]);

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(2));
            Assert.That(results.All(result => result.Choice.Status == "TRACKLIST_VERIFIED"), Is.True);
            Assert.That(results.All(result => result.Choice.MasterId == 50), Is.True);
            Assert.That(results.All(result => result.Candidates.Any(candidate => candidate.Id == 100)), Is.True);
        });
    }

    [Test]
    public async Task AnalyzeAsync_UnknownFormatWithThreeMatchingTracks_ReturnsReview()
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=master&per_page=50&release_title=Test%20Album&artist=Test%20Artist",
            """{"results":[{"id":50,"title":"Test Album"}]}""");

        _cache.StoreResponse("https://api.discogs.com/masters/50", """
        {
            "id":50,
            "title":"Test Album",
            "year":2020,
            "main_release":100,
            "artists":[{"name":"Test Artist"}]
        }
        """);

        _cache.StoreResponse("https://api.discogs.com/releases/100", """
        {
            "id":100,
            "master_id":50,
            "title":"Test Album",
            "year":2020,
            "artists":[{"name":"Test Artist"}],
            "formats":[{"name":"CD","descriptions":[]}],
            "tracklist":[
                {"position":"1","title":"Song One","duration":"3:10"},
                {"position":"2","title":"Song Two","duration":"3:20"},
                {"position":"3","title":"Song Three","duration":"3:30"}
            ]
        }
        """);

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            """{"versions":[]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=artist&per_page=50&q=Test%20Artist",
            """{"results":[]}""");

        string[] titles = ["Song One", "Song Two", "Song Three"];

        foreach (string title in titles)
        {
            string url = $"https://api.discogs.com/database/search?type=release&per_page=50&artist=Test%20Artist&track={Uri.EscapeDataString(title)}";
            _cache.StoreResponse(url, """{"results":[]}""");
        }

        List<Track> tracks = titles.Select((title, index) => new Track("Test Artist", title, "Test Album", "Test Artist", index + 1, 1, 0, $"track-{index + 1}.mp3")).ToList();

        IReadOnlyList<DiscogsAnalysisResult> results = await _service.AnalyzeAsync(tracks);

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(3));
            Assert.That(results.All(result => result.Choice.Status == "REVIEW"), Is.True);
            Assert.That(results.All(result => result.Choice.ReleaseId == 100), Is.True);
            Assert.That(results.All(result => result.Choice.Reason.Contains("corroborated by 3 tracks")), Is.True);
        });
    }

    [TestCase("Album", "REVIEW")]
    [TestCase("Compilation", "UNRESOLVED")]
    public async Task AnalyzeAsync_UnofficialBonus_RequiresVerifiedAlbumMaster(string mainFormat, string expectedStatus)
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=master&per_page=50&release_title=Example%20Album&artist=Example%20Artist",
            """{"results":[{"id":50,"title":"Example Album"}]}""");

        _cache.StoreResponse("https://api.discogs.com/masters/50", """
        {
            "id":50,"title":"Example Album","year":2020,"main_release":100,
            "artists":[{"name":"Example Artist"}]
        }
        """);

        _cache.StoreResponse("https://api.discogs.com/releases/100", $$"""
        {
            "id":100,"master_id":50,"title":"Example Album","year":2020,
            "artists":[{"name":"Example Artist"}],
            "formats":[{"descriptions":["{{mainFormat}}"]}],
            "tracklist":[{"position":"1","title":"Anchor"}]
        }
        """);

        _cache.StoreResponse(
            "https://api.discogs.com/masters/50/versions?per_page=100&page=1&sort=released&sort_order=asc",
            """{"versions":[{"id":101,"format":"Album"}]}""");

        _cache.StoreResponse("https://api.discogs.com/releases/101", """
        {
            "id":101,"master_id":50,"title":"Example Album","year":2021,
            "artists":[{"name":"Example Artist"}],
            "formats":[{"descriptions":["Album","Unofficial Release"]}],
            "tracklist":[{"position":"2","title":"Bonus"}]
        }
        """);

        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=artist&per_page=50&q=Example%20Artist",
            """{"results":[]}""");

        foreach (string title in new[] { "Anchor", "Bonus" })
        {
            string url = $"https://api.discogs.com/database/search?type=release&per_page=50&artist=Example%20Artist&track={title}";
            _cache.StoreResponse(url, """{"results":[]}""");
        }

        Track anchor = new("Example Artist", "Anchor", "Example Album", "Example Artist");
        Track bonus = new("Example Artist", "Bonus", "Example Album", "Example Artist");

        IReadOnlyList<DiscogsAnalysisResult> results = await _service.AnalyzeAsync([anchor, bonus]);

        DiscogsAnalysisResult bonusResult = results.Single(result => result.Choice.Track == bonus);

        Assert.Multiple(() =>
        {
            Assert.That(bonusResult.Choice.Status, Is.EqualTo(expectedStatus));
            Assert.That(bonusResult.Candidates.Any(candidate => candidate.Id == 101 && candidate.Classification == "UNOFFICIAL"), Is.True);
        });

        if (expectedStatus == "REVIEW")
        {
            Assert.That(bonusResult.Choice.Reason, Does.Contain("shares master with a verified studio album"));
        }
    }

    [Test]
    public async Task AnalyzeAsync_EquallyDatedAlbumMasters_ReturnsReview()
    {
        _cache.StoreResponse(
            "https://api.discogs.com/database/search?type=artist&per_page=50&q=Example%20Artist",
            """{"results":[{"id":42,"title":"Example Artist"}]}""");

        _cache.StoreResponse(
            "https://api.discogs.com/artists/42/releases?sort=year&sort_order=asc&per_page=100&page=1",
            """
        {
            "pagination":{"pages":1},
            "releases":[
                {"id":50,"type":"master","role":"Main"},
                {"id":51,"type":"master","role":"Main"}
            ]
        }
        """);

        foreach (int masterId in new[] { 50, 51 })
        {
            int releaseId = masterId + 50;

            _cache.StoreResponse($"https://api.discogs.com/masters/{masterId}", $$"""
            {
                "id":{{masterId}},
                "title":"Album {{masterId}}",
                "year":2020,
                "main_release":{{releaseId}},
                "artists":[{"name":"Example Artist"}],
                "tracklist":[{"position":"1","title":"Shared Song"}]
            }
            """);

            _cache.StoreResponse($"https://api.discogs.com/releases/{releaseId}", $$"""
            {
                "id":{{releaseId}},
                "master_id":{{masterId}},
                "title":"Album {{masterId}}",
                "year":2020,
                "artists":[{"name":"Example Artist"}],
                "formats":[{"descriptions":["Album"]}],
                "tracklist":[{"position":"1","title":"Shared Song"}]
            }
            """);

            _cache.StoreResponse(
                $"https://api.discogs.com/masters/{masterId}/versions?per_page=100&page=1&sort=released&sort_order=asc",
                """{"versions":[]}""");
        }

        Track track = new("Example Artist", "Shared Song");

        IReadOnlyList<DiscogsAnalysisResult> results = await _service.AnalyzeAsync([track]);

        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(1));
            Assert.That(results[0].Candidates.Select(item => item.MasterId), Is.EquivalentTo(new[] { 50, 51 }));
            Assert.That(results[0].Choice.Status, Is.EqualTo("REVIEW"));
            Assert.That(results[0].Choice.AlbumCandidates, Is.EqualTo(2));
            Assert.That(results[0].Choice.Reason, Does.Contain("Multiple equally dated album masters"));
        });
    }
}
