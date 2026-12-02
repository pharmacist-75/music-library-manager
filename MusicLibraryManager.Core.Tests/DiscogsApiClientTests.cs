using MusicLibraryManager.Core.Services.Discogs;
using System.Net;
using System.Text.Json;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class DiscogsApiClientTests
{
    [Test]
    public async Task GetJsonAsync_ValidResponse_ReturnsJsonDocument()
    {
        using HttpClient httpClient = CreateHttpClient(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"title":"Fallen"}""")
            });

        using DiscogsApiClient client = new(httpClient, "test-token");
        using JsonDocument document = await client.GetJsonAsync("https://api.discogs.com/releases/1");

        Assert.That(document.RootElement.GetProperty("title").GetString(), Is.EqualTo("Fallen"));
    }

    [Test]
    public void GetJsonAsync_NotFound_ThrowsHttpRequestException()
    {
        using HttpClient httpClient = CreateHttpClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using DiscogsApiClient client = new(httpClient, "test-token");

        HttpRequestException? exception = Assert.ThrowsAsync<HttpRequestException>(async () => await client.GetJsonAsync("https://api.discogs.com/releases/1"));

        Assert.That(exception?.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetJsonAsync_TooManyRequests_RetriesRequest()
    {
        int requestCount = 0;

        using HttpClient httpClient = CreateHttpClient(_ =>
        {
            requestCount++;

            return requestCount == 1
                ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero) }
                }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":"success"}""")
                };
        });

        using DiscogsApiClient client = new(httpClient, "test-token");
        using JsonDocument document = await client.GetJsonAsync("https://api.discogs.com/releases/1");

        Assert.Multiple(() =>
        {
            Assert.That(requestCount, Is.EqualTo(2));
            Assert.That(document.RootElement.GetProperty("result").GetString(), Is.EqualTo("success"));
        });
    }

    private static HttpClient CreateHttpClient(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
    {
        return new HttpClient(new StubHttpMessageHandler(responseFactory));
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(responseFactory(request));
        }
    }
}
