
using MusicLibraryManager.Core.Models.Discogs;
using MusicLibraryManager.Core.Services;
using MusicLibraryManager.Models;
using NAudio.Wave;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace MusicLibraryManager.Services;

#nullable enable
internal sealed class DiscogsTrackPreparationService
{
    private readonly Func<string, (string Artist, string Title)> _parseFilename;
    private readonly Func<string, MusicMetadata> _loadMetadata;
    private readonly Func<string, int> _readDurationSeconds;

    public DiscogsTrackPreparationService(Func<string, MusicMetadata>? loadMetadata = null, Func<string, int>? readDurationSeconds = null)
    {
        _loadMetadata = loadMetadata ?? MusicMetadataService.LoadMetadata;
        _readDurationSeconds = readDurationSeconds ?? ReadDurationSeconds;
    }

    public IReadOnlyList<Track> Scan(string folder, bool includeSubfolders)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        List<Track> tracks = [];

        foreach (string filePath in EnumerateMusicFiles(folder, includeSubfolders))
        {
            MusicMetadata metadata = _loadMetadata(filePath);
            string filename = Path.GetFileNameWithoutExtension(filePath);

            (string fileArtist, string fileTitle) = MusicTitleParser.ParseFilename(filename);
            (string folderArtist, string folderAlbum) = GetFolderMetadata(filePath, folder);

            string artist = metadata.Artist?.Trim() ?? "";
            string title = metadata.Title?.Trim() ?? "";
            string album = metadata.Album?.Trim() ?? "";
            string albumArtist = metadata.AlbumArtist?.Trim() ?? "";

            if (artist.Length == 0)
            {
                artist = !string.IsNullOrWhiteSpace(fileArtist)
                    ? fileArtist.Trim()
                    : !string.IsNullOrWhiteSpace(albumArtist)
                        ? albumArtist
                        : folderArtist;
            }

            if (title.Length == 0)
            {
                title = fileTitle.Trim();
            }

            if (album.Length == 0)
            {
                album = folderAlbum;
            }

            if (albumArtist.Length == 0)
            {
                albumArtist = folderArtist;
            }

            int trackNumber = ParseNumber(metadata.TrackNumber);
            int discNumber = ParseNumber(metadata.DiscNumber);

            if (trackNumber == 0)
            {
                (int fileDisc, int fileTrack) = ParseFilenamePosition(filename);
                trackNumber = fileTrack;

                if (discNumber == 0)
                {
                    discNumber = fileDisc;
                }
            }

            bool missingTitle = title.Length == 0 || Regex.IsMatch(title, @"^\d{1,3}$");

            if (missingTitle && album.Length > 0 && trackNumber > 0)
            {
                title = $"[Unknown track {trackNumber:00}]";
            }
            else if (missingTitle)
            {
                continue;
            }

            if (artist.Length == 0)
            {
                continue;
            }

            int durationSeconds = metadata.LengthMilliseconds is > 0
                ? (int)Math.Round(metadata.LengthMilliseconds.Value / 1000.0)
                : _readDurationSeconds(filePath);

            tracks.Add(new Track(artist, title, album, albumArtist, trackNumber, discNumber, durationSeconds, filePath, missingTitle));
        }

        return tracks;
    }

    private static IEnumerable<string> EnumerateMusicFiles(string folder, bool recursive)
    {
        if (Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)).Equals("Ignore", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*.mp3"))
        {
            yield return file;
        }

        if (!recursive)
        {
            yield break;
        }

        foreach (string directory in Directory.EnumerateDirectories(folder))
        {
            foreach (string file in EnumerateMusicFiles(directory, true))
            {
                yield return file;
            }
        }
    }

    private static int ParseNumber(string? value)
    {
        Match match = Regex.Match(value ?? "", @"^\s*(\d+)");

        return match.Success && int.TryParse(match.Groups[1].Value, out int number)
            ? number : 0;
    }

    private static (int Disc, int Track) ParseFilenamePosition(string filename)
    {
        Match match = Regex.Match(filename, @"^\s*(?<disc>\d{1,2})[-_.](?<track>\d{1,3})(?:\D|$)");

        if (match.Success)
        {
            return (int.Parse(match.Groups["disc"].Value), int.Parse(match.Groups["track"].Value));
        }

        match = Regex.Match(filename, @"^\s*(?<track>\d{1,3})(?:\s*[-_. ]\s*|$)");

        return match.Success ? (0, int.Parse(match.Groups["track"].Value)) : (0, 0);
    }

    private static int ReadDurationSeconds(string filePath)
    {
        using Mp3FileReader reader = new(filePath);
        return (int)Math.Round(reader.TotalTime.TotalSeconds);
    }

    private static (string Artist, string Album) GetFolderMetadata(string filePath, string rootFolder)
    {
        string? directory = Path.GetDirectoryName(filePath);
        if (directory is null)
        {
            return ("", "");
        }

        string relativePath = Path.GetRelativePath(rootFolder, directory);
        string[] folders = relativePath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);

        return folders.Length >= 2
            ? (folders[0], folders[1])
            : ("", "");
    }
}
