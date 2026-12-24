using Microsoft.Extensions.Logging;

namespace NihomeBackend.Services;

public sealed record LockedRecordPdfField(string Label, string? Value);

public sealed record LockedRecordPdfDocument(
    string Title,
    IReadOnlyList<LockedRecordPdfField> Fields,
    IReadOnlyList<string> Rows,
    IReadOnlyList<string> Attachments);

public static class LockedRecordPdfRenderer
{
    public static byte[] Render(LockedRecordPdfDocument document, string footer, ILogger? logger = null)
    {
        var lines = new List<string> { document.Title, string.Empty };
        foreach (var field in document.Fields)
        {
            if (!string.IsNullOrWhiteSpace(field.Value))
            {
                lines.Add($"{field.Label}: {field.Value}");
            }
        }

        if (document.Rows.Count > 0)
        {
            lines.Add("Chi tiết");
            lines.AddRange(document.Rows);
        }

        if (document.Attachments.Count > 0)
        {
            lines.Add("Tệp đính kèm");
            lines.AddRange(document.Attachments);
        }

        return SimplePdfWriter.Create(lines, "vi", logger, footer);
    }
}
