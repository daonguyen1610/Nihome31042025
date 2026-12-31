using Microsoft.EntityFrameworkCore;
using NihomeBackend.Constants;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;
using NihomeBackend.Services;

namespace NihomeBackend.Data;

/// <summary>
/// Populates a compact, deterministic business demonstration dataset.
/// Existing sample keys are retained so upgrades never repurpose a row.
/// Idempotent: every insert is guarded so re-running is a no-op.
/// </summary>
public static class SampleCrmDataSeeder
{
    private const string SampleTag = "[SAMPLE]";

    private static readonly string[] CoreCustomerNames =
    [
        "Nguyễn Văn An",
        "Trần Thị Bảo",
        "Công ty Cổ phần May mặc An Phú",
        "Công ty TNHH Nội thất Thành Đạt",
        "Công ty Cổ phần Gia dụng Tân Phúc",
    ];

    private static readonly string[] CoreOpportunityNames =
    [
        "Thiết kế concept nhà phố Nguyễn Văn An",
        "Thiết kế nhà phố Trần Thị Bảo",
        "Thiết kế và thi công Nhà máy may An Phú – Quế Võ",
        "Thiết kế và thi công showroom Nội thất Thành Đạt",
        "Cải tạo trụ sở Gia dụng Tân Phúc",
        "Hạng mục mở rộng nhà phố Nguyễn Văn An",
    ];

    private static readonly string[] CoreLeadNames = ["Nguyễn Văn An", "Trần Thị Bích"];
    private const string SampleOpportunityActivityMarker = "Ghi chú mẫu khởi tạo cho cơ hội demo.";

    internal static Task<bool> IsCoreCustomerAsync(AppDbContext db, Customer customer, CancellationToken ct)
    {
        var index = Array.IndexOf(CoreCustomerNames, customer.Name);
        return index switch
        {
            < 0 => Task.FromResult(false),
            < 2 => db.CustomerContacts.AnyAsync(contact => contact.CustomerId == customer.Id
                && (contact.Phone == "0900000201" || contact.Phone == "0900000202"), ct),
            _ => Task.FromResult(customer.TaxId == $"010000000{index - 1}"),
        };
    }

    private static Customer?[] GetCoreCustomers(AppDbContext db)
    {
        var customers = db.Customers.Where(customer => CoreCustomerNames.Contains(customer.Name) && customer.ArchivedAt == null).ToList();
        var personalIds = db.CustomerContacts
            .Where(contact => contact.Phone == "0900000201" || contact.Phone == "0900000202")
            .Select(contact => contact.CustomerId).ToHashSet();
        return CoreCustomerNames.Select((name, index) => customers.FirstOrDefault(customer =>
            customer.Name == name && (index < 2
                ? personalIds.Contains(customer.Id)
                : customer.TaxId == $"010000000{index - 1}"))).ToArray();
    }

    private static IQueryable<Opportunity> GetCoreOpportunities(AppDbContext db) =>
        db.Opportunities.Where(opportunity => CoreOpportunityNames.Contains(opportunity.Name)
            && db.OpportunityActivities.Any(activity => activity.OpportunityId == opportunity.Id
                && activity.Content == SampleOpportunityActivityMarker));

    public static void Seed(AppDbContext db, string? webRootPath = null)
    {
        var now = DateTime.UtcNow;

        // Owner defaults to the SALE test user seeded by DbSeeder, so the
        // sample data plays well with the RBAC ownership scoping tested in
        // integration + e2e specs. If SALE is missing (e.g. a partial seed),
        // fall back to the first admin.
        var owner = db.Users.FirstOrDefault(u => u.PhoneNumber == "0911000003")
                ?? db.Users.Where(u => u.Role == UserRole.SUPER_ADMIN).OrderBy(u => u.Id).FirstOrDefault()
                    ?? db.Users.OrderBy(u => u.Id).FirstOrDefault();
        if (owner is null) return;
        var projectManager = ResolveRoleUser(db, RbacRoleCodes.ProjectManager, owner);
        var designOwner = ResolveRoleUser(db, RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Design), ResolveRoleUser(db, RbacRoleCodes.Architect, owner));
        var legalOwner = ResolveRoleUser(db, RbacRoleCodes.LegalOfficer, projectManager);

        SeedLeads(db, owner, now);
        SeedCustomers(db, owner, now);
        SeedVendors(db, owner, now);
        SeedOpportunities(db, owner, now);
        SeedQuotes(db, owner, now);
        SeedOperationalProjects(db, owner, projectManager, now);
        SeedContracts(db, owner, now, webRootPath);
        SeedContractCareActivities(db, owner, now);
        SeedCapabilityDocuments(db, owner, now, webRootPath);
        SeedTenders(db, owner, now);
        SeedSurveys(db, owner, now);
        SeedDesignProjects(db, owner, now);
        SeedLegalPermitting(db, owner, projectManager, legalOwner, designOwner, now, webRootPath);
        SeedConceptOptions(db, designOwner, now);
        SeedBasicDesignDocs(db, designOwner, now);
        SeedShopDrawings(db, designOwner, now);
        SeedDesignLifecycleHistory(db, designOwner, now);
        SeedDesignSampleFiles(db, webRootPath);
        SeedDrawingRevisions(db, designOwner, now);
        SeedIfcReleases(db, designOwner, now);
        SeedPendingIfcRelease(db, now);
        SeedConstructionTasks(db, projectManager, now);
        SeedSiteDiaries(db, projectManager, now);
        SeedPunchItems(db, projectManager, now);
        SeedAcceptanceRecords(db, projectManager, now);
        SeedAsBuiltDocumentCategories(db);
        SeedAsBuiltDocuments(db, projectManager, now, webRootPath);
        SeedHandoverRecords(db, projectManager, now);
        RepairSampleRelationships(db, owner);
        LinkOperationalProjectRelationships(db, owner);
        // After contracts are linked to their projects.
        SeedLegalActivations(db, owner, projectManager, legalOwner, now);
        RepairSelfApprovedSamples(db);
        SeedContractContinuations(db, owner, now);
        SeedConstructionResourceHandoff(db, owner, projectManager, now);
    }

    private static void SeedConstructionResourceHandoff(AppDbContext db, ApplicationUser fallback, ApplicationUser cm, DateTime now)
    {
        var project = db.OperationalProjects.FirstOrDefault(x => x.Code == "PJ-SAMPLE-003");
        if (project is null) return;
        var bch = ResolveRoleUser(db, RbacRoleCodes.SiteQs, fallback);
        var procurement = ResolveRoleUser(db, RbacRoleCodes.Procurement, fallback);
        if (bch.Id == cm.Id) return;
        foreach (var user in new[] { bch, procurement }.DistinctBy(x => x.Id))
        {
            if (!db.OperationalProjectMembers.Any(x => x.OperationalProjectId == project.Id && x.UserId == user.Id))
                db.OperationalProjectMembers.Add(new OperationalProjectMember
                {
                    OperationalProjectId = project.Id,
                    UserId = user.Id,
                    Position = user.Id == procurement.Id ? "Cung ứng công trình nhà máy" : "QS công trường nhà máy",
                    StartedAt = now.AddDays(-7),
                    CreatedByUserId = cm.Id,
                    UpdatedByUserId = cm.Id,
                });
        }
        var samples = new[]
        {
            new ConstructionResourceRequest
            {
                Code = "RR-SAMPLE-ANPHU-CRANE", Type = ConstructionResourceType.Equipment,
                WbsCode = "STRUCTURE-02", Quantity = 2, Unit = "bộ",
                Reason = "Thuê cần cẩu phục vụ lắp dựng kết cấu nhà máy An Phú; chờ Cung ứng lựa chọn hợp đồng.",
                Status = ConstructionReviewStatus.CmApproved, SubmittedAt = now.AddDays(-3),
                CmReviewedAt = now.AddDays(-2), CmReviewedByUserId = cm.Id,
                CmDecisionReason = "Đã đối chiếu nhu cầu lắp dựng kết cấu và kế hoạch nguồn lực mẫu.",
                HandoffStatus = ConstructionHandoffStatus.ReadyForProcurementAndFinance,
            },
            new ConstructionResourceRequest
            {
                Code = "RR-SAMPLE-ANPHU-CREW", Type = ConstructionResourceType.Labour,
                WbsCode = "STRUCTURE-03", Quantity = 12, Unit = "người",
                Reason = "Tổ đội lắp dựng kết cấu nhà máy An Phú; chờ CM thẩm định nhu cầu.",
                Status = ConstructionReviewStatus.PendingCmReview, SubmittedAt = now.AddDays(-1),
            },
        };
        var added = new List<ConstructionResourceRequest>();
        foreach (var sample in samples)
        {
            if (db.ConstructionResourceRequests.Any(x => x.Code == sample.Code && x.OperationalProjectId == project.Id)) continue;
            sample.OperationalProjectId = project.Id;
            sample.NeedByDate = now.Date.AddDays(14);
            sample.CreatedByUserId = bch.Id;
            sample.ResponsibleSiteUserId = bch.Id;
            sample.AssignedProcurementUserId = procurement.Id;
            sample.CreatedAt = now.AddDays(-4);
            sample.UpdatedAt = now.AddDays(-1);
            db.ConstructionResourceRequests.Add(sample);
            added.Add(sample);
        }
        db.SaveChanges();
        foreach (var sample in added.Where(x => x.HandoffStatus == ConstructionHandoffStatus.ReadyForProcurementAndFinance))
        {
            sample.HandoffEntityType = nameof(ConstructionResourceRequest);
            sample.HandoffEntityId = sample.Id;
        }
        db.SaveChanges();
    }

    private static void SeedLeads(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var samples = new[]
        {
            new Lead
            {
                Name = CoreLeadNames[0],
                Phone = "0900000201",
                Email = "an.sample@example.com",
                SourceCode = "marketing",
                Status = LeadStatus.Converted,
                Note = "Lead mẫu từ chiến dịch Facebook Ads.",
            },
            new Lead
            {
                Name = CoreLeadNames[1],
                CompanyName = "Công ty TNHH Bích Anh",
                Phone = "0900000102",
                Email = "bich.anh.sample@example.com",
                SourceCode = "referral",
                Status = LeadStatus.Contacted,
                Note = "Lead mẫu do khách hàng cũ giới thiệu.",
            },
        };

        for (var index = 0; index < samples.Length; index++)
        {
            var s = samples[index];
            var formerName = index == 0 ? $"{SampleTag} Nguyễn Minh Anh" : $"{SampleTag} Trần Thị Bích";
            var existing = db.Leads.OrderBy(l => l.Id).FirstOrDefault(l => l.Phone == s.Phone
                && (l.Name == s.Name || l.Name == formerName));
            if (existing is not null)
            {
                if (existing.Name == formerName) existing.Name = s.Name;
                if (!db.LeadActivities.Any(activity => activity.LeadId == existing.Id
                    && activity.Type == LeadActivityType.Note
                    && activity.Content == "Ghi chú mẫu khởi tạo cho lead demo."))
                {
                    db.LeadActivities.Add(new LeadActivity
                    {
                        LeadId = existing.Id,
                        Type = LeadActivityType.Note,
                        Content = "Ghi chú mẫu khởi tạo cho lead demo.",
                        CreatedByUserId = owner.Id,
                        CreatedAt = now,
                    });
                    db.SaveChanges();
                }
                continue;
            }

            s.OwnerUserId = owner.Id;
            s.CreatedByUserId = owner.Id;
            s.UpdatedByUserId = owner.Id;
            s.CreatedAt = now.AddDays(-300);
            s.UpdatedAt = now;

            db.Leads.Add(s);
            db.SaveChanges();

            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = s.Id,
                Type = LeadActivityType.Note,
                Content = "Ghi chú mẫu khởi tạo cho lead demo.",
                CreatedByUserId = owner.Id,
                CreatedAt = now,
            });
            db.SaveChanges();
        }
    }

    private static void SeedCustomers(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var samples = new List<(Customer Customer, CustomerContact Contact)>
        {
            (
                new Customer
                {
                    Type = CustomerType.Individual,
                    Name = CoreCustomerNames[0],
                    SourceCode = "marketing",
                    RelationshipStatus = CustomerRelationshipStatus.Prospect,
                    Note = "Khách hàng cá nhân mẫu — kênh Marketing.",
                },
                new CustomerContact
                {
                    FullName = "Nguyễn Văn An",
                    Phone = "0900000201",
                    Email = "an.sample@example.com",
                    IsPrimary = true,
                }
            ),
            (
                new Customer
                {
                    Type = CustomerType.Individual,
                    Name = CoreCustomerNames[1],
                    SourceCode = "referral",
                    RelationshipStatus = CustomerRelationshipStatus.InProgress,
                    Note = "Khách hàng cá nhân đang trong quá trình tư vấn.",
                },
                new CustomerContact
                {
                    FullName = "Trần Thị Bảo",
                    Phone = "0900000202",
                    IsPrimary = true,
                }
            ),
            (
                new Customer
                {
                    Type = CustomerType.Company,
                    Name = CoreCustomerNames[2],
                    TaxId = "0100000001",
                    Address = "KCN Quế Võ, tỉnh Bắc Ninh",
                    RepresentativeName = "Bà Nguyễn Thị Mai",
                    SourceCode = "website",
                    RelationshipStatus = CustomerRelationshipStatus.Prospect,
                    Note = "Chủ đầu tư nhà máy may tại KCN Quế Võ, Bắc Ninh.",
                },
                new CustomerContact
                {
                    FullName = "Nguyễn Thị Anh",
                    Position = "Trưởng phòng Mua hàng",
                    Phone = "0900000301",
                    Email = "muahang.anphu@example.com",
                    IsPrimary = true,
                }
            ),
            (
                new Customer
                {
                    Type = CustomerType.Company,
                    Name = CoreCustomerNames[3],
                    TaxId = "0100000002",
                    Address = "Quận 3, TP. Hồ Chí Minh",
                    RepresentativeName = "Bà Lê Thu Hương",
                    SourceCode = "referral",
                    RelationshipStatus = CustomerRelationshipStatus.Signed,
                    Note = "Chủ đầu tư showroom nội thất tại Quận 3, TP. Hồ Chí Minh.",
                },
                new CustomerContact
                {
                    FullName = "Phạm Quốc Bảo",
                    Position = "Giám đốc dự án",
                    Phone = "0900000302",
                    Email = "duan.thanhdat@example.com",
                    IsPrimary = true,
                }
            ),
            (
                new Customer
                {
                    Type = CustomerType.Company,
                    Name = CoreCustomerNames[4],
                    TaxId = "0100000003",
                    Address = "Quận Phú Nhuận, TP. Hồ Chí Minh",
                    RepresentativeName = "Ông Trần Quốc Phúc",
                    SourceCode = "event",
                    RelationshipStatus = CustomerRelationshipStatus.InProgress,
                    Note = "Chủ đầu tư dự án cải tạo trụ sở và khu trưng bày.",
                },
                new CustomerContact
                {
                    FullName = "Lê Hồng Cường",
                    Position = "Kế toán trưởng",
                    Phone = "0900000303",
                    IsPrimary = true,
                }
            ),
        };

        foreach (var (customer, contact) in samples)
        {
            var prefixedName = $"{SampleTag} {customer.Name}";
            var formerName = customer.TaxId switch
            {
                "0100000001" => $"{SampleTag} Công ty CP Xây dựng Alpha",
                "0100000002" => $"{SampleTag} Công ty TNHH Beta Interior",
                "0100000003" => $"{SampleTag} Công ty CP Gamma Home",
                _ => prefixedName,
            };
            if (db.SeededRootDeletions.Any(item =>
                item.ResourceType == EntityTypes.Customer
                && (item.ResourceKey == customer.Name || item.ResourceKey == formerName
                    || item.ResourceKey == prefixedName)))
            {
                continue;
            }
            var existing = db.Customers.OrderBy(c => c.Id).FirstOrDefault(c =>
                (c.Name == customer.Name || c.Name == prefixedName || c.Name == formerName)
                && (customer.TaxId != null ? c.TaxId == customer.TaxId
                    : db.CustomerContacts.Any(item => item.CustomerId == c.Id && item.Phone == contact.Phone)));
            if (existing is not null)
            {
                if (existing.ArchivedAt is not null) continue;
                if (existing.Name == formerName || existing.Name == prefixedName) existing.Name = customer.Name;
                if (!db.CustomerContacts.Any(item => item.CustomerId == existing.Id
                    && item.FullName == contact.FullName && item.Phone == contact.Phone))
                {
                    contact.CustomerId = existing.Id;
                    contact.CreatedAt = now;
                    contact.UpdatedAt = now;
                    db.CustomerContacts.Add(contact);
                }
                if (!db.CustomerActivities.Any(activity => activity.CustomerId == existing.Id
                    && activity.Type == CustomerActivityType.Note
                    && activity.Content == "Ghi chú mẫu khởi tạo cho khách hàng demo."))
                {
                    db.CustomerActivities.Add(new CustomerActivity
                    {
                        CustomerId = existing.Id,
                        Type = CustomerActivityType.Note,
                        OccurredAt = now,
                        Content = "Ghi chú mẫu khởi tạo cho khách hàng demo.",
                        CreatedByUserId = owner.Id,
                        CreatedAt = now,
                    });
                }
                db.SaveChanges();
                EnsureSampleLegalRepresentative(db, existing, owner.Id, now);
                db.SaveChanges();
                continue;
            }

            customer.OwnerUserId = owner.Id;
            customer.CreatedByUserId = owner.Id;
            customer.UpdatedByUserId = owner.Id;
            customer.CreatedAt = now.AddDays(-400);
            customer.UpdatedAt = now;

            db.Customers.Add(customer);
            db.SaveChanges();

            contact.CustomerId = customer.Id;
            contact.CreatedAt = now;
            contact.UpdatedAt = now;
            db.CustomerContacts.Add(contact);

            db.CustomerActivities.Add(new CustomerActivity
            {
                CustomerId = customer.Id,
                Type = CustomerActivityType.Note,
                OccurredAt = now,
                Content = "Ghi chú mẫu khởi tạo cho khách hàng demo.",
                CreatedByUserId = owner.Id,
                CreatedAt = now,
            });

            db.SaveChanges();
            EnsureSampleLegalRepresentative(db, customer, owner.Id, now);
            db.SaveChanges();
        }
    }

    private static void EnsureSampleLegalRepresentative(
        AppDbContext db,
        Customer customer,
        int ownerUserId,
        DateTime now)
    {
        if (customer.Type != CustomerType.Company ||
            string.IsNullOrWhiteSpace(customer.RepresentativeName) ||
            db.CustomerContacts.Any(contact =>
                contact.CustomerId == customer.Id && contact.IsLegalRepresentative))
        {
            return;
        }

        var representativeName = customer.RepresentativeName.Trim();
        var representative = db.CustomerContacts.FirstOrDefault(contact =>
            contact.CustomerId == customer.Id && contact.FullName == representativeName);
        if (representative is null)
        {
            representative = new CustomerContact
            {
                CustomerId = customer.Id,
                FullName = representativeName,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.CustomerContacts.Add(representative);
        }
        representative.IsLegalRepresentative = true;
        representative.LegalRepresentativeSince = now;
        db.CustomerActivities.Add(new CustomerActivity
        {
            CustomerId = customer.Id,
            Type = CustomerActivityType.LegalRepresentativeAssigned,
            OccurredAt = now,
            Content = representativeName,
            CreatedByUserId = ownerUserId,
            CreatedAt = now,
        });
    }

    private static void SeedOpportunities(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var deletedOpportunityNames = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.Opportunity)
            .Select(item => item.ResourceKey).ToHashSet();
        var sampleCustomers = GetCoreCustomers(db);
        if (sampleCustomers.All(customer => customer is null)) return;

        var samples = new (string Name, string LegacyName, decimal Value, int Probability, OpportunityStage Stage, int CloseDaysFromNow)[]
        {
            (CoreOpportunityNames[0], $"{SampleTag} Nhà máy Alpha - Giai đoạn 1", 4_500_000_000m, 60, OpportunityStage.Proposal, 45),
            (CoreOpportunityNames[1], $"{SampleTag} Beta Interior - Showroom Q3", 2_100_000_000m, 100, OpportunityStage.Won, -20),
            (CoreOpportunityNames[2], $"{SampleTag} Gamma Home - Cải tạo văn phòng", 1_250_000_000m, 100, OpportunityStage.Won, -90),
            (CoreOpportunityNames[3], $"{SampleTag} Beta Interior - Nhà xưởng phụ", 3_800_000_000m, 100, OpportunityStage.Won, -30),
            (CoreOpportunityNames[4], $"{SampleTag} Alpha - Mở rộng kho", 800_000_000m, 100, OpportunityStage.Won, -240),
            (CoreOpportunityNames[5], $"{SampleTag} Trần Thị Bảo - Nhà phố", 350_000_000m, 0, OpportunityStage.Lost, -20),
        };

        for (var i = 0; i < samples.Length; i++)
        {
            var (name, legacyName, value, probability, stage, closeDays) = samples[i];
            var customer = sampleCustomers[i % sampleCustomers.Length];
            if (customer is null) continue;
            var prefixedName = $"{SampleTag} {name}";
            if (deletedOpportunityNames.Contains(name) || deletedOpportunityNames.Contains(legacyName)
                || deletedOpportunityNames.Contains(prefixedName)) continue;
            var existing = db.Opportunities.OrderBy(o => o.Id)
                .FirstOrDefault(o => o.CustomerId == customer.Id
                    && (o.Name == name || o.Name == legacyName || o.Name == prefixedName)
                    && db.OpportunityActivities.Any(activity => activity.OpportunityId == o.Id
                        && activity.Content == SampleOpportunityActivityMarker));
            if (existing is not null)
            {
                if (existing.Name != name) existing.Name = name;
                if (!db.OpportunityActivities.Any(activity => activity.OpportunityId == existing.Id
                    && activity.Type == OpportunityActivityType.Note
                    && activity.Content == SampleOpportunityActivityMarker))
                {
                    db.OpportunityActivities.Add(new OpportunityActivity
                    {
                        OpportunityId = existing.Id,
                        Type = OpportunityActivityType.Note,
                        OccurredAt = now,
                        Content = SampleOpportunityActivityMarker,
                        CreatedByUserId = owner.Id,
                        CreatedAt = now,
                    });
                    db.SaveChanges();
                }
                continue;
            }

            var closeDate = now.AddDays(closeDays);

            var op = new Opportunity
            {
                Name = name,
                CustomerId = customer.Id,
                OwnerUserId = owner.Id,
                EstimatedValue = value,
                WinProbability = probability,
                ExpectedCloseDate = closeDate,
                Stage = stage,
                ClosedAt = stage is OpportunityStage.Won or OpportunityStage.Lost ? closeDate : null,
                LostReasonCode = stage == OpportunityStage.Lost ? "price" : null,
                LostNote = stage == OpportunityStage.Lost ? "Khách hàng cân nhắc lại vì ngân sách." : null,
                Note = "Cơ hội mẫu — demo pipeline & stage transition.",
                CreatedAt = stage is OpportunityStage.Won or OpportunityStage.Lost
                    ? closeDate.AddDays(-30)
                    : now.AddDays(-7),
                UpdatedAt = stage is OpportunityStage.Won or OpportunityStage.Lost ? closeDate : now,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
            };
            db.Opportunities.Add(op);
            db.SaveChanges();

            db.OpportunityActivities.Add(new OpportunityActivity
            {
                OpportunityId = op.Id,
                Type = OpportunityActivityType.Note,
                OccurredAt = op.CreatedAt.AddDays(1),
                Content = SampleOpportunityActivityMarker,
                CreatedByUserId = owner.Id,
                CreatedAt = op.CreatedAt.AddDays(1),
            });
            db.SaveChanges();
        }
    }

    private static void SeedVendors(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var samples = new[]
        {
            new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = "NCC-ELECTRIC-01",
                CompanyName = "Công ty Thiết bị Điện Đông Á",
                VendorType = VendorType.Supplier,
                TaxCode = "0310001001",
                Phone = "0900000501",
                Email = "sales.donga.sample@example.com",
                Address = "TP. Hồ Chí Minh",
                ContactPerson = "Nguyễn Minh Điện",
                LicenseNo = "ELEC-SAMPLE-01",
                TradeCategory = "Thiết bị điện",
                IsActive = true,
            },
            new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = "TP-MEP-01",
                CompanyName = "Công ty Cơ điện Minh Phát",
                VendorType = VendorType.SubContractor,
                TaxCode = "0310001002",
                Phone = "0900000502",
                Email = "contact.minhphat.sample@example.com",
                Address = "Bình Dương",
                ContactPerson = "Trần Quốc Minh",
                LicenseNo = "MEP-SAMPLE-01",
                TradeCategory = "Thi công MEP",
                IsActive = true,
            },
            new Vendor
            {
                ApprovedAt = DateTime.UtcNow,
                VendorCode = "DT-FINISH-01",
                CompanyName = "Nội thất Hoàn Thiện Việt",
                VendorType = VendorType.Both,
                TaxCode = "0310001003",
                Phone = "0900000503",
                Email = "hello.hoanthien.sample@example.com",
                Address = "Đồng Nai",
                ContactPerson = "Lê Thanh Việt",
                TradeCategory = "Vật tư và thi công hoàn thiện",
                IsActive = false,
            },
        };

        var added = new List<Vendor>();
        foreach (var vendor in samples)
        {
            if (db.Vendors.Any(existing => existing.VendorCode == vendor.VendorCode)) continue;
            vendor.CreatedByUserId = owner.Id;
            vendor.UpdatedByUserId = owner.Id;
            vendor.CreatedAt = now;
            vendor.UpdatedAt = now;
            db.Vendors.Add(vendor);
            added.Add(vendor);
        }

        db.SaveChanges();
        db.VendorApprovalEvents.AddRange(added.Where(x => x.ApprovedAt is not null).Select(VendorApprovalEvent.ForSample));
        db.SaveChanges();
    }

    private const string SampleQuoteNoteMarker = "[SAMPLE_QUOTE]";

    private static void SeedQuotes(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var sampleOpps = GetCoreOpportunities(db)
            .OrderBy(o => o.Id)
            .ToList();
        if (sampleOpps.Count == 0) return;
        var deletedQuoteCodes = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.Quote)
            .Select(item => item.ResourceKey)
            .ToHashSet();
        // BGĐ, other than the sender, approves a quote.
        var approver = ResolveOtherRoleUser(db, RbacRoleCodes.BoardOfDirectors, owner);

        // Keep one quote per commercial step, including the customer-approved
        // version used by the won opportunity and completed contract.
        var seeds = new (int OppIdx, QuoteMethod Method, QuoteStatus Status, int ValidDays, string Label)[]
        {
            (0, QuoteMethod.UnitCost, QuoteStatus.Draft,             45, "Nhà phố Nguyễn Văn An · dự toán concept"),
            (1, QuoteMethod.Boq,      QuoteStatus.CustomerApproved,  45, "Nhà phố Trần Thị Bảo · khách đã duyệt"),
            (2, QuoteMethod.Boq,      QuoteStatus.CustomerApproved,  30, "Nhà máy may An Phú · khách đã duyệt"),
            (3, QuoteMethod.UnitCost, QuoteStatus.CustomerApproved,  30, "Showroom Thành Đạt · khách đã duyệt"),
            (5, QuoteMethod.Boq,      QuoteStatus.Rejected,          30, "Mở rộng nhà phố Nguyễn Văn An · khách từ chối"),
            (4, QuoteMethod.UnitCost, QuoteStatus.CustomerApproved,  60, "Cải tạo trụ sở Tân Phúc · khách đã duyệt"),
            (0, QuoteMethod.Boq,      QuoteStatus.Approved,          45, "Nhà phố Nguyễn Văn An · báo giá thiết kế đã duyệt"),
            (3, QuoteMethod.Boq,      QuoteStatus.CustomerApproved,  30, "Showroom Thành Đạt · báo giá thi công riêng đã duyệt"),
        };

        var snapshotQuoteId = 0;
        for (var i = 0; i < seeds.Length; i++)
        {
            var (oppIdx, method, status, validDays, label) = seeds[i];
            if (oppIdx >= sampleOpps.Count) continue;

            var opp = sampleOpps[oppIdx];
            var code = $"QT-SAMPLE-{i + 1:D3}";
            if (deletedQuoteCodes.Contains(code)) continue;
            var sampleNote = $"{SampleQuoteNoteMarker} {label}";
            var existing = db.Quotes.OrderBy(q => q.Id).FirstOrDefault(q => q.Code == code
                || q.Note == sampleNote);
            if (existing is not null)
            {
                continue;
            }
            var eventAt = status is QuoteStatus.CustomerApproved or QuoteStatus.Rejected
                ? opp.ClosedAt ?? now
                : now;
            var validUntil = eventAt.AddDays(validDays);

            var quote = new Quote
            {
                Code = code,
                OpportunityId = opp.Id,
                OwnerUserId = opp.OwnerUserId,
                Method = method,
                Version = 1,
                DiscountPercent = i % 3 == 0 ? 0m : (i % 3 == 1 ? 5m : 10m),
                VatPercent = method == QuoteMethod.Boq ? 10m : 8m,
                ValidUntil = validUntil,
                Note = sampleNote,
                Status = status,
                CreatedAt = eventAt.AddDays(-5),
                UpdatedAt = eventAt.AddHours(-1),
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
            };

            if (method == QuoteMethod.UnitCost)
            {
                quote.AreaSqm = 100m + i * 20m;
                quote.UnitPricePerSqm = 6_500_000m + i * 800_000m;
                quote.PackageDescription = $"Dự toán theo suất đầu tư cho {opp.Name}.";
                quote.RateSource = QuoteRateSource.Override;
                quote.RateOverrideReason = "Đơn giá tham khảo theo khảo sát và phạm vi sơ bộ của công trình.";
                quote.RateOverrideByUserId = owner.Id;
                quote.RateOverrideAt = quote.CreatedAt;
            }
            else
            {
                quote.Items = new List<QuoteItem>
                {
                    NewItem("BOQ-001", "Bê tông móng M300",       "m3", 25m,    1_450_000m, 1),
                    NewItem("BOQ-002", "Cốt thép D16",             "kg", 1_200m,   24_500m, 2),
                    NewItem("BOQ-003", "Ván khuôn thép",           "m2", 180m,    85_000m, 3),
                    NewItem("BOQ-004", "Sơn Dulux nội thất",       "m2", 350m,    75_000m, 4),
                    NewItem("BOQ-005", "Cửa nhôm kính Xingfa",     "bộ", 8m,   5_500_000m, 5),
                };
            }

            RecomputeTotals(quote);
            if (status != QuoteStatus.Draft)
            {
                // A quote past Draft was sent for approval, so it has a type and a cost (80% of the discounted price).
                quote.Type = ContractType.Construction;
                quote.ExpectedCost = Math.Round(quote.Subtotal * (1 - quote.DiscountPercent / 100m) * 0.8m, 2);
            }
            StampWorkflowTimestamps(quote, owner.Id, approver.Id, eventAt);

            db.Quotes.Add(quote);
            db.SaveChanges();
            if (method == QuoteMethod.UnitCost && status == QuoteStatus.Draft)
            {
                snapshotQuoteId = quote.Id;
            }

            var checker = ResolveOtherRoleUser(db,
                RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Crm), owner);
            WriteApprovalLogs(db, quote, owner.Id, checker.Id, approver.Id, eventAt);
            db.SaveChanges();
        }

        // Bonus: give a unit-cost seeded quote a V2 snapshot so the /versions
        // tab and diff have something to render out of the box.
        if (snapshotQuoteId > 0)
        {
            AttachVersionSnapshot(db, snapshotQuoteId, owner.Id, now);
        }
    }

    /// <summary>
    /// Sets Submitted/Approved/Sent/Closed timestamps consistent with the
    /// seeded <see cref="QuoteStatus"/> so timeline UI reads sensibly.
    /// </summary>
    private static void StampWorkflowTimestamps(Quote q, int userId, int approverId, DateTime now)
    {
        if (q.Status is not (QuoteStatus.Draft or QuoteStatus.Cancelled))
            q.ApprovalApproverUserId = approverId;
        switch (q.Status)
        {
            case QuoteStatus.PendingApproval:
                q.SubmittedAt = now.AddHours(-3);
                q.SubmittedByUserId = userId;
                break;
            case QuoteStatus.Approved:
                q.SubmittedAt = now.AddDays(-1);
                q.SubmittedByUserId = userId;
                q.ApprovedAt = now.AddHours(-5);
                q.ApprovedByUserId = approverId;
                break;
            case QuoteStatus.SentToCustomer:
                q.SubmittedAt = now.AddDays(-2);
                q.SubmittedByUserId = userId;
                q.ApprovedAt = now.AddDays(-1);
                q.ApprovedByUserId = approverId;
                q.SentAt = now.AddHours(-4);
                q.SentByUserId = userId;
                break;
            case QuoteStatus.CustomerApproved:
                q.SubmittedAt = now.AddDays(-4);
                q.SubmittedByUserId = userId;
                q.ApprovedAt = now.AddDays(-3);
                q.ApprovedByUserId = approverId;
                q.SentAt = now.AddDays(-2);
                q.SentByUserId = userId;
                q.ClosedAt = now.AddHours(-2);
                break;
            case QuoteStatus.Rejected:
                q.SubmittedAt = now.AddDays(-5);
                q.SubmittedByUserId = userId;
                q.ApprovedAt = now.AddDays(-4);
                q.ApprovedByUserId = approverId;
                q.SentAt = now.AddDays(-3);
                q.SentByUserId = userId;
                q.ClosedAt = now.AddDays(-1);
                break;
            case QuoteStatus.Expired:
                q.SubmittedAt = now.AddDays(-15);
                q.SubmittedByUserId = userId;
                q.ApprovedAt = now.AddDays(-14);
                q.ApprovedByUserId = approverId;
                q.SentAt = now.AddDays(-12);
                q.SentByUserId = userId;
                break;
            case QuoteStatus.Cancelled:
                q.ClosedAt = now.AddHours(-6);
                break;
        }
    }

    /// <summary>Emits a Create log plus every intermediate transition matching the final status.</summary>
    private static void WriteApprovalLogs(AppDbContext db, Quote quote, int userId, int checkerId, int approverId,
        DateTime now)
    {
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quote.Id,
            Action = QuoteWorkflowAction.Create,
            FromStatus = null,
            ToStatus = QuoteStatus.Draft,
            ByUserId = userId,
            Note = "Seed mẫu.",
            CreatedAt = quote.CreatedAt,
        });

        // For every status we traversed, emit the matching action log.
        var chain = quote.Status switch
        {
            QuoteStatus.PendingApproval => new[] { QuoteWorkflowAction.Submit },
            QuoteStatus.Approved => new[] { QuoteWorkflowAction.Submit, QuoteWorkflowAction.Approve },
            QuoteStatus.SentToCustomer => new[] { QuoteWorkflowAction.Submit, QuoteWorkflowAction.Approve, QuoteWorkflowAction.Send },
            QuoteStatus.CustomerApproved => new[] { QuoteWorkflowAction.Submit, QuoteWorkflowAction.Approve, QuoteWorkflowAction.Send, QuoteWorkflowAction.CustomerApprove },
            QuoteStatus.Rejected => new[] { QuoteWorkflowAction.Submit, QuoteWorkflowAction.Approve, QuoteWorkflowAction.Send, QuoteWorkflowAction.CustomerReject },
            QuoteStatus.Expired => new[] { QuoteWorkflowAction.Submit, QuoteWorkflowAction.Approve, QuoteWorkflowAction.Send },
            QuoteStatus.Cancelled => new[] { QuoteWorkflowAction.Cancel },
            _ => Array.Empty<QuoteWorkflowAction>(),
        };
        var progress = QuoteStatus.Draft;
        var stamp = quote.CreatedAt;
        foreach (var action in chain)
        {
            var (to, at) = action switch
            {
                QuoteWorkflowAction.Submit => (QuoteStatus.PendingApproval, quote.SubmittedAt ?? stamp.AddMinutes(5)),
                QuoteWorkflowAction.Approve => (QuoteStatus.Approved, quote.ApprovedAt ?? stamp.AddMinutes(10)),
                QuoteWorkflowAction.Send => (QuoteStatus.SentToCustomer, quote.SentAt ?? stamp.AddMinutes(15)),
                QuoteWorkflowAction.CustomerApprove => (QuoteStatus.CustomerApproved, quote.ClosedAt ?? stamp.AddMinutes(20)),
                QuoteWorkflowAction.CustomerReject => (QuoteStatus.Rejected, quote.ClosedAt ?? stamp.AddMinutes(20)),
                QuoteWorkflowAction.Cancel => (QuoteStatus.Cancelled, quote.ClosedAt ?? stamp.AddMinutes(20)),
                _ => (progress, stamp),
            };
            if (action == QuoteWorkflowAction.Approve)
                AppendLog(db, quote.Id, QuoteWorkflowAction.ApproveStep, progress, progress, checkerId,
                    at.AddHours(-1), null);
            AppendLog(db, quote.Id, action, progress, to, action == QuoteWorkflowAction.Approve ? approverId : userId, at,
                action == QuoteWorkflowAction.CustomerReject ? "Khách yêu cầu giảm giá." : null);
            progress = to;
            stamp = at;
        }
        _ = now;
    }

    /// <summary>
    /// Snapshots the current quote into <see cref="QuoteVersionSnapshot"/>
    /// and bumps Version to 2 so the Versions tab has V1 (frozen) + V2
    /// (current) to compare.
    /// </summary>
    private static void AttachVersionSnapshot(AppDbContext db, int quoteId, int userId, DateTime now)
    {
        var quote = db.Quotes.Include(q => q.Items).FirstOrDefault(q => q.Id == quoteId);
        if (quote is null) return;

        db.QuoteVersionSnapshots.Add(new QuoteVersionSnapshot
        {
            QuoteId = quote.Id,
            VersionNumber = quote.Version,
            Method = quote.Method,
            AreaSqm = quote.AreaSqm,
            UnitPricePerSqm = quote.UnitPricePerSqm,
            PackageDescription = quote.PackageDescription,
            MaterialRateRevisionId = quote.MaterialRateRevisionId,
            PricingEffectiveDate = quote.PricingEffectiveDate,
            CatalogUnitPricePerSqm = quote.CatalogUnitPricePerSqm,
            RateSource = quote.RateSource,
            RateOverrideReason = quote.RateOverrideReason,
            RateOverrideByUserId = quote.RateOverrideByUserId,
            RateOverrideAt = quote.RateOverrideAt,
            Subtotal = quote.Subtotal,
            DiscountPercent = quote.DiscountPercent,
            VatPercent = quote.VatPercent,
            GrandTotal = quote.GrandTotal,
            ItemsJson = System.Text.Json.JsonSerializer.Serialize(
                quote.Items.OrderBy(i => i.SortOrder)
                    .Select(i => new { i.Id, i.ItemCode, i.Name, i.Unit, i.Quantity, i.UnitPrice, i.Amount, i.SortOrder })),
            CreatedAt = now.AddHours(-2),
            CreatedByUserId = userId,
        });
        quote.Version = 2;
        // Bump the totals a bit so V1 vs V2 diff is visible.
        if (quote.Method == QuoteMethod.UnitCost && quote.AreaSqm.HasValue)
        {
            quote.AreaSqm = quote.AreaSqm.Value + 20m;
        }
        else if (quote.Items.Count > 0)
        {
            quote.Items[0].Quantity += 5m;
            quote.Items[0].Amount = decimal.Round(quote.Items[0].Quantity * quote.Items[0].UnitPrice, 2, MidpointRounding.AwayFromZero);
        }
        RecomputeTotals(quote);
        AppendLog(db, quote.Id, QuoteWorkflowAction.NewVersion, QuoteStatus.Draft, QuoteStatus.Draft, userId, now.AddHours(-1),
            $"Tạo bản nháp V{quote.Version} để so sánh phương án giá.");
        db.SaveChanges();
    }

    private static QuoteItem NewItem(string code, string name, string unit, decimal qty, decimal price, int sort) => new()
    {
        ItemCode = code,
        Name = name,
        Unit = unit,
        Quantity = qty,
        UnitPrice = price,
        Amount = decimal.Round(qty * price, 2, MidpointRounding.AwayFromZero),
        SortOrder = sort,
    };

    private static void RecomputeTotals(Quote q)
    {
        var subtotal = q.Method == QuoteMethod.Boq
            ? q.Items.Sum(i => i.Amount)
            : decimal.Round((q.AreaSqm ?? 0m) * (q.UnitPricePerSqm ?? 0m), 2, MidpointRounding.AwayFromZero);
        var afterDiscount = subtotal * (1 - q.DiscountPercent / 100m);
        var vat = afterDiscount * (q.VatPercent / 100m);
        q.Subtotal = decimal.Round(subtotal, 2, MidpointRounding.AwayFromZero);
        q.GrandTotal = decimal.Round(afterDiscount + vat, 2, MidpointRounding.AwayFromZero);
    }

    private static void AppendLog(AppDbContext db, int quoteId, QuoteWorkflowAction action,
        QuoteStatus from, QuoteStatus to, int userId, DateTime at, string? note = null)
    {
        db.QuoteApprovalLogs.Add(new QuoteApprovalLog
        {
            QuoteId = quoteId,
            Action = action,
            FromStatus = from,
            ToStatus = to,
            ByUserId = userId,
            Note = note,
            CreatedAt = at,
        });
    }

    internal const string SampleContractMarker = "[SAMPLE_CONTRACT]";
    /// <summary>Approved lighting VO on the closed Tân Phúc sample; part of its settlement value.</summary>
    private const decimal SampleClosedContractVoValue = 18_000_000m;

    private static void SeedContractContinuations(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string contractNumber = "HD-SAMPLE-CONT-001";
        // The contract number is unique; pursuit names are editable and may repeat.
        // Preserve the existing pair, including legacy rows and user-edited names.
        if (db.Contracts.Any(x => x.ContractNumber == contractNumber)) return;
        var source = db.Contracts.SingleOrDefault(x => x.ContractNumber == "HD-SAMPLE-003" && x.Direction == ContractDirection.Upstream &&
            x.Note != null && x.Note.StartsWith(SampleContractMarker));
        if (source is null || source.SignedDate is null || source.Status is ContractStatus.Draft or ContractStatus.Cancelled) return;
        const string name = "An Phú – mở rộng thiết kế nhà điều hành";
        var opportunity = new Opportunity
        {
            Name = name,
            CustomerId = source.CustomerId,
            OperationalProjectId = source.OperationalProjectId,
            OwnerUserId = owner.Id,
            SourceContractId = source.Id,
            ContinuationKind = "Expansion",
            ContinuationReason = "Chủ đầu tư An Phú trao đổi thiết kế thêm khu nhà điều hành; cần thương lượng phạm vi và ngân sách riêng.",
            // Past Cổng 1: it already holds a draft contract.
            Stage = OpportunityStage.Proposal,
            EstimatedValue = 350000000,
            WinProbability = 20,
            ExpectedCloseDate = now.AddDays(30),
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
        };
        db.Contracts.Add(new Contract
        {
            ContractNumber = contractNumber,
            CustomerId = source.CustomerId,
            OperationalProjectId = source.OperationalProjectId,
            Opportunity = opportunity,
            OwnerUserId = owner.Id,
            SourceContractId = source.Id,
            ContinuationKind = "Expansion",
            ContinuationReason = opportunity.ContinuationReason,
            Direction = ContractDirection.Upstream,
            Type = ContractType.Design,
            Status = ContractStatus.Draft,
            Value = 350000000,
            ScopeOfWork = "Thiết kế khu nhà điều hành mở rộng Nhà máy may An Phú – dự thảo, chưa ký.",
            Note = "[SAMPLE] Hợp đồng phát triển mới từ quan hệ khách hàng An Phú.",
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
        });
        // Save the new graph together so a failed contract insert cannot
        // leave an orphaned seeded pursuit for a later run to guess at.
        db.SaveChanges();
    }

    private static void SeedContractCareActivities(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var contract = db.Contracts.SingleOrDefault(item => item.ContractNumber == "HD-SAMPLE-003"
            && item.Direction == ContractDirection.Upstream && item.Note != null
            && item.Note.StartsWith(SampleContractMarker));
        if (contract is null || db.ContractCareActivities.Any(item => item.ContractId == contract.Id)) return;
        db.ContractCareActivities.AddRange(
            new ContractCareActivity
            {
                ContractId = contract.Id,
                Type = CustomerActivityType.Call,
                Content = "Trao đổi với đại diện May mặc An Phú về lịch kiểm tra tiến độ thi công nhà máy và các hồ sơ cần chuẩn bị.",
                OccurredAt = now.AddDays(-3),
                CreatedAt = now.AddDays(-3),
                CreatedByUserId = owner.Id,
            },
            new ContractCareActivity
            {
                ContractId = contract.Id,
                Type = CustomerActivityType.Meeting,
                Content = "Họp cùng Chủ đầu tư tại công trường An Phú; ghi nhận yêu cầu phối hợp bàn giao khu vực lắp đặt thiết bị. Nội dung thay đổi phạm vi phải xử lý qua VO.",
                OccurredAt = now.AddDays(-1),
                CreatedAt = now.AddDays(-1),
                CreatedByUserId = owner.Id,
            });
        db.SaveChanges();
    }

    /// <summary>
    /// Seeds a curated set of sample contracts spanning every
    /// <see cref="ContractStatus"/> so filters, badges and the
    /// "deadline within 30 days" warning have real rows to render.
    /// Uses existing sample customers so the FK is always valid.
    /// Idempotent via the note-marker guard used elsewhere in this file.
    /// </summary>
    private static void SeedContracts(AppDbContext db, ApplicationUser owner, DateTime now, string? webRootPath = null)
    {
        SeedContractHeaders(db, owner, now);
        SeedContractMilestones(db, now);
        SeedContractAppendices(db, owner, now);
        SeedContractAttachments(db, owner, now, webRootPath);
    }

    private static void SeedContractHeaders(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var deletedContractNumbers = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.Contract)
            .Select(item => item.ResourceKey).ToHashSet();
        var sampleOpportunities = GetCoreOpportunities(db)
            .OrderBy(o => o.Id)
            .ToList();
        if (sampleOpportunities.Count == 0) return;

        var sampleQuotes = db.Quotes
            .Where(q => q.Note != null && q.Note.StartsWith(SampleQuoteNoteMarker))
            .OrderByDescending(q => q.Status == QuoteStatus.CustomerApproved)
            .ThenBy(q => q.Id)
            .ToList()
            .Where(q => q.Status is QuoteStatus.Approved or QuoteStatus.SentToCustomer or QuoteStatus.CustomerApproved)
            .GroupBy(q => q.OpportunityId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var usedQuoteIds = new HashSet<int>();

        // (opportunityIdx, status, signedOffsetDays, durationDays, value, label)
        // The InProgress row uses a short remaining window on purpose so
        // the FE red badge (endDate - now ≤ 30 days) has a live example.
        var seeds = new (int CustIdx, ContractType Type, ContractStatus Status, int SignedOffset, int DurationDays, decimal Value, string Label)[]
        {
            (0, ContractType.Design, ContractStatus.Draft, 0, 180, 250_000_000m, "Nhà phố Nguyễn Văn An · dự thảo hợp đồng thiết kế"),
            (1, ContractType.DesignAndBuild, ContractStatus.Signed, -20, 200, 850_000_000m, "Nhà phố Trần Thị Bảo · đã ký, chuẩn bị triển khai"),
            (2, ContractType.DesignAndBuild, ContractStatus.InProgress, -90, 100, 1_500_000_000m, "Nhà máy may An Phú · đang thi công"),
            (3, ContractType.DesignAndBuild, ContractStatus.InProgress, -30, 240, 620_000_000m, "Showroom Nội thất Thành Đạt · đang thi công"),
            (3, ContractType.Construction, ContractStatus.OnHold, -30, 180, 480_000_000m, "Showroom Nội thất Thành Đạt · tạm dừng"),
            (4, ContractType.DesignAndBuild, ContractStatus.Liquidated, -240, 180, 980_000_000m, "Trụ sở Gia dụng Tân Phúc · đã bàn giao"),
        };

        for (var index = 0; index < seeds.Length; index++)
        {
            var (opportunityIdx, type, status, signedOffset, durationDays, value, label) = seeds[index];
            var opportunity = sampleOpportunities[opportunityIdx % sampleOpportunities.Count];
            var quote = sampleQuotes.GetValueOrDefault(opportunity.Id)?
                .FirstOrDefault(item => !usedQuoteIds.Contains(item.Id));
            var signedDate = status == ContractStatus.Draft ? (DateTime?)null : now.AddDays(signedOffset);
            var startDate = signedDate?.AddDays(7);
            var endDate = startDate?.AddDays(durationDays);
            // Tân Phúc closed per QT-06: final account 20 days after handover (value incl. the
            // approved lighting VO), liquidation once the warranty payment was collected.
            var closing = ContractStatuses.Closed.Contains(status) && endDate is { } handover
                ? (Settled: handover.AddDays(20).Date, Value: value + SampleClosedContractVoValue,
                    Liquidated: status == ContractStatus.Liquidated ? handover.AddDays(43).Date : (DateTime?)null)
                : default;
            var number = $"HD-SAMPLE-{index + 1:D3}";
            if (deletedContractNumbers.Contains(number)) continue;
            var sampleNote = $"{SampleContractMarker} {label}";
            var existing = db.Contracts.FirstOrDefault(contract =>
                contract.ContractNumber == number || contract.Note == sampleNote);
            if (existing is not null)
            {
                if (existing.Type == ContractType.Unclassified)
                {
                    existing.Direction = ContractDirection.Upstream;
                    existing.Type = type;
                }
                // Do not overwrite an admin-managed relationship on rerun.
                if (existing.QuoteId.HasValue) usedQuoteIds.Add(existing.QuoteId.Value);
                // A sample contract closed before Quyết toán had a date and value gets them once.
                if (ContractStatuses.Closed.Contains(existing.Status) && existing.SettledDate is null &&
                    closing.Settled != default)
                {
                    existing.SettledDate = closing.Settled;
                    existing.SettlementValue = closing.Value;
                }
                continue;
            }

            if (quote is null) continue;
            usedQuoteIds.Add(quote.Id);

            db.Contracts.Add(new Contract
            {
                ContractNumber = number,
                CustomerId = opportunity.CustomerId,
                Direction = ContractDirection.Upstream,
                Type = type,
                OpportunityId = opportunity.Id,
                QuoteId = quote.Id,
                OwnerUserId = owner.Id,
                Status = status,
                SignedDate = signedDate,
                StartDate = startDate,
                EndDate = endDate,
                Value = value,
                SettledDate = closing.Settled == default ? null : closing.Settled,
                SettlementValue = closing.Settled == default ? null : closing.Value,
                LiquidatedDate = closing.Liquidated,
                ScopeOfWork = type switch
                {
                    ContractType.Design => "Lập phương án concept và hồ sơ thiết kế nhà phố.",
                    ContractType.Construction => "Thi công phần thô, MEP và hoàn thiện theo hồ sơ thiết kế được duyệt.",
                    _ => "Thiết kế và thi công trọn gói theo phạm vi được hai bên phê duyệt.",
                },
                Note = sampleNote,
                CreatedAt = now.AddDays(signedOffset).AddDays(-3),
                UpdatedAt = now.AddHours(-1),
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
            });
        }

        const string downstreamNumber = "HD-SAMPLE-NCC-001";
        var downstreamNote = $"{SampleContractMarker} Cung cấp thiết bị điện cho dự án Nhà máy may An Phú";
        if (!deletedContractNumbers.Contains(downstreamNumber) &&
            !db.Contracts.Any(contract => contract.ContractNumber == downstreamNumber || contract.Note == downstreamNote))
        {
            var projectCustomer = GetCoreCustomers(db)[2];
            var project = projectCustomer is null
                ? null
                : db.OperationalProjects.FirstOrDefault(item =>
                    item.CustomerId == projectCustomer.Id &&
                    item.Note != null && item.Note.StartsWith(SampleOperationalProjectMarker));
            var vendor = db.Vendors.FirstOrDefault(item => item.VendorCode == "NCC-ELECTRIC-01");
            if (project is not null && vendor is not null)
            {
                db.Contracts.Add(new Contract
                {
                    ContractNumber = downstreamNumber,
                    CustomerId = project.CustomerId,
                    Direction = ContractDirection.Downstream,
                    Type = ContractType.Supply,
                    VendorId = vendor.Id,
                    OperationalProjectId = project.Id,
                    OwnerUserId = owner.Id,
                    Status = ContractStatus.Signed,
                    SignedDate = now.AddDays(-15),
                    StartDate = now.AddDays(-8),
                    EndDate = now.AddDays(75),
                    Value = 320_000_000m,
                    ScopeOfWork = "Cung cấp tủ điện, dây cáp và thiết bị đóng cắt theo tiến độ thi công.",
                    Note = downstreamNote,
                    CreatedAt = now.AddDays(-18),
                    UpdatedAt = now.AddHours(-1),
                    CreatedByUserId = owner.Id,
                    UpdatedByUserId = owner.Id,
                });
            }
        }

        db.SaveChanges();
    }

    /// <summary>
    /// Attach a canonical 30-30-30-10 payment schedule to every non-draft
    /// sample contract that does not already have milestones so the payment
    /// schedule (NIH-103) has real data out of the box. Drafts intentionally
    /// have none — they mirror the "in progress" state of a real drafting
    /// session.
    ///
    /// Runs independently of the header seeder so upgrading an install that
    /// already had contracts (but no milestones) still back-fills them.
    /// </summary>
    private static void SeedContractMilestones(AppDbContext db, DateTime now)
    {
        var contracts = db.Contracts
            .Where(c => c.Note != null && c.Note.StartsWith(SampleContractMarker)
                     && c.Status != ContractStatus.Draft
                     && c.SignedDate != null)
            .OrderBy(c => c.ContractNumber)
            .ToList();
        var accountantId = db.Users
            .Where(user => user.IsActive && user.RoleEntity != null && user.RoleEntity.Code == RbacRoleCodes.Accountant)
            .OrderBy(user => user.Id)
            .Select(user => (int?)user.Id)
            .FirstOrDefault();

        var newlyPaid = new List<ContractPaymentMilestone>();
        foreach (var c in contracts)
        {
            var start = c.StartDate ?? c.SignedDate!.Value;
            var end = c.EndDate ?? start.AddDays(180);
            var mid = start.AddTicks((end - start).Ticks / 2);
            var milestones = new[]
            {
                new ContractPaymentMilestone { ContractId = c.Id, Order = 1, Name = "Đợt 1 - Tạm ứng khi ký HĐ", PercentValue = 30m, DueDate = c.SignedDate!.Value.AddDays(7), Status = PaymentMilestoneStatus.Paid, CreatedAt = now, UpdatedAt = now },
                new ContractPaymentMilestone { ContractId = c.Id, Order = 2, Name = "Đợt 2 - Nghiệm thu tiến độ", PercentValue = 30m, DueDate = mid, Status = ContractStatuses.Closed.Contains(c.Status) ? PaymentMilestoneStatus.Paid : PaymentMilestoneStatus.Requested, CreatedAt = now, UpdatedAt = now },
                new ContractPaymentMilestone { ContractId = c.Id, Order = 3, Name = "Đợt 3 - Bàn giao", PercentValue = 30m, DueDate = end, Status = ContractStatuses.Closed.Contains(c.Status) ? PaymentMilestoneStatus.Paid : PaymentMilestoneStatus.Pending, CreatedAt = now, UpdatedAt = now },
                new ContractPaymentMilestone { ContractId = c.Id, Order = 4, Name = "Đợt 4 - Quyết toán bảo hành", PercentValue = 10m, DueDate = end.AddDays(30), Status = ContractStatuses.Closed.Contains(c.Status) ? PaymentMilestoneStatus.Paid : PaymentMilestoneStatus.Pending, CreatedAt = now, UpdatedAt = now },
            };
            foreach (var milestone in milestones)
            {
                var row = db.ContractPaymentMilestones.FirstOrDefault(existing => existing.ContractId == c.Id
                    && existing.Order == milestone.Order);
                if (row is null)
                {
                    db.ContractPaymentMilestones.Add(milestone);
                    row = milestone;
                    if (row.Status == PaymentMilestoneStatus.Paid) newlyPaid.Add(row);
                }
                // A requested or paid milestone needs its accountant, and a paid one its payment
                // date, or the payment schedule cannot be saved again.
                if (row.Status == PaymentMilestoneStatus.Pending) continue;
                row.ResponsibleAccountantUserId ??= accountantId;
                if (row.Status == PaymentMilestoneStatus.Requested) row.RequestedAt ??= now;
                if (row.Status == PaymentMilestoneStatus.Paid)
                    row.ActualPaymentDate ??= (row.DueDate < now ? row.DueDate!.Value : now).Date;
            }
        }
        // Money in comes from receipts, so a sample instalment marked paid needs one too.
        CashReceiptBackfill.AddMissing(db, newlyPaid, SiteSettings.DefaultUsdVndRate);
        db.SaveChanges();
    }

    /// <summary>
    /// Seed a variety of Variation Orders so every VO status (Draft,
    /// Submitted, Approved, Rejected) appears on at least one sample
    /// contract and reviewers land on a realistic mix of pending / decided
    /// rows. Idempotent — skips a contract that already has any VOs.
    /// </summary>
    private static void SeedContractAppendices(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var contracts = db.Contracts
            .Where(c => c.Note != null && c.Note.StartsWith(SampleContractMarker)
                     && c.Status != ContractStatus.Draft
                     && c.Direction == ContractDirection.Upstream)
            .OrderBy(c => c.Id)
            .ToList();
        // A VO is decided by a manager who can see every contract, not by the Sales author.
        var decider = ResolveOtherRoleUser(db, RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Crm), owner);
        foreach (var c in contracts)
        {
            switch (c.Status)
            {
                case ContractStatus.InProgress:
                    // Two VOs so header currentValue reflects a realistic
                    // stack, plus a rejected one so reviewers see the
                    // "Rejected" style out of the box.
                    AddMissingContractAppendices(db, c.Id,
                        new ContractAppendix
                        {
                            ContractId = c.Id,
                            VoNumber = 1,
                            Title = "Bổ sung hạng mục vách kính",
                            Reason = "Khách hàng yêu cầu thêm 2 vách kính cường lực + phụ kiện.",
                            ValueDelta = 45_000_000m,
                            Status = ContractAppendixStatus.Approved,
                            SubmittedAt = now.AddDays(-14),
                            SubmittedByUserId = owner.Id,
                            DecidedAt = now.AddDays(-12),
                            DecidedByUserId = decider.Id,
                            DecisionNote = "Đã đối chiếu bảng chi phí — chấp thuận.",
                            CreatedByUserId = owner.Id,
                            UpdatedByUserId = owner.Id,
                            CreatedAt = now.AddDays(-16),
                            UpdatedAt = now.AddDays(-12),
                        },
                        new ContractAppendix
                        {
                            ContractId = c.Id,
                            VoNumber = 2,
                            Title = "Thay đổi màu sơn ngoại thất",
                            Reason = "Đội thiết kế đề xuất bảng màu mới; chờ Sales Manager duyệt.",
                            ValueDelta = -8_500_000m,
                            Status = ContractAppendixStatus.Rejected,
                            SubmittedAt = now.AddDays(-4),
                            SubmittedByUserId = owner.Id,
                            DecidedAt = now.AddDays(-2),
                            DecidedByUserId = decider.Id,
                            DecisionNote = "Cần bổ sung mẫu vật liệu trước khi trình lại.",
                            CreatedByUserId = owner.Id,
                            UpdatedByUserId = owner.Id,
                            CreatedAt = now.AddDays(-6),
                            UpdatedAt = now.AddDays(-2),
                        });
                    break;
                case ContractStatus.Settled:
                case ContractStatus.Liquidated:
                    AddMissingContractAppendices(db, c.Id, new ContractAppendix
                    {
                        ContractId = c.Id,
                        VoNumber = 1,
                        Title = "Nâng cấp hệ thống chiếu sáng",
                        Reason = "Bổ sung 12 đèn downlight LED theo yêu cầu KH.",
                        ValueDelta = SampleClosedContractVoValue,
                        Status = ContractAppendixStatus.Approved,
                        SubmittedAt = now.AddDays(-200),
                        SubmittedByUserId = owner.Id,
                        DecidedAt = now.AddDays(-195),
                        DecidedByUserId = decider.Id,
                        DecisionNote = "Đã bàn giao — quyết toán.",
                        CreatedByUserId = owner.Id,
                        UpdatedByUserId = owner.Id,
                        CreatedAt = now.AddDays(-205),
                        UpdatedAt = now.AddDays(-195),
                    });
                    break;
                case ContractStatus.Signed:
                    // Signed contracts have a Draft VO so Sales can see
                    // the editable state on first login.
                    AddMissingContractAppendices(db, c.Id, new ContractAppendix
                    {
                        ContractId = c.Id,
                        VoNumber = 1,
                        Title = "Đề xuất bổ sung sàn gỗ tự nhiên",
                        Reason = "Nháp — đang lấy báo giá vật liệu.",
                        ValueDelta = 32_000_000m,
                        Status = ContractAppendixStatus.Draft,
                        CreatedByUserId = owner.Id,
                        UpdatedByUserId = owner.Id,
                        CreatedAt = now.AddDays(-2),
                        UpdatedAt = now.AddDays(-1),
                    });
                    break;
                case ContractStatus.OnHold:
                    AddMissingContractAppendices(db, c.Id, new ContractAppendix
                    {
                        ContractId = c.Id,
                        VoNumber = 1,
                        Title = "Điều chỉnh vật liệu ốp lát",
                        Reason = "Chuyển đá nhân tạo sang đá tự nhiên theo đề xuất khách.",
                        ValueDelta = 28_000_000m,
                        Status = ContractAppendixStatus.Submitted,
                        SubmittedAt = now.AddDays(-3),
                        SubmittedByUserId = owner.Id,
                        CreatedByUserId = owner.Id,
                        UpdatedByUserId = owner.Id,
                        CreatedAt = now.AddDays(-5),
                        UpdatedAt = now.AddDays(-3),
                    });
                    break;
            }
        }
        db.SaveChanges();
    }

    private static void AddMissingContractAppendices(AppDbContext db, int contractId,
        params ContractAppendix[] appendices)
    {
        foreach (var appendix in appendices)
        {
            var key = AppendixSeedKey(contractId, appendix.VoNumber);
            if (!db.ContractAppendices.Any(existing => existing.ContractId == contractId
                    && existing.VoNumber == appendix.VoNumber) &&
                !db.SeededRootDeletions.Any(item => item.ResourceType == nameof(ContractAppendix) && item.ResourceKey == key))
            {
                db.ContractAppendices.Add(appendix);
            }
        }
    }

    internal static string AppendixSeedKey(int contractId, int number) => $"{contractId}:{number}";

    /// <summary>
    /// Seed contract attachments — one signed-scan placeholder for every
    /// non-Draft sample contract (needed to unlock the Signed→InProgress
    /// transition), plus a supporting document on InProgress rows so the
    /// Documents tab shows a realistic mixed list.
    ///
    /// When <paramref name="webRootPath"/> is supplied the seeder also
    /// self-heals a physical placeholder PDF at
    /// <c>wwwroot/files/contracts/sample-scan.pdf</c> so the download link
    /// on every seeded scan row actually resolves on a fresh install.
    /// </summary>
    private static void SeedContractAttachments(
        AppDbContext db, ApplicationUser owner, DateTime now, string? webRootPath = null)
    {
        const string SamplePlaceholderPath = "/files/contracts/sample-scan.pdf";
        const string SamplePlaceholderName = "sample-scan.pdf";
        long placeholderSize = 128_000;

        // Phase 1 — self-heal physical placeholder file whenever webRoot is
        // known. Runs on every boot so wiping the file store rehydrates
        // without a DB reset.
        if (!string.IsNullOrEmpty(webRootPath))
        {
            var storageDir = Path.Combine(webRootPath, "files", "contracts");
            Directory.CreateDirectory(storageDir);
            var fullPath = Path.Combine(storageDir, SamplePlaceholderName);
            if (!File.Exists(fullPath))
            {
                File.WriteAllBytes(fullPath, BuildPlaceholderPdf("Sample signed contract scan"));
            }
            placeholderSize = new FileInfo(fullPath).Length;
        }

        var contracts = db.Contracts
            .Where(c => c.Note != null && c.Note.StartsWith(SampleContractMarker)
                     && c.Status != ContractStatus.Draft)
            .ToList();
        foreach (var c in contracts)
        {
            if (!db.ContractAttachments.Any(a => a.ContractId == c.Id
                && a.Kind == ContractAttachmentKind.SignedScan
                && a.FilePath == SamplePlaceholderPath))
            {
                db.ContractAttachments.Add(new ContractAttachment
                {
                    ContractId = c.Id,
                    Kind = ContractAttachmentKind.SignedScan,
                    FilePath = SamplePlaceholderPath,
                    OriginalFileName = $"{c.ContractNumber}-scan.pdf",
                    FileSize = placeholderSize,
                    ContentType = "application/pdf",
                    Label = "Bản scan hợp đồng đã ký",
                    CreatedAt = now.AddDays(-1),
                    UploadedByUserId = owner.Id,
                });
            }

            // Supporting document on InProgress rows so the Documents tab
            // demonstrates a mixed list + delete flow out of the box.
            if (c.Status == ContractStatus.InProgress
                && !db.ContractAttachments.Any(a => a.ContractId == c.Id
                    && a.Kind == ContractAttachmentKind.Supporting
                    && a.FilePath == SamplePlaceholderPath
                    && a.OriginalFileName == $"{c.ContractNumber}-boq.pdf"))
            {
                db.ContractAttachments.Add(new ContractAttachment
                {
                    ContractId = c.Id,
                    Kind = ContractAttachmentKind.Supporting,
                    FilePath = SamplePlaceholderPath,
                    OriginalFileName = $"{c.ContractNumber}-boq.pdf",
                    FileSize = placeholderSize,
                    ContentType = "application/pdf",
                    Label = "Bảng khối lượng chi tiết",
                    CreatedAt = now.AddHours(-4),
                    UploadedByUserId = owner.Id,
                });
            }

            // A closed contract carries the minutes that recorded it (HD-04, then HD-05).
            var closingMinutes = new List<(ContractAttachmentKind Kind, string Suffix, string Label)>();
            if (ContractStatuses.Closed.Contains(c.Status))
                closingMinutes.Add((ContractAttachmentKind.SettlementMinutes, "quyet-toan", "Biên bản quyết toán (HD-04)"));
            if (c.Status == ContractStatus.Liquidated)
                closingMinutes.Add((ContractAttachmentKind.LiquidationMinutes, "thanh-ly", "Biên bản thanh lý (HD-05)"));
            foreach (var (kind, suffix, label) in closingMinutes)
            {
                if (db.ContractAttachments.Any(a => a.ContractId == c.Id && a.Kind == kind)) continue;
                db.ContractAttachments.Add(new ContractAttachment
                {
                    ContractId = c.Id,
                    Kind = kind,
                    FilePath = SamplePlaceholderPath,
                    OriginalFileName = $"{c.ContractNumber}-{suffix}.pdf",
                    FileSize = placeholderSize,
                    ContentType = "application/pdf",
                    Label = label,
                    CreatedAt = now.AddDays(-1),
                    UploadedByUserId = owner.Id,
                });
            }
        }

        // Phase 2 — patch FileSize for existing sample rows so they match
        // the actual placeholder file size (regenerated at boot).
        if (!string.IsNullOrEmpty(webRootPath))
        {
            var existing = db.ContractAttachments
                .Where(a => a.FilePath == SamplePlaceholderPath && a.FileSize != placeholderSize)
                .ToList();
            foreach (var row in existing)
            {
                row.FileSize = placeholderSize;
            }
        }

        db.SaveChanges();
    }

    private const string SampleCapabilityMarker = "[SAMPLE_CAP]";

    /// <summary>
    /// Seeds a small shared capability-document library (NIH-98) so every
    /// tag chip and expiry badge on the FE has real data out-of-the-box.
    /// When <paramref name="webRootPath"/> is supplied the seeder also
    /// drops tiny placeholder PDFs under <c>wwwroot/files/capability/</c>
    /// so the download link on each row resolves on a fresh install. The
    /// physical-file check runs on every boot (not just the first) so
    /// deployments that lose the file store still self-heal, while the
    /// DB rows are inserted only once.
    /// </summary>
    private static void SeedCapabilityDocuments(AppDbContext db, ApplicationUser owner, DateTime now, string? webRootPath = null)
    {
        var deletedCapabilityPaths = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.CapabilityDocument)
            .Select(item => item.ResourceKey).ToHashSet();
        // A compact capability library: permanent corporate evidence,
        // project-specific expertise, an expiring permit, and an expired ISO.
        var seeds = new (string Name, string Tag, int? IssuedDaysAgo, int? ExpiryDaysFromNow, string File)[]
        {
            ("Giấy chứng nhận đăng ký doanh nghiệp", "phap-nhan", -365 * 3, null,                    "phap-nhan-erc.pdf"),
            ("Hồ sơ kết cấu Nhà máy may An Phú",     "ket-cau",   -200,      365,                     "ho-so-ket-cau-nha-may-may-an-phu.pdf"),
            ("Chứng nhận ISO 9001:2015",              "iso",       -400,      -30,                     "iso-9001-2015.pdf"),
            ("Giấy phép xây dựng tổng thầu",          "giay-phep", -365 * 2, 25,                      "giay-phep-xay-dung.pdf"),
        };

        // Phase 1 — self-heal physical files whenever webRoot is known.
        // Runs on every boot so a wiped/rebuilt file store repopulates
        // without requiring a DB reset. Also patches the FileSize column
        // on existing sample rows so the FE grid reflects the actual
        // placeholder file size rather than the estimate we wrote on
        // first insert.
        string? storageDir = null;
        if (!string.IsNullOrEmpty(webRootPath))
        {
            storageDir = Path.Combine(webRootPath, "files", "capability");
            Directory.CreateDirectory(storageDir);
            var fileSizes = new Dictionary<string, long>();
            foreach (var (name, _, _, _, file) in seeds)
            {
                var resourceKey = $"/files/capability/{file}";
                if (deletedCapabilityPaths.Contains(resourceKey)) continue;
                var fullPath = Path.Combine(storageDir, file);
                if (!File.Exists(fullPath))
                {
                    File.WriteAllBytes(fullPath, BuildPlaceholderPdf(name));
                }
                fileSizes[$"/files/capability/{file}"] = new FileInfo(fullPath).Length;
            }
            var paths = fileSizes.Keys.ToList();
            var existing = db.CapabilityDocuments.Where(d => paths.Contains(d.FilePath) && d.ArchivedAt == null).ToList();
            var patched = false;
            foreach (var row in existing)
            {
                if (fileSizes.TryGetValue(row.FilePath, out var actualSize) && row.FileSize != actualSize)
                {
                    row.FileSize = actualSize;
                    patched = true;
                }
            }
            if (patched) db.SaveChanges();
        }

        var i = 0;
        foreach (var (name, tag, issuedDaysAgo, expiryDaysFromNow, file) in seeds)
        {
            var filePath = $"/files/capability/{file}";
            if (deletedCapabilityPaths.Contains(filePath))
            {
                i++;
                continue;
            }
            if (db.CapabilityDocuments.Any(document => document.FilePath == filePath))
            {
                i++;
                continue;
            }
            long size = 512 * 1024 * (i + 1);
            if (storageDir is not null)
            {
                var fullPath = Path.Combine(storageDir, file);
                if (File.Exists(fullPath)) size = new FileInfo(fullPath).Length;
            }
            db.CapabilityDocuments.Add(new CapabilityDocument
            {
                Name = name,
                TagCode = tag,
                IssuedDate = issuedDaysAgo.HasValue ? now.AddDays(issuedDaysAgo.Value) : null,
                ExpiryDate = expiryDaysFromNow.HasValue ? now.AddDays(expiryDaysFromNow.Value) : null,
                Description = $"{SampleCapabilityMarker} Sample capability document.",
                FilePath = filePath,
                OriginalFileName = file,
                FileSize = size,
                ContentType = "application/pdf",
                CurrentVersion = 1,
                UploadedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-14 + i),
                UpdatedAt = now.AddDays(-14 + i),
            });
            i++;
        }
        db.SaveChanges();

        SeedCapabilityDocumentVersion(db);
    }

    /// <summary>
    /// Build a minimal valid single-page PDF containing the document's
    /// display name and optional sample details.
    /// </summary>
    internal static byte[] BuildPlaceholderPdf(string title, IEnumerable<string>? details = null)
    {
        static string Sanitize(string value) => new string(value
                .Where(c => c is >= (char)0x20 and < (char)0x7F)
                .ToArray())
            .Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

        var safeTitle = Sanitize(title);
        if (string.IsNullOrWhiteSpace(safeTitle)) safeTitle = "Nihome capability document (sample)";

        var commands = new List<string> { $"BT /F1 16 Tf 40 780 Td ({safeTitle}) Tj ET" };
        var lineOffset = 0;
        foreach (var detail in details ?? [])
        {
            var safeDetail = Sanitize(detail);
            if (string.IsNullOrWhiteSpace(safeDetail)) continue;
            commands.Add($"BT /F1 10 Tf 40 {750 - lineOffset} Td ({safeDetail}) Tj ET");
            lineOffset += 18;
        }

        // Hand-rolled PDF — six objects, one page, Helvetica text runs.
        var streamContent = string.Join("\n", commands);
        var streamBytes = System.Text.Encoding.ASCII.GetBytes(streamContent);
        var sb = new System.Text.StringBuilder();
        sb.Append("%PDF-1.4\n");
        var offsets = new List<int>();
        void WriteObj(string body)
        {
            offsets.Add(sb.Length);
            sb.Append(body);
        }
        WriteObj("1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n");
        WriteObj("2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n");
        WriteObj("3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>endobj\n");
        WriteObj($"4 0 obj<</Length {streamBytes.Length}>>stream\n{streamContent}\nendstream\nendobj\n");
        WriteObj("5 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj\n");
        var xrefOffset = sb.Length;
        sb.Append("xref\n0 6\n0000000000 65535 f\n");
        foreach (var off in offsets)
        {
            sb.Append($"{off:D10} 00000 n\n");
        }
        sb.Append("trailer<</Size 6/Root 1 0 R>>\n");
        sb.Append($"startxref\n{xrefOffset}\n%%EOF\n");
        return System.Text.Encoding.ASCII.GetBytes(sb.ToString());
    }

    private const string SampleTenderMarker = "[SAMPLE_TENDER]";

    /// <summary>
    /// Seed a curated set of tender rows tied to existing sample
    /// customers so the FE list, deadline badge, status filter and the
    /// NIH-97 detail page (checklist / result tabs) all have populated
    /// data on a fresh DB. Idempotent — skipped when any sample tender
    /// already exists.
    /// </summary>
    private static void SeedTenders(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var deletedTenderCodes = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.Tender)
            .Select(item => item.ResourceKey)
            .ToHashSet();
        var customers = GetCoreCustomers(db);
        if (customers.All(customer => customer is null)) return;

        var templates = db.MasterDataOptions
            .Where(o => o.Category == "tender_checklist_default" && o.IsActive)
            .OrderBy(o => o.SortOrder)
            .ToList();

        // Pick one capability doc to attach to the "richly populated"
        // checklist rows so the detail page has a downloadable file to
        // demonstrate the library-attach flow.
        var libraryDoc = db.CapabilityDocuments
            .Where(d => d.ArchivedAt == null && d.Description != null
                && d.Description.StartsWith(SampleCapabilityMarker))
            .OrderBy(d => d.Id)
            .FirstOrDefault();

        var sampleOpportunities = GetCoreOpportunities(db)
            .OrderBy(o => o.Id)
            .ToList();
        var projectByCustomer = db.OperationalProjects
            .Where(project => project.Note != null && project.Note.StartsWith(SampleOperationalProjectMarker))
            .OrderBy(project => project.Id)
            .ToList()
            .GroupBy(project => project.CustomerId)
            .ToDictionary(group => group.Key, group => group.First());

        // Curated scenarios so every state (Preparing / imminent / Submitted /
        // Won / Lost) has at least one row on the list, and the detail-page
        // checklist has ownership + internal deadlines + attached files.
        var seeds = new (string Name, int CustomerIdx, int DaysToDeadline, TenderStatus Status,
            bool RichChecklist, string? LostReason, string? LostNote)[]
        {
            ("Gói thầu thiết kế nhà phố Nguyễn Văn An", 0, 21, TenderStatus.Preparing, true, null, null),
            ("Gói thầu thiết kế và thi công Nhà máy may An Phú", 2, -140, TenderStatus.Won, false, null, null),
        };

        var i = 0;
        foreach (var (name, custIdx, daysToDeadline, status, richChecklist, lostReason, lostNote) in seeds)
        {
            if (custIdx >= customers.Length || customers[custIdx] is null) continue;
            var customer = customers[custIdx]!;
            if (!projectByCustomer.TryGetValue(customer.Id, out var project))
            {
                i++;
                continue;
            }
            var code = $"TD-SAMPLE-{i + 1:D3}";
            if (deletedTenderCodes.Contains(code))
            {
                i++;
                continue;
            }
            var existingTender = db.Tenders.OrderBy(tender => tender.Id)
                .FirstOrDefault(tender => tender.Code == code
                    || (tender.Note != null && tender.Note.StartsWith(SampleTenderMarker)
                        && tender.Name == name));
            if (existingTender is not null)
            {
                if (existingTender.ArchivedAt == null && existingTender.Note != null
                    && existingTender.Note.StartsWith(SampleTenderMarker))
                {
                    if (!existingTender.OperationalProjectId.HasValue)
                    {
                        existingTender.OperationalProjectId = project.Id;
                        existingTender.UpdatedByUserId = owner.Id;
                        existingTender.UpdatedAt = now;
                    }
                    if (!existingTender.InvitationReceivedAt.HasValue)
                    {
                        existingTender.InvitationReceivedAt = existingTender.SubmissionDeadline.AddDays(-30);
                        existingTender.InvitationReference = $"HSMT-{existingTender.Code}";
                    }
                    if (string.IsNullOrWhiteSpace(existingTender.InvitationSource))
                        existingTender.InvitationSource = "Cổng đấu thầu quốc gia";
                    if (existingTender.InvitationReceivedByUserId <= 0)
                        existingTender.InvitationReceivedByUserId = owner.Id;
                    if (existingTender.Status == TenderStatus.Won)
                    {
                        existingTender.WonOpportunityId = sampleOpportunities
                            .FirstOrDefault(opportunity => opportunity.CustomerId == customer.Id
                                && opportunity.OperationalProjectId == project.Id)?.Id;
                    }
                    db.SaveChanges();
                    SeedTenderChecklistItems(db, existingTender, templates, libraryDoc, owner.Id, now, richChecklist);
                    SeedSampleTenderSubmission(db, existingTender, owner.Id);
                }
                i++;
                continue;
            }
            var deadline = now.AddDays(daysToDeadline);

            // Won tenders need a linked opportunity so the detail-page
            // Result tab renders the "Cơ hội đã gán" row. Pick the first
            // seeded opportunity for the same customer and project. Never
            // cross-link a won tender to another customer's business root.
            int? wonOppId = null;
            if (status == TenderStatus.Won)
            {
                wonOppId = sampleOpportunities.FirstOrDefault(o => o.CustomerId == customer.Id
                    && o.OperationalProjectId == project.Id)?.Id;
            }

            var closedAt = status is TenderStatus.Won or TenderStatus.Lost
                ? now.AddDays(daysToDeadline + 3)
                : (DateTime?)null;

            var tender = new Tender
            {
                Code = code,
                Name = name,
                CustomerId = customer.Id,
                OperationalProjectId = project.Id,
                OpeningDate = now.AddDays(daysToDeadline - 14),
                InvitationReceivedAt = deadline.AddDays(-30),
                InvitationReference = $"HSMT-{code}",
                InvitationSource = i % 2 == 0 ? "Cổng đấu thầu quốc gia" : "Email khách hàng",
                InvitationReceivedByUserId = owner.Id,
                SubmissionDeadline = deadline,
                PreparerUserId = owner.Id,
                InfoSource = i % 2 == 0 ? "Referral" : "Website",
                Status = status,
                Stage = status == TenderStatus.Preparing ? TenderStage.Preparing : TenderStage.Result,
                Note = $"{SampleTenderMarker} Theo dõi hồ sơ dự thầu, hạn nộp và kết quả cho {name}.",
                WonOpportunityId = wonOppId,
                LostReasonCode = lostReason,
                LostNote = lostNote,
                ClosedAt = closedAt,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = status == TenderStatus.Won ? deadline.AddDays(-20) : now.AddDays(-7),
                UpdatedAt = closedAt ?? now,
            };
            db.Tenders.Add(tender);
            db.SaveChanges();
            SeedTenderChecklistItems(db, tender, templates, libraryDoc, owner.Id, now, richChecklist);
            SeedSampleTenderSubmission(db, tender, owner.Id);
            i++;
        }
    }

    private static void SeedSampleTenderSubmission(AppDbContext db, Tender tender, int ownerId)
    {
        if (tender.Status is not (TenderStatus.Submitted or TenderStatus.Won or TenderStatus.Lost)
            || db.TenderSubmissions.Any(item => item.TenderId == tender.Id)) return;
        // Synthetic demo evidence only; never reconstruct user history from a deadline.
        var submittedAt = tender.SubmittedAt ?? tender.SubmissionDeadline.AddDays(-1);
        tender.SubmittedAt = submittedAt;
        db.TenderSubmissions.Add(new TenderSubmission
        {
            TenderId = tender.Id,
            Sequence = 1,
            SubmittedAt = submittedAt,
            SubmittedByUserId = ownerId,
            SubmissionChannel = "Sample",
            LegacyUnknown = true,
            ReceiptReference = "DEMO-" + tender.Code,
            PlanningSnapshotJson = "{\"sample\":true}",
            EstimateSnapshotJson = "{}",
            FinanceReviewSnapshotJson = "{}",
        });
        db.SaveChanges();
    }

    private static void SeedTenderChecklistItems(AppDbContext db, Tender tender,
        IReadOnlyList<MasterDataOption> templates, CapabilityDocument? libraryDoc, int ownerUserId,
        DateTime now, bool richChecklist)
    {
        for (var index = 0; index < templates.Count; index++)
        {
            var template = templates[index];
            if (db.TenderChecklistItems.Any(item => item.TenderId == tender.Id
                && item.TemplateCode == template.Code)) continue;
            var status = tender.Status is TenderStatus.Submitted or TenderStatus.Won
                ? TenderChecklistItemStatus.Submitted
                : tender.Status == TenderStatus.Lost
                    ? index < 4 ? TenderChecklistItemStatus.Done : TenderChecklistItemStatus.NotStarted
                    : richChecklist
                        ? index switch
                        {
                            0 or 1 => TenderChecklistItemStatus.Done,
                            2 or 3 => TenderChecklistItemStatus.Preparing,
                            _ => TenderChecklistItemStatus.NotStarted,
                        }
                        : index < 3 ? TenderChecklistItemStatus.Done : TenderChecklistItemStatus.NotStarted;
            var item = new TenderChecklistItem
            {
                TenderId = tender.Id,
                TemplateCode = template.Code,
                Title = template.Name,
                Status = status,
                IsRequired = !string.Equals(template.Code, "drawings", StringComparison.OrdinalIgnoreCase),
                DocumentKind = template.Code.ToLowerInvariant() switch
                {
                    "capability" => TenderDocumentKind.Capability,
                    "legal" => TenderDocumentKind.Legal,
                    "bid-security" => TenderDocumentKind.BidSecurity,
                    "boq" => TenderDocumentKind.Boq,
                    "method-statement" => TenderDocumentKind.MethodStatement,
                    "drawings" => TenderDocumentKind.Drawings,
                    "schedule" => TenderDocumentKind.Schedule,
                    _ => TenderDocumentKind.Custom,
                },
                SortOrder = template.SortOrder != 0 ? template.SortOrder : index + 1,
                CreatedAt = now.AddDays(-3),
                UpdatedAt = now.AddDays(-1),
            };
            if (richChecklist)
            {
                if (index <= 1) item.OwnerUserId = ownerUserId;
                if (index == 1) item.InternalDeadline = now.AddDays(3);
                if (index == 0 && libraryDoc is not null)
                {
                    item.FilePath = libraryDoc.FilePath;
                    item.OriginalFileName = libraryDoc.OriginalFileName;
                    item.CapabilityDocumentId = libraryDoc.Id;
                }
            }
            if (status is TenderChecklistItemStatus.Done or TenderChecklistItemStatus.Submitted &&
                (!string.IsNullOrWhiteSpace(item.FilePath) || item.CapabilityDocumentId.HasValue))
            {
                item.CompletedAt = item.UpdatedAt;
                item.CompletedByUserId = ownerUserId;
            }
            db.TenderChecklistItems.Add(item);
        }
        db.SaveChanges();
        var evidencedItems = db.TenderChecklistItems
            .Where(item => item.TenderId == tender.Id && item.CurrentEvidenceId == null &&
                item.FilePath != null && item.OriginalFileName != null)
            .ToList();
        foreach (var item in evidencedItems)
        {
            var evidence = new TenderChecklistEvidence
            {
                ChecklistItemId = item.Id,
                Revision = 1,
                Source = item.CapabilityDocumentId.HasValue
                    ? TenderEvidenceSource.CapabilityLibrary : TenderEvidenceSource.DirectUpload,
                FilePath = item.FilePath!,
                OriginalFileName = item.OriginalFileName!,
                FileSize = item.CapabilityDocumentId.HasValue ? libraryDoc?.FileSize ?? 0 : 0,
                ContentType = item.CapabilityDocumentId.HasValue
                    ? libraryDoc?.ContentType ?? "application/octet-stream" : "application/octet-stream",
                CapabilityDocumentId = item.CapabilityDocumentId,
                CapabilityDocumentVersion = item.CapabilityDocumentId.HasValue ? libraryDoc?.CurrentVersion : null,
                CreatedByUserId = ownerUserId,
                CreatedAt = item.UpdatedAt,
            };
            db.TenderChecklistEvidence.Add(evidence);
            item.CurrentEvidence = evidence;
        }
        db.SaveChanges();
    }

    private const string SampleSurveyMarker = "[SAMPLE_SURVEY]";

    /// <summary>
    /// Seed a curated set of survey rows so the NIH-99 list view has
    /// something to render on a fresh DB: every Drive sync state, a
    /// project-linked row, an opportunity-linked row, and one recent
    /// visit + one older row so the default DESC sort is visible.
    /// Idempotent — skipped when any sample survey already exists.
    /// </summary>
    private static void SeedSurveys(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var deletedSurveyCodes = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.Survey)
            .Select(item => item.ResourceKey).ToHashSet();
        var sampleOpportunities = GetCoreOpportunities(db)
            .OrderBy(o => o.Id)
            .ToList();
        var operationalProjects = db.OperationalProjects
            .Where(project => project.Code.StartsWith("PJ-SAMPLE-"))
            .OrderBy(project => project.Id)
            .ToList();
        if (operationalProjects.Count == 0)
        {
            throw new InvalidOperationException(
                "Không thể tạo dữ liệu khảo sát mẫu vì chưa có Dự án mẫu.");
        }

        // Projects are content-side and not always available on a bare seed
        // — pick the first row if present, else leave the link empty.
        var sampleProject = db.Projects.OrderBy(p => p.Id).FirstOrDefault();

        // (Location, ConstructionTypeCode, DaysAgo, DriveSync, DriveError, LinkProject, LinkOpportunity)
        var seeds = new (string Location, string ConstructionCode, int DaysAgo,
            SurveyDriveSyncStatus DriveSync, string? DriveError, bool LinkProject, int? LinkOppIdx)[]
        {
            ("Nhà máy may An Phú, KCN Quế Võ, Bắc Ninh", "industrial", 150, SurveyDriveSyncStatus.Synced, null, false, 2),
            ("Showroom Nội thất Thành Đạt, Quận 3, TP. Hồ Chí Minh", "interior", 60, SurveyDriveSyncStatus.NotSynced, null, false, 3),
        };

        var i = 0;
        foreach (var (location, code, daysAgo, driveSync, driveError, linkProject, oppIdx) in seeds)
        {
            var surveyCode = $"SV-SAMPLE-{i + 1:D3}";
            if (deletedSurveyCodes.Contains(surveyCode))
            {
                i++;
                continue;
            }
            if (db.Surveys.Any(survey => survey.Code == surveyCode
                || (survey.Note != null && survey.Note.StartsWith(SampleSurveyMarker)
                    && survey.Location == location)))
            {
                i++;
                continue;
            }
            int? linkedOppId = null;
            if (oppIdx.HasValue && oppIdx.Value < sampleOpportunities.Count)
            {
                linkedOppId = sampleOpportunities[oppIdx.Value].Id;
            }
            var operationalProjectId = linkedOppId.HasValue
                ? sampleOpportunities[oppIdx!.Value].OperationalProjectId
                : null;
            operationalProjectId ??= operationalProjects[i % operationalProjects.Count].Id;

            var survey = new Survey
            {
                Code = surveyCode,
                Location = location,
                ConstructionTypeCode = code,
                SurveyDate = now.AddDays(-daysAgo),
                SurveyTime = new TimeOnly(8, 30),
                // Sample surveys are in the past: the surveyor has recorded them as done.
                Status = SurveyStatus.Completed,
                CompletedAt = now.AddDays(-daysAgo).AddHours(4),
                CompletedByUserId = owner.Id,
                SurveyorUserId = owner.Id,
                OperationalProjectId = operationalProjectId.Value,
                LinkedProjectId = linkProject ? sampleProject?.Id : null,
                LinkedOpportunityId = linkedOppId,
                Note = $"{SampleSurveyMarker} Khảo sát hiện trạng tại {location} trước khi hoàn thiện thiết kế và báo giá.",
                DriveSyncStatus = driveSync,
                DriveSyncError = driveError,
                LastSyncedAt = driveSync == SurveyDriveSyncStatus.NotSynced ? null : now.AddDays(-daysAgo + 1),
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-daysAgo),
                UpdatedAt = now.AddDays(-daysAgo + 1),
            };
            db.Surveys.Add(survey);
            i++;
        }
        db.SaveChanges();
        EnsureSampleSurveyChecklists(db, owner.Id, now);
    }

    private static void EnsureSampleSurveyChecklists(AppDbContext db, int userId, DateTime now)
    {
        var templates = db.MasterDataOptions
            .Where(option => option.Category == "survey_checklist_default" && option.IsActive)
            .OrderBy(option => option.SortOrder)
            .ToList();
        var surveys = db.Surveys
            .Where(survey => survey.ArchivedAt == null && survey.Note != null
                && survey.Note.StartsWith(SampleSurveyMarker))
            .Select(survey => survey.Id)
            .ToList();
        var existing = db.SurveyChecklistResults
            .Where(result => surveys.Contains(result.SurveyId))
            .Select(result => result.SurveyId + "|" + result.TemplateCode)
            .ToHashSet();

        foreach (var surveyId in surveys)
        {
            foreach (var template in templates.Where(template => !existing.Contains(surveyId + "|" + template.Code)))
            {
                db.SurveyChecklistResults.Add(new SurveyChecklistResult
                {
                    SurveyId = surveyId,
                    TemplateCode = template.Code,
                    TemplateTitle = template.Name,
                    SortOrder = template.SortOrder,
                    CreatedAt = now,
                    UpdatedAt = now,
                    CreatedByUserId = userId,
                    UpdatedByUserId = userId,
                });
            }
        }
        db.SaveChanges();
    }

    private const string SampleDesignProjectMarker = "[SAMPLE_DP]";

    /// <summary>
    /// Seed a small demo set of design projects so the NIH-113 overview
    /// list has variety on a fresh DB (one per stage, plus one On-hold to
    /// exercise the status badge). Idempotent — guarded on the marker
    /// suffix on <c>Note</c>.
    /// </summary>
    private static void SeedDesignProjects(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var sampleContracts = GetSampleContracts(db);
        var sampleCustomers = GetCoreCustomers(db);
        if (sampleCustomers.All(customer => customer is null)) return;

        var legacyProjectManager = ResolveRoleUser(db, RbacRoleCodes.ProjectManager, owner);
        var designManager = ResolveRoleUser(db, RbacRoleCodes.DesignManager, ResolveRoleUser(db, RbacRoleCodes.Architect, owner));
        var designLead = ResolveRoleUser(db, RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Design), ResolveRoleUser(db, RbacRoleCodes.Architect, owner));
        var newDesignProjects = new List<DesignProject>();
        var deletedProjectCodes = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.DesignProject)
            .Select(item => item.ResourceKey)
            .ToHashSet();

        // Each row deterministically uses a distinct sample contract when one
        // is available; this keeps the project/customer relationship coherent.
        var seeds = new (string Name, DesignProjectStage Stage, DesignProjectStatus Status,
            int StartDaysAgo, int DeadlineDaysAhead)[]
        {
            ("Nhà phố Nguyễn Văn An",        DesignProjectStage.Concept,     DesignProjectStatus.Active, 3,  90),
            ("Nhà phố Trần Thị Bảo",         DesignProjectStage.BasicDesign, DesignProjectStatus.Active, 30, 120),
            ("Nhà máy may An Phú – Quế Võ", DesignProjectStage.ShopDrawing, DesignProjectStatus.Active, 120, 30),
        };

        for (var index = 0; index < seeds.Length; index++)
        {
            var (name, stage, status, startDaysAgo, deadlineDaysAhead) = seeds[index];
            // Concept starts before a contract; later stages may use the
            // matching customer contract, never a positional fallback.
            var customer = sampleCustomers[index];
            if (customer is null) continue;
            var contract = index == 0 ? null : sampleContracts
                .FirstOrDefault(item => item.CustomerId == customer.Id);
            var customerId = customer.Id;
            var operationalProjectId = db.OperationalProjects
                .Where(project => project.Code.StartsWith("PJ-SAMPLE-") && project.CustomerId == customerId)
                .OrderBy(project => project.Id)
                .Select(project => (int?)project.Id)
                .FirstOrDefault();
            var projectCode = $"DP-SAMPLE-{index + 1:D3}";
            if (deletedProjectCodes.Contains(projectCode)) continue;
            var sampleName = name;
            var sampleNote = $"{SampleDesignProjectMarker} Hồ sơ thiết kế {name} gắn với dự án và khách hàng chủ đầu tư.";
            var existing = db.DesignProjects.FirstOrDefault(project => project.ProjectCode == projectCode
                || (project.Note != null && project.Note.StartsWith(SampleDesignProjectMarker)
                    && project.Name == sampleName));
            if (existing is not null)
            {
                // Earlier demo data incorrectly reused the construction PM as
                // the Design Manager. Repair only the complete untouched legacy
                // signature so a later administrator assignment remains intact.
                if (existing.ProjectManagerUserId == legacyProjectManager.Id &&
                    existing.Note == sampleNote &&
                    existing.CreatedByUserId == owner.Id &&
                    existing.UpdatedByUserId == owner.Id)
                    existing.ProjectManagerUserId = designManager.Id;
                continue;
            }
            var dp = new DesignProject
            {
                ProjectCode = projectCode,
                Name = sampleName,
                CustomerId = customerId,
                ContractId = contract?.Id,
                OperationalProjectId = operationalProjectId,
                ProjectManagerUserId = designManager.Id,
                DesignLeadUserId = designLead.Id,
                StartDate = now.AddDays(-startDaysAgo),
                Deadline = now.AddDays(deadlineDaysAhead),
                CurrentStage = stage,
                Status = status,
                Note = sampleNote,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-startDaysAgo),
                UpdatedAt = now.AddDays(-1),
            };
            db.DesignProjects.Add(dp);
            newDesignProjects.Add(dp);
        }
        db.SaveChanges();
        var teamSync = new NihomeBackend.Services.LegacyProjectTeamSyncService(db);
        foreach (var design in newDesignProjects.Where(item => item.OperationalProjectId.HasValue))
        {
            teamSync.SyncDesignProjectRolesAsync(design.OperationalProjectId!.Value,
                design.ProjectManagerUserId, design.DesignLeadUserId, owner.Id,
                designProjectId: design.Id).GetAwaiter().GetResult();
        }
        db.SaveChanges();
    }

    /// <summary>
    /// Seed the M3 permit checklist for every design project on a fresh
    /// DB. Idempotent — the (DesignProjectId, PermitTypeCode) unique index
    /// keeps re-runs a no-op. Populates a handful of dates + status
    /// transitions on the first project so the risk badges have data.
    /// </summary>
    private static void SeedPermitChecklists(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var templateCodes = db.MasterDataOptions
            .Where(m => m.Category == "permit_type" && m.IsActive)
            .OrderBy(m => m.SortOrder)
            .Select(m => m.Code)
            .ToList();
        if (templateCodes.Count == 0) return;

        var designProjects = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker))
            .OrderBy(dp => dp.Id)
            .ToList();
        if (designProjects.Count == 0) return;

        // Existing (project, permit) pairs so re-runs are a no-op.
        var existing = db.PermitChecklistItems
            .Select(p => new { p.OperationalProjectId, p.PermitTypeCode })
            .ToHashSet();

        int seq = 0;
        foreach (var dp in designProjects)
        {
            foreach (var code in templateCodes)
            {
                if (!dp.OperationalProjectId.HasValue || existing.Contains(new
                { OperationalProjectId = dp.OperationalProjectId.Value, PermitTypeCode = code })) continue;

                var item = new PermitChecklistItem
                {
                    OperationalProjectId = dp.OperationalProjectId.Value,
                    DesignProjectId = dp.Id,
                    PermitTypeCode = code,
                    Status = PermitStatus.NotStarted,
                    CreatedByUserId = owner.Id,
                    UpdatedByUserId = owner.Id,
                    CreatedAt = now.AddDays(-30),
                    UpdatedAt = now.AddDays(-1),
                };

                // Sprinkle status + dates on the first project so the risk
                // register + badges have visible data on a fresh DB.
                if (dp == designProjects.First())
                {
                    switch (code)
                    {
                        case "gpxd":
                            item.Status = PermitStatus.Submitted;
                            item.IssuingAgency = "Sở Xây dựng";
                            item.OwnerUserId = owner.Id;
                            item.TargetDeadline = now.AddDays(3);   // due soon
                            item.SubmittedAt = now.AddDays(-5);
                            break;
                        case "pccc":
                            item.Status = PermitStatus.Issued;
                            item.IssuingAgency = "Cảnh sát PCCC";
                            item.OwnerUserId = owner.Id;
                            item.TargetDeadline = now.AddDays(-40);
                            item.SubmittedAt = now.AddDays(-30);
                            item.IssuedAt = now.AddDays(-20);
                            item.ExpiresAt = now.AddDays(20);       // expiring soon
                            break;
                        case "electricity":
                            item.Status = PermitStatus.Preparing;
                            item.IssuingAgency = "Điện lực địa phương";
                            item.OwnerUserId = owner.Id;
                            item.TargetDeadline = now.AddDays(-2);  // overdue
                            break;
                    }
                }

                db.PermitChecklistItems.Add(item);
                seq++;
            }
        }
        if (seq > 0) db.SaveChanges();
    }

    /// <summary>
    /// Seed 3 concept options for the first sample design project so the
    /// NIH-114 UI has variety on a fresh DB (one Drafting, one
    /// PresentedToClient, one Discarded). Idempotent — guarded on the
    /// (design_project_id, name) uniqueness of the sample rows.
    /// </summary>
    /// <summary>
    /// Sample records seeded before the author-is-never-the-approver rule showed their author
    /// approving them. Re-point those (sample markers only) at a different, fitting approver
    /// so existing databases match fresh ones. Real records are never touched.
    /// </summary>
    private static void RepairSelfApprovedSamples(AppDbContext db)
    {
        ApplicationUser UserOf(int id) => db.Users.Single(user => user.Id == id);

        foreach (var quote in db.Quotes.Where(item => item.Code.StartsWith("QT-SAMPLE-") &&
                     item.ApprovedByUserId != null && item.ApprovedByUserId == item.SubmittedByUserId).ToList())
        {
            var approver = ResolveOtherRoleUser(db, RbacRoleCodes.BoardOfDirectors, UserOf(quote.SubmittedByUserId!.Value));
            if (approver.Id == quote.SubmittedByUserId) continue;
            foreach (var log in db.QuoteApprovalLogs.Where(item => item.QuoteId == quote.Id &&
                         item.Action == QuoteWorkflowAction.Approve && item.ByUserId == quote.SubmittedByUserId))
                log.ByUserId = approver.Id;
            quote.ApprovedByUserId = approver.Id;
            quote.ApprovalApproverUserId = approver.Id;
        }

        foreach (var appendix in db.ContractAppendices.Where(item => item.DecidedByUserId != null &&
                     (item.DecidedByUserId == item.CreatedByUserId || item.DecidedByUserId == item.SubmittedByUserId) &&
                     db.Contracts.Any(contract => contract.Id == item.ContractId && contract.Note != null &&
                         contract.Note.StartsWith(SampleContractMarker))).ToList())
        {
            var author = appendix.CreatedByUserId ?? appendix.SubmittedByUserId;
            if (author is null) continue;
            var decider = ResolveOtherRoleUser(db, RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Crm), UserOf(author.Value));
            if (decider.Id == appendix.CreatedByUserId || decider.Id == appendix.SubmittedByUserId) continue;
            appendix.DecidedByUserId = decider.Id;
        }

        foreach (var record in db.AcceptanceRecords.Where(item => item.Description != null &&
                     item.Description.StartsWith("[SAMPLE_ACCEPT]") && item.ApprovedByUserId != null &&
                     item.ApprovedByUserId == item.SubmittedByUserId).ToList())
        {
            var author = ResolveOtherRoleUser(db, RbacRoleCodes.SiteCommander, UserOf(record.ApprovedByUserId!.Value));
            if (author.Id == record.ApprovedByUserId) continue;
            record.SubmittedByUserId = author.Id;
            record.CreatedByUserId = author.Id;
        }

        foreach (var document in db.AsBuiltDocuments.Where(item => item.Note != null &&
                     item.Note.StartsWith("[SAMPLE_ASBUILT]") && item.ApprovedByUserId != null &&
                     item.ApprovedByUserId == item.SubmittedByUserId).ToList())
        {
            var author = ResolveOtherRoleUser(db, RbacRoleCodes.SiteCommander, UserOf(document.ApprovedByUserId!.Value));
            if (author.Id == document.ApprovedByUserId) continue;
            document.SubmittedByUserId = author.Id;
            document.CreatedByUserId = author.Id;
        }
        db.SaveChanges();
    }

    /// <summary>
    /// A customer contract of a type that needs Legal reaches In progress only through the
    /// activation step (LegalActivationService). Sample contracts past that point record the
    /// activation the project manager made, on the project's Legal package.
    /// </summary>
    private static void SeedLegalActivations(
        AppDbContext db, ApplicationUser owner, ApplicationUser projectManager, ApplicationUser legalLead, DateTime now)
    {
        var contracts = db.Contracts
            .Where(contract => contract.Note != null && contract.Note.StartsWith(SampleContractMarker)
                && contract.Direction == ContractDirection.Upstream
                && contract.OperationalProjectId != null
                && (contract.Status == ContractStatus.InProgress || contract.Status == ContractStatus.OnHold
                    || contract.Status == ContractStatus.Settled || contract.Status == ContractStatus.Liquidated)
                && !db.ContractLegalActivations.Any(activation => activation.ContractId == contract.Id))
            .OrderBy(contract => contract.Id)
            .ToList()
            .Where(contract => ContractTypes.RequiringLegalActivation.Contains(contract.Type))
            .ToList();
        if (contracts.Count == 0) return;
        var constructionGroupId = db.RoleGroups.Where(item => item.Code == RoleGroupCodes.Construction)
            .Select(item => item.Id).FirstOrDefault();
        var legalGroupId = db.Roles.Where(role => role.Id == legalLead.RoleEntityId)
            .Select(role => role.RoleGroupId ?? 0).SingleOrDefault();
        if (constructionGroupId == 0) return;

        foreach (var contract in contracts)
        {
            var projectId = contract.OperationalProjectId!.Value;
            var activatedAt = (contract.StartDate ?? contract.SignedDate ?? now.AddDays(-30)).Date.AddHours(9);
            var package = db.DepartmentWorkPackages.FirstOrDefault(item => item.OperationalProjectId == projectId &&
                item.Purpose == WorkPackagePurpose.LegalPermitting);
            if (package is null)
            {
                var project = db.OperationalProjects.Single(item => item.Id == projectId);
                package = new DepartmentWorkPackage
                {
                    Code = $"LEGAL-{projectId}",
                    Kind = WorkPackageKind.Project,
                    Purpose = WorkPackagePurpose.LegalPermitting,
                    Name = $"Pháp lý và xin phép - {project.Name}",
                    Description = "Gói Pháp lý mẫu NICON được thiết lập khi kích hoạt hợp đồng.",
                    OperationalProjectId = projectId,
                    DepartmentRoleGroupId = constructionGroupId,
                    LeadUserId = legalLead.Id,
                    Status = ContractStatuses.Closed.Contains(contract.Status) ? WorkPackageStatus.Completed : WorkPackageStatus.Active,
                    PlannedStart = activatedAt,
                    PlannedEnd = activatedAt.AddDays(90),
                    CreatedAt = activatedAt,
                    UpdatedAt = now,
                    CreatedByUserId = projectManager.Id,
                    UpdatedByUserId = owner.Id,
                    ParticipantGroups = new[] { constructionGroupId, legalGroupId }
                        .Where(groupId => groupId != 0)
                        .Distinct()
                        .Select(groupId => new DepartmentWorkPackageParticipantGroup { RoleGroupId = groupId })
                        .ToList(),
                };
                db.DepartmentWorkPackages.Add(package);
                db.SaveChanges();
            }
            db.ContractLegalActivations.Add(new ContractLegalActivation
            {
                ContractId = contract.Id,
                OperationalProjectId = projectId,
                WorkPackageId = package.Id,
                ActivatedAt = activatedAt,
                ActivatedByUserId = projectManager.Id,
                ConfigurationJson = System.Text.Json.JsonSerializer.Serialize(new Models.DTOs.Requests.ActivateContractWithLegalRequest
                {
                    LegalLeadUserId = legalLead.Id,
                    PlannedStart = package.PlannedStart ?? activatedAt,
                    PlannedEnd = package.PlannedEnd ?? activatedAt.AddDays(90),
                }),
            });
        }
        db.SaveChanges();
    }

    private static void SeedLegalPermitting(
        AppDbContext db, ApplicationUser owner, ApplicationUser projectManager,
        ApplicationUser legalLead, ApplicationUser crossDepartmentAssignee,
        DateTime now, string? webRootPath)
    {
        var project = db.OperationalProjects.SingleOrDefault(item => item.Code == "PJ-SAMPLE-003");
        if (project is null || db.DepartmentWorkPackages.Any(item => item.OperationalProjectId == project.Id &&
                item.Purpose == WorkPackagePurpose.LegalPermitting)) return;
        var constructionGroup = db.RoleGroups.SingleOrDefault(item => item.Code == RoleGroupCodes.Construction);
        // A department head (DEPT_HEAD) has no role group; their department stands in for it.
        int GroupOf(ApplicationUser user) => db.Roles.Where(role => role.Id == user.RoleEntityId)
            .Select(role => role.RoleGroupId ?? user.DepartmentRoleGroupId ?? 0).SingleOrDefault();
        var legalGroupId = GroupOf(legalLead);
        var assigneeGroupId = GroupOf(crossDepartmentAssignee);
        if (constructionGroup is null || legalGroupId == 0 || assigneeGroupId == 0 ||
            legalLead.Id == crossDepartmentAssignee.Id) return;

        foreach (var user in new[] { projectManager, legalLead, crossDepartmentAssignee }.DistinctBy(item => item.Id))
        {
            if (db.OperationalProjectMembers.Any(item => item.OperationalProjectId == project.Id && item.UserId == user.Id)) continue;
            var member = new OperationalProjectMember
            {
                OperationalProjectId = project.Id,
                UserId = user.Id,
                Position = user.Id == projectManager.Id ? "PM toàn dự án" : user.Id == legalLead.Id
                    ? "Chủ trì Pháp lý" : "Chuyên viên phối hợp chéo phòng",
                StartedAt = now.AddDays(-90),
                Source = "SampleLegalWorkflow",
                CreatedAt = now.AddDays(-90),
                UpdatedAt = now,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
            };
            if (user.Id == projectManager.Id)
                member.Roles.Add(new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.ProjectManager, StartedAt = now.AddDays(-90), Source = "SampleLegalWorkflow" });
            if (user.Id == legalLead.Id)
                member.Roles.Add(new OperationalProjectMemberRole { RoleCode = ProjectTeamRoleCode.LegalOfficer, StartedAt = now.AddDays(-90), Source = "SampleLegalWorkflow" });
            db.OperationalProjectMembers.Add(member);
        }

        var package = new DepartmentWorkPackage
        {
            Code = $"LEGAL-{project.Id}",
            Kind = WorkPackageKind.Project,
            Purpose = WorkPackagePurpose.LegalPermitting,
            Name = $"Pháp lý và xin phép - {project.Name}",
            Description = "Gói mẫu NICON quản lý trạng thái cơ quan và tiến độ nội bộ theo từng giấy phép.",
            OperationalProjectId = project.Id,
            DepartmentRoleGroupId = constructionGroup.Id,
            LeadUserId = legalLead.Id,
            Status = WorkPackageStatus.Active,
            PlannedStart = now.AddDays(-60),
            PlannedEnd = now.AddDays(60),
            CreatedAt = now.AddDays(-60),
            UpdatedAt = now,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            ParticipantGroups = new[] { constructionGroup.Id, legalGroupId, assigneeGroupId }
                .Distinct()
                .Select(groupId => new DepartmentWorkPackageParticipantGroup { RoleGroupId = groupId })
                .ToList(),
        };
        db.DepartmentWorkPackages.Add(package);
        db.SaveChanges();

        const string submittedPath = "/files/business-documents/permits/sample-legal-submitted.pdf";
        const string issuedPath = "/files/business-documents/permits/sample-legal-issued.pdf";
        if (!string.IsNullOrWhiteSpace(webRootPath))
        {
            var directory = Path.Combine(Path.GetFullPath(webRootPath), "files", "business-documents", "permits");
            Directory.CreateDirectory(directory);
            var submittedFile = Path.Combine(directory, "sample-legal-submitted.pdf");
            var issuedFile = Path.Combine(directory, "sample-legal-issued.pdf");
            if (!File.Exists(submittedFile)) File.WriteAllBytes(submittedFile, BuildPlaceholderPdf("Hồ sơ pháp lý mẫu đã nộp"));
            if (!File.Exists(issuedFile)) File.WriteAllBytes(issuedFile, BuildPlaceholderPdf("Giấy phép mẫu đã cấp"));
        }

        var designProjectId = db.DesignProjects.Where(item => item.OperationalProjectId == project.Id)
            .OrderBy(item => item.Id).Select(item => (int?)item.Id).FirstOrDefault();
        var samples = new[]
        {
            ("gpxd", "Giấy phép xây dựng", "Sở Xây dựng", PermitStatus.UnderReview, WorkTaskStatus.InProgress, 70, -45, 5, -12, (int?)null, (int?)null),
            ("pccc", "Thẩm duyệt PCCC", "Phòng Cảnh sát PCCC & CNCH", PermitStatus.NeedMoreDocs, WorkTaskStatus.InProgress, 55, -50, -3, -20, (int?)null, (int?)null),
            ("electricity", "Thỏa thuận cấp điện", "Điện lực địa phương", PermitStatus.Issued, WorkTaskStatus.Completed, 100, -35, 20, -25, (int?)-4, (int?)180),
            ("environment", "Hồ sơ môi trường", "Cơ quan tài nguyên và môi trường", PermitStatus.Expired, WorkTaskStatus.Verified, 100, -60, -20, -55, (int?)-40, (int?)-1),
        };
        var tasks = new List<DepartmentWorkTask>();
        for (var index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            var task = new DepartmentWorkTask
            {
                WorkPackageId = package.Id,
                WbsCode = $"L-{index + 1:00}",
                Title = sample.Item2,
                DepartmentRoleGroupId = assigneeGroupId,
                AssigneeUserId = crossDepartmentAssignee.Id,
                ApproverUserId = legalLead.Id,
                Status = sample.Item5,
                ProgressPercent = sample.Item6,
                PlannedStart = now.AddDays(sample.Item7),
                PlannedEnd = now.AddDays(sample.Item8),
                ActualStart = now.AddDays(sample.Item7 + 1),
                CompletedAt = sample.Item5 is WorkTaskStatus.Completed or WorkTaskStatus.Verified ? now.AddDays(-2) : null,
                VerifiedAt = sample.Item5 == WorkTaskStatus.Verified ? now.AddDays(-15) : null,
                VerifiedByUserId = sample.Item5 == WorkTaskStatus.Verified ? legalLead.Id : null,
                CreatedAt = now.AddDays(-60),
                UpdatedAt = now,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
            };
            db.DepartmentWorkTasks.Add(task);
            db.SaveChanges();
            tasks.Add(task);
            var permit = new PermitChecklistItem
            {
                OperationalProjectId = project.Id,
                DesignProjectId = designProjectId,
                WorkTaskId = task.Id,
                PermitTypeCode = sample.Item1,
                Status = sample.Item4,
                IssuingAgency = sample.Item3,
                OwnerUserId = crossDepartmentAssignee.Id,
                TargetDeadline = task.PlannedEnd,
                SubmittedAt = now.AddDays(sample.Item9),
                IssuedAt = sample.Item10.HasValue ? now.AddDays(sample.Item10.Value) : null,
                ExpiresAt = sample.Item11.HasValue ? now.AddDays(sample.Item11.Value) : null,
                SubmittedFilePath = submittedPath,
                IssuedFilePath = sample.Item10.HasValue ? issuedPath : null,
                Note = sample.Item4 == PermitStatus.NeedMoreDocs
                    ? "Cơ quan yêu cầu bổ sung bản vẽ thoát nạn; công việc nội bộ đã được trả lại kèm lý do."
                    : "Dữ liệu mẫu quy trình Pháp lý NICON.",
                CreatedAt = now.AddDays(-60),
                UpdatedAt = now,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
            };
            db.PermitChecklistItems.Add(permit);
            db.SaveChanges();
            db.PermitChecklistHistory.Add(new PermitChecklistHistory
            {
                PermitChecklistItemId = permit.Id,
                ToStatus = permit.Status,
                Action = "SeededLegalScenario",
                SnapshotJson = "{\"source\":\"NICON sample legal workflow\"}",
                ChangedAt = now,
                ChangedByUserId = owner.Id,
            });
            if (sample.Item4 == PermitStatus.NeedMoreDocs)
                db.DepartmentWorkPackageHistory.Add(new DepartmentWorkPackageHistory
                {
                    WorkPackageId = package.Id,
                    EntityType = "Task",
                    EntityId = task.Id,
                    Action = "Returned",
                    SnapshotJson = "{\"reason\":\"Bổ sung bản vẽ thoát nạn theo phản hồi cơ quan PCCC\"}",
                    ChangedAt = now.AddDays(-1),
                    ChangedByUserId = legalLead.Id,
                });
        }
        db.DepartmentWorkTaskDependencies.AddRange(
            new DepartmentWorkTaskDependency { WorkTaskId = tasks[2].Id, PredecessorTaskId = tasks[0].Id },
            new DepartmentWorkTaskDependency { WorkTaskId = tasks[3].Id, PredecessorTaskId = tasks[1].Id });
        db.SaveChanges();
    }

    private static void SeedConceptOptions(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.Concept)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;
        var seeds = new (string Name, string Description, ConceptOptionStatus Status, int DaysAgo, bool Presented)[]
        {
            ("Mặt tiền hiện đại, không gian mở", "Nhà phố Nguyễn Văn An — mặt tiền tối giản, lấy sáng tự nhiên.", ConceptOptionStatus.PresentedToClient, 3, true),
            ("Mái dốc và sân trong", "Nhà phố Nguyễn Văn An — sân trong thông gió và mái dốc.", ConceptOptionStatus.Drafting, 1, false),
            ("Mặt tiền cổ điển", "Nhà phố Nguyễn Văn An — khách không chọn phương án cổ điển.", ConceptOptionStatus.Discarded, 5, true),
        };

        foreach (var (name, description, status, daysAgo, presented) in seeds)
        {
            if (db.ConceptOptions.Any(option => option.DesignProjectId == project.Id
                && option.Name == name)) continue;
            var option = new ConceptOption
            {
                DesignProjectId = project.Id,
                Name = name,
                Description = description,
                InternalNote = "Phòng Thiết kế đang đối chiếu yêu cầu lấy sáng, thông gió và công năng từ brief khách hàng.",
                OwnerUserId = owner.Id,
                PresentedAt = presented ? now.AddDays(-daysAgo) : null,
                Status = status,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-daysAgo - 3),
                UpdatedAt = now.AddDays(-daysAgo),
            };
            db.ConceptOptions.Add(option);
            db.ConceptRevisions.Add(new ConceptRevision
            {
                ConceptOption = option,
                Number = 0,
                CreatedAt = option.CreatedAt,
                CreatedByUserId = owner.Id,
                FrozenAt = presented ? option.PresentedAt : null,
            });
        }
        db.SaveChanges();
    }

    /// <summary>
    /// Seed a handful of Basic Design documents on the first design
    /// project that is at the BasicDesign stage so the NIH-115 tab has
    /// data on a fresh DB. Two disciplines already reach
    /// <c>InternallyApproved</c>; the third stays In Progress so the
    /// readiness gate is a partial-not-yet-ready state (exercises both
    /// UI paths). Idempotent by the unique (project, document code) key so
    /// partial seeds and administrator-created rows are preserved.
    /// </summary>
    private static void SeedBasicDesignDocs(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_BD]";

        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.BasicDesign)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        var seeds = new (string Discipline, string Prefix, string Title, BasicDesignDocStatus Status, int DaysAgo)[]
        {
            ("architecture", "KT-BD",  "Mặt bằng tầng 1 — Phương án chính thức",  BasicDesignDocStatus.InternallyApproved, 4),
            ("architecture", "KT-BD",  "Mặt đứng chính — Trục A-M",                BasicDesignDocStatus.SubmittedForReview, 2),
            ("structure",    "KC-BD",  "Kết cấu móng cọc — Bản vẽ tổng thể",       BasicDesignDocStatus.InternallyApproved, 6),
            ("mep",          "MEP-BD", "Hệ thống điện — Sơ đồ nguyên lý",          BasicDesignDocStatus.InProgress,         3),
        };

        var existingCodes = db.BasicDesignDocs
            .Where(document => document.DesignProjectId == project.Id)
            .Select(document => document.DocumentCode)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var perDisciplineSeq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (discipline, prefix, title, status, daysAgo) in seeds)
        {
            perDisciplineSeq.TryGetValue(discipline, out var current);
            perDisciplineSeq[discipline] = current + 1;
            var seq = perDisciplineSeq[discipline];
            var documentCode = $"{prefix}-{seq:D3}";
            if (!existingCodes.Add(documentCode)) continue;
            db.BasicDesignDocs.Add(new BasicDesignDoc
            {
                DesignProjectId = project.Id,
                DisciplineCode = discipline,
                DocumentCode = documentCode,
                Title = title,
                OwnerUserId = owner.Id,
                Status = status,
                Note = $"{SampleMarker} Sample basic design document.",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                ApprovedAt = status == BasicDesignDocStatus.InternallyApproved ? now.AddDays(-daysAgo) : null,
                CreatedAt = now.AddDays(-daysAgo - 3),
                UpdatedAt = now.AddDays(-daysAgo),
            });
        }
        db.SaveChanges();
    }

    /// <summary>
    /// NIH-116 Shop Drawing showcase. Attaches to the first sample design
    /// project already at ShopDrawing stage (the An Phú garment factory)
    /// so the tab lights up with drawings across every
    /// discipline + every state in the slice-1 state machine. Idempotent —
    /// guarded on the "[SAMPLE_SD]" marker in Note.
    /// </summary>
    private static void SeedShopDrawings(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_SD]";

        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        var legacySamples = db.ShopDrawings
            .Where(d => d.Note == $"{SampleMarker} Sample shop drawing.")
            .ToList();
        foreach (var drawing in legacySamples)
        {
            drawing.Note = $"{SampleMarker} Bản vẽ thiết kế chi tiết mẫu.";
        }
        if (legacySamples.Count > 0) db.SaveChanges();

        var seeds = new (string Discipline, string Prefix, string Item, string Title, ShopDrawingStatus Status, int DaysAgo)[]
        {
            ("architecture", "KT-SD",  "Mặt bằng xưởng may tầng 1", "Mặt bằng dây chuyền may — trục A-D", ShopDrawingStatus.Approved, 73),
            ("architecture", "KT-SD",  "Khối văn phòng điều hành", "Chi tiết vách kính khu tiếp đón", ShopDrawingStatus.InReview, 71),
            ("structure",    "KC-SD",  "Móng cột chính", "Bố trí cốt thép móng M1", ShopDrawingStatus.Drafting, 70),
            ("mep",          "MEP-SD", "Cấp thoát nước tầng 1", "Sơ đồ nguyên lý cấp nước", ShopDrawingStatus.Approved, 74),
            ("mep",          "MEP-SD", "Hệ điện chiếu sáng tầng 1", "Sơ đồ nguyên lý chiếu sáng", ShopDrawingStatus.PendingIfc, 72),
            ("interior",     "NT-SD", "Trần khu văn phòng điều hành", "Chi tiết trần thạch cao khu họp", ShopDrawingStatus.Rejected, 75),
        };

        var perDisciplineSeq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (discipline, prefix, item, title, status, daysAgo) in seeds)
        {
            perDisciplineSeq.TryGetValue(discipline, out var current);
            perDisciplineSeq[discipline] = current + 1;
            var seq = perDisciplineSeq[discipline];
            var drawingCode = $"{prefix}-{seq:D3}";
            if (db.ShopDrawings.Any(drawing => drawing.DesignProjectId == project.Id
                && drawing.DrawingCode == drawingCode)) continue;
            db.ShopDrawings.Add(new ShopDrawing
            {
                DesignProjectId = project.Id,
                DisciplineCode = discipline,
                ConstructionItem = item,
                DrawingCode = drawingCode,
                Title = title,
                OwnerUserId = owner.Id,
                Status = status,
                Note = $"{SampleMarker} Bản vẽ thiết kế chi tiết mẫu.",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                ApprovedAt = status is ShopDrawingStatus.Approved or ShopDrawingStatus.PendingIfc ? now.AddDays(-daysAgo) : null,
                CreatedAt = now.AddDays(-daysAgo - 3),
                UpdatedAt = now.AddDays(-daysAgo),
            });
        }
        db.SaveChanges();
    }

    /// <summary>
    /// Adds the approved Concept and Basic Design history that a real project
    /// must complete before reaching Shop Drawing. This gives the project
    /// document summary one coherent end-to-end sample instead of spreading
    /// every document family across unrelated stage examples.
    /// </summary>
    private static void SeedDesignLifecycleHistory(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string ConceptMarker = "[SAMPLE_HISTORY]";
        const string BasicMarker = "[SAMPLE_BD_HISTORY]";
        var project = db.DesignProjects
            .Where(item => item.Note != null
                        && item.Note.StartsWith(SampleDesignProjectMarker)
                        && item.CurrentStage == DesignProjectStage.ShopDrawing)
            .OrderBy(item => item.Id)
            .FirstOrDefault();
        if (project is null) return;

        if (!db.ConceptOptions.Any(item => item.DesignProjectId == project.Id
                        && item.Name == "Phương án tổng mặt bằng Nhà máy may An Phú"))
        {
            var option = new ConceptOption
            {
                DesignProjectId = project.Id,
                Name = "Phương án tổng mặt bằng Nhà máy may An Phú",
                Description = "Phân luồng công nhân, xe hàng và khu văn phòng; bố trí xưởng may theo dây chuyền.",
                InternalNote = ConceptMarker,
                OwnerUserId = owner.Id,
                PresentedAt = now.AddDays(-100),
                Status = ConceptOptionStatus.Finalized,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-115),
                UpdatedAt = now.AddDays(-99),
            };
            db.ConceptOptions.Add(option);
            db.ConceptRevisions.Add(new ConceptRevision
            {
                ConceptOption = option,
                Number = 0,
                CreatedAt = option.CreatedAt,
                CreatedByUserId = owner.Id,
                FrozenAt = option.PresentedAt,
            });
        }

        var basicDocuments = new[]
        {
            new { Discipline = "architecture", Code = "KT-BD-101", Title = "Tổng mặt bằng và mặt đứng xưởng may", Status = BasicDesignDocStatus.PermitApproved },
            new { Discipline = "structure", Code = "KC-BD-101", Title = "Kết cấu móng và sàn khu sản xuất", Status = BasicDesignDocStatus.InternallyApproved },
            new { Discipline = "mep", Code = "MEP-BD-101", Title = "Nguyên lý cấp điện, chiếu sáng và thông gió xưởng", Status = BasicDesignDocStatus.InternallyApproved },
        };
        foreach (var document in basicDocuments)
        {
            if (db.BasicDesignDocs.Any(item => item.DesignProjectId == project.Id
                                           && item.DocumentCode == document.Code)) continue;
            db.BasicDesignDocs.Add(new BasicDesignDoc
            {
                DesignProjectId = project.Id,
                DisciplineCode = document.Discipline,
                DocumentCode = document.Code,
                Title = document.Title,
                Description = "Hồ sơ thiết kế cơ sở đã hoàn tất để chuyển sang triển khai bản vẽ thi công.",
                OwnerUserId = owner.Id,
                Status = document.Status,
                Note = $"{BasicMarker} Approved lifecycle document.",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                ApprovedAt = now.AddDays(-85),
                CreatedAt = now.AddDays(-96),
                UpdatedAt = now.AddDays(-85),
            });
        }

        db.SaveChanges();
    }

    private static void SeedDesignSampleFiles(AppDbContext db, string? webRootPath)
    {
        var basicDocuments = db.BasicDesignDocs
            .Include(item => item.DesignProject)
            .Where(item => item.Note != null
                        && (item.Note.StartsWith("[SAMPLE_BD]")
                         || item.Note.StartsWith("[SAMPLE_BD_HISTORY]")))
            .ToList();
        var shopDrawings = db.ShopDrawings
            .Include(item => item.DesignProject)
            .Where(item => item.Note != null && item.Note.StartsWith("[SAMPLE_SD]"))
            .ToList();

        foreach (var document in basicDocuments)
        {
            AttachDesignSampleFile(
                document.DocumentCode,
                "basic",
                document.DesignProject?.ProjectCode,
                document.DisciplineCode,
                document.Title,
                document.Status.ToString(),
                document.CreatedAt,
                [
                    "Document class: Basic Design / Design Development",
                    "Design basis: TCVN load, fire safety and accessibility requirements",
                    "Review scope: geometry, coordination, material intent and permit readiness",
                    "Sheet scale: 1:100 unless noted otherwise",
                    "Status: DEMONSTRATION FILE - NOT FOR CONSTRUCTION",
                ],
                webRootPath,
                () => document.FilePath,
                value => document.FilePath = value,
                value => document.OriginalFileName = value,
                value => document.FileSize = value,
                value => document.ContentType = value);
        }

        foreach (var drawing in shopDrawings)
        {
            AttachDesignSampleFile(
                drawing.DrawingCode,
                "shop",
                drawing.DesignProject?.ProjectCode,
                drawing.DisciplineCode,
                drawing.Title,
                drawing.Status.ToString(),
                drawing.CreatedAt,
                [
                    $"Construction package: {drawing.ConstructionItem}",
                    "Coordination: Architecture / Structure / MEP interfaces checked",
                    "General note: Verify all dimensions on site before fabrication",
                    "Drawing scale: 1:50; details 1:20 and 1:10",
                    "Status: DEMONSTRATION FILE - VERIFY IFC STATUS BEFORE SITE USE",
                ],
                webRootPath,
                () => drawing.FilePath,
                value => drawing.FilePath = value,
                value => drawing.OriginalFileName = value,
                value => drawing.FileSize = value,
                value => drawing.ContentType = value);
        }

        db.SaveChanges();
    }

    private static void AttachDesignSampleFile(
        string code,
        string category,
        string? projectCode,
        string discipline,
        string title,
        string status,
        DateTime issueDate,
        IEnumerable<string> technicalNotes,
        string? webRootPath,
        Func<string?> getFilePath,
        Action<string> setFilePath,
        Action<string> setOriginalFileName,
        Action<long> setFileSize,
        Action<string> setContentType)
    {
        var safeCode = new string(code.ToLowerInvariant()
            .Select(character => char.IsLetterOrDigit(character) ? character : '-')
            .ToArray()).Trim('-');
        var fileName = $"{safeCode}.pdf";
        var relativePath = $"/files/design/{category}/{fileName}";
        var lines = new List<string>
        {
            $"Project: {projectCode ?? "NICON-SAMPLE"}",
            $"Document number: {code}",
            $"Discipline: {discipline.ToUpperInvariant()}",
            $"Title: {title}",
            $"Workflow status: {status}",
            $"Issue date: {issueDate:yyyy-MM-dd}",
            "Prepared by: NICON Design & Engineering Team",
        };
        lines.AddRange(technicalNotes);
        var bytes = BuildPlaceholderPdf($"NICON SAMPLE DRAWING - {code}", lines);

        var currentPath = getFilePath();
        if (string.IsNullOrWhiteSpace(currentPath))
        {
            setFilePath(relativePath);
            setOriginalFileName(fileName);
            setFileSize(bytes.Length);
            setContentType("application/pdf");
            currentPath = relativePath;
        }

        if (string.IsNullOrWhiteSpace(webRootPath)
            || !string.Equals(currentPath, relativePath, StringComparison.Ordinal)) return;

        var root = Path.GetFullPath(webRootPath);
        var target = Path.GetFullPath(Path.Combine(root, relativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(rootPrefix, StringComparison.Ordinal)) return;

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (!File.Exists(target)) File.WriteAllBytes(target, bytes);
        setFileSize(new FileInfo(target).Length);
    }

    /// <summary>
    /// NIH-117 Drawing Revision showcase. Attaches R1 revisions to the
    /// first sample shop drawing and the first sample basic design doc
    /// so the revision tab lights up on a fresh DB. Idempotent — guarded
    /// on the "[SAMPLE_REV]" marker in Note.
    /// </summary>
    private static void SeedDrawingRevisions(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_REV]";
        // First seeded ShopDrawing — bump it with a client-request R1 +
        // a follow-up MEP-coordination R2 so the FE has real diff data
        // to show.
        var firstShop = db.ShopDrawings
            .Where(s => s.Note != null && s.Note.StartsWith("[SAMPLE_SD]"))
            .OrderBy(s => s.Id)
            .FirstOrDefault();
        if (firstShop is not null)
        {
            if (!db.DrawingRevisions.Any(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing
                && revision.TargetId == firstShop.Id && revision.RevisionNumber == 1))
            {
                db.DrawingRevisions.Add(new DrawingRevision
                {
                    TargetType = DrawingRevisionTargetType.ShopDrawing,
                    TargetId = firstShop.Id,
                    RevisionNumber = 1,
                    ReasonCode = "client-request",
                    Note = $"{SampleMarker} Chủ đầu tư yêu cầu điều chỉnh cổng nhập hàng sang trục B.",
                    IsCurrent = false,
                    CreatedByUserId = owner.Id,
                    CreatedAt = now.AddDays(-70),
                });
            }
            if (!db.DrawingRevisions.Any(revision => revision.TargetType == DrawingRevisionTargetType.ShopDrawing
                && revision.TargetId == firstShop.Id && revision.RevisionNumber == 2))
            {
                db.DrawingRevisions.Add(new DrawingRevision
                {
                    TargetType = DrawingRevisionTargetType.ShopDrawing,
                    TargetId = firstShop.Id,
                    RevisionNumber = 2,
                    ReasonCode = "mep-sync",
                    Note = $"{SampleMarker} Đồng bộ tuyến máng cáp với hệ thống thông gió xưởng may.",
                    IsCurrent = true,
                    CreatedByUserId = owner.Id,
                    CreatedAt = now.AddDays(-68),
                });
            }
        }

        // First seeded BasicDesignDoc — one revision showing the reason
        // matrix flows across both drawing families.
        var firstBasic = db.BasicDesignDocs
            .Where(b => b.Note != null && b.Note.StartsWith("[SAMPLE_BD]"))
            .OrderBy(b => b.Id)
            .FirstOrDefault();
        if (firstBasic is not null)
        {
            if (!db.DrawingRevisions.Any(revision => revision.TargetType == DrawingRevisionTargetType.BasicDesignDoc
                && revision.TargetId == firstBasic.Id && revision.RevisionNumber == 1))
            {
                db.DrawingRevisions.Add(new DrawingRevision
                {
                    TargetType = DrawingRevisionTargetType.BasicDesignDoc,
                    TargetId = firstBasic.Id,
                    RevisionNumber = 1,
                    ReasonCode = "technical-fix",
                    Note = $"{SampleMarker} Cập nhật cao độ tim cột theo khảo sát thực địa.",
                    IsCurrent = true,
                    CreatedByUserId = owner.Id,
                    CreatedAt = now.AddDays(-3),
                });
            }
        }

        db.SaveChanges();
    }

    /// <summary>
    /// NIH-118 IFC Release showcase. The sample factory has an issued IFC
    /// package before site work begins. Idempotent on the sample marker.
    /// </summary>
    private static void SeedIfcReleases(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_IFC]";

        var legacySamples = db.IfcReleases
            .Where(r => r.Note == $"{SampleMarker} Sample IFC packet — bundled the first approved shop drawings.")
            .ToList();
        foreach (var sampleRelease in legacySamples)
        {
            sampleRelease.Note = $"{SampleMarker} Gói IFC mẫu — gồm các bản vẽ thiết kế chi tiết đã duyệt đầu tiên.";
        }
        if (legacySamples.Count > 0) db.SaveChanges();

        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;
        const string releaseNumber = "IFC-SAMPLE-001";

        // Include already-released drawings when repairing sample children.
        var approvedDrawings = db.ShopDrawings
            .Where(s => s.DesignProjectId == project.Id
                     && (s.Status == ShopDrawingStatus.Approved
                      || s.Status == ShopDrawingStatus.PendingIfc
                      || s.Status == ShopDrawingStatus.Released))
            .OrderBy(s => s.Id)
            .Take(3)
            .ToList();
        if (approvedDrawings.Count == 0) return;

        var existingRelease = db.IfcReleases
            .Include(release => release.Items)
            .Include(release => release.Recipients)
            .OrderBy(release => release.Id)
            .FirstOrDefault(release => release.DesignProjectId == project.Id
                && (release.ReleaseNumber == releaseNumber
                    || (release.Note != null && release.Note.StartsWith(SampleMarker))));
        if (existingRelease is not null)
        {
            if (existingRelease.Note != null && existingRelease.Note.StartsWith(SampleMarker))
            {
                foreach (var drawing in approvedDrawings)
                {
                    if (!existingRelease.Items.Any(item => item.ShopDrawingId == drawing.Id))
                    {
                        existingRelease.Items.Add(new IfcReleaseItem { ShopDrawingId = drawing.Id });
                    }
                }
                var recipients = new[]
                {
                    (Name: "Công ty Xây dựng Bắc Việt", Type: "main-contractor"),
                    (Name: "Tư vấn Giám sát Hưng Phát", Type: "supervisor"),
                    (Name: "Công ty Cổ phần May mặc An Phú", Type: "client"),
                };
                foreach (var recipient in recipients)
                {
                    if (!existingRelease.Recipients.Any(item => item.Name == recipient.Name
                        && item.RecipientTypeCode == recipient.Type))
                    {
                        existingRelease.Recipients.Add(new IfcReleaseRecipient
                        {
                            Name = recipient.Name,
                            RecipientTypeCode = recipient.Type,
                        });
                    }
                }
                db.SaveChanges();
            }
            return;
        }

        var release = new IfcRelease
        {
            DesignProjectId = project.Id,
            ReleaseNumber = releaseNumber,
            Title = "Phát hành bản vẽ IFC xưởng may tầng 1",
            Status = IfcReleaseStatus.Released,
            ReleaseDate = now.AddDays(-65),
            IssuedByUserId = owner.Id,
            Note = $"{SampleMarker} Bản vẽ thi công nhà máy may đã phát hành cho nhà thầu, giám sát và chủ đầu tư.",
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-67),
            UpdatedAt = now.AddDays(-65),
            Items = approvedDrawings.Select(d => new IfcReleaseItem
            {
                ShopDrawingId = d.Id,
            }).ToList(),
            Recipients = new List<IfcReleaseRecipient>
            {
                new() { Name = "Công ty Xây dựng Bắc Việt", RecipientTypeCode = "main-contractor" },
                new() { Name = "Tư vấn Giám sát Hưng Phát", RecipientTypeCode = "supervisor" },
                new() { Name = "Công ty Cổ phần May mặc An Phú", RecipientTypeCode = "client" },
            },
        };
        db.IfcReleases.Add(release);
        foreach (var drawing in approvedDrawings) drawing.Status = ShopDrawingStatus.Released;
        db.SaveChanges();
    }

    /// <summary>
    /// Issue #511 showcase: a second IFC packet whose Chủ nhiệm check is done and which waits for the
    /// project's PM, so "Chờ tôi duyệt" has a sample. Skipped when the architect, Chủ nhiệm and PM
    /// are not three different people. Idempotent on the release number.
    /// </summary>
    private static void SeedPendingIfcRelease(AppDbContext db, DateTime now)
    {
        const string releaseNumber = "IFC-SAMPLE-002";
        var project = db.DesignProjects
            .Include(dp => dp.OperationalProject)
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null || db.IfcReleases.Any(r => r.DesignProjectId == project.Id
                && r.ReleaseNumber == releaseNumber)) return;
        if (project.ProjectManagerUserId is not int designManagerId
            || project.OperationalProject?.ProjectManagerUserId is not int pmId) return;
        var architect = ResolveRoleUser(db, RbacRoleCodes.Architect, db.Users.OrderBy(u => u.Id).First());
        if (new[] { architect.Id, designManagerId, pmId }.Distinct().Count() != 3) return;

        const string drawingCode = "KC-SD-002";
        var drawing = db.ShopDrawings.FirstOrDefault(d => d.DesignProjectId == project.Id && d.DrawingCode == drawingCode);
        if (drawing is null)
        {
            drawing = new ShopDrawing
            {
                DesignProjectId = project.Id,
                DisciplineCode = "structure",
                ConstructionItem = "Dầm sàn tầng 1",
                DrawingCode = drawingCode,
                Title = "Bố trí cốt thép dầm sàn tầng 1",
                OwnerUserId = architect.Id,
                Status = ShopDrawingStatus.Approved,
                Note = "[SAMPLE_SD] Bản vẽ thiết kế chi tiết mẫu chờ phát hành IFC.",
                CreatedByUserId = architect.Id,
                UpdatedByUserId = architect.Id,
                ApprovedAt = now.AddDays(-4),
                CreatedAt = now.AddDays(-9),
                UpdatedAt = now.AddDays(-4),
            };
            db.ShopDrawings.Add(drawing);
        }

        var submittedAt = now.AddDays(-2);
        var checkedAt = now.AddDays(-1);
        string NameOf(int id) => db.Users.Where(u => u.Id == id).Select(u => u.FullName ?? u.Email).First();
        var steps = new List<QuoteApprovalStep>
        {
            new(1, "Chủ nhiệm thiết kế kiểm tra", DefaultApproverRules.DesignManager.Key, 24, designManagerId,
                NameOf(designManagerId), submittedAt, checkedAt),
            new(2, "PM xác nhận phát hành", DefaultApproverRules.ProjectManager.Key, 24, pmId,
                NameOf(pmId), checkedAt, null),
        };
        db.IfcReleases.Add(new IfcRelease
        {
            DesignProject = project,
            ReleaseNumber = releaseNumber,
            Title = "Phát hành bản vẽ IFC kết cấu xưởng may tầng 1",
            Status = IfcReleaseStatus.PendingApproval,
            ApprovalStepsJson = QuoteApprovalChain.Write(steps),
            ApprovalStepIndex = 1,
            SubmittedByUserId = architect.Id,
            SubmittedAt = submittedAt,
            Note = "[SAMPLE_IFC_PENDING] Gói chờ PM xác nhận phát hành.",
            CreatedByUserId = architect.Id,
            UpdatedByUserId = designManagerId,
            CreatedAt = now.AddDays(-3),
            UpdatedAt = checkedAt,
            Items = [new IfcReleaseItem { ShopDrawing = drawing }],
            Recipients =
            [
                new IfcReleaseRecipient { Name = "Công ty Xây dựng Bắc Việt", RecipientTypeCode = "main-contractor" },
                new IfcReleaseRecipient { Name = "Tư vấn Giám sát Hưng Phát", RecipientTypeCode = "supervisor" },
            ],
            Decisions =
            [
                new IfcReleaseDecision { Action = IfcReleaseDecisionActions.Submit, ActorUserId = architect.Id, CreatedAt = submittedAt },
                new IfcReleaseDecision
                {
                    Action = IfcReleaseDecisionActions.Approve,
                    StepOrder = 1,
                    StepName = steps[0].Name,
                    ActorUserId = designManagerId,
                    CreatedAt = checkedAt,
                },
            ],
        });
        db.SaveChanges();
    }

    /// <summary>
    /// M4 sample tasks (NIH-141) — seed a small dependent chain on the
    /// first ShopDrawing-stage project so the Gantt page has something
    /// to draw (planned/actual/overdue/progress mixed) without hand-crafted
    /// API calls. Idempotent: guarded by a marker in Description.
    /// </summary>
    private static void SeedConstructionTasks(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_CONSTR]";
        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing
                      && dp.OperationalProjectId != null)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        var today = DateOnly.FromDateTime(now);

        // Task 1 — Completed on time.
        var mobilization = new ConstructionTask
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            TaskCode = "T-001",
            Wbs = "1.1",
            Name = "Huy \u0111\u1ed9ng nh\u00e2n l\u1ef1c & thi\u1ebft b\u1ecb",
            Description = $"{SampleMarker} Mobilise crew, cranes and lay down area.",
            PlannedStart = today.AddDays(-40),
            PlannedEnd = today.AddDays(-30),
            ActualStart = today.AddDays(-40),
            ActualEnd = today.AddDays(-31),
            ProgressPercent = 100,
            OwnerUserId = owner.Id,
            Status = ConstructionTaskStatus.Completed,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now.AddDays(-31),
        };

        // Task 2 — In progress, on track.
        var foundation = new ConstructionTask
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            TaskCode = "T-002",
            Wbs = "1.2",
            Name = "\u0110\u00e0o m\u00f3ng & \u0111\u1ed5 b\u00ea t\u00f4ng l\u00f3t",
            Description = $"{SampleMarker} Excavate footings and pour blinding concrete.",
            PlannedStart = today.AddDays(-29),
            PlannedEnd = today.AddDays(-5),
            ActualStart = today.AddDays(-28),
            ActualEnd = null,
            ProgressPercent = 65,
            OwnerUserId = owner.Id,
            Status = ConstructionTaskStatus.InProgress,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now.AddDays(-1),
        };

        // Task 3 — Planned, would start after T-002 completes.
        var superstructure = new ConstructionTask
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            TaskCode = "T-003",
            Wbs = "1.3",
            Name = "K\u1ebft c\u1ea5u b\u00ea t\u00f4ng c\u1ed9t & d\u1ea7m",
            Description = $"{SampleMarker} Columns and beams once footings cured.",
            PlannedStart = today.AddDays(-4),
            PlannedEnd = today.AddDays(20),
            ProgressPercent = 0,
            OwnerUserId = owner.Id,
            Status = ConstructionTaskStatus.Planned,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now.AddDays(-45),
        };

        // Task 4 — Overdue (was due yesterday, still InProgress).
        var mepRoughIn = new ConstructionTask
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            TaskCode = "T-004",
            Wbs = "2.1",
            Name = "Lắp đặt ống điện và máng cáp xưởng may tầng 1",
            Description = $"{SampleMarker} Thi công ống điện và máng cáp khu sản xuất chậm so với kế hoạch.",
            PlannedStart = today.AddDays(-10),
            PlannedEnd = today.AddDays(-1),
            ActualStart = today.AddDays(-10),
            ActualEnd = null,
            ProgressPercent = 80,
            OwnerUserId = owner.Id,
            Status = ConstructionTaskStatus.InProgress,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-45),
            UpdatedAt = now.AddDays(-1),
        };

        var tasks = new[] { mobilization, foundation, superstructure, mepRoughIn };
        var newMepTask = false;
        foreach (var task in tasks)
        {
            if (!db.ConstructionTasks.Any(existing => existing.OperationalProjectId == project.OperationalProjectId
                && existing.TaskCode == task.TaskCode))
            {
                db.ConstructionTasks.Add(task);
                if (task == mepRoughIn) newMepTask = true;
            }
        }
        db.SaveChanges();

        // Only initialize a newly-created demo task; never restore a user's removed links.
        if (newMepTask)
        {
            var lightingItem = db.IfcReleaseItems.FirstOrDefault(item =>
                item.IfcRelease.DesignProjectId == project.Id &&
                item.IfcRelease.Status == IfcReleaseStatus.Released &&
                item.IfcRelease.ReleaseNumber == "IFC-SAMPLE-001" &&
                item.ShopDrawing.DrawingCode == "MEP-SD-002" &&
                item.ShopDrawing.Status == ShopDrawingStatus.Released);
            if (lightingItem is not null)
            {
                db.ConstructionTaskDrawings.Add(new ConstructionTaskDrawing
                {
                    ConstructionTaskId = mepRoughIn.Id,
                    IfcReleaseItemId = lightingItem.Id,
                    CreatedByUserId = owner.Id,
                    CreatedAt = now,
                });
                db.SaveChanges();
            }
        }

        var tasksByCode = db.ConstructionTasks
            .Where(task => task.OperationalProjectId == project.OperationalProjectId
                && new[] { "T-001", "T-002", "T-003" }.Contains(task.TaskCode))
            .ToDictionary(task => task.TaskCode, task => task.Id);
        var dependencies = new[] { (Task: "T-002", Predecessor: "T-001"), (Task: "T-003", Predecessor: "T-002") };
        foreach (var dependency in dependencies)
        {
            if (!tasksByCode.TryGetValue(dependency.Task, out var taskId)
                || !tasksByCode.TryGetValue(dependency.Predecessor, out var predecessorId)
                || db.ConstructionTaskDependencies.Any(existing => existing.TaskId == taskId
                    && existing.PredecessorTaskId == predecessorId)) continue;
            db.ConstructionTaskDependencies.Add(new ConstructionTaskDependency
            {
                TaskId = taskId,
                PredecessorTaskId = predecessorId,
            });
        }
        db.SaveChanges();
    }

    /// <summary>
    /// M4 sample site diaries (NIH-142) — three entries on the first
    /// ShopDrawing-stage project spanning the whole Draft → Submitted →
    /// Confirmed workflow so the daily-log page always has something to
    /// showcase (each status pill is exercised). Idempotent via a
    /// marker in <c>Note</c>.
    /// </summary>
    private static void SeedSiteDiaries(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_DIARY]";
        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing
                      && dp.OperationalProjectId != null)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        // Only seed weather + diary if the master data seeded first (it
        // will have, but be defensive so a partial seed doesn't crash).
        if (!db.MasterDataOptions.Any(m => m.Category == "diary_weather" && m.Code == "sunny")) return;

        var today = new DateOnly(2026, 1, 15);
        var confirmed = new SiteDiary
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            DiaryDate = today.AddDays(-2),
            WeatherCode = "sunny",
            WeatherNote = "N\u1eafng nh\u1eb9, 29\u00b0C",
            HeadcountLabor = 42,
            HeadcountEngineers = 3,
            HeadcountSupervisors = 2,
            HeadcountSubcontractors = 8,
            MachinesSummary = "1 c\u1ea9u th\u00e1p, 2 m\u00e1y \u0111\u00e0o, 1 xe b\u00ea t\u00f4ng",
            MaterialsReceived = "18 T th\u00e9p \u0111\u00f4i #16, 45 m\u00b3 b\u00ea t\u00f4ng th\u01b0\u01a1ng ph\u1ea9m C30",
            WorkPerformed = "\u0110\u1ed5 b\u00ea t\u00f4ng m\u00f3ng b\u0103ng tr\u1ee5c A-D. Ho\u00e0n th\u00e0nh 60% l\u01b0\u1ee3ng \u0111\u1ed5 c\u1ee7a ng\u00e0y.",
            Incidents = "Kh\u00f4ng c\u00f3 s\u1ef1 c\u1ed1.",
            Note = $"{SampleMarker} \u0110\u00e3 x\u00e1c nh\u1eadn - m\u1eabu",
            Status = SiteDiaryStatus.Confirmed,
            SubmittedAt = now.AddDays(-2).AddHours(17),
            SubmittedByUserId = owner.Id,
            ConfirmedAt = now.AddDays(-1).AddHours(9),
            ConfirmedByUserId = owner.Id,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1).AddHours(9),
        };

        var submitted = new SiteDiary
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            DiaryDate = today.AddDays(-1),
            WeatherCode = "cloudy",
            WeatherNote = "Nhi\u1ec1u m\u00e2y, gi\u00f3 nh\u1eb9",
            HeadcountLabor = 38,
            HeadcountEngineers = 3,
            HeadcountSupervisors = 2,
            HeadcountSubcontractors = 5,
            MachinesSummary = "1 c\u1ea9u th\u00e1p, 2 m\u00e1y \u0111\u00e0o",
            MaterialsReceived = "Kh\u00f4ng nh\u1eadn v\u1eadt t\u01b0 m\u1edbi.",
            WorkPerformed = "L\u1eafp c\u1ed1t th\u00e9p m\u00f3ng tr\u1ee5c E-G, chu\u1ea9n b\u1ecb v\u00e1n khu\u00f4n.",
            Incidents = "1 c\u00f4ng nh\u00e2n c\u1eaft tay nh\u1eb9 khi c\u1eaft th\u00e9p, \u0111\u00e3 s\u01a1 c\u1ee9u.",
            Note = $"{SampleMarker} \u0110\u00e3 g\u1eedi ch\u1edd x\u00e1c nh\u1eadn - m\u1eabu",
            Status = SiteDiaryStatus.Submitted,
            SubmittedAt = now.AddDays(-1).AddHours(18),
            SubmittedByUserId = owner.Id,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-1),
            UpdatedAt = now.AddDays(-1).AddHours(18),
        };

        var draft = new SiteDiary
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            DiaryDate = today,
            WeatherCode = "rain",
            WeatherNote = "M\u01b0a nh\u1eb9 t\u1eeb 14h, t\u1ea1m d\u1eebng \u0111\u1ed5 b\u00ea t\u00f4ng",
            HeadcountLabor = 20,
            HeadcountEngineers = 2,
            HeadcountSupervisors = 1,
            HeadcountSubcontractors = 0,
            MachinesSummary = "1 c\u1ea9u th\u00e1p (\u0111\u1ec3 y\u00ean, gi\u00f3 kh\u00f4ng \u0111\u1ea1t ng\u01b0\u1ee1ng)",
            MaterialsReceived = null,
            WorkPerformed = "Bu\u1ed5i s\u00e1ng: gia c\u00f4ng c\u1ed1t th\u00e9p trong l\u00e1n. Chi\u1ec1u: t\u1ea1m d\u1eebng do m\u01b0a.",
            Incidents = null,
            Note = $"{SampleMarker} Nh\u00e1p - m\u1eabu",
            Status = SiteDiaryStatus.Draft,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var diary in new[] { confirmed, submitted, draft })
        {
            if (!db.SiteDiaries.Any(existing => existing.OperationalProjectId == project.OperationalProjectId
                && existing.DiaryDate == diary.DiaryDate))
            {
                db.SiteDiaries.Add(diary);
            }
        }
        db.SaveChanges();
    }

    /// <summary>
    /// M4 sample punch items (NIH-146) — 5 items across every status
    /// so the punch-list page always has a hit on each stat pill and
    /// one overdue row on a fresh boot. Idempotent via <c>Note</c>
    /// marker.
    /// </summary>
    private static void SeedPunchItems(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleMarker = "[SAMPLE_PUNCH]";
        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing
                      && dp.OperationalProjectId != null)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        var today = DateOnly.FromDateTime(now);
        var items = new[]
        {
            new PunchItem
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                PunchCode = "P-001",
                Title = "T\u01b0\u1eddng khu WC t\u1ea7ng 1 b\u1ecb r\u1ea1n ch\u00e2n chim",
                Description = "Xu\u1ea5t hi\u1ec7n v\u1ebft n\u1ee9t nh\u1ecf tr\u1ea3i d\u1ecdc theo m\u1ea3ng t\u01b0\u1eddng ph\u00eda \u0111\u00f4ng.",
                Location = "T\u1ea7ng 1 - khu WC nam",
                Severity = PunchSeverity.Medium,
                AssigneeUserId = owner.Id,
                Deadline = today.AddDays(-2), // overdue
                Status = PunchStatus.Open,
                Note = $"{SampleMarker} m\u1eabu - m\u1edf, tr\u1ec5",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-8),
                UpdatedAt = now.AddDays(-8),
            },
            new PunchItem
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                PunchCode = "P-002",
                Title = "\u1ed4 c\u1eafm \u0111i\u1ec7n ph\u00f2ng 302 kh\u00f4ng ho\u1ea1t \u0111\u1ed9ng",
                Location = "T\u1ea7ng 3 - ph\u00f2ng 302",
                Severity = PunchSeverity.High,
                AssigneeUserId = owner.Id,
                Deadline = today.AddDays(3),
                Status = PunchStatus.InProgress,
                Note = $"{SampleMarker} m\u1eabu - \u0111ang x\u1eed l\u00fd",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-5),
                UpdatedAt = now.AddDays(-1),
            },
            new PunchItem
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                PunchCode = "P-003",
                Title = "K\u00ednh c\u1eeda s\u1ed5 x\u01b0\u1edbng b\u1ecb x\u01b0\u1edbc nh\u1eb9",
                Location = "T\u1ea7ng 2 - x\u01b0\u1edbng may",
                Severity = PunchSeverity.Low,
                AssigneeUserId = owner.Id,
                Status = PunchStatus.Fixed,
                ResolutionNote = "\u0110\u00e3 \u0111\u00e1nh b\u00f3ng b\u1ec1 m\u1eb7t k\u00ednh, \u0111ang ch\u1edd nghi\u1ec7m thu.",
                Note = $"{SampleMarker} m\u1eabu - ch\u1edd nghi\u1ec7m thu",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-6),
                UpdatedAt = now.AddDays(-1),
            },
            new PunchItem
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                PunchCode = "P-004",
                Title = "S\u00e0n \u0111\u00e1 hoa c\u01b0\u01a1ng sanh chi\u1ebfu ngh\u1ec9 kh\u00f4ng b\u1eb1ng ph\u1eb3ng",
                Location = "Chi\u1ebfu ngh\u1ec9 t\u1ea7ng 2-3",
                Severity = PunchSeverity.Critical,
                AssigneeUserId = owner.Id,
                Status = PunchStatus.Verified,
                ResolutionNote = "\u0110\u00e3 c\u1eaft l\u1ea1i mi\u1ebfng \u0111\u00e1 v\u00e0 c\u00e2n b\u1eb1ng th\u1ee7 c\u00f4ng.",
                VerifiedAt = now.AddDays(-2),
                VerifiedByUserId = owner.Id,
                Note = $"{SampleMarker} m\u1eabu - \u0111\u00e3 \u0111\u00f3ng",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-10),
                UpdatedAt = now.AddDays(-2),
            },
            new PunchItem
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                PunchCode = "P-005",
                Title = "\u0110\u1ec1 ngh\u1ecb thay quy c\u00e1ch tay v\u1ecbn",
                Location = "C\u1ea7u thang b\u1ed9",
                Severity = PunchSeverity.Low,
                Status = PunchStatus.Cancelled,
                Note = $"{SampleMarker} m\u1eabu - hu\u1ef7 do CDT \u0111\u1ed3ng \u00fd gi\u1eef quy c\u00e1ch c\u0169",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-15),
                UpdatedAt = now.AddDays(-12),
            },
        };
        foreach (var item in items)
        {
            if (!db.PunchItems.Any(existing => existing.OperationalProjectId == project.OperationalProjectId
                && existing.PunchCode == item.PunchCode))
            {
                db.PunchItems.Add(item);
            }
        }
        db.SaveChanges();
    }

    private static void SeedAcceptanceRecords(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        // Site command records the evidence; the project manager approves it.
        var author = ResolveOtherRoleUser(db, RbacRoleCodes.SiteCommander, owner);
        const string SampleMarker = "[SAMPLE_ACCEPT]";
        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing
                      && dp.OperationalProjectId != null)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        var task = db.ConstructionTasks
            .Where(t => t.OperationalProjectId == project.OperationalProjectId
                     && t.Description != null
                     && t.Description.StartsWith("[SAMPLE_CONSTR]"))
            .OrderBy(t => t.TaskCode)
            .FirstOrDefault();

        var today = DateOnly.FromDateTime(now);

        var draft = new AcceptanceRecord
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            ConstructionTaskId = task?.Id,
            AcceptanceCode = "A-001",
            Title = "Nghiệm thu móng phần cột trục A",
            Description = $"{SampleMarker} Draft record — waiting for site walk-through.",
            AcceptanceDate = today.AddDays(3),
            Location = "Trục A – Tầng hầm",
            Participants = "Chủ đầu tư, Tư vấn giám sát, Nhà thầu chính",
            Findings = "Kiểm tra cường độ bê tông theo lô đúc 28 ngày.",
            Status = AcceptanceStatus.Draft,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddDays(-1),
        };

        var submitted = new AcceptanceRecord
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            ConstructionTaskId = task?.Id,
            AcceptanceCode = "A-002",
            Title = "Nghiệm thu thép cột trục B (đợt 1)",
            Description = $"{SampleMarker} Submitted — awaiting client approval.",
            AcceptanceDate = today.AddDays(1),
            Location = "Trục B – Tầng 1",
            Participants = "Chủ đầu tư, Tư vấn giám sát, Nhà thầu chính, Nhà thầu phụ MEP",
            Findings = "Đã kiểm tra chủng loại thép và vị trí lắp đặt.",
            Status = AcceptanceStatus.Submitted,
            SubmittedAt = now.AddHours(-6),
            SubmittedByUserId = owner.Id,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-3),
            UpdatedAt = now.AddHours(-6),
        };

        var overdue = new AcceptanceRecord
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            AcceptanceCode = "A-003",
            Title = "Nghiệm thu chống thấm hầm — quá hạn",
            Description = $"{SampleMarker} Overdue submission for waterproofing acceptance.",
            AcceptanceDate = today.AddDays(-4),
            Location = "Tầng hầm B1",
            Participants = "Chủ đầu tư, Tư vấn giám sát, Nhà thầu chống thấm",
            Findings = "Đợi khắc phục 2 điểm rò rỉ đã ghi nhận.",
            Status = AcceptanceStatus.Draft,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-10),
            UpdatedAt = now.AddDays(-4),
        };

        var approved = new AcceptanceRecord
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            ConstructionTaskId = task?.Id,
            AcceptanceCode = "A-004",
            Title = "Nghiệm thu cốt nền phần móng đơn",
            Description = $"{SampleMarker} Approved by client, signed minutes archived.",
            AcceptanceDate = today.AddDays(-8),
            Location = "Toàn bộ móng đơn",
            Participants = "Chủ đầu tư, Tư vấn giám sát, Nhà thầu chính",
            Findings = "Đạt yêu cầu theo hồ sơ thiết kế.",
            ResolutionNote = "Đã ký biên bản, chuyển bước.",
            Status = AcceptanceStatus.Approved,
            SubmittedAt = now.AddDays(-9),
            SubmittedByUserId = author.Id,
            ApprovedAt = now.AddDays(-8),
            ApprovedByUserId = owner.Id,
            CreatedByUserId = author.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-15),
            UpdatedAt = now.AddDays(-8),
        };

        var rejected = new AcceptanceRecord
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            AcceptanceCode = "A-005",
            Title = "Nghiệm thu bê tông cột — cần khắc phục",
            Description = $"{SampleMarker} Rejected due to concrete finish issues.",
            AcceptanceDate = today.AddDays(-2),
            Location = "Trục C – Cột C1",
            Participants = "Chủ đầu tư, Tư vấn giám sát",
            Findings = "Bề mặt bê tông có rỗ tại 3 vị trí, cần trát bù.",
            ResolutionNote = "Yêu cầu nhà thầu khắc phục và tái nộp trong tuần.",
            Status = AcceptanceStatus.Rejected,
            SubmittedAt = now.AddDays(-3),
            SubmittedByUserId = owner.Id,
            RejectedAt = now.AddDays(-2),
            RejectedByUserId = owner.Id,
            RevisionCount = 0,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-5),
            UpdatedAt = now.AddDays(-2),
        };

        foreach (var record in new[] { draft, submitted, overdue, approved, rejected })
        {
            if (!db.AcceptanceRecords.Any(existing => existing.OperationalProjectId == project.OperationalProjectId
                && existing.AcceptanceCode == record.AcceptanceCode))
            {
                db.AcceptanceRecords.Add(record);
            }
        }
        db.SaveChanges();
    }

    /// <summary>
    /// Seed default as-built document categories (NIH-452).
    /// Must run before SeedAsBuiltDocuments.
    /// </summary>
    private static void SeedAsBuiltDocumentCategories(AppDbContext db)
    {
        var categories = new[]
        {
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
            },
        };

        foreach (var category in categories)
        {
            if (!db.AsBuiltDocumentCategories.Any(existing => existing.Code == category.Code))
            {
                db.AsBuiltDocumentCategories.Add(category);
            }
        }
        db.SaveChanges();
    }

    /// <summary>
    /// M4 sample as-built dossier (NIH-145) — 6 documents covering
    /// every category across Draft/Submitted/Approved/Archived so the
    /// completeness roll-up on the list page has real numbers on a
    /// fresh boot. Idempotent via <c>Note</c> marker.
    /// </summary>
    private static void SeedAsBuiltDocuments(AppDbContext db, ApplicationUser owner, DateTime now, string? webRootPath)
    {
        // Site command submits the as-built records; the project manager approves them.
        var author = ResolveOtherRoleUser(db, RbacRoleCodes.SiteCommander, owner);
        const string SampleMarker = "[SAMPLE_ASBUILT]";
        MaterializeAsBuiltPlaceholders(webRootPath);
        // Resolve category IDs
        var categoryByCode = db.AsBuiltDocumentCategories
            .ToDictionary(c => c.Code, c => c.Id);

        var project = db.DesignProjects
            .Where(dp => dp.Note != null && dp.Note.StartsWith(SampleDesignProjectMarker)
                      && dp.CurrentStage == DesignProjectStage.ShopDrawing
                      && dp.OperationalProjectId != null)
            .OrderBy(dp => dp.Id)
            .FirstOrDefault();
        if (project is null) return;

        var docs = new[]
        {
            // Approved drawing — counts toward completeness.
            new AsBuiltDocument
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                DocumentCode = "AB-001",
                Title = "Bản vẽ hoàn công kiến trúc tầng 1",
                CategoryId = categoryByCode[AsBuiltCategoryCodes.Drawing],
                Status = AsBuiltStatus.Approved,
                FileUrl = "/files/asbuilt/sample-arch-l1.pdf",
                Note = $"{SampleMarker} Đã duyệt - mẫu",
                SubmittedAt = now.AddDays(-6),
                SubmittedByUserId = author.Id,
                ApprovedAt = now.AddDays(-4),
                ApprovedByUserId = owner.Id,
                CreatedByUserId = author.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-10),
                UpdatedAt = now.AddDays(-4),
            },
            // Archived acceptance minute — final.
            new AsBuiltDocument
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                DocumentCode = "AB-002",
                Title = "Biên bản nghiệm thu móng",
                CategoryId = categoryByCode[AsBuiltCategoryCodes.AcceptanceMinute],
                Status = AsBuiltStatus.Archived,
                FileUrl = "/files/asbuilt/sample-minute-foundation.pdf",
                Note = $"{SampleMarker} Đã khóa - mẫu",
                SubmittedAt = now.AddDays(-14),
                SubmittedByUserId = author.Id,
                ApprovedAt = now.AddDays(-12),
                ApprovedByUserId = owner.Id,
                ArchivedAt = now.AddDays(-1),
                CreatedByUserId = author.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-20),
                UpdatedAt = now.AddDays(-1),
            },
            // Approved test report.
            new AsBuiltDocument
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                DocumentCode = "AB-003",
                Title = "Báo cáo thí nghiệm bê tông C30",
                CategoryId = categoryByCode[AsBuiltCategoryCodes.TestReport],
                Status = AsBuiltStatus.Approved,
                FileUrl = "/files/asbuilt/sample-test-c30.pdf",
                Note = $"{SampleMarker} Đã duyệt - mẫu",
                SubmittedAt = now.AddDays(-8),
                SubmittedByUserId = author.Id,
                ApprovedAt = now.AddDays(-7),
                ApprovedByUserId = owner.Id,
                CreatedByUserId = author.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-12),
                UpdatedAt = now.AddDays(-7),
            },
            // Submitted warranty — waiting on PM approval, keeps
            // completeness at 3/4 so the header pill shows a gap.
            new AsBuiltDocument
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                DocumentCode = "AB-004",
                Title = "Chứng chỉ bảo hành thầu phụ MEP",
                CategoryId = categoryByCode[AsBuiltCategoryCodes.WarrantyCertificate],
                Status = AsBuiltStatus.Submitted,
                FileUrl = "/files/asbuilt/sample-warranty-mep.pdf",
                Note = $"{SampleMarker} Chờ duyệt - mẫu",
                SubmittedAt = now.AddDays(-1),
                SubmittedByUserId = owner.Id,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-3),
                UpdatedAt = now.AddDays(-1),
            },
            // Draft — editable, useful for demo edit/submit flow.
            new AsBuiltDocument
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                DocumentCode = "AB-005",
                Title = "Tập ảnh hoàn công phần ngoại thất",
                CategoryId = categoryByCode[AsBuiltCategoryCodes.Other],
                Status = AsBuiltStatus.Draft,
                Note = $"{SampleMarker} Nháp - mẫu",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddHours(-6),
                UpdatedAt = now.AddHours(-6),
            },
            // Cancelled — showcase soft-remove path.
            new AsBuiltDocument
            {
                DesignProjectId = project.Id,
                OperationalProjectId = project.OperationalProjectId!.Value,
                DocumentCode = "AB-006",
                Title = "Bản vẽ sai phiên bản - cần huỷ",
                CategoryId = categoryByCode[AsBuiltCategoryCodes.Drawing],
                Status = AsBuiltStatus.Cancelled,
                Note = $"{SampleMarker} Đã huỷ - mẫu",
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-15),
                UpdatedAt = now.AddDays(-14),
            },
        };
        foreach (var document in docs)
        {
            if (!db.AsBuiltDocuments.Any(existing => existing.OperationalProjectId == project.OperationalProjectId
                && existing.DocumentCode == document.DocumentCode))
            {
                db.AsBuiltDocuments.Add(document);
            }
        }
        db.SaveChanges();
    }

    private static void SeedHandoverRecords(AppDbContext db, ApplicationUser owner, DateTime now)
    {
        const string SampleCode = "HO-SAMPLE-001";
        var existing = db.HandoverRecords
            .Include(record => record.StatusHistory)
            .OrderBy(record => record.Id)
            .FirstOrDefault(record => record.HandoverCode == SampleCode);
        if (existing is not null)
        {
            if (!existing.StatusHistory.Any(history => history.FromStatus == null
                && history.ToStatus == HandoverStatus.Draft
                && history.Note == "Khởi tạo hồ sơ bàn giao mẫu."))
            {
                existing.StatusHistory.Add(new HandoverStatusHistory
                {
                    FromStatus = null,
                    ToStatus = HandoverStatus.Draft,
                    ChangedByUserId = owner.Id,
                    ChangedAt = existing.CreatedAt,
                    Note = "Khởi tạo hồ sơ bàn giao mẫu.",
                });
                db.SaveChanges();
            }
            return;
        }

        var project = db.DesignProjects
            .Where(item => item.Note != null
                        && item.Note.StartsWith(SampleDesignProjectMarker)
                        && item.OperationalProjectId != null
                        && !db.HandoverRecords.Any(record => record.OperationalProjectId == item.OperationalProjectId))
            .OrderByDescending(item => item.CurrentStage)
            .ThenBy(item => item.Id)
            .FirstOrDefault();
        if (project is null) return;

        var checklist = new[]
        {
            new { Name = "Kiểm tra vận hành hệ thống", IsCompleted = true, Note = (string?)"Đã chạy thử" },
            new { Name = "Đối chiếu hồ sơ hoàn công", IsCompleted = false, Note = (string?)"Chờ chứng chỉ bảo hành" },
            new { Name = "Xác nhận hiện trạng bàn giao", IsCompleted = false, Note = (string?)null },
        };
        var record = new HandoverRecord
        {
            DesignProjectId = project.Id,
            OperationalProjectId = project.OperationalProjectId!.Value,
            HandoverCode = SampleCode,
            Title = "Bàn giao Nhà máy may An Phú – KCN Quế Võ",
            Description = "Kiểm tra vận hành hệ thống, đối chiếu hồ sơ hoàn công và xác nhận hiện trạng trước bàn giao.",
            PlannedHandoverDate = DateOnly.FromDateTime(now.AddDays(14)),
            Location = "Nhà máy may An Phú, KCN Quế Võ, Bắc Ninh",
            ResponsibleUserId = project.ProjectManagerUserId ?? project.DesignLeadUserId ?? owner.Id,
            CommissioningCompleted = true,
            CommissioningNotes = "Đã chạy thử các hệ thống chính; tiếp tục theo dõi tải vận hành.",
            ChecklistItems = System.Text.Json.JsonSerializer.Serialize(checklist),
            ChecklistCompleted = false,
            Documents = "[]",
            Signatories = System.Text.Json.JsonSerializer.Serialize(new[] { "Đại diện nhà thầu" }),
            Status = HandoverStatus.Draft,
            CreatedByUserId = owner.Id,
            UpdatedByUserId = owner.Id,
            CreatedAt = now.AddDays(-2),
            UpdatedAt = now.AddHours(-4),
        };
        record.StatusHistory.Add(new HandoverStatusHistory
        {
            FromStatus = null,
            ToStatus = HandoverStatus.Draft,
            ChangedByUserId = owner.Id,
            ChangedAt = record.CreatedAt,
            Note = "Khởi tạo hồ sơ bàn giao mẫu.",
        });
        db.HandoverRecords.Add(record);
        db.SaveChanges();
    }

    private static ApplicationUser ResolveRoleUser(AppDbContext db, string roleRef, ApplicationUser fallback)
    {
        var reference = RoleReference.Parse(roleRef);
        return db.Users.Where(user => user.IsActive && user.RoleEntity != null && user.RoleEntity.Code == reference.RoleCode &&
                (reference.DepartmentCode == null || user.Department != null && user.Department.Code == reference.DepartmentCode))
            .OrderBy(user => user.Id).FirstOrDefault() ?? fallback;
    }

    /// <summary>
    /// An active user of the role other than <paramref name="other"/>, or any other active
    /// user, so a seeded record never shows its author approving it. Only a database with a
    /// single user (a bare test database) gets <paramref name="other"/> back.
    /// </summary>
    private static ApplicationUser ResolveOtherRoleUser(AppDbContext db, string roleRef, ApplicationUser other)
    {
        var reference = RoleReference.Parse(roleRef);
        var active = db.Users.Where(user => user.IsActive && user.Id != other.Id);
        return active.Where(user => user.RoleEntity != null && user.RoleEntity.Code == reference.RoleCode &&
                       (reference.DepartmentCode == null || user.Department != null && user.Department.Code == reference.DepartmentCode))
                   .OrderBy(user => user.Id).FirstOrDefault()
               ?? active.OrderBy(user => user.Id).FirstOrDefault()
               ?? other;
    }

    // Design is delivered under the customer's contract, never a supplier purchase order.
    private static List<Contract> GetSampleContracts(AppDbContext db) => db.Contracts
        .Where(contract => contract.Note != null && contract.Note.StartsWith(SampleContractMarker)
            && contract.Direction == ContractDirection.Upstream)
        .OrderByDescending(contract => contract.Status == ContractStatus.InProgress)
        .ThenBy(contract => contract.Id)
        .ToList();

    private static void SeedCapabilityDocumentVersion(AppDbContext db)
    {
        var document = db.CapabilityDocuments
            .Where(item => item.FilePath == "/files/capability/phap-nhan-erc.pdf" && item.ArchivedAt == null)
            .OrderBy(item => item.Id)
            .FirstOrDefault();
        if (document is null || db.CapabilityDocumentVersions.Any(version =>
                version.CapabilityDocumentId == document.Id && version.VersionNumber == 1)) return;
        if (document.Description == null || !document.Description.StartsWith(SampleCapabilityMarker)) return;

        db.CapabilityDocumentVersions.Add(new CapabilityDocumentVersion
        {
            CapabilityDocumentId = document.Id,
            VersionNumber = 1,
            FilePath = document.FilePath,
            OriginalFileName = document.OriginalFileName,
            FileSize = document.FileSize,
            ContentType = document.ContentType,
            UploadedByUserId = document.UploadedByUserId,
            CreatedAt = document.CreatedAt,
        });
        db.SaveChanges();
    }

    private static void MaterializeAsBuiltPlaceholders(string? webRootPath)
    {
        if (string.IsNullOrWhiteSpace(webRootPath)) return;

        var root = Path.GetFullPath(webRootPath);
        var storageDirectory = Path.GetFullPath(Path.Combine(root, "files", "asbuilt"));
        var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!storageDirectory.StartsWith(rootPrefix, StringComparison.Ordinal)) return;

        Directory.CreateDirectory(storageDirectory);
        var files = new Dictionary<string, string>
        {
            ["sample-arch-l1.pdf"] = "Sample as-built architecture drawing",
            ["sample-minute-foundation.pdf"] = "Sample foundation acceptance minute",
            ["sample-test-c30.pdf"] = "Sample concrete C30 test report",
            ["sample-warranty-mep.pdf"] = "Sample MEP warranty certificate",
        };
        foreach (var (fileName, title) in files)
        {
            var filePath = Path.GetFullPath(Path.Combine(storageDirectory, fileName));
            if (!filePath.StartsWith(rootPrefix, StringComparison.Ordinal) || File.Exists(filePath)) continue;
            File.WriteAllBytes(filePath, BuildPlaceholderPdf(title));
        }
    }

    private const string SampleOperationalProjectMarker = "[SAMPLE-OP]";

    private static void SeedOperationalProjects(AppDbContext db, ApplicationUser owner, ApplicationUser pm, DateTime now)
    {
        var existingCodes = db.OperationalProjects
            .Where(p => p.Code.StartsWith("PJ-SAMPLE-"))
            .Select(p => p.Code)
            .ToHashSet();
        var deletedProjectCodes = db.SeededRootDeletions
            .Where(item => item.ResourceType == EntityTypes.OperationalProject)
            .Select(item => item.ResourceKey)
            .ToHashSet();

        var customers = GetCoreCustomers(db);
        if (customers.All(customer => customer is null)) return;

        // One operational root per sample customer. Keep codes stable so
        // existing demo databases are not duplicated on upgrade.
        var samples = new (string Name, OperationalProjectStatus Status, int DaysAgo, int? DurationDays, string Note)[]
        {
            (
                "Nhà phố Nguyễn Văn An",
                OperationalProjectStatus.Planning,
                15,
                null,
                $"{SampleOperationalProjectMarker} Thiết kế concept nhà phố trước hợp đồng."
            ),
            (
                "Nhà phố Trần Thị Bảo",
                OperationalProjectStatus.Active,
                70,
                270,
                $"{SampleOperationalProjectMarker} Tư vấn sơ bộ và báo giá nhà phố."
            ),
            (
                "Nhà máy may An Phú – KCN Quế Võ",
                OperationalProjectStatus.Active,
                170,
                190,
                $"{SampleOperationalProjectMarker} Thiết kế, pháp lý, thi công và bàn giao nhà máy."
            ),
            (
                "Showroom Nội thất Thành Đạt – Quận 3",
                OperationalProjectStatus.Active,
                70,
                300,
                $"{SampleOperationalProjectMarker} Thiết kế và thi công showroom nội thất."
            ),
            (
                "Trụ sở Gia dụng Tân Phúc",
                OperationalProjectStatus.Completed,
                365,
                330,
                $"{SampleOperationalProjectMarker} Cải tạo văn phòng, đã hoàn thành và bàn giao."
            ),
        };

        var codeIndex = 1;
        foreach (var (name, status, daysAgo, durationDays, note) in samples)
        {
            var code = $"PJ-SAMPLE-{codeIndex:D3}";
            codeIndex++;
            if (existingCodes.Contains(code) || deletedProjectCodes.Contains(code)) continue;

            var customer = customers[codeIndex - 2];
            if (customer is null) continue;

            var startDate = now.AddDays(-daysAgo);
            var endDate = durationDays.HasValue ? startDate.AddDays(durationDays.Value) : (DateTime?)null;

            var project = new OperationalProject
            {
                Code = code,
                Name = name,
                Status = status,
                CustomerId = customer.Id,
                ProjectManagerUserId = pm.Id,
                StartDate = status != OperationalProjectStatus.Planning ? startDate : null,
                EndDate = endDate,
                Note = note,
                CreatedByUserId = owner.Id,
                UpdatedByUserId = owner.Id,
                CreatedAt = now.AddDays(-daysAgo - 5),
                UpdatedAt = now.AddDays(-1),
            };

            db.OperationalProjects.Add(project);
        }

        db.SaveChanges();
        FillSampleProjectSites(db);

        // Link some opportunities, quotes, and contracts to operational projects
        LinkOperationalProjectRelationships(db, owner);
    }

    /// <summary>
    /// Site details NICON keeps for every project (feedback row 27), so the demo shows them on the
    /// project, the contract form and the contract export. Also fills older demo databases, but only
    /// sample projects that still have none of the four values: anything a user entered stays.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, (string Address, ProjectConstructionKind Kind, string Sector, decimal AreaM2)>
        SampleProjectSites = new Dictionary<string, (string, ProjectConstructionKind, string, decimal)>
        {
            ["PJ-SAMPLE-001"] = ("Số 18 ngõ 45 Trần Duy Hưng, Cầu Giấy, Hà Nội", ProjectConstructionKind.NewBuild, "real-estate-housing", 120m),
            ["PJ-SAMPLE-002"] = ("Số 7 Lê Văn Sỹ, Phường 13, Quận 3, TP. Hồ Chí Minh", ProjectConstructionKind.Renovation, "real-estate-housing", 95m),
            ["PJ-SAMPLE-003"] = ("Lô C2, KCN Quế Võ, Bắc Ninh", ProjectConstructionKind.NewBuild, "textile-garment", 12500m),
            ["PJ-SAMPLE-004"] = ("252 Nguyễn Thị Minh Khai, Quận 3, TP. Hồ Chí Minh", ProjectConstructionKind.Renovation, "wood-furniture", 450m),
            ["PJ-SAMPLE-005"] = ("Số 9 Nguyễn Văn Linh, Hải Châu, Đà Nẵng", ProjectConstructionKind.Renovation, "consumer-goods", 800m),
            ["PJ-SAMPLE-RFQ"] = ("Lô CN5, KCN Quang Minh, Mê Linh, Hà Nội", ProjectConstructionKind.NewBuild, "metal-machining", 6800m),
        };

    internal static void FillSampleProjectSites(AppDbContext db)
    {
        var codes = SampleProjectSites.Keys.ToList();
        var projects = db.OperationalProjects
            .Where(project => codes.Contains(project.Code) && project.SiteAddress == null &&
                project.ConstructionKind == null && project.BusinessSectorCode == null && project.SiteAreaM2 == null)
            .ToList();
        if (projects.Count == 0) return;
        foreach (var project in projects)
        {
            var site = SampleProjectSites[project.Code];
            project.SiteAddress = site.Address;
            project.ConstructionKind = site.Kind;
            project.BusinessSectorCode = site.Sector;
            project.SiteAreaM2 = site.AreaM2;
        }
        db.SaveChanges();
    }

    private static void LinkOperationalProjectRelationships(AppDbContext db, ApplicationUser owner)
    {
        var operationalProjects = db.OperationalProjects
            .Where(p => p.Note != null && p.Note.StartsWith(SampleOperationalProjectMarker))
            .OrderBy(p => p.Id)
            .ToList();
        if (operationalProjects.Count == 0) return;

        // Build a lookup of operational project by customer for consistent linking
        var projectByCustomer = operationalProjects
            .GroupBy(p => p.CustomerId)
            .ToDictionary(g => g.Key, g => g.First());

        // Link opportunities to projects matching their customer
        var opportunities = GetCoreOpportunities(db)
            .ToList();
        foreach (var opp in opportunities)
        {
            if (!opp.OperationalProjectId.HasValue
                && projectByCustomer.TryGetValue(opp.CustomerId, out var project))
            {
                opp.OperationalProjectId = project.Id;
            }
        }

        // Link quotes to projects matching their customer (via opportunity)
        var quotes = db.Quotes
            .Include(q => q.Opportunity)
            .Where(q => q.Note != null && q.Note.StartsWith(SampleQuoteNoteMarker))
            .ToList();
        foreach (var quote in quotes)
        {
            var customerId = quote.Opportunity?.CustomerId;
            if (!quote.OperationalProjectId.HasValue && customerId.HasValue
                && projectByCustomer.TryGetValue(customerId.Value, out var project))
            {
                quote.OperationalProjectId = project.Id;
            }
        }

        // Link contracts to projects matching their customer
        // This ensures contract and its opportunity share the same operational project
        var contracts = db.Contracts
            .Where(c => c.Note != null && c.Note.StartsWith(SampleContractMarker))
            .ToList();
        foreach (var contract in contracts)
        {
            if (!contract.OperationalProjectId.HasValue
                && projectByCustomer.TryGetValue(contract.CustomerId, out var project))
            {
                contract.OperationalProjectId = project.Id;
            }
        }

        db.SaveChanges();
    }

    private static void RepairSampleRelationships(AppDbContext db, ApplicationUser owner)
    {
        var opportunities = GetCoreOpportunities(db)
            .OrderBy(opportunity => opportunity.Id)
            .ToList();
        // Only customer contracts carry a pursuit and a customer quote.
        var contracts = db.Contracts
            .Where(contract => contract.Note != null && contract.Note.StartsWith(SampleContractMarker)
                && contract.Direction == ContractDirection.Upstream)
            .OrderBy(contract => contract.Id)
            .ToList();
        var quotes = db.Quotes
            .Where(quote => quote.Note != null && quote.Note.StartsWith(SampleQuoteNoteMarker))
            .OrderByDescending(quote => quote.Status == QuoteStatus.CustomerApproved)
            .ThenBy(quote => quote.Id)
            .ToList();

        var opportunityIndexesByStatus = new Dictionary<ContractStatus, int>
        {
            [ContractStatus.Draft] = 0,
            [ContractStatus.Signed] = 1,
            [ContractStatus.InProgress] = 2,
            [ContractStatus.OnHold] = 3,
            [ContractStatus.Settled] = 4,
            [ContractStatus.Liquidated] = 4,
        };
        if (opportunities.Count > 0)
        {
            foreach (var contract in contracts)
            {
                var baseIndex = opportunityIndexesByStatus.GetValueOrDefault(contract.Status, 0);
                var opportunity = opportunities
                    .Skip(baseIndex)
                    .Concat(opportunities.Take(baseIndex))
                    .FirstOrDefault(item => item.CustomerId == contract.CustomerId);
                if (!contract.OpportunityId.HasValue && opportunity is not null)
                {
                    contract.OpportunityId = opportunity.Id;
                }
                if (!contract.QuoteId.HasValue && contract.OpportunityId.HasValue)
                {
                    contract.QuoteId = quotes.FirstOrDefault(item =>
                        item.OpportunityId == contract.OpportunityId.Value)?.Id;
                }
            }
        }

        foreach (var opportunity in opportunities.Where(item => item.Stage == OpportunityStage.Won))
        {
            opportunity.WonQuoteId ??= quotes.FirstOrDefault(quote =>
                quote.OpportunityId == opportunity.Id && quote.Status == QuoteStatus.CustomerApproved)?.Id;
        }

        var convertedLead = db.Leads
            .Where(lead => lead.Name == CoreLeadNames[0] && lead.Phone == "0900000201")
            .OrderBy(lead => lead.Id)
            .FirstOrDefault();
        var convertedOpportunity = opportunities.FirstOrDefault();
        if (convertedLead is not null && convertedLead.Status == LeadStatus.Converted
            && convertedOpportunity is not null)
        {
            convertedLead.ConvertedCustomerId ??= convertedOpportunity.CustomerId;
            convertedLead.ConvertedOpportunityId ??= convertedOpportunity.Id;
            convertedLead.ConvertedAt ??= convertedOpportunity.CreatedAt;
        }

        var projectManager = ResolveRoleUser(db, RbacRoleCodes.ProjectManager, owner);
        var designLead = ResolveRoleUser(db, RoleReference.Format(RbacRoleCodes.DepartmentHead, RoleGroupCodes.Design), ResolveRoleUser(db, RbacRoleCodes.Architect, owner));
        var sampleProjects = db.DesignProjects
            .Where(project => project.Note != null && project.Note.StartsWith(SampleDesignProjectMarker))
            .OrderBy(project => project.Id)
            .ToList();
        var reservedContractIds = db.DesignProjects
            .Where(project => (project.Note == null || !project.Note.StartsWith(SampleDesignProjectMarker))
                           && project.ContractId.HasValue)
            .Select(project => project.ContractId!.Value)
            .ToHashSet();
        var sampleContracts = GetSampleContracts(db)
            .Where(contract => !reservedContractIds.Contains(contract.Id))
            .ToList();
        var usedContractIds = sampleProjects
            .Where(project => project.ContractId.HasValue)
            .Select(project => project.ContractId!.Value)
            .ToHashSet();

        foreach (var project in sampleProjects)
        {
            if (!project.ContractId.HasValue && project.CurrentStage != DesignProjectStage.Concept)
            {
                var contract = sampleContracts.FirstOrDefault(item =>
                    item.CustomerId == project.CustomerId && !usedContractIds.Contains(item.Id));
                if (contract is not null)
                {
                    usedContractIds.Add(contract.Id);
                    project.ContractId = contract.Id;
                }
            }
            project.ProjectManagerUserId ??= projectManager.Id;
            project.DesignLeadUserId ??= designLead.Id;
        }

        db.SaveChanges();
    }
}
