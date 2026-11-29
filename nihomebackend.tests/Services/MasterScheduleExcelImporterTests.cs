using ClosedXML.Excel;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

/// <summary>
/// NICON answer 11 (19/11/2026): the master schedule is imported from MS Project XML or from an
/// Excel template the system provides. Rows are typed by people, so mistakes are reported by row
/// and nothing is imported until the file is right.
/// </summary>
public sealed class MasterScheduleExcelImporterTests
{
    private static readonly Dictionary<string, string> NoTranslations = new();

    /// <summary>Fills the shipped template's schedule sheet, the way a planner would.</summary>
    private static MemoryStream Workbook(params object?[][] rows)
    {
        using var template = new MemoryStream(MasterScheduleExcelImporter.CreateTemplate(NoTranslations));
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet(1);
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] is { } value) sheet.Cell(MasterScheduleExcelImporter.FirstDataRow + r, c + 1).Value = XLCellValue.FromObject(value);
        var output = new MemoryStream();
        workbook.SaveAs(output);
        output.Position = 0;
        return output;
    }

    [Fact]
    public void Template_HasTheNineColumnsInOrder_AndAGuideSheet()
    {
        var text = new Dictionary<string, string> { ["scheduleUx.excel.column.wbs"] = "Mã WBS" };
        using var workbook = new XLWorkbook(new MemoryStream(MasterScheduleExcelImporter.CreateTemplate(text)));

        var sheet = workbook.Worksheet(1);
        Assert.Equal("Mã WBS", sheet.Cell(MasterScheduleExcelImporter.HeaderRow, 1).GetString());
        Assert.Equal(9, sheet.Row(MasterScheduleExcelImporter.HeaderRow).CellsUsed().Count());
        Assert.True(workbook.Worksheets.Count >= 2, "the guide explains each column with an example");
        // A template downloaded and uploaded untouched is an empty schedule, not example rows.
        var error = Assert.Throws<MsProjectImportException>(() =>
            MasterScheduleExcelImporter.Parse(new MemoryStream(MasterScheduleExcelImporter.CreateTemplate(text))));
        Assert.Contains("chưa có dòng", error.Message);
    }

    [Fact]
    public void Rows_BecomeATreeWithDatesMilestonesLinksAndBaseline()
    {
        using var file = Workbook(
            ["1", "Thiết kế", null, new DateTime(2026, 12, 1), new DateTime(2027, 1, 31), null, null, null, null],
            ["1.1", "Thiết kế cơ sở", null, "01/12/2026", "31/12/2026", null, null, "01/12/2026", "25/12/2026"],
            ["1.2", "Thiết kế chi tiết", "1", new DateTime(2027, 1, 2), new DateTime(2027, 1, 31), null, "1.1 FS+1", null, null],
            ["2", "Bàn giao hồ sơ thiết kế", null, new DateTime(2027, 1, 31), new DateTime(2027, 1, 31), "x", "1.2 FF; 1.1", null, null]);

        var import = MasterScheduleExcelImporter.Parse(file);

        Assert.Equal(["1", "1.1", "1.2", "2"], import.Items.Select(item => item.WbsCode));
        var design = import.Items[0];
        var basic = import.Items[1];
        var detail = import.Items[2];
        var handover = import.Items[3];
        Assert.Null(design.ParentNodeId);
        Assert.Equal(design.NodeId, basic.ParentNodeId); // from the WBS code
        Assert.Equal(design.NodeId, detail.ParentNodeId); // from the parent column
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), (basic.PlannedStart, basic.PlannedEnd));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 25)), (basic.BaselineStart, basic.BaselineEnd));
        Assert.Null(detail.BaselineStart);
        var link = Assert.Single(detail.Predecessors);
        Assert.Equal((basic.NodeId!.Value, "FS", 1), (link.PredecessorNodeId, link.Type, link.LagDays));
        Assert.True(handover.IsMilestone);
        Assert.Equal(
            [(detail.NodeId!.Value, "FF", 0), (basic.NodeId!.Value, "FS", 0)],
            handover.Predecessors.Select(item => (item.PredecessorNodeId, item.Type, item.LagDays)));
        Assert.Equal([0, 1, 2, 3], import.Items.Select(item => item.SortOrder));
        Assert.Empty(import.Warnings);
    }

    [Fact]
    public void ChildRowsAboveTheirParent_AreOrderedUnderIt()
    {
        using var file = Workbook(
            ["1.1", "Khảo sát hiện trạng", null, new DateTime(2026, 12, 1), new DateTime(2026, 12, 3), null, null, null, null],
            ["1", "Chuẩn bị", null, new DateTime(2026, 12, 1), new DateTime(2026, 12, 10), null, null, null, null]);

        var import = MasterScheduleExcelImporter.Parse(file);

        Assert.Equal(["1", "1.1"], import.Items.Select(item => item.WbsCode));
        Assert.Equal(import.Items[0].NodeId, import.Items[1].ParentNodeId);
    }

    [Fact]
    public void AParentShorterThanItsTasks_IsWidenedWithAWarning()
    {
        using var file = Workbook(
            ["1", "Thi công móng", null, new DateTime(2027, 2, 1), new DateTime(2027, 2, 10), null, null, null, null],
            ["1.1", "Đổ bê tông móng", null, new DateTime(2027, 2, 5), new DateTime(2027, 2, 20), null, null, null, null]);

        var import = MasterScheduleExcelImporter.Parse(file);

        Assert.Equal(new DateOnly(2027, 2, 20), import.Items[0].PlannedEnd);
        Assert.Contains(import.Warnings, warning => warning.Code == "parentWidened" && warning.Wbs == "1");
    }

    [Theory]
    [InlineData(null, "Móng", "01/02/2027", "05/02/2027", null, "Dòng 3", "Mã WBS")]
    [InlineData("1", "", "01/02/2027", "05/02/2027", null, "Dòng 3", "tên")]
    [InlineData("1", "Móng", "", "05/02/2027", null, "Dòng 3", "ngày bắt đầu")]
    [InlineData("1", "Móng", "05/02/2027", "01/02/2027", null, "Dòng 3", "trước ngày bắt đầu")]
    [InlineData("1", "Móng", "32/13/2027", "05/02/2027", null, "Dòng 3", "dd/mm/yyyy")]
    [InlineData("1", "Móng", "01/02/2027", "05/02/2027", "9.9 FS", "Dòng 3", "9.9")]
    [InlineData("1", "Móng", "01/02/2027", "05/02/2027", "1 XX+2", "Dòng 3", "FS")]
    public void ABadRow_IsReportedByRow_AndNothingIsImported(
        string? wbs, string title, string start, string end, string? predecessors, string row, string hint)
    {
        using var file = Workbook([wbs, title, null, start, end, null, predecessors, null, null]);

        var error = Assert.Throws<MsProjectImportException>(() => MasterScheduleExcelImporter.Parse(file));

        Assert.Contains(row, error.Message);
        Assert.Contains(hint, error.Message);
    }

    [Fact]
    public void DuplicateWbsAndUnknownParent_AreBothReported()
    {
        using var file = Workbook(
            ["1", "Móng", null, "01/02/2027", "05/02/2027", null, null, null, null],
            ["1", "Thân", "7", "06/02/2027", "20/02/2027", null, null, null, null]);

        var error = Assert.Throws<MsProjectImportException>(() => MasterScheduleExcelImporter.Parse(file));

        Assert.Contains("Dòng 4", error.Message);
        Assert.Contains("trùng", error.Message);
        Assert.Contains("7", error.Message);
    }

    [Fact]
    public void BaselineWithOnlyOneDate_IsRefused()
    {
        using var file = Workbook(["1", "Móng", null, "01/02/2027", "05/02/2027", null, null, "01/02/2027", null]);

        var error = Assert.Throws<MsProjectImportException>(() => MasterScheduleExcelImporter.Parse(file));

        Assert.Contains("baseline", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(2026)]
    [InlineData(15)]
    public void ANumberTypedIntoADateColumn_IsRefused_NotReadAsA1900Date(int typed)
    {
        using var file = Workbook(["1", "Móng", null, typed, "05/02/2027", null, null, null, null]);

        var error = Assert.Throws<MsProjectImportException>(() => MasterScheduleExcelImporter.Parse(file));

        Assert.Contains("Dòng 3", error.Message);
        Assert.Contains("dd/mm/yyyy", error.Message);
    }

    [Fact]
    public void AParentCycleFromTheWbsCode_NamesTheParentOfEachRow()
    {
        using var file = Workbook(
            ["1", "Chuẩn bị", "1.1", "01/12/2026", "10/12/2026", null, null, null, null],
            ["1.1", "Khảo sát", null, "01/12/2026", "03/12/2026", null, null, null, null]);

        var error = Assert.Throws<MsProjectImportException>(() => MasterScheduleExcelImporter.Parse(file));

        Assert.Contains("Dòng 3: WBS cha 1.1", error.Message);
        Assert.Contains("Dòng 4: WBS cha 1 ", error.Message);
    }

    [Fact]
    public void Messages_FollowTheUsersLanguage()
    {
        var english = new Dictionary<string, string>
        {
            ["scheduleUx.excel.error.failed"] = "Nothing was imported. Fix these rows and upload again:",
            ["scheduleUx.excel.error.row"] = "Row {row}: {message}",
            ["scheduleUx.excel.error.missingStart"] = "the start date is missing.",
        };
        using var file = Workbook(["1", "Footings", null, null, "05/02/2027", null, null, null, null]);

        var error = Assert.Throws<MsProjectImportException>(() => MasterScheduleExcelImporter.Parse(file, english));

        Assert.Equal("Nothing was imported. Fix these rows and upload again: Row 3: the start date is missing.", error.Message);
    }

    [Fact]
    public void AFileThatIsNotExcel_IsRefusedWithWhatToDo()
    {
        var error = Assert.Throws<MsProjectImportException>(() =>
            MasterScheduleExcelImporter.Parse(new MemoryStream("not a workbook"u8.ToArray())));

        Assert.Contains(".xlsx", error.Message);
    }
}
