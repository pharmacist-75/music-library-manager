namespace MusicLibraryManager.Core.Models.Discogs;

internal sealed record AlbumChoice(Track Track, string Status, string Album, int AlbumYear, string EditionYear, string Position, int MasterId, int ReleaseId, int AlbumCandidates, int MatchedEditions, string Reason, string WikipediaUrl, string Error, string SuggestedTitle = "");
