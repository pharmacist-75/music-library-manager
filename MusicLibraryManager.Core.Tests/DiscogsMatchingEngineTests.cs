using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Core.Services.Discogs;
using System.Globalization;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class DiscogsMatchingEngineTests
{
    [Test]
    public void Choose_CompleteUnknownFormatEdition_ReturnsReview()
    {
        List<Track> tracks = Enumerable.Range(1, 34).Select(number => new Track("Ramin Djawadi", $"Song {number}", "Westworld Season 1", "Ramin Djawadi", number, 0, 0, $@"C:\Music\Westworld Season 1\{number:00}.mp3")).ToList();

        Dictionary<Track, List<Edition>> candidates = tracks.ToDictionary(track => track, _ => new List<Edition>());

        foreach (Track track in tracks)
        {
            candidates[track].Add(CreateEdition(23005406, 1161869, track, "UNKNOWN_FORMAT"));

            if (track.TrackNumber <= 13)
            {
                candidates[track].Add(CreateEdition(37654113, 1161869, track, "ALBUM"));
            }
        }

        Dictionary<string, AlbumEvidenceContext> context =
            DiscogsMatchingEngine.BuildAlbumEvidence(tracks, candidates);

        AlbumChoice result = DiscogsMatchingEngine.Choose(tracks[0], candidates[tracks[0]], [1161869], context);

        Assert.Multiple(() =>
        {
            Assert.That(result.ReleaseId, Is.EqualTo(23005406));
            Assert.That(result.Status, Is.EqualTo("REVIEW"));
        });
    }

    [Test]
    public void Choose_SingleUnknownFormatCandidate_ReturnsUnresolved()
    {
        Track track = new("Someone", "Song", "Unidentified Album", "Someone", 1, 0, 0, "isolated.mp3");

        Edition edition = CreateEdition(7, 7, track, "UNKNOWN_FORMAT", 2001);

        Dictionary<Track, List<Edition>> candidates = new()
        {
            [track] = [edition]
        };

        AlbumChoice result = DiscogsMatchingEngine.Choose(track, [edition], [], DiscogsMatchingEngine.BuildAlbumEvidence([track], candidates));

        Assert.That(result.Status, Is.EqualTo("UNRESOLVED"));
    }

    [Test]
    public void Choose_DemoAndStudioAlbum_PrefersStudioAlbum()
    {
        Track track = new("Evanescence", "My Immortal");

        List<Edition> candidates =
        [
            new(1, 1, "Origin", 2000, "4", "My Immortal", "DEMO", Evidence(2000), "", ""),
            new(2, 2, "Fallen", 2003, "4", "My Immortal", "ALBUM", Evidence(2003), "", "")
        ];

        AlbumChoice result = DiscogsMatchingEngine.Choose(track, candidates, [2], new());

        Assert.Multiple(() =>
        {
            Assert.That(result.Album, Is.EqualTo("Fallen"));
            Assert.That(result.Status, Is.EqualTo("TRACKLIST_VERIFIED"));
        });
    }

    [Test]
    public void AlbumTitleMatches_SoundtrackSuffix_ReturnsTrue()
    {
        bool result = DiscogsMatchingEngine.AlbumTitleMatches("The Lord Of The Rings: The Fellowship Of The Ring (Original Motion Picture Soundtrack)", "The Lord of the Rings - The Fellowship of the Ring");

        Assert.That(result, Is.True);
    }

    [Test]
    public void AlbumTitleMatches_PrefixOnly_ReturnsFalse()
    {
        bool result = DiscogsMatchingEngine.AlbumTitleMatches("Music For Men", "Music");

        Assert.That(result, Is.False);
    }

    private static Edition CreateEdition(int releaseId, int masterId, Track track, string format, int year = 2017)
    {
        return new Edition(releaseId, masterId, track.AlbumHint, year, track.TrackNumber.ToString(CultureInfo.InvariantCulture), track.Title, format, Evidence(year), "", "");
    }

    private static string Evidence(int year) => $"{year}|EXACT_TITLE|STUDIO_REQUEST|NO_LIVE_EVIDENCE|ARTIST_EXACT";

    [TestCase("Westworld Season 1", "Westworld: Series 1 (Original Soundtrack)", true)]
    [TestCase("Westworld Season 1", "Westworld Season 2", false)]
    [TestCase("Dark Season 3", "Dark Series 3 (Original Soundtrack)", true)]
    [TestCase("Dark Season 3", "The Dark Season 3", false)]
    public void AlbumTitleMatches_SeasonSoundtrack_MatchesCorrectly(string wanted, string found, bool expected)
    {
        Assert.That(DiscogsMatchingEngine.AlbumTitleMatches(found, wanted), Is.EqualTo(expected));
    }

    [Test]
    public void Rerank_UnknownFormatWithoutCorroboration_ReturnsUnresolved()
    {
        Track track = new("Someone", "Song", "Unidentified Album", "Someone");

        Edition edition = new(7, 7, "Unidentified Album", 2001, "1", "Song",
            "UNKNOWN_FORMAT", "2001|EXACT_TITLE|STUDIO_REQUEST|NO_LIVE_EVIDENCE|ARTIST_EXACT", "", "");

        Dictionary<Track, List<Edition>> candidates = new()
        {
            [track] = [edition]
        };

        IReadOnlyList<AlbumChoice> results = DiscogsMatchingEngine.Rerank([track], candidates);

        Assert.That(results.Single().Status, Is.EqualTo("UNRESOLVED"));
    }

    [Test]
    public void Rerank_DuplicateCandidates_DoesNotCountTwice()
    {
        Track track = new("Evanescence", "My Immortal");

        Edition edition = new(2, 2, "Fallen", 2003, "4", "My Immortal", "ALBUM", "2003|EXACT_TITLE|STUDIO_REQUEST|NO_LIVE_EVIDENCE|ARTIST_EXACT", "", "");

        Dictionary<Track, List<Edition>> candidates = new()
        {
            [track] = [edition, edition]
        };

        IReadOnlyList<AlbumChoice> results = DiscogsMatchingEngine.Rerank([track], candidates);

        Assert.Multiple(() =>
        {
            Assert.That(results.Single().Status, Is.EqualTo("TRACKLIST_VERIFIED"));
            Assert.That(results.Single().MatchedEditions, Is.EqualTo(1));
        });
    }
}
