using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Word = DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Controllers;

/// <summary>NICON PH-06 / TC-M06 through the API, with the default role grants and each step run by its own actor.</summary>
public sealed class MaterialSamplesControllerTests(NihomeWebApplicationFactory factory) : IntegrationTestBase(factory)
{
    private static readonly string Today = Day(0);

    [Fact]
    public async Task SiteCommander_SubmitsFails_ThenSubmitsAgainAndPasses_OnOneSlip()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);

        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostJsonAsync(path, new
        {
            lines = new[] { Line("Steel", "G01", fixture.SteelLineId), Line("Tile", "G02", fixture.SteelLineId) },
        }, HttpStatusCode.Created));
        var id = created.GetProperty("id").GetInt32();
        created.GetProperty("code").GetString().Should().Be("MV-01");
        created.GetProperty("status").GetString().Should().Be("Draft");
        created.GetProperty("summary").GetString().Should().Be("Steel (+1)");
        created.GetProperty("lineCount").GetInt32().Should().Be(2);
        Lines(created)[0].GetProperty("boqLines").GetArrayLength().Should().Be(1);

        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(created),
            [("submittedDate", Today), ("recipient", "Consultant"), ("needByDate", Day(7))], Files(3)));
        submitted.GetProperty("status").GetString().Should().Be("Submitted");
        submitted.GetProperty("rounds")[0].GetProperty("files").GetArrayLength().Should().Be(3);

        // The QA/QC engineer records the answer of the consultant.
        await LoginAsync("SITE_QAQC");
        var failed = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (1, "Failed", "Replace"), (0, "Passed", "")), [], Pdf("xac-nhan-r1.pdf")));
        failed.GetProperty("status").GetString().Should().Be("Failed");

        var summary = (await ReadJsonAsync(await Client.GetAsync(path)))[0];
        summary.GetProperty("lineCount").GetInt32().Should().Be(2);
        summary.GetProperty("passedCount").GetInt32().Should().Be(1);
        summary.TryGetProperty("lines", out _).Should().BeFalse();
        summary.TryGetProperty("rounds", out _).Should().BeFalse();

        var edited = await ReadJsonAsync(await PatchJsonAsync($"{path}/{id}", new
        {
            rowVersion = Version(failed),
            lines = new[]
            {
                Line("Steel", "G01", id: LineId(failed, 0)),
                Line("Stone", "G03", id: LineId(failed, 1)),
            },
        }, HttpStatusCode.OK));
        LineId(edited, 1).Should().Be(LineId(created, 1));
        Lines(edited)[0].GetProperty("passed").GetBoolean().Should().BeTrue();
        Lines(edited)[1].GetProperty("passed").GetBoolean().Should().BeFalse();
        await ExpectErrorAsync(await PatchJsonAsync($"{path}/{id}", new
        {
            rowVersion = Version(edited),
            lines = new[] { Line("Iron", "G01", id: LineId(edited, 0)), Line("Stone", "G03", id: LineId(edited, 1)) },
        }, HttpStatusCode.BadRequest), MaterialSampleCodes.LineLocked, "lines[0]");
        Lines(edited)[1].GetProperty("boqLines").GetArrayLength().Should().Be(1);
        await CheckExportsAsync(path, "G01 – Steel", "G02 – Tile");

        await LoginAsync("SITE_COMMANDER");
        var again = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(edited),
            [("submittedDate", Today), ("recipient", "Consultant"), ("needByDate", Day(5))], Files(2)));
        await LoginAsync("SITE_QAQC");
        var passed = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/result", Version(again),
            Answers(again, (0, "Passed", "")), [], Pdf("xac-nhan-r2.pdf")));

        passed.GetProperty("status").GetString().Should().Be("Passed");
        var rounds = passed.GetProperty("rounds");
        rounds.GetArrayLength().Should().Be(2);
        rounds[0].GetProperty("result").GetString().Should().Be("Failed");
        rounds[0].GetProperty("files").GetArrayLength().Should().Be(3);
        rounds[1].GetProperty("result").GetString().Should().Be("Passed");
        rounds[1].GetProperty("confirmation").GetProperty("fileName").GetString().Should().Be("xac-nhan-r2.pdf");

        Lines(rounds[0])[1].GetProperty("resultComment").GetString().Should().Be("Replace");
        Lines(rounds[0])[0].GetProperty("result").GetString().Should().Be("Passed");
        string[] history = ["G01 – Steel", "G02 – Tile", "G03 – Stone"];
        await CheckExportsAsync(path, history);
        var register = await ReadJsonAsync(await Client.GetAsync(
            $"/api/construction/registers/materialSamples?projectId={fixture.ProjectId}&status=Passed"));
        register.GetProperty("items")[0].GetProperty("materialSample").GetProperty("resultDate").GetString()
            .Should().Be(Today);

        // Everyone who may view opens the files of any round through the project check.
        var round = rounds[0].GetProperty("id").GetInt32();
        var file = rounds[0].GetProperty("files")[0].GetProperty("id").GetInt32();
        await LoginAsync("PM");
        using var download = await Client.GetAsync($"{path}/{id}/rounds/{round}/files/{file}");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync()).Should().NotBeEmpty();
        using var confirmation = await Client.GetAsync($"{path}/{id}/rounds/{round}/confirmation");
        confirmation.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.GetAsync($"{path}/{id}/rounds/{round + 999}/files/{file}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"{path}/{id}/rounds/{round}/files/{file + 999}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Every submitted file and both confirmations are Project documents, for those who may view slips only.
        var documentsUrl = $"/api/operational-projects/{fixture.ProjectId}/documents";
        await LoginAsync("SITE_COMMANDER");
        var filed = (await ReadJsonAsync(await Client.GetAsync(documentsUrl))).EnumerateArray()
            .Where(x => x.GetProperty("sourceSlot").GetString() == LockedRecordPdfs.Slot)
            .Select(x => x.GetProperty("originalFileName").GetString()).ToList();
        filed.Should().HaveCount(7);
        filed.Should().ContainSingle(x => x!.EndsWith("_PH-06_MV-01_L2_XacNhan_xac-nhan-r2.pdf"));
        await LoginAsync("WAREHOUSE");
        (await ReadJsonAsync(await Client.GetAsync(documentsUrl))).EnumerateArray()
            .Should().NotContain(x => x.GetProperty("sourceSlot").GetString() == LockedRecordPdfs.Slot);
        (await Client.GetAsync($"{path}/{id}/slip?roundId={round}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await LoginAsync("PM");
        using var slip = await Client.GetAsync($"{path}/{id}/slip?roundId={round}");
        slip.StatusCode.Should().Be(HttpStatusCode.OK);
        slip.Content.Headers.ContentDisposition!.FileName.Should().Contain("TC-M06_");
        using var word = WordprocessingDocument.Open(new MemoryStream(await slip.Content.ReadAsByteArrayAsync()), false);
        word.MainDocumentPart!.Document.InnerText.Should().Contain("/TC-M06/MV-01 (lần 1)").And.Contain("Tile");
        await ExpectErrorAsync(await Client.GetAsync($"{path}/{id}/slip"), MaterialSampleCodes.StatusInvalid, null);

        // The second slip of the project gets the next number.
        await LoginAsync("SITE_COMMANDER");
        var second = await ReadJsonAsync(await PostJsonAsync(path, new
        {
            lines = new[] { Line("Sand", "G04"), Line("Glass", "G05") },
        }, HttpStatusCode.Created));
        second.GetProperty("code").GetString().Should().Be("MV-02");
        await CheckExportsAsync(path, [.. history, "G04 – Sand", "G05 – Glass"]);
        await PostJsonAsync($"{path}/{second.GetProperty("id").GetInt32()}/cancel", new { rowVersion = Version(second), reason = "Duplicate" });
        await CheckExportsAsync(path, history);
    }

    [Fact]
    public async Task Register_SearchesEveryLineBeforeCountingAndPaging()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        foreach (var name in new[] { "Steel", "Stone" })
            await PostJsonAsync(path, new
            {
                lines = new[] { Line(name, "G01"), Line("Ceramic", "G02"), Line("Ceramic", "G02") },
            }, HttpStatusCode.Created);
        await PostJsonAsync(path, Slip("Other"), HttpStatusCode.Created);

        await LoginAsync("PM");
        foreach (var term in new[] { "Ceramic", "G02" })
        {
            var ids = new HashSet<int>();
            for (var page = 1; page <= 2; page++)
            {
                var url = $"/api/construction/registers/materialSamples?projectId={fixture.ProjectId}&search={term}&pageSize=1&page={page}";
                var result = await ReadJsonAsync(await Client.GetAsync(url));
                result.GetProperty("total").GetInt32().Should().Be(2);
                var item = result.GetProperty("items").EnumerateArray().Single();
                item.GetProperty("title").GetString().Should().EndWith(" (+2)");
                ids.Add(item.GetProperty("id").GetInt32()).Should().BeTrue();
            }
        }
    }

    [Fact]
    public async Task InvalidLineAndResultPayloads_ReturnIndexedFieldsWithoutStoringFiles()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        await ExpectErrorAsync(await PostJsonAsync(path, new { name = "Legacy" }, HttpStatusCode.BadRequest),
            MaterialSampleCodes.FieldRequired, "lines");
        var draft = await ReadJsonAsync(await PostJsonAsync(path, new
        {
            lines = new[] { Line("A", "G01"), Line("B", " ") },
        }, HttpStatusCode.Created));
        var url = $"{path}/{draft.GetProperty("id").GetInt32()}";
        var other = await ReadJsonAsync(await PostJsonAsync(path, Slip("Other"), HttpStatusCode.Created));
        await LoginAsync("SITE_QAQC");
        foreach (var invalid in new[] { "abc", "0", "2147483648", LineId(draft, 0), LineId(other, 0) })
        {
            await ExpectErrorAsync(await PatchJsonAsync(url, new
            {
                rowVersion = Version(draft),
                lines = new[] { Line("A", "G01", id: LineId(draft, 0)), Line("B", "G02", id: invalid) },
            }, HttpStatusCode.BadRequest), MaterialSampleCodes.FieldInvalid, "lines[1].id");
        }
        var stored = StoredFiles();
        (string, string)[] fields = [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(7))];
        (string, string)[] unknown = [("submittedDate", Today), ("recipient", "Nobody"), ("needByDate", Day(7))];
        await ExpectErrorAsync(await PostFormAsync($"{url}/submit", Version(draft), unknown, Files(1), expected: HttpStatusCode.BadRequest),
            MaterialSampleCodes.RecipientInvalid, "recipient");
        StoredFiles().Should().Be(stored);
        var edited = await ReadJsonAsync(await PatchJsonAsync(url, new
        {
            rowVersion = Version(draft),
            lines = new[] { Line("A", "G01", id: LineId(draft, 0)), Line("B", null, id: LineId(draft, 1)) },
        }, HttpStatusCode.OK));
        LineId(edited, 0).Should().NotBe(LineId(draft, 0));
        var submitted = await ReadJsonAsync(await PostFormAsync($"{url}/submit", Version(edited), fields, Files(1)));
        stored = StoredFiles();
        async Task RejectAsync((string, string)[] data, string code, string field)
        {
            await ExpectErrorAsync(await PostFormAsync($"{url}/result", Version(submitted), data, [], Pdf("proof.pdf"),
                HttpStatusCode.BadRequest), code, field);
            StoredFiles().Should().Be(stored);
        }
        await RejectAsync([("resultDate", Today), ("result", "Passed")], MaterialSampleCodes.FieldRequired, "results");
        await RejectAsync(Answers(submitted, (1, "Passed", "")), MaterialSampleCodes.ResultInvalid, "results");
        // An answer after a gap in the indices is refused, not dropped by model binding.
        await RejectAsync([.. Answers(submitted, (0, "Passed", ""), (1, "Passed", "")), ("results[3].result", "Failed")],
            MaterialSampleCodes.ResultInvalid, "results");
        await RejectAsync(Answers(submitted, (1, "Passed", ""), (1, "Passed", "")),
            MaterialSampleCodes.ResultInvalid, "results[1].roundLineId");
        await RejectAsync(Answers(submitted, (1, "Passed", ""), (0, "Failed", "")),
            MaterialSampleCodes.FieldRequired, "results[1].comment");
        foreach (var invalid in new[] { "abc", "-1", "0", "2147483648" })
            await RejectAsync([("resultDate", Today), ("results[0].roundLineId", invalid), ("results[0].result", "Passed")],
                MaterialSampleCodes.FieldInvalid, "results[0].roundLineId");

        // Line B was sent without a code: the one the recipient chose arrives with the answer.
        var answered = await ReadJsonAsync(await PostFormAsync($"{url}/result", Version(submitted),
            [.. Answers(submitted, (0, "Passed", ""), (1, "Passed", "")), ("results[1].materialCode", "G05")], [], Pdf("proof.pdf")));
        Lines(answered)[1].GetProperty("materialCode").GetString().Should().Be("G05");
        answered.GetProperty("rounds")[0].GetProperty("lines")[1].GetProperty("materialCode").GetString().Should().Be("G05");
    }

    [Fact]
    public async Task Access_FollowsThePermissionAndTheProject()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Slip("Thép cuộn D16"), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();

        // Reviewers look at the slips but cannot write to them.
        foreach (var role in new[] { "PM", "SITE_QS", "PROCUREMENT", "DEPT_HEAD:DESIGN" })
        {
            await LoginAsync(role);
            (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.OK, role);
            (await Client.GetAsync($"{path}/{id}")).StatusCode.Should().Be(HttpStatusCode.OK, role);
            (await PostJsonAsync(path, Slip("Không được lập"), HttpStatusCode.Forbidden)).Dispose();
            (await PostFormAsync($"{path}/{id}/submit", Version(row), [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(3))],
                Files(1), expected: HttpStatusCode.Forbidden)).Dispose();
            (await PostJsonAsync($"{path}/{id}/cancel", new { reason = "x", rowVersion = Version(row) }, HttpStatusCode.Forbidden)).Dispose();
        }

        // No view permission: closed. Not a member of the project: the project looks missing.
        foreach (var role in new[] { "ACCOUNTANT", "WAREHOUSE", "LEGAL_OFFICER" })
        {
            await LoginAsync(role);
            (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden, role);
        }
        await LoginAsync("ARCHITECT");
        (await Client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // The slip is still a draft and nothing was written by the refused calls.
        await LoginAsync("SITE_COMMANDER");
        var after = await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"));
        after.GetProperty("status").GetString().Should().Be("Draft");
        after.GetProperty("rounds").GetArrayLength().Should().Be(0);
        (await Client.GetAsync($"{path}/0")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"{Path(fixture.ProjectId + 999)}/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RegisterExport_IsADownloadForWhoeverMayViewTheSlips_OfTheirProject()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostJsonAsync(path, Slip("Thép cuộn D16"), HttpStatusCode.Created));
        Lines(created)[0].GetProperty("contractStartDate").GetString().Should().Be(Day(14));
        Lines(created)[0].GetProperty("plannedSubmitDate").GetString().Should().Be(Day(3));

        await LoginAsync("PM");
        var saved = await ReadJsonAsync(await Client.GetAsync($"{path}/{created.GetProperty("id").GetInt32()}"));
        Lines(saved)[0].GetProperty("contractStartDate").GetString().Should().Be(Day(14));
        Lines(saved)[0].GetProperty("plannedSubmitDate").GetString().Should().Be(Day(3));
        using var export = await Client.GetAsync($"{path}/export");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Be(MaterialSampleRegisterExportService.ContentType);
        export.Content.Headers.ContentDisposition!.FileName.Should().StartWith("TC-M05_");
        using var workbook = new XLWorkbook(new MemoryStream(await export.Content.ReadAsByteArrayAsync()));
        var sheet = workbook.Worksheet(1);
        sheet.Cell(9, 1).GetString().Should().Be("MV-01/01");
        sheet.Cell(9, 4).GetDateTime().ToString("yyyy-MM-dd").Should().Be(Day(3));

        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId)).Status = OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        (await Client.GetAsync($"{path}/export")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var word = await Client.GetAsync($"{path}/export?format=docx");
        word.StatusCode.Should().Be(HttpStatusCode.OK);
        word.Content.Headers.ContentType!.MediaType.Should().Be(MaterialSampleRegisterExportService.WordContentType);
        word.Content.Headers.ContentDisposition!.FileName.Should().EndWith(".docx");
        using var bad = await Client.GetAsync($"{path}/export?format=pdf");
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await bad.Content.ReadAsStringAsync()).Should().Contain("MATERIAL_SAMPLE_EXPORT_FORMAT_INVALID");

        await LoginAsync("ACCOUNTANT");
        (await Client.GetAsync($"{path}/export")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.GetAsync($"{path}/export?format=docx")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await LoginAsync("ARCHITECT");
        (await Client.GetAsync($"{path}/export")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.GetAsync($"{path}/export?format=docx")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RuleErrors_ReturnACodeAFieldAndAMessage()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Slip("Thép cuộn D16"), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();
        (string, string)[] submit = [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(7))];

        await ExpectErrorAsync(await PostJsonAsync(path, Slip(" "), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_FIELD_REQUIRED", "lines[0].name");
        await ExpectErrorAsync(await PostJsonAsync(path, Slip("x", 999_999), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_BOQ_LINE_INVALID", "lines[0].boqLineIds");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), submit, [], expected: HttpStatusCode.BadRequest),
            "MATERIAL_SAMPLE_FILE_REQUIRED", "files");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), submit, Files(11), expected: HttpStatusCode.BadRequest),
            "MATERIAL_SAMPLE_FILE_LIMIT", "files");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), submit, [("virus.exe", "MZ"u8.ToArray())],
            expected: HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_FILE_INVALID", "files");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row),
            [("submittedDate", Today), ("recipient", "Nhà thầu"), ("needByDate", Day(7))], Files(1), expected: HttpStatusCode.BadRequest),
            "MATERIAL_SAMPLE_RECIPIENT_INVALID", "recipient");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row),
            [("submittedDate", Day(2)), ("recipient", "Owner"), ("needByDate", Day(7))], Files(1), expected: HttpStatusCode.BadRequest),
            "MATERIAL_SAMPLE_DATE_INVALID", "submittedDate");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/submit", Version(row),
            [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", "soon")], Files(1), expected: HttpStatusCode.BadRequest),
            "MATERIAL_SAMPLE_DATE_INVALID", "needByDate");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/result", Version(row),
            [("result", "Passed"), ("resultDate", Today)], [], Pdf("x.pdf"), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_STATUS_INVALID", null);

        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(row), submit, Files(1)));
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (0, "Failed", "")), [], Pdf("x.pdf"), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_FIELD_REQUIRED", "results[0].comment");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (0, "Passed", "")), [], null, HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_FILE_REQUIRED", "confirmation");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (0, "Maybe", "")), [], Pdf("x.pdf"), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_RESULT_INVALID", "results[0].result");
        await ExpectErrorAsync(await PostFormAsync($"{path}/{id}/result", Version(submitted),
            [("resultDate", Day(3)), .. Answers(submitted, (0, "Passed", "")).Skip(1)], [], Pdf("x.pdf"), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_DATE_INVALID", "resultDate");
        await ExpectErrorAsync(await PostJsonAsync($"{path}/{id}/cancel", new { reason = "Lập nhầm", rowVersion = Version(submitted) }, HttpStatusCode.BadRequest),
            "MATERIAL_SAMPLE_STATUS_INVALID", null);

        // The project closing makes the slips read-only.
        await WithDbAsync(async db =>
        {
            (await db.OperationalProjects.SingleAsync(x => x.Id == fixture.ProjectId)).Status = OperationalProjectStatus.Completed;
            await db.SaveChangesAsync();
        });
        await ExpectErrorAsync(await PostJsonAsync(path, Slip("Sau khi đóng"), HttpStatusCode.BadRequest), "MATERIAL_SAMPLE_PROJECT_CLOSED", null);
        (await Client.GetAsync($"{path}/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task StaleVersions_AreAConflict_AndASecondResultLeavesNoStrayFile()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Slip("Thép cuộn D16"), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();

        (await PatchJsonAsync($"{path}/{id}", Slip("Đổi lần một", rowVersion: Version(row)), HttpStatusCode.OK)).Dispose();
        (await PatchJsonAsync($"{path}/{id}", Slip("Người khác đổi", rowVersion: Version(row)), HttpStatusCode.Conflict)).Dispose();
        (await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"))).GetProperty("summary").GetString().Should().Be("Đổi lần một");

        var current = await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"));
        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(current),
            [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(7))], Files(1)));
        await LoginAsync("SITE_QAQC");
        var passed = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (0, "Passed", "")), [], Pdf("a.pdf")));
        var stored = StoredFiles();

        // A second writer with the old version is refused and no file stays behind.
        (await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (0, "Failed", "Muộn")), [], Pdf("b.pdf"), HttpStatusCode.Conflict)).Dispose();
        StoredFiles().Should().Be(stored);
        (await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"))).GetProperty("status").GetString().Should().Be("Passed");
        passed.GetProperty("rounds").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task RepeatingASubmitWithTheSameKey_RecordsOneRound()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Slip("Thép cuộn D16"), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();
        var key = Guid.NewGuid().ToString();
        (string, string)[] fields = [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(7))];

        (await PostFormAsync($"{path}/{id}/submit", Version(row), fields, Files(2), key: key)).Dispose();
        var stored = StoredFiles();
        using var replay = await PostFormAsync($"{path}/{id}/submit", Version(row), fields, Files(2), key: key);
        replay.Headers.GetValues("Idempotency-Replayed").Should().ContainSingle().Which.Should().Be("true");
        StoredFiles().Should().Be(stored);

        (await ReadJsonAsync(await Client.GetAsync($"{path}/{id}"))).GetProperty("rounds").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task ASlipPastItsDate_ShowsTheDaysLate_AndACancelledDraftStaysListed()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, Slip("Thép cuộn D16"), HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();

        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(row),
            [("submittedDate", Day(-10)), ("recipient", "Owner"), ("needByDate", Day(-3))], Files(1)));
        submitted.GetProperty("lateDays").GetInt32().Should().BeGreaterThanOrEqualTo(3);

        var draft = await ReadJsonAsync(await PostJsonAsync(path, Slip("Gạch men"), HttpStatusCode.Created));
        var cancelled = await ReadJsonAsync(await PostJsonAsync($"{path}/{draft.GetProperty("id").GetInt32()}/cancel",
            new { reason = "Lập nhầm", rowVersion = Version(draft) }));
        cancelled.GetProperty("status").GetString().Should().Be("Cancelled");
        cancelled.GetProperty("lateDays").GetInt32().Should().Be(0);
        (await ReadJsonAsync(await Client.GetAsync(path))).GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task List_FiltersBeforePaging_AndCountsAllMatchingStatuses()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        await LoginAsync("SITE_COMMANDER");
        var search = UniqueSlug("Loc-mau");
        var waiting = await ReadJsonAsync(await PostJsonAsync(path, Slip($"{search} thép"), HttpStatusCode.Created));
        var waitingId = waiting.GetProperty("id").GetInt32();
        var waitingCode = waiting.GetProperty("code").GetString()!;
        using var submission = await PostFormAsync($"{path}/{waitingId}/submit", Version(waiting),
            [("submittedDate", Day(-7)), ("recipient", "Consultant"), ("needByDate", Day(-2))], Files(1));

        for (var i = 0; i < 21; i++)
        {
            using var draft = await PostJsonAsync(path, Slip($"{search} gạch {i}"), HttpStatusCode.Created);
        }
        var onTime = await ReadJsonAsync(await PostJsonAsync(path, Slip($"{search} đá"), HttpStatusCode.Created));
        var onTimeId = onTime.GetProperty("id").GetInt32();
        using var onTimeSubmission = await PostFormAsync($"{path}/{onTimeId}/submit", Version(onTime),
            [("submittedDate", Day(-1)), ("recipient", "Owner"), ("needByDate", Day(7))], Files(1));
        using var unrelated = await PostJsonAsync(path, Slip("Kính ngoài bộ lọc"), HttpStatusCode.Created);

        await LoginAsync("PM");
        using var response = await Client.GetAsync($"{path}?page=2&status=Draft&search={Uri.EscapeDataString(search.ToLowerInvariant())}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-Total-Count").Should().ContainSingle().Which.Should().Be("21");
        using var counts = JsonDocument.Parse(response.Headers.GetValues("X-Status-Counts").Single());
        counts.RootElement.GetProperty("Draft").GetInt32().Should().Be(21);
        counts.RootElement.GetProperty("Submitted").GetInt32().Should().Be(2);
        counts.RootElement.GetProperty("Late").GetInt32().Should().Be(1);
        counts.RootElement.GetProperty("Failed").GetInt32().Should().Be(0);
        var page = await ReadJsonAsync(response);
        page.GetArrayLength().Should().Be(1);
        page[0].GetProperty("status").GetString().Should().Be("Draft");
        page[0].GetProperty("code").GetString().Should().Be("MV-02");

        var byCode = await ReadJsonAsync(await Client.GetAsync($"{path}?status=Submitted&search={waitingCode.ToLowerInvariant()}"));
        byCode.GetArrayLength().Should().Be(1);
        byCode[0].GetProperty("id").GetInt32().Should().Be(waitingId);
        byCode[0].GetProperty("recipient").GetString().Should().Be("Consultant");
        byCode[0].TryGetProperty("lines", out _).Should().BeFalse();
        byCode[0].TryGetProperty("rounds", out _).Should().BeFalse();
        byCode[0].GetProperty("daysUntilReply").GetInt32().Should().Be(-byCode[0].GetProperty("lateDays").GetInt32());
        byCode[0].GetProperty("lateDays").GetInt32().Should().BeGreaterThan(0);

        using var all = await Client.GetAsync($"{path}?page=1&search={search}");
        all.Headers.GetValues("X-Total-Count").Should().ContainSingle().Which.Should().Be("23");
        var allItems = await ReadJsonAsync(all);
        allItems[0].GetProperty("id").GetInt32().Should().Be(waitingId);
        allItems[1].GetProperty("id").GetInt32().Should().Be(onTimeId);
        var late = await ReadJsonAsync(await Client.GetAsync($"{path}?status=Late&search={search}"));
        late.GetArrayLength().Should().Be(1);
        late[0].GetProperty("id").GetInt32().Should().Be(waitingId);

        var registerUrl = $"/api/construction/registers/materialSamples?search={Uri.EscapeDataString(search)}";
        var register = await ReadJsonAsync(await Client.GetAsync(registerUrl));
        register.GetProperty("total").GetInt32().Should().Be(23);
        register.GetProperty("statusCounts").GetProperty("Draft").GetInt32().Should().Be(21);
        register.GetProperty("statusCounts").GetProperty("Late").GetInt32().Should().Be(1);
        var registerItems = register.GetProperty("items");
        registerItems[0].GetProperty("id").GetInt32().Should().Be(waitingId);
        registerItems[0].GetProperty("materialSample").GetProperty("recipient").GetString().Should().Be("Consultant");
        registerItems[1].GetProperty("id").GetInt32().Should().Be(onTimeId);
        var lateRegister = await ReadJsonAsync(await Client.GetAsync($"{registerUrl}&status=Late&pageSize=1"));
        lateRegister.GetProperty("total").GetInt32().Should().Be(1);
        lateRegister.GetProperty("items")[0].GetProperty("id").GetInt32().Should().Be(waitingId);

        await LoginAsync("ARCHITECT");
        using var outOfScope = await Client.GetAsync($"{path}?status=Draft&search={search}");
        outOfScope.StatusCode.Should().Be(HttpStatusCode.NotFound);
        outOfScope.Headers.Contains("X-Status-Counts").Should().BeFalse();
        var scopedRegister = await ReadJsonAsync(await Client.GetAsync(registerUrl));
        scopedRegister.GetProperty("statusCounts").GetProperty("Draft").GetInt32().Should().Be(0);

        await LoginAsync("WAREHOUSE");
        using var forbidden = await Client.GetAsync($"{path}?status=Draft&search={search}");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        forbidden.Headers.Contains("X-Status-Counts").Should().BeFalse();

        // A failed sample waits for a resubmission, so it comes before the drafts.
        await LoginAsync("SITE_COMMANDER");
        var failing = await ReadJsonAsync(await PostJsonAsync(path, new
        {
            lines = new[] { Line($"{search} sơn", "P01"), Line("Gạch lát", "G01") },
        }, HttpStatusCode.Created));
        var failingId = failing.GetProperty("id").GetInt32();
        var sent = await ReadJsonAsync(await PostFormAsync($"{path}/{failingId}/submit",
            Version(failing), [("submittedDate", Day(-1)), ("recipient", "Owner"), ("needByDate", Day(7))], Files(1)));
        await LoginAsync("SITE_QAQC");
        using var refused = await PostFormAsync($"{path}/{failingId}/result", Version(sent),
            Answers(sent, (0, "Failed", "Sai màu"), (1, "Passed", "")), [], Pdf("khong-dat.pdf"));
        var ordered = await ReadJsonAsync(await Client.GetAsync($"{path}?page=1&search={search}"));
        ordered.EnumerateArray().Take(4).Select(x => x.GetProperty("status").GetString())
            .Should().Equal("Submitted", "Submitted", "Failed", "Draft");

        foreach (var url in new[] { registerUrl, $"{registerUrl}&projectId={fixture.ProjectId}" })
        {
            var updatedRegister = await ReadJsonAsync(await Client.GetAsync(url));
            var items = updatedRegister.GetProperty("items").EnumerateArray().ToList();
            var failedDetails = items.Single(item => item.GetProperty("id").GetInt32() == failingId)
                .GetProperty("materialSample");
            failedDetails.GetProperty("lineCount").GetInt32().Should().Be(2);
            failedDetails.GetProperty("passedCount").GetInt32().Should().Be(1);
            var submittedDetails = items.Single(item => item.GetProperty("id").GetInt32() == waitingId)
                .GetProperty("materialSample");
            submittedDetails.GetProperty("passedCount").ValueKind.Should().Be(JsonValueKind.Null);
        }
    }

    [Fact]
    public async Task Requests_ShowTheWarning_UntilASlipOfTheItemPasses()
    {
        var fixture = await SeedAsync();
        var path = Path(fixture.ProjectId);
        var request = $"/api/operational-projects/{fixture.ProjectId}/procurement/material-requests/{fixture.MaterialRequestId}";
        var resources = $"/api/operational-projects/{fixture.ProjectId}/construction/resource-requests";

        // No slip yet: nothing to warn about.
        await LoginAsync("WAREHOUSE");
        (await WarningsOfAsync(request)).Should().Be(0);

        await LoginAsync("SITE_COMMANDER");
        var row = await ReadJsonAsync(await PostJsonAsync(path, new
        {
            lines = new[] { Line("Steel", "G01", fixture.SteelLineId), Line("Tile", "G02", fixture.SteelLineId) },
        }, HttpStatusCode.Created));
        var id = row.GetProperty("id").GetInt32();

        // A draft already counts, and the warning reaches people who only hold the request permission.
        await LoginAsync("WAREHOUSE");
        (await WarningsOfAsync(request)).Should().Be(2);
        await LoginAsync("SITE_COMMANDER");
        (await ResourceWarningsAsync(resources)).Should().Be(2);

        var submitted = await ReadJsonAsync(await PostFormAsync($"{path}/{id}/submit", Version(row),
            [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(7))], Files(1)));
        await LoginAsync("SITE_QAQC");
        await PostFormAsync($"{path}/{id}/result", Version(submitted),
            Answers(submitted, (0, "PassedWithComments", "Dùng đúng lô đã trình"), (1, "Passed", "")), [], Pdf("ok.pdf"));

        await LoginAsync("WAREHOUSE");
        (await WarningsOfAsync(request)).Should().Be(0);
        await LoginAsync("SITE_COMMANDER");
        (await ResourceWarningsAsync(resources)).Should().Be(0);
    }

    [Fact]
    public async Task ProjectWithSlips_ListsThemAsDeleted()
    {
        var fixture = await SeedAsync();
        await LoginAsync("SITE_COMMANDER");
        var created = await ReadJsonAsync(await PostJsonAsync(Path(fixture.ProjectId), Slip("Thép cuộn D16"), HttpStatusCode.Created));
        // A submitted file is owned by the slip and filed as a document; the pair must not block the delete.
        (await PostFormAsync($"{Path(fixture.ProjectId)}/{created.GetProperty("id").GetInt32()}/submit", Version(created),
            [("submittedDate", Today), ("recipient", "Owner"), ("needByDate", Day(7))], Files(1))).Dispose();

        // Deleting a project is an admin task, so the impact is read as ADMIN.
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, AuthTestHelper.LoginAsAdminAsync);
        var impact = await ReadJsonAsync(await Client.GetAsync($"/api/operational-projects/{fixture.ProjectId}/deletion-impact"));

        impact.GetProperty("canDelete").GetBoolean().Should().BeTrue();
        impact.GetProperty("items").EnumerateArray().Should().ContainSingle(x =>
            x.GetProperty("key").GetString() == "operations.materialSamples" &&
            x.GetProperty("action").GetString() == "Delete" && x.GetProperty("count").GetInt32() == 1 &&
            x.GetProperty("examples")[0].GetString() == "MV-01");
    }

    private async Task CheckExportsAsync(string path, params string[] expected)
    {
        using var workbook = new XLWorkbook(new MemoryStream(await Client.GetByteArrayAsync($"{path}/export")));
        var sheet = workbook.Worksheet(1);
        var excel = sheet.RowsUsed().Where(row => row.Cell(1).GetString().StartsWith("MV-", StringComparison.Ordinal))
            .Select(row => row.Cell(2).GetString()).ToArray();
        excel.Should().Equal(expected);

        using var document = WordprocessingDocument.Open(new MemoryStream(await Client.GetByteArrayAsync($"{path}/export?format=docx")), false);
        var rows = document.MainDocumentPart!.Document.Body!.Descendants<Word.TableRow>().Skip(2)
            .Select(row => row.Elements<Word.TableCell>().Select(cell => cell.InnerText).ToArray()).ToArray();
        rows.Select(row => row[1]).Should().Equal(expected);
        rows[0][0].Should().Be("MV-01/01");
        rows[1][0].Should().Be("MV-01/02");
        rows[0][9].Should().Be("Đạt");
        rows[1][9].Should().Be("Không đạt");
        rows[1][7].Should().Be("Replace");
        sheet.Cell("H10").GetString().Should().Be("Replace");
        sheet.Cell("J9").GetString().Should().Be("Đạt");
        sheet.Cell("J10").GetString().Should().Be("Không đạt");
    }

    private async Task<int> WarningsOfAsync(string url)
    {
        var json = await ReadJsonAsync(await Client.GetAsync(url));
        return json.GetProperty("lines").EnumerateArray().Sum(x => x.GetProperty("materialSampleWarnings").GetArrayLength());
    }

    private async Task<int> ResourceWarningsAsync(string url)
    {
        var json = await ReadJsonAsync(await Client.GetAsync(url));
        // The list is a plain array.
        return json.EnumerateArray().Sum(x =>
            x.TryGetProperty("materialSampleWarnings", out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0);
    }

    // The API takes plain dates, as the browser sends them.
    private static string Day(int fromToday) => DateTime.UtcNow.Date.AddDays(fromToday).ToString("yyyy-MM-dd");

    private static string Path(int projectId) => $"/api/operational-projects/{projectId}/construction/material-samples";

    private static object Slip(string name, int? boqLineId = null, string? rowVersion = null) =>
        new { lines = new[] { Line(name, "G01", boqLineId) }, rowVersion };

    private static object Line(string name, string? materialCode, int? boqLineId = null, string? id = null) => new
    {
        id,
        materialCode,
        name,
        specification = "CB400-V, TCVN 1651-2",
        brand = "Hòa Phát",
        origin = "Việt Nam",
        supplier = "Công ty Thép Miền Nam",
        usageLocation = "Cột và sàn tầng 3",
        contractStartDate = Day(14),
        plannedSubmitDate = Day(3),
        boqLineIds = boqLineId is null ? null : new[] { boqLineId.Value.ToString() },
    };

    private static JsonElement Lines(JsonElement slip) => slip.GetProperty("lines");

    private static string LineId(JsonElement slip, int index) => Lines(slip)[index].GetProperty("id").GetInt32().ToString();

    private static (string, string)[] Answers(JsonElement slip, params (int Index, string Result, string Comment)[] answers)
    {
        var rounds = slip.GetProperty("rounds");
        var round = rounds[rounds.GetArrayLength() - 1];
        var fields = new List<(string, string)> { ("resultDate", Today) };
        for (var i = 0; i < answers.Length; i++)
        {
            var (index, result, comment) = answers[i];
            fields.Add(($"results[{i}].roundLineId", LineId(round, index)));
            fields.Add(($"results[{i}].result", result));
            fields.Add(($"results[{i}].comment", comment));
        }
        return fields.ToArray();
    }

    private static string Version(JsonElement json) => json.GetProperty("rowVersion").GetString()!;

    private static async Task ExpectErrorAsync(HttpResponseMessage response, string code, string? field)
    {
        var json = await ReadJsonAsync(response);
        json.GetProperty("code").GetString().Should().Be(code);
        json.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        if (field is not null) json.GetProperty("field").GetString().Should().Be(field);
    }

    private static (string Name, byte[] Bytes) Pdf(string name) => (name, "%PDF-1.4\nNICON sample\n%%EOF"u8.ToArray());

    private static (string Name, byte[] Bytes)[] Files(int count) =>
        Enumerable.Range(1, count).Select(i => Pdf($"mau-{i}.pdf")).ToArray();

    private int StoredFiles()
    {
        // The storage service builds paths from the content root; WebRootPath is null until wwwroot exists.
        var root = Factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        var folder = System.IO.Path.Combine(root, "wwwroot", "files", "business-documents", "material-samples");
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count() : 0;
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task<HttpResponseMessage> PatchJsonAsync(string url, object body, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync());
        return response;
    }

    /// <summary>Posts a submit (files in "files") or a result (one file in "confirmation"). A null expected status skips the status check.</summary>
    private async Task<HttpResponseMessage> PostFormAsync(string url, string rowVersion, (string Key, string Value)[] fields,
        (string Name, byte[] Bytes)[] files, (string Name, byte[] Bytes)? confirmation = null,
        HttpStatusCode? expected = HttpStatusCode.OK, string? key = null)
    {
        using var form = new MultipartFormDataContent { { new StringContent(rowVersion), "rowVersion" } };
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        void Add((string Name, byte[] Bytes) upload, string field)
        {
            var content = new ByteArrayContent(upload.Bytes);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(content, field, upload.Name);
        }
        foreach (var file in files) Add(file, "files");
        if (confirmation is { } sheet) Add(sheet, "confirmation");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        var response = await Client.SendAsync(request);
        if (expected is { } status) response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync());
        return response;
    }

    private async Task LoginAsync(string role)
    {
        Client.DefaultRequestHeaders.Authorization = null;
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, role));
    }

    private sealed record Fixture(int ProjectId, int SteelLineId, int MaterialRequestId);

    private Task<Fixture> SeedAsync() => WithDbAsync(async db =>
    {
        string[] roles = ["SITE_COMMANDER", "SITE_QAQC", "SITE_QS", "PROCUREMENT", "WAREHOUSE", "ACCOUNTANT"];
        var all = roles.Append("PM").ToList();
        var phones = all.Select(code => TestDataSeeder.BusinessRolePhonesByCode[code]).ToList();
        var users = await db.Users.Where(x => phones.Contains(x.PhoneNumber!)).ToListAsync();
        int Id(string code) => users.Single(x => x.PhoneNumber == TestDataSeeder.BusinessRolePhonesByCode[code]).Id;
        var customer = new Customer
        {
            Name = "Material sample customer",
            Type = CustomerType.Company,
            SourceCode = "referral",
            Contacts = [new() { FullName = "Material sample contact", Phone = "0912345678", IsPrimary = true }],
        };
        var project = new OperationalProject
        {
            Code = UniqueSlug("PJ-MS").ToUpperInvariant(),
            Name = "Nhà xưởng duyệt mẫu vật tư",
            Customer = customer,
            ProjectManagerUserId = Id("PM"),
            Status = OperationalProjectStatus.Active,
        };
        db.OperationalProjects.Add(project);
        await db.SaveChangesAsync();
        foreach (var role in roles)
            db.OperationalProjectMembers.Add(new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = Id(role),
                Position = role,
                StartedAt = DateTime.UtcNow,
                CreatedByUserId = Id("PM"),
                UpdatedByUserId = Id("PM"),
            });
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = project.Id,
            RevisionNumber = 1,
            Status = ProjectBoqRevisionStatus.Approved,
            ApprovedAt = DateTime.UtcNow,
            PreparedByUserId = Id("SITE_QS"),
            Lines = [new ProjectBoqLine { ItemCode = "STEEL-D16", Description = "Thép cuộn D16", Unit = "kg", ApprovedQuantity = 5000, SortOrder = 1 }],
        };
        db.ProjectBoqRevisions.Add(revision);
        await db.SaveChangesAsync();
        var line = revision.Lines[0];
        var request = new MaterialRequest
        {
            OperationalProjectId = project.Id,
            Code = UniqueSlug("MR").ToUpperInvariant(),
            Status = MaterialRequestStatus.Submitted,
            SiteRequesterUserId = Id("SITE_COMMANDER"),
            ResponsibleSiteUserId = Id("SITE_COMMANDER"),
            AssignedProcurementUserId = Id("PROCUREMENT"),
            RequiredAt = DateTime.UtcNow.Date.AddDays(10),
            SubmittedAt = DateTime.UtcNow,
            Lines = [new MaterialRequestLine { ProjectBoqLineId = line.Id, RequestedQuantity = 100, SortOrder = 0 }],
        };
        db.MaterialRequests.Add(request);
        db.ConstructionResourceRequests.Add(new ConstructionResourceRequest
        {
            Lines = [new ConstructionResourceRequestLine { ProjectBoqLineId = line.Id, Quantity = 100, Unit = "kg" }],
            OperationalProjectId = project.Id,
            Code = UniqueSlug("RR").ToUpperInvariant(),
            Type = ConstructionResourceType.Material,
            Status = ConstructionReviewStatus.Draft,
            WbsCode = "WBS-1",
            NeedByDate = DateTime.UtcNow.Date.AddDays(10),
            Reason = "Thép cho cột tầng 3",
            CreatedByUserId = Id("SITE_COMMANDER"),
            LastEditedByUserId = Id("SITE_COMMANDER"),
        });
        await db.SaveChangesAsync();
        return new Fixture(project.Id, line.Id, request.Id);
    });
}
