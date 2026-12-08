using MusicLibraryManager.Services;
using NUnit.Framework;
using System;

namespace MusicLibraryManager.Tests;

[TestFixture]
internal sealed class Mp3FileNameServiceTests
{
    [Test]
    public void Suggest_UsesCorrectedArtistAndTitle()
    {
        Assert.That(Mp3FileNameService.Suggest("Within Temptation", "Ice Queen", "old.mp3"),
            Is.EqualTo("Within Temptation - Ice Queen.mp3"));
    }

    [Test]
    public void Suggest_ReplacesInvalidWindowsCharacters()
    {
        Assert.That(Mp3FileNameService.Suggest("AC/DC", "Song: Live?", "old.mp3"),
            Is.EqualTo("AC_DC - Song_ Live_.mp3"));
    }

    [Test]
    public void Suggest_PreservesNameWhenMetadataMissing()
    {
        Assert.That(Mp3FileNameService.Suggest("", "Song", "old.mp3"), Is.EqualTo("old.mp3"));
    }

    [TestCase("../other.mp3")]
    [TestCase("C:\\other.mp3")]
    [TestCase("file.txt")]
    [TestCase("CON.mp3")]
    public void ResolveTarget_RejectsInvalidFilename(string filename)
    {
        Assert.That(() => Mp3FileNameService.ResolveTarget(@"C:\\Music\\old.mp3", filename),
            Throws.TypeOf<InvalidOperationException>());
    }
}
