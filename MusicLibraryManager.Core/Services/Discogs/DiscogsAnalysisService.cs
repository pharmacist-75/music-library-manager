using MusicLibraryManager.Core.Models.Discogs;

namespace MusicLibraryManager.Core.Services.Discogs;

internal sealed class DiscogsAnalysisService
{
    private readonly DiscogsCandidateSearch _candidateSearch;

    public DiscogsAnalysisService(DiscogsCandidateSearch candidateSearch)
    {
        _candidateSearch = candidateSearch;
    }

    public async Task<IReadOnlyList<DiscogsAnalysisResult>> AnalyzeAsync(IReadOnlyCollection<Track> tracks)
    {
        List<DiscogsAnalysisResult> results = [];

        foreach (IGrouping<string, Track> artistGroup in tracks.GroupBy(track => MusicTextNormalizer.Normalize(track.AlbumHint.Length > 0 && track.AlbumArtist.Length > 0 ? track.AlbumArtist : track.Artist)))
        {
            List<Track> artistTracks = artistGroup.ToList();
            Dictionary<Track, List<Edition>> found = await _candidateSearch.FindArtistEditionsAsync(artistTracks);

            IReadOnlyList<AlbumChoice> choices = DiscogsMatchingEngine.Rerank(artistTracks, found);

            foreach (AlbumChoice choice in choices)
            {
                List<Edition> editions = found.GetValueOrDefault(choice.Track) ?? [];
                results.Add(new DiscogsAnalysisResult(choice, editions));
            }
        }

        return results;
    }
}
