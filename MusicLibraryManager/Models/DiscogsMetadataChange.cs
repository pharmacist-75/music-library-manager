namespace MusicLibraryManager.Models;

internal sealed class DiscogsMetadataChange
{
    public bool Apply { get; set; }
    public string FilePath { get; set; } = "";
    public string OldFileName { get; set; } = "";
    public string NewFileName { get; set; } = "";
    public string OldArtist { get; set; } = "";
    public string NewArtist { get; set; } = "";
    public string OldTitle { get; set; } = "";
    public string NewTitle { get; set; } = "";
    public string OldAlbum { get; set; } = "";
    public string NewAlbum { get; set; } = "";
    public string OldYear { get; set; } = "";
    public string NewYear { get; set; } = "";
    public string OldTrackNumber { get; set; } = "";
    public string NewTrackNumber { get; set; } = "";
    public string OldDiscNumber { get; set; } = "";
    public string NewDiscNumber { get; set; } = "";
}
