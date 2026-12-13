using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace NihomeBackend.Services;

/// <summary>Fills {{token}} placeholders of a Word template. Unknown tokens stay as typed.</summary>
public static partial class PaymentDemandRenderer
{
    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Token();

    public static byte[] Render(byte[] template, IReadOnlyDictionary<string, string> values)
    {
        using var stream = new MemoryStream();
        stream.Write(template);
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var main = document.MainDocumentPart!;
            var roots = new OpenXmlElement?[] { main.Document }
                .Concat(main.HeaderParts.Select(part => (OpenXmlElement?)part.Header))
                .Concat(main.FooterParts.Select(part => (OpenXmlElement?)part.Footer));
            foreach (var paragraph in roots.OfType<OpenXmlElement>().SelectMany(root => root.Descendants<Paragraph>()))
                Fill(paragraph, values);
        }

        return stream.ToArray();
    }

    /// <summary>A Word document without macros.</summary>
    public static bool IsUsableTemplate(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content);
            using var document = WordprocessingDocument.Open(stream, false);
            return document.DocumentType == WordprocessingDocumentType.Document &&
                document.MainDocumentPart is { Document.Body: not null, VbaProjectPart: null };
        }
        catch (Exception error) when (error is OpenXmlPackageException or InvalidDataException or FileFormatException)
        {
            return false;
        }
    }

    private static void Fill(Paragraph paragraph, IReadOnlyDictionary<string, string> values)
    {
        // Word splits typed text into runs at will, so a token is only whole across the paragraph.
        var texts = paragraph.Descendants<Text>().ToList();
        var joined = string.Concat(texts.Select(text => text.Text));
        var starts = new int[texts.Count];
        var lengths = texts.Select(text => text.Text.Length).ToArray();
        for (var i = 1; i < texts.Count; i++) starts[i] = starts[i - 1] + lengths[i - 1];

        // Only the token itself changes, so runs, tabs and formatting around it stay as typed.
        // Last match first keeps the offsets of the earlier ones true.
        foreach (var match in Token().Matches(joined).Reverse())
        {
            if (!values.TryGetValue(match.Groups[1].Value, out var value)) continue;
            var end = match.Index + match.Length;
            for (var i = texts.Count - 1; i >= 0; i--)
            {
                if (starts[i] >= end || starts[i] + lengths[i] <= match.Index) continue;
                var from = Math.Max(match.Index - starts[i], 0);
                var to = Math.Min(end - starts[i], lengths[i]);
                var insert = match.Index >= starts[i] ? value : string.Empty;
                texts[i].Text = texts[i].Text[..from] + insert + texts[i].Text[to..];
                texts[i].Space = SpaceProcessingModeValues.Preserve;
            }
        }

        foreach (var text in texts.Where(text => text.Text.Contains('\n')))
        {
            var lines = text.Text.Split('\n');
            text.Text = lines[0];
            OpenXmlElement last = text;
            foreach (var line in lines.Skip(1))
            {
                var lineBreak = last.InsertAfterSelf(new Break());
                last = lineBreak.InsertAfterSelf(new Text(line) { Space = SpaceProcessingModeValues.Preserve });
            }
        }
    }
}
