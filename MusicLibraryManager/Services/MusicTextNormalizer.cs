using System.Text;

namespace MusicLibraryManager.Services;

internal class MusicTextNormalizer
{
    internal static string NormalizeTitle(string? value)
    {
        return Normalize(value);
    }

    internal static string NormalizeArtist(string? value)
    {
        return Normalize(value).Replace("'", "");
    }

    private static string Normalize(string? value)
    {
        return (value ?? "")
            .Normalize(NormalizationForm.FormKC)
            .Replace('’', '\'')
            .Replace('‘', '\'')
            .Replace('´', '\'')
            .Replace('ʼ', '\'')
            .Replace('`', '\'')
            .Replace('–', '-')
            .Replace('—', '-')
            .Replace("&", "and")
            .Trim()
            .ToUpperInvariant();
    }
}
