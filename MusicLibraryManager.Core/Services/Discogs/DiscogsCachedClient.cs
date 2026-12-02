using System.Text.Json;

namespace MusicLibraryManager.Core.Services.Discogs;

internal sealed class DiscogsCachedClient
{
    private readonly DiscogsApiClient _apiClient;
    private readonly DiscogsCacheService _cache;

    public DiscogsCachedClient(DiscogsApiClient apiClient, DiscogsCacheService cache)
    {
        _apiClient = apiClient;
        _cache = cache;
    }

    public async Task<JsonDocument> GetJsonAsync(string url, CancellationToken cancellationToken = default)
    {
        string? cached = _cache.GetResponse(url);

        if (cached is not null)
        {
            return JsonDocument.Parse(cached);
        }

        using JsonDocument document = await _apiClient.GetJsonAsync(url, cancellationToken);

        _cache.StoreResponse(url, document.RootElement.GetRawText());

        return JsonDocument.Parse(document.RootElement.GetRawText());
    }
}
