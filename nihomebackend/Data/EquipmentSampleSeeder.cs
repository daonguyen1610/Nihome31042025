using NihomeBackend.Models;
using NihomeBackend.Services;

namespace NihomeBackend.Data;

/// <summary>
/// Development-only machines (#524): one normal, one being repaired, one overdue instrument waiting for a receipt and one
/// no longer used. Nothing is added once any machine exists.
/// </summary>
public static class EquipmentSampleSeeder
{
    private const string WarehousePhone = "0911000008";
    private const string SiteCommanderPhone = "0911000019";
    private const string ProcurementPhone = "0911000016";

    public static void Seed(AppDbContext db)
    {
        if (db.Equipment.Any()) return;
        var warehouse = UserId(db, WarehousePhone);
        var siteCommander = UserId(db, SiteCommanderPhone);
        var procurement = UserId(db, ProcurementPhone);
        var siteId = db.OperationalProjects.Where(x => x.Status == OperationalProjectStatus.Active)
            .OrderBy(x => x.Id).Select(x => (int?)x.Id).FirstOrDefault();
        if (warehouse is not int keeper || siteCommander is not int commander || procurement is not int buyer || siteId is not int site) return;

        var today = DateOnly.FromDateTime(DisplaySettings.TodayIn(DisplaySettings.ResolveTimeZone(
            db.SiteSettings.Select(x => x.DisplayTimeZoneId).FirstOrDefault())));
        var generator = Machine("MTC-001", "Máy phát điện 20kVA", EquipmentKind.Machinery, keeper, keeper, 6, today.AddDays(90));
        var mixer = Machine("MTC-002", "Máy trộn bê tông 350L", EquipmentKind.Machinery, commander, keeper, 6, today.AddDays(5));
        mixer.CurrentProjectId = site;
        mixer.Status = EquipmentStatus.InService;
        var totalStation = Machine("TD-001", "Máy toàn đạc Leica TS07", EquipmentKind.Surveying, keeper, keeper, 12, today.AddDays(-10));
        var drill = Machine("CC-001", "Máy khoan bê tông cầm tay", EquipmentKind.Tool, keeper, keeper, null, null);
        drill.Status = EquipmentStatus.Retired;
        drill.Condition = "Cháy mô tơ, không sửa được.";
        db.Equipment.AddRange(generator, mixer, totalStation, drill);
        db.SaveChanges();

        db.EquipmentServiceLogs.Add(new EquipmentServiceLog
        {
            EquipmentId = generator.Id,
            Kind = EquipmentServiceKind.Maintenance,
            DoneOn = today.AddDays(-90),
            Note = "Thay nhớt và lọc gió.",
            RecordedByUserId = keeper,
        });
        db.EquipmentServiceRequests.Add(new EquipmentServiceRequest
        {
            EquipmentId = mixer.Id,
            Kind = EquipmentRequestKind.Repair,
            Status = EquipmentRequestStatus.InProgress,
            Description = "Mô tơ kêu to và nóng sau khoảng 30 phút chạy.",
            RequestedByUserId = commander,
            HandlerUserId = buyer,
            AcceptedAt = DateTime.UtcNow,
        });
        db.EquipmentTransfers.Add(new EquipmentTransfer
        {
            EquipmentId = totalStation.Id,
            ToProjectId = site,
            ConfirmerUserId = commander,
            CreatedByUserId = keeper,
            Note = "Gửi theo xe vật tư sáng thứ Hai.",
        });
        db.SaveChanges();
    }

    private static int? UserId(AppDbContext db, string phone) =>
        db.Users.Where(x => x.PhoneNumber == phone && x.IsActive).Select(x => (int?)x.Id).FirstOrDefault();

    private static Equipment Machine(
        string code, string name, EquipmentKind kind, int holder, int createdBy, int? cycleMonths, DateOnly? nextDue)
    {
        return new Equipment
        {
            Code = code,
            Name = name,
            Kind = kind,
            HolderUserId = holder,
            CreatedByUserId = createdBy,
            ServiceCycleMonths = cycleMonths,
            NextServiceDueOn = nextDue,
        };
    }
}
