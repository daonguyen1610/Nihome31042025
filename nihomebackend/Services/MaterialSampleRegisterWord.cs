using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using Pic = DocumentFormat.OpenXml.Drawing.Pictures;
using Wp = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace NihomeBackend.Services;

/// <summary>Forms TC-M05 and TC-M06 as Word files for signing: A4, the table header repeated on every page.</summary>
public static class MaterialSampleRegisterWord
{
    // Twentieths of a point: A4 landscape with half-inch margins.
    private const int LongSide = 16838, ShortSide = 11906, Margin = 720;
    private const string BodySize = "18", TitleSize = "28"; // half-points

    public static byte[] Render(MaterialSampleRegisterForm form)
    {
        using var stream = new MemoryStream();
        var pageWidth = form.Portrait ? ShortSide : LongSide;
        var textWidth = pageWidth - 2 * Margin;
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            // Field results such as the page number take the default size, not the size of their run.
            main.AddNewPart<StyleDefinitionsPart>().Styles = new Styles(new DocDefaults(
                new RunPropertiesDefault(new RunPropertiesBaseStyle(new FontSize { Val = BodySize }))));
            var header = main.AddNewPart<HeaderPart>();
            header.Header = new Header(HeaderLine(header, form.FormCode, textWidth));
            var footer = main.AddNewPart<FooterPart>();
            footer.Footer = new Footer(FooterLine(form, textWidth));

            var body = new Body(Line(form.Title, JustificationValues.Center, bold: true, TitleSize));
            foreach (var line in form.Lines) body.Append(Line(line));
            body.Append(Table(form, textWidth));
            foreach (var note in form.ClosingNotes) body.Append(Line(note));
            body.Append(new SectionProperties(
                new HeaderReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(header) },
                new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) },
                new PageSize
                {
                    Width = (uint)pageWidth,
                    Height = form.Portrait ? (uint)LongSide : ShortSide,
                    Orient = form.Portrait ? PageOrientationValues.Portrait : PageOrientationValues.Landscape,
                },
                new PageMargin { Top = Margin, Bottom = Margin, Left = Margin, Right = Margin, Header = 360, Footer = 360, Gutter = 0 }));
            main.Document = new Document(body);
        }

        return stream.ToArray();
    }

    private static Table Table(MaterialSampleRegisterForm form, int textWidth)
    {
        var total = form.Columns.Sum(column => column.Width);
        var widths = form.Columns.Select(column => (int)(column.Width / total * textWidth)).ToArray();
        var table = new Table(
            new TableProperties(
                new TableWidth { Width = widths.Sum().ToString(CultureInfo.InvariantCulture), Type = TableWidthUnitValues.Dxa },
                new TableBorders(
                    new TopBorder { Val = BorderValues.Single, Size = 4 },
                    new LeftBorder { Val = BorderValues.Single, Size = 4 },
                    new BottomBorder { Val = BorderValues.Single, Size = 4 },
                    new RightBorder { Val = BorderValues.Single, Size = 4 },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 },
                    new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 }),
                new TableLayout { Type = TableLayoutValues.Fixed },
                new TableCellMarginDefault(
                    new TableCellLeftMargin { Width = 80, Type = TableWidthValues.Dxa },
                    new TableCellRightMargin { Width = 80, Type = TableWidthValues.Dxa })),
            new TableGrid(widths.Select(width => new GridColumn { Width = width.ToString(CultureInfo.InvariantCulture) })));

        var groups = new List<TableCell>();
        var first = 0;
        foreach (var (span, title) in form.Groups)
        {
            groups.Add(Cell(title, widths.Skip(first).Take(span).Sum(), header: true, span));
            first += span;
        }
        groups.AddRange(widths.Skip(first).Select(width => Cell("", width, header: true)));

        if (form.Groups.Length > 0) table.Append(Row(groups, header: true));
        table.Append(Row(form.Columns.Select((column, i) => Cell(column.Header, widths[i], header: true)), header: true));
        foreach (var row in form.Rows)
            table.Append(Row(row.Select((value, i) => Cell(Format(value), widths[i])), header: false));
        return table;
    }

    private static string Format(object? value) => value switch
    {
        DateTime date => date.ToString(MaterialSampleRegisterExportService.DateFormat, CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private static TableRow Row(IEnumerable<TableCell> cells, bool header)
    {
        var properties = new TableRowProperties(new CantSplit());
        if (header) properties.Append(new TableHeader());
        var row = new TableRow(properties);
        row.Append(cells);
        return row;
    }

    private static TableCell Cell(string text, int width, bool header = false, int span = 1)
    {
        var properties = new TableCellProperties(
            new TableCellWidth { Width = width.ToString(CultureInfo.InvariantCulture), Type = TableWidthUnitValues.Dxa });
        if (span > 1) properties.Append(new GridSpan { Val = span });
        if (header) properties.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = "D9D9D9" });
        return new TableCell(properties, Line(text, header ? JustificationValues.Center : JustificationValues.Left, header));
    }

    private static Paragraph Line(string text, JustificationValues? align = null, bool bold = false, string size = BodySize) => new(
        new ParagraphProperties(new Justification { Val = align ?? JustificationValues.Left }),
        TextRun(text, bold, size));

    private static Run TextRun(string text, bool bold = false, string size = BodySize)
    {
        var properties = new RunProperties();
        if (bold) properties.Append(new Bold());
        properties.Append(new FontSize { Val = size });
        var run = new Run(properties);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) run.Append(new Break());
            run.Append(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
        }

        return run;
    }

    /// <summary>HD 01: the unit's logo top left, the form code top right in bold Times New Roman 11.</summary>
    private static Paragraph HeaderLine(HeaderPart header, string formCode, int textWidth)
    {
        var image = header.AddImagePart(ImagePartType.Png);
        using (var logo = new MemoryStream(MaterialSampleRegisterExportService.Logo())) image.FeedData(logo);
        var code = new Run(
            new RunProperties(
                new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman" },
                new Bold(),
                new FontSize { Val = "22" }),
            new Text(formCode));
        return new Paragraph(
            new ParagraphProperties(new Tabs(new TabStop { Val = TabStopValues.Right, Position = textWidth })),
            new Run(Picture(header.GetIdOfPart(image))),
            new Run(new TabChar()),
            code);
    }

    private static Drawing Picture(string relationshipId)
    {
        // The 160 x 65 pixel logo at three quarters, in English Metric Units.
        const long width = 1143000, height = 464344;
        return new Drawing(new Wp.Inline(
            new Wp.Extent { Cx = width, Cy = height },
            new Wp.DocProperties { Id = 1, Name = "NICON" },
            new A.Graphic(new A.GraphicData(
                new Pic.Picture(
                    new Pic.NonVisualPictureProperties(
                        new Pic.NonVisualDrawingProperties { Id = 1, Name = "nicon-logo.png" },
                        new Pic.NonVisualPictureDrawingProperties()),
                    new Pic.BlipFill(
                        new A.Blip { Embed = relationshipId },
                        new A.Stretch(new A.FillRectangle())),
                    new Pic.ShapeProperties(
                        new A.Transform2D(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = width, Cy = height }),
                        new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
            { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" })));
    }

    /// <summary>Project code on the left, page x / y in the middle, form code and name on the right.</summary>
    private static Paragraph FooterLine(MaterialSampleRegisterForm form, int textWidth) => new(
        new ParagraphProperties(new Tabs(
            new TabStop { Val = TabStopValues.Center, Position = textWidth / 2 },
            new TabStop { Val = TabStopValues.Right, Position = textWidth })),
        TextRun(form.ProjectCode),
        new Run(new TabChar()),
        new SimpleField(TextRun("1")) { Instruction = "PAGE" },
        TextRun(" / "),
        new SimpleField(TextRun("1")) { Instruction = "NUMPAGES" },
        new Run(new TabChar()),
        TextRun(form.FooterTitle));
}
