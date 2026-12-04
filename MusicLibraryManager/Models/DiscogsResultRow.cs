using System.ComponentModel;
using MusicLibraryManager.Core.Models.Discogs;

namespace MusicLibraryManager.Models;

internal sealed class DiscogsResultRow
{
    public string Status { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Title { get; set; } = "";
    public string Album { get; set; } = "";
    public int AlbumYear { get; set; }
    public int MasterId { get; set; }
    public int ReleaseId { get; set; }
    public int Candidates { get; set; }
    public string Reason { get; set; } = "";
    public string SuggestedTitle { get; set; } = "";
    public string FilePath { get; set; } = "";

    [Browsable(false)]
    public DiscogsAnalysisResult Analysis { get; set; } = null!;

    public static DiscogsResultRow FromAnalysis(DiscogsAnalysisResult result)
    {
        return new DiscogsResultRow
        {
            Status = result.Choice.Status,
            Artist = result.Choice.Track.Artist,
            Title = result.Choice.Track.Title,
            Album = result.Choice.Album,
            AlbumYear = result.Choice.AlbumYear,
            MasterId = result.Choice.MasterId,
            ReleaseId = result.Choice.ReleaseId,
            Candidates = result.Candidates.Count,
            Reason = result.Choice.Reason,
            SuggestedTitle = result.Choice.SuggestedTitle,
            FilePath = result.Choice.Track.FilePath,
            Analysis = result
        };
    }
}
