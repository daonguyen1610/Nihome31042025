using OpenPdf.Fonts;
using Microsoft.Extensions.Logging;

namespace NihomeBackend.Services;

internal static class SimplePdfWriter
{
    private const int LinesPerPage = 48;
    private const double LeftMargin = 50;
    private const int UsableWidth = 495;
    private const int LatinCharacterWidth = 6;
    private const int CjkCharacterWidth = 10;

    public static byte[] Create(
        IEnumerable<string> sourceLines,
        string languageCode,
        ILogger? logger = null,
        string? footer = null)
    {
        var lines = (footer is null
            ? sourceLines
            : sourceLines.SelectMany(line => line.ReplaceLineEndings("\n").Split('\n'))
                .SelectMany(WrapLine)).ToList();
        if (lines.Count == 0) lines.Add(string.Empty);
        var normalizedLanguage = languageCode?.Trim().ToLowerInvariant() ?? string.Empty;
        var supportedLanguage = normalizedLanguage is "vi" or "en" or "ja" or "zh";
        if (!supportedLanguage)
        {
            logger?.LogWarning(
                "Unsupported PDF language code {LanguageCode}; using the default font.",
                languageCode);
            normalizedLanguage = "en";
        }

        var cjkLanguage = normalizedLanguage;
        if (footer is not null && (normalizedLanguage is "vi" or "en") &&
            (footer.Any(IsCjk) || lines.Any(line => line.Any(IsCjk))))
        {
            cjkLanguage = "zh";
        }
        var fontSource = ResolveFont(cjkLanguage, logger);

        using var stream = new MemoryStream();
        using var document = OpenPdf.Document.PdfDocument.Create(stream);
        var pageCount = (lines.Count - 1) / LinesPerPage + 1;
        var pageNumber = 0;
        foreach (var pageLines in lines.Chunk(LinesPerPage))
        {
            pageNumber++;
            var page = document.AddPage(595, 842);
            var cjkFont = page.AddTrueTypeFont(TrueTypeFont.Load(fontSource.Path, fontSource.CollectionIndex));
            var latinSource = ResolveFont("en", logger);
            var latinFont = page.AddTrueTypeFont(TrueTypeFont.Load(latinSource.Path, latinSource.CollectionIndex));
            var y = 790d;
            foreach (var line in pageLines)
            {
                DrawLine(line, y);
                y -= 15;
            }
            if (footer is not null)
            {
                DrawLine($"{footer} · Trang {pageNumber}/{pageCount}", 40);
            }

            void DrawLine(string line, double baseline)
            {
                if (line.Length == 0) return;

                var start = 0;
                var useCjk = IsCjk(line[0]);
                var x = LeftMargin;
                for (var index = 1; index <= line.Length; index++)
                {
                    if (index < line.Length && IsCjk(line[index]) == useCjk) continue;

                    var run = line[start..index];
                    page.DrawText(useCjk ? cjkFont : latinFont, 10, x, baseline, run);
                    x += footer is null
                        ? run.Length * (useCjk ? CjkCharacterWidth : 5.5)
                        : run.Sum(CharacterWidth);
                    if (index == line.Length) break;

                    start = index;
                    useCjk = IsCjk(line[index]);
                }
            }
        }
        document.Save();
        return stream.ToArray();
    }

    // Estimates for a 10 point font, on the wide side so a line wraps early rather than clips.
    private static double CharacterWidth(char character) =>
        IsCjk(character) || character is 'W' or 'M' or 'm' or '@' ? CjkCharacterWidth
        : char.IsUpper(character) ? 7.5
        : LatinCharacterWidth;

    private static IEnumerable<string> WrapLine(string line)
    {
        if (line.Length == 0)
        {
            yield return line;
            yield break;
        }

        var start = 0;
        while (start < line.Length)
        {
            var width = 0d;
            var lastSpace = -1;
            var end = start;
            for (; end < line.Length; end++)
            {
                if (line[end] == ' ') lastSpace = end;
                width += CharacterWidth(line[end]);
                if (width > UsableWidth) break;
            }

            if (end < line.Length)
            {
                if (lastSpace > start) end = lastSpace;
                else if (char.IsSurrogatePair(line, end - 1)) end--;
            }

            yield return line[start..end];
            start = end;
            while (start < line.Length && line[start] == ' ') start++;
        }
    }

    private static bool IsCjk(char character) =>
        character is >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF';

    private static FontSource ResolveFont(string languageCode, ILogger? logger)
    {
        var configured = ResolveConfiguredFont(languageCode);
        if (configured is not null) return configured;

        if (OperatingSystem.IsLinux())
        {
            return languageCode switch
            {
                "ja" => FirstAvailableFont(
                    new("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc", 0),
                    new("/usr/share/fonts/opentype/noto/NotoSansCJKjp-Regular.otf", 0)),
                "zh" => FirstAvailableFont(
                    new("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc", 2),
                    new("/usr/share/fonts/opentype/noto/NotoSansCJKsc-Regular.otf", 0)),
                _ => FirstAvailableFont(
                    new("/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf", 0),
                    new("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 0)),
            };
        }

        if (OperatingSystem.IsWindows())
        {
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            return languageCode switch
            {
                "ja" => FirstAvailableFont(
                    new(Path.Combine(fonts, "meiryo.ttc"), 0),
                    new(Path.Combine(fonts, "msgothic.ttc"), 0),
                    new(Path.Combine(fonts, "YuGothM.ttc"), 0),
                    DefaultWindowsFont(fonts, logger)),
                "zh" => FirstAvailableFont(
                    new(Path.Combine(fonts, "msyh.ttc"), 0),
                    DefaultWindowsFont(fonts, logger)),
                _ => DefaultWindowsFont(fonts, logger),
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            return languageCode switch
            {
                "ja" or "zh" => FirstAvailableFont(
                    new("/System/Library/Fonts/Supplemental/Arial Unicode.ttf", 0),
                    new("/Library/Fonts/Arial Unicode.ttf", 0)),
                _ => FirstAvailableFont(
                    new("/System/Library/Fonts/Supplemental/Arial.ttf", 0),
                    new("/System/Library/Fonts/Supplemental/Arial Unicode.ttf", 0)),
            };
        }

        throw new InvalidOperationException(
            "PDF export requires a configured TrueType font on this operating system.");
    }

    private static FontSource DefaultWindowsFont(string fonts, ILogger? logger)
    {
        var defaultFont = new FontSource(Path.Combine(fonts, "arial.ttf"), 0);
        if (!File.Exists(defaultFont.Path))
        {
            logger?.LogWarning(
                "The default PDF font was not found at {FontPath}; PDF export may fail.",
                defaultFont.Path);
        }

        return defaultFont;
    }

    private static FontSource? ResolveConfiguredFont(string languageCode)
    {
        var suffix = languageCode switch
        {
            "ja" => "JA",
            "zh" => "ZH",
            _ => "LATIN",
        };
        var pathVariable = $"NIHOME_PDF_FONT_{suffix}_PATH";
        var path = Environment.GetEnvironmentVariable(pathVariable);
        if (string.IsNullOrWhiteSpace(path)) return null;

        var indexVariable = $"NIHOME_PDF_FONT_{suffix}_INDEX";
        var rawIndex = Environment.GetEnvironmentVariable(indexVariable);
        var collectionIndex = 0;
        if (!string.IsNullOrWhiteSpace(rawIndex) &&
            (!int.TryParse(rawIndex, out collectionIndex) || collectionIndex < 0))
        {
            throw new InvalidOperationException($"{indexVariable} must be a non-negative integer.");
        }

        return RequiredFont(path, collectionIndex);
    }

    private static FontSource FirstAvailableFont(params FontSource[] candidates)
    {
        var font = candidates.FirstOrDefault(candidate => File.Exists(candidate.Path));
        if (font is not null) return font;

        throw new InvalidOperationException(
            $"No supported PDF font is installed. Checked: {string.Join(", ", candidates.Select(candidate => candidate.Path))}.");
    }

    private static FontSource RequiredFont(string path, int collectionIndex)
    {
        if (File.Exists(path)) return new FontSource(path, collectionIndex);
        throw new InvalidOperationException(
            $"The required PDF font is not installed: {Path.GetFileName(path)}.");
    }

    private sealed record FontSource(string Path, int CollectionIndex);
}
