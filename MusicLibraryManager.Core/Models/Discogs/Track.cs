namespace MusicLibraryManager.Core.Models.Discogs;

internal sealed record Track(string Artist, string Title, string AlbumHint = "", string AlbumArtist = "", int TrackNumber = 0, int DiscNumber = 0, int DurationSeconds = 0, string FilePath = "", bool MissingTitle = false);
