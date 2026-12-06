using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Data;

public static class DbSeeder
{
    private const string SiteName = "NICON";
    private const string SiteDescription = "Tư vấn thiết kế và thi công trọn gói nhà máy, nhà xưởng và công trình dân dụng.";
    private const string SiteAddress = "92 Đường 56, Phường Bình Trưng, TP. Hồ Chí Minh";
    private const string SiteMapUrl = "https://www.google.com/maps?q=92+%C4%90%C6%B0%E1%BB%9Dng+56%2C+B%C3%ACnh+Tr%C6%B0ng%2C+H%E1%BB%93+Ch%C3%AD+Minh+700000%2C+Vietnam&output=embed";

    /// <summary>
    /// Seed the database with baseline users, RBAC, master-data and content
    /// translations. Development-only business samples are included only when
    /// <paramref name="includeDevelopmentSamples"/> is enabled.
    /// </summary>
    public static void Seed(
        AppDbContext db,
        string? webRootPath = null,
        bool includeDevelopmentSamples = false,
        ILoggerFactory? loggerFactory = null)
    {
        var now = DateTime.UtcNow;

        SeedCanonicalAdminUsers(db);

        if (!db.SiteSettings.Any())
        {
            db.SiteSettings.Add(new SiteSettings
            {
                DisplayTimeZoneId = SiteSettings.DefaultTimeZoneId,
                CurrencyCode = SiteSettings.DefaultCurrencyCode,
                CmScheduleEmailSubjectTemplate = CmScheduleMailService.DefaultSubject,
                CmScheduleEmailBodyTemplate = CmScheduleMailService.DefaultBody,
                SiteName = SiteName,
                SiteDescription = SiteDescription,
                PrimaryEmail = "info@nihome.vn",
                SecondaryEmail = "projects@nihome.vn",
                PrimaryPhone = "028 7300 1976",
                SecondaryPhone = "+84 90 000 2006",
                Address = SiteAddress,
                MapEmbedUrl = SiteMapUrl,
                EnableOtpForRegistration = true,
                EnableOtpForForgotPassword = true,
                OtpEmailSubjectTemplate = EmailTemplateFormatter.DefaultOtpSubject,
                OtpEmailBodyTemplate = EmailTemplateFormatter.DefaultOtpBody,
                NewApplicationEmailSubjectTemplate = NihomeBackend.Services.EmailTemplateFormatter.DefaultNewApplicationSubject,
                NewApplicationEmailBodyTemplate = NihomeBackend.Services.EmailTemplateFormatter.DefaultNewApplicationBody,
                QuoteEmailSubjectTemplate = EmailTemplateFormatter.DefaultQuoteSubject,
                QuoteEmailBodyTemplate = EmailTemplateFormatter.DefaultQuoteBody,
                QuoteApprovalEmailSubjectTemplate = QuoteApprovalEmailTemplates.DefaultSubject,
                QuoteApprovalEmailBodyTemplate = QuoteApprovalEmailTemplates.DefaultBody,
                ContractRenewalEmailSubjectTemplate = ContractReminderTemplates.RenewalSubject,
                ContractRenewalEmailBodyTemplate = ContractReminderTemplates.RenewalBody,
                ContractEndEmailSubjectTemplate = ContractReminderTemplates.EndSubject,
                ContractEndEmailBodyTemplate = ContractReminderTemplates.EndBody,
                WorkPackageApprovalEmailSubjectTemplate = WorkPackageApprovalEmailTemplates.DefaultSubject,
                WorkPackageApprovalEmailBodyTemplate = WorkPackageApprovalEmailTemplates.DefaultBody,
                NotificationEmail = "nihome@nihome.vn",
                CreatedAt = now,
                UpdatedAt = now
            });
            db.SaveChanges();
        }

        var existingSettings = db.SiteSettings.OrderBy(settings => settings.Id).FirstOrDefault();
        if (existingSettings != null)
        {
            var updated = false;

            if (existingSettings.SiteName == "Nihome")
            {
                existingSettings.SiteName = SiteName;
                updated = true;
            }
            if (existingSettings.SiteDescription == "Căn hộ dịch vụ cao cấp - Không gian sống tiện nghi")
            {
                existingSettings.SiteDescription = SiteDescription;
                updated = true;
            }
            if (existingSettings.PrimaryEmail == "nihome@nihome.vn")
            {
                existingSettings.PrimaryEmail = "info@nihome.vn";
                updated = true;
            }
            if (existingSettings.SecondaryEmail == "booking@nihome.vn")
            {
                existingSettings.SecondaryEmail = "projects@nihome.vn";
                updated = true;
            }
            if (existingSettings.PrimaryPhone == "1900 3311")
            {
                existingSettings.PrimaryPhone = "028 7300 1976";
                updated = true;
            }
            if (existingSettings.SecondaryPhone == "+84 987 654 321")
            {
                existingSettings.SecondaryPhone = "+84 90 000 2006";
                updated = true;
            }
            if (existingSettings.Address == "92 Đường 56, Bình Trưng, Hồ Chí Minh 700000, Vietnam")
            {
                existingSettings.Address = SiteAddress;
                updated = true;
            }
            if (string.IsNullOrWhiteSpace(existingSettings.DisplayTimeZoneId))
            {
                existingSettings.DisplayTimeZoneId = SiteSettings.DefaultTimeZoneId;
                updated = true;
            }
            if (string.IsNullOrWhiteSpace(existingSettings.CurrencyCode))
            {
                existingSettings.CurrencyCode = SiteSettings.DefaultCurrencyCode;
                updated = true;
            }
            if (string.IsNullOrWhiteSpace(existingSettings.MapEmbedUrl))
            {
                existingSettings.MapEmbedUrl = SiteMapUrl;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.OtpEmailSubjectTemplate))
            {
                existingSettings.OtpEmailSubjectTemplate = EmailTemplateFormatter.DefaultOtpSubject;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.OtpEmailBodyTemplate) ||
                EmailTemplateFormatter.IsLegacyDefaultOtpBody(existingSettings.OtpEmailBodyTemplate))
            {
                existingSettings.OtpEmailBodyTemplate = EmailTemplateFormatter.DefaultOtpBody;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.NewApplicationEmailSubjectTemplate))
            {
                existingSettings.NewApplicationEmailSubjectTemplate = NihomeBackend.Services.EmailTemplateFormatter.DefaultNewApplicationSubject;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.NewApplicationEmailBodyTemplate))
            {
                existingSettings.NewApplicationEmailBodyTemplate = NihomeBackend.Services.EmailTemplateFormatter.DefaultNewApplicationBody;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.QuoteEmailSubjectTemplate))
            {
                existingSettings.QuoteEmailSubjectTemplate = EmailTemplateFormatter.DefaultQuoteSubject;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.QuoteEmailBodyTemplate))
            {
                existingSettings.QuoteEmailBodyTemplate = EmailTemplateFormatter.DefaultQuoteBody;
                updated = true;
            }
            if (string.IsNullOrWhiteSpace(existingSettings.QuoteApprovalEmailSubjectTemplate))
            {
                existingSettings.QuoteApprovalEmailSubjectTemplate = QuoteApprovalEmailTemplates.DefaultSubject;
                updated = true;
            }
            if (string.IsNullOrWhiteSpace(existingSettings.QuoteApprovalEmailBodyTemplate))
            {
                existingSettings.QuoteApprovalEmailBodyTemplate = QuoteApprovalEmailTemplates.DefaultBody;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.ContractRenewalEmailSubjectTemplate))
            {
                existingSettings.ContractRenewalEmailSubjectTemplate = ContractReminderTemplates.RenewalSubject;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.ContractRenewalEmailBodyTemplate) ||
                existingSettings.ContractRenewalEmailBodyTemplate == ContractReminderTemplates.LegacyRenewalBody)
            {
                existingSettings.ContractRenewalEmailBodyTemplate = ContractReminderTemplates.RenewalBody;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.ContractEndEmailSubjectTemplate))
            {
                existingSettings.ContractEndEmailSubjectTemplate = ContractReminderTemplates.EndSubject;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.ContractEndEmailBodyTemplate) ||
                existingSettings.ContractEndEmailBodyTemplate == ContractReminderTemplates.LegacyEndBody)
            {
                existingSettings.ContractEndEmailBodyTemplate = ContractReminderTemplates.EndBody;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.WorkPackageApprovalEmailSubjectTemplate))
            {
                existingSettings.WorkPackageApprovalEmailSubjectTemplate = WorkPackageApprovalEmailTemplates.DefaultSubject;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.WorkPackageApprovalEmailBodyTemplate) ||
                existingSettings.WorkPackageApprovalEmailBodyTemplate == WorkPackageApprovalEmailTemplates.LegacyDefaultBody)
            {
                existingSettings.WorkPackageApprovalEmailBodyTemplate = WorkPackageApprovalEmailTemplates.DefaultBody;
                updated = true;
            }

            if (string.IsNullOrWhiteSpace(existingSettings.NotificationEmail))
            {
                existingSettings.NotificationEmail = existingSettings.PrimaryEmail ?? "nihome@nihome.vn";
                updated = true;
            }

            if (updated)
            {
                existingSettings.UpdatedAt = now;
                db.SaveChanges();
            }
        }

        ContentSeeder.Seed(db, loggerFactory?.CreateLogger("NihomeBackend.Data.ContentSeeder"));
        TranslationSeeder.Seed(db);
        BoqCategorySeeder.Seed(db);
        RbacSeeder.Seed(db, loggerFactory?.CreateLogger("NihomeBackend.Data.RbacSeeder"));
        MasterDataSeeder.Seed(db);
        WorkflowConfigSeeder.Seed(db);
        NotificationTemplateSeeder.Seed(db);
        SeedApprovalEmailTemplates(db);
        SeedBusinessRoleUsers(db, _businessRoleUsers);
        KpiCatalogSeeder.Seed(db);
        QaQcTemplateSeeder.Seed(db);

        if (includeDevelopmentSamples)
        {
            SeedBusinessRoleUsers(db, _sampleRoleUsers);
            SampleCrmDataSeeder.Seed(db, webRootPath);
            DepartmentWorkPackageSampleSeeder.Seed(db);
            LegalChecklistTemplateSampleSeeder.Seed(db);
            RfqSampleDataSeeder.Seed(db);
            // The RFQ sample project is created after the CRM samples; give it its site details too.
            SampleCrmDataSeeder.FillSampleProjectSites(db);
            ConstructionSampleSeeder.Seed(db, webRootPath);
            KpiSampleSeeder.Seed(db);
        }
    }

    private static readonly (string Phone, string FullName, string Email, UserRole Role)[] _canonicalAdminUsers =
    [
        ("0335240370", "Super Admin", "kudung053@gmail.com", UserRole.SUPER_ADMIN),
        ("0911111111", "Lê Thảo Vy", "ops.admin@nihome.vn", UserRole.ADMIN),
        ("0922222222", "Nguyễn Quốc Bảo", "leasing.admin@nihome.vn", UserRole.ADMIN),
    ];

    /// <summary>Inserts the default email of each approval event once; ADMIN edits are never overwritten.</summary>
    private static void SeedApprovalEmailTemplates(AppDbContext db)
    {
        var existing = db.ApprovalEmailTemplates.Select(t => t.Code).ToHashSet();
        foreach (var definition in ApprovalEmailCatalog.All.Where(d => !existing.Contains(d.Code)))
            db.ApprovalEmailTemplates.Add(new ApprovalEmailTemplate
            {
                Code = definition.Code,
                SubjectVi = definition.DefaultSubject,
                BodyVi = definition.DefaultBody,
            });
        db.SaveChanges();
    }

    private static void SeedCanonicalAdminUsers(AppDbContext db)
    {
        var existingPhones = db.Users.Select(user => user.PhoneNumber).ToHashSet(StringComparer.Ordinal);
        var existingEmails = db.Users.Select(user => user.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var passwordService = new PasswordService();

        foreach (var (phone, fullName, preferredEmail, role) in _canonicalAdminUsers)
        {
            if (existingPhones.Contains(phone)) continue;

            var email = ResolveSeedEmail(preferredEmail, phone, existingEmails);

            var user = new ApplicationUser
            {
                PhoneNumber = phone,
                FullName = fullName,
                Email = email,
                Role = role,
                IsActive = true,
            };
            user.PasswordHash = passwordService.Hash(user, "Admin@123");
            db.Users.Add(user);
            existingPhones.Add(phone);
            existingEmails.Add(email);
        }

        db.SaveChanges();
    }

    // Phone numbers used here are stable, predictable test credentials so the
    // RBAC test matrix (see the Users RBAC section of docs/application_developer.md)
    // and the playwright/integration tests can always log in as any role.
    // DEPT_HEAD (Trưởng bộ phận) is written with its department, for example DEPT_HEAD:CRM.
    private static readonly (string RoleCode, string Phone, string FullName, string Email, string? LegacyName, string? LegacyEmail)[] _businessRoleUsers =
    [
        (RbacRoleCodes.Sale, "0911000003", "Nguyễn Minh Anh", "minh.anh.sale@nihome.vn", "Sale Tester", "sale.test@nihome.vn"),
        (RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Crm), "0911000010", "Trần Quốc Huy", "quoc.huy.sales@nihome.vn", "Sales Manager Tester", "sales.manager.test@nihome.vn"),
        (RbacRoleCodes.Architect, "0911000004", "Lê Hoàng Nam", "hoang.nam.design@nihome.vn", "Design Tester", "design.test@nihome.vn"),
        (RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Design), "0911000021", "Nguyễn Hoàng Yến", "hoang.yen.design.manager@nihome.vn", null, null),
        (RbacRoleCodes.DesignManager, "0911000011", "Phạm Thu Hà", "thu.ha.design@nihome.vn", null, null),
        (RbacRoleCodes.Architect, "0911000012", "Vũ Đức Long", "duc.long.architect@nihome.vn", null, null),
        (RbacRoleCodes.MepEngineer, "0911000013", "Đỗ Thành Công", "thanh.cong.mep@nihome.vn", null, null),
        (RbacRoleCodes.StructuralEngineer, "0911000014", "Bùi Quang Khải", "quang.khai.struct@nihome.vn", null, null),
        (RbacRoleCodes.ProjectManager, "0911000005", "Ngô Tuấn Kiệt", "tuan.kiet.pm@nihome.vn", "PM Tester", "pm.test@nihome.vn"),
        (RbacRoleCodes.LegalOfficer, "0911000015", "Đặng Ngọc Mai", "ngoc.mai.legal@nihome.vn", null, null),
        (RbacRoleCodes.SiteQs, "0911000006", "Hoàng Gia Bảo", "gia.bao.qs@nihome.vn", "QS Tester", "qs.test@nihome.vn"),
        (RbacRoleCodes.Procurement, "0911000016", "Đinh Hải Yến", "hai.yen.procurement@nihome.vn", null, null),
        (RbacRoleCodes.Accountant, "0911000007", "Nguyễn Thùy Linh", "thuy.linh.accounting@nihome.vn", "Accountant Tester", "accountant.test@nihome.vn"),
        (RbacRoleCodes.HumanResources, "0911000018", "Võ Thanh Hương", "thanh.huong.hr@nihome.vn", null, null),
        (RbacRoleCodes.Warehouse, "0911000008", "Trịnh Văn Sơn", "van.son.warehouse@nihome.vn", "Warehouse Tester", "warehouse.test@nihome.vn"),
        (RbacRoleCodes.BoardOfDirectors, "0911000009", "Phan Anh Dũng", "anh.dung.bgd@nihome.vn", "BGD Tester", "bgd.test@nihome.vn"),
        (RbacRoleCodes.SiteCommander, "0911000019", "Trần Quốc Khánh", "quoc.khanh.site@nihome.vn", null, null),
        (RbacRoleCodes.SiteQaQc, "0911000020", "Nguyễn Hữu Phúc", "huu.phuc.qaqc@nihome.vn", null, null),
        // Cung ứng needs two officers: one records supplier offers, a different
        // one chairs the work package and decides them. With a single
        // procurement account the four-eyes control cannot be exercised by two
        // people, so the demo data contradicted the business rule. Appended last
        // so existing seeded accounts keep their identifiers.
        (RbacRoleCodes.Procurement, "0911000017", "Lý Thanh Tùng", "thanh.tung.procurement@nihome.vn", null, null),
        (RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Procurement), "0911000022", "Nguyễn Thị Thu Trang", "thu.trang.procurement.manager@nihome.vn", null, null),
        // N-05 adds the heads of Phòng CM, Kế toán and HCNS and the office QS. Appended last so
        // existing seeded accounts keep their identifiers.
        (RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Construction), "0911000023", "Lương Văn Thịnh", "van.thinh.cm@nihome.vn", null, null),
        (RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Finance), "0911000024", "Hà Thị Kim Oanh", "kim.oanh.ketoantruong@nihome.vn", null, null),
        (RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.HumanResources), "0911000025", "Đoàn Minh Châu", "minh.chau.hcns@nihome.vn", null, null),
        (RbacRoleCodes.TenderQs, "0911000026", "Mai Xuân Trường", "xuan.truong.dauthau@nihome.vn", null, null),
    ];

    // Development and test samples only: a second PM, so one PM can hand approvals to a
    // colleague of the same role while away (Ủy quyền duyệt). Production gets no extra account.
    private static readonly (string RoleCode, string Phone, string FullName, string Email, string? LegacyName, string? LegacyEmail)[] _sampleRoleUsers =
    [
        (RbacRoleCodes.ProjectManager, "0911000027", "Trương Đức Minh", "duc.minh.pm@nihome.vn", null, null),
    ];

    private static void SeedBusinessRoleUsers(AppDbContext db,
        IEnumerable<(string RoleCode, string Phone, string FullName, string Email, string? LegacyName, string? LegacyEmail)> users)
    {
        var passwordService = new PasswordService();
        var rolesByCode = db.Roles
            .Where(r => !r.IsSystem)
            .ToDictionary(r => r.Code, r => r.Id, StringComparer.OrdinalIgnoreCase);
        var groupsByCode = db.RoleGroups.ToDictionary(g => g.Code, g => g.Id, StringComparer.OrdinalIgnoreCase);
        var existingEmails = db.Users.Select(user => user.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (roleRef, phone, fullName, preferredEmail, legacyName, legacyEmail) in users)
        {
            var reference = RoleReference.Parse(roleRef);
            if (!rolesByCode.TryGetValue(reference.RoleCode, out var roleId)) continue;
            int? departmentId = reference.DepartmentCode is { } dept && groupsByCode.TryGetValue(dept, out var groupId) ? groupId : null;

            var existingUser = db.Users.FirstOrDefault(u => u.PhoneNumber == phone);
            if (existingUser is not null)
            {
                var hasLegacyIdentity = (legacyName is not null && existingUser.FullName == legacyName)
                    || (legacyEmail is not null && existingUser.Email == legacyEmail);
                if (!existingUser.RoleEntityId.HasValue || hasLegacyIdentity)
                {
                    existingUser.RoleEntityId = roleId;
                    if (departmentId.HasValue) existingUser.DepartmentRoleGroupId = departmentId;
                }
                if (legacyName is not null && existingUser.FullName == legacyName)
                {
                    existingUser.FullName = fullName;
                }
                if (legacyEmail is not null && existingUser.Email == legacyEmail)
                {
                    existingUser.Email = ResolveSeedEmail(preferredEmail, phone, existingEmails);
                }
                continue;
            }

            var email = ResolveSeedEmail(preferredEmail, phone, existingEmails);
            var user = new ApplicationUser
            {
                PhoneNumber = phone,
                FullName = fullName,
                Email = email,
                // Business roles live outside the legacy 3-value enum; the
                // canonical role link is RoleEntityId, and PermissionService
                // reads from there first.
                Role = UserRole.USER,
                RoleEntityId = roleId,
                // DEPT_HEAD has no role group; its department comes from the seed row.
                DepartmentRoleGroupId = departmentId,
                IsActive = true,
            };
            user.PasswordHash = passwordService.Hash(user, "Admin@123");
            db.Users.Add(user);
        }

        db.SaveChanges();
    }

    private static string ResolveSeedEmail(string preferredEmail, string phone,
        HashSet<string> existingEmails)
    {
        var email = preferredEmail;
        if (existingEmails.Contains(email))
        {
            email = $"seed.{phone}@nihome.vn";
            var suffix = 1;
            while (existingEmails.Contains(email))
            {
                email = $"seed.{phone}.{suffix}@nihome.vn";
                suffix++;
            }
        }

        existingEmails.Add(email);
        return email;
    }
}
