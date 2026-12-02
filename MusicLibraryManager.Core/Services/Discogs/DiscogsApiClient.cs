
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MusicLibraryManager.Core.Services.Discogs;

internal sealed class DiscogsApiClient : IDisposable
{
    private readonly HttpClient _client;
    private readonly string _token;
    private readonly SemaphoreSlim _rateLimiter = new(1, 1);
    private DateTime _lastRequest = DateTime.MinValue;

    public DiscogsApiClient(HttpClient client, string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        _client = client;
        _token = token;
    }

    public async Task<JsonDocument> GetJsonAsync(string url, CancellationToken cancellationToken = default)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            await _rateLimiter.WaitAsync(cancellationToken);

            HttpResponseMessage response;

            try
            {
                TimeSpan delay = TimeSpan.FromMilliseconds(1250) - (DateTime.UtcNow - _lastRequest);

                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, cancellationToken);
                }

                _lastRequest = DateTime.UtcNow;

                using HttpRequestMessage request = new(HttpMethod.Get, url);

                request.Headers.TryAddWithoutValidation("Authorization", $"Discogs token={_token}");

                request.Headers.UserAgent.ParseAdd("MusicLibraryManager/1.0 (https://github.com/pharmacist-75/music-library-manager)");

                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                response = await _client.SendAsync(request, cancellationToken);
            }
            finally
            {
                _rateLimiter.Release();
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);

                    return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                }

                if (response.StatusCode != HttpStatusCode.TooManyRequests && (int)response.StatusCode < 500)
                {
                    response.EnsureSuccessStatusCode();
                }

                if (attempt == 3)
                {
                    response.EnsureSuccessStatusCode();
                }

                TimeSpan backoff = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));

                await Task.Delay(
                    backoff > TimeSpan.Zero
                        ? backoff
                        : TimeSpan.FromSeconds(2),
                    cancellationToken);
            }
        }

        throw new InvalidOperationException("Request failed.");
    }

    public void Dispose()
    {
        _rateLimiter.Dispose();
    }
}
