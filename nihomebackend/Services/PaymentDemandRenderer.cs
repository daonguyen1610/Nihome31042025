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
        if (!Token().IsMatch(joined)) return;

        var lines = Token()
            .Replace(joined, match => values.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value)
            .Split('\n');
        texts[0].Text = lines[0];
        texts[0].Space = SpaceProcessingModeValues.Preserve;
        foreach (var rest in texts.Skip(1)) rest.Text = string.Empty;

        OpenXmlElement last = texts[0];
        foreach (var line in lines.Skip(1))
        {
            var lineBreak = last.InsertAfterSelf(new Break());
            last = lineBreak.InsertAfterSelf(new Text(line) { Space = SpaceProcessingModeValues.Preserve });
        }
    }
}
