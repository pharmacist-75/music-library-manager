using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MusicLibraryManager.Services;

internal static class Mp3FileNameService
{
    private static readonly Regex InvalidCharacters = new(@"[<>:""/\\|?*\x00-\x1F]", RegexOptions.Compiled);
    private static readonly Regex ReservedNames = new(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string Suggest(string artist, string title, string fallbackFileName)
    {
        if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title))
        {
            return fallbackFileName;
        }

        string fileName = InvalidCharacters.Replace($"{artist.Trim()} - {title.Trim()}", "_").Trim().TrimEnd('.', ' ');
        if (fileName.Length == 0 || ReservedNames.IsMatch(fileName))
        {
            return fallbackFileName;
        }

        return fileName + ".mp3";
    }

    public static string ResolveTarget(string originalPath, string proposedFileName)
    {
        if (string.IsNullOrWhiteSpace(proposedFileName) ||
            !string.Equals(Path.GetExtension(proposedFileName), ".mp3", StringComparison.OrdinalIgnoreCase) ||
            proposedFileName != Path.GetFileName(proposedFileName) ||
            proposedFileName is "." or ".." ||
            proposedFileName.EndsWith(' ') || proposedFileName.EndsWith('.') ||
            proposedFileName.Any(character => character < 32 || "<>:\"/\\|?*".Contains(character)) ||
            ReservedNames.IsMatch(proposedFileName))
        {
            throw new InvalidOperationException($"Invalid MP3 filename: {proposedFileName}");
        }

        return Path.Combine(Path.GetDirectoryName(originalPath)!, proposedFileName);
    }
}
