
using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Models;
using MusicLibraryManager.Services;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace MusicLibraryManager.Tests;

[TestFixture]
public sealed class DiscogsTrackPreparationServiceTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"mlm-tracks-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public void Scan_ExistingMetadata_TakesPrecedenceOverFilename()
    {
        File.WriteAllBytes(Path.Combine(_folder, "Other - Wrong.mp3"), []);

        MusicMetadata metadata = new()
        {
            Artist = "Evanescence",
            Title = "My Immortal",
            Album = "Fallen",
            TrackNumber = "4/11",
            LengthMilliseconds = 268000
        };

        DiscogsTrackPreparationService service = new(
            _ => metadata,
            _ => throw new AssertionException("Duration fallback was called"));

        Track track = service.Scan(_folder, false).Single();

        Assert.Multiple(() =>
        {
            Assert.That(track.Artist, Is.EqualTo("Evanescence"));
            Assert.That(track.Title, Is.EqualTo("My Immortal"));
            Assert.That(track.TrackNumber, Is.EqualTo(4));
            Assert.That(track.DurationSeconds, Is.EqualTo(268));
            Assert.That(track.MissingTitle, Is.False);
        });
    }

    [Test]
    public void Scan_MissingTitle_PreservesTrackForPositionMatching()
    {
        File.WriteAllBytes(Path.Combine(_folder, "04.mp3"), []);

        MusicMetadata metadata = new()
        {
            Album = "Westworld Season 1",
            AlbumArtist = "Ramin Djawadi"
        };

        DiscogsTrackPreparationService service = new(
            _ => metadata,
            _ => 240);

        Track track = service.Scan(_folder, false).Single();

        Assert.Multiple(() =>
        {
            Assert.That(track.Artist, Is.EqualTo("Ramin Djawadi"));
            Assert.That(track.Title, Is.EqualTo("[Unknown track 04]"));
            Assert.That(track.TrackNumber, Is.EqualTo(4));
            Assert.That(track.MissingTitle, Is.True);
        });
    }

    [Test]
    public void Scan_MissingDuration_UsesAudioFallback()
    {
        File.WriteAllBytes(Path.Combine(_folder, "Artist - Song.mp3"), []);

        int calls = 0;

        DiscogsTrackPreparationService service = new(
            _ => new MusicMetadata(),
            _ =>
            {
                calls++;
                return 193;
            });

        Track track = service.Scan(_folder, false).Single();

        Assert.Multiple(() =>
        {
            Assert.That(track.DurationSeconds, Is.EqualTo(193));
            Assert.That(calls, Is.EqualTo(1));
        });
    }

    [Test]
    public void Scan_MissingMetadata_UsesFolderStructure()
    {
        string folder = Path.Combine(_folder, "Nightwish", "Angels Fall First");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "04 - The Carpenter.mp3"), []);

        DiscogsTrackPreparationService service = new(
            _ => new MusicMetadata(),
            _ => 250);

        Track track = service.Scan(_folder, true).Single();

        Assert.Multiple(() =>
        {
            Assert.That(track.Artist, Is.EqualTo("Nightwish"));
            Assert.That(track.AlbumArtist, Is.EqualTo("Nightwish"));
            Assert.That(track.AlbumHint, Is.EqualTo("Angels Fall First"));
            Assert.That(track.Title, Is.EqualTo("The Carpenter"));
            Assert.That(track.TrackNumber, Is.EqualTo(4));
        });
    }

    [Test]
    public void Scan_ExistingMetadata_TakesPrecedenceOverFolderStructure()
    {
        string folder = Path.Combine(_folder, "Unknown Artist", "Unknown Album");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "01.mp3"), []);

        MusicMetadata metadata = new()
        {
            Artist = "Nightwish",
            AlbumArtist = "Nightwish",
            Album = "Once",
            Title = "Nemo",
            TrackNumber = "1"
        };

        DiscogsTrackPreparationService service = new(
            _ => metadata,
            _ => 240);

        Track track = service.Scan(_folder, true).Single();

        Assert.Multiple(() =>
        {
            Assert.That(track.Artist, Is.EqualTo("Nightwish"));
            Assert.That(track.AlbumArtist, Is.EqualTo("Nightwish"));
            Assert.That(track.AlbumHint, Is.EqualTo("Once"));
            Assert.That(track.Title, Is.EqualTo("Nemo"));
            Assert.That(track.MissingTitle, Is.False);
        });
    }

    [Test]
    public void Scan_FileInRoot_DoesNotInferArtistFromParentDirectory()
    {
        File.WriteAllBytes(Path.Combine(_folder, "04.mp3"), []);

        DiscogsTrackPreparationService service = new(
            _ => new MusicMetadata(),
            _ => 240);

        Assert.That(service.Scan(_folder, false), Is.Empty);
    }
}
