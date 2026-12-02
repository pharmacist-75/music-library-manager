using System.Text;
using System.Text.RegularExpressions;

namespace MusicLibraryManager.Core.Services;

internal static class MusicTextNormalizer
{
    internal static string Normalize(string? value)
    {
        string normalized = (value ?? "")
            .Normalize(NormalizationForm.FormKC)
            .Replace('’', '\'')
            .Replace('‘', '\'')
            .Replace('´', '\'')
            .Replace('ʼ', '\'')
            .Replace('`', '\'')
            .Replace('–', '-')
            .Replace('—', '-')
            .Replace("&", "and", StringComparison.Ordinal)
            .ToUpperInvariant();

        return Regex.Replace(normalized, @"[^\p{L}\p{N}]", "");
    }
}
