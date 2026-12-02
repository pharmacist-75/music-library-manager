namespace MusicLibraryManager.Core.Models.Discogs;

internal sealed record Edition(int Id, int MasterId, string Album, int Year, string Position, string TrackTitle, string Classification, string Evidence, string Url, string PerformanceHint);
