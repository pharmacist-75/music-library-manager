namespace MusicLibraryManager.Core.Models.Discogs;

internal sealed record DiscogsAnalysisResult(AlbumChoice Choice, IReadOnlyList<Edition> Candidates);
