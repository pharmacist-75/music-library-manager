using MusicLibraryManager.Core.Services;

namespace MusicLibraryManager.Core.Tests;

[TestFixture]
public class MusicTitleParserTests
{
    [TestCase("Nightwish - Nemo.mp3", "Nightwish", "Nemo")]
    [TestCase("04 - The Carpenter.mp3", "", "The Carpenter")]
    [TestCase("04.mp3", "", "")]
    [TestCase("Nemo.mp3", "", "Nemo")]
    [TestCase("AC-DC - Thunderstruck.mp3", "AC-DC", "Thunderstruck")]
    [TestCase("Simon & Garfunkel - The Sound of Silence.mp3", "Simon & Garfunkel", "The Sound of Silence")]
    public void ParseFilename_ExtractsArtistAndTitle(string filename, string expectedArtist, string expectedTitle)
    {
        (string artist, string title) = MusicTitleParser.ParseFilename(filename);

        Assert.Multiple(() =>
        {
            Assert.That(artist, Is.EqualTo(expectedArtist));
            Assert.That(title, Is.EqualTo(expectedTitle));
        });
    }

    [TestCase("Nemo (Live)", "Nemo", "Live")]
    [TestCase("Nemo (Live at Wacken)", "Nemo", "Live at Wacken")]
    [TestCase("Nemo [Live 2013]", "Nemo", "Live 2013")]
    public void Parse_LiveSuffix_ExtractsVersionInfo(string input, string expectedTitle, string expectedVersion)
    {
        (string title, string? versionInfo, bool isLiveVersion) = MusicTitleParser.Parse(input);

        Assert.Multiple(() =>
        {
            Assert.That(title, Is.EqualTo(expectedTitle));
            Assert.That(versionInfo, Is.EqualTo(expectedVersion));
            Assert.That(isLiveVersion, Is.True);
        });
    }

    [Test]
    public void Parse_StudioTitle_PreservesTitle()
    {
        (string title, string? versionInfo, bool isLiveVersion) = MusicTitleParser.Parse("My Immortal");

        Assert.Multiple(() =>
        {
            Assert.That(title, Is.EqualTo("My Immortal"));
            Assert.That(versionInfo, Is.Null);
            Assert.That(isLiveVersion, Is.False);
        });
    }

    [TestCase("Symphonie [Rock-Version]", "Symphonie", "Rock-Version")]
    [TestCase("Nemo (Acoustic Version)", "Nemo", "Acoustic Version")]
    [TestCase("Wishmaster [Demo]", "Wishmaster", "Demo")]
    [TestCase("Song (Radio Edit)", "Song", "Radio Edit")]
    public void Parse_VersionSuffix_ExtractsVersion(string input, string expectedTitle, string expectedVersion)
    {
        (string title, string? versionInfo, bool isLiveVersion) = MusicTitleParser.Parse(input);

        Assert.Multiple(() =>
        {
            Assert.That(title, Is.EqualTo(expectedTitle));
            Assert.That(versionInfo, Is.EqualTo(expectedVersion));
            Assert.That(isLiveVersion, Is.False);
        });
    }

    [TestCase("Symphonie [Rock-Version]", "Symphonie", "Rock-Version", false)]
    [TestCase("Wishmaster (MTV Unplugged)", "Wishmaster", "MTV Unplugged", false)]
    [TestCase("Nemo (Unplugged)", "Nemo", "Unplugged", false)]
    [TestCase("Song (Acapella)", "Song", "Acapella", false)]
    [TestCase("Song (Remix)", "Song", "Remix", false)]
    [TestCase("Nemo (Live at Wacken)", "Nemo", "Live at Wacken", true)]
    public void Parse_KnownVersion_ExtractsSuffix(
        string input, string expectedTitle, string expectedVersion, bool expectedLive)
    {
        (string title, string? version, bool isLive) = MusicTitleParser.Parse(input);

        Assert.Multiple(() =>
        {
            Assert.That(title, Is.EqualTo(expectedTitle));
            Assert.That(version, Is.EqualTo(expectedVersion));
            Assert.That(isLive, Is.EqualTo(expectedLive));
        });
    }

    [TestCase("Song (Part 2)")]
    [TestCase("Song (Reprise)")]
    [TestCase("Song (1978)")]
    public void Parse_UnknownSuffix_PreservesOriginalTitle(string input)
    {
        (string title, string? version, bool isLive) = MusicTitleParser.Parse(input);

        Assert.Multiple(() =>
        {
            Assert.That(title, Is.EqualTo(input));
            Assert.That(version, Is.Null);
            Assert.That(isLive, Is.False);
        });
    }
}
