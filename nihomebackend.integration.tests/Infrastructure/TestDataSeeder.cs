using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// Minimal, deterministic seed for integration tests.
/// Avoids the production ContentSeeder/TranslationSeeder for speed.
/// </summary>
public static class TestDataSeeder
{
    public const string SuperAdminPhone = "0335240370";
    public const string SuperAdminEmail = "superadmin@nihome.test";
    public const string AdminPhone = "0911111111";
    public const string CustomerPhone = "0900000001";
    public const string DefaultPassword = "Admin@123";

    /// <summary>
    /// One test user per business role. Keys are role references (<see cref="RoleReference"/>):
    /// the role <c>Code</c> exposed by <see cref="NihomeBackend.Data.RbacSeedData"/>, and for a
    /// department head the department too, as <c>DEPT_HEAD:CRM</c>. Values are stable
    /// phone numbers reserved for tests. Kept in sync with
    /// <see cref="NihomeBackend.Data.DbSeeder"/> so dev and tests share the
    /// same credentials.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> BusinessRolePhonesByCode =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SALE"] = "0911000003",
            ["DEPT_HEAD:CRM"] = "0911000010",
            ["DESIGN_MANAGER"] = "0911000021",
            ["DEPT_HEAD:DESIGN"] = "0911000011",
            ["ARCHITECT"] = "0911000012",
            ["MEP_ENGINEER"] = "0911000013",
            ["STRUCT_ENGINEER"] = "0911000014",
            ["PM"] = "0911000005",
            ["SITE_COMMANDER"] = "0911000019",
            ["SITE_QAQC"] = "0911000020",
            ["LEGAL_OFFICER"] = "0911000015",
            ["SITE_QS"] = "0911000006",
            ["TENDER_QS"] = "0911000026",
            ["PROCUREMENT"] = "0911000016",
            ["DEPT_HEAD:PROCUREMENT"] = "0911000022",
            ["DEPT_HEAD:CONSTRUCTION"] = "0911000023",
            ["ACCOUNTANT"] = "0911000007",
            ["HR"] = "0911000018",
            ["WAREHOUSE"] = "0911000008",
            ["BGD"] = "0911000009",
        };

    /// <summary>The email of the seeded user of a business role (the key of <see cref="BusinessRolePhonesByCode"/>).</summary>
    public static string BusinessRoleEmail(string code) =>
        $"{code.Replace(':', '.').ToLowerInvariant()}.test@nihome.test";

    public static void Seed(AppDbContext db)
    {
        var password = new PasswordService();
        var now = DateTime.UtcNow;

        if (!db.Users.Any())
        {
            var superAdmin = new ApplicationUser
            {
                PhoneNumber = SuperAdminPhone,
                FullName = "Super Admin",
                Email = "superadmin@nihome.test",
                Role = UserRole.SUPER_ADMIN,
                IsActive = true,
            };
            superAdmin.PasswordHash = password.Hash(superAdmin, DefaultPassword);

            var admin = new ApplicationUser
            {
                PhoneNumber = AdminPhone,
                FullName = "Admin User",
                Email = "admin@nihome.test",
                Role = UserRole.ADMIN,
                IsActive = true,
            };
            admin.PasswordHash = password.Hash(admin, DefaultPassword);

            var customer = new ApplicationUser
            {
                PhoneNumber = CustomerPhone,
                FullName = "Customer User",
                Email = "customer@nihome.test",
                Role = UserRole.USER,
                IsActive = true,
            };
            customer.PasswordHash = password.Hash(customer, DefaultPassword);

            db.Users.AddRange(superAdmin, admin, customer);
            db.SaveChanges();
        }

        // Seed RBAC tables (roles, permissions, role_permissions, user-role
        // backfill) so endpoints depending on them can run.
        RbacSeeder.Seed(db);
        // Keep shared test accounts on password login. Two-factor tests grant their own roles.
        db.RolePermissions.RemoveRange(db.RolePermissions.Where(rp => rp.Permission.Module == TwoFactorPermissions.Module));
        db.SaveChanges();

        SeedBusinessRoleUsers(db, password);

        // Seed master-data catalogue so CRM/Design/Permit lookup endpoints
        // have something to return.
        MasterDataSeeder.Seed(db);
        SeedAsBuiltDocumentCategories(db);

        // Seed notification templates so NotifyFromTemplateAsync has
        // something to resolve.
        NotificationTemplateSeeder.Seed(db);
        DbSeeder.SeedApprovalEmailTemplates(db);

        // The KPI catalogue (settings, positions, indicators, criteria) exists in every environment.
        KpiCatalogSeeder.Seed(db);
        QaQcTemplateSeeder.Seed(db);

        if (!db.SiteSettings.Any())
        {
            db.SiteSettings.Add(new SiteSettings
            {
                SiteName = "Nihome Test",
                SiteDescription = "Integration test instance",
                PrimaryEmail = "tests@nihome.test",
                PrimaryPhone = "0000000000",
                Address = "Test Address",
                EnableOtpForRegistration = false,
                EnableOtpForForgotPassword = false,
                OtpEmailSubjectTemplate = EmailTemplateFormatter.DefaultOtpSubject,
                OtpEmailBodyTemplate = EmailTemplateFormatter.DefaultOtpBody,
                NewApplicationEmailSubjectTemplate = EmailTemplateFormatter.DefaultNewApplicationSubject,
                NewApplicationEmailBodyTemplate = EmailTemplateFormatter.DefaultNewApplicationBody,
                NotificationEmail = "notify@nihome.test",
                CreatedAt = now,
                UpdatedAt = now,
            });
            db.SaveChanges();
        }
    }

    private static void SeedAsBuiltDocumentCategories(AppDbContext db)
    {
        if (db.AsBuiltDocumentCategories.Any()) return;

        db.AsBuiltDocumentCategories.AddRange(
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.Drawing,
                Name = "Bản vẽ hoàn công",
                NameVi = "Bản vẽ hoàn công",
                NameEn = "As-built drawings",
                NameZh = "竣工图纸",
                NameJa = "竣工図面",
                IsRequired = true,
                IsActive = true,
                SortOrder = 1,
            },
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.AcceptanceMinute,
                Name = "Biên bản nghiệm thu",
                NameVi = "Biên bản nghiệm thu",
                NameEn = "Acceptance minutes",
                NameZh = "验收记录",
                NameJa = "検収議事録",
                IsRequired = true,
                IsActive = true,
                SortOrder = 2,
            },
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.TestReport,
                Name = "Báo cáo thí nghiệm",
                NameVi = "Báo cáo thí nghiệm",
                NameEn = "Test reports",
                NameZh = "测试报告",
                NameJa = "試験報告書",
                IsRequired = true,
                IsActive = true,
                SortOrder = 3,
            },
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.WarrantyCertificate,
                Name = "Chứng chỉ bảo hành",
                NameVi = "Chứng chỉ bảo hành",
                NameEn = "Warranty certificates",
                NameZh = "保修证书",
                NameJa = "保証書",
                IsRequired = true,
                IsActive = true,
                SortOrder = 4,
            },
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.Other,
                Name = "Tài liệu khác",
                NameVi = "Tài liệu khác",
                NameEn = "Other supporting documents",
                NameZh = "其他支持文件",
                NameJa = "その他の書類",
                IsRequired = false,
                IsActive = true,
                SortOrder = 5,
            },
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.OperationManual,
                Name = "Tài liệu vận hành và bảo trì",
                NameVi = "Tài liệu vận hành và bảo trì",
                NameEn = "Operation and maintenance manuals",
                NameZh = "运行维护手册",
                NameJa = "運用保守マニュアル",
                IsRequired = true,
                IsActive = true,
                SortOrder = 6,
            },
            new AsBuiltDocumentCategory
            {
                Code = AsBuiltCategoryCodes.LegalCompletion,
                Name = "Hồ sơ pháp lý hoàn công",
                NameVi = "Hồ sơ pháp lý hoàn công",
                NameEn = "Completion legal documents",
                NameZh = "竣工法律文件",
                NameJa = "竣工法定書類",
                IsRequired = true,
                IsActive = true,
                SortOrder = 7,
            });
        db.SaveChanges();
    }

    private static void SeedBusinessRoleUsers(AppDbContext db, PasswordService password)
    {
        var rolesByCode = db.Roles
            .Where(r => !r.IsSystem)
            .ToDictionary(r => r.Code, r => r.Id, StringComparer.OrdinalIgnoreCase);

        var groupsByCode = db.RoleGroups.ToDictionary(g => g.Code, g => g.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var (code, phone) in BusinessRolePhonesByCode)
        {
            var reference = RoleReference.Parse(code);
            if (!rolesByCode.TryGetValue(reference.RoleCode, out var roleId)) continue;
            if (db.Users.Any(u => u.PhoneNumber == phone)) continue;

            var user = new ApplicationUser
            {
                PhoneNumber = phone,
                FullName = $"{code} Tester",
                Email = BusinessRoleEmail(code),
                Role = UserRole.USER,
                RoleEntityId = roleId,
                DepartmentRoleGroupId = reference.DepartmentCode is { } department ? groupsByCode[department] : null,
                IsActive = true,
            };
            user.PasswordHash = password.Hash(user, DefaultPassword);
            db.Users.Add(user);
        }

        db.SaveChanges();
    }
}
