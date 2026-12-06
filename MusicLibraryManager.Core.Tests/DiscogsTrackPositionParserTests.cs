using MusicLibraryManager.Core.Services.Discogs;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class DiscogsTrackPositionParserTests
{
    [TestCase("4", 4, 1)]
    [TestCase("04", 4, 1)]
    [TestCase("2-04", 4, 2)]
    [TestCase("CD2-04", 4, 2)]
    [TestCase("1.12", 12, 1)]
    [TestCase("CD3-07", 7, 3)]
    public void Parse_ValidPosition_ReturnsTrackAndDisc(string position, int track, int disc)
    {
        (int? parsedTrack, int? parsedDisc) = DiscogsTrackPositionParser.Parse(position);

        Assert.Multiple(() =>
        {
            Assert.That(parsedTrack, Is.EqualTo(track));
            Assert.That(parsedDisc, Is.EqualTo(disc));
        });
    }

    [TestCase("A1")]
    [TestCase("B2")]
    [TestCase("")]
    [TestCase("0")]
    [TestCase("CD1")]
    [TestCase("1-0")]
    public void Parse_AmbiguousPosition_ReturnsNull(string position)
    {
        Assert.That(DiscogsTrackPositionParser.Parse(position), Is.EqualTo(((int?)null, (int?)null)));
    }
}
