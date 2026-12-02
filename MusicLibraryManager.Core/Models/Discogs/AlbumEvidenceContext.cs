namespace MusicLibraryManager.Core.Models.Discogs;

internal sealed record AlbumEvidenceContext(int TrackCount, Dictionary<int, int> ReleaseCoverage);
