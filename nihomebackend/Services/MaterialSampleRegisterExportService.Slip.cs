using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Form TC-M06 (PH-06, "Mẫu trình duyệt vật liệu"). The labels and the request text are the form's own, kept as
/// printed; a box the system holds nothing for stays dotted, to fill in by hand.
/// </summary>
public sealed partial class MaterialSampleRegisterExportService
{
    public const string SlipFormCode = "TC-M06";
    private const string DotLeader = "……………………………………";
    private const string RequestingUnit = "NICON";

    private static readonly (string Header, double Width)[] SlipColumns =
    [
        ("STT", 7),
        ("Cấu kiện/Specification", 43),
        ("Mã vật tư", 15),
        ("Nơi sản xuất (thương hiệu sản phẩm)", 20),
        ("Ghi chú/Note", 15),
    ];

    public async Task<MaterialSampleRegisterExport?> ExportSlipAsync(int projectId, int sampleId, int? roundId, CancellationToken ct)
    {
        var sample = await db.MaterialSamples.AsNoTracking()
            .Include(x => x.Lines)
            .Include(x => x.Rounds).ThenInclude(x => x.Lines)
            .Include(x => x.Rounds).ThenInclude(x => x.Files)
            .Include(x => x.Rounds).ThenInclude(x => x.SubmittedBy)
            .AsSplitQuery()
            .SingleOrDefaultAsync(x => x.Id == sampleId && x.OperationalProjectId == projectId, ct);
        if (sample is null) return null;
        var round = roundId is null ? null : sample.Rounds.SingleOrDefault(x => x.Id == roundId);
        if (roundId is not null && round is null) return null;

        var lines = round is null ? NextLines(sample) : round.Lines.Cast<MaterialSampleLineDetails>().ToList();
        lines = lines.OrderBy(x => x.LineNumber).ToList();
        var project = await db.OperationalProjects.AsNoTracking().Where(x => x.Id == projectId)
            .Select(x => new { x.Code, x.Name, Investor = x.Customer.Name }).SingleAsync(ct);

        var number = $"{project.Code}/{SlipFormCode}/{MaterialSampleService.Code(sample.Number)}" +
            (round is null ? " (chưa trình)" : $" (lần {round.Round})");
        var recipient = round?.Recipient switch
        {
            MaterialSampleRecipient.Owner => "Chủ đầu tư",
            MaterialSampleRecipient.Consultant => "Tư vấn giám sát",
            _ => DotLeader,
        };
        var attachments = round is null || round.Files.Count == 0
            ? DotLeader
            : string.Join("; ", round.Files.OrderBy(x => x.Id).Select(x => Printable(x.FileName)));
        var subject = lines.Count == 0 ? "" : MaterialSampleService.Summary(Printable(lines[0].Name)!, lines.Count);

        var form = new MaterialSampleRegisterForm(
            Title: "MẪU TRÌNH DUYỆT VẬT LIỆU\nMATERIAL EXAMPLE APPROVAL",
            Lines:
            [
                $"Chủ đầu tư/Investor: {Printable(project.Investor)}",
                $"Công trình/Project: {project.Code} - {Printable(project.Name)}",
                $"Đv Tư vấn giám sát/Supervision Consultant unit: {DotLeader}",
                $"Kính gởi/To: {recipient}",
                $"Đơn vị đề nghị/request form: {RequestingUnit}",
                $"Người duyệt/approval by: {DotLeader}",
                $"Người đề nghị/Requester: {(round is null ? DotLeader : Printable(round.SubmittedBy.FullName) ?? DotLeader)}",
                $"Đồng kính gởi/BCC/CC: {DotLeader}",
                $"Ngày trình/Project: {Day(round?.SubmittedDate)}",
                $"Số/No: {number}",
                $"Giới hạn ngày duyệt/deadline of approval: {Day(round?.NeedByDate)}",
                $"CHỦ ĐỀ/Subject: Trình duyệt mẫu {subject}",
                "Chọn và ghi thông tin:",
                $"      Quý công ty vui lòng chọn/please choose {DotLeader} to {DotLeader}",
                $"Theo/Follow {DotLeader} (có liên quan đến sự phối màu của công trình/relating to the tone value of construction).",
                "     Và vui lòng điền thông tin chọn vào ô trống bên dưới/ Please fulfil the information in the table below:",
                "     Vì tiến độ chung, xin quý công ty vui lòng nhanh chóng thực hiện bước này. Rất mong nhận được sự cộng tác " +
                "của quý công ty./ Because of the general progress, please complete this step in fast. We hope that we will " +
                "have supports from you.",
            ],
            Groups: [],
            Columns: SlipColumns,
            Rows: lines.Select(SlipRow).ToList(),
            ClosingNotes:
            [
                $"Tài liệu đính kèm/Attachment: {attachments}",
                Signature("Đơn vị đề nghị/Request form"),
                $"Ý kiến khác/other comments:\n{DotLeader}{DotLeader}\n{DotLeader}{DotLeader}",
                // The printed form asks the investor to sign twice.
                Signature("Đại diện chủ đầu tư/representative of investor"),
                Signature("Đại diện chủ đầu tư/representative of investor"),
                // The printed form repeats the investor in Vietnamese on this row; its English says contractor.
                Signature("Đại diện nhà thầu/representative of contractor"),
            ],
            ProjectCode: project.Code,
            FooterTitle: $"{SlipFormCode} Mẫu trình duyệt vật liệu",
            FormCode: SlipFormCode,
            Portrait: true);

        var fileName = $"{SlipFormCode}_{project.Code}_{MaterialSampleService.Code(sample.Number)}" +
            $"{(round is null ? "_ChuaTrinh" : $"_L{round.Round}")}.docx";
        return new MaterialSampleRegisterExport(MaterialSampleRegisterWord.Render(form), fileName, WordContentType);
    }

    private static List<MaterialSampleLineDetails> NextLines(MaterialSample sample)
    {
        if (sample.Status is not (MaterialSampleStatus.Draft or MaterialSampleStatus.Failed))
            throw new MaterialSampleException(MaterialSampleCodes.StatusInvalid,
                "Phiếu này không còn dòng chờ trình. Tải phiếu của một lần trình.");
        var latest = MaterialSampleApproval.LatestAnswers(sample.Rounds);
        var lines = sample.Lines.Where(x => !MaterialSampleApproval.IsPassed(x, latest))
            .Cast<MaterialSampleLineDetails>().ToList();
        return lines.Count > 0
            ? lines
            : throw new MaterialSampleException(MaterialSampleCodes.NothingToSubmit,
                "Mọi dòng vật tư đã đạt. Mở Sửa phiếu rồi lưu để hoàn tất phiếu.");
    }

    private static object?[] SlipRow(MaterialSampleLineDetails line) =>
    [
        line.LineNumber,
        $"{Printable(line.Name)} – {Printable(line.Specification)}\nVị trí: {Printable(line.UsageLocation)}",
        Printable(line.MaterialCode),
        $"{Printable(line.Brand)} – {Printable(line.Origin)}",
        Printable(line.Note),
    ];

    private static string Signature(string signer) =>
        $"\n{signer}: {DotLeader}     Chữ ký/Signature: {DotLeader}     Ngày/Date: …/…/20…\n\n";

    private static string Day(DateTime? date) => date?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? DotLeader;
}
