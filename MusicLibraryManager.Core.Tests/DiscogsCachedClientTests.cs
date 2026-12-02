using MusicLibraryManager.Core.Services.Discogs;
using System.Net;
using System.Text.Json;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class DiscogsCachedClientTests
{
    [Test]
    public async Task GetJsonAsync_CacheHit_DoesNotSendHttpRequest()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"mlm-cache-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            string url = "https://api.discogs.com/releases/1";
            string path = Path.Combine(directory, "discogs-cache.sqlite");
            int requestCount = 0;

            using (DiscogsCacheService cache = new(path))
            using (HttpClient httpClient = new(new StubHandler(() => requestCount++)))
            using (DiscogsApiClient apiClient = new(httpClient, "test-token"))
            {
                cache.StoreResponse(url, """{"title":"Fallen"}""");

                DiscogsCachedClient client = new(apiClient, cache);

                using JsonDocument result = await client.GetJsonAsync(url);

                Assert.Multiple(() =>
                {
                    Assert.That(requestCount, Is.Zero);
                    Assert.That(result.RootElement.GetProperty("title").GetString(), Is.EqualTo("Fallen"));
                });
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task GetJsonAsync_CacheMiss_FetchesAndCachesResponse()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"mlm-cache-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            string url = "https://api.discogs.com/releases/1";
            string path = Path.Combine(directory, "discogs-cache.sqlite");
            int requestCount = 0;

            using (DiscogsCacheService cache = new(path))
            using (HttpClient httpClient = new(new StubHandler(() => requestCount++)))
            using (DiscogsApiClient apiClient = new(httpClient, "test-token"))
            {
                DiscogsCachedClient client = new(apiClient, cache);

                using JsonDocument first = await client.GetJsonAsync(url);
                using JsonDocument second = await client.GetJsonAsync(url);

                Assert.Multiple(() =>
                {
                    Assert.That(requestCount, Is.EqualTo(1));
                    Assert.That(first.RootElement.GetProperty("title").GetString(), Is.EqualTo("Network"));
                    Assert.That(second.RootElement.GetProperty("title").GetString(), Is.EqualTo("Network"));
                    Assert.That(cache.GetResponse(url), Is.EqualTo("""{"title":"Network"}"""));
                });
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class StubHandler(Action onRequest) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onRequest();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"title":"Network"}""")
            });
        }
    }
}
