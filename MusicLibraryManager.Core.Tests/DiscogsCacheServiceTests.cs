using MusicLibraryManager.Core.Services.Discogs;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class DiscogsCacheServiceTests
{
    private string _directory = null!;
    private string _databasePath = null!;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"mlm-cache-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_directory);
        _databasePath = Path.Combine(_directory, "discogs-cache.sqlite");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Test]
    public void GetResponse_UnknownUrl_ReturnsNull()
    {
        using DiscogsCacheService cache = new(_databasePath);

        string? result = cache.GetResponse("https://api.discogs.com/releases/1");

        Assert.That(result, Is.Null);
    }

    [Test]
    public void StoreResponse_ExistingUrl_UpdatesResponse()
    {
        using DiscogsCacheService cache = new(_databasePath);
        string url = "https://api.discogs.com/releases/1";

        cache.StoreResponse(url, """{"title":"Old"}""");
        cache.StoreResponse(url, """{"title":"New"}""");

        Assert.That(cache.GetResponse(url), Is.EqualTo("""{"title":"New"}"""));
    }

    [Test]
    public void GetResponse_AfterReopeningDatabase_ReturnsStoredResponse()
    {
        string url = "https://api.discogs.com/releases/1";
        string json = """{"title":"Fallen"}""";

        using (DiscogsCacheService cache = new(_databasePath))
        {
            cache.StoreResponse(url, json);
        }

        using DiscogsCacheService reopened = new(_databasePath);

        Assert.That(reopened.GetResponse(url), Is.EqualTo(json));
    }
}
