using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Word = DocumentFormat.OpenXml.Wordprocessing;
using System.Globalization;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.DTOs.Requests;
using NihomeBackend.Models.DTOs.Responses;
using NihomeBackend.Services;
using NihomeBackend.Services.Audit;

namespace nihomebackend.tests.Services;

/// <summary>NICON PH-06 / TC-M06: BCH submits the sample of a material to the owner or consultant and records the answer.</summary>
public sealed class MaterialSampleServiceTests : IDisposable
{
    private const int Site = 1, Pm = 2, Procurement = 3;
    private readonly FailingDb _db;
    private readonly Mock<IBusinessDocumentStorageService> _storage = new();
    private readonly Mock<INotificationService> _notifications = new();
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IProjectAccessService> _access = new();
    private readonly Mock<IProjectDocumentStagingService> _documents = new();
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly List<(string Entity, long RecordId, string FileName, ProjectDocument Row)> _filed = [];
    private readonly List<string> _deleted = [];
    private readonly MaterialSampleService _sut;
    private readonly DateOnly _today;
    private int _projectId;
    private int _lineSteel, _lineConcrete;

    public MaterialSampleServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _db = new FailingDb(options);
        _db.Database.EnsureCreated();
        _today = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.ZoneAsync(_db, default).Result));
        _storage.Setup(x => x.StoreAsync(It.IsAny<IFormFile?>(), BusinessDocumentArea.MaterialSamples, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IFormFile? file, BusinessDocumentArea _, CancellationToken _) => new BusinessDocumentUploadResponse
            {
                Path = $"/files/business-documents/material-samples/{Guid.NewGuid():N}.pdf",
                OriginalFileName = file!.FileName,
                FileSize = file.Length,
                ContentType = "application/pdf",
            });
        _storage.Setup(x => x.Delete(It.IsAny<string?>(), BusinessDocumentArea.MaterialSamples))
            .Callback((string? path, BusinessDocumentArea _) => _deleted.Add(path!)).Returns(true);
        _permissions.Setup(x => x.HasAsync(It.IsAny<int>(), MaterialSampleReminderService.ViewPermission, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _access.Setup(x => x.CanViewOperationalProjectAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _documents.Setup(x => x.StageExistingManagedFileAsync(It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(),
                It.IsAny<ProjectDocumentSourceModule>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, ProjectDocumentCategory _, ProjectDocumentSourceModule _, string entity, string _, long recordId,
                string _, string fileName, int? _, int? _, int? _, CancellationToken _) =>
            {
                var row = new ProjectDocument();
                _filed.Add((entity, recordId, fileName, row));
                return row;
            });
        _sut = new MaterialSampleService(_db, _storage.Object, _documents.Object, _audit.Object, NullLogger<MaterialSampleService>.Instance);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Create_NumbersPerProject_AsMvCodes()
    {
        var first = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        var second = await _sut.CreateAsync(_projectId, Details("Xi măng PC40"), Site, default);
        var otherProject = await AddProjectAsync("PJ-OTHER");
        var other = await _sut.CreateAsync(otherProject, Details("Gạch men"), Site, default);

        Assert.Equal(["MV-01", "MV-02", "MV-01"], new[] { first.Code, second.Code, other.Code });
        Assert.Equal("Draft", first.Status);
        var summaries = await _sut.ListAsync(_projectId, default);
        Assert.Equal(["MV-02", "MV-01"], summaries.Select(x => x.Code));
        Assert.All(summaries, summary =>
        {
            Assert.Null(summary.Recipient);
            Assert.Null(summary.ResultDate);
        });
    }

    [Fact]
    public async Task List_UsesLowestLineNumberAndHighestRoundForTheSummary()
    {
        var needBy = new DateTime(2026, 12, 16);
        var resultDate = new DateTime(2026, 12, 15);
        var sample = new MaterialSample
        {
            OperationalProjectId = _projectId,
            Number = 1,
            CreatedByUserId = Site,
            Status = MaterialSampleStatus.Passed,
            NeedByDate = needBy,
            Lines =
            [
                new MaterialSampleLine { LineNumber = 2, Name = "Tile", Brand = "Brand B", Origin = "Japan" },
                new MaterialSampleLine { LineNumber = 1, Name = "Granite", Brand = "Brand A", Origin = "Vietnam" },
            ],
            Rounds =
            [
                new MaterialSampleRound
                {
                    Round = 2, Recipient = MaterialSampleRecipient.Consultant, ResultDate = resultDate,
                    SubmittedDate = needBy.AddDays(-2), NeedByDate = needBy, SubmittedByUserId = Site,
                    Result = MaterialSampleResult.Passed,
                },
                new MaterialSampleRound
                {
                    Round = 1, Recipient = MaterialSampleRecipient.Owner, ResultDate = needBy.AddDays(-4),
                    SubmittedDate = needBy.AddDays(-6), NeedByDate = needBy.AddDays(-3), SubmittedByUserId = Site,
                    Result = MaterialSampleResult.Failed,
                },
            ],
        };
        _db.MaterialSamples.Add(sample);
        await _db.SaveChangesAsync();

        var summary = Assert.Single(await _sut.ListAsync(_projectId, default));

        Assert.Equal(new MaterialSampleSummaryResponse(sample.Id, "MV-01", "Granite (+1)", 2, "Brand A", "Vietnam",
            "Passed", DateOnly.FromDateTime(needBy), null, 0, "Consultant", DateOnly.FromDateTime(resultDate), null), summary);
    }

    [Theory]
    [InlineData("", "MATERIAL_SAMPLE_FIELD_REQUIRED")]
    [InlineData("   ", "MATERIAL_SAMPLE_FIELD_REQUIRED")]
    public async Task Create_RequiresTheMaterialName(string name, string code)
    {
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, Details(name), Site, default));

        Assert.Equal(code, error.Code);
        Assert.Equal("lines[0].name", error.Field);
    }

    [Fact]
    public async Task Create_RejectsTooLongText_WithAStableCode()
    {
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.CreateAsync(_projectId, Details(new string('a', 201)), Site, default));

        Assert.Equal(MaterialSampleCodes.FieldInvalid, error.Code);
        Assert.Equal("lines[0].name", error.Field);
    }

    [Fact]
    public async Task Create_LinksOnlyLinesOfTheApprovedBoq_AndAtMostFifty()
    {
        var stale = await AddRevisionAsync(ProjectBoqRevisionStatus.Draft, "OLD-01");
        var other = await AddRevisionAsync(ProjectBoqRevisionStatus.Approved, "NEW-01", projectId: await AddProjectAsync("PJ-OTHER"));

        foreach (var wrong in new[] { stale, other, 99999 })
        {
            var error = await Assert.ThrowsAsync<MaterialSampleException>(() =>
                _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel, wrong]), Site, default));
            Assert.Equal(MaterialSampleCodes.BoqLineInvalid, error.Code);
        }
        var duplicate = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel, _lineSteel]), Site, default));
        Assert.Equal(MaterialSampleCodes.BoqLineInvalid, duplicate.Code);
        var tooMany = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.CreateAsync(_projectId, Details("Thép D16", Enumerable.Range(1000, MaterialSampleService.MaxBoqLines + 1).ToList()), Site, default));
        Assert.Equal(MaterialSampleCodes.BoqLineInvalid, tooMany.Code);

        var ok = await _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel, _lineConcrete]), Site, default);
        Assert.Equal(["CON-01", "STEEL-01"], ok.Lines[0].BoqLines.Select(x => x.ItemCode));
    }

    [Theory]
    [InlineData(0, MaterialSampleCodes.FieldRequired)]
    [InlineData(51, MaterialSampleCodes.FieldInvalid)]
    public async Task Create_RejectsInvalidLineCounts(int count, string code)
    {
        var request = new MaterialSampleUpsertRequest { Lines = Enumerable.Range(1, count).Select(_ => Line("A")).ToList() };
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, request, Site, default));
        Assert.Equal((code, "lines"), (error.Code, error.Field));
    }

    [Fact]
    public async Task NullEntriesAndIdsOnCreate_ReturnIndexedValidationErrors()
    {
        var request = new MaterialSampleUpsertRequest { Lines = [Line("A"), null!] };
        var missing = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, request, Site, default));
        Assert.Equal((MaterialSampleCodes.FieldInvalid, "lines[1]"), (missing.Code, missing.Field));
        request.Lines[1] = Line("B", id: 1);
        var invalid = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, request, Site, default));
        Assert.Equal((MaterialSampleCodes.FieldInvalid, "lines[1].id"), (invalid.Code, invalid.Field));
        var row = await SubmittedAsync();
        var result = Result(row, "Passed", null);
        result.Results = [null!];
        await AssertErrorAsync(result, MaterialSampleCodes.FieldInvalid, "results[0]", row.Id);
    }

    [Theory]
    [InlineData(99, 999, null)]
    [InlineData(100, 1000, null)]
    [InlineData(101, 1000, "lines[0].materialCode")]
    [InlineData(100, 1001, "lines[0].note")]
    public async Task Create_TrimsBeforeCheckingLengths(int codeLength, int noteLength, string? field)
    {
        var request = Details("A");
        var line = request.Lines![0];
        line.MaterialCode = $" {new string('x', codeLength)} ";
        line.Note = $" {new string('y', noteLength)} ";
        if (field is not null)
        {
            var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, request, Site, default));
            Assert.Equal((MaterialSampleCodes.FieldInvalid, field), (error.Code, error.Field));
            return;
        }
        var saved = Assert.Single((await _sut.CreateAsync(_projectId, request, Site, default)).Lines);
        Assert.Equal(codeLength, saved.MaterialCode!.Length);
        Assert.Equal(noteLength, saved.Note!.Length);
    }

    [Fact]
    public async Task Create_CountsSharedLinksPerLine_AndAllowsRepeatedCodes()
    {
        var request = new MaterialSampleUpsertRequest
        {
            Lines = Enumerable.Range(1, 50).Select(_ => Line("A", [_lineSteel])).ToList(),
        };
        var row = await _sut.CreateAsync(_projectId, request, Site, default);
        Assert.Equal(50, row.LineCount);
        Assert.Equal(Enumerable.Range(1, 50), row.Lines.Select(x => x.LineNumber));
        Assert.All(row.Lines, x => Assert.Single(x.BoqLines));
        request.Lines[49].BoqLineIds!.Add(_lineConcrete.ToString());
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, request, Site, default));
        Assert.Equal((MaterialSampleCodes.BoqLineInvalid, "lines[49].boqLineIds"), (error.Code, error.Field));
    }

    [Fact]
    public async Task Draft_ReplacesIds_RetainsClearsAndMovesOldLinks()
    {
        var row = await _sut.CreateAsync(_projectId, new()
        {
            Lines = [Line("A", [_lineSteel]), Line("B", [_lineConcrete])],
        }, Site, default);
        await AddRevisionAsync(ProjectBoqRevisionStatus.Approved, "NEW", approvedAt: DateTime.UtcNow.AddMinutes(5));
        var edit = new MaterialSampleUpsertRequest
        {
            RowVersion = row.RowVersion,
            Lines = [Line("B", [], row.Lines[1].Id), Line("A", id: row.Lines[0].Id), Line("C", [_lineConcrete])],
        };
        var saved = (await _sut.UpdateAsync(_projectId, row.Id, edit, default))!;
        Assert.NotEqual(row.RowVersion, saved.RowVersion);
        Assert.Empty(saved.Lines.Select(x => x.Id).Intersect(row.Lines.Select(x => x.Id)));
        Assert.Equal([1, 2, 3], saved.Lines.Select(x => x.LineNumber));
        Assert.Empty(saved.Lines[0].BoqLines);
        Assert.Equal(_lineSteel, Assert.Single(saved.Lines[1].BoqLines).ProjectBoqLineId);
        Assert.Equal(_lineConcrete, Assert.Single(saved.Lines[2].BoqLines).ProjectBoqLineId);
        edit.RowVersion = saved.RowVersion;
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.UpdateAsync(_projectId, row.Id, edit, default));
        Assert.Equal("lines[0].id", error.Field);
    }

    [Fact]
    public async Task Failed_LocksPassedLines_AndResubmitsOnlyTheRest()
    {
        var row = await MixedAnswerAsync();
        Assert.Equal([false, true, true], row.Lines.Select(x => x.Passed));
        var summary = Assert.Single(await _sut.ListAsync(_projectId, default));
        Assert.Equal(3, summary.LineCount);
        Assert.Equal(2, summary.PassedCount);
        // STEEL-01 still has an unapproved line; every line of CON-01 is approved although the slip failed.
        var warnings = await MaterialSampleWarnings.ForItemsAsync(_db, [(_projectId, "STEEL-01"), (_projectId, "CON-01")], default);
        Assert.Equal("A", Assert.Single(Assert.Single(warnings).Value).Name);

        var a = Line("A2", id: row.Lines[0].Id);
        var b = Line("B", id: row.Lines[1].Id);
        var c = Line("C", id: row.Lines[2].Id);
        var edit = new MaterialSampleUpsertRequest { RowVersion = row.RowVersion };
        var renamed = Line("B2", id: row.Lines[1].Id);
        var relinked = Line("B", [_lineConcrete], row.Lines[1].Id);
        var noted = Line("B", id: row.Lines[1].Id);
        noted.Note = "Đổi ghi chú";
        foreach (var (lines, field) in new (List<MaterialSampleLineRequest>, string)[]
        {
            ([a, renamed, c], "lines[1]"), ([a, relinked, c], "lines[1]"), ([a, noted, c], "lines[1]"), ([a, c], "lines"),
        })
        {
            // The entity is tracked by the shared test context, so each attempt starts from the stored values.
            _db.ChangeTracker.Clear();
            edit.Lines = lines;
            var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.UpdateAsync(_projectId, row.Id, edit, default));
            Assert.Equal((MaterialSampleCodes.LineLocked, field), (error.Code, error.Field));
        }
        _db.ChangeTracker.Clear();
        edit.Lines = [a, b, c, Line("D")];
        var addition = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.UpdateAsync(_projectId, row.Id, edit, default));
        Assert.Equal((MaterialSampleCodes.FieldRequired, "lines[3].id"), (addition.Code, addition.Field));

        _db.ChangeTracker.Clear();
        edit.Lines = [a, b, c];
        var saved = (await _sut.UpdateAsync(_projectId, row.Id, edit, default))!;
        Assert.Equal("Failed", saved.Status);
        saved = (await _sut.SubmitAsync(_projectId, row.Id, Submit(saved, 1), Site, default))!;
        Assert.Equal([1], saved.Rounds[1].Lines.Select(x => x.LineNumber));
        saved = (await _sut.RecordResultAsync(_projectId, saved.Id, Result(saved, "Passed", null), Pm, default))!;

        // Line C was approved with comments in round 1, so the slip is, although round 2 passed cleanly.
        Assert.Equal(("PassedWithComments", "Passed"), (saved.Status, saved.Rounds[1].Result));
        _audit.Verify(x => x.Log(It.IsAny<AuditEvent>()), Times.Never);
    }

    [Fact]
    public async Task RemovingTheLastUnapprovedLine_ClosesTheSlip_AndIsAudited()
    {
        var row = await MixedAnswerAsync();
        var saved = (await _sut.UpdateAsync(_projectId, row.Id,
            new() { Lines = [Line("B", id: row.Lines[1].Id), Line("C", id: row.Lines[2].Id)], RowVersion = row.RowVersion }, default))!;

        Assert.Equal("PassedWithComments", saved.Status);
        Assert.Equal(3, saved.Rounds[0].Lines.Count);
        _audit.Verify(x => x.Log(It.Is<AuditEvent>(e => e.Action == "material-sample.close")), Times.Once);
    }

    [Fact]
    public async Task AFailedSlipLeftWithOnlyApprovedLines_HasNothingToSubmit_AndSavingClosesIt()
    {
        var row = await MixedAnswerAsync();
        // What an earlier release allowed: the failed line removed while the slip stayed Failed.
        _db.MaterialSampleLines.Remove(_db.MaterialSampleLines.Single(x => x.Id == row.Lines[0].Id));
        await _db.SaveChangesAsync();
        row = (await _sut.GetAsync(_projectId, row.Id, default))!;

        var error = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default));
        Assert.Equal(MaterialSampleCodes.NothingToSubmit, error.Code);
        var saved = (await _sut.UpdateAsync(_projectId, row.Id,
            new() { Lines = [Line("B", id: row.Lines[0].Id), Line("C", id: row.Lines[1].Id)], RowVersion = row.RowVersion }, default))!;
        Assert.Equal("PassedWithComments", saved.Status);
        _audit.Verify(x => x.Log(It.Is<AuditEvent>(e => e.Action == "material-sample.close")), Times.Once);
    }

    [Fact]
    public async Task ASaveThatRestoresAnApprovedMaterial_LeavesTheSlipFailedUntilSavedAgain()
    {
        var row = await MixedAnswerAsync();
        // What an earlier release allowed: an approved line renamed and the failed line removed.
        _db.MaterialSampleLines.Remove(_db.MaterialSampleLines.Single(x => x.Id == row.Lines[0].Id));
        _db.MaterialSampleLines.Single(x => x.Id == row.Lines[1].Id).Name = "Khác";
        await _db.SaveChangesAsync();
        row = (await _sut.GetAsync(_projectId, row.Id, default))!;
        MaterialSampleUpsertRequest Restore() =>
            new() { Lines = [Line("B", id: row.Lines[0].Id), Line("C", id: row.Lines[1].Id)], RowVersion = row.RowVersion };

        row = (await _sut.UpdateAsync(_projectId, row.Id, Restore(), default))!;
        Assert.Equal("Failed", row.Status);
        row = (await _sut.UpdateAsync(_projectId, row.Id, Restore(), default))!;
        Assert.Equal("PassedWithComments", row.Status);
    }

    [Fact]
    public async Task SubmitAndResult_FileTheEvidence_UnderNamesThatSayWhatItIs()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        var submit = Submit(row, 2);
        submit.Files![1] = FileOf(new string('a', 250) + ".jpg");
        row = (await _sut.SubmitAsync(_projectId, row.Id, submit, Site, default))!;
        await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default);

        Assert.Equal(["MaterialSampleFile", "MaterialSampleFile", "MaterialSampleRound"], _filed.Select(x => x.Entity));
        Assert.Equal(row.Rounds[0].Files.Select(x => (long)x.Id), _filed.Take(2).Select(x => x.RecordId));
        Assert.Equal(row.Rounds[0].Id, _filed[2].RecordId);
        Assert.Equal("PJ-MS_PH-06_MV-01_L1_1_mau-1.jpg", _filed[0].FileName);
        Assert.Equal(260, _filed[1].FileName.Length);
        Assert.StartsWith("PJ-MS_PH-06_MV-01_L1_2_aaa", _filed[1].FileName);
        Assert.EndsWith(".jpg", _filed[1].FileName);
        Assert.Equal("PJ-MS_PH-06_MV-01_L1_XacNhan_xac-nhan-cdt.pdf", _filed[2].FileName);
    }

    [Fact]
    public async Task AFilingFailure_HasItsOwnCode_AndRemovesTheStoredFiles()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        _documents.Setup(x => x.StageExistingManagedFileAsync(It.IsAny<int>(), It.IsAny<ProjectDocumentCategory>(),
                It.IsAny<ProjectDocumentSourceModule>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("disk"));

        var error = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.SubmitAsync(_projectId, row.Id, Submit(row, 2), Site, default));

        Assert.Equal((MaterialSampleCodes.FilingFailed, "files"), (error.Code, error.Field));
        Assert.Equal(2, _deleted.Count);
    }

    [Fact]
    public async Task SlipExport_PrintsTheRoundAsSent_OrTheLinesStillToSend()
    {
        var register = new MaterialSampleRegisterExportService(_db);
        var row = await MixedAnswerAsync();

        var round = (await register.ExportSlipAsync(_projectId, row.Id, row.Rounds[0].Id, default))!;
        var next = (await register.ExportSlipAsync(_projectId, row.Id, null, default))!;

        Assert.Equal("TC-M06_PJ-MS_MV-01_L1.docx", round.FileName);
        Assert.Equal("TC-M06_PJ-MS_MV-01_ChuaTrinh.docx", next.FileName);
        var printed = SlipText(round.Content);
        Assert.Contains("PJ-MS/TC-M06/MV-01 (lần 1)", printed);
        Assert.Contains("Chủ đầu tư PJ-MS", printed);
        Assert.Contains("C – Theo TCVN", printed);
        var toSend = SlipText(next.Content);
        Assert.Contains("A – Theo TCVN", toSend);
        Assert.DoesNotContain("B – Theo TCVN", toSend);
        Assert.Null(await register.ExportSlipAsync(_projectId, row.Id, 9999, default));
        Assert.Null(await register.ExportSlipAsync(_projectId + 1, row.Id, null, default));
    }

    [Fact]
    public async Task SlipExport_WithoutARound_IsRefused_WhenNothingIsLeftToSend()
    {
        var row = await PassedAsync();

        var error = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            new MaterialSampleRegisterExportService(_db).ExportSlipAsync(_projectId, row.Id, null, default));

        Assert.Equal(MaterialSampleCodes.StatusInvalid, error.Code);
    }

    private static string SlipText(byte[] content)
    {
        using var stream = new MemoryStream(content);
        using var document = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(stream, false);
        Assert.Empty(new OpenXmlValidator().Validate(document));
        return document.MainDocumentPart!.Document!.InnerText;
    }

    /// <summary>A on STEEL-01 failed, B on STEEL-01 passed, C on CON-01 passed with comments.</summary>
    private async Task<MaterialSampleResponse> MixedAnswerAsync()
    {
        var row = await _sut.CreateAsync(_projectId, new()
        {
            Lines = [Line("A", [_lineSteel]), Line("B", [_lineSteel]), Line("C", [_lineConcrete])],
        }, Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        var result = Result(row, "Failed", "Fix");
        result.Results![1].Result = "Passed";
        result.Results[2].Result = "PassedWithComments";
        return (await _sut.RecordResultAsync(_projectId, row.Id, result, Pm, default))!;
    }

    [Fact]
    public async Task Results_MustCoverPendingLinesExactlyOnce_BeforeStorage()
    {
        var row = await _sut.CreateAsync(_projectId, new() { Lines = [Line("A"), Line("B")] }, Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        var request = Result(row, "Passed", null);
        var answers = request.Results!;
        request.Results = [];
        await AssertErrorAsync(request, MaterialSampleCodes.FieldRequired, "results", row.Id);
        request.Results = [answers[1]];
        await AssertErrorAsync(request, MaterialSampleCodes.ResultInvalid, "results", row.Id);
        request.Results = [answers[1], answers[1]];
        await AssertErrorAsync(request, MaterialSampleCodes.ResultInvalid, "results[1].roundLineId", row.Id);
        request.Results = [answers[1], answers[0], new() { RoundLineId = "9999", Result = "Passed" }];
        await AssertErrorAsync(request, MaterialSampleCodes.ResultInvalid, "results[2].roundLineId", row.Id);
        request.Results = answers;
        answers[1].Comment = new string('a', 2001);
        await AssertErrorAsync(request, MaterialSampleCodes.FieldInvalid, "results[1].comment", row.Id);
        _storage.Verify(x => x.StoreAsync(It.IsAny<IFormFile>(), BusinessDocumentArea.MaterialSamples, default), Times.Once);
        Assert.All((await _sut.GetAsync(_projectId, row.Id, default))!.Rounds[0].Lines, x => Assert.Null(x.Result));
    }

    [Fact]
    public async Task Legacy_MissingPlanAllowsSubmission_AndMissingSnapshotCodeAllowsReply()
    {
        var row = await _sut.CreateAsync(_projectId, Details("A"), Site, default);
        (await _db.MaterialSampleLines.SingleAsync()).PlannedSubmitDate = null;
        await _db.SaveChangesAsync();
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        Assert.Null(row.Rounds[0].Lines[0].PlannedSubmitDate);
        (await _db.MaterialSampleRoundLines.SingleAsync()).MaterialCode = null;
        await _db.SaveChangesAsync();
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default))!;
        Assert.Null(row.Rounds[0].Lines[0].MaterialCode);
        Assert.Equal("Passed", row.Status);
    }

    [Fact]
    public async Task Result_RecordsTheCodeTheRecipientChose_OnRoundAndSlip()
    {
        var details = Details("A");
        details.Lines![0].MaterialCode = null;
        var row = await _sut.CreateAsync(_projectId, details, Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        var request = Result(row, "Passed", null);
        request.Results![0].MaterialCode = " G05 ";

        row = (await _sut.RecordResultAsync(_projectId, row.Id, request, Pm, default))!;

        Assert.Equal("G05", row.Rounds[0].Lines[0].MaterialCode);
        Assert.Equal("G05", row.Lines[0].MaterialCode);
    }

    [Theory]
    [InlineData("G01", "Passed", 3)]
    [InlineData(null, "Failed", 3)]
    [InlineData(null, "Passed", 101)]
    public async Task Result_RefusesAMisplacedOrTooLongCode(string? submitted, string result, int length)
    {
        var details = Details("A");
        details.Lines![0].MaterialCode = submitted;
        var row = await _sut.CreateAsync(_projectId, details, Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        var request = Result(row, result, result == "Passed" ? null : "Ý kiến");
        request.Results![0].MaterialCode = new string('x', length);

        await AssertErrorAsync(request, MaterialSampleCodes.FieldInvalid, "results[0].materialCode", row.Id);
    }

    [Fact]
    public async Task FailedResultSave_DeletesOnlyTheNewConfirmation()
    {
        var row = await SubmittedAsync();
        _db.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default));
        Assert.Single(_deleted);
        _db.ChangeTracker.Clear();
        Assert.Null((await _sut.GetAsync(_projectId, row.Id, default))!.Rounds[0].Confirmation);
    }

    [Fact]
    public async Task SubmitFailResubmitPass_KeepsTwoRoundsEachWithItsOwnSnapshotFilesAndResult()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel]), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 3), Site, default))!;
        Assert.Equal("Submitted", row.Status);
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Failed", "Xuất xứ không đúng hồ sơ thầu"), Pm, default))!;
        Assert.Equal("Failed", row.Status);

        // BCH changes the brand after the failed answer and submits again.
        var edit = Details("Thép D16", [_lineSteel]);
        edit.Lines![0].Brand = "Pomina";
        edit.Lines![0].Id = row.Lines[0].Id.ToString();
        edit.RowVersion = row.RowVersion;
        row = (await _sut.UpdateAsync(_projectId, row.Id, edit, default))!;
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 2), Site, default))!;
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default))!;

        Assert.Equal("Passed", row.Status);
        Assert.Equal([1, 2], row.Rounds.Select(x => x.Round));
        Assert.Equal(["Hòa Phát", "Pomina"], row.Rounds.Select(x => x.Lines[0].Brand));
        Assert.Equal([3, 2], row.Rounds.Select(x => x.Files.Count));
        Assert.Equal(["Failed", "Passed"], row.Rounds.Select(x => x.Result));
        Assert.Equal("Xuất xứ không đúng hồ sơ thầu", row.Rounds[0].Lines[0].ResultComment);
        Assert.All(row.Rounds, x => Assert.NotNull(x.Confirmation));
        Assert.All(row.Rounds, x => Assert.Equal("STEEL-01", x.Lines[0].BoqItemCodes));
        Assert.All(row.Rounds, x => Assert.NotNull(x.ResultRecordedAt));
    }

    [Fact]
    public async Task APassedSlip_IsFinal_AndCannotBeEditedOrSubmittedAgain()
    {
        var row = await PassedAsync();

        var change = Details("Khác");
        change.RowVersion = row.RowVersion;
        var edit = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.UpdateAsync(_projectId, row.Id, change, default));
        var submit = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default));
        var cancel = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CancelAsync(_projectId, row.Id, new() { Reason = "Nhầm", RowVersion = row.RowVersion }, Site, default));

        Assert.All(new[] { edit, submit, cancel }, x => Assert.Equal(MaterialSampleCodes.StatusInvalid, x.Code));
    }

    [Fact]
    public async Task APassedWithCommentsSlip_NeedsTheOpinion()
    {
        var row = await SubmittedAsync();

        var missing = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.RecordResultAsync(_projectId, row.Id, Result(row, "PassedWithComments", null), Pm, default));
        Assert.Equal(MaterialSampleCodes.FieldRequired, missing.Code);
        Assert.Equal("results[0].comment", missing.Field);

        var done = await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "PassedWithComments", "Dùng đúng lô đã trình"), Pm, default);
        Assert.Equal("PassedWithComments", done!.Status);
    }

    [Fact]
    public async Task RecordResult_NeedsDateAndConfirmationFile_AndReportsTheMissingField()
    {
        var row = await SubmittedAsync();

        var noFile = Result(row, "Passed", null);
        noFile.Confirmation = null;
        var noDate = Result(row, "Passed", null);
        noDate.ResultDate = null;
        var future = Result(row, "Passed", null);
        future.ResultDate = _today.AddDays(1).ToString("yyyy-MM-dd");
        var before = Result(row, "Passed", null);
        before.ResultDate = _today.AddDays(-30).ToString("yyyy-MM-dd");
        var badFormat = Result(row, "Passed", null);
        badFormat.ResultDate = "31/12/2026";
        var badResult = Result(row, "Maybe", null);

        await AssertErrorAsync(noFile, MaterialSampleCodes.FileRequired, "confirmation", row.Id);
        await AssertErrorAsync(noDate, MaterialSampleCodes.FieldRequired, "resultDate", row.Id);
        await AssertErrorAsync(future, MaterialSampleCodes.DateInvalid, "resultDate", row.Id);
        await AssertErrorAsync(before, MaterialSampleCodes.DateInvalid, "resultDate", row.Id);
        await AssertErrorAsync(badFormat, MaterialSampleCodes.DateInvalid, "resultDate", row.Id);
        await AssertErrorAsync(badResult, MaterialSampleCodes.ResultInvalid, "results[0].result", row.Id);
        Assert.Equal("Submitted", (await _sut.GetAsync(_projectId, row.Id, default))!.Status);
    }

    [Fact]
    public async Task RecordResult_OnlyFromSubmitted()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);

        await AssertErrorAsync(Result(row, "Passed", null), MaterialSampleCodes.StatusInvalid, null, row.Id);
    }

    [Fact]
    public async Task Submit_ChecksTheFilesTheDatesAndTheRecipient()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);

        var none = Submit(row, 0);
        var tooMany = Submit(row, MaterialSampleService.MaxFilesPerRound + 1);
        var noRecipient = Submit(row, 1);
        noRecipient.Recipient = "Nhà thầu";
        var needBefore = Submit(row, 1);
        needBefore.NeedByDate = _today.AddDays(-1).ToString("yyyy-MM-dd");
        var future = Submit(row, 1);
        future.SubmittedDate = _today.AddDays(1).ToString("yyyy-MM-dd");
        var badDate = Submit(row, 1);
        badDate.NeedByDate = "soon";

        foreach (var (request, code, field) in new[]
        {
            (none, MaterialSampleCodes.FileRequired, "files"),
            (tooMany, MaterialSampleCodes.FileLimit, "files"),
            (noRecipient, MaterialSampleCodes.RecipientInvalid, "recipient"),
            (needBefore, MaterialSampleCodes.DateInvalid, "needByDate"),
            (future, MaterialSampleCodes.DateInvalid, "submittedDate"),
            (badDate, MaterialSampleCodes.DateInvalid, "needByDate"),
        })
        {
            var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.SubmitAsync(_projectId, row.Id, request, Site, default));
            Assert.Equal((code, field), (error.Code, error.Field));
        }
        Assert.Equal("Draft", (await _sut.GetAsync(_projectId, row.Id, default))!.Status);
        Assert.Empty((await _sut.GetAsync(_projectId, row.Id, default))!.Rounds);

        var ok = await _sut.SubmitAsync(_projectId, row.Id, Submit(row, MaterialSampleService.MaxFilesPerRound), Site, default);
        Assert.Equal(MaterialSampleService.MaxFilesPerRound, ok!.Rounds[0].Files.Count);
    }

    [Fact]
    public async Task Cancel_OnlyADraft_AndNeedsAReason()
    {
        var draft = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        var submitted = await SubmittedAsync();

        var noReason = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.CancelAsync(_projectId, draft.Id, new() { Reason = " ", RowVersion = draft.RowVersion }, Site, default));
        var late = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.CancelAsync(_projectId, submitted.Id, new() { Reason = "Nhầm", RowVersion = submitted.RowVersion }, Site, default));
        var cancelled = await _sut.CancelAsync(_projectId, draft.Id, new() { Reason = "Lập nhầm", RowVersion = draft.RowVersion }, Site, default);

        Assert.Equal(MaterialSampleCodes.FieldRequired, noReason.Code);
        Assert.Equal(MaterialSampleCodes.StatusInvalid, late.Code);
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.Equal("Lập nhầm", cancelled.CancelReason);
        Assert.Single(await _sut.ListAsync(_projectId, default), x => x.Id == draft.Id);
    }

    [Fact]
    public async Task EditingAFailedSlip_KeepsTheLinesAlreadyLinked_WhenANewBoqIsApproved()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel]), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Failed", "Sai hãng"), Pm, default))!;
        var newer = await AddRevisionAsync(ProjectBoqRevisionStatus.Approved, "STEEL-01", approvedAt: DateTime.UtcNow.AddMinutes(5));

        var edit = Details("Thép D16", [_lineSteel]);
        edit.Lines![0].Id = row.Lines[0].Id.ToString();
        edit.RowVersion = row.RowVersion;
        var kept = await _sut.UpdateAsync(_projectId, row.Id, edit, default);
        edit = Details("Thép D16", [_lineSteel, newer]);
        edit.Lines![0].Id = row.Lines[0].Id.ToString();
        edit.RowVersion = kept!.RowVersion;
        var added = await _sut.UpdateAsync(_projectId, row.Id, edit, default);

        Assert.Single(kept.Lines[0].BoqLines);
        Assert.Equal(2, added!.Lines[0].BoqLines.Count);
        var warnings = await MaterialSampleWarnings.ForItemsAsync(_db, [(_projectId, "STEEL-01")], default);
        var warning = Assert.Single(warnings[(_projectId, "STEEL-01")]);
        Assert.Equal(row.Lines[0].Id, warning.LineId);
        Assert.Equal("Failed", warning.LatestResult);
        // An older revision's line is still refused when it is new to the slip.
        edit = Details("Thép D16", [_lineSteel, newer, _lineConcrete]);
        edit.Lines![0].Id = row.Lines[0].Id.ToString();
        edit.RowVersion = added.RowVersion;
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.UpdateAsync(_projectId, row.Id, edit, default));
        Assert.Equal(MaterialSampleCodes.BoqLineInvalid, error.Code);
    }

    [Fact]
    public async Task EditingAFailedSlip_KeepsTheNeedByDateAndTheLinkedLines_WhenTheRequestSendsNeitherAgain()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel]), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        var needBy = row.NeedByDate;
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Failed", "Sai hãng"), Pm, default))!;

        var edit = Details("Thép D16 đổi hãng");
        edit.Lines![0].BoqLineIds = null;
        edit.Lines![0].Id = row.Lines[0].Id.ToString();
        edit.RowVersion = row.RowVersion;
        var edited = await _sut.UpdateAsync(_projectId, row.Id, edit, default);

        Assert.NotNull(needBy);
        Assert.Equal(needBy, edited!.NeedByDate);
        Assert.Single(edited.Lines[0].BoqLines);
        Assert.Equal("Thép D16 đổi hãng", edited.Lines[0].Name);
    }

    [Fact]
    public async Task ASaveFailure_RemovesTheFilesJustStored_AndLeavesTheSlipUnchanged()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        _db.Fail = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.SubmitAsync(_projectId, row.Id, Submit(row, 3), Site, default));

        Assert.Equal(3, _deleted.Count);
        _db.Fail = false;
        _db.ChangeTracker.Clear();
        var after = await _sut.GetAsync(_projectId, row.Id, default);
        Assert.Equal("Draft", after!.Status);
        Assert.Empty(after.Rounds);
    }

    [Fact]
    public async Task AClosedProject_IsReadOnly()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        (await _db.OperationalProjects.SingleAsync(x => x.Id == _projectId)).Status = OperationalProjectStatus.Completed;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default));
        var create = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, Details("Khác"), Site, default));

        Assert.Equal(MaterialSampleCodes.ProjectClosed, error.Code);
        Assert.Equal(MaterialSampleCodes.ProjectClosed, create.Code);
        Assert.NotNull(await _sut.GetAsync(_projectId, row.Id, default));
    }

    [Theory]
    [InlineData(MaterialSampleStatus.Submitted, 3, 3)]
    [InlineData(MaterialSampleStatus.Submitted, 0, 0)]
    [InlineData(MaterialSampleStatus.Submitted, -2, 0)]
    [InlineData(MaterialSampleStatus.Draft, 3, 0)]
    [InlineData(MaterialSampleStatus.Passed, 3, 0)]
    [InlineData(MaterialSampleStatus.PassedWithComments, 3, 0)]
    [InlineData(MaterialSampleStatus.Failed, 3, 0)]
    [InlineData(MaterialSampleStatus.Cancelled, 3, 0)]
    public void LateDays_OnlyForASubmittedSlipPastItsDate(MaterialSampleStatus status, int daysAgo, int expected)
    {
        var today = new DateTime(2026, 12, 7);

        Assert.Equal(expected, MaterialSampleService.LateDays(status, today.AddDays(-daysAgo), today));
    }

    [Fact]
    public async Task ASubmittedSlipPastItsDate_ShowsTheDaysLate()
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16"), Site, default);
        var submit = Submit(row, 1);
        submit.SubmittedDate = _today.AddDays(-9).ToString("yyyy-MM-dd");
        submit.NeedByDate = _today.AddDays(-4).ToString("yyyy-MM-dd");
        row = (await _sut.SubmitAsync(_projectId, row.Id, submit, Site, default))!;

        Assert.Equal(4, row.LateDays);
    }

    [Fact]
    public async Task Files_OpenOnlyThroughTheirOwnRoundSlipAndProject()
    {
        _storage.Setup(x => x.GetContent(BusinessDocumentArea.MaterialSamples, It.IsAny<string>()))
            .Returns((BusinessDocumentArea _, string name) => new ManagedDocumentContent($"C:/files/{name}", name, "application/pdf"));
        var row = await SubmittedAsync();
        var round = row.Rounds[0];
        var other = await _sut.CreateAsync(_projectId, Details("Gạch men"), Site, default);
        other = (await _sut.SubmitAsync(_projectId, other.Id, Submit(other, 1), Site, default))!;
        var otherProject = await AddProjectAsync("PJ-OTHER");

        Assert.NotNull(await _sut.GetFileAsync(_projectId, row.Id, round.Id, round.Files[0].Id, default));
        Assert.Null(await _sut.GetFileAsync(_projectId, other.Id, round.Id, round.Files[0].Id, default));
        Assert.Null(await _sut.GetFileAsync(_projectId, row.Id, other.Rounds[0].Id, round.Files[0].Id, default));
        Assert.Null(await _sut.GetFileAsync(otherProject, row.Id, round.Id, round.Files[0].Id, default));
        Assert.Null(await _sut.GetConfirmationAsync(_projectId, row.Id, round.Id, default));
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default))!;
        Assert.NotNull(await _sut.GetConfirmationAsync(_projectId, row.Id, round.Id, default));
        Assert.Null(await _sut.GetConfirmationAsync(otherProject, row.Id, round.Id, default));
    }

    [Fact]
    public async Task Warnings_AnItemWithASlipThatIsNotApproved_IsWarned_AndAPassedOrUnknownItemIsNot()
    {
        var failed = await SlipAsync("Thép D16", [_lineSteel], "Failed");
        await SlipAsync("Xi măng", [_lineConcrete], "Passed");
        var other = await AddRevisionAsync(ProjectBoqRevisionStatus.Draft, "FREE-01");

        var found = await MaterialSampleWarnings.ForItemsAsync(_db,
            [(_projectId, "STEEL-01"), (_projectId, "CON-01"), (_projectId, "FREE-01"), (_projectId, "NO-SLIP")], default);

        Assert.Equal(["STEEL-01"], found.Keys.Select(x => x.ItemCode));
        var warning = Assert.Single(found[(_projectId, "STEEL-01")]);
        Assert.Equal((failed.Id, "MV-01", "Thép D16", "Failed"), (warning.SampleId, warning.Code, warning.Name, warning.Status));
        Assert.NotEqual(0, other);
    }

    [Fact]
    public async Task Warnings_ADraftCounts_ACancelledSlipDoesNot_AndOnePassedSlipClearsTheItem()
    {
        var draft = await _sut.CreateAsync(_projectId, Details("Thép A", [_lineSteel]), Site, default);
        var cancelled = await _sut.CreateAsync(_projectId, Details("Thép B", [_lineConcrete]), Site, default);
        await _sut.CancelAsync(_projectId, cancelled.Id, new() { Reason = "Nhầm", RowVersion = cancelled.RowVersion }, Site, default);

        var found = await MaterialSampleWarnings.ForItemsAsync(_db, [(_projectId, "STEEL-01"), (_projectId, "CON-01")], default);

        Assert.Equal(["STEEL-01"], found.Keys.Select(x => x.ItemCode));
        Assert.Equal("Draft", found[(_projectId, "STEEL-01")][0].Status);

        // A second slip for the same item passes: the item is clear even though the first is still a draft.
        await SlipAsync("Thép C", [_lineSteel], "PassedWithComments");
        Assert.Empty(await MaterialSampleWarnings.ForItemsAsync(_db, [(_projectId, "STEEL-01")], default));
        Assert.NotEqual(0, draft.Id);
    }

    [Fact]
    public async Task Warnings_FollowTheItemCodeAcrossBoqRevisions_ForAWholeBatch()
    {
        await SlipAsync("Thép D16", [_lineSteel], "Failed");
        var newer = await AddRevisionAsync(ProjectBoqRevisionStatus.Approved, "STEEL-01", approvedAt: DateTime.UtcNow.AddMinutes(5));

        // Two requests on two revisions of the same item, asked together: both are warned.
        var found = await MaterialSampleWarnings.ForItemsAsync(_db, [(_projectId, "STEEL-01"), (_projectId, "STEEL-01")], default);

        Assert.Single(found);
        Assert.NotEqual(0, newer);
    }

    [Fact]
    public async Task Reminder_SendsOneNotificationToTheCreator_OnTheFirstLateDay_AndNeverAgain()
    {
        var row = await _sut.CreateAsync(_projectId, new() { Lines = [Line("A"), Line("B")] }, Site, default);
        var submit = Submit(row, 1);
        submit.SubmittedDate = _today.AddDays(-5).ToString("yyyy-MM-dd");
        submit.NeedByDate = _today.AddDays(-2).ToString("yyyy-MM-dd");
        row = (await _sut.SubmitAsync(_projectId, row.Id, submit, Site, default))!;
        var sut = Reminder();

        await sut.SendOverdueAsync(default);
        await sut.SendOverdueAsync(default);

        VerifyReminded(Site, Times.Once());
        _notifications.Verify(x => x.NotifyFromTemplateAsync(Site, MaterialSampleReminderService.TemplateCode,
            It.Is<IDictionary<string, string>>(values => values["name"] == "A (+1)"), nameof(MaterialSample),
            row.Id, It.IsAny<string?>(), It.IsAny<string>()), Times.Once);
        Assert.Single(_db.CrmDueReminders.Where(x => x.Kind == CrmDueReminderKinds.MaterialSampleOverdue && x.EntityId == row.Rounds[0].Id));
    }

    [Fact]
    public async Task Reminder_SkipsASlipThatIsNotLateOrNotWaiting()
    {
        await SubmittedAsync(needByDaysAgo: -3);
        var answered = await SubmittedAsync(needByDaysAgo: 2);
        await _sut.RecordResultAsync(_projectId, answered.Id, Result(answered, "Passed", null), Pm, default);
        var draft = await _sut.CreateAsync(_projectId, Details("Gạch men"), Site, default);

        await Reminder().SendOverdueAsync(default);

        VerifyReminded(It.IsAny<int>(), Times.Never());
        Assert.NotEqual(0, draft.Id);
    }

    [Fact]
    public async Task Reminder_SkipsACreatorWhoCanNoLongerOpenTheSlip()
    {
        await SubmittedAsync(needByDaysAgo: 2);
        _permissions.Setup(x => x.HasAsync(Site, MaterialSampleReminderService.ViewPermission, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Reminder().SendOverdueAsync(default);

        VerifyReminded(It.IsAny<int>(), Times.Never());
        Assert.Empty(_db.CrmDueReminders);
    }

    [Fact]
    public async Task Reminder_SendsAgainForANewRound_AfterAFailedAnswer()
    {
        var row = await SubmittedAsync(needByDaysAgo: 2);
        await Reminder().SendOverdueAsync(default);
        row = (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Failed", "Sai hãng"), Pm, default))!;
        var again = Submit(row, 1);
        again.SubmittedDate = _today.AddDays(-5).ToString("yyyy-MM-dd");
        again.NeedByDate = _today.AddDays(-1).ToString("yyyy-MM-dd");
        await _sut.SubmitAsync(_projectId, row.Id, again, Site, default);

        await Reminder().SendOverdueAsync(default);

        VerifyReminded(Site, Times.Exactly(2));
    }

    [Fact]
    public async Task Reminder_StillSucceeds_WhenTheNotificationFails()
    {
        await SubmittedAsync(needByDaysAgo: 2);
        _notifications.Setup(x => x.NotifyFromTemplateAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>())).ThrowsAsync(new InvalidOperationException("down"));

        await Reminder().SendOverdueAsync(default);

        Assert.Single(_db.CrmDueReminders);
    }

    [Theory]
    [InlineData(null, null, MaterialSampleCodes.FieldRequired, "plannedSubmitDate")]
    [InlineData(null, "31/12/2026", MaterialSampleCodes.DateInvalid, "plannedSubmitDate")]
    [InlineData("2026-02-30", "2026-12-31", MaterialSampleCodes.DateInvalid, "contractStartDate")]
    public async Task Create_RejectsMissingPlanOrInvalidScheduleDates(string? start, string? planned, string code, string field)
    {
        var details = Details("Thép D16");
        details.Lines![0].ContractStartDate = start;
        details.Lines![0].PlannedSubmitDate = planned;

        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.CreateAsync(_projectId, details, Site, default));

        Assert.Equal((code, $"lines[0].{field}"), (error.Code, error.Field));
        Assert.Empty(_db.MaterialSamples);
    }

    [Fact]
    public async Task Create_AllowsNoContractStartDate()
    {
        var details = Details("Thép D16");
        details.Lines![0].ContractStartDate = null;

        var created = await _sut.CreateAsync(_projectId, details, Site, default);

        Assert.Null(created.Lines[0].ContractStartDate);
        Assert.Equal(new DateOnly(2026, 1, 10), created.Lines[0].PlannedSubmitDate);
    }

    [Fact]
    public async Task RegisterExport_AsWord_IsAValidLandscapeForm_WithTheSameRowsAndFooter()
    {
        await SubmittedAsync();

        var export = await new MaterialSampleRegisterExportService(_db)
            .ExportAsync(_projectId, default, MaterialSampleRegisterFormat.Docx);

        Assert.EndsWith(".docx", export.FileName);
        Assert.Equal(MaterialSampleRegisterExportService.WordContentType, export.ContentType);
        using var document = WordprocessingDocument.Open(new MemoryStream(export.Content), false);
        Assert.Empty(new OpenXmlValidator().Validate(document));
        var body = document.MainDocumentPart!.Document.Body!;
        var rows = body.Descendants<Word.TableRow>().ToList();
        Assert.Equal(3, rows.Count);
        Assert.All(rows.Take(2), row => Assert.NotEmpty(row.Descendants<Word.TableHeader>()));
        Assert.Equal(
            ["MV-01/01", "G01 – Thép D16"],
            rows[2].Elements<Word.TableCell>().Take(2).Select(cell => cell.InnerText));
        Assert.Contains("Số/No: PJ-MS/TC-M05", body.InnerText);
        Assert.Contains("F002", body.InnerText);
        Assert.Equal(
            Word.PageOrientationValues.Landscape, body.Descendants<Word.PageSize>().Single().Orient!.Value);
        var header = document.MainDocumentPart.HeaderParts.Single();
        Assert.Single(header.ImageParts);
        Assert.Equal("TC-M05", header.Header.InnerText);
        var footer = document.MainDocumentPart.FooterParts.Single().Footer;
        Assert.Contains("PJ-MS", footer.InnerText);
        Assert.Contains("TC-M05 Danh mục tiến độ trình duyệt vật liệu", footer.InnerText);
        Assert.Equal(["PAGE", "NUMPAGES"], footer.Descendants<Word.SimpleField>().Select(field => field.Instruction!.Value));
    }

    [Theory]
    [InlineData(MaterialSampleRegisterFormat.Xlsx)]
    [InlineData(MaterialSampleRegisterFormat.Docx)]
    public async Task RegisterExport_SurvivesControlCharactersPastedFromOffice(MaterialSampleRegisterFormat format)
    {
        var details = Details("Thép D16");
        details.Lines![0].MaterialCode = "G\u000101";
        var row = await _sut.CreateAsync(_projectId, details, Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Failed", "Dòng một\vDòng hai\u0001"), Pm, default);

        var export = await new MaterialSampleRegisterExportService(_db).ExportAsync(_projectId, default, format);

        using var stream = new MemoryStream(export.Content);
        if (format == MaterialSampleRegisterFormat.Xlsx)
        {
            using var workbook = new XLWorkbook(stream);
            Assert.Equal("G01 – Thép D16", workbook.Worksheet(1).Cell("B9").GetString());
        }
        else
        {
            using var document = WordprocessingDocument.Open(stream, false);
            Assert.Contains("G01 – Thép D16", document.MainDocumentPart!.Document.Body!.InnerText);
        }
    }

    [Fact]
    public async Task RegisterExport_AsExcel_CarriesTheLogoAndTheFormCodeTopRight()
    {
        var export = await new MaterialSampleRegisterExportService(_db).ExportAsync(_projectId, default);

        using var workbook = new XLWorkbook(new MemoryStream(export.Content));
        var sheet = workbook.Worksheet(1);
        Assert.Single(sheet.Pictures);
        Assert.Contains("TC-M05", sheet.PageSetup.Header.Right.GetText(XLHFOccurrence.OddPages));
    }

    [Fact]
    public async Task RegisterExport_HasTheTcM05Columns_AndOneRowPerRound()
    {
        var failed = await SlipAsync("Thép D16", [_lineSteel], "Failed");
        var renamed = Details("Thép D18", [_lineSteel]);
        renamed.Lines![0].Id = failed.Lines[0].Id.ToString();
        renamed.RowVersion = failed.RowVersion;
        renamed.Lines![0].ContractStartDate = "2026-02-15";
        renamed.Lines![0].PlannedSubmitDate = "2026-02-20";
        var edited = (await _sut.UpdateAsync(_projectId, failed.Id, renamed, default))!;
        await _sut.SubmitAsync(_projectId, edited.Id, Submit(edited, 1), Site, default);
        await _sut.CreateAsync(_projectId, Details("Gạch men"), Site, default);
        var cancelled = await _sut.CreateAsync(_projectId, Details("Sơn lót"), Site, default);
        await _sut.CancelAsync(_projectId, cancelled.Id, new() { Reason = "Nhầm", RowVersion = cancelled.RowVersion }, Site, default);
        await _sut.CreateAsync(await AddProjectAsync("PJ-OTHER"), Details("Vật tư dự án khác"), Site, default);

        var export = await new MaterialSampleRegisterExportService(_db).ExportAsync(_projectId, default);

        Assert.StartsWith("TC-M05_VatLieu_PJ-MS_", export.FileName);
        using var workbook = new XLWorkbook(new MemoryStream(export.Content));
        var sheet = workbook.Worksheet(1);
        string[] Row(int row) => Enumerable.Range(1, 10).Select(column => sheet.Cell(row, column).GetFormattedString()).ToArray();
        var today = _today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var needBy = _today.AddDays(7).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        Assert.Equal(
            ["Số/No", "Công tác/Content", "Ngày khởi công theo tiến độ hợp đồng/Commencement day", "Ngày trình nộp theo kế hoạch/Plan day",
                "Ngày trình nộp thực tế/Practical submitted day", "Ngày yêu cầu xét duyệt/Approval requirement day",
                "Ngày xét duyệt thực tế/Practical approval day", "Ghi chú/Note", "Lần trình", "Trạng thái"],
            Row(8));
        Assert.Equal(["MV-01/01", "G01 – Thép D16", "15/01/2026", "10/01/2026", today, needBy, today, "Ý kiến", "1", "Không đạt"], Row(9));
        Assert.Equal(["MV-01/01", "G01 – Thép D18", "15/02/2026", "20/02/2026", today, needBy, "", "", "2", "Đã trình chủ đầu tư"], Row(10));
        Assert.Equal(["MV-02/01", "G01 – Gạch men", "15/01/2026", "10/01/2026", "", "", "", "", "", "Nháp"], Row(11));
        Assert.Equal("Số/No: PJ-MS/TC-M05", sheet.Cell("A5").GetString());
        Assert.True(sheet.Cell("A12").IsEmpty());
        Assert.Equal("Ghi chú/Note: Điền vào biểu mẫu này tương tự như hướng dẫn trong biểu mẫu F002.", sheet.Cell("A13").GetString());
        Assert.Equal("Filling this form as same as the F002 form", sheet.Cell("A14").GetString());
        Assert.Equal(14, sheet.LastRowUsed()!.RowNumber());

        var page = sheet.PageSetup;
        Assert.Equal(XLPageOrientation.Landscape, page.PageOrientation);
        Assert.Equal(XLPaperSize.A4Paper, page.PaperSize);
        Assert.Equal(1, page.PagesWide);
        Assert.Equal(0, page.PagesTall);
        Assert.Equal(7, page.FirstRowToRepeatAtTop);
        Assert.Equal(8, page.LastRowToRepeatAtTop);
        Assert.Equal("PJ-MS", page.Footer.Left.GetText(XLHFOccurrence.OddPages));
        Assert.Equal("&P / &N", page.Footer.Center.GetText(XLHFOccurrence.OddPages));
        Assert.Equal("TC-M05 Danh mục tiến độ trình duyệt vật liệu", page.Footer.Right.GetText(XLHFOccurrence.OddPages));
    }

    [Fact]
    public async Task RegisterExport_LeavesLegacyScheduleDatesBlank()
    {
        var project = await _db.OperationalProjects.FindAsync(_projectId);
        project!.StartDate = new DateTime(2026, 1, 1);
        _db.MaterialSamples.Add(new MaterialSample
        {
            OperationalProjectId = _projectId,
            Number = 1,
            Lines = [new MaterialSampleLine { LineNumber = 1, Name = "Phiếu nháp cũ" }],
            CreatedByUserId = Site,
        });
        await _db.SaveChangesAsync();

        // A legacy round can still have blank dates after the slip gains them.
        var submitted = await SubmittedAsync();
        var round = await _db.MaterialSampleRoundLines.SingleAsync();
        round.MaterialCode = null;
        round.ContractStartDate = null;
        round.PlannedSubmitDate = null;
        await _db.SaveChangesAsync();

        var export = await new MaterialSampleRegisterExportService(_db).ExportAsync(_projectId, default);

        using var workbook = new XLWorkbook(new MemoryStream(export.Content));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Thép D16", sheet.Cell("B10").GetString());
        Assert.Equal("Nháp", sheet.Cell("J9").GetString());
        Assert.Equal(submitted.Code + "/01", sheet.Cell("A10").GetString());
        Assert.All(new[] { "C9", "D9", "C10", "D10" }, cell => Assert.True(sheet.Cell(cell).IsEmpty()));
    }

    private MaterialSampleReminderService Reminder() => new(_db, _notifications.Object, _permissions.Object, _access.Object,
        NullLogger<MaterialSampleReminderService>.Instance);

    private void VerifyReminded(int user, Times times) => _notifications.Verify(x => x.NotifyFromTemplateAsync(
        user, MaterialSampleReminderService.TemplateCode, It.IsAny<IDictionary<string, string>>(), nameof(MaterialSample),
        It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string>()), times);

    private async Task AssertErrorAsync(MaterialSampleResultRequest request, string code, string? field, int id)
    {
        var error = await Assert.ThrowsAsync<MaterialSampleException>(() => _sut.RecordResultAsync(_projectId, id, request, Pm, default));
        Assert.Equal((code, field), (error.Code, error.Field));
    }

    [Fact]
    public async Task RecordResult_IsRefused_WhenTheProjectClosesWhileTheFileIsStored()
    {
        var row = await SubmittedAsync();
        _storage.Setup(x => x.StoreAsync(It.IsAny<IFormFile?>(), BusinessDocumentArea.MaterialSamples, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                _db.OperationalProjects.Single(item => item.Id == _projectId).Status = OperationalProjectStatus.Completed;
                _db.SaveChanges();
                return new BusinessDocumentUploadResponse { Path = "/files/late.pdf", OriginalFileName = "late.pdf" };
            });

        var error = await Assert.ThrowsAsync<MaterialSampleException>(() =>
            _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default));

        Assert.Equal(MaterialSampleCodes.ProjectClosed, error.Code);
        Assert.Single(_deleted);
    }

    [Fact]
    public async Task Warnings_ALineChangedToAnotherCode_HasNoAnswerYet()
    {
        var row = await SlipAsync("Sơn", [_lineSteel], "Failed");
        var line = Line("Sơn", id: row.Lines[0].Id);
        line.MaterialCode = "G02";
        await _sut.UpdateAsync(_projectId, row.Id, new() { Lines = [line], RowVersion = row.RowVersion }, default);

        var warnings = await MaterialSampleWarnings.ForItemsAsync(_db, [(_projectId, "STEEL-01")], default);

        Assert.Null(Assert.Single(warnings[(_projectId, "STEEL-01")]).LatestResult);
    }

    private async Task<MaterialSampleResponse> SubmittedAsync(int needByDaysAgo = -7)
    {
        var row = await _sut.CreateAsync(_projectId, Details("Thép D16", [_lineSteel]), Site, default);
        var submit = Submit(row, 2);
        submit.SubmittedDate = _today.AddDays(-10).ToString("yyyy-MM-dd");
        submit.NeedByDate = _today.AddDays(-needByDaysAgo).ToString("yyyy-MM-dd");
        return (await _sut.SubmitAsync(_projectId, row.Id, submit, Site, default))!;
    }

    private async Task<MaterialSampleResponse> PassedAsync()
    {
        var row = await SubmittedAsync();
        return (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, "Passed", null), Pm, default))!;
    }

    /// <summary>A slip taken through to the given result (Passed, PassedWithComments or Failed).</summary>
    private async Task<MaterialSampleResponse> SlipAsync(string name, List<int> lines, string result)
    {
        var row = await _sut.CreateAsync(_projectId, Details(name, lines), Site, default);
        row = (await _sut.SubmitAsync(_projectId, row.Id, Submit(row, 1), Site, default))!;
        return (await _sut.RecordResultAsync(_projectId, row.Id, Result(row, result, result == "Passed" ? null : "Ý kiến"), Pm, default))!;
    }

    private static MaterialSampleUpsertRequest Details(string name, List<int>? lines = null) =>
        new() { Lines = [Line(name, lines)] };

    private static MaterialSampleLineRequest Line(string name, List<int>? lines = null, int? id = null) => new()
    {
        Id = id?.ToString(),
        MaterialCode = "G01",
        Name = name,
        Specification = "Theo TCVN",
        Brand = "Hòa Phát",
        Origin = "Việt Nam",
        Supplier = "Công ty Vật tư Sài Gòn",
        UsageLocation = "Móng M1",
        ContractStartDate = "2026-01-15",
        PlannedSubmitDate = "2026-01-10",
        BoqLineIds = lines?.ConvertAll(x => x.ToString()),
    };

    private MaterialSampleSubmitRequest Submit(MaterialSampleResponse row, int files) => new()
    {
        SubmittedDate = _today.ToString("yyyy-MM-dd"),
        Recipient = "Owner",
        NeedByDate = _today.AddDays(7).ToString("yyyy-MM-dd"),
        Files = Enumerable.Range(1, files).Select(i => FileOf($"mau-{i}.jpg")).ToList(),
        RowVersion = row.RowVersion,
    };

    private MaterialSampleResultRequest Result(MaterialSampleResponse row, string result, string? comment) => new()
    {
        Results = row.Rounds.LastOrDefault()?.Lines.Select(line => new MaterialSampleLineResultRequest
        {
            RoundLineId = line.Id.ToString(),
            Result = result,
            Comment = comment,
        }).ToList(),
        ResultDate = _today.ToString("yyyy-MM-dd"),
        Confirmation = FileOf("xac-nhan-cdt.pdf"),
        RowVersion = row.RowVersion,
    };

    private static IFormFile FileOf(string name)
    {
        var file = new Mock<IFormFile>();
        file.SetupGet(x => x.FileName).Returns(name);
        file.SetupGet(x => x.Length).Returns(1024);
        return file.Object;
    }

    private async Task<int> AddProjectAsync(string code)
    {
        var customer = new Customer { Name = $"Chủ đầu tư {code}", Type = CustomerType.Company, SourceCode = "referral" };
        var project = new OperationalProject { Code = code, Name = "Dự án", Customer = customer, ProjectManagerUserId = Pm };
        _db.OperationalProjects.Add(project);
        await _db.SaveChangesAsync();
        return project.Id;
    }

    private async Task<int> AddRevisionAsync(ProjectBoqRevisionStatus status, string itemCode, int? projectId = null, DateTime? approvedAt = null)
    {
        var revision = new ProjectBoqRevision
        {
            OperationalProjectId = projectId ?? _projectId,
            RevisionNumber = _db.ProjectBoqRevisions.Count(x => x.OperationalProjectId == (projectId ?? _projectId)) + 1,
            Status = status,
            ApprovedAt = status == ProjectBoqRevisionStatus.Approved ? approvedAt ?? DateTime.UtcNow : null,
            PreparedByUserId = Pm,
            Lines = [new ProjectBoqLine { ItemCode = itemCode, Description = $"Dòng {itemCode}", Unit = "cái", ApprovedQuantity = 10, SortOrder = 1 }],
        };
        _db.ProjectBoqRevisions.Add(revision);
        await _db.SaveChangesAsync();
        return revision.Lines[0].Id;
    }

    private void Seed()
    {
        foreach (var id in new[] { Site, Pm, Procurement })
            _db.Users.Add(new ApplicationUser { Id = id, PhoneNumber = $"090000000{id}", FullName = $"User {id}", IsActive = true });
        _db.SaveChanges();
        _projectId = AddProjectAsync("PJ-MS").Result;
        _lineSteel = AddRevisionAsync(ProjectBoqRevisionStatus.Approved, "STEEL-01", approvedAt: DateTime.UtcNow.AddDays(-1)).Result;
        // Same revision cannot hold two lines through the helper, so the concrete line joins the approved revision here.
        var revision = _db.ProjectBoqRevisions.Single(x => x.OperationalProjectId == _projectId);
        var concrete = new ProjectBoqLine { ProjectBoqRevisionId = revision.Id, ItemCode = "CON-01", Description = "Bê tông", Unit = "m3", ApprovedQuantity = 10, SortOrder = 2 };
        _db.ProjectBoqLines.Add(concrete);
        _db.SaveChanges();
        _lineConcrete = concrete.Id;
    }

    /// <summary>An AppDbContext whose saves can be made to fail, to prove a stored file does not stay behind.</summary>
    private sealed class FailingDb(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public bool Fail { get; set; }

        private long _version;

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("The database is unavailable.");
            foreach (var entry in ChangeTracker.Entries<MaterialSample>().Where(x => x.State is EntityState.Added or EntityState.Modified))
                entry.Entity.RowVersion = BitConverter.GetBytes(++_version);
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
    }
}
