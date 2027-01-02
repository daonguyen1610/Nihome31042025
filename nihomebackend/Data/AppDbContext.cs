using System.Data;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options), IDataProtectionKeyContext
{
    /// <summary>Data Protection key ring, so encrypted settings survive redeploys.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<LegalChecklistTemplate> LegalChecklistTemplates => Set<LegalChecklistTemplate>();
    public DbSet<ApplicationUser> Users => Set<ApplicationUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<RegistrationOtp> RegistrationOtps => Set<RegistrationOtp>();
    public DbSet<SiteSettings> SiteSettings => Set<SiteSettings>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<UserDocument> UserDocuments => Set<UserDocument>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<UploadSession> UploadSessions => Set<UploadSession>();
    public DbSet<SeededRootDeletion> SeededRootDeletions => Set<SeededRootDeletion>();
    public DbSet<HardDeleteOperation> HardDeleteOperations => Set<HardDeleteOperation>();
    public DbSet<HardDeleteItem> HardDeleteItems => Set<HardDeleteItem>();

    // RBAC
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RoleGroup> RoleGroups => Set<RoleGroup>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RoleGroupPermission> RoleGroupPermissions => Set<RoleGroupPermission>();

    // Content
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<NewsArticle> NewsArticles => Set<NewsArticle>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();
    public DbSet<ClientLogo> ClientLogos => Set<ClientLogo>();
    public DbSet<ProcessDocument> ProcessDocuments => Set<ProcessDocument>();
    public DbSet<SlideshowItem> SlideshowItems => Set<SlideshowItem>();
    public DbSet<AboutSectionContent> AboutSectionContents => Set<AboutSectionContent>();
    public DbSet<ActivityCategory> ActivityCategories => Set<ActivityCategory>();
    public DbSet<NewsCategory> NewsCategories => Set<NewsCategory>();
    public DbSet<ProjectCategory> ProjectCategories => Set<ProjectCategory>();

    // Recruitment
    public DbSet<JobPosition> JobPositions => Set<JobPosition>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<EmploymentType> EmploymentTypes => Set<EmploymentType>();
    public DbSet<RecruitmentDropdownOption> RecruitmentDropdownOptions => Set<RecruitmentDropdownOption>();

    // Contact
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    // Master data — generic category-driven lookup for CRM / Design / Permit modules.
    public DbSet<MasterDataOption> MasterDataOptions => Set<MasterDataOption>();

    // Workflow — reusable approval flow definitions (NIH-225 config, runtime later).
    public DbSet<WorkflowConfig> WorkflowConfigs => Set<WorkflowConfig>();

    // CRM — M1 chain (Lead → Customer → Opportunity → Quote/Bid → Contract)
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<CrmDueReminder> CrmDueReminders => Set<CrmDueReminder>();
    public DbSet<LeadActivity> LeadActivities => Set<LeadActivity>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<CustomerActivity> CustomerActivities => Set<CustomerActivity>();
    public DbSet<ContractCareActivity> ContractCareActivities => Set<ContractCareActivity>();
    public DbSet<ContractReminder> ContractReminders => Set<ContractReminder>();
    public DbSet<CustomerDocument> CustomerDocuments => Set<CustomerDocument>();
    public DbSet<VendorDocumentUpload> VendorDocumentUploads => Set<VendorDocumentUpload>();
    public DbSet<VendorApprovalEvent> VendorApprovalEvents => Set<VendorApprovalEvent>();
    public DbSet<Opportunity> Opportunities => Set<Opportunity>();
    public DbSet<OpportunityActivity> OpportunityActivities => Set<OpportunityActivity>();
    public DbSet<OpportunityAssessment> OpportunityAssessments => Set<OpportunityAssessment>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteItem> QuoteItems => Set<QuoteItem>();
    public DbSet<QuoteApprovalLog> QuoteApprovalLogs => Set<QuoteApprovalLog>();
    public DbSet<QuoteChainApprover> QuoteChainApprovers => Set<QuoteChainApprover>();
    public DbSet<ApprovalEmail> ApprovalEmails => Set<ApprovalEmail>();
    public DbSet<ApprovalEmailTemplate> ApprovalEmailTemplates => Set<ApprovalEmailTemplate>();
    public DbSet<QuoteVersionSnapshot> QuoteVersionSnapshots => Set<QuoteVersionSnapshot>();
    public DbSet<QuoteDocument> QuoteDocuments => Set<QuoteDocument>();
    public DbSet<MaterialRateCatalog> MaterialRateCatalogs => Set<MaterialRateCatalog>();
    public DbSet<MaterialRateRevision> MaterialRateRevisions => Set<MaterialRateRevision>();
    public DbSet<MaterialRateLine> MaterialRateLines => Set<MaterialRateLine>();
    public DbSet<BoqImportTemplate> BoqImportTemplates => Set<BoqImportTemplate>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<ContractPaymentMilestone> ContractPaymentMilestones => Set<ContractPaymentMilestone>();
    public DbSet<ContractPaymentMilestoneEvent> ContractPaymentMilestoneEvents => Set<ContractPaymentMilestoneEvent>();
    public DbSet<PaymentDemandDocument> PaymentDemandDocuments => Set<PaymentDemandDocument>();
    public DbSet<PaymentDemandTemplate> PaymentDemandTemplates => Set<PaymentDemandTemplate>();
    public DbSet<ContractAppendix> ContractAppendices => Set<ContractAppendix>();
    public DbSet<ContractAttachment> ContractAttachments => Set<ContractAttachment>();
    public DbSet<CapabilityDocument> CapabilityDocuments => Set<CapabilityDocument>();
    public DbSet<CapabilityDocumentVersion> CapabilityDocumentVersions => Set<CapabilityDocumentVersion>();
    public DbSet<Tender> Tenders => Set<Tender>();
    public DbSet<TenderChecklistItem> TenderChecklistItems => Set<TenderChecklistItem>();
    public DbSet<TenderSubmission> TenderSubmissions => Set<TenderSubmission>();
    public DbSet<TenderSubmissionItem> TenderSubmissionItems => Set<TenderSubmissionItem>();
    public DbSet<TenderChecklistEvidence> TenderChecklistEvidence => Set<TenderChecklistEvidence>();
    public DbSet<TenderMilestone> TenderMilestones => Set<TenderMilestone>();
    public DbSet<TenderInvitationDocument> TenderInvitationDocuments => Set<TenderInvitationDocument>();
    public DbSet<TenderEstimateRevision> TenderEstimateRevisions => Set<TenderEstimateRevision>();
    public DbSet<TenderEstimateLine> TenderEstimateLines => Set<TenderEstimateLine>();

    public DbSet<Survey> Surveys => Set<Survey>();
    public DbSet<SurveyMedia> SurveyMedia => Set<SurveyMedia>();
    public DbSet<SurveyParticipant> SurveyParticipants => Set<SurveyParticipant>();
    public DbSet<SurveyChecklistResult> SurveyChecklistResults => Set<SurveyChecklistResult>();
    public DbSet<SurveySiteCondition> SurveySiteConditions => Set<SurveySiteCondition>();

    // Internal project aggregate shared across operational modules (NIH-460).
    public DbSet<OperationalProject> OperationalProjects => Set<OperationalProject>();
    public DbSet<OperationalProjectMember> OperationalProjectMembers => Set<OperationalProjectMember>();
    public DbSet<OperationalProjectMemberRole> OperationalProjectMemberRoles => Set<OperationalProjectMemberRole>();
    public DbSet<DesignProjectMemberPermission> DesignProjectMemberPermissions => Set<DesignProjectMemberPermission>();
    public DbSet<OperationalProjectAssignment> OperationalProjectAssignments => Set<OperationalProjectAssignment>();
    public DbSet<OperationalProjectAssignmentAttachment> OperationalProjectAssignmentAttachments => Set<OperationalProjectAssignmentAttachment>();
    public DbSet<OperationalProjectAssignmentComment> OperationalProjectAssignmentComments => Set<OperationalProjectAssignmentComment>();
    public DbSet<OperationalProjectTeamHistory> OperationalProjectTeamHistory => Set<OperationalProjectTeamHistory>();
    public DbSet<OperationalProjectCodeChange> OperationalProjectCodeChanges => Set<OperationalProjectCodeChange>();
    public DbSet<DepartmentWorkPackage> DepartmentWorkPackages => Set<DepartmentWorkPackage>();
    public DbSet<DepartmentWorkTaskAttachment> DepartmentWorkTaskAttachments => Set<DepartmentWorkTaskAttachment>();
    public DbSet<DepartmentWorkPackageParticipantGroup> DepartmentWorkPackageParticipantGroups => Set<DepartmentWorkPackageParticipantGroup>();
    public DbSet<DepartmentWorkTask> DepartmentWorkTasks => Set<DepartmentWorkTask>();
    public DbSet<TaskPriorityChange> TaskPriorityChanges => Set<TaskPriorityChange>();
    public DbSet<ProjectScheduleOverrun> ProjectScheduleOverruns => Set<ProjectScheduleOverrun>();
    public DbSet<DailyWorkReport> DailyWorkReports => Set<DailyWorkReport>();
    public DbSet<ApprovalDelegation> ApprovalDelegations => Set<ApprovalDelegation>();
    public DbSet<ApprovalDelegationUse> ApprovalDelegationUses => Set<ApprovalDelegationUse>();
    public DbSet<DailyWorkReportItem> DailyWorkReportItems => Set<DailyWorkReportItem>();
    public DbSet<DepartmentWorkTaskCc> DepartmentWorkTaskCcUsers => Set<DepartmentWorkTaskCc>();
    public DbSet<WorkTaskOverdueReminder> WorkTaskOverdueReminders => Set<WorkTaskOverdueReminder>();
    public DbSet<DepartmentWorkTaskDependency> DepartmentWorkTaskDependencies => Set<DepartmentWorkTaskDependency>();
    public DbSet<DepartmentWorkPackageHistory> DepartmentWorkPackageHistory => Set<DepartmentWorkPackageHistory>();
    public DbSet<ProcurementInputPriceOffer> ProcurementInputPriceOffers => Set<ProcurementInputPriceOffer>();
    public DbSet<ProcurementInputPriceLine> ProcurementInputPriceLines => Set<ProcurementInputPriceLine>();
    public DbSet<DepartmentFinanceReview> DepartmentFinanceReviews => Set<DepartmentFinanceReview>();
    public DbSet<KpiSettings> KpiSettings => Set<KpiSettings>();
    public DbSet<KpiPosition> KpiPositions => Set<KpiPosition>();
    public DbSet<KpiPositionRole> KpiPositionRoles => Set<KpiPositionRole>();
    public DbSet<KpiManagerCriterion> KpiManagerCriteria => Set<KpiManagerCriterion>();
    public DbSet<KpiManagerReview> KpiManagerReviews => Set<KpiManagerReview>();
    public DbSet<KpiDefinition> KpiDefinitions => Set<KpiDefinition>();
    public DbSet<KpiPeriod> KpiPeriods => Set<KpiPeriod>();
    public DbSet<KpiExclusion> KpiExclusions => Set<KpiExclusion>();
    public DbSet<KpiComplaint> KpiComplaints => Set<KpiComplaint>();
    public DbSet<KpiScoreSnapshot> KpiScoreSnapshots => Set<KpiScoreSnapshot>();
    public DbSet<DesignSchedulePhase> DesignSchedulePhases => Set<DesignSchedulePhase>();
    public DbSet<DesignScheduleTask> DesignScheduleTasks => Set<DesignScheduleTask>();
    public DbSet<DesignScheduleTaskCcMember> DesignScheduleTaskCcMembers => Set<DesignScheduleTaskCcMember>();
    public DbSet<DesignScheduleTaskDependency> DesignScheduleTaskDependencies => Set<DesignScheduleTaskDependency>();
    public DbSet<DesignScheduleHistory> DesignScheduleHistory => Set<DesignScheduleHistory>();
    public DbSet<ProjectScheduleRevision> ProjectScheduleRevisions => Set<ProjectScheduleRevision>();
    public DbSet<ProjectScheduleItem> ProjectScheduleItems => Set<ProjectScheduleItem>();
    public DbSet<ProjectScheduleProgressSnapshot> ProjectScheduleProgressSnapshots => Set<ProjectScheduleProgressSnapshot>();
    public DbSet<ProjectScheduleNode> ProjectScheduleNodes => Set<ProjectScheduleNode>();
    public DbSet<DesignReview> DesignReviews => Set<DesignReview>();
    public DbSet<DesignReviewRecipient> DesignReviewRecipients => Set<DesignReviewRecipient>();
    public DbSet<DesignReviewComment> DesignReviewComments => Set<DesignReviewComment>();
    public DbSet<DesignReviewDocument> DesignReviewDocuments => Set<DesignReviewDocument>();
    public DbSet<ProjectDocument> ProjectDocuments => Set<ProjectDocument>();
    public DbSet<ProjectDriveFolder> ProjectDriveFolders => Set<ProjectDriveFolder>();
    public DbSet<GoogleDriveCredential> GoogleDriveCredentials => Set<GoogleDriveCredential>();
    public DbSet<ProjectDriveAccessGrant> ProjectDriveAccessGrants => Set<ProjectDriveAccessGrant>();

    // Procurement
    public DbSet<Rfq> Rfqs => Set<Rfq>();
    public DbSet<VariationOrder> VariationOrders => Set<VariationOrder>();
    public DbSet<ScheduleExtensionRequest> ScheduleExtensionRequests => Set<ScheduleExtensionRequest>();
    public DbSet<ProjectComplaint> ProjectComplaints => Set<ProjectComplaint>();
    public DbSet<ProjectClosureGate> ProjectClosureGates => Set<ProjectClosureGate>();
    public DbSet<ProjectMeetingMinute> ProjectMeetingMinutes => Set<ProjectMeetingMinute>();
    public DbSet<ProjectMeetingConclusion> ProjectMeetingConclusions => Set<ProjectMeetingConclusion>();
    public DbSet<ProjectMeetingMinuteHistory> ProjectMeetingMinuteHistory => Set<ProjectMeetingMinuteHistory>();
    public DbSet<ProjectWeeklySummarySend> ProjectWeeklySummarySends => Set<ProjectWeeklySummarySend>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<EquipmentTransfer> EquipmentTransfers => Set<EquipmentTransfer>();
    public DbSet<EquipmentServiceRequest> EquipmentServiceRequests => Set<EquipmentServiceRequest>();
    public DbSet<EquipmentServiceLog> EquipmentServiceLogs => Set<EquipmentServiceLog>();
    public DbSet<EquipmentAttachment> EquipmentAttachments => Set<EquipmentAttachment>();
    public DbSet<EquipmentReminder> EquipmentReminders => Set<EquipmentReminder>();
    public DbSet<ProjectComplaintFile> ProjectComplaintFiles => Set<ProjectComplaintFile>();
    public DbSet<ProjectComplaintEvent> ProjectComplaintEvents => Set<ProjectComplaintEvent>();
    public DbSet<ProjectComplaintImprovement> ProjectComplaintImprovements => Set<ProjectComplaintImprovement>();
    public DbSet<VariationOrderLine> VariationOrderLines => Set<VariationOrderLine>();
    public DbSet<Rfi> Rfis => Set<Rfi>();
    public DbSet<RfiEntry> RfiEntries => Set<RfiEntry>();
    public DbSet<SiteSubmittal> SiteSubmittals => Set<SiteSubmittal>();
    public DbSet<SiteSubmittalSubmission> SiteSubmittalSubmissions => Set<SiteSubmittalSubmission>();
    public DbSet<SiteSubmittalRecipient> SiteSubmittalRecipients => Set<SiteSubmittalRecipient>();
    public DbSet<MaterialSample> MaterialSamples => Set<MaterialSample>();
    public DbSet<MaterialSampleLine> MaterialSampleLines => Set<MaterialSampleLine>();
    public DbSet<MaterialSampleBoqLine> MaterialSampleBoqLines => Set<MaterialSampleBoqLine>();
    public DbSet<MaterialSampleRound> MaterialSampleRounds => Set<MaterialSampleRound>();
    public DbSet<MaterialSampleRoundLine> MaterialSampleRoundLines => Set<MaterialSampleRoundLine>();
    public DbSet<MaterialSampleFile> MaterialSampleFiles => Set<MaterialSampleFile>();
    public DbSet<RfqBid> RfqBids => Set<RfqBid>();
    public DbSet<RfqInvitation> RfqInvitations => Set<RfqInvitation>();
    public DbSet<RfqDocument> RfqDocuments => Set<RfqDocument>();
    public DbSet<RfqAward> RfqAwards => Set<RfqAward>();
    public DbSet<RfqAwardLine> RfqAwardLines => Set<RfqAwardLine>();
    public DbSet<RfqAwardMaterialRequestAllocation> RfqAwardMaterialRequestAllocations => Set<RfqAwardMaterialRequestAllocation>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<ProjectBoqRevision> ProjectBoqRevisions => Set<ProjectBoqRevision>();
    public DbSet<ProjectBoqLine> ProjectBoqLines => Set<ProjectBoqLine>();
    public DbSet<ProjectBoqForecast> ProjectBoqForecasts => Set<ProjectBoqForecast>();
    public DbSet<ProjectBoqSheet> ProjectBoqSheets => Set<ProjectBoqSheet>();
    public DbSet<MaterialRequest> MaterialRequests => Set<MaterialRequest>();
    public DbSet<MaterialRequestLine> MaterialRequestLines => Set<MaterialRequestLine>();
    public DbSet<ContractLine> ContractLines => Set<ContractLine>();
    public DbSet<WarehouseReceipt> WarehouseReceipts => Set<WarehouseReceipt>();
    public DbSet<WarehouseReceiptLine> WarehouseReceiptLines => Set<WarehouseReceiptLine>();
    public DbSet<WarehouseIssue> WarehouseIssues => Set<WarehouseIssue>();
    public DbSet<WarehouseIssueLine> WarehouseIssueLines => Set<WarehouseIssueLine>();
    public DbSet<MaterialAlert> MaterialAlerts => Set<MaterialAlert>();
    public DbSet<MaterialAlertEvent> MaterialAlertEvents => Set<MaterialAlertEvent>();
    public DbSet<VendorRating> VendorRatings => Set<VendorRating>();

    // Finance
    public DbSet<ContractReceipt> ContractReceipts => Set<ContractReceipt>();
    public DbSet<ProjectCashOpening> ProjectCashOpenings => Set<ProjectCashOpening>();
    public DbSet<PaymentRequest> PaymentRequests => Set<PaymentRequest>();
    public DbSet<PaymentRequestAttachment> PaymentRequestAttachments => Set<PaymentRequestAttachment>();
    public DbSet<PaymentRequestEvent> PaymentRequestEvents => Set<PaymentRequestEvent>();
    public DbSet<PaymentBatch> PaymentBatches => Set<PaymentBatch>();
    public DbSet<PaymentBatchItem> PaymentBatchItems => Set<PaymentBatchItem>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<AccountingCorrection> AccountingCorrections => Set<AccountingCorrection>();
    public DbSet<LoanContract> LoanContracts => Set<LoanContract>();
    public DbSet<LoanDrawdown> LoanDrawdowns => Set<LoanDrawdown>();
    public DbSet<LoanScheduleLine> LoanScheduleLines => Set<LoanScheduleLine>();
    public DbSet<LoanRepayment> LoanRepayments => Set<LoanRepayment>();
    public DbSet<LoanFile> LoanFiles => Set<LoanFile>();
    public DbSet<LoanHistory> LoanHistories => Set<LoanHistory>();

    public DbSet<DesignProject> DesignProjects => Set<DesignProject>();

    public DbSet<PermitChecklistItem> PermitChecklistItems => Set<PermitChecklistItem>();
    public DbSet<PermitExemption> PermitExemptions => Set<PermitExemption>();
    public DbSet<HrRequest> HrRequests => Set<HrRequest>();
    public DbSet<HrRequestEvent> HrRequestEvents => Set<HrRequestEvent>();
    public DbSet<PermitChecklistHistory> PermitChecklistHistory => Set<PermitChecklistHistory>();
    public DbSet<ContractLegalActivation> ContractLegalActivations => Set<ContractLegalActivation>();

    public DbSet<ConceptOption> ConceptOptions => Set<ConceptOption>();
    public DbSet<ConceptRevision> ConceptRevisions => Set<ConceptRevision>();
    public DbSet<ConceptArtifact> ConceptArtifacts => Set<ConceptArtifact>();
    public DbSet<ConceptChecklistWaiver> ConceptChecklistWaivers => Set<ConceptChecklistWaiver>();
    public DbSet<ConceptFeedback> ConceptFeedback => Set<ConceptFeedback>();

    public DbSet<BasicDesignDoc> BasicDesignDocs => Set<BasicDesignDoc>();

    public DbSet<ShopDrawing> ShopDrawings => Set<ShopDrawing>();

    public DbSet<DrawingRevision> DrawingRevisions => Set<DrawingRevision>();

    public DbSet<IfcRelease> IfcReleases => Set<IfcRelease>();
    public DbSet<IfcReleaseItem> IfcReleaseItems => Set<IfcReleaseItem>();
    public DbSet<IfcReleaseRecipient> IfcReleaseRecipients => Set<IfcReleaseRecipient>();
    public DbSet<IfcReleaseDecision> IfcReleaseDecisions => Set<IfcReleaseDecision>();

    public DbSet<CmScheduleBaseline> CmScheduleBaselines => Set<CmScheduleBaseline>();
    public DbSet<CmProgressSnapshot> CmProgressSnapshots => Set<CmProgressSnapshot>();
    public DbSet<RollingPlan> RollingPlans => Set<RollingPlan>();
    public DbSet<RollingPlanLine> RollingPlanLines => Set<RollingPlanLine>();
    public DbSet<RollingPlanLineChange> RollingPlanLineChanges => Set<RollingPlanLineChange>();
    public DbSet<ConstructionTask> ConstructionTasks => Set<ConstructionTask>();
    public DbSet<ConstructionTaskDrawing> ConstructionTaskDrawings => Set<ConstructionTaskDrawing>();
    public DbSet<ConstructionTaskDependency> ConstructionTaskDependencies => Set<ConstructionTaskDependency>();
    public DbSet<AcceptanceRecord> AcceptanceRecords => Set<AcceptanceRecord>();

    public DbSet<SiteDiaryPhoto> SiteDiaryPhotos => Set<SiteDiaryPhoto>();
    public DbSet<SiteDiary> SiteDiaries => Set<SiteDiary>();

    public DbSet<PunchItem> PunchItems => Set<PunchItem>();
    public DbSet<PunchEvidence> PunchEvidence => Set<PunchEvidence>();
    public DbSet<PunchPin> PunchPins => Set<PunchPin>();

    public DbSet<HseViolation> HseViolations => Set<HseViolation>();
    public DbSet<HseFine> HseFines => Set<HseFine>();
    public DbSet<HseFineEvent> HseFineEvents => Set<HseFineEvent>();
    public DbSet<HseViolationEvent> HseViolationEvents => Set<HseViolationEvent>();
    public DbSet<HseViolationEvidence> HseViolationEvidences => Set<HseViolationEvidence>();
    public DbSet<HseIncidentDeclaration> HseIncidentDeclarations => Set<HseIncidentDeclaration>();
    public DbSet<ConstructionPreparationChange> ConstructionPreparationChanges =>
        Set<ConstructionPreparationChange>();
    public DbSet<ConstructionPreparation> ConstructionPreparations => Set<ConstructionPreparation>();
    public DbSet<ConstructionResourceRequestLine> ConstructionResourceRequestLines => Set<ConstructionResourceRequestLine>();
    public DbSet<ConstructionResourceRequest> ConstructionResourceRequests => Set<ConstructionResourceRequest>();
    public DbSet<QaQcTemplate> QaQcTemplates => Set<QaQcTemplate>();
    public DbSet<ProjectRequiredQaQcTemplate> ProjectRequiredQaQcTemplates => Set<ProjectRequiredQaQcTemplate>();
    public DbSet<QaQcDossier> QaQcDossiers => Set<QaQcDossier>();
    public DbSet<QaQcDossierEvidence> QaQcDossierEvidence => Set<QaQcDossierEvidence>();
    public DbSet<QaQcDossierReview> QaQcDossierReviews => Set<QaQcDossierReview>();
    public DbSet<ConstructionQuantityPlan> ConstructionQuantityPlans => Set<ConstructionQuantityPlan>();
    public DbSet<ConstructionQuantityPlanLine> ConstructionQuantityPlanLines => Set<ConstructionQuantityPlanLine>();
    public DbSet<ConstructionQsBatch> ConstructionQsBatches => Set<ConstructionQsBatch>();
    public DbSet<ConstructionQsBatchLine> ConstructionQsBatchLines => Set<ConstructionQsBatchLine>();
    public DbSet<ConstructionQsBatchEvidence> ConstructionQsBatchEvidence => Set<ConstructionQsBatchEvidence>();

    public DbSet<AsBuiltDocument> AsBuiltDocuments => Set<AsBuiltDocument>();
    public DbSet<AsBuiltDocumentCategory> AsBuiltDocumentCategories => Set<AsBuiltDocumentCategory>();
    public DbSet<HandoverRecord> HandoverRecords => Set<HandoverRecord>();
    public DbSet<HandoverStatusHistory> HandoverStatusHistory => Set<HandoverStatusHistory>();

    // Internationalization (i18n)
    public DbSet<Translation> Translations => Set<Translation>();
    public DbSet<EntityTranslation> EntityTranslations => Set<EntityTranslation>();

    /// <summary>007-finance FR-075 to FR-078. Nothing is deleted, so no relation cascades.</summary>
    private static void ConfigureLoans(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LoanContract>(b =>
        {
            b.ToTable("loan_contracts");
            b.Property(item => item.Number).HasMaxLength(100).IsRequired();
            b.Property(item => item.NormalizedNumber).HasMaxLength(100).IsRequired();
            b.Property(item => item.Lender).HasMaxLength(200).IsRequired();
            b.Property(item => item.NormalizedLender).HasMaxLength(200).IsRequired();
            b.Property(item => item.Method).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.Amount).HasPrecision(18, 2);
            b.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            b.Property(item => item.Purpose).HasMaxLength(500).IsRequired();
            b.Property(item => item.InterestTerms).HasMaxLength(1000);
            b.Property(item => item.Collateral).HasMaxLength(1000);
            b.Property(item => item.Note).HasMaxLength(2000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.CancelReason).HasMaxLength(500);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasIndex(item => new { item.NormalizedLender, item.NormalizedNumber })
                .IsUnique()
                .HasFilter("[Status] <> 'Cancelled'");
            b.HasMany(item => item.Drawdowns).WithOne()
                .HasForeignKey(item => item.LoanContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(item => item.Files).WithOne()
                .HasForeignKey(item => item.LoanContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(item => item.History).WithOne()
                .HasForeignKey(item => item.LoanContractId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LoanDrawdown>(b =>
        {
            b.ToTable("loan_drawdowns");
            b.Property(item => item.Number).HasMaxLength(100).IsRequired();
            b.Property(item => item.NormalizedNumber).HasMaxLength(100).IsRequired();
            b.Property(item => item.Amount).HasPrecision(18, 2);
            b.Property(item => item.RateText).HasMaxLength(200);
            b.Property(item => item.OpeningPrincipalPaid).HasPrecision(18, 2);
            b.Property(item => item.OpeningNote).HasMaxLength(500);
            b.Property(item => item.CancelReason).HasMaxLength(500);
            b.HasIndex(item => new { item.LoanContractId, item.NormalizedNumber })
                .IsUnique()
                .HasFilter("[CancelledAt] IS NULL");
            // A replaced schedule line is removed; the loan history keeps the old lines.
            b.HasMany(item => item.Schedule).WithOne()
                .HasForeignKey(item => item.LoanDrawdownId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(item => item.Repayments).WithOne()
                .HasForeignKey(item => item.LoanDrawdownId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LoanScheduleLine>(b =>
        {
            b.ToTable("loan_schedule_lines");
            b.Property(item => item.Principal).HasPrecision(18, 2);
            b.Property(item => item.Interest).HasPrecision(18, 2);
            b.HasIndex(item => new { item.LoanDrawdownId, item.DueOn });
        });
        modelBuilder.Entity<LoanRepayment>(b =>
        {
            b.ToTable("loan_repayments");
            b.Property(item => item.Principal).HasPrecision(18, 2);
            b.Property(item => item.Interest).HasPrecision(18, 2);
            b.Property(item => item.BankReference).HasMaxLength(100).IsRequired();
            b.Property(item => item.ReversalReason).HasMaxLength(500);
        });
        modelBuilder.Entity<LoanFile>(b =>
        {
            b.ToTable("loan_files");
            b.Property(item => item.FileName).HasMaxLength(255).IsRequired();
            b.Property(item => item.Path).HasMaxLength(500).IsRequired();
            b.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
            b.Property(item => item.RemoveReason).HasMaxLength(500);
            b.HasOne<LoanDrawdown>().WithMany()
                .HasForeignKey(item => item.LoanDrawdownId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LoanHistory>(b =>
        {
            b.ToTable("loan_histories");
            b.Property(item => item.Action).HasMaxLength(40).IsRequired();
            b.Property(item => item.Reason).HasMaxLength(500);
            b.HasIndex(item => new { item.LoanContractId, item.At });
        });
        // Every person column is a user key, so deleting a user reports the loan records it would orphan.
        foreach (var (entity, column) in new[]
                 {
                     (typeof(LoanContract), nameof(LoanContract.CreatedByUserId)),
                     (typeof(LoanContract), nameof(LoanContract.UpdatedByUserId)),
                     (typeof(LoanContract), nameof(LoanContract.FollowerUserId)),
                     (typeof(LoanDrawdown), nameof(LoanDrawdown.CreatedByUserId)),
                     (typeof(LoanScheduleLine), nameof(LoanScheduleLine.CreatedByUserId)),
                     (typeof(LoanRepayment), nameof(LoanRepayment.CreatedByUserId)),
                     (typeof(LoanRepayment), nameof(LoanRepayment.ReversedByUserId)),
                     (typeof(LoanFile), nameof(LoanFile.CreatedByUserId)),
                     (typeof(LoanFile), nameof(LoanFile.RemovedByUserId)),
                     (typeof(LoanHistory), nameof(LoanHistory.ActorUserId)),
                 })
        {
            modelBuilder.Entity(entity).HasOne(typeof(ApplicationUser)).WithMany()
                .HasForeignKey(column).OnDelete(DeleteBehavior.NoAction);
        }
    }

    private static void ConfigureArchive<T>(ModelBuilder modelBuilder) where T : class, IArchivableRecord
    {
        var entity = modelBuilder.Entity<T>();
        entity.Property(x => x.ArchivedAt).IsConcurrencyToken();
        entity.Property(x => x.ArchiveReason).HasMaxLength(500);
        entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ArchivedByUserId);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>().ToTable("users");
        modelBuilder.Entity<ApplicationUser>().HasKey(u => u.Id);
        modelBuilder.Entity<ApplicationUser>().HasIndex(u => u.PhoneNumber).IsUnique();
        modelBuilder.Entity<ApplicationUser>()
            .Property(u => u.Email)
            .HasMaxLength(150)
            .IsRequired();
        modelBuilder.Entity<ApplicationUser>()
            .HasIndex(u => u.Email)
            .IsUnique()
            .HasDatabaseName("IX_users_Email_Unique");
        modelBuilder.Entity<ApplicationUser>()
            .Property(u => u.Role)
            .HasConversion<string>()
            .HasMaxLength(50);
        modelBuilder.Entity<ApplicationUser>()
            .HasOne(u => u.RoleEntity)
            .WithMany()
            .HasForeignKey(u => u.RoleEntityId)
            .OnDelete(DeleteBehavior.SetNull);
        modelBuilder.Entity<ApplicationUser>()
            .HasOne(u => u.Department)
            .WithMany()
            .HasForeignKey(u => u.DepartmentRoleGroupId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Role>().ToTable("roles");
        modelBuilder.Entity<Role>().HasKey(r => r.Id);
        modelBuilder.Entity<Role>().HasIndex(r => r.Code).IsUnique();
        modelBuilder.Entity<Role>().Property(r => r.Code).HasMaxLength(Role.MaxCodeLength).IsRequired();
        modelBuilder.Entity<Role>().Property(r => r.Name).HasMaxLength(100).IsRequired();
        modelBuilder.Entity<Role>().Property(r => r.LabelKey).HasMaxLength(150);
        modelBuilder.Entity<Role>().Property(r => r.DescriptionKey).HasMaxLength(150);
        modelBuilder.Entity<Role>()
            .HasOne(r => r.RoleGroup)
            .WithMany(g => g.Roles)
            .HasForeignKey(r => r.RoleGroupId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<RoleGroup>().ToTable("role_groups");
        modelBuilder.Entity<RoleGroup>().HasKey(g => g.Id);
        modelBuilder.Entity<RoleGroup>().HasIndex(g => g.Code).IsUnique();
        modelBuilder.Entity<RoleGroup>().Property(g => g.Code).HasMaxLength(50).IsRequired();
        modelBuilder.Entity<RoleGroup>().Property(g => g.LabelKey).HasMaxLength(150).IsRequired();

        modelBuilder.Entity<Permission>().ToTable("permissions");
        modelBuilder.Entity<Permission>().HasKey(p => p.Id);
        modelBuilder.Entity<Permission>().Property(p => p.Module).HasMaxLength(60).IsRequired();
        modelBuilder.Entity<Permission>().Property(p => p.Action).HasMaxLength(60).IsRequired();
        modelBuilder.Entity<Permission>().Property(p => p.DescriptionKey).HasMaxLength(150);
        modelBuilder.Entity<Permission>().Ignore(p => p.Code);
        modelBuilder.Entity<Permission>().HasIndex(p => new { p.Module, p.Action }).IsUnique();

        modelBuilder.Entity<RolePermission>().ToTable("role_permissions");
        modelBuilder.Entity<RolePermission>().HasKey(rp => rp.Id);
        // HasFilter(null): SQL Server treats NULLs as equal here, so an ordinary role keeps one row per
        // permission while a department-scoped role keeps one row per permission and department.
        modelBuilder.Entity<RolePermission>().HasIndex(rp => new { rp.RoleId, rp.PermissionId, rp.RoleGroupId })
            .IsUnique().HasFilter(null);
        modelBuilder.Entity<RolePermission>()
            .HasOne(rp => rp.RoleGroup)
            .WithMany()
            .HasForeignKey(rp => rp.RoleGroupId)
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<RolePermission>()
            .HasOne(rp => rp.Role)
            .WithMany(r => r.RolePermissions)
            .HasForeignKey(rp => rp.RoleId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<RolePermission>()
            .HasOne(rp => rp.Permission)
            .WithMany(p => p.RolePermissions)
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RoleGroupPermission>().ToTable("role_group_permissions");
        modelBuilder.Entity<RoleGroupPermission>().HasKey(gp => gp.Id);
        modelBuilder.Entity<RoleGroupPermission>()
            .HasIndex(gp => new { gp.RoleGroupId, gp.PermissionId })
            .IsUnique();
        modelBuilder.Entity<RoleGroupPermission>()
            .HasOne(gp => gp.RoleGroup)
            .WithMany(g => g.BaselinePermissions)
            .HasForeignKey(gp => gp.RoleGroupId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<RoleGroupPermission>()
            .HasOne(gp => gp.Permission)
            .WithMany(p => p.RoleGroupPermissions)
            .HasForeignKey(gp => gp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RefreshToken>().ToTable("refresh_tokens");
        modelBuilder.Entity<RefreshToken>().HasKey(rt => rt.Id);
        modelBuilder.Entity<RefreshToken>().HasIndex(rt => rt.Token).IsUnique();
        modelBuilder.Entity<RefreshToken>()
            .HasOne(rt => rt.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RegistrationOtp>().ToTable("registration_otp");
        modelBuilder.Entity<RegistrationOtp>().HasKey(otp => otp.Id);
        modelBuilder.Entity<RegistrationOtp>().HasIndex(otp => otp.PhoneNumber);

        modelBuilder.Entity<UploadSession>(session =>
        {
            session.ToTable("upload_sessions");
            session.HasKey(item => item.Id);
            session.Property(item => item.TargetPath).HasMaxLength(UploadSession.TargetPathMaxLength);
            session.Property(item => item.FileName).HasMaxLength(255);
            session.Property(item => item.ResultContentType).HasMaxLength(200);
            session.Property(item => item.ResultBody).HasMaxLength(UploadSession.ResultBodyMaxLength);
            session.HasIndex(item => item.ExpiresAt);
            session.HasIndex(item => item.UserId);
        });
        modelBuilder.Entity<IdempotencyRecord>().ToTable("idempotency_records");
        modelBuilder.Entity<IdempotencyRecord>().HasKey(r => r.Id);
        modelBuilder.Entity<IdempotencyRecord>()
            .HasIndex(r => new { r.Scope, r.Key })
            .IsUnique()
            .HasDatabaseName("IX_idempotency_records_Scope_Key");
        modelBuilder.Entity<IdempotencyRecord>().HasIndex(r => r.ExpiresAt);
        modelBuilder.Entity<IdempotencyRecord>().Property(r => r.ResponseJson).HasColumnType("nvarchar(max)");
        modelBuilder.Entity<IdempotencyRecord>().Property(r => r.ResponseHeadersJson).HasColumnType("nvarchar(max)");

        modelBuilder.Entity<HardDeleteOperation>(operation =>
        {
            operation.ToTable("hard_delete_operations");
            operation.HasKey(item => item.Id);
            operation.Property(item => item.ResourceType).HasMaxLength(100).IsRequired();
            operation.Property(item => item.ResourceId).HasMaxLength(100).IsRequired();
            operation.Property(item => item.ResourceLabel).HasMaxLength(300).IsRequired();
            operation.Property(item => item.PlanToken).HasMaxLength(200).IsRequired();
            operation.Property(item => item.Confirmation).HasMaxLength(200).IsRequired();
            operation.Property(item => item.RequestedBy).HasMaxLength(150).IsRequired();
            operation.Property(item => item.Status).HasConversion<string>().HasMaxLength(30);
            operation.Property(item => item.LastErrorCode).HasMaxLength(100);
            operation.Property(item => item.LastErrorMessage).HasMaxLength(1000);
            operation.Property(item => item.RowVersion).IsRowVersion();
            operation.HasIndex(item => new { item.ResourceType, item.ResourceId })
                .IsUnique()
                .HasFilter("[Status] IN ('Preparing', 'Ready', 'Processing', 'Failed', 'ManualActionRequired')")
                .HasDatabaseName("IX_hard_delete_operations_ActiveResource");
            operation.HasIndex(item => new { item.Status, item.NextAttemptAt });
        });

        modelBuilder.Entity<HardDeleteItem>(item =>
        {
            item.ToTable("hard_delete_items");
            item.HasKey(value => value.Id);
            item.Property(value => value.Kind).HasConversion<string>().HasMaxLength(30);
            item.Property(value => value.Status).HasConversion<string>().HasMaxLength(30);
            item.Property(value => value.ActionIdentifier).HasMaxLength(1000).IsRequired();
            item.Property(value => value.ExpectedParentId).HasMaxLength(200);
            item.Property(value => value.ExpectedAppPropertiesJson).HasMaxLength(4000);
            item.Property(value => value.QuarantinePath).HasMaxLength(1000);
            item.Property(value => value.LastErrorCode).HasMaxLength(100);
            item.Property(value => value.LastErrorMessage).HasMaxLength(1000);
            item.HasIndex(value => new { value.OperationId, value.Sequence }).IsUnique();
            item.HasOne(value => value.Operation)
                .WithMany(operation => operation.Items)
                .HasForeignKey(value => value.OperationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SiteSettings>().ToTable("site_settings");
        modelBuilder.Entity<SiteSettings>().HasKey(settings => settings.Id);
        modelBuilder.Entity<SiteSettings>().Property(x => x.CompanyEmailDomain)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCompanyEmailDomain);
        modelBuilder.Entity<SiteSettings>().Property(s => s.MapEmbedUrl).HasMaxLength(1000);
        modelBuilder.Entity<SiteSettings>().Property(x => x.CmScheduleDelayThresholdPercent).HasPrecision(9, 4).HasDefaultValue(5m);
        modelBuilder.Entity<SiteSettings>().Property(x => x.DisplayTimeZoneId)
            .HasMaxLength(80).HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultTimeZoneId);
        modelBuilder.Entity<SiteSettings>().Property(x => x.CurrencyCode)
            .HasMaxLength(3).HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCurrencyCode);
        modelBuilder.Entity<SiteSettings>().Property(x => x.UsdVndRate)
            .HasPrecision(18, 4).HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultUsdVndRate);
        modelBuilder.Entity<SiteSettings>().Property(s => s.ContractMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultContractMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.DesignMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultDesignMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.TenderMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultTenderMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.CapabilityMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCapabilityMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.QuoteMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultQuoteMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.RfqMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultRfqMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.CustomerMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCustomerMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.WorkTaskMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultWorkTaskMaxFileSizeMb);
        modelBuilder.Entity<SiteSettings>().Property(s => s.ProjectDocumentMaxFileSizeMb)
            .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultProjectDocumentMaxFileSizeMb);

        modelBuilder.Entity<Notification>().ToTable("notifications");
        modelBuilder.Entity<Notification>().HasKey(n => n.Id);
        // Kept in sync with NotificationTemplate.Module so template-driven
        // notifications can persist the template's module verbatim.
        modelBuilder.Entity<Notification>().Property(n => n.Module).HasMaxLength(80);
        modelBuilder.Entity<Notification>().Property(n => n.TemplateCode).HasMaxLength(80);
        modelBuilder.Entity<Notification>().Property(n => n.RefEntityType).HasMaxLength(80);
        modelBuilder.Entity<Notification>().Property(n => n.Title).HasMaxLength(200);
        modelBuilder.Entity<Notification>().Property(n => n.Body).HasMaxLength(1000);
        modelBuilder.Entity<Notification>().Property(n => n.LinkUrl).HasMaxLength(500);
        modelBuilder.Entity<Notification>().HasIndex(n => new { n.UserId, n.CreatedAt, n.Id });
        modelBuilder.Entity<Notification>().HasIndex(n => new { n.UserId, n.IsRead });
        modelBuilder.Entity<Notification>()
            .HasOne(n => n.User)
            .WithMany(u => u.Notifications)
            .HasForeignKey(n => n.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<NotificationTemplate>().ToTable("notification_templates");
        modelBuilder.Entity<NotificationTemplate>().HasKey(t => t.Id);
        modelBuilder.Entity<NotificationTemplate>().HasIndex(t => t.Code).IsUnique();
        modelBuilder.Entity<NotificationTemplate>().HasIndex(t => t.Module);

        modelBuilder.Entity<AuditLog>().ToTable("audit_logs");
        modelBuilder.Entity<AuditLog>().HasKey(a => a.Id);
        modelBuilder.Entity<AuditLog>().Property(a => a.AuditId).HasMaxLength(40).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.Action).HasMaxLength(100).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.ResourceType).HasMaxLength(80).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.ResourceId).HasMaxLength(100);
        modelBuilder.Entity<AuditLog>().Property(a => a.Message).HasMaxLength(500).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.ActorType).HasMaxLength(20).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.ActorPhone).HasMaxLength(30);
        modelBuilder.Entity<AuditLog>().Property(a => a.ActorRole).HasMaxLength(Role.MaxCodeLength);
        modelBuilder.Entity<AuditLog>().Property(a => a.SourceSystem).HasMaxLength(40).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.TargetSystem).HasMaxLength(40);
        modelBuilder.Entity<AuditLog>().Property(a => a.Channel).HasMaxLength(20).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.IpAddress).HasMaxLength(64);
        modelBuilder.Entity<AuditLog>().Property(a => a.UserAgent).HasMaxLength(300);
        modelBuilder.Entity<AuditLog>().Property(a => a.Status).HasMaxLength(20).IsRequired();
        modelBuilder.Entity<AuditLog>().Property(a => a.FailureReason).HasMaxLength(500);
        modelBuilder.Entity<AuditLog>().Property(a => a.CorrelationId).HasMaxLength(80);
        modelBuilder.Entity<AuditLog>().Property(a => a.RequestId).HasMaxLength(80);
        modelBuilder.Entity<AuditLog>().Property(a => a.OldValueJson).HasColumnType("nvarchar(max)");
        modelBuilder.Entity<AuditLog>().Property(a => a.NewValueJson).HasColumnType("nvarchar(max)");
        modelBuilder.Entity<AuditLog>().Property(a => a.MetadataJson).HasColumnType("nvarchar(max)");
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.AuditId).IsUnique();
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.CreatedAt);
        modelBuilder.Entity<AuditLog>().HasIndex(a => new { a.Action, a.CreatedAt });
        modelBuilder.Entity<AuditLog>().HasIndex(a => new { a.ActorUserId, a.CreatedAt });
        modelBuilder.Entity<AuditLog>().HasIndex(a => new { a.ResourceType, a.ResourceId });
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.CorrelationId);
        modelBuilder.Entity<AuditLog>().HasIndex(a => a.Status);

        modelBuilder.Entity<UserDocument>().ToTable("user_documents");
        modelBuilder.Entity<UserDocument>().HasKey(d => d.Id);
        modelBuilder.Entity<UserDocument>()
            .Property(d => d.DocumentType)
            .HasConversion<string>()
            .HasMaxLength(20);
        modelBuilder.Entity<UserDocument>().HasIndex(d => new { d.UserId, d.CreatedAt });
        modelBuilder.Entity<UserDocument>()
            .HasOne(d => d.User)
            .WithMany(u => u.Documents)
            .HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Content tables
        modelBuilder.Entity<Activity>().ToTable("activities");
        modelBuilder.Entity<Activity>().HasKey(a => a.Id);
        modelBuilder.Entity<Activity>().HasIndex(a => a.Slug).IsUnique();
        modelBuilder.Entity<Activity>()
            .HasOne(a => a.CategoryRef)
            .WithMany()
            .HasForeignKey(a => a.ActivityCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<NewsArticle>().ToTable("news_articles");
        modelBuilder.Entity<NewsArticle>().HasKey(n => n.Id);
        modelBuilder.Entity<NewsArticle>().HasIndex(n => n.Slug).IsUnique();
        modelBuilder.Entity<NewsArticle>()
            .HasOne(n => n.CategoryRef)
            .WithMany()
            .HasForeignKey(n => n.NewsCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Project>().ToTable("projects");
        modelBuilder.Entity<Project>().HasKey(p => p.Id);
        modelBuilder.Entity<Project>().HasIndex(p => p.Slug).IsUnique();
        modelBuilder.Entity<Project>()
            .HasOne(p => p.CategoryRef)
            .WithMany()
            .HasForeignKey(p => p.ProjectCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ServiceItem>().ToTable("service_items");
        modelBuilder.Entity<ServiceItem>().HasKey(s => s.Id);
        modelBuilder.Entity<ServiceItem>().HasIndex(s => s.Slug).IsUnique();

        modelBuilder.Entity<ClientLogo>().ToTable("client_logos");
        modelBuilder.Entity<ClientLogo>().HasKey(l => l.Id);
        modelBuilder.Entity<ClientLogo>()
            .Property(l => l.Kind)
            .HasConversion<string>()
            .HasMaxLength(20);

        modelBuilder.Entity<ProcessDocument>().ToTable("process_documents");
        modelBuilder.Entity<ProcessDocument>().HasKey(p => p.Id);
        modelBuilder.Entity<ProcessDocument>().HasIndex(p => p.GroupKey);
        modelBuilder.Entity<ProcessDocument>().HasIndex(p => p.SeedKey).IsUnique()
            .HasFilter("[SeedKey] IS NOT NULL");

        modelBuilder.Entity<SlideshowItem>().ToTable("slideshow_items");

        modelBuilder.Entity<ProjectCategory>().ToTable("project_categories");
        modelBuilder.Entity<ProjectCategory>().HasKey(c => c.Id);
        modelBuilder.Entity<ProjectCategory>().HasIndex(c => c.Name).IsUnique();
        modelBuilder.Entity<SlideshowItem>().HasKey(s => s.Id);
        modelBuilder.Entity<SlideshowItem>().HasIndex(s => s.Slug).IsUnique();

        modelBuilder.Entity<AboutSectionContent>().ToTable("about_section_contents");
        modelBuilder.Entity<AboutSectionContent>().HasKey(a => a.Id);
        modelBuilder.Entity<AboutSectionContent>().HasIndex(a => a.Slug).IsUnique();

        modelBuilder.Entity<ActivityCategory>().ToTable("activity_categories");
        modelBuilder.Entity<ActivityCategory>().HasKey(c => c.Id);
        modelBuilder.Entity<ActivityCategory>().HasIndex(c => c.Name).IsUnique();

        modelBuilder.Entity<NewsCategory>().ToTable("news_categories");
        modelBuilder.Entity<NewsCategory>().HasKey(c => c.Id);
        modelBuilder.Entity<NewsCategory>().HasIndex(c => c.Name).IsUnique();

        modelBuilder.Entity<JobPosition>().ToTable("job_positions");
        modelBuilder.Entity<JobPosition>().HasKey(j => j.Id);

        modelBuilder.Entity<JobApplication>().ToTable("job_applications");
        modelBuilder.Entity<JobApplication>().HasKey(a => a.Id);
        modelBuilder.Entity<JobApplication>()
            .HasOne(a => a.JobPosition)
            .WithMany(j => j.Applications)
            .HasForeignKey(a => a.JobPositionId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<JobApplication>()
            .Property(a => a.Status)
            .HasMaxLength(32);
        modelBuilder.Entity<JobApplication>().HasIndex(a => a.Status);
        modelBuilder.Entity<JobApplication>().HasIndex(a => a.AppliedAt);

        modelBuilder.Entity<EmploymentType>().ToTable("employment_types");
        modelBuilder.Entity<EmploymentType>().HasKey(e => e.Id);
        modelBuilder.Entity<EmploymentType>().HasIndex(e => e.Code).IsUnique();

        modelBuilder.Entity<RecruitmentDropdownOption>().ToTable("recruitment_dropdown_options");
        modelBuilder.Entity<RecruitmentDropdownOption>().HasKey(r => r.Id);
        modelBuilder.Entity<RecruitmentDropdownOption>().HasIndex(r => new { r.Type, r.Code }).IsUnique();

        modelBuilder.Entity<MasterDataOption>().ToTable("master_data_options");
        modelBuilder.Entity<MasterDataOption>().HasKey(m => m.Id);
        ConfigureArchive<Customer>(modelBuilder);
        ConfigureArchive<Lead>(modelBuilder);
        ConfigureArchive<Opportunity>(modelBuilder);
        ConfigureArchive<Quote>(modelBuilder);
        ConfigureArchive<Survey>(modelBuilder);
        ConfigureArchive<Tender>(modelBuilder);
        ConfigureArchive<CapabilityDocument>(modelBuilder);
        ConfigureArchive<ConstructionTask>(modelBuilder);
        ConfigureArchive<PunchItem>(modelBuilder);
        ConfigureArchive<HseViolation>(modelBuilder);
        ConfigureArchive<ConstructionResourceRequest>(modelBuilder);
        ConfigureArchive<QaQcDossier>(modelBuilder);
        ConfigureArchive<ConstructionQsBatch>(modelBuilder);

        modelBuilder.Entity<MasterDataOption>().Property(m => m.UpdatedAt).IsConcurrencyToken();
        modelBuilder.Entity<MasterDataOption>().HasIndex(m => new { m.Category, m.Code }).IsUnique();
        modelBuilder.Entity<MasterDataOption>().HasIndex(m => m.Category);

        modelBuilder.Entity<WorkflowConfig>().ToTable("workflow_configs");
        modelBuilder.Entity<WorkflowConfig>().HasKey(w => w.Id);
        modelBuilder.Entity<WorkflowConfig>().HasIndex(w => new { w.Module, w.Action }).IsUnique();
        modelBuilder.Entity<WorkflowConfig>().HasIndex(w => w.Module);

        modelBuilder.Entity<CrmDueReminder>(b =>
        {
            b.ToTable("crm_due_reminders");
            b.HasKey(r => r.Id);
            b.Property(r => r.Kind).HasMaxLength(40).IsRequired();
            b.HasIndex(r => new { r.Kind, r.EntityId, r.DueDate }).IsUnique();
        });

        modelBuilder.Entity<Lead>(b =>
        {
            b.ToTable("leads");
            b.HasKey(l => l.Id);
            b.Property(l => l.Name).HasMaxLength(200).IsRequired();
            b.Property(l => l.CompanyName).HasMaxLength(200);
            b.Property(l => l.Phone).HasMaxLength(30);
            b.Property(l => l.Email).HasMaxLength(150);
            b.Property(l => l.SourceCode).HasMaxLength(60).IsRequired();
            b.Property(l => l.SegmentCode).HasMaxLength(60).HasDefaultValue("unclassified").IsRequired();
            b.Property(l => l.Status).HasConversion<string>().HasMaxLength(30);
            b.HasIndex(l => l.Status);
            b.HasIndex(l => l.OwnerUserId);
            b.HasIndex(l => l.SourceCode);
            b.HasIndex(l => l.SegmentCode);
            b.HasIndex(l => l.CreatedAt);
            b.HasIndex(l => l.ResponseDueDate);
            b.HasOne(l => l.Owner)
                .WithMany()
                .HasForeignKey(l => l.OwnerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.Property(l => l.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<LeadActivity>(b =>
        {
            b.ToTable("lead_activities");
            b.HasKey(a => a.Id);
            b.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(a => a.Content).HasMaxLength(2000).IsRequired();
            b.HasOne(a => a.Lead)
                .WithMany(l => l.Activities)
                .HasForeignKey(a => a.LeadId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(a => a.CreatedBy)
                .WithMany()
                .HasForeignKey(a => a.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(a => a.LeadId);
            b.HasIndex(a => a.CreatedAt);
        });

        modelBuilder.Entity<MaterialRateCatalog>(b =>
        {
            b.ToTable("material_rate_catalogs");
            b.Property(catalog => catalog.BoqConfigurationJson).HasColumnType("nvarchar(max)");
            b.HasKey(catalog => catalog.Id);
            b.Property(catalog => catalog.Code).HasMaxLength(50).IsRequired();
            b.Property(catalog => catalog.CatalogType).HasConversion<string>().HasMaxLength(30);
            b.Property(catalog => catalog.Name).HasMaxLength(200).IsRequired();
            b.Property(catalog => catalog.Description).HasMaxLength(1000);
            b.Property(catalog => catalog.Currency).HasMaxLength(3).IsRequired();
            b.HasIndex(catalog => catalog.Code).IsUnique();
            b.HasIndex(catalog => catalog.IsActive);
            b.HasIndex(catalog => catalog.CatalogType);
        });

        modelBuilder.Entity<MaterialRateRevision>(b =>
        {
            b.ToTable("material_rate_revisions");
            b.Property(revision => revision.BoqRowsJson).HasColumnType("nvarchar(max)");
            b.HasKey(revision => revision.Id);
            b.Property(revision => revision.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(revision => revision.Note).HasMaxLength(1000);
            b.Property(revision => revision.DecisionNote).HasMaxLength(1000);
            b.Property(revision => revision.ImportSourceFileName).HasMaxLength(255);
            b.Property(revision => revision.ImportSourceHash).HasMaxLength(64);
            b.Property(revision => revision.ImportMappingJson).HasColumnType("nvarchar(max)");
            b.HasIndex(revision => new { revision.CatalogId, revision.Version }).IsUnique();
            b.HasIndex(revision => new { revision.CatalogId, revision.Status, revision.EffectiveFrom });
            b.HasOne(revision => revision.Catalog)
                .WithMany(catalog => catalog.Revisions)
                .HasForeignKey(revision => revision.CatalogId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MaterialRateLine>(b =>
        {
            b.ToTable("material_rate_lines");
            b.HasKey(line => line.Id);
            b.Property(line => line.MaterialCode).HasMaxLength(60).IsRequired();
            b.Property(line => line.MaterialName).HasMaxLength(300).IsRequired();
            b.Property(line => line.Unit).HasMaxLength(30).IsRequired();
            b.Property(line => line.Quantity).HasPrecision(18, 6);
            b.Property(line => line.NormPerSqm).HasPrecision(18, 6);
            b.Property(line => line.UnitRate).HasPrecision(18, 4);
            b.Property(line => line.WastePercent).HasPrecision(9, 4);
            b.Property(line => line.AmountPerSqm).HasPrecision(18, 4);
            b.HasIndex(line => new { line.RevisionId, line.MaterialCode }).IsUnique();
            b.HasOne(line => line.Revision)
                .WithMany(revision => revision.Lines)
                .HasForeignKey(line => line.RevisionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BoqImportTemplate>(b =>
        {
            b.ToTable("boq_import_templates");
            b.HasKey(item => item.Id);
            b.Property(item => item.Name).HasMaxLength(120).IsRequired();
            b.HasIndex(item => item.Name).IsUnique();
        });

        modelBuilder.Entity<Customer>(b =>
        {
            b.ToTable("customers");
            b.HasKey(c => c.Id);
            b.Property(c => c.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(c => c.Name).HasMaxLength(200).IsRequired();
            b.Property(c => c.TaxId).HasMaxLength(30);
            b.Property(c => c.Address).HasMaxLength(500);
            b.Property(c => c.RepresentativeName).HasMaxLength(200);
            b.Property(c => c.RepresentativeAddress).HasMaxLength(500);
            b.Property(c => c.EnglishName).HasMaxLength(200);
            b.Property(c => c.SourceCode).HasMaxLength(60).IsRequired();
            b.Property(c => c.BusinessSectorCode).HasMaxLength(60);
            b.Property(c => c.BusinessDetail).HasMaxLength(500);
            b.HasIndex(c => c.BusinessSectorCode);
            b.Property(c => c.RelationshipStatus).HasConversion<string>().HasMaxLength(30);
            b.HasIndex(c => c.Type);
            b.HasIndex(c => c.RelationshipStatus);
            b.HasIndex(c => c.OwnerUserId);
            b.HasIndex(c => c.SourceCode);
            b.HasIndex(c => c.TaxId); // used for duplicate detection on Company
            b.HasIndex(c => c.CreatedAt);
            b.HasOne(c => c.Owner)
                .WithMany()
                .HasForeignKey(c => c.OwnerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.Property(c => c.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<CustomerContact>(b =>
        {
            b.ToTable("customer_contacts");
            b.HasKey(c => c.Id);
            b.Property(c => c.FullName).HasMaxLength(200).IsRequired();
            b.Property(c => c.Position).HasMaxLength(150);
            b.Property(c => c.Phone).HasMaxLength(30);
            b.Property(c => c.Email).HasMaxLength(150);
            b.HasOne(c => c.Customer)
                .WithMany(cu => cu.Contacts)
                .HasForeignKey(c => c.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(c => c.CustomerId);
            b.HasIndex(c => c.CustomerId)
                .IsUnique()
                .HasFilter("[IsLegalRepresentative] = 1")
                .HasDatabaseName("UX_customer_contacts_LegalRepresentative");
            b.HasIndex(c => c.Phone); // used for duplicate detection on Individual
        });

        modelBuilder.Entity<Vendor>(b =>
        {
            b.ToTable("procurement_vendors");
            b.HasKey(v => v.Id);
            b.Property(v => v.VendorCode).HasMaxLength(50).IsRequired();
            b.Property(v => v.CompanyName).HasMaxLength(300).IsRequired();
            b.Property(v => v.VendorType).HasConversion<string>().HasMaxLength(30);
            b.Property(v => v.TaxCode).HasMaxLength(20);
            b.Property(v => v.Phone).HasMaxLength(20);
            b.Property(v => v.Email).HasMaxLength(200);
            b.Property(v => v.Address).HasMaxLength(500);
            b.Property(v => v.ContactPerson).HasMaxLength(150);
            b.Property(v => v.LicenseNo).HasMaxLength(100);
            b.Property(v => v.TradeCategory).HasMaxLength(300);
            b.Property(v => v.CapabilityFileUrl).HasMaxLength(1000);
            b.Property(v => v.DriveFolder).HasMaxLength(1000);
            b.HasIndex(v => v.VendorCode).IsUnique();
            b.HasIndex(v => v.CompanyName).IsUnique();
            b.HasIndex(v => v.VendorType);
            b.HasIndex(v => v.IsActive);
            b.HasIndex(v => v.CreatedAt);
            b.HasOne(v => v.CreatedBy)
                .WithMany()
                .HasForeignKey(v => v.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(v => v.UpdatedBy)
                .WithMany()
                .HasForeignKey(v => v.UpdatedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.Property(v => v.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<VendorApprovalEvent>(b =>
        {
            b.ToTable("procurement_vendor_approval_events");
            b.HasKey(item => item.Id);
            b.Property(item => item.Note).HasMaxLength(1000).IsRequired();
            b.HasIndex(item => item.VendorId);
            b.HasOne(item => item.Vendor).WithMany().HasForeignKey(item => item.VendorId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.Actor).WithMany().HasForeignKey(item => item.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<VendorDocumentUpload>(b =>
        {
            b.ToTable("vendor_document_uploads");
            b.HasKey(item => item.Token);
            b.Property(item => item.Path).HasMaxLength(1000).IsRequired();
            b.HasIndex(item => item.Path).IsUnique();
            b.HasIndex(item => item.VendorId).IsUnique().HasFilter("[VendorId] IS NOT NULL");
            b.HasOne(item => item.Vendor).WithMany().HasForeignKey(item => item.VendorId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CustomerActivity>(b =>
        {
            b.ToTable("customer_activities");
            b.HasKey(a => a.Id);
            b.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(a => a.Content).HasMaxLength(4000).IsRequired();
            b.HasIndex(a => a.FollowUpDate);
            b.HasOne(a => a.Customer)
                .WithMany(c => c.Activities)
                .HasForeignKey(a => a.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(a => a.CreatedBy)
                .WithMany()
                .HasForeignKey(a => a.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(a => a.CustomerId);
            b.HasIndex(a => a.OccurredAt);
        });

        modelBuilder.Entity<ContractCareActivity>(b =>
        {
            b.ToTable("contract_care_activities");
            b.HasKey(activity => activity.Id);
            b.Property(activity => activity.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(activity => activity.Content).HasMaxLength(4000).IsRequired();
            b.HasOne(activity => activity.Contract).WithMany().HasForeignKey(activity => activity.ContractId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(activity => activity.CreatedBy).WithMany().HasForeignKey(activity => activity.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(activity => new { activity.ContractId, activity.OccurredAt, activity.Id });
        });

        modelBuilder.Entity<ContractReminder>(b =>
        {
            b.ToTable("contract_reminders");
            b.HasKey(item => item.Id);
            b.Property(item => item.Kind).HasMaxLength(20);
            b.Property(item => item.Status).HasMaxLength(30);
            b.Property(item => item.ErrorCode).HasMaxLength(100);
            b.Property(item => item.ToEmail).HasMaxLength(254);
            b.Property(item => item.Subject).HasMaxLength(200);
            b.Property(item => item.Body).HasMaxLength(16000);
            b.Property(item => item.ContextHash).HasMaxLength(64);
            b.Property(item => item.PreviewHash).HasMaxLength(64);
            b.HasIndex(item => item.PreviewHash).IsUnique();
            b.HasIndex(item => new { item.ContractId, item.Kind, item.Status });
            b.HasIndex(item => new { item.Status, item.ReminderDate });
            b.HasOne(item => item.Contract).WithMany().HasForeignKey(item => item.ContractId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CustomerDocument>(b =>
        {
            b.ToTable("customer_documents");
            b.HasKey(document => document.Id);
            b.Property(document => document.FilePath).HasMaxLength(500).IsRequired();
            b.Property(document => document.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(document => document.ContentType).HasMaxLength(150).IsRequired();
            b.Property(document => document.Label).HasMaxLength(300);
            b.HasOne(document => document.Customer)
                .WithMany(customer => customer.Documents)
                .HasForeignKey(document => document.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(document => document.UploadedBy)
                .WithMany()
                .HasForeignKey(document => document.UploadedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(document => new { document.CustomerId, document.CreatedAt });
        });

        modelBuilder.Entity<Opportunity>(b =>
        {
            b.HasOne<Contract>().WithMany().HasForeignKey(x => x.SourceContractId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.ContinuationKind).HasMaxLength(20);
            b.Property(x => x.ContinuationReason).HasMaxLength(2000);

            b.ToTable("opportunities");
            b.HasKey(o => o.Id);
            b.Property(o => o.Name).HasMaxLength(200).IsRequired();
            b.Property(o => o.Stage).HasConversion<string>().HasMaxLength(30);
            b.Property(o => o.LostReasonCode).HasMaxLength(60);
            b.Property(o => o.LostNote).HasMaxLength(2000);
            b.Property(o => o.Note).HasMaxLength(4000);
            b.Property(o => o.EstimatedValue).HasColumnType("decimal(18,2)");
            b.Property(o => o.Currency).HasMaxLength(3).IsRequired()
                .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCurrencyCode);
            b.HasOne(o => o.Customer)
                .WithMany()
                .HasForeignKey(o => o.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(o => o.OperationalProject)
                .WithMany(p => p.Opportunities)
                .HasForeignKey(o => o.OperationalProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(o => o.Owner)
                .WithMany()
                .HasForeignKey(o => o.OwnerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(o => o.CustomerId);
            b.HasIndex(o => o.OperationalProjectId);
            b.HasIndex(o => o.OwnerUserId);
            b.HasIndex(o => o.Stage);
            b.HasIndex(o => o.ExpectedCloseDate);
            b.HasIndex(o => o.CreatedAt);
            b.Property(o => o.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<OpportunityActivity>(b =>
        {
            b.ToTable("opportunity_activities");
            b.HasKey(a => a.Id);
            b.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(a => a.Content).HasMaxLength(4000).IsRequired();
            b.HasOne(a => a.Opportunity)
                .WithMany(o => o.Activities)
                .HasForeignKey(a => a.OpportunityId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(a => a.CreatedBy)
                .WithMany()
                .HasForeignKey(a => a.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(a => a.OpportunityId);
            b.HasIndex(a => a.OccurredAt);
        });

        modelBuilder.Entity<OpportunityAssessment>(b =>
        {
            b.ToTable("opportunity_assessments");
            b.HasKey(a => a.Id);
            b.Property(a => a.ExpectedContract).HasConversion<string>().HasMaxLength(40);
            b.Property(a => a.LegalRisk).HasConversion<string>().HasMaxLength(20);
            b.Property(a => a.CustomerFinanceRisk).HasConversion<string>().HasMaxLength(20);
            b.Property(a => a.TechnicalRisk).HasConversion<string>().HasMaxLength(20);
            b.Property(a => a.CompanyCapacityRisk).HasConversion<string>().HasMaxLength(20);
            b.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(a => a.CustomerRequirements).HasMaxLength(4000);
            b.Property(a => a.LegalRiskNote).HasMaxLength(1000);
            b.Property(a => a.CustomerFinanceRiskNote).HasMaxLength(1000);
            b.Property(a => a.TechnicalRiskNote).HasMaxLength(1000);
            b.Property(a => a.CompanyCapacityRiskNote).HasMaxLength(1000);
            b.Property(a => a.ReturnReason).HasMaxLength(1000);
            b.HasOne(a => a.Opportunity)
                .WithMany()
                .HasForeignKey(a => a.OpportunityId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(a => a.OpportunityId).IsUnique();
            b.Property(a => a.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<Quote>(b =>
        {
            b.ToTable("quotes");
            b.HasKey(q => q.Id);
            b.Property(q => q.Code).HasMaxLength(40).IsRequired();
            b.HasIndex(q => q.Code).IsUnique();
            b.Property(q => q.Method).HasConversion<string>().HasMaxLength(20);
            b.Property(q => q.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(q => q.ExpectedCost).HasColumnType("decimal(18,2)");
            b.Property(q => q.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(q => q.PackageDescription).HasMaxLength(2000);
            b.Property(q => q.ProjectNameText).HasMaxLength(300);
            b.Property(q => q.Note).HasMaxLength(4000);
            b.Property(q => q.AreaSqm).HasColumnType("decimal(18,2)");
            b.Property(q => q.UnitPricePerSqm).HasColumnType("decimal(18,2)");
            b.Property(q => q.CatalogUnitPricePerSqm).HasColumnType("decimal(18,2)");
            b.Property(q => q.RateSource)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasDefaultValue(QuoteRateSource.Override)
                .HasSentinel((QuoteRateSource)0);
            b.Property(q => q.RateOverrideReason).HasMaxLength(500);
            b.Property(q => q.Subtotal).HasColumnType("decimal(18,2)");
            b.Property(q => q.DiscountPercent).HasColumnType("decimal(5,2)");
            b.Property(q => q.VatPercent).HasColumnType("decimal(5,2)");
            b.Property(q => q.GrandTotal).HasColumnType("decimal(18,2)");
            b.Property(q => q.Currency).HasMaxLength(3).IsRequired()
                .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCurrencyCode);
            b.HasOne(q => q.Customer)
                .WithMany()
                .HasForeignKey(q => q.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(q => q.Opportunity)
                .WithMany()
                .HasForeignKey(q => q.OpportunityId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(q => q.OperationalProject)
                .WithMany(p => p.Quotes)
                .HasForeignKey(q => q.OperationalProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(q => q.ProjectBoqRevision)
                .WithMany()
                .HasForeignKey(q => q.ProjectBoqRevisionId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(q => q.Owner)
                .WithMany()
                .HasForeignKey(q => q.OwnerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(q => q.ApprovalApprover)
                .WithMany()
                .HasForeignKey(q => q.ApprovalApproverUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(q => q.MaterialRateRevision)
                .WithMany()
                .HasForeignKey(q => q.MaterialRateRevisionId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(q => q.InputPriceOffer)
                .WithMany()
                .HasForeignKey(q => q.InputPriceOfferId)
                .OnDelete(DeleteBehavior.Restrict);
            b.Property(q => q.InputPriceSnapshotJson).HasColumnType("nvarchar(max)");
            b.HasIndex(q => q.CustomerId);
            b.HasIndex(q => q.OpportunityId);
            b.HasIndex(q => q.OperationalProjectId);
            b.HasIndex(q => q.OwnerUserId);
            b.HasIndex(q => q.Status);
            b.HasIndex(q => q.ValidUntil);
            b.HasIndex(q => q.CreatedAt);
            b.HasIndex(q => q.MaterialRateRevisionId);
            b.HasIndex(q => q.InputPriceOfferId);
            b.Property(q => q.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<QuoteDocument>(b =>
        {
            b.ToTable("quote_documents");
            b.HasKey(document => document.Id);
            b.Property(document => document.FilePath).HasMaxLength(500).IsRequired();
            b.Property(document => document.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(document => document.ContentType).HasMaxLength(150).IsRequired();
            b.Property(document => document.Label).HasMaxLength(300);
            b.HasOne(document => document.Quote)
                .WithMany(quote => quote.Documents)
                .HasForeignKey(document => document.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(document => document.UploadedBy)
                .WithMany()
                .HasForeignKey(document => document.UploadedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(document => new { document.QuoteId, document.CreatedAt });
            b.HasIndex(document => document.QuoteId).IsUnique().HasFilter("[IsMain] = 1");
        });

        modelBuilder.Entity<QuoteItem>(b =>
        {
            b.ToTable("quote_items");
            b.HasKey(i => i.Id);
            // Sized like project_boq_lines: BOQ quote lines are copied from the project BOQ.
            b.Property(i => i.ItemCode).HasMaxLength(80);
            b.Property(i => i.Name).HasMaxLength(500).IsRequired();
            b.Property(i => i.Unit).HasMaxLength(50).IsRequired();
            b.Property(i => i.Quantity).HasColumnType("decimal(18,6)");
            b.Property(i => i.UnitPrice).HasColumnType("decimal(18,4)");
            b.Property(i => i.Amount).HasColumnType("decimal(18,2)");
            b.Property(i => i.SheetName).HasMaxLength(31);
            b.HasOne(i => i.Quote)
                .WithMany(q => q.Items)
                .HasForeignKey(i => i.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(i => i.QuoteId);
        });

        modelBuilder.Entity<QuoteChainApprover>(b =>
        {
            b.ToTable("quote_chain_approvers");
            b.HasKey(item => item.Id);
            b.HasIndex(item => new { item.QuoteId, item.UserId }).IsUnique();
            b.HasIndex(item => item.UserId);
            b.HasOne(item => item.Quote)
                .WithMany(q => q.ChainApprovers)
                .HasForeignKey(item => item.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
            // As for the quote's current approver: removed with the quote, not with the user.
            b.HasOne(item => item.User)
                .WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<QuoteApprovalLog>(b =>
        {
            b.ToTable("quote_approval_logs");
            b.Property(log => log.EvidenceJson).HasColumnType("nvarchar(max)");
            b.HasKey(l => l.Id);
            b.Property(l => l.Action).HasConversion<string>().HasMaxLength(40);
            b.Property(l => l.FromStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(l => l.ToStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(l => l.Note).HasMaxLength(2000);
            b.HasOne(l => l.Quote)
                .WithMany(q => q.ApprovalLogs)
                .HasForeignKey(l => l.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(l => l.By)
                .WithMany()
                .HasForeignKey(l => l.ByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(l => l.QuoteId);
            b.HasIndex(l => l.CreatedAt);
        });

        modelBuilder.Entity<ApprovalEmailTemplate>(b =>
        {
            b.ToTable("approval_email_templates");
            b.HasIndex(t => t.Code).IsUnique();
            b.Property(t => t.RowVersion).IsRowVersion();
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ApprovalEmail>(b =>
        {
            b.ToTable("approval_emails");
            b.HasIndex(e => new { e.Status, e.NextAttemptAt });
            b.HasIndex(e => new { e.RefEntityType, e.RefEntityId });
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.ToUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<QuoteVersionSnapshot>(b =>
        {
            b.ToTable("quote_version_snapshots");
            b.HasKey(s => s.Id);
            b.Property(s => s.Method).HasConversion<string>().HasMaxLength(20);
            b.Property(s => s.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(s => s.ExpectedCost).HasColumnType("decimal(18,2)");
            b.Property(s => s.PackageDescription).HasMaxLength(2000);
            b.Property(s => s.ItemsJson).HasColumnType("nvarchar(max)");
            b.Property(s => s.InputPriceSnapshotJson).HasColumnType("nvarchar(max)");
            b.Property(s => s.AreaSqm).HasColumnType("decimal(18,2)");
            b.Property(s => s.UnitPricePerSqm).HasColumnType("decimal(18,2)");
            b.Property(s => s.CatalogUnitPricePerSqm).HasColumnType("decimal(18,2)");
            b.Property(s => s.RateSource)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasDefaultValue(QuoteRateSource.Override)
                .HasSentinel((QuoteRateSource)0);
            b.Property(s => s.RateOverrideReason).HasMaxLength(500);
            b.Property(s => s.Subtotal).HasColumnType("decimal(18,2)");
            b.Property(s => s.DiscountPercent).HasColumnType("decimal(5,2)");
            b.Property(s => s.VatPercent).HasColumnType("decimal(5,2)");
            b.Property(s => s.GrandTotal).HasColumnType("decimal(18,2)");
            b.HasOne(s => s.Quote)
                .WithMany(q => q.VersionSnapshots)
                .HasForeignKey(s => s.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(s => s.QuoteId);
            b.HasIndex(s => new { s.QuoteId, s.VersionNumber }).IsUnique();
        });

        modelBuilder.Entity<Contract>(b =>
        {
            b.HasOne<Contract>().WithMany().HasForeignKey(x => x.SourceContractId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.ContinuationKind).HasMaxLength(20);
            b.Property(x => x.ContinuationReason).HasMaxLength(2000);

            b.ToTable("contracts");
            b.HasKey(c => c.Id);
            b.Property(c => c.ContractNumber).HasMaxLength(40).IsRequired();
            b.HasIndex(c => c.ContractNumber).IsUnique();
            b.Property(c => c.Direction)
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasDefaultValue(ContractDirection.Upstream);
            b.Property(c => c.Type)
                .HasConversion<string>()
                .HasMaxLength(30)
                .HasDefaultValue(ContractType.Unclassified);
            b.Property(c => c.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(c => c.Value).HasColumnType("decimal(18,2)");
            b.Property(c => c.SettlementValue).HasColumnType("decimal(18,2)");
            b.Property(c => c.Currency).HasMaxLength(3).IsRequired()
                .HasDefaultValue(NihomeBackend.Models.SiteSettings.DefaultCurrencyCode);
            b.Property(c => c.ScopeOfWork).HasColumnType("nvarchar(max)");
            b.Property(c => c.Note).HasMaxLength(4000);
            b.HasOne(c => c.Customer)
                .WithMany()
                .HasForeignKey(c => c.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(c => c.Vendor)
                .WithMany()
                .HasForeignKey(c => c.VendorId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(c => c.OperationalProject)
                .WithMany(p => p.Contracts)
                .HasForeignKey(c => c.OperationalProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(c => c.Opportunity)
                .WithMany()
                .HasForeignKey(c => c.OpportunityId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(c => c.Quote)
                .WithMany()
                .HasForeignKey(c => c.QuoteId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(c => c.Owner)
                .WithMany()
                .HasForeignKey(c => c.OwnerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(c => c.CustomerId);
            b.HasIndex(c => c.VendorId);
            b.HasIndex(c => new { c.Direction, c.Type });
            b.HasIndex(c => c.OperationalProjectId);
            b.HasIndex(c => c.OwnerUserId);
            b.HasIndex(c => c.Status);
            b.HasIndex(c => c.SignedDate);
            b.HasIndex(c => c.EndDate);
            b.Property(c => c.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<ContractPaymentMilestone>(b =>
        {
            b.ToTable("contract_payment_milestones");
            b.HasKey(m => m.Id);
            b.Property(m => m.Name).HasMaxLength(200).IsRequired();
            b.Property(m => m.PercentValue).HasColumnType("decimal(5,2)");
            b.Property(m => m.ActualPaymentDate).HasColumnType("date");
            b.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(m => m.Note).HasMaxLength(500);
            b.Property(m => m.OpensOnDesignStage).HasConversion<string>().HasMaxLength(20);
            b.HasOne(m => m.Contract)
                .WithMany()
                .HasForeignKey(m => m.ContractId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(m => m.ResponsibleAccountant)
                .WithMany()
                .HasForeignKey(m => m.ResponsibleAccountantUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(m => m.ContractId);
            b.HasIndex(m => new { m.ContractId, m.Order }).IsUnique();
            b.HasIndex(m => new { m.ResponsibleAccountantUserId, m.DueDate });
            b.HasIndex(m => new { m.DueNotificationSentAt, m.DueDate });
        });

        modelBuilder.Entity<PaymentDemandDocument>(b =>
        {
            b.ToTable("payment_demand_documents");
            b.HasKey(item => item.Id);
            b.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16);
            b.Property(item => item.FileName).HasMaxLength(260).IsRequired();
            b.HasOne(item => item.Milestone).WithMany(milestone => milestone.DemandDocuments)
                .HasForeignKey(item => item.ContractPaymentMilestoneId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.ContractPaymentMilestoneId, item.Kind }).IsUnique();
        });

        modelBuilder.Entity<PaymentDemandTemplate>(b =>
        {
            b.ToTable("payment_demand_templates");
            b.HasKey(item => item.Kind);
            b.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16);
            b.Property(item => item.FileName).HasMaxLength(260).IsRequired();
        });

        modelBuilder.Entity<ContractPaymentMilestoneEvent>(b =>
        {
            b.ToTable("contract_payment_milestone_events");
            b.HasKey(item => item.Id);
            b.Property(item => item.FromStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.ToStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.Note).HasMaxLength(500);
            b.HasOne(item => item.Milestone)
                .WithMany()
                .HasForeignKey(item => item.ContractPaymentMilestoneId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ChangedByUser)
                .WithMany()
                .HasForeignKey(item => item.ChangedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.ContractPaymentMilestoneId, item.ChangedAt });
        });

        modelBuilder.Entity<ContractAppendix>(b =>
        {
            b.ToTable("contract_appendices");
            b.HasKey(v => v.Id);
            b.Property(v => v.Title).HasMaxLength(300).IsRequired();
            b.Property(v => v.Reason).HasMaxLength(4000).IsRequired();
            b.Property(v => v.ValueDelta).HasColumnType("decimal(18,2)");
            b.Property(v => v.FilePath).HasMaxLength(500);
            b.Property(v => v.OriginalFileName).HasMaxLength(300);
            b.Property(v => v.ContentType).HasMaxLength(150);
            b.Property(v => v.FilesJson).HasColumnType("nvarchar(max)");
            b.Property(v => v.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
            b.Property(v => v.ArchivedFromStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(v => v.ArchiveReason).HasMaxLength(500);
            b.Property(v => v.DecisionNote).HasMaxLength(1000);
            b.HasOne(v => v.Contract)
                .WithMany()
                .HasForeignKey(v => v.ContractId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(v => v.SubmittedBy)
                .WithMany()
                .HasForeignKey(v => v.SubmittedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(v => v.DecidedBy)
                .WithMany()
                .HasForeignKey(v => v.DecidedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(v => v.ArchivedBy)
                .WithMany()
                .HasForeignKey(v => v.ArchivedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(v => v.ContractId);
            b.HasIndex(v => new { v.ContractId, v.VoNumber }).IsUnique();
            b.HasIndex(v => v.Status);
        });

        modelBuilder.Entity<ContractAttachment>(b =>
        {
            b.ToTable("contract_attachments");
            b.HasKey(a => a.Id);
            b.Property(a => a.Kind).HasConversion<string>().HasMaxLength(30);
            b.Property(a => a.FilePath).HasMaxLength(500).IsRequired();
            b.Property(a => a.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(a => a.ContentType).HasMaxLength(150).IsRequired();
            b.Property(a => a.Label).HasMaxLength(300);
            b.HasOne(a => a.Contract)
                .WithMany()
                .HasForeignKey(a => a.ContractId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(a => a.UploadedBy)
                .WithMany()
                .HasForeignKey(a => a.UploadedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(a => a.ContractId);
            b.HasIndex(a => a.Kind);
        });

        modelBuilder.Entity<CapabilityDocument>(b =>
        {
            b.ToTable("capability_documents");
            b.HasKey(d => d.Id);
            b.Property(d => d.Name).HasMaxLength(300).IsRequired();
            b.Property(d => d.TagCode).HasMaxLength(80).IsRequired();
            b.Property(d => d.Description).HasMaxLength(2000);
            b.Property(d => d.FilePath).HasMaxLength(500).IsRequired();
            b.Property(d => d.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(d => d.ContentType).HasMaxLength(150).IsRequired();
            b.HasOne(d => d.UploadedBy)
                .WithMany()
                .HasForeignKey(d => d.UploadedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(d => d.TagCode);
            b.HasIndex(d => d.ExpiryDate);
            b.HasIndex(d => d.CreatedAt);
        });

        modelBuilder.Entity<CapabilityDocumentVersion>(b =>
        {
            b.ToTable("capability_document_versions");
            b.HasKey(v => v.Id);
            b.Property(v => v.FilePath).HasMaxLength(500).IsRequired();
            b.Property(v => v.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(v => v.ContentType).HasMaxLength(150).IsRequired();
            b.HasOne(v => v.CapabilityDocument)
                .WithMany(d => d.Versions)
                .HasForeignKey(v => v.CapabilityDocumentId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(v => v.UploadedBy)
                .WithMany()
                .HasForeignKey(v => v.UploadedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(v => v.CapabilityDocumentId);
            b.HasIndex(v => new { v.CapabilityDocumentId, v.VersionNumber }).IsUnique();
        });

        modelBuilder.Entity<Tender>(b =>
        {
            b.ToTable("tenders");
            b.HasKey(t => t.Id);
            b.Property(t => t.Code).HasMaxLength(40).IsRequired();
            b.HasIndex(t => t.Code).IsUnique();
            b.Property(t => t.Name).HasMaxLength(300).IsRequired();
            b.Property(t => t.InfoSource).HasMaxLength(200);
            b.Property(t => t.InvitationReference).HasMaxLength(120);
            b.Property(t => t.InvitationSource).HasMaxLength(200).IsRequired();
            b.Property(t => t.InvitationPortalUrl).HasMaxLength(1000);
            b.Property(t => t.Note).HasMaxLength(4000);
            b.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(t => t.Stage).HasConversion<string>().HasMaxLength(20);
            b.Property(t => t.StageRequestNote).HasMaxLength(1000);
            b.HasOne(t => t.StageApprover)
                .WithMany()
                .HasForeignKey(t => t.StageApproverUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(t => t.StageRequestedBy)
                .WithMany()
                .HasForeignKey(t => t.StageRequestedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.Property(t => t.LostReasonCode).HasMaxLength(80);
            b.Property(t => t.LostNote).HasMaxLength(2000);
            b.HasOne(t => t.Customer)
                .WithMany()
                .HasForeignKey(t => t.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(t => t.OperationalProject)
                .WithMany()
                .HasForeignKey(t => t.OperationalProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(t => t.Preparer)
                .WithMany()
                .HasForeignKey(t => t.PreparerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(t => t.InvitationReceivedByUser)
                .WithMany()
                .HasForeignKey(t => t.InvitationReceivedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.Property(t => t.RowVersion).IsRowVersion();
            b.HasIndex(t => t.CustomerId);
            b.HasIndex(t => t.OperationalProjectId);
            b.HasIndex(t => t.PreparerUserId);
            b.HasIndex(t => t.Status);
            b.HasIndex(t => t.SubmissionDeadline);
            b.HasIndex(t => t.CreatedAt);
        });

        modelBuilder.Entity<TenderChecklistItem>(b =>
        {
            b.ToTable("tender_checklist_items");
            b.HasKey(i => i.Id);
            b.Property(i => i.TemplateCode).HasMaxLength(80);
            b.Property(i => i.Title).HasMaxLength(300).IsRequired();
            b.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(i => i.FilePath).HasMaxLength(500);
            b.Property(i => i.OriginalFileName).HasMaxLength(300);
            b.Property(i => i.NotApplicableReason).HasMaxLength(500);
            b.Property(i => i.DocumentKind).HasConversion<string>().HasMaxLength(30);
            b.Property(i => i.SectionCode).HasMaxLength(80).IsRequired();
            b.Property(i => i.Note).HasMaxLength(4000);
            b.HasOne(i => i.Tender)
                .WithMany(t => t.ChecklistItems)
                .HasForeignKey(i => i.TenderId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(i => i.Owner)
                .WithMany()
                .HasForeignKey(i => i.OwnerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(i => i.CapabilityDocument)
                .WithMany()
                .HasForeignKey(i => i.CapabilityDocumentId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(i => i.CompletedBy)
                .WithMany()
                .HasForeignKey(i => i.CompletedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(i => i.VerifiedBy)
                .WithMany()
                .HasForeignKey(i => i.VerifiedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(i => i.WorkTask)
                .WithMany()
                .HasForeignKey(i => i.WorkTaskId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(i => i.CurrentEvidence)
                .WithMany()
                .HasForeignKey(i => i.CurrentEvidenceId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(i => i.TenderId);
            b.HasIndex(i => i.CapabilityDocumentId);
            b.HasIndex(i => i.WorkTaskId);
            b.HasIndex(i => i.CurrentEvidenceId);
            b.HasIndex(i => new { i.TenderId, i.SortOrder });
        });

        modelBuilder.Entity<TenderChecklistEvidence>(b =>
        {
            b.ToTable("tender_checklist_evidence");
            b.HasKey(item => item.Id);
            b.Property(item => item.Source).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.FilePath).HasMaxLength(500).IsRequired();
            b.Property(item => item.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(item => item.ContentType).HasMaxLength(150).IsRequired();
            b.Property(item => item.Sha256).HasMaxLength(64);
            b.HasOne(item => item.ChecklistItem)
                .WithMany(item => item.EvidenceRevisions)
                .HasForeignKey(item => item.ChecklistItemId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.CapabilityDocument)
                .WithMany()
                .HasForeignKey(item => item.CapabilityDocumentId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.CreatedByUser)
                .WithMany()
                .HasForeignKey(item => item.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.ChecklistItemId, item.Revision }).IsUnique();
        });

        modelBuilder.Entity<TenderMilestone>(b =>
        {
            b.ToTable("tender_milestones");
            b.HasKey(item => item.Id);
            b.Property(item => item.Kind).HasConversion<string>().HasMaxLength(40);
            b.HasOne(item => item.Tender).WithMany(item => item.Milestones)
                .HasForeignKey(item => item.TenderId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.AchievedByUser).WithMany()
                .HasForeignKey(item => item.AchievedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.TenderId, item.Kind }).IsUnique();
        });

        modelBuilder.Entity<TenderInvitationDocument>(b =>
        {
            b.ToTable("tender_invitation_documents", table =>
                table.HasCheckConstraint("CK_tender_invitation_documents_source",
                    "([FilePath] IS NOT NULL AND [ExternalUrl] IS NULL) OR ([FilePath] IS NULL AND [ExternalUrl] IS NOT NULL)"));
            b.HasKey(item => item.Id);
            b.Property(item => item.FilePath).HasMaxLength(500);
            b.Property(item => item.OriginalFileName).HasMaxLength(300);
            b.Property(item => item.ContentType).HasMaxLength(150);
            b.Property(item => item.Sha256).HasMaxLength(64);
            b.Property(item => item.ExternalUrl).HasMaxLength(1000);
            b.HasOne(item => item.Tender).WithMany(item => item.InvitationDocuments)
                .HasForeignKey(item => item.TenderId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.CreatedByUser).WithMany()
                .HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TenderSubmission>(b =>
        {
            b.ToTable("tender_submissions");
            b.HasKey(item => item.Id);
            b.Property(item => item.SubmissionChannel).HasMaxLength(80).IsRequired();
            b.Property(item => item.ReceiptReference).HasMaxLength(200);
            b.Property(item => item.PlanningSnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.Property(item => item.EstimateSnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.Property(item => item.FinanceReviewSnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(item => item.Tender)
                .WithMany(tender => tender.Submissions)
                .HasForeignKey(item => item.TenderId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.SubmittedBy)
                .WithMany()
                .HasForeignKey(item => item.SubmittedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ApprovedEstimateRevision)
                .WithMany()
                .HasForeignKey(item => item.ApprovedEstimateRevisionId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.FinanceReviewWorkPackage)
                .WithMany()
                .HasForeignKey(item => item.FinanceReviewWorkPackageId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.TenderId, item.Sequence }).IsUnique();
            b.HasIndex(item => item.SubmittedAt);
        });

        modelBuilder.Entity<TenderSubmissionItem>(b =>
        {
            b.ToTable("tender_submission_items");
            b.HasKey(item => item.Id);
            b.Property(item => item.TemplateCode).HasMaxLength(80);
            b.Property(item => item.Title).HasMaxLength(300).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.FilePath).HasMaxLength(500);
            b.Property(item => item.OriginalFileName).HasMaxLength(300);
            b.Property(item => item.Sha256).HasMaxLength(64);
            b.Property(item => item.NotApplicableReason).HasMaxLength(500);
            b.Property(item => item.SectionCode).HasMaxLength(80);
            b.Property(item => item.Note).HasMaxLength(4000);
            b.HasOne(item => item.TenderSubmission)
                .WithMany(submission => submission.Items)
                .HasForeignKey(item => item.TenderSubmissionId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.Evidence)
                .WithMany()
                .HasForeignKey(item => item.EvidenceId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.TenderSubmissionId, item.ChecklistItemId }).IsUnique();
        });

        modelBuilder.Entity<TenderEstimateRevision>(b =>
        {
            b.ToTable("tender_estimate_revisions");
            b.HasKey(revision => revision.Id);
            b.Property(revision => revision.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(revision => revision.Currency).HasMaxLength(3).IsRequired();
            b.Property(revision => revision.VatPercent).HasPrecision(9, 4);
            b.Property(revision => revision.CostSubtotal).HasPrecision(18, 4);
            b.Property(revision => revision.BidSubtotal).HasPrecision(18, 4);
            b.Property(revision => revision.VatAmount).HasPrecision(18, 4);
            b.Property(revision => revision.GrandBidTotal).HasPrecision(18, 4);
            b.Property(revision => revision.SourceFileName).HasMaxLength(300).IsRequired();
            b.Property(revision => revision.SourceSha256).HasMaxLength(64).IsRequired();
            b.Property(revision => revision.Note).HasMaxLength(2000);
            b.HasOne(revision => revision.Tender)
                .WithMany(tender => tender.EstimateRevisions)
                .HasForeignKey(revision => revision.TenderId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(revision => new { revision.TenderId, revision.VersionNumber }).IsUnique();
            b.HasIndex(revision => new { revision.TenderId, revision.Status });
            b.HasIndex(revision => revision.SourceSha256);
        });

        modelBuilder.Entity<TenderEstimateLine>(b =>
        {
            b.ToTable("tender_estimate_lines");
            b.HasKey(line => line.Id);
            b.Property(line => line.ItemCode).HasMaxLength(80).IsRequired();
            b.Property(line => line.Description).HasMaxLength(500).IsRequired();
            b.Property(line => line.Unit).HasMaxLength(50).IsRequired();
            b.Property(line => line.Quantity).HasPrecision(18, 6);
            b.Property(line => line.UnitCost).HasPrecision(18, 4);
            b.Property(line => line.BidUnitPrice).HasPrecision(18, 4);
            b.Property(line => line.CostAmount).HasPrecision(18, 4);
            b.Property(line => line.BidAmount).HasPrecision(18, 4);
            b.Property(line => line.Note).HasMaxLength(1000);
            b.HasOne(line => line.Revision)
                .WithMany(revision => revision.Lines)
                .HasForeignKey(line => line.RevisionId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(line => new { line.RevisionId, line.ItemCode }).IsUnique();
            b.HasIndex(line => new { line.RevisionId, line.SortOrder });
        });

        modelBuilder.Entity<Survey>(b =>
        {
            b.ToTable("surveys");
            b.HasKey(s => s.Id);
            b.Property(s => s.Code).HasMaxLength(40).IsRequired();
            b.HasIndex(s => s.Code).IsUnique();
            b.Property(s => s.Location).HasMaxLength(300).IsRequired();
            b.Property(s => s.ConstructionTypeCode).HasMaxLength(80);
            b.Property(s => s.Note).HasMaxLength(4000);
            b.Property(s => s.DriveSyncStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(s => s.Status).HasConversion<string>().HasMaxLength(20)
                .HasDefaultValue(SurveyStatus.Planned);
            b.HasOne(s => s.CompletedBy)
                .WithMany()
                .HasForeignKey(s => s.CompletedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(s => s.Status);
            b.Property(s => s.DriveSyncError).HasMaxLength(1000);
            b.Property(s => s.DriveFolderId).HasMaxLength(200);
            b.Property(s => s.DriveFolderLink).HasMaxLength(500);
            b.HasOne(s => s.Surveyor)
                .WithMany()
                .HasForeignKey(s => s.SurveyorUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(s => s.LinkedProject)
                .WithMany()
                .HasForeignKey(s => s.LinkedProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(s => s.LinkedOpportunity)
                .WithMany()
                .HasForeignKey(s => s.LinkedOpportunityId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(s => s.OperationalProject)
                .WithMany()
                .HasForeignKey(s => s.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(s => s.SurveyorUserId);
            b.HasMany(s => s.Participants)
                .WithOne(participant => participant.Survey)
                .HasForeignKey(participant => participant.SurveyId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(s => s.LinkedProjectId);
            b.HasIndex(s => s.LinkedOpportunityId);
            b.HasIndex(s => s.OperationalProjectId);
            b.HasIndex(s => s.SurveyDate);
            b.HasIndex(s => s.DriveSyncStatus);
        });

        modelBuilder.Entity<SurveyParticipant>(b =>
        {
            b.ToTable("survey_participants");
            b.HasKey(participant => new { participant.SurveyId, participant.UserId });
            b.HasOne(participant => participant.User)
                .WithMany()
                .HasForeignKey(participant => participant.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(participant => participant.UserId);
        });

        modelBuilder.Entity<SurveyMedia>(b =>
        {
            b.ToTable("survey_media");
            b.HasKey(m => m.Id);
            b.Property(m => m.OriginalFileName).HasMaxLength(300).IsRequired();
            b.Property(m => m.StoredFileName).HasMaxLength(100).IsRequired();
            b.Property(m => m.ContentType).HasMaxLength(150).IsRequired();
            b.Property(m => m.Extension).HasMaxLength(10).IsRequired();
            b.Property(m => m.Note).HasMaxLength(2000);
            b.Property(m => m.Latitude).HasPrecision(9, 6);
            b.Property(m => m.Longitude).HasPrecision(9, 6);
            b.Property(m => m.RelativePath).HasMaxLength(500).IsRequired();
            b.Property(m => m.DriveFileId).HasMaxLength(200);
            b.Property(m => m.DriveFolderId).HasMaxLength(200);
            b.Property(m => m.DriveFolderLink).HasMaxLength(500);
            b.Property(m => m.SyncStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(m => m.SyncError).HasMaxLength(2000);
            b.HasOne(m => m.Survey)
                .WithMany(s => s.Media)
                .HasForeignKey(m => m.SurveyId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(m => new { m.SurveyId, m.CreatedAt });
            b.HasIndex(m => new { m.SyncStatus, m.NextSyncAttemptAt });
            b.HasIndex(m => m.ClaimToken);
        });

        modelBuilder.Entity<SurveyChecklistResult>(b =>
        {
            b.ToTable("survey_checklist_results");
            b.HasKey(r => r.Id);
            b.Property(r => r.TemplateCode).HasMaxLength(80).IsRequired();
            b.Property(r => r.TemplateTitle).HasMaxLength(300).IsRequired();
            b.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(r => r.Note).HasMaxLength(2000);
            b.HasOne(r => r.Survey)
                .WithMany(s => s.ChecklistResults)
                .HasForeignKey(r => r.SurveyId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(r => new { r.SurveyId, r.TemplateCode }).IsUnique();
            b.HasIndex(r => new { r.SurveyId, r.SortOrder });
        });

        modelBuilder.Entity<SurveySiteCondition>(b =>
        {
            b.ToTable("survey_site_conditions");
            b.HasKey(condition => condition.Id);
            b.Property(condition => condition.Category).HasConversion<string>().HasMaxLength(40);
            b.Property(condition => condition.Code).HasMaxLength(80).IsRequired();
            b.Property(condition => condition.Status).HasConversion<string>().HasMaxLength(40);
            b.Property(condition => condition.NumericValue).HasPrecision(18, 6);
            b.Property(condition => condition.UnitCode).HasMaxLength(20);
            b.Property(condition => condition.ReferenceCode).HasMaxLength(80);
            b.Property(condition => condition.Description).HasMaxLength(1000);
            b.Property(condition => condition.Note).HasMaxLength(2000);
            b.HasOne(condition => condition.Survey)
                .WithMany(survey => survey.SiteConditions)
                .HasForeignKey(condition => condition.SurveyId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(condition => new { condition.SurveyId, condition.Category, condition.Code }).IsUnique();
        });

        modelBuilder.Entity<OperationalProject>(b =>
        {
            b.ToTable("operational_projects");
            b.HasKey(p => p.Id);
            b.Property(p => p.Code).HasMaxLength(40).IsRequired();
            b.HasIndex(p => p.Code).IsUnique();
            b.Property(p => p.Name).HasMaxLength(300).IsRequired();
            b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(p => p.Note).HasMaxLength(4000);
            b.Property(p => p.SiteAddress).HasMaxLength(500);
            b.Property(p => p.ConstructionKind).HasConversion<string>().HasMaxLength(20);
            b.Property(p => p.BusinessSectorCode).HasMaxLength(60);
            b.Property(p => p.SiteAreaM2).HasPrecision(18, 2);
            b.Property(p => p.RowVersion).IsRowVersion();
            b.HasOne(p => p.Customer)
                .WithMany(c => c.OperationalProjects)
                .HasForeignKey(p => p.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(p => p.ProjectManager)
                .WithMany()
                .HasForeignKey(p => p.ProjectManagerUserId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(p => p.FinalProjectBoqRevision)
                .WithMany()
                .HasForeignKey(p => p.FinalProjectBoqRevisionId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(p => p.CustomerId);
            b.HasIndex(p => p.ProjectManagerUserId);
            b.HasIndex(p => p.Status);
            b.HasIndex(p => p.UpdatedAt);
        });

        modelBuilder.Entity<ProjectScheduleRevision>(b =>
        {
            b.ToTable("project_schedule_revisions");
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(item => item.ChangeReason).HasMaxLength(2000);
            b.Property(item => item.ReviewComment).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.ScheduleRevisions)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ApproverUser).WithMany().HasForeignKey(item => item.ApproverUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.SubmittedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ReviewedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.OperationalProjectId, item.Version }).IsUnique();
            b.HasIndex(item => new { item.OperationalProjectId, item.Status });
        });

        modelBuilder.Entity<ProjectScheduleNode>(b =>
        {
            b.ToTable("project_schedule_nodes");
            b.HasKey(item => item.Id);
            b.HasOne(item => item.OperationalProject).WithMany(project => project.ScheduleNodes)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.OperationalProjectId, item.Id }).IsUnique();
        });

        modelBuilder.Entity<ProjectScheduleItem>(b =>
        {
            b.ToTable("project_schedule_items");
            b.Property(item => item.WbsCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.Title).HasMaxLength(300).IsRequired();
            b.Property(item => item.PredecessorsJson).HasMaxLength(8000);
            b.HasOne(item => item.Revision).WithMany(revision => revision.Items)
                .HasForeignKey(item => item.RevisionId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.Node).WithMany().HasForeignKey(item => item.NodeId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ParentNode).WithMany().HasForeignKey(item => item.ParentNodeId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.RevisionId, item.NodeId }).IsUnique();
            b.HasIndex(item => new { item.RevisionId, item.WbsCode }).IsUnique();
            b.ToTable(table => table.HasCheckConstraint(
                "CK_project_schedule_items_planned_dates", "[PlannedEnd] >= [PlannedStart]"));
        });

        RfqModelConfiguration.Configure(modelBuilder);
        VariationOrderModelConfiguration.Configure(modelBuilder);
        ScheduleExtensionModelConfiguration.Configure(modelBuilder);
        ProjectComplaintModelConfiguration.Configure(modelBuilder);
        ProjectClosureModelConfiguration.Configure(modelBuilder);
        ProjectMeetingModelConfiguration.Configure(modelBuilder);
        EquipmentModelConfiguration.Configure(modelBuilder);
        RfiModelConfiguration.Configure(modelBuilder);
        SiteSubmittalModelConfiguration.Configure(modelBuilder);
        MaterialSampleModelConfiguration.Configure(modelBuilder);

        modelBuilder.Entity<ProjectBoqRevision>(b =>
        {
            b.ToTable("project_boq_revisions");
            b.HasKey(item => item.Id);
            b.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.CostTotal).HasPrecision(18, 4);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.TemplateCode).HasMaxLength(50);
            b.Property(item => item.SourceFileName).HasMaxLength(255);
            b.Property(item => item.SourceSha256).HasMaxLength(64);
            b.Property(item => item.SourceWorkbookPath).HasMaxLength(500);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.BoqRevisions)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.UpstreamContract).WithMany()
                .HasForeignKey(item => item.UpstreamContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SourceTenderEstimateRevision).WithMany()
                .HasForeignKey(item => item.SourceTenderEstimateRevisionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SourceContractAppendix).WithMany()
                .HasForeignKey(item => item.SourceContractAppendixId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SourceWorkPackage).WithMany()
                .HasForeignKey(item => item.SourceWorkPackageId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.PreparedBy).WithMany()
                .HasForeignKey(item => item.PreparedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.SubmittedBy).WithMany()
                .HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovedBy).WithMany()
                .HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovalApprover).WithMany()
                .HasForeignKey(item => item.ApprovalApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.Property(item => item.ApprovalCcUserIdsJson).HasMaxLength(1000).IsRequired().HasDefaultValue("[]");
            b.HasOne(item => item.RejectedBy).WithMany()
                .HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.OperationalProjectId, item.RevisionNumber }).IsUnique();
            b.HasIndex(item => item.UpstreamContractId);
            b.HasIndex(item => new { item.OperationalProjectId, item.Status, item.ApprovedAt });
        });

        modelBuilder.Entity<ProjectBoqLine>(b =>
        {
            b.ToTable("project_boq_lines");
            b.HasKey(item => item.Id);
            b.Property(item => item.ItemCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.Description).HasMaxLength(500).IsRequired();
            b.Property(item => item.Unit).HasMaxLength(50).IsRequired();
            b.Property(item => item.ApprovedQuantity).HasPrecision(18, 6);
            b.Property(item => item.BudgetUnitPrice).HasPrecision(18, 4);
            b.Property(item => item.Amount).HasPrecision(18, 4);
            b.HasOne(item => item.ProjectBoqRevision).WithMany(revision => revision.Lines)
                .HasForeignKey(item => item.ProjectBoqRevisionId).OnDelete(DeleteBehavior.Cascade);
            b.Property(item => item.SheetName).HasMaxLength(31);
            b.Property(item => item.Stt).HasMaxLength(30);
            b.Property(item => item.GroupName).HasMaxLength(500);
            b.Property(item => item.CustomerCode).HasMaxLength(80);
            b.Property(item => item.Brand).HasMaxLength(200);
            b.Property(item => item.Note).HasMaxLength(1000);
            b.Property(item => item.WorkCode).HasMaxLength(80);
            b.Property(item => item.MaterialUnitPrice).HasPrecision(18, 4);
            b.Property(item => item.LabourUnitPrice).HasPrecision(18, 4);
            b.Property(item => item.MaterialAmount).HasPrecision(18, 4);
            b.Property(item => item.LabourAmount).HasPrecision(18, 4);
            b.Property(item => item.PlannedMaterial).HasPrecision(18, 4);
            b.Property(item => item.PlannedLabour).HasPrecision(18, 4);
            b.Property(item => item.PlannedMachine).HasPrecision(18, 4);
            b.Ignore(item => item.Detail);
            b.HasIndex(item => new { item.ProjectBoqRevisionId, item.ItemCode }).IsUnique();
            b.HasIndex(item => new { item.ProjectBoqRevisionId, item.SortOrder });
        });

        modelBuilder.Entity<ProjectBoqForecast>(b =>
        {
            b.ToTable("project_boq_forecasts");
            b.HasKey(item => item.Id);
            b.Property(item => item.ItemCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.Unit).HasMaxLength(50).IsRequired();
            b.Property(item => item.Quantity).HasPrecision(18, 6);
            b.Property(item => item.UsedQuantity).HasPrecision(18, 6);
            b.Property(item => item.ApprovedQuantity).HasPrecision(18, 6);
            b.HasOne(item => item.OperationalProject).WithMany()
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.RecordedBy).WithMany()
                .HasForeignKey(item => item.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.OperationalProjectId, item.ItemCode, item.Id });
        });

        modelBuilder.Entity<ProjectBoqSheet>(b =>
        {
            b.ToTable("project_boq_sheets");
            b.HasKey(item => item.Id);
            b.Property(item => item.Name).HasMaxLength(31).IsRequired();
            b.Property(item => item.Total).HasPrecision(18, 4);
            b.HasOne(item => item.ProjectBoqRevision).WithMany(revision => revision.Sheets)
                .HasForeignKey(item => item.ProjectBoqRevisionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.ProjectBoqRevisionId, item.SortOrder });
        });

        modelBuilder.Entity<MaterialRequest>(b =>
        {
            b.ToTable("material_requests");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.ApprovalLimit).HasPrecision(18, 2);
            b.Property(item => item.SubmittedAmount).HasPrecision(24, 4);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.Note).HasMaxLength(2000);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.MaterialRequests)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SiteRequester).WithMany()
                .HasForeignKey(item => item.SiteRequesterUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ResponsibleSiteUser).WithMany()
                .HasForeignKey(item => item.ResponsibleSiteUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.AssignedProcurementUser).WithMany()
                .HasForeignKey(item => item.AssignedProcurementUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovedBy).WithMany()
                .HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RejectedBy).WithMany()
                .HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.OperationalProjectId, item.Code }).IsUnique();
            b.HasIndex(item => new { item.AssignedProcurementUserId, item.FulfilledAt });
        });

        modelBuilder.Entity<MaterialRequestLine>(b =>
        {
            b.ToTable("material_request_lines");
            b.HasKey(item => item.Id);
            b.Property(item => item.RequestedQuantity).HasPrecision(18, 6);
            b.HasOne(item => item.MaterialRequest).WithMany(request => request.Lines)
                .HasForeignKey(item => item.MaterialRequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ProjectBoqLine).WithMany()
                .HasForeignKey(item => item.ProjectBoqLineId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.MaterialRequestId, item.ProjectBoqLineId }).IsUnique();
        });

        modelBuilder.Entity<ContractLine>(b =>
        {
            b.ToTable("contract_lines");
            b.HasKey(item => item.Id);
            b.Property(item => item.Quantity).HasPrecision(18, 6);
            b.Property(item => item.NegotiatedUnitPrice).HasPrecision(18, 4);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.Contract).WithMany()
                .HasForeignKey(item => item.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ProjectBoqLine).WithMany()
                .HasForeignKey(item => item.ProjectBoqLineId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ProcurementOwner).WithMany()
                .HasForeignKey(item => item.ProcurementOwnerUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.ContractId, item.ProjectBoqLineId }).IsUnique();
            b.HasIndex(item => item.ProcurementOwnerUserId);
        });

        modelBuilder.Entity<WarehouseReceipt>(b =>
        {
            b.ToTable("warehouse_receipts");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.ReversalReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.WarehouseReceipts)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ReversalOfReceipt).WithMany()
                .HasForeignKey(item => item.ReversalOfReceiptId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ReceivedBy).WithMany()
                .HasForeignKey(item => item.ReceivedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.PostedBy).WithMany()
                .HasForeignKey(item => item.PostedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.OperationalProjectId, item.Code }).IsUnique();
            b.HasIndex(item => item.ReversalOfReceiptId).IsUnique()
                .HasFilter("[ReversalOfReceiptId] IS NOT NULL");
        });

        modelBuilder.Entity<WarehouseReceiptLine>(b =>
        {
            b.ToTable("warehouse_receipt_lines");
            b.HasKey(item => item.Id);
            b.Property(item => item.ReceivedQuantity).HasPrecision(18, 6);
            b.HasOne(item => item.WarehouseReceipt).WithMany(receipt => receipt.Lines)
                .HasForeignKey(item => item.WarehouseReceiptId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.MaterialRequestLine).WithMany()
                .HasForeignKey(item => item.MaterialRequestLineId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ContractLine).WithMany()
                .HasForeignKey(item => item.ContractLineId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.WarehouseReceiptId, item.MaterialRequestLineId }).IsUnique();
        });

        modelBuilder.Entity<WarehouseIssue>(b =>
        {
            b.ToTable("warehouse_issues");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.WorkItemCode).HasMaxLength(100);
            b.Property(item => item.ReversalReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.WarehouseIssues)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ReversalOfIssue).WithMany()
                .HasForeignKey(item => item.ReversalOfIssueId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ResponsibleSiteUser).WithMany()
                .HasForeignKey(item => item.ResponsibleSiteUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.IssuedBy).WithMany()
                .HasForeignKey(item => item.IssuedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.PostedBy).WithMany()
                .HasForeignKey(item => item.PostedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.OperationalProjectId, item.Code }).IsUnique();
            b.HasIndex(item => item.ReversalOfIssueId).IsUnique()
                .HasFilter("[ReversalOfIssueId] IS NOT NULL");
            b.HasIndex(item => new { item.ResponsibleSiteUserId, item.PostedAt, item.Status });
        });

        modelBuilder.Entity<WarehouseIssueLine>(b =>
        {
            b.ToTable("warehouse_issue_lines");
            b.HasKey(item => item.Id);
            b.Property(item => item.IssuedQuantity).HasPrecision(18, 6);
            b.HasOne(item => item.WarehouseIssue).WithMany(issue => issue.Lines)
                .HasForeignKey(item => item.WarehouseIssueId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ProjectBoqLine).WithMany()
                .HasForeignKey(item => item.ProjectBoqLineId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.WarehouseIssueId, item.ProjectBoqLineId }).IsUnique();
        });

        modelBuilder.Entity<MaterialAlert>(b =>
        {
            b.ToTable("material_alerts");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.Type).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.Severity).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.ItemCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.Description).HasMaxLength(500).IsRequired();
            b.Property(item => item.Unit).HasMaxLength(50).IsRequired();
            b.Property(item => item.BoqAllowance).HasPrecision(18, 6);
            b.Property(item => item.RequiredQuantity).HasPrecision(18, 6);
            b.Property(item => item.ReceivedQuantity).HasPrecision(18, 6);
            b.Property(item => item.IssuedQuantity).HasPrecision(18, 6);
            b.Property(item => item.OnHandQuantity).HasPrecision(18, 6);
            b.Property(item => item.VarianceQuantity).HasPrecision(18, 6);
            b.Property(item => item.SourceEntityType).HasMaxLength(80).IsRequired();
            b.Property(item => item.AcknowledgementNote).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.MaterialAlerts)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ProjectBoqLine).WithMany()
                .HasForeignKey(item => item.ProjectBoqLineId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(item => item.AssignedToUser).WithMany()
                .HasForeignKey(item => item.AssignedToUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.AcknowledgedBy).WithMany()
                .HasForeignKey(item => item.AcknowledgedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.OperationalProjectId, item.Code }).IsUnique();
            b.HasIndex(item => new { item.OperationalProjectId, item.Type, item.ItemCode }).IsUnique();
            b.HasIndex(item => new { item.OperationalProjectId, item.Status, item.Severity });
            b.HasIndex(item => new { item.AssignedToUserId, item.Status });
        });

        modelBuilder.Entity<MaterialAlertEvent>(b =>
        {
            b.ToTable("material_alert_events");
            b.HasKey(item => item.Id);
            b.Property(item => item.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.FromStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.ToStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.Reason).HasMaxLength(2000);
            b.Property(item => item.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(item => item.MaterialAlert).WithMany(alert => alert.Events)
                .HasForeignKey(item => item.MaterialAlertId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ChangedBy).WithMany()
                .HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.MaterialAlertId, item.ChangedAt });
        });

        modelBuilder.Entity<VendorRating>(b =>
        {
            b.ToTable("vendor_ratings");
            b.HasKey(item => item.Id);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.QualityScore).HasPrecision(5, 2);
            b.Property(item => item.ScheduleScore).HasPrecision(5, 2);
            b.Property(item => item.CostScore).HasPrecision(5, 2);
            b.Property(item => item.HseScore).HasPrecision(5, 2);
            b.Property(item => item.OverallScore).HasPrecision(5, 2);
            b.Property(item => item.Comments).HasMaxLength(4000);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany(project => project.VendorRatings)
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.Contract).WithMany()
                .HasForeignKey(item => item.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.Vendor).WithMany()
                .HasForeignKey(item => item.VendorId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ProcurementOwner).WithMany()
                .HasForeignKey(item => item.ProcurementOwnerUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.PreparedBy).WithMany()
                .HasForeignKey(item => item.PreparedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovedBy).WithMany()
                .HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RejectedBy).WithMany()
                .HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.SupersedesVendorRating).WithMany()
                .HasForeignKey(item => item.SupersedesVendorRatingId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.ContractId, item.VersionNumber }).IsUnique();
            b.HasIndex(item => item.ContractId).IsUnique().HasFilter("[Status] = 'Approved'");
            b.HasIndex(item => new { item.ProcurementOwnerUserId, item.ApprovedAt, item.Status });
        });

        modelBuilder.Entity<ContractReceipt>(b =>
        {
            b.ToTable("contract_receipts");
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.Property(x => x.ExchangeRateToVnd).HasPrecision(18, 6);
            b.Property(x => x.Currency).HasMaxLength(3);
            b.Property(x => x.Reference).HasMaxLength(100);
            b.Property(x => x.Note).HasMaxLength(500);
            b.Property(x => x.ReversalReason).HasMaxLength(500);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.Milestone).WithMany(x => x.Receipts)
                .HasForeignKey(x => x.ContractPaymentMilestoneId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.VerifiedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReversedByUserId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<ProjectCashOpening>(b =>
        {
            b.ToTable("project_cash_openings");
            b.HasIndex(x => x.OperationalProjectId).IsUnique();
            b.Property(x => x.AmountVnd).HasPrecision(18, 2);
            b.Property(x => x.Note).HasMaxLength(500);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<OperationalProject>().WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<PaymentRequest>(b =>
        {
            b.ToTable("payment_requests");
            b.Property(x => x.ExchangeRateToVnd).HasPrecision(18, 6);
            b.Property(x => x.ReversalReason).HasMaxLength(500);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReversedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.SupplierInvoiceNumber).HasMaxLength(120).IsRequired();
            b.Property(item => item.InvoiceAmount).HasPrecision(18, 2);
            b.Property(item => item.FineDeduction).HasPrecision(18, 2).HasDefaultValue(0m);
            b.Property(item => item.FineReductionReason).HasMaxLength(2000);
            b.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.IsSiteRequest).HasDefaultValue(false);
            b.Property(item => item.RevisionNumber).HasDefaultValue(1);
            b.Property(item => item.RevisionHistoryJson).HasColumnType("nvarchar(max)").HasDefaultValue("[]");
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.Contract).WithMany().HasForeignKey(item => item.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.Vendor).WithMany().HasForeignKey(item => item.VendorId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ContractPaymentMilestone).WithMany().HasForeignKey(item => item.ContractPaymentMilestoneId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ConstructionQsBatch).WithMany().HasForeignKey(item => item.ConstructionQsBatchId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.AssignedAccountant).WithMany().HasForeignKey(item => item.AssignedAccountantUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ValidatedBy).WithMany().HasForeignKey(item => item.ValidatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovedBy).WithMany().HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.PaidBy).WithMany().HasForeignKey(item => item.PaidByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RejectedBy).WithMany().HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.CancelledBy).WithMany().HasForeignKey(item => item.CancelledByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.Code).IsUnique();
            b.HasIndex(item => new { item.VendorId, item.SupplierInvoiceNumber }).IsUnique()
                .HasFilter("[Status] <> 'Reversed'");
            b.HasIndex(item => item.ConstructionQsBatchId);
            b.HasIndex(item => new { item.AssignedAccountantUserId, item.PaidAt, item.Status });
        });

        modelBuilder.Entity<PaymentBatch>(b =>
        {
            b.ToTable("payment_batches");
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.Approver).WithMany().HasForeignKey(item => item.ApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.CutoffDate).IsUnique();
        });

        modelBuilder.Entity<PaymentBatchItem>(b =>
        {
            b.ToTable("payment_batch_items");
            b.Property(item => item.ProjectCode).HasMaxLength(60).IsRequired();
            b.Property(item => item.ProjectName).HasMaxLength(300).IsRequired();
            b.Property(item => item.VendorName).HasMaxLength(300).IsRequired();
            b.Property(item => item.ContractNumber).HasMaxLength(120).IsRequired();
            b.Property(item => item.SupplierInvoiceNumber).HasMaxLength(120).IsRequired();
            b.Property(item => item.Amount).HasPrecision(18, 2);
            b.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            b.Property(item => item.Decision).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.HasOne(item => item.PaymentBatch).WithMany(batch => batch.Items)
                .HasForeignKey(item => item.PaymentBatchId).OnDelete(DeleteBehavior.Cascade);
            // Like the request's events: a hard-deleted contract takes its unpaid requests and their run lines.
            b.HasOne(item => item.PaymentRequest).WithMany()
                .HasForeignKey(item => item.PaymentRequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.PaymentRequestId, item.RevisionNumber }).IsUnique();
        });

        modelBuilder.Entity<PaymentRequestAttachment>(b =>
        {
            b.ToTable("payment_request_attachments");
            b.HasKey(item => item.Id);
            b.Property(item => item.FileName).HasMaxLength(260).IsRequired();
            b.Property(item => item.FilePath).HasMaxLength(500).IsRequired();
            b.HasOne(item => item.PaymentRequest).WithMany(request => request.Attachments)
                .HasForeignKey(item => item.PaymentRequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ProjectDocument).WithMany()
                .HasForeignKey(item => item.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.PaymentRequestId, item.FilePath }).IsUnique()
                .HasFilter("[ProjectDocumentId] IS NULL");
            b.HasIndex(item => new { item.PaymentRequestId, item.ProjectDocumentId }).IsUnique()
                .HasFilter("[ProjectDocumentId] IS NOT NULL");
            b.HasIndex(item => new { item.PaymentRequestId, item.RetryKey }).IsUnique()
                .HasFilter("[RetryKey] IS NOT NULL");
        });

        modelBuilder.Entity<PaymentRequestEvent>(b =>
        {
            b.ToTable("payment_request_events");
            b.HasKey(item => item.Id);
            b.Property(item => item.FromStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.ToStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.Reason).HasMaxLength(2000);
            b.HasOne(item => item.PaymentRequest).WithMany(request => request.Events)
                .HasForeignKey(item => item.PaymentRequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ChangedByUser).WithMany()
                .HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.PaymentRequestId, item.ChangedAt });
        });

        ConfigureLoans(modelBuilder);

        modelBuilder.Entity<AccountingPeriod>(b =>
        {
            b.ToTable("accounting_periods");
            b.HasKey(item => item.Id);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.CloseReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.ClosingBy).WithMany().HasForeignKey(item => item.ClosingByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.Year, item.Month }).IsUnique();
        });

        modelBuilder.Entity<AccountingCorrection>(b =>
        {
            b.ToTable("accounting_corrections");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.SourceEntityType).HasMaxLength(100).IsRequired();
            b.Property(item => item.ReasonCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.OriginalValue).HasPrecision(18, 2);
            b.Property(item => item.CorrectedValue).HasPrecision(18, 2);
            b.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            b.Property(item => item.Note).HasMaxLength(4000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany().HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.AccountingPeriod).WithMany(period => period.Corrections).HasForeignKey(item => item.AccountingPeriodId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ResponsibleAccountant).WithMany().HasForeignKey(item => item.ResponsibleAccountantUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RecordedBy).WithMany().HasForeignKey(item => item.RecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovedBy).WithMany().HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RejectedBy).WithMany().HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ReversedBy).WithMany().HasForeignKey(item => item.ReversedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ReversalOfCorrection).WithMany().HasForeignKey(item => item.ReversalOfCorrectionId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.Code).IsUnique();
            b.HasIndex(item => item.ReversalOfCorrectionId).IsUnique().HasFilter("[ReversalOfCorrectionId] IS NOT NULL");
            b.HasIndex(item => new { item.ResponsibleAccountantUserId, item.ApprovedAt, item.Status });
            b.HasIndex(item => new { item.SourceEntityType, item.SourceEntityId });
        });

        modelBuilder.Entity<ConstructionPreparation>(b =>
        {
            b.ToTable("construction_preparations"); b.HasKey(x => x.Id);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.WbsBaselineReference).HasMaxLength(500).IsRequired();
            b.Property(x => x.ScheduleBaselineReference).HasMaxLength(500).IsRequired();
            b.Property(x => x.SCurveBaselineReference).HasMaxLength(500).IsRequired();
            b.Property(x => x.BchOrganizationReference).HasMaxLength(500).IsRequired();
            b.Property(x => x.ResourcePlanReference).HasMaxLength(500).IsRequired();
            b.Property(x => x.BudgetBaselineReference).HasMaxLength(500).IsRequired();
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.WbsBaselineDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.ScheduleBaselineDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.SCurveBaselineDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.BchOrganizationDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.ResourcePlanDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.BudgetBaselineDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.SiteHandoverDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.MethodStatementDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.HsePlanDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.QualityPlanDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.OperationalProjectId, x.Version }).IsUnique();
        });

        modelBuilder.Entity<ConstructionPreparationChange>(b =>
        {
            b.ToTable("construction_preparation_changes");
            b.Property(x => x.Status).HasMaxLength(30);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.Property(x => x.DecisionNote).HasMaxLength(2000);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.BasePreparation).WithMany().HasForeignKey(x => x.BasePreparationId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<VariationOrder>().WithMany().HasForeignKey(x => x.VariationOrderId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OperationalProjectId).IsUnique()
                .HasFilter("[Status] = 'PendingApproval'");
        });

        modelBuilder.Entity<ConstructionResourceRequest>(b =>
        {
            b.ToTable("construction_resource_requests"); b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(60).IsRequired(); b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30); b.Property(x => x.HandoffStatus).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.WbsCode).HasMaxLength(100).IsRequired(); b.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
            b.Property(x => x.CmDecisionReason).HasMaxLength(2000); b.Property(x => x.HandoffEntityType).HasMaxLength(100);
            b.Property(x => x.ApprovalLimit).HasPrecision(18, 2);
            b.Property(x => x.SubmittedAmount).HasPrecision(24, 4);
            b.HasOne(x => x.ProcurementContract).WithMany().HasForeignKey(x => x.ProcurementContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.SupplyDocument).WithMany().HasForeignKey(x => x.SupplyDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SuppliedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ProjectScheduleNode).WithMany().HasForeignKey(x => x.ProjectScheduleNodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.OperationalProjectId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.OperationalProjectId, x.Status });
            b.HasIndex(x => x.ProjectScheduleNodeId);
        });

        modelBuilder.Entity<ConstructionResourceRequestLine>(b =>
        {
            b.ToTable("construction_resource_request_lines");
            b.Property(x => x.Quantity).HasPrecision(18, 6);
            b.Property(x => x.Unit).HasMaxLength(50).IsRequired();
            b.Property(x => x.Location).HasMaxLength(300);
            b.Property(x => x.Note).HasMaxLength(2000);
            b.HasOne(x => x.Request).WithMany(x => x.Lines)
                .HasForeignKey(x => x.ConstructionResourceRequestId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ProjectBoqLine).WithMany()
                .HasForeignKey(x => x.ProjectBoqLineId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ConstructionResourceHandoffEvent>(b =>
        {
            b.ToTable("construction_resource_handoff_events");
            b.HasKey(x => x.Id);
            b.HasOne(x => x.ConstructionResourceRequest).WithMany(x => x.HandoffEvents)
                .HasForeignKey(x => x.ConstructionResourceRequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.ConstructionResourceRequestId, x.CreatedAt });
        });

        modelBuilder.Entity<QaQcTemplate>(b =>
        {
            b.ToTable("qa_qc_templates"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(60).IsRequired();
            b.Property(x => x.NameVi).HasMaxLength(200).IsRequired(); b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.NameZh).HasMaxLength(200).IsRequired(); b.Property(x => x.NameJa).HasMaxLength(200).IsRequired();
            b.Property(x => x.RowVersion).IsRowVersion(); b.HasIndex(x => new { x.Code, x.Version }).IsUnique();
        });
        modelBuilder.Entity<ProjectRequiredQaQcTemplate>(b =>
        {
            b.ToTable("project_required_qa_qc_templates"); b.HasKey(x => x.Id);
            b.Property(x => x.TemplateCode).HasMaxLength(60).IsRequired();
            b.Property(x => x.NotApplicableReason).HasMaxLength(2000);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.QaQcTemplate).WithMany().HasForeignKey(x => x.QaQcTemplateId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<OperationalProject>().WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.OperationalProjectId, x.TemplateCode }).IsUnique();
        });
        modelBuilder.Entity<QaQcDossier>(b =>
        {
            b.ToTable("qa_qc_dossiers"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(60).IsRequired();
            b.Property(x => x.WbsCode).HasMaxLength(100).IsRequired(); b.Property(x => x.Title).HasMaxLength(300).IsRequired();
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30); b.Property(x => x.CmDecisionReason).HasMaxLength(2000);
            b.Property(x => x.RowVersion).IsRowVersion(); b.HasOne(x => x.QaQcTemplate).WithMany().HasForeignKey(x => x.QaQcTemplateId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<OperationalProject>().WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<IfcRelease>().WithMany().HasForeignKey(x => x.IfcReleaseId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ProjectScheduleNode).WithMany().HasForeignKey(x => x.ProjectScheduleNodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.OperationalProjectId, x.Code }).IsUnique();
            b.HasIndex(x => x.ProjectScheduleNodeId);
        });
        modelBuilder.Entity<QaQcDossierReview>(b =>
        {
            b.ToTable("qa_qc_dossier_reviews"); b.HasKey(x => x.Id);
            b.Property(x => x.Action).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Comment).HasMaxLength(2000);
            b.HasOne(x => x.QaQcDossier).WithMany(x => x.Reviews).HasForeignKey(x => x.QaQcDossierId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.QaQcDossierId);
        });
        modelBuilder.Entity<QaQcDossierEvidence>(b =>
        {
            b.ToTable("qa_qc_dossier_evidence"); b.HasKey(x => new { x.QaQcDossierId, x.ProjectDocumentId });
            b.Property(x => x.EvidenceType).HasConversion<string>().HasMaxLength(30);
            b.HasOne(x => x.QaQcDossier).WithMany(x => x.Evidence).HasForeignKey(x => x.QaQcDossierId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.ProjectDocument).WithMany().HasForeignKey(x => x.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ConstructionQuantityPlan>(b =>
        {
            b.ToTable("construction_quantity_plans");
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Reason).HasMaxLength(500);
            b.Property(x => x.DecisionNote).HasMaxLength(500);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            // Real keys so a user who wrote or approved a plan cannot be hard-deleted.
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.DecidedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.OperationalProjectId, x.ContractId, x.Version }).IsUnique();
        });
        modelBuilder.Entity<ConstructionQuantityPlanLine>(b =>
        {
            b.ToTable("construction_quantity_plan_lines");
            b.Property(x => x.ItemCode).HasMaxLength(80);
            // Binary, so units such as m2 and m² stay two keys as they do in code.
            var unit = b.Property(x => x.Unit).HasMaxLength(50);
            // SQLite, used by tests, has no SQL Server collations and already compares bytes.
            if (Database.IsSqlServer()) unit.UseCollation("Latin1_General_100_BIN2");
            b.Property(x => x.Quantity).HasPrecision(18, 6);
            b.HasOne(x => x.ConstructionQuantityPlan).WithMany(x => x.Lines)
                .HasForeignKey(x => x.ConstructionQuantityPlanId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.ConstructionQuantityPlanId, x.ItemCode, x.Unit, x.Month }).IsUnique();
        });
        modelBuilder.Entity<ConstructionQsBatch>(b =>
        {
            b.ToTable("construction_qs_batches"); b.HasKey(x => x.Id); b.Property(x => x.Code).HasMaxLength(60).IsRequired();
            b.Property(x => x.Direction).HasConversion<string>().HasMaxLength(20); b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.AdjustmentKind).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.RecordState).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.WbsCode).HasMaxLength(100).IsRequired(); b.Property(x => x.CertifiedAmount).HasPrecision(18, 2);
            b.Property(x => x.Description).HasMaxLength(2000).IsRequired(); b.Property(x => x.CmDecisionReason).HasMaxLength(2000);
            b.Property(x => x.RowVersion).IsRowVersion(); b.HasOne<OperationalProject>().WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ProjectScheduleNode).WithMany().HasForeignKey(x => x.ProjectScheduleNodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Contract>().WithMany().HasForeignKey(x => x.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectBoqRevision>().WithMany().HasForeignKey(x => x.ProjectBoqRevisionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ContractAppendix>().WithMany().HasForeignKey(x => x.ContractAppendixId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ContractPaymentMilestone>().WithMany().HasForeignKey(x => x.ContractPaymentMilestoneId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ConstructionQsBatch>().WithMany().HasForeignKey(x => x.SupersedesBatchId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ConstructionQsBatch>().WithMany().HasForeignKey(x => x.ReversesBatchId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.OperationalProjectId, x.Code }).IsUnique();
            b.HasIndex(x => x.ProjectScheduleNodeId);
            b.HasIndex(x => x.SupersedesBatchId).IsUnique().HasFilter("[SupersedesBatchId] IS NOT NULL AND [IsActiveLineage] = CAST(1 AS bit)");
            b.HasIndex(x => x.ReversesBatchId).IsUnique().HasFilter("[ReversesBatchId] IS NOT NULL AND [IsActiveLineage] = CAST(1 AS bit)");
            b.ToTable(table => table.HasCheckConstraint("CK_construction_qs_batches_adjustment_link",
                "([AdjustmentKind] = 'Original' AND [SupersedesBatchId] IS NULL AND [ReversesBatchId] IS NULL) OR " +
                "([AdjustmentKind] = 'SupersedingCorrection' AND [SupersedesBatchId] IS NOT NULL AND [ReversesBatchId] IS NULL) OR " +
                "([AdjustmentKind] = 'Reversal' AND [SupersedesBatchId] IS NULL AND [ReversesBatchId] IS NOT NULL)"));
        });
        modelBuilder.Entity<ConstructionQsBatchLine>(b =>
        {
            b.ToTable("construction_qs_batch_lines"); b.HasKey(x => x.Id); b.Property(x => x.ItemCode).HasMaxLength(80).IsRequired();
            b.Property(x => x.Description).HasMaxLength(500).IsRequired(); b.Property(x => x.Unit).HasMaxLength(50).IsRequired();
            b.Property(x => x.Quantity).HasPrecision(18, 6); b.Property(x => x.UnitPrice).HasPrecision(18, 4); b.Property(x => x.Amount).HasPrecision(18, 4);
            b.Property(x => x.PendingVoQuantity).HasPrecision(18, 6);
            b.HasOne(x => x.ConstructionQsBatch).WithMany(x => x.Lines).HasForeignKey(x => x.ConstructionQsBatchId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ConstructionQsBatchEvidence>(b =>
        {
            b.ToTable("construction_qs_batch_evidence"); b.HasKey(x => new { x.ConstructionQsBatchId, x.ProjectDocumentId });
            b.HasOne(x => x.ConstructionQsBatch).WithMany(x => x.Evidence).HasForeignKey(x => x.ConstructionQsBatchId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.ProjectDocument).WithMany().HasForeignKey(x => x.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProjectDocument>(b =>
        {
            b.ToTable("project_documents");
            b.HasKey(d => d.Id);
            b.Property(d => d.Category).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.SourceModule).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.SourceType).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.SourceEntityType).HasMaxLength(100);
            b.Property(d => d.SourceSlot).HasMaxLength(100);
            b.Property(d => d.LocalPath).HasMaxLength(500).IsRequired();
            b.Property(d => d.OriginalFileName).HasMaxLength(260).IsRequired();
            b.Property(d => d.ContentType).HasMaxLength(150).IsRequired();
            b.Property(d => d.Sha256).HasMaxLength(64).IsRequired();
            b.Property(d => d.Origin).HasConversion<string>().HasMaxLength(20);
            b.Property(d => d.DesiredOperation).HasConversion<string>().HasMaxLength(20);
            b.Property(d => d.SyncStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(d => d.SyncError).HasMaxLength(500);
            b.Property(d => d.DriveFileId).HasMaxLength(200);
            b.Property(d => d.DriveFolderId).HasMaxLength(200);
            b.Property(d => d.DriveWebViewLink).HasMaxLength(1000);
            b.Property(d => d.DriveVersion).HasMaxLength(100);
            b.Property(d => d.UnsupportedReason).HasMaxLength(500);
            b.Property(d => d.ConflictObservedDriveFileId).HasMaxLength(200);
            b.Property(d => d.ConflictObservedDriveVersion).HasMaxLength(100);
            b.Property(d => d.ConflictState).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.RowVersion).IsRowVersion();
            b.HasOne(d => d.OperationalProject).WithMany(p => p.Documents)
                .HasForeignKey(d => d.OperationalProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(d => d.ConflictWithDocument).WithMany()
                .HasForeignKey(d => d.ConflictWithDocumentId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(d => new { d.OperationalProjectId, d.Category, d.UpdatedAt });
            b.HasIndex(d => new { d.SyncStatus, d.NextSyncAttemptAt });
            b.HasIndex(d => d.ClaimToken);
            b.HasIndex(d => d.DriveFileId).IsUnique().HasFilter("[DriveFileId] IS NOT NULL");
            b.HasIndex(d => new { d.OperationalProjectId, d.SourceModule, d.SourceEntityType, d.SourceSlot, d.SourceRecordId, d.LocalPath })
                .IsUnique().HasFilter("[SourceRecordId] IS NOT NULL");
            b.HasIndex(d => new { d.ConflictWithDocumentId, d.ConflictObservedDriveFileId, d.ConflictObservedDriveVersion })
                .IsUnique().HasFilter("[ConflictWithDocumentId] IS NOT NULL AND [ConflictObservedDriveFileId] IS NOT NULL AND [ConflictObservedDriveVersion] IS NOT NULL");
        });

        modelBuilder.Entity<ProjectDriveFolder>(b =>
        {
            b.ToTable("project_drive_folders");
            b.HasKey(f => f.Id);
            b.Property(f => f.Category).HasConversion<string>().HasMaxLength(30);
            b.Property(f => f.DriveFolderId).HasMaxLength(200).IsRequired();
            b.Property(f => f.DriveWebViewLink).HasMaxLength(1000);
            b.Property(f => f.RowVersion).IsRowVersion();
            b.HasOne(f => f.OperationalProject).WithMany(p => p.DriveFolders)
                .HasForeignKey(f => f.OperationalProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(f => new { f.OperationalProjectId, f.Category }).IsUnique();
            b.HasIndex(f => f.DriveFolderId).IsUnique();
            b.HasIndex(f => f.ReconciliationClaimExpiresAt);
        });

        modelBuilder.Entity<OperationalProjectCodeChange>(b =>
        {
            b.ToTable("operational_project_code_changes");
            b.HasKey(x => x.Id);
            b.Property(x => x.OldCode).HasMaxLength(40).IsRequired();
            b.Property(x => x.NewCode).HasMaxLength(40).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            b.Property(x => x.DriveRenameStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.DriveRenameError).HasMaxLength(1000);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.OperationalProject).WithMany(x => x.CodeChanges)
                .HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.DriveRenameStatus, x.NextDriveRenameAttemptAt });
            b.HasIndex(x => new { x.OperationalProjectId, x.ChangedAt });
        });

        modelBuilder.Entity<ProjectDriveAccessGrant>(b =>
        {
            b.ToTable("project_drive_access_grants");
            b.HasKey(g => g.Id);
            b.Property(g => g.ProjectCode).HasMaxLength(40).IsRequired();
            b.Property(g => g.ProjectName).HasMaxLength(300).IsRequired();
            b.Property(g => g.UserName).HasMaxLength(200).IsRequired();
            b.Property(g => g.Category).HasConversion<string>().HasMaxLength(30);
            b.Property(g => g.DriveFolderId).HasMaxLength(200).IsRequired();
            b.Property(g => g.Email).HasMaxLength(150).IsRequired();
            b.Property(g => g.PermissionId).HasMaxLength(128);
            b.Property(g => g.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(g => g.Error).HasMaxLength(64);
            b.Property(g => g.RowVersion).IsRowVersion();
            b.HasIndex(g => new { g.DriveFolderId, g.UserId, g.Email }).IsUnique();
            b.HasIndex(g => g.NextAttemptAt);
            b.HasIndex(g => g.OperationalProjectId);
            b.HasIndex(g => g.UserId);
        });

        modelBuilder.Entity<GoogleDriveCredential>(b =>
        {
            b.ToTable("google_drive_credentials");
            b.HasKey(credential => credential.Id);
            b.Property(credential => credential.Id).UseIdentityColumn();
            b.Property(credential => credential.ClientId).HasMaxLength(255).IsRequired();
            b.Property(credential => credential.ProtectedClientSecret).HasMaxLength(4000);
            b.Property(credential => credential.ProtectedRefreshToken).HasMaxLength(4000);
            b.Property(credential => credential.OAuthRedirectUri).HasMaxLength(2048).IsRequired();
            b.Property(credential => credential.FrontendReturnUrl).HasMaxLength(2048).IsRequired();
            b.Property(credential => credential.RootFolderId).HasMaxLength(200).IsRequired();
            b.Property(credential => credential.InstanceId).HasMaxLength(100).IsRequired();
            b.Property(credential => credential.ApplicationName).HasMaxLength(100).IsRequired();
            b.Property(credential => credential.SurveyMediaFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.CrmPreDesignFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.DesignConceptFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.DesignBasicFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.DesignShopDrawingFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.LegalPermitsFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.ConstructionAcceptanceFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.ProcurementFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.FinanceContractsFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.DesignIfcFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.ConstructionPreparationFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.ConstructionDiaryFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.HseFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.QuantitySurveyFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.FinanceFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.HandoverFolder).HasMaxLength(500).IsRequired();
            b.Property(credential => credential.AccountEmail).HasMaxLength(320);
            b.Property(credential => credential.RowVersion).IsRowVersion();
            b.ToTable(table => table.HasCheckConstraint(
                "CK_google_drive_credentials_singleton",
                "[Id] = 1"));
        });

        modelBuilder.Entity<DesignProject>(b =>
        {
            b.ToTable("design_projects");
            b.HasKey(dp => dp.Id);
            b.Property(dp => dp.ProjectCode).HasMaxLength(40).IsRequired();
            b.HasIndex(dp => dp.ProjectCode).IsUnique();
            b.Property(dp => dp.Name).HasMaxLength(300).IsRequired();
            b.Property(dp => dp.Note).HasMaxLength(4000);
            b.Property(dp => dp.ClosedReason).HasMaxLength(1000);
            b.Property(dp => dp.CurrentStage).HasConversion<string>().HasMaxLength(20);
            b.Property(dp => dp.Status).HasConversion<string>().HasMaxLength(20);

            b.HasOne(dp => dp.OperationalProject)
                .WithMany(p => p.DesignProjects)
                .HasForeignKey(dp => dp.OperationalProjectId)
                .OnDelete(DeleteBehavior.SetNull);

            b.HasOne(dp => dp.Customer)
                .WithMany()
                .HasForeignKey(dp => dp.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(dp => dp.Contract)
                .WithMany()
                .HasForeignKey(dp => dp.ContractId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(dp => dp.ProjectManager)
                .WithMany()
                .HasForeignKey(dp => dp.ProjectManagerUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(dp => dp.DesignLead)
                .WithMany()
                .HasForeignKey(dp => dp.DesignLeadUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(dp => dp.CustomerId);
            b.HasIndex(dp => dp.OperationalProjectId);
            b.HasIndex(dp => dp.ContractId).IsUnique().HasFilter("[ContractId] IS NOT NULL");
            b.HasIndex(dp => dp.ProjectManagerUserId);
            b.HasIndex(dp => dp.DesignLeadUserId);
            b.HasIndex(dp => dp.Status);
            b.HasIndex(dp => dp.CurrentStage);
        });

        modelBuilder.Entity<OperationalProjectMember>(b =>
        {
            b.ToTable("operational_project_members");
            b.HasKey(member => member.Id);
            b.Property(member => member.Position).HasMaxLength(150).IsRequired();
            b.Property(member => member.Source).HasMaxLength(30).IsRequired();
            b.Property(member => member.SourceReference).HasMaxLength(200);
            b.Property(member => member.RowVersion).IsRowVersion();
            b.HasOne(member => member.OperationalProject).WithMany(project => project.TeamMembers)
                .HasForeignKey(member => member.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(member => member.User).WithMany().HasForeignKey(member => member.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(member => member.DesignProject).WithMany().HasForeignKey(member => member.DesignProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(member => member.ReportsToMember).WithMany().HasForeignKey(member => member.ReportsToMemberId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(member => new { member.OperationalProjectId, member.UserId })
                .IsUnique().HasFilter("[EndedAt] IS NULL AND [DesignProjectId] IS NULL");
            b.HasIndex(member => new { member.DesignProjectId, member.UserId })
                .IsUnique().HasFilter("[EndedAt] IS NULL AND [DesignProjectId] IS NOT NULL");
            b.HasIndex(member => member.ReportsToMemberId);
        });

        modelBuilder.Entity<OperationalProjectMemberRole>(b =>
        {
            b.ToTable("operational_project_member_roles");
            b.HasKey(role => role.Id);
            b.Property(role => role.RoleCode).HasConversion<string>().HasMaxLength(50).IsRequired();
            b.Property(role => role.Scope).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(role => role.ScopeValue).HasMaxLength(80);
            b.Property(role => role.Source).HasMaxLength(30).IsRequired();
            b.Property(role => role.SourceReference).HasMaxLength(200);
            b.HasOne(role => role.Member).WithMany(member => member.Roles)
                .HasForeignKey(role => role.MemberId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(role => new { role.MemberId, role.RoleCode, role.Scope, role.ScopeValue })
                .IsUnique().HasFilter("[EndedAt] IS NULL");
        });

        modelBuilder.Entity<DesignProjectMemberPermission>(b =>
        {
            b.ToTable("design_project_member_permissions");
            b.HasKey(permission => permission.Id);
            b.HasOne(permission => permission.Member).WithOne(member => member.DesignPermission)
                .HasForeignKey<DesignProjectMemberPermission>(permission => permission.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(permission => permission.MemberId).IsUnique();
        });

        modelBuilder.Entity<OperationalProjectAssignment>(b =>
        {
            b.ToTable("operational_project_assignments");
            b.HasKey(assignment => assignment.Id);
            b.Property(assignment => assignment.WorkKey).HasMaxLength(120).IsRequired();
            b.Property(assignment => assignment.Title).HasMaxLength(300).IsRequired();
            b.Property(assignment => assignment.Module).HasMaxLength(50).IsRequired();
            b.Property(assignment => assignment.Discipline).HasMaxLength(50);
            b.Property(assignment => assignment.ParallelGroup).HasMaxLength(80);
            b.Property(assignment => assignment.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(assignment => assignment.Note).HasMaxLength(2000);
            b.Property(assignment => assignment.RowVersion).IsRowVersion();
            b.HasOne(assignment => assignment.OperationalProject).WithMany(project => project.TeamAssignments)
                .HasForeignKey(assignment => assignment.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(assignment => assignment.AssigneeMember).WithMany(member => member.Assignments)
                .HasForeignKey(assignment => assignment.AssigneeMemberId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(assignment => assignment.ManagerMember).WithMany()
                .HasForeignKey(assignment => assignment.ManagerMemberId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(assignment => assignment.ParentAssignment).WithMany(parent => parent.Children)
                .HasForeignKey(assignment => assignment.ParentAssignmentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(assignment => assignment.ParentAssignmentId);
            b.HasIndex(assignment => new
            {
                assignment.OperationalProjectId,
                assignment.WorkKey,
                assignment.AssigneeMemberId,
            }).IsUnique().HasFilter("[Status] <> 'Reassigned'");
            b.HasIndex(assignment => assignment.ParallelGroup);
        });

        modelBuilder.Entity<OperationalProjectAssignmentAttachment>(b =>
        {
            b.ToTable("operational_project_assignment_attachments");
            b.HasKey(item => item.Id);
            b.Property(item => item.Path).HasMaxLength(500).IsRequired();
            b.Property(item => item.OriginalFileName).HasMaxLength(255).IsRequired();
            b.Property(item => item.ContentType).HasMaxLength(150).IsRequired();
            b.HasOne(item => item.Assignment).WithMany(assignment => assignment.Attachments)
                .HasForeignKey(item => item.AssignmentId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.AssignmentId, item.DeletedAt });
            b.ToTable(table => table.HasCheckConstraint(
                "CK_operational_project_assignment_attachments_size", "[FileSize] > 0"));
        });

        modelBuilder.Entity<OperationalProjectAssignmentComment>(b =>
        {
            b.ToTable("operational_project_assignment_comments");
            b.HasKey(comment => comment.Id);
            b.Property(comment => comment.Body).HasMaxLength(2000).IsRequired();
            b.HasOne(comment => comment.Assignment).WithMany(assignment => assignment.Comments)
                .HasForeignKey(comment => comment.AssignmentId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(comment => comment.CreatedByUser).WithMany()
                .HasForeignKey(comment => comment.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(comment => new { comment.AssignmentId, comment.CreatedAt });
        });

        modelBuilder.Entity<OperationalProjectTeamHistory>(b =>
        {
            b.ToTable("operational_project_team_history");
            b.HasKey(history => history.Id);
            b.Property(history => history.EntityType).HasMaxLength(30).IsRequired();
            b.Property(history => history.Action).HasMaxLength(30).IsRequired();
            b.Property(history => history.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(history => history.OperationalProject).WithMany()
                .HasForeignKey(history => history.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(history => history.ChangedByUser).WithMany()
                .HasForeignKey(history => history.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(history => new { history.OperationalProjectId, history.ChangedAt });
        });

        modelBuilder.Entity<DepartmentWorkPackage>(b =>
        {
            b.ToTable("department_work_packages");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(40).IsRequired();
            b.Property(item => item.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(item => item.Purpose).HasConversion<string>().HasMaxLength(40).IsRequired();
            b.Property(item => item.Name).HasMaxLength(300).IsRequired();
            b.Property(item => item.Description).HasMaxLength(4000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.OperationalProject).WithMany()
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.Contract).WithMany()
                .HasForeignKey(item => item.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SourceOpportunity).WithMany()
                .HasForeignKey(item => item.SourceOpportunityId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SourceQuote).WithMany()
                .HasForeignKey(item => item.SourceQuoteId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(item => item.SourceTender).WithMany()
                .HasForeignKey(item => item.SourceTenderId).OnDelete(DeleteBehavior.SetNull);
            b.HasOne(item => item.DepartmentRoleGroup).WithMany()
                .HasForeignKey(item => item.DepartmentRoleGroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.LeadUser).WithMany()
                .HasForeignKey(item => item.LeadUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.CreatedByUser).WithMany()
                .HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.Code).IsUnique();
            b.HasIndex(item => new { item.OperationalProjectId, item.DepartmentRoleGroupId, item.Status });
            b.HasIndex(item => new { item.ContractId, item.Status });
            b.HasIndex(item => new { item.Kind, item.DepartmentRoleGroupId, item.Status });
            b.HasIndex(item => new { item.Purpose, item.Status });
            // 007 FR-073: one package holds every company tax task.
            b.HasIndex(item => item.Purpose, "UX_department_work_packages_tax")
                .IsUnique()
                .HasFilter("[Purpose] = 'Tax'");
            b.HasIndex(item => new { item.OperationalProjectId, item.Purpose })
                .IsUnique()
                .HasFilter("[OperationalProjectId] IS NOT NULL AND [Purpose] = 'LegalPermitting'");
            b.HasIndex(item => item.SourceQuoteId);
            b.HasIndex(item => item.SourceTenderId);
            b.HasIndex(item => item.LeadUserId);
            b.ToTable(table =>
            {
                table.HasCheckConstraint("CK_department_work_packages_scope",
                    "([Kind] = 'Project' AND [OperationalProjectId] IS NOT NULL) OR " +
                    "([Kind] = 'Internal' AND [OperationalProjectId] IS NULL AND [ContractId] IS NULL AND [SourceOpportunityId] IS NULL AND [SourceQuoteId] IS NULL AND [SourceTenderId] IS NULL)");
                table.HasCheckConstraint("CK_department_work_packages_dates",
                    "[PlannedStart] IS NULL OR [PlannedEnd] IS NULL OR [PlannedEnd] >= [PlannedStart]");
            });
        });

        modelBuilder.Entity<ProcurementInputPriceOffer>(b =>
        {
            b.ToTable("procurement_input_price_offers");
            b.Property(item => item.SupplierReference).HasMaxLength(120).IsRequired();
            b.Property(item => item.Currency).HasMaxLength(3).IsRequired();
            b.Property(item => item.Note).HasMaxLength(2000);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.WorkPackage).WithMany(item => item.InputPriceOffers)
                .HasForeignKey(item => item.WorkPackageId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.Vendor).WithMany().HasForeignKey(item => item.VendorId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ApprovedByUser).WithMany().HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovalApprover).WithMany().HasForeignKey(item => item.ApprovalApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.Property(item => item.ApprovalCcUserIdsJson).HasMaxLength(1000).IsRequired().HasDefaultValue("[]");
            b.HasOne(item => item.RejectedByUser).WithMany().HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.WorkPackageId, item.SupplierReference, item.VendorId }).IsUnique();
            b.HasIndex(item => new { item.Status, item.ValidUntil });
        });

        modelBuilder.Entity<ProcurementInputPriceLine>(b =>
        {
            b.ToTable("procurement_input_price_lines");
            b.Property(item => item.ItemCode).HasMaxLength(120).IsRequired();
            b.Property(item => item.Description).HasMaxLength(500).IsRequired();
            b.Property(item => item.Unit).HasMaxLength(30).IsRequired();
            b.Property(item => item.Quantity).HasPrecision(18, 6);
            b.Property(item => item.UnitPrice).HasPrecision(18, 4);
            b.Property(item => item.VatPercent).HasPrecision(5, 2);
            b.Property(item => item.Amount).HasPrecision(18, 4);
            b.HasOne(item => item.Offer).WithMany(item => item.Lines).HasForeignKey(item => item.OfferId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.OfferId, item.ItemCode }).IsUnique();
        });

        modelBuilder.Entity<DepartmentFinanceReview>(b =>
        {
            b.ToTable("department_finance_reviews");
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(item => item.Findings).HasMaxLength(4000);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.WorkPackage).WithOne(item => item.FinanceReview)
                .HasForeignKey<DepartmentFinanceReview>(item => item.WorkPackageId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ReviewedByUser).WithMany().HasForeignKey(item => item.ReviewedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ApprovalApprover).WithMany().HasForeignKey(item => item.ApprovalApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.Property(item => item.ApprovalCcUserIdsJson).HasMaxLength(1000).IsRequired().HasDefaultValue("[]");
            b.HasIndex(item => item.WorkPackageId).IsUnique();
        });

        modelBuilder.Entity<ApprovalDelegation>(b =>
        {
            b.ToTable("approval_delegations");
            b.HasKey(item => item.Id);
            b.Property(item => item.RevokedAt).IsConcurrencyToken();
            b.Property(item => item.Sources).HasMaxLength(1000);
            b.Property(item => item.Reason).HasMaxLength(500).IsRequired();
            b.HasOne(item => item.DelegatorUser).WithMany()
                .HasForeignKey(item => item.DelegatorUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.DelegateUser).WithMany()
                .HasForeignKey(item => item.DelegateUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.CreatedByUser).WithMany()
                .HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RevokedByUser).WithMany()
                .HasForeignKey(item => item.RevokedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.DelegateUserId, item.StartDate, item.EndDate });
            b.HasIndex(item => new { item.DelegatorUserId, item.StartDate, item.EndDate });
            b.ToTable(table => table.HasCheckConstraint(
                "CK_approval_delegations_dates", "[EndDate] >= [StartDate]"));
        });

        modelBuilder.Entity<ApprovalDelegationUse>(b =>
        {
            b.ToTable("approval_delegation_uses");
            b.HasKey(item => item.Id);
            b.Property(item => item.Source).HasMaxLength(40).IsRequired();
            b.Property(item => item.Action).HasMaxLength(40).IsRequired();
            b.Property(item => item.RecordCode).HasMaxLength(100);
            b.Property(item => item.RecordTitle).HasMaxLength(300);
            b.Property(item => item.LinkUrl).HasMaxLength(300);
            b.HasOne(item => item.ApprovalDelegation).WithMany(delegation => delegation.Uses)
                .HasForeignKey(item => item.ApprovalDelegationId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.Source, item.RecordId });
        });

        modelBuilder.Entity<DailyWorkReport>(b =>
        {
            b.ToTable("daily_work_reports");
            b.HasKey(item => item.Id);
            b.Property(item => item.Proposals).HasMaxLength(4000);
            b.Property(item => item.TomorrowPlan).HasMaxLength(4000).IsRequired();
            b.Property(item => item.ReviewComment).HasMaxLength(4000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.User).WithMany()
                .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.DepartmentRoleGroup).WithMany()
                .HasForeignKey(item => item.DepartmentRoleGroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ReviewedByUser).WithMany()
                .HasForeignKey(item => item.ReviewedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.UserId, item.ReportDate }).IsUnique();
            b.HasIndex(item => new { item.DepartmentRoleGroupId, item.ReportDate });
        });

        modelBuilder.Entity<DailyWorkReportItem>(b =>
        {
            b.ToTable("daily_work_report_items");
            b.HasKey(item => item.Id);
            b.Property(item => item.SourceType).HasMaxLength(40);
            b.Property(item => item.Title).HasMaxLength(300).IsRequired();
            b.Property(item => item.Note).HasMaxLength(1000);
            b.HasOne(item => item.Report).WithMany(report => report.Items)
                .HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TaskPriorityChange>(b =>
        {
            b.ToTable("task_priority_changes");
            b.HasKey(item => item.Id);
            b.Property(item => item.Source).HasMaxLength(20).IsRequired();
            b.Property(item => item.FromPriority).HasConversion<string>().HasMaxLength(16).IsRequired();
            b.Property(item => item.ToPriority).HasConversion<string>().HasMaxLength(16).IsRequired();
            b.Property(item => item.Reason).HasMaxLength(TaskPriorityRules.MaxReasonLength).IsRequired();
            b.Property(item => item.ChangedByName).HasMaxLength(200).IsRequired();
            b.HasIndex(item => new { item.Source, item.TaskId });
        });

        modelBuilder.Entity<ProjectScheduleOverrun>(b =>
        {
            b.ToTable("project_schedule_overruns");
            b.HasKey(item => item.Id);
            b.Property(item => item.Source).HasMaxLength(20).IsRequired();
            b.Property(item => item.WbsCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.Reason).HasMaxLength(ProjectScheduleOverrun.MaxReasonLength).IsRequired();
            b.Property(item => item.RecordedByName).HasMaxLength(200).IsRequired();
            b.HasOne(item => item.OperationalProject).WithMany().HasForeignKey(item => item.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.Source, item.TaskId });
            b.HasIndex(item => new { item.OperationalProjectId, item.NodeId });
        });

        modelBuilder.Entity<DepartmentWorkTask>(b =>
        {
            b.ToTable("department_work_tasks");
            b.HasKey(item => item.Id);
            b.Property(item => item.WbsCode).HasMaxLength(120).IsRequired();
            b.Property(item => item.Title).HasMaxLength(300).IsRequired();
            b.Property(item => item.Description).HasMaxLength(4000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(item => item.Priority).HasConversion<string>().HasMaxLength(16).IsRequired();
            b.Property(item => item.StatusBeforeDisabled).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.WorkPackage).WithMany(package => package.Tasks)
                .HasForeignKey(item => item.WorkPackageId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ParentTask).WithMany(item => item.Subtasks)
                .HasForeignKey(item => item.ParentTaskId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.ParentTaskId);
            b.HasOne(item => item.DepartmentRoleGroup).WithMany()
                .HasForeignKey(item => item.DepartmentRoleGroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.AssigneeUser).WithMany()
                .HasForeignKey(item => item.AssigneeUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ApproverUser).WithMany()
                .HasForeignKey(item => item.ApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.VerifiedByUser).WithMany()
                .HasForeignKey(item => item.VerifiedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(item => item.DisabledByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.KpiDefinition).WithMany()
                .HasForeignKey(item => item.KpiDefinitionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ProjectScheduleNode).WithMany()
                .HasForeignKey(item => item.ProjectScheduleNodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.SourcePermit).WithMany()
                .HasForeignKey(item => item.SourcePermitId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.SourcePermitId);
            b.Property(item => item.SourceComplaintStep).HasConversion<string>().HasMaxLength(20);
            b.HasOne(item => item.SourceComplaint).WithMany()
                .HasForeignKey(item => item.SourceComplaintId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.SourceComplaintId, item.SourceComplaintStep });
            b.HasOne(item => item.SourceMeetingConclusion).WithMany()
                .HasForeignKey(item => item.SourceMeetingConclusionId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.SourceMeetingConclusionId).IsUnique()
                .HasFilter("[SourceMeetingConclusionId] IS NOT NULL");
            b.HasIndex(item => new { item.WorkPackageId, item.WbsCode }).IsUnique();
            b.HasIndex(item => new { item.WorkPackageId, item.DepartmentRoleGroupId, item.Status });
            b.HasIndex(item => new { item.AssigneeUserId, item.Status, item.PlannedEnd });
            b.HasIndex(item => new { item.KpiDefinitionId, item.VerifiedAt });
            b.HasIndex(item => new { item.Status, item.RestoreUntil, item.DisabledRootTaskId });
            b.ToTable(table =>
            {
                table.HasCheckConstraint("CK_department_work_tasks_dates", "[PlannedEnd] >= [PlannedStart]");
                table.HasCheckConstraint("CK_department_work_tasks_progress", "[ProgressPercent] >= 0 AND [ProgressPercent] <= 100");
                table.HasCheckConstraint("CK_department_work_tasks_approver", "[ApproverUserId] IS NULL OR [ApproverUserId] <> [AssigneeUserId]");
                table.HasCheckConstraint("CK_department_work_tasks_disabled_metadata",
                    "([Status] = 'Disabled' AND [DisabledAt] IS NOT NULL AND [RestoreUntil] IS NOT NULL AND [DisabledByUserId] IS NOT NULL AND [DisabledRootTaskId] IS NOT NULL AND [StatusBeforeDisabled] IS NOT NULL) OR ([Status] <> 'Disabled' AND [DisabledAt] IS NULL AND [RestoreUntil] IS NULL AND [DisabledByUserId] IS NULL AND [DisabledRootTaskId] IS NULL AND [StatusBeforeDisabled] IS NULL)");
            });
        });

        modelBuilder.Entity<DepartmentWorkPackageParticipantGroup>(b =>
        {
            b.ToTable("department_work_package_participant_groups");
            b.HasKey(item => new { item.WorkPackageId, item.RoleGroupId });
            b.HasOne(item => item.WorkPackage).WithMany(package => package.ParticipantGroups)
                .HasForeignKey(item => item.WorkPackageId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.RoleGroup).WithMany()
                .HasForeignKey(item => item.RoleGroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => item.RoleGroupId);
        });

        modelBuilder.Entity<WorkTaskOverdueReminder>(b =>
        {
            b.ToTable("work_task_overdue_reminders");
            b.HasIndex(item => new { item.WorkTaskId, item.PlannedEnd, item.Sequence }).IsUnique();
            b.HasOne(item => item.WorkTask).WithMany()
                .HasForeignKey(item => item.WorkTaskId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DepartmentWorkTaskCc>(b =>
        {
            b.ToTable("department_work_task_cc_users");
            b.HasKey(item => new { item.WorkTaskId, item.UserId });
            b.HasOne(item => item.WorkTask).WithMany(task => task.CcUsers)
                .HasForeignKey(item => item.WorkTaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.User).WithMany()
                .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DepartmentWorkTaskAttachment>(b =>
        {
            b.ToTable("department_work_task_attachments");
            b.HasKey(item => item.Id);
            b.Property(item => item.Path).HasMaxLength(500).IsRequired();
            b.Property(item => item.OriginalFileName).HasMaxLength(255).IsRequired();
            b.Property(item => item.ContentType).HasMaxLength(150).IsRequired();
            b.HasOne(item => item.WorkTask).WithMany(task => task.Attachments)
                .HasForeignKey(item => item.WorkTaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.WorkTaskId, item.DeletedAt });
            b.ToTable(table => table.HasCheckConstraint("CK_department_work_task_attachments_size", "[FileSize] > 0"));
        });

        modelBuilder.Entity<DepartmentWorkTaskDependency>(b =>
        {
            b.ToTable("department_work_task_dependencies");
            b.HasKey(item => new { item.WorkTaskId, item.PredecessorTaskId });
            b.HasOne(item => item.WorkTask).WithMany(task => task.Predecessors)
                .HasForeignKey(item => item.WorkTaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.PredecessorTask).WithMany(task => task.Successors)
                .HasForeignKey(item => item.PredecessorTaskId).OnDelete(DeleteBehavior.NoAction);
            b.ToTable(table => table.HasCheckConstraint(
                "CK_department_work_task_dependencies_not_self", "[WorkTaskId] <> [PredecessorTaskId]"));
        });

        modelBuilder.Entity<DepartmentWorkPackageHistory>(b =>
        {
            b.ToTable("department_work_package_history");
            b.HasKey(item => item.Id);
            b.Property(item => item.EntityType).HasMaxLength(30).IsRequired();
            b.Property(item => item.Action).HasMaxLength(30).IsRequired();
            b.Property(item => item.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(item => item.WorkPackage).WithMany(package => package.History)
                .HasForeignKey(item => item.WorkPackageId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ChangedByUser).WithMany()
                .HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.WorkPackageId, item.ChangedAt });
        });

        modelBuilder.Entity<DesignSchedulePhase>(b =>
        {
            b.ToTable("design_schedule_phases");
            b.HasKey(phase => phase.Id);
            b.Property(phase => phase.Code).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(phase => phase.Status).HasConversion<string>().HasMaxLength(40).IsRequired();
            b.Property(phase => phase.RowVersion).IsRowVersion();
            b.HasOne(phase => phase.OperationalProject).WithMany(project => project.DesignSchedulePhases)
                .HasForeignKey(phase => phase.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(phase => phase.DesignProject).WithMany(project => project.SchedulePhases)
                .HasForeignKey(phase => phase.DesignProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(phase => new { phase.OperationalProjectId, phase.Code });
            b.HasIndex(phase => new { phase.DesignProjectId, phase.Code }).IsUnique();
            b.ToTable(table =>
            {
                table.HasCheckConstraint("CK_design_schedule_phases_planned_dates", "[PlannedEnd] >= [PlannedStart]");
                table.HasCheckConstraint("CK_design_schedule_phases_progress", "[ProgressPercent] >= 0 AND [ProgressPercent] <= 100");
                table.HasCheckConstraint("CK_design_schedule_phases_weight", "[Weight] >= 1 AND [Weight] <= 100");
            });
        });

        modelBuilder.Entity<DesignScheduleTask>(b =>
        {
            b.ToTable("design_schedule_tasks");
            b.HasKey(task => task.Id);
            b.Property(task => task.Code).HasMaxLength(80).IsRequired();
            b.Property(task => task.Name).HasMaxLength(300).IsRequired();
            b.Property(task => task.Description).HasMaxLength(4000);
            b.Property(task => task.DepartmentCode).HasMaxLength(60).IsRequired();
            b.Property(task => task.DisciplineCode).HasMaxLength(50);
            b.Property(task => task.ResourceSummary).HasMaxLength(2000);
            b.Property(task => task.Status).HasConversion<string>().HasMaxLength(40).IsRequired();
            b.Property(task => task.ApprovalStatus).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(task => task.Priority).HasConversion<string>().HasMaxLength(16).IsRequired();
            b.Property(task => task.ReviewComment).HasMaxLength(2000);
            b.Property(task => task.RowVersion).IsRowVersion();
            b.HasOne(task => task.OperationalProject).WithMany(project => project.DesignScheduleTasks)
                .HasForeignKey(task => task.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(task => task.DesignProject).WithMany(project => project.ScheduleTasks)
                .HasForeignKey(task => task.DesignProjectId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(task => task.Phase).WithMany(phase => phase.Tasks)
                .HasForeignKey(task => task.PhaseId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(task => task.AssigneeMember).WithMany()
                .HasForeignKey(task => task.AssigneeMemberId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(task => task.ApproverMember).WithMany()
                .HasForeignKey(task => task.ApproverMemberId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(task => task.Vendor).WithMany()
                .HasForeignKey(task => task.VendorId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(task => task.DownstreamContract).WithMany()
                .HasForeignKey(task => task.DownstreamContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(task => task.ParentTask).WithMany(parent => parent.Children)
                .HasForeignKey(task => task.ParentTaskId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(task => task.ProjectScheduleNode).WithMany()
                .HasForeignKey(task => task.ProjectScheduleNodeId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(task => new { task.OperationalProjectId, task.Code });
            b.HasIndex(task => new { task.DesignProjectId, task.Code }).IsUnique();
            b.HasIndex(task => new { task.OperationalProjectId, task.PhaseId, task.PlannedStart, task.PlannedEnd });
            b.HasIndex(task => new { task.OperationalProjectId, task.AssigneeMemberId });
            b.HasIndex(task => new { task.OperationalProjectId, task.ApproverMemberId, task.ApprovalStatus });
            b.HasIndex(task => task.ParentTaskId);
            b.HasIndex(task => new { task.OperationalProjectId, task.DepartmentCode });
            b.HasIndex(task => new { task.OperationalProjectId, task.DisciplineCode });
            b.HasIndex(task => new { task.OperationalProjectId, task.Status });
            b.HasIndex(task => task.VendorId);
            b.HasIndex(task => task.DownstreamContractId);
            b.ToTable(table =>
            {
                table.HasCheckConstraint("CK_design_schedule_tasks_planned_dates", "[PlannedEnd] >= [PlannedStart]");
                table.HasCheckConstraint("CK_design_schedule_tasks_progress", "[ProgressPercent] >= 0 AND [ProgressPercent] <= 100");
                table.HasCheckConstraint("CK_design_schedule_tasks_weight", "[Weight] >= 1 AND [Weight] <= 100");
                table.HasCheckConstraint("CK_design_schedule_tasks_milestone", "[IsMilestone] = 0 OR [PlannedStart] = [PlannedEnd]");
                table.HasCheckConstraint("CK_design_schedule_tasks_approver", "[ApproverMemberId] <> [AssigneeMemberId]");
            });
        });

        modelBuilder.Entity<DesignScheduleTaskCcMember>(b =>
        {
            b.ToTable("design_schedule_task_cc_members");
            b.HasKey(item => new { item.TaskId, item.MemberId });
            b.HasOne(item => item.Task).WithMany(task => task.CcMembers)
                .HasForeignKey(item => item.TaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.Member).WithMany()
                .HasForeignKey(item => item.MemberId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => item.MemberId);
        });

        modelBuilder.Entity<DesignReview>(b =>
        {
            b.ToTable("design_reviews");
            b.HasKey(item => item.Id);
            b.Property(item => item.Stage).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(item => item.Title).HasMaxLength(300).IsRequired();
            b.Property(item => item.InternalSummary).HasMaxLength(4000);
            b.Property(item => item.InternalReturnReason).HasMaxLength(4000);
            b.Property(item => item.ClientDecisionNote).HasMaxLength(4000);
            b.Property(item => item.ClientDecisionSpeaker).HasMaxLength(200);
            b.Property(item => item.ClientDecisionChannel).HasMaxLength(80);
            b.Property(item => item.ClientDecisionStatedOn).HasColumnType("date");
            b.Property(item => item.ClientDecisionEvidenceSource).HasMaxLength(1000);
            b.Property(item => item.ClientAcceptanceSignedBy).HasMaxLength(200);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.DesignProject).WithMany()
                .HasForeignKey(item => item.DesignProjectId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.DesignManager).WithMany()
                .HasForeignKey(item => item.DesignManagerUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ConceptRevision).WithMany()
                .HasForeignKey(item => item.ConceptRevisionId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ClientAcceptanceDocument).WithMany()
                .HasForeignKey(item => item.ClientAcceptanceDocumentId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.DesignProjectId, item.Stage, item.RevisionNumber }).IsUnique();
            b.HasIndex(item => item.ConceptRevisionId);
            b.HasIndex(item => new { item.DesignProjectId, item.Status });
        });

        modelBuilder.Entity<DesignReviewRecipient>(b =>
        {
            b.ToTable("design_review_recipients");
            b.HasKey(item => new { item.DesignReviewId, item.UserId });
            b.HasOne(item => item.DesignReview).WithMany(review => review.Recipients)
                .HasForeignKey(item => item.DesignReviewId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.User).WithMany()
                .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => item.UserId);
        });

        modelBuilder.Entity<DesignReviewComment>(b =>
        {
            b.ToTable("design_review_comments");
            b.HasKey(item => item.Id);
            b.Property(item => item.Body).HasMaxLength(4000).IsRequired();
            b.HasOne(item => item.DesignReview).WithMany(review => review.Comments)
                .HasForeignKey(item => item.DesignReviewId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.Author).WithMany()
                .HasForeignKey(item => item.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<DesignReviewDocument>().WithMany()
                .HasForeignKey(item => new { item.DesignReviewId, item.ProjectDocumentId })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.DesignReviewId, item.CreatedAt });
        });

        modelBuilder.Entity<DesignReviewDocument>(b =>
        {
            b.ToTable("design_review_documents");
            b.HasKey(item => new { item.DesignReviewId, item.ProjectDocumentId });
            b.HasOne(item => item.DesignReview).WithMany(review => review.Documents)
                .HasForeignKey(item => item.DesignReviewId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ProjectDocument).WithMany()
                .HasForeignKey(item => item.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.Property(item => item.SourceEntityTypeSnapshot).HasMaxLength(100).IsRequired();
            b.Property(item => item.Sha256Snapshot).HasMaxLength(64).IsRequired();
            b.HasIndex(item => item.ProjectDocumentId);
            b.HasIndex(item => new { item.SourceEntityTypeSnapshot, item.SourceRecordIdSnapshot });
        });

        modelBuilder.Entity<DesignScheduleTaskDependency>(b =>
        {
            b.ToTable("design_schedule_task_dependencies");
            b.HasKey(dependency => dependency.Id);
            b.HasOne(dependency => dependency.Task).WithMany(task => task.Predecessors)
                .HasForeignKey(dependency => dependency.TaskId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(dependency => dependency.PredecessorTask).WithMany(task => task.Successors)
                .HasForeignKey(dependency => dependency.PredecessorTaskId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(dependency => new { dependency.TaskId, dependency.PredecessorTaskId }).IsUnique();
            b.HasIndex(dependency => dependency.OperationalProjectId);
            b.ToTable(table => table.HasCheckConstraint(
                "CK_design_schedule_task_dependencies_not_self", "[TaskId] <> [PredecessorTaskId]"));
        });

        modelBuilder.Entity<DesignScheduleHistory>(b =>
        {
            b.ToTable("design_schedule_history");
            b.HasKey(history => history.Id);
            b.Property(history => history.EntityType).HasMaxLength(30).IsRequired();
            b.Property(history => history.Action).HasMaxLength(30).IsRequired();
            b.Property(history => history.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne<DesignProject>().WithMany().HasForeignKey(history => history.DesignProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(history => history.ChangedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(history => new { history.OperationalProjectId, history.ChangedAt });
        });

        modelBuilder.Entity<SeededRootDeletion>(b =>
        {
            b.ToTable("seeded_root_deletions");
            b.HasKey(item => item.Id);
            b.Property(item => item.ResourceType).HasMaxLength(80).IsRequired();
            b.Property(item => item.ResourceKey).HasMaxLength(120).IsRequired();
            b.HasIndex(item => new { item.ResourceType, item.ResourceKey }).IsUnique();
        });

        modelBuilder.Entity<KpiSettings>(b =>
        {
            b.ToTable("kpi_settings");
            b.HasKey(item => item.Id);
            b.Property(item => item.ScoreFloor).HasColumnType("decimal(8,4)");
            b.Property(item => item.ScoreCap).HasColumnType("decimal(8,4)");
            b.Property(item => item.InternalRevisionReasonCodes).HasMaxLength(500).IsRequired();
            b.Property(item => item.PaymentRunCutoffHour).HasDefaultValue(Models.KpiSettings.DefaultPaymentRunCutoffHour);
            b.Property(item => item.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<KpiPosition>(b =>
        {
            b.ToTable("kpi_positions");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(50).IsRequired();
            b.Property(item => item.NameKey).HasMaxLength(160).IsRequired();
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasIndex(item => item.Code).IsUnique();
        });

        modelBuilder.Entity<KpiPositionRole>(b =>
        {
            b.ToTable("kpi_position_roles");
            b.HasKey(item => item.Id);
            b.Property(item => item.RoleCode).HasMaxLength(50).IsRequired();
            b.HasOne(item => item.KpiPosition).WithMany(position => position.Roles)
                .HasForeignKey(item => item.KpiPositionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => item.RoleCode).IsUnique();
        });

        modelBuilder.Entity<KpiManagerCriterion>(b =>
        {
            b.ToTable("kpi_manager_criteria");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(50).IsRequired();
            b.Property(item => item.NameKey).HasMaxLength(160).IsRequired();
            b.Property(item => item.Weight).HasColumnType("decimal(5,4)");
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasIndex(item => item.Code).IsUnique();
        });

        modelBuilder.Entity<KpiManagerReview>(b =>
        {
            b.ToTable("kpi_manager_reviews");
            b.HasKey(item => item.Id);
            b.Property(item => item.Score).HasColumnType("decimal(8,4)");
            b.Property(item => item.CriteriaJson).HasColumnType("nvarchar(max)");
            b.Property(item => item.Comment).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.KpiPeriod).WithOne(period => period.ManagerReview)
                .HasForeignKey<KpiManagerReview>(item => item.KpiPeriodId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ReviewerUser).WithMany()
                .HasForeignKey(item => item.ReviewerUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => item.KpiPeriodId).IsUnique();
        });

        modelBuilder.Entity<KpiDefinition>(b =>
        {
            b.ToTable("kpi_definitions");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(80).IsRequired();
            b.Property(item => item.NameKey).HasMaxLength(160).IsRequired();
            b.Property(item => item.SourceModule).HasMaxLength(30).IsRequired();
            b.Property(item => item.MetricCode).HasMaxLength(100).IsRequired();
            b.Property(item => item.Weight).HasColumnType("decimal(5,4)");
            b.Property(item => item.TargetValue).HasColumnType("decimal(18,4)");
            b.Property(item => item.ZeroScoreValue).HasColumnType("decimal(18,4)");
            b.Property(item => item.MinimumAcceptableScore).HasColumnType("decimal(8,4)");
            b.Property(item => item.TargetDirection).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.KpiPosition).WithMany(position => position.Definitions)
                .HasForeignKey(item => item.KpiPositionId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => item.Code).IsUnique();
            b.HasIndex(item => new { item.KpiPositionId, item.IsActive });
        });

        modelBuilder.Entity<KpiPeriod>(b =>
        {
            b.ToTable("kpi_periods");
            b.HasKey(item => item.Id);
            b.Property(item => item.TimeZoneId).HasMaxLength(80).IsRequired();
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.LockNote).HasMaxLength(1000);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.KpiPosition).WithMany()
                .HasForeignKey(item => item.KpiPositionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.User).WithMany()
                .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.LockedByUser).WithMany()
                .HasForeignKey(item => item.LockedByUserId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(item => new { item.Year, item.Month, item.UserId }).IsUnique();
        });

        modelBuilder.Entity<KpiExclusion>(b =>
        {
            b.ToTable("kpi_exclusions");
            b.HasKey(item => item.Id);
            b.Property(item => item.RecordType).HasMaxLength(60).IsRequired();
            // Copied from many source tables; kept whole, without a length of their own.
            b.Property(item => item.RecordCode).IsRequired();
            b.Property(item => item.RecordName).IsRequired();
            b.Property(item => item.ReasonCode).HasMaxLength(50).IsRequired();
            b.Property(item => item.Note).HasMaxLength(1000).IsRequired();
            b.Property(item => item.DecisionNote).HasMaxLength(1000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.KpiPeriod).WithMany(period => period.Exclusions)
                .HasForeignKey(item => item.KpiPeriodId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.KpiDefinition).WithMany()
                .HasForeignKey(item => item.KpiDefinitionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.RequestedByUser).WithMany()
                .HasForeignKey(item => item.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.DecidedByUser).WithMany()
                .HasForeignKey(item => item.DecidedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.KpiPeriodId, item.KpiDefinitionId, item.Status });
        });

        modelBuilder.Entity<KpiComplaint>(b =>
        {
            b.ToTable("kpi_complaints");
            b.HasKey(item => item.Id);
            b.Property(item => item.Content).HasMaxLength(2000).IsRequired();
            b.Property(item => item.Resolution).HasMaxLength(2000);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.RowVersion).IsRowVersion();
            b.HasOne(item => item.KpiPeriod).WithMany(period => period.Complaints)
                .HasForeignKey(item => item.KpiPeriodId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ResolvedByUser).WithMany()
                .HasForeignKey(item => item.ResolvedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KpiScoreSnapshot>(b =>
        {
            b.ToTable("kpi_score_snapshots");
            b.HasKey(item => item.Id);
            b.Property(item => item.RawValue).HasColumnType("decimal(18,4)");
            b.Property(item => item.DefinitionCode).HasMaxLength(80).IsRequired();
            b.Property(item => item.DefinitionNameKey).HasMaxLength(160).IsRequired();
            b.Property(item => item.SourceModule).HasMaxLength(30).IsRequired();
            b.Property(item => item.MetricCode).HasMaxLength(100).IsRequired();
            b.Property(item => item.DefinitionWeight).HasColumnType("decimal(5,4)");
            b.Property(item => item.TargetValue).HasColumnType("decimal(18,4)");
            b.Property(item => item.ZeroScoreValue).HasColumnType("decimal(18,4)");
            b.Property(item => item.MinimumAcceptableScore).HasColumnType("decimal(8,4)");
            b.Property(item => item.TargetDirection).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.Numerator).HasColumnType("decimal(18,4)");
            b.Property(item => item.Denominator).HasColumnType("decimal(18,4)");
            b.Property(item => item.Score).HasColumnType("decimal(8,4)");
            b.Property(item => item.WeightedScore).HasColumnType("decimal(8,4)");
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.EvidenceJson).HasColumnType("nvarchar(max)");
            b.HasOne(item => item.KpiPeriod).WithMany(period => period.ScoreSnapshots)
                .HasForeignKey(item => item.KpiPeriodId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.KpiDefinition).WithMany(definition => definition.ScoreSnapshots)
                .HasForeignKey(item => item.KpiDefinitionId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.User).WithMany()
                .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.KpiPeriodId, item.KpiDefinitionId, item.UserId }).IsUnique();
            b.HasIndex(item => new { item.UserId, item.CalculatedAt });
        });

        modelBuilder.Entity<LegalChecklistTemplate>(b =>
        {
            b.ToTable("legal_checklist_templates");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(60).IsRequired();
            foreach (var name in new[] { "Name", "NameVi", "NameZh", "NameJa" })
                b.Property<string>(name).HasMaxLength(200).IsRequired();
            foreach (var scope in new[] { "Scope", "ScopeVi", "ScopeZh", "ScopeJa" })
                b.Property<string>(scope).HasMaxLength(2000).IsRequired();
            b.Property(x => x.ItemsJson).IsRequired();
            b.Property(x => x.ProjectTypeCode).HasMaxLength(80);
            b.Property(x => x.ScaleBandCode).HasMaxLength(80);
            b.Property(x => x.Priority).HasDefaultValue(0);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.ApprovalReference).HasMaxLength(1000);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.Code, x.Version }).IsUnique();
        });
        modelBuilder.Entity<DepartmentWorkPackage>(b =>
        {
            b.HasOne<LegalChecklistTemplate>().WithMany()
                .HasForeignKey(x => x.LegalChecklistTemplateId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PermitChecklistItem>(b =>
        {
            b.ToTable("permit_checklist_items");
            b.HasKey(p => p.Id);
            b.Property(p => p.PermitTypeCode).HasMaxLength(60).IsRequired();
            b.Property(p => p.IssuingAgency).HasMaxLength(200);
            b.Property(p => p.SubmittedFilePath).HasMaxLength(500);
            b.Property(p => p.IssuedFilePath).HasMaxLength(500);
            b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(p => p.Note).HasMaxLength(4000);

            b.HasOne(p => p.OperationalProject)
                .WithMany()
                .HasForeignKey(p => p.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(p => p.DesignProject)
                .WithMany()
                .HasForeignKey(p => p.DesignProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(p => p.WorkTask)
                .WithMany()
                .HasForeignKey(p => p.WorkTaskId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(p => p.Owner)
                .WithMany()
                .HasForeignKey(p => p.OwnerUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(p => p.DesignProjectId);
            b.HasIndex(p => p.WorkTaskId).IsUnique().HasFilter("[WorkTaskId] IS NOT NULL");
            b.HasIndex(p => new { p.OperationalProjectId, p.PermitTypeCode }).IsUnique();
            b.HasIndex(p => p.Status);
            b.HasIndex(p => p.TargetDeadline);
            b.HasIndex(p => p.ExpiresAt);
        });

        modelBuilder.Entity<ContractLegalActivation>(b =>
        {
            b.ToTable("contract_legal_activations");
            b.HasKey(item => item.Id);
            b.Property(item => item.ConfigurationJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(item => item.Contract).WithMany()
                .HasForeignKey(item => item.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.OperationalProject).WithMany()
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.WorkPackage).WithMany()
                .HasForeignKey(item => item.WorkPackageId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ActivatedByUser).WithMany()
                .HasForeignKey(item => item.ActivatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => item.ContractId).IsUnique();
            b.HasIndex(item => new { item.OperationalProjectId, item.ActivatedAt });
        });

        modelBuilder.Entity<HrRequest>(b =>
        {
            b.ToTable("hr_requests");
            b.HasKey(x => x.Id);
            b.Property(x => x.Code).HasMaxLength(20).IsRequired();
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.RecruitReason).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.WorkingTime).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
            b.Property(x => x.StepsJson).HasColumnType("nvarchar(max)").IsRequired();
            b.Property(x => x.Position).HasMaxLength(200);
            b.Property(x => x.Requirements).HasMaxLength(4000);
            b.Property(x => x.DecisionNumber).HasMaxLength(50);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.RequesterUser).WithMany().HasForeignKey(x => x.RequesterUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.CurrentApproverUser).WithMany().HasForeignKey(x => x.CurrentApproverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.HandoverUser).WithMany().HasForeignKey(x => x.HandoverUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.DecisionRecordedByUser).WithMany().HasForeignKey(x => x.DecisionRecordedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.DriveRemovedByUser).WithMany().HasForeignKey(x => x.DriveRemovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentRoleGroupId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.RequesterUserId, x.Type, x.Status });
            b.HasIndex(x => new { x.CurrentApproverUserId, x.Status });
            b.HasIndex(x => new { x.SubmittedAt, x.Id }).IsDescending(true, true);
            b.HasIndex(x => new { x.Type, x.LeaveFrom, x.LeaveTo });
        });

        modelBuilder.Entity<HrRequestEvent>(b =>
        {
            b.ToTable("hr_request_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.Action).HasMaxLength(30).IsRequired();
            b.Property(x => x.Note).HasMaxLength(1000);
            b.HasOne(x => x.HrRequest).WithMany(x => x.Events).HasForeignKey(x => x.HrRequestId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.ActorUser).WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.OnBehalfOfUser).WithMany().HasForeignKey(x => x.OnBehalfOfUserId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<PermitExemption>(b =>
        {
            b.ToTable("permit_exemptions");
            b.HasKey(x => x.Id);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            b.Property(x => x.DecisionNote).HasMaxLength(1000);
            b.Property(x => x.RevokeNote).HasMaxLength(1000);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.PermitChecklistItem).WithMany(x => x.Exemptions)
                .HasForeignKey(x => x.PermitChecklistItemId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.RequestedByUser).WithMany()
                .HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.DecidedByUser).WithMany()
                .HasForeignKey(x => x.DecidedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.RevokedByUser).WithMany()
                .HasForeignKey(x => x.RevokedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => x.PermitChecklistItemId).IsUnique()
                .HasFilter("[Status] IN ('Pending', 'Approved')");
        });

        modelBuilder.Entity<PermitChecklistHistory>(b =>
        {
            b.ToTable("permit_checklist_history");
            b.HasKey(item => item.Id);
            b.Property(item => item.FromStatus).HasConversion<string>().HasMaxLength(20);
            b.Property(item => item.ToStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
            b.Property(item => item.Action).HasMaxLength(40).IsRequired();
            b.Property(item => item.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            b.HasOne(item => item.PermitChecklistItem).WithMany(item => item.History)
                .HasForeignKey(item => item.PermitChecklistItemId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ChangedByUser).WithMany()
                .HasForeignKey(item => item.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(item => new { item.PermitChecklistItemId, item.ChangedAt });
        });

        modelBuilder.Entity<ConceptOption>(b =>
        {
            b.ToTable("concept_options");
            b.HasKey(c => c.Id);
            b.Property(c => c.Name).HasMaxLength(200).IsRequired();
            b.Property(c => c.Description).HasMaxLength(4000);
            b.Property(c => c.InternalNote).HasMaxLength(4000);
            b.Property(c => c.Status).HasConversion<string>().HasMaxLength(30).IsConcurrencyToken();
            b.Property(c => c.CancelReason).HasMaxLength(DesignRecordCancellation.MaxReasonLength);

            b.HasOne(c => c.DesignProject)
                .WithMany()
                .HasForeignKey(c => c.DesignProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(c => c.Owner)
                .WithMany()
                .HasForeignKey(c => c.OwnerUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(c => c.DesignProjectId);
            b.HasIndex(c => c.Status);
            b.HasIndex(c => c.DesignProjectId).IsUnique()
                .HasFilter("[Status] = 'Finalized'");
        });

        modelBuilder.Entity<ConceptRevision>(b =>
        {
            b.ToTable("concept_revisions");
            b.HasKey(item => item.Id);
            b.Property(item => item.ReasonCode).HasMaxLength(60);
            b.HasOne(item => item.ConceptOption).WithMany()
                .HasForeignKey(item => item.ConceptOptionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.ConceptOptionId, item.Number }).IsUnique();
        });

        modelBuilder.Entity<ConceptArtifact>(b =>
        {
            b.ToTable("concept_artifacts");
            b.HasKey(item => item.Id);
            b.Property(item => item.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(item => item.FloorLabel).HasMaxLength(80);
            b.HasOne(item => item.ConceptRevision).WithMany(item => item.Artifacts)
                .HasForeignKey(item => item.ConceptRevisionId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ProjectDocument).WithMany()
                .HasForeignKey(item => item.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.ConceptRevisionId, item.ProjectDocumentId }).IsUnique();
            b.HasIndex(item => item.ProjectDocumentId).IsUnique();
        });

        modelBuilder.Entity<ConceptFeedback>(b =>
        {
            b.ToTable("concept_feedback");
            b.HasKey(item => item.Id);
            b.Property(item => item.CustomerName).HasMaxLength(200).IsRequired();
            b.Property(item => item.Channel).HasMaxLength(80).IsRequired();
            b.Property(item => item.EvidenceSource).HasMaxLength(1000);
            b.Property(item => item.Outcome).HasMaxLength(2000);
            b.Property(item => item.Comment).HasMaxLength(4000).IsRequired();
            b.Property(item => item.Response).HasMaxLength(4000).IsConcurrencyToken();
            b.HasOne(item => item.ConceptRevision).WithMany(item => item.Feedback)
                .HasForeignKey(item => item.ConceptRevisionId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(item => item.ProjectDocument).WithMany()
                .HasForeignKey(item => item.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(item => new { item.ConceptRevisionId, item.CreatedAt });
        });

        modelBuilder.Entity<ConceptChecklistWaiver>(b =>
        {
            b.ToTable("concept_checklist_waivers");
            b.HasKey(item => item.Id);
            b.Property(item => item.Kind).HasConversion<string>().HasMaxLength(30).IsRequired();
            b.Property(item => item.Reason).HasMaxLength(1000).IsRequired();
            b.HasOne(item => item.ConceptRevision).WithMany(item => item.Waivers)
                .HasForeignKey(item => item.ConceptRevisionId).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(item => new { item.ConceptRevisionId, item.Kind }).IsUnique();
        });

        modelBuilder.Entity<BasicDesignDoc>(b =>
        {
            b.ToTable("basic_design_docs");
            b.HasKey(d => d.Id);
            b.Property(d => d.DisciplineCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.DocumentCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.Title).HasMaxLength(300).IsRequired();
            b.Property(d => d.Description).HasMaxLength(4000);
            b.Property(d => d.Note).HasMaxLength(4000);
            b.Property(d => d.FilePath).HasMaxLength(500);
            b.Property(d => d.OriginalFileName).HasMaxLength(255);
            b.Property(d => d.ContentType).HasMaxLength(100);
            b.Property(d => d.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.CancelReason).HasMaxLength(DesignRecordCancellation.MaxReasonLength);

            b.HasOne(d => d.DesignProject)
                .WithMany()
                .HasForeignKey(d => d.DesignProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(d => d.Owner)
                .WithMany()
                .HasForeignKey(d => d.OwnerUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(d => d.DesignProjectId);
            b.HasIndex(d => new { d.DesignProjectId, d.DocumentCode }).IsUnique();
            b.HasIndex(d => d.DisciplineCode);
            b.HasIndex(d => d.Status);
        });

        modelBuilder.Entity<ShopDrawing>(b =>
        {
            b.ToTable("shop_drawings");
            b.HasKey(d => d.Id);
            b.Property(d => d.DisciplineCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.ConstructionItem).HasMaxLength(200).IsRequired();
            b.Property(d => d.DrawingCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.Title).HasMaxLength(300).IsRequired();
            b.Property(d => d.Description).HasMaxLength(4000);
            b.Property(d => d.Note).HasMaxLength(4000);
            b.Property(d => d.FilePath).HasMaxLength(500).IsConcurrencyToken();
            b.Property(d => d.OriginalFileName).HasMaxLength(255);
            b.Property(d => d.ContentType).HasMaxLength(100);
            b.Property(d => d.Status).HasConversion<string>().HasMaxLength(30).IsConcurrencyToken();
            b.Property(d => d.CancelReason).HasMaxLength(DesignRecordCancellation.MaxReasonLength);

            b.HasOne(d => d.DesignProject)
                .WithMany()
                .HasForeignKey(d => d.DesignProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(d => d.Owner)
                .WithMany()
                .HasForeignKey(d => d.OwnerUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(d => d.DesignProjectId);
            b.HasIndex(d => new { d.DesignProjectId, d.DrawingCode, d.RevisionNumber }).IsUnique();
            // One live successor per drawing: a Rev in progress or a released one. A rejected or cancelled Rev frees the slot.
            b.HasIndex(d => d.SupersedesShopDrawingId).IsUnique()
                .HasFilter("[SupersedesShopDrawingId] IS NOT NULL AND [Status] <> 'Rejected' AND [Status] <> 'Cancelled'");
            b.HasOne(d => d.SupersedesShopDrawing)
                .WithMany()
                .HasForeignKey(d => d.SupersedesShopDrawingId)
                .OnDelete(DeleteBehavior.NoAction);
            // Deleting a whole project removes drawing_revisions and shop_drawings together; the link must not block it.
            b.HasOne(d => d.RevisionRecord)
                .WithMany()
                .HasForeignKey(d => d.RevisionRecordId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(d => d.DisciplineCode);
            b.HasIndex(d => d.Status);
        });

        modelBuilder.Entity<DrawingRevision>(b =>
        {
            b.ToTable("drawing_revisions");
            b.HasKey(d => d.Id);
            b.Property(d => d.TargetType).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.ReasonCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.Note).HasMaxLength(4000).IsRequired();

            b.HasOne(d => d.CreatedBy)
                .WithMany()
                .HasForeignKey(d => d.CreatedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(d => new { d.TargetType, d.TargetId });
            b.HasIndex(d => new { d.TargetType, d.TargetId, d.RevisionNumber }).IsUnique();
        });

        modelBuilder.Entity<IfcRelease>(b =>
        {
            b.Property(x => x.RowVersion).IsRowVersion();
            b.ToTable("ifc_releases");
            b.HasKey(r => r.Id);
            b.Property(r => r.ReleaseNumber).HasMaxLength(60).IsRequired();
            b.Property(r => r.Title).HasMaxLength(300).IsRequired();
            b.Property(r => r.Note).HasMaxLength(4000);
            b.Property(r => r.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(r => r.CancelReason).HasMaxLength(DesignRecordCancellation.MaxReasonLength);
            b.Property(r => r.LinkOrigin).HasMaxLength(IfcRelease.LinkOriginMaxLength);

            b.HasOne(r => r.DesignProject)
                .WithMany()
                .HasForeignKey(r => r.DesignProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(r => r.IssuedBy)
                .WithMany()
                .HasForeignKey(r => r.IssuedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(r => r.SubmittedBy)
                .WithMany()
                .HasForeignKey(r => r.SubmittedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(r => r.DesignProjectId);
            b.HasIndex(r => new { r.DesignProjectId, r.ReleaseNumber }).IsUnique();
            b.HasIndex(r => r.Status);
        });

        modelBuilder.Entity<IfcReleaseItem>(b =>
        {
            b.Property(x => x.ReleasedFileSha256).HasMaxLength(64);
            b.ToTable("ifc_release_items");
            b.HasKey(i => i.Id);

            b.HasOne(i => i.IfcRelease)
                .WithMany(r => r.Items)
                .HasForeignKey(i => i.IfcReleaseId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(i => i.ShopDrawing)
                .WithMany()
                .HasForeignKey(i => i.ShopDrawingId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasIndex(i => new { i.IfcReleaseId, i.ShopDrawingId }).IsUnique();
        });

        modelBuilder.Entity<IfcReleaseRecipient>(b =>
        {
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne(x => x.RecipientUser).WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.AcknowledgedByUser).WithMany().HasForeignKey(x => x.AcknowledgedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.IfcReleaseId, x.RecipientUserId }).IsUnique().HasFilter("[RecipientUserId] IS NOT NULL");
            b.ToTable("ifc_release_recipients");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(300).IsRequired();
            b.Property(x => x.RecipientTypeCode).HasMaxLength(60).IsRequired();
            b.Property(x => x.AcknowledgementNote).HasMaxLength(1000);

            b.HasOne(x => x.IfcRelease)
                .WithMany(r => r.Recipients)
                .HasForeignKey(x => x.IfcReleaseId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasIndex(x => x.IfcReleaseId);
        });

        modelBuilder.Entity<IfcReleaseDecision>(b =>
        {
            b.ToTable("ifc_release_decisions");
            b.HasKey(x => x.Id);
            b.Property(x => x.Action).HasMaxLength(20).IsRequired();
            b.Property(x => x.StepName).HasMaxLength(200);
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.HasOne(x => x.IfcRelease)
                .WithMany(r => r.Decisions)
                .HasForeignKey(x => x.IfcReleaseId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.ActorUser).WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.OnBehalfOfUser).WithMany().HasForeignKey(x => x.OnBehalfOfUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => x.IfcReleaseId);
        });

        modelBuilder.Entity<CmScheduleBaseline>(b =>
        {
            b.ToTable("cm_schedule_baselines"); b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.OperationalProjectId, x.Version }).IsUnique();
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.Status).HasMaxLength(30); b.Property(x => x.ChangeReason).HasMaxLength(2000);
            b.Property(x => x.WeightBasisNote).HasMaxLength(1000);
            b.Property(x => x.ReviewNote).HasMaxLength(2000); b.Property(x => x.RowVersion).IsRowVersion();
            b.HasOne<VariationOrder>().WithMany().HasForeignKey(x => x.VariationOrderId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<CmProgressSnapshot>(b =>
        {
            b.ToTable("cm_progress_snapshots"); b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.BaselineId, x.AsOfDate });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Baseline).WithMany().HasForeignKey(x => x.BaselineId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.CrmPercent).HasPrecision(28, 20); b.Property(x => x.PlanPercent).HasPrecision(28, 20);
            b.Property(x => x.ActualPercent).HasPrecision(28, 20); b.Property(x => x.DelayPercent).HasPrecision(28, 20);
            b.Property(x => x.ThresholdPercent).HasPrecision(9, 4); b.Property(x => x.Explanation).HasMaxLength(2000);
            b.Property(x => x.RecoveryPlan).HasMaxLength(4000); b.Property(x => x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<ProjectScheduleProgressSnapshot>(b =>
        {
            b.ToTable("project_schedule_progress_snapshots"); b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.OperationalProjectId, x.AsOfDate }).IsUnique();
            b.HasIndex(x => new { x.ProjectManagerUserId, x.AsOfDate });
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Revision).WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.PlanPercent).HasPrecision(28, 20); b.Property(x => x.ActualPercent).HasPrecision(28, 20);
            b.Property(x => x.DelayPercent).HasPrecision(28, 20); b.Property(x => x.ThresholdPercent).HasPrecision(9, 4);
            b.Property(x => x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<RollingPlan>(b =>
        {
            b.ToTable("construction_rolling_plans"); b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.OperationalProjectId, x.WeekStart }).IsUnique();
            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(x => x.Baseline).WithMany().HasForeignKey(x => x.BaselineId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.ThresholdPercent).HasPrecision(9, 4); b.Property(x => x.RowVersion).IsRowVersion();
            b.Ignore(x => x.IsClosed);
        });
        modelBuilder.Entity<RollingPlanLine>(b =>
        {
            b.ToTable("construction_rolling_plan_lines"); b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.RollingPlanId, x.TaskId }).IsUnique();
            b.HasIndex(x => x.TaskId);
            b.HasOne(x => x.RollingPlan).WithMany(x => x.Lines).HasForeignKey(x => x.RollingPlanId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Task).WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.NoAction);
            b.Property(x => x.ExpectedWeek1Percent).HasPrecision(5, 2); b.Property(x => x.ExpectedWeek2Percent).HasPrecision(5, 2);
            b.Property(x => x.Obstacle).HasMaxLength(RollingPlan.MaxTextLength); b.Property(x => x.LateCause).HasMaxLength(RollingPlan.MaxTextLength);
        });
        modelBuilder.Entity<RollingPlanLineChange>(b =>
        {
            b.ToTable("construction_rolling_plan_line_changes"); b.HasKey(x => x.Id);
            b.HasIndex(x => x.RollingPlanLineId);
            b.HasOne(x => x.Line).WithMany(x => x.Changes).HasForeignKey(x => x.RollingPlanLineId).OnDelete(DeleteBehavior.Cascade);
            b.Property(x => x.Field).HasMaxLength(40); b.Property(x => x.OldValue).HasMaxLength(RollingPlan.MaxTextLength); b.Property(x => x.NewValue).HasMaxLength(RollingPlan.MaxTextLength);
        });
        modelBuilder.Entity<ConstructionTask>(b =>
        {
            b.ToTable("construction_tasks");
            b.HasKey(t => t.Id);
            b.Property(t => t.DrawingLinksVersion).IsConcurrencyToken();
            b.Property(t => t.TaskCode).HasMaxLength(60).IsRequired();
            b.Property(t => t.Wbs).HasMaxLength(60);
            b.Property(t => t.Name).HasMaxLength(300).IsRequired();
            b.Property(t => t.Description).HasMaxLength(4000);
            b.Property(t => t.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(t => t.Priority).HasConversion<string>().HasMaxLength(16).IsRequired();

            b.HasOne(t => t.DesignProject)
                .WithMany()
                // Source dossier only (Q-16): deleting a dossier unlinks through AggregateDeletionService.
                .HasForeignKey(t => t.DesignProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(t => t.Owner)
                .WithMany()
                .HasForeignKey(t => t.OwnerUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(t => t.ProjectScheduleNode).WithMany()
                .HasForeignKey(t => t.ProjectScheduleNodeId).OnDelete(DeleteBehavior.Restrict);

            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OperationalProjectId);
            b.HasIndex(t => t.DesignProjectId);
            b.HasIndex(t => t.ProjectScheduleNodeId);
            b.HasIndex(t => new { t.OperationalProjectId, t.TaskCode }).IsUnique();
            b.HasIndex(t => t.Status);
        });

        modelBuilder.Entity<ConstructionTaskDrawing>(b =>
        {
            b.ToTable("construction_task_drawings");
            b.HasKey(x => x.Id);
            b.HasOne(x => x.ConstructionTask).WithMany()
                .HasForeignKey(x => x.ConstructionTaskId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.IfcReleaseItem).WithMany()
                .HasForeignKey(x => x.IfcReleaseItemId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(x => new { x.ConstructionTaskId, x.IfcReleaseItemId }).IsUnique();
        });

        modelBuilder.Entity<ConstructionTaskDependency>(b =>
        {
            b.ToTable("construction_task_dependencies");
            b.HasKey(x => x.Id);

            b.HasOne(x => x.Task)
                .WithMany(t => t.Predecessors)
                .HasForeignKey(x => x.TaskId)
                .OnDelete(DeleteBehavior.Cascade);
            // Predecessor side: keep the edge unless the predecessor is
            // explicitly cleared — no cascade, which would otherwise create
            // multiple-cascade-path errors on SQL Server.
            b.HasOne(x => x.PredecessorTask)
                .WithMany()
                .HasForeignKey(x => x.PredecessorTaskId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => new { x.TaskId, x.PredecessorTaskId }).IsUnique();
            b.HasIndex(x => x.PredecessorTaskId);
        });

        modelBuilder.Entity<SiteDiary>(b =>
        {
            b.ToTable("site_diaries");
            b.HasKey(d => d.Id);
            b.Property(d => d.WeatherCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.WeatherNote).HasMaxLength(300);
            b.Property(d => d.MachinesSummary).HasMaxLength(2000);
            b.Property(d => d.MaterialsReceived).HasMaxLength(2000);
            b.Property(d => d.WorkPerformed).HasMaxLength(4000).IsRequired();
            b.Property(d => d.Incidents).HasMaxLength(2000);
            b.Property(d => d.Note).HasMaxLength(2000);
            b.Property(d => d.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(d => d.ArchiveReason).HasMaxLength(500);
            // Status decides who may archive, so a submit that lands first must fail the archive.
            b.Property(d => d.Status).IsConcurrencyToken();
            // A submit or confirm that loaded the row before it was archived must not save over it.
            b.Property(d => d.ArchivedAt).IsConcurrencyToken();
            b.HasOne(d => d.ArchivedBy)
                .WithMany()
                .HasForeignKey(d => d.ArchivedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasOne(d => d.DesignProject)
                .WithMany()
                .HasForeignKey(d => d.DesignProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(d => d.SubmittedBy)
                .WithMany()
                .HasForeignKey(d => d.SubmittedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(d => d.ConfirmedBy)
                .WithMany()
                .HasForeignKey(d => d.ConfirmedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OperationalProjectId);
            b.HasIndex(d => d.DesignProjectId);
            b.HasIndex(d => new { d.OperationalProjectId, d.DiaryDate }).IsUnique().HasFilter("[ArchivedAt] IS NULL");
            b.HasIndex(d => d.Status);
        });

        modelBuilder.Entity<SiteDiaryPhoto>(b =>
        {
            b.ToTable("site_diary_photos");
            b.Property(x => x.Caption).HasMaxLength(500);
            b.HasIndex(x => x.ProjectDocumentId).IsUnique();
            b.HasIndex(x => new { x.SiteDiaryId, x.RetryKey }).IsUnique();
            b.HasOne(x => x.SiteDiary).WithMany().HasForeignKey(x => x.SiteDiaryId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ProjectDocument).WithMany().HasForeignKey(x => x.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.ConstructionTask).WithMany().HasForeignKey(x => x.ConstructionTaskId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PunchEvidence>(b =>
        {
            b.ToTable("punch_evidence");
            b.Property(e => e.Sha256).HasMaxLength(64).IsRequired();
            b.HasIndex(e => new { e.PunchItemId, e.ReopenCycle, e.Sha256 }).IsUnique();
            b.HasOne(e => e.PunchItem).WithMany().HasForeignKey(e => e.PunchItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(e => e.ProjectDocument).WithMany().HasForeignKey(e => e.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(e => e.CreatedBy).WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<HseViolationEvidence>(b =>
        {
            b.ToTable("hse_violation_evidence");
            b.Property(e => e.Sha256).HasMaxLength(64).IsRequired();
            b.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
            b.HasIndex(e => new { e.HseViolationId, e.Kind, e.Round, e.Sha256 }).IsUnique();
            b.HasOne(e => e.HseViolation).WithMany(v => v.Evidences).HasForeignKey(e => e.HseViolationId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(e => e.ProjectDocument).WithMany().HasForeignKey(e => e.ProjectDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(e => e.CreatedBy).WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PunchPin>(b =>
        {
            b.ToTable("punch_pins");
            b.Property(e => e.X).HasPrecision(7, 6);
            b.Property(e => e.Y).HasPrecision(7, 6);
            b.HasOne(e => e.PunchItem).WithMany().HasForeignKey(e => e.PunchItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(e => e.IfcReleaseItem).WithMany().HasForeignKey(e => e.IfcReleaseItemId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(e => e.CreatedBy).WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PunchItem>(b =>
        {
            b.ToTable("punch_items");
            b.HasKey(p => p.Id);
            b.Property(p => p.PunchCode).HasMaxLength(60).IsRequired();
            b.Property(p => p.Title).HasMaxLength(300).IsRequired();
            b.Property(p => p.Description).HasMaxLength(4000);
            b.Property(p => p.Location).HasMaxLength(300);
            b.Property(p => p.RootCause).HasConversion<string>().HasMaxLength(30);
            b.Property(p => p.RootCauseNote).HasMaxLength(2000);
            b.Property(p => p.ResolutionNote).HasMaxLength(2000);
            b.Property(p => p.Note).HasMaxLength(2000);
            b.Property(p => p.Severity).HasConversion<string>().HasMaxLength(30);
            b.Property(p => p.Status).HasConversion<string>().HasMaxLength(30);
            // A second writer that read the old row must not replace a sign-off or the dossier attached with it.
            b.Property(p => p.Status).IsConcurrencyToken();
            b.Property(p => p.DesignProjectId).IsConcurrencyToken();
            // A verify and reopen leave Status as it was; the cycle still moves on.
            b.Property(p => p.ReopenCount).IsConcurrencyToken();

            b.HasOne(p => p.DesignProject)
                .WithMany()
                .HasForeignKey(p => p.DesignProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(p => p.Assignee)
                .WithMany()
                .HasForeignKey(p => p.AssigneeUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(p => p.VerifiedBy)
                .WithMany()
                .HasForeignKey(p => p.VerifiedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(p => p.ResponsibleDesignUser)
                .WithMany()
                .HasForeignKey(p => p.ResponsibleDesignUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(p => p.RootCauseConfirmedBy)
                .WithMany()
                .HasForeignKey(p => p.RootCauseConfirmedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OperationalProjectId);
            b.HasIndex(p => p.DesignProjectId);
            b.HasIndex(p => new { p.OperationalProjectId, p.PunchCode }).IsUnique();
            b.HasIndex(p => p.Status);
            b.HasIndex(p => p.Severity);
            b.HasIndex(p => new { p.RootCause, p.ResponsibleDesignUserId, p.VerifiedAt });
        });

        modelBuilder.Entity<HseFine>(b =>
        {
            b.ToTable("hse_fines");
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Currency).HasMaxLength(10);
            b.Property(x => x.PenaltyClause).HasMaxLength(2000);
            b.Property(x => x.DeductionClause).HasMaxLength(2000);
            b.Property(x => x.MaximumAmount).HasPrecision(18, 2);
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.Property(x => x.ResolvedAmount).HasPrecision(18, 2);
            b.Property(x => x.RowVersion).IsRowVersion();
            b.HasIndex(x => new { x.ContractId, x.Status, x.ApprovedAt });
            b.HasOne(x => x.HseViolation).WithMany().HasForeignKey(x => x.HseViolationId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Contract).WithMany().HasForeignKey(x => x.ContractId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ProposedByUserId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<HseFineEvent>(b =>
        {
            b.ToTable("hse_fine_events");
            b.Property(x => x.Action).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Reason).HasMaxLength(2000);
            b.Property(x => x.Amount).HasPrecision(18, 2);
            b.Property(x => x.PaymentAmount).HasPrecision(18, 2);
            b.Property(x => x.Reference).HasMaxLength(100);
            b.Property(x => x.ExchangeRateToVnd).HasPrecision(18, 6);
            b.HasOne(x => x.HseFine).WithMany(x => x.Events).HasForeignKey(x => x.HseFineId);
            b.HasOne(x => x.PaymentRequest).WithMany(x => x.FineAllocations)
                .HasForeignKey(x => x.PaymentRequestId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProjectDocument>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.PaymentRequestId, x.RevisionNumber, x.HseFineId }).IsUnique()
                .HasFilter("[PaymentRequestId] IS NOT NULL");
        });

        modelBuilder.Entity<HseViolation>(b =>
        {
            b.ToTable("hse_violations");
            b.HasKey(item => item.Id);
            b.Property(item => item.Code).HasMaxLength(60).IsRequired();
            b.Property(item => item.OfflineClientId).HasMaxLength(100).IsRequired();
            b.Property(item => item.Location).HasMaxLength(300).IsRequired();
            b.Property(item => item.Category).HasMaxLength(100).IsRequired();
            b.Property(item => item.Severity).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.RecordType).HasConversion<string>().HasMaxLength(30).HasDefaultValue(HseRecordType.Violation);
            b.Property(item => item.IncidentCause).HasMaxLength(4000);
            b.Property(item => item.Description).HasMaxLength(4000).IsRequired();
            b.Property(item => item.RegulatoryReference).HasMaxLength(500);
            b.Property(item => item.EvidenceDocumentsJson).HasMaxLength(12000).IsRequired();
            b.Property(item => item.RemediationNote).HasMaxLength(4000);
            b.Property(item => item.PenaltyReference).HasMaxLength(200);
            b.Property(item => item.PenaltyAmount).HasPrecision(18, 2);
            b.Property(item => item.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(item => item.DecisionReason).HasMaxLength(2000);
            b.Property(item => item.RowVersion).IsRowVersion();

            b.HasOne(item => item.OperationalProject).WithMany()
                .HasForeignKey(item => item.OperationalProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(item => item.ResponsibleSiteUser).WithMany()
                .HasForeignKey(item => item.ResponsibleSiteUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.RemediationOwnerUser).WithMany()
                .HasForeignKey(item => item.RemediationOwnerUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ReportedBy).WithMany()
                .HasForeignKey(item => item.ReportedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ConfirmedBy).WithMany()
                .HasForeignKey(item => item.ConfirmedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.ClosedBy).WithMany()
                .HasForeignKey(item => item.ClosedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.CreatedBy).WithMany()
                .HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(item => item.UpdatedBy).WithMany()
                .HasForeignKey(item => item.UpdatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(item => item.Events).WithOne(entry => entry.HseViolation)
                .HasForeignKey(entry => entry.HseViolationId).OnDelete(DeleteBehavior.Cascade);

            b.HasIndex(item => new { item.OperationalProjectId, item.Code }).IsUnique();
            b.HasIndex(item => new { item.OperationalProjectId, item.OfflineClientId }).IsUnique();
            b.HasIndex(item => new { item.ResponsibleSiteUserId, item.ConfirmedAt, item.Status });
        });

        modelBuilder.Entity<HseIncidentDeclaration>(b =>
        {
            b.ToTable("hse_incident_declarations");
            b.Property(row => row.Duty).HasConversion<string>().HasMaxLength(30);
            b.Property(row => row.DeclaredBy).HasMaxLength(200);
            b.Property(row => row.ReceivingAgency).HasMaxLength(300);
            b.Property(row => row.ExemptionReason).HasMaxLength(2000);
            b.HasIndex(row => new { row.HseViolationId, row.Duty }).IsUnique();
            b.HasOne(row => row.HseViolation).WithMany(item => item.Declarations)
                .HasForeignKey(row => row.HseViolationId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(row => row.CreatedBy).WithMany()
                .HasForeignKey(row => row.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<HseViolationEvent>(b =>
        {
            b.ToTable("hse_violation_events");
            b.HasKey(entry => entry.Id);
            b.Property(entry => entry.Type).HasConversion<string>().HasMaxLength(30);
            b.Property(entry => entry.FromStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(entry => entry.ToStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(entry => entry.Reason).HasMaxLength(2000);
            b.Property(entry => entry.SnapshotJson).HasMaxLength(12000).IsRequired();
            b.HasOne(entry => entry.CreatedBy).WithMany()
                .HasForeignKey(entry => entry.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(entry => new { entry.HseViolationId, entry.CreatedAt });
        });

        modelBuilder.Entity<AcceptanceRecord>(b =>
        {
            b.Property(a => a.ArchiveReason).HasMaxLength(500);
            // Status decides who may archive; a write that loaded the row before it was archived must fail.
            b.Property(a => a.Status).IsConcurrencyToken();
            b.Property(a => a.ArchivedAt).IsConcurrencyToken();
            b.HasOne(a => a.ArchivedBy).WithMany().HasForeignKey(a => a.ArchivedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.ToTable("acceptance_records");
            b.HasKey(a => a.Id);
            b.Property(a => a.AcceptanceCode).HasMaxLength(60).IsRequired();
            b.Property(a => a.Title).HasMaxLength(300).IsRequired();
            b.Property(a => a.Description).HasMaxLength(4000);
            b.Property(a => a.Location).HasMaxLength(200);
            b.Property(a => a.Participants).HasMaxLength(1000);
            b.Property(a => a.Findings).HasMaxLength(4000);
            b.Property(a => a.ResolutionNote).HasMaxLength(2000);
            b.Property(a => a.Documents).HasMaxLength(4000);
            b.Property(a => a.Status).HasConversion<string>().HasMaxLength(30);

            b.HasOne(a => a.DesignProject)
                .WithMany()
                .HasForeignKey(a => a.DesignProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(a => a.ConstructionTask)
                .WithMany()
                .HasForeignKey(a => a.ConstructionTaskId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(a => a.SubmittedBy)
                .WithMany()
                .HasForeignKey(a => a.SubmittedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(a => a.ApprovedBy)
                .WithMany()
                .HasForeignKey(a => a.ApprovedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(a => a.RejectedBy)
                .WithMany()
                .HasForeignKey(a => a.RejectedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OperationalProjectId);
            b.HasIndex(a => a.DesignProjectId);
            b.HasIndex(a => new { a.OperationalProjectId, a.AcceptanceCode }).IsUnique();
            b.HasIndex(a => a.Status);
        });

        modelBuilder.Entity<AsBuiltDocumentCategory>(b =>
        {
            b.ToTable("as_built_document_categories");
            b.HasKey(c => c.Id);
            b.Property(c => c.Code).HasMaxLength(50).IsRequired();
            b.Property(c => c.Name).HasMaxLength(200).IsRequired();
            b.Property(c => c.NameVi).HasMaxLength(200);
            b.Property(c => c.NameEn).HasMaxLength(200);
            b.Property(c => c.NameZh).HasMaxLength(200);
            b.Property(c => c.NameJa).HasMaxLength(200);

            b.HasIndex(c => c.Code).IsUnique();
            b.HasIndex(c => c.IsActive);
        });

        modelBuilder.Entity<AsBuiltDocument>(b =>
        {
            b.Property(d => d.RemoveReason).HasMaxLength(500);
            b.Property(d => d.Status).IsConcurrencyToken();
            b.Property(d => d.RemovedAt).IsConcurrencyToken();
            b.HasOne(d => d.RemovedBy).WithMany().HasForeignKey(d => d.RemovedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.ToTable("as_built_documents");
            b.HasKey(d => d.Id);
            b.Property(d => d.DocumentCode).HasMaxLength(60).IsRequired();
            b.Property(d => d.Title).HasMaxLength(300).IsRequired();
            b.Property(d => d.Description).HasMaxLength(4000);
            b.Property(d => d.FileUrl).HasMaxLength(500);
            b.Property(d => d.Note).HasMaxLength(2000);
            b.Property(d => d.Status).HasConversion<string>().HasMaxLength(30);

            b.HasOne(d => d.DesignProject)
                .WithMany()
                .HasForeignKey(d => d.DesignProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(d => d.Category)
                .WithMany(c => c.Documents)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne(d => d.SubmittedBy)
                .WithMany()
                .HasForeignKey(d => d.SubmittedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
            b.HasOne(d => d.ApprovedBy)
                .WithMany()
                .HasForeignKey(d => d.ApprovedByUserId)
                .OnDelete(DeleteBehavior.NoAction);

            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.OperationalProjectId);
            b.HasIndex(d => d.DesignProjectId);
            b.HasIndex(d => new { d.OperationalProjectId, d.DocumentCode }).IsUnique();
            b.HasIndex(d => d.CategoryId);
            b.HasIndex(d => d.Status);
        });

        modelBuilder.Entity<HandoverRecord>(b =>
        {
            b.Property(h => h.ArchiveReason).HasMaxLength(500);
            b.HasOne(h => h.ArchivedBy).WithMany().HasForeignKey(h => h.ArchivedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.ToTable("handover_records");
            b.HasKey(h => h.Id);
            b.Property(h => h.HandoverCode).HasMaxLength(60).IsRequired();
            b.Property(h => h.Title).HasMaxLength(300).IsRequired();
            b.Property(h => h.Description).HasMaxLength(4000);
            b.Property(h => h.Location).HasMaxLength(300);
            b.Property(h => h.CommissioningNotes).HasMaxLength(4000);
            b.Property(h => h.ChecklistItems).HasMaxLength(16000).IsRequired();
            b.Property(h => h.Documents).HasMaxLength(4000).IsRequired();
            b.Property(h => h.Signatories).HasMaxLength(5000).IsRequired();
            b.Property(h => h.ResolutionNote).HasMaxLength(2000);
            b.Property(h => h.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(h => h.RowVersion).IsRowVersion();

            b.HasOne(h => h.DesignProject).WithMany().HasForeignKey(h => h.DesignProjectId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(h => h.ResponsibleUser).WithMany().HasForeignKey(h => h.ResponsibleUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(h => h.SubmittedBy).WithMany().HasForeignKey(h => h.SubmittedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne(h => h.HandedOverBy).WithMany().HasForeignKey(h => h.HandedOverByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasMany(h => h.StatusHistory).WithOne(history => history.HandoverRecord)
                .HasForeignKey(history => history.HandoverRecordId).OnDelete(DeleteBehavior.Cascade);

            b.HasOne(x => x.OperationalProject).WithMany().HasForeignKey(x => x.OperationalProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            // An archived record frees the one-handover-per-project slot (005-construction FR-075).
            b.HasIndex(x => x.OperationalProjectId).IsUnique().HasFilter("[ArchivedAt] IS NULL");
            b.HasIndex(h => h.DesignProjectId);
            b.HasIndex(h => h.HandoverCode).IsUnique();
            b.HasIndex(h => h.Status);
            b.HasIndex(h => h.ResponsibleUserId);
        });

        modelBuilder.Entity<HandoverStatusHistory>(b =>
        {
            b.ToTable("handover_status_history");
            b.HasKey(history => history.Id);
            b.Property(history => history.FromStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(history => history.ToStatus).HasConversion<string>().HasMaxLength(30);
            b.Property(history => history.Note).HasMaxLength(2000);
            b.HasOne(history => history.ChangedByUser).WithMany()
                .HasForeignKey(history => history.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
            b.HasIndex(history => new { history.HandoverRecordId, history.ChangedAt });
        });

        modelBuilder.Entity<ContactMessage>().ToTable("contact_messages");
        modelBuilder.Entity<ContactMessage>().HasKey(c => c.Id);
        modelBuilder.Entity<ContactMessage>()
            .HasOne<Lead>().WithMany().HasForeignKey(c => c.LeadId).OnDelete(DeleteBehavior.SetNull);

        // i18n tables
        modelBuilder.Entity<Translation>().ToTable("translations");
        modelBuilder.Entity<Translation>().HasKey(t => t.TranslationId);

        modelBuilder.Entity<EntityTranslation>().ToTable("entity_translations");
        modelBuilder.Entity<EntityTranslation>().HasKey(t => t.Id);
    }

    private int _archivedChangesAllowed;

    /// <summary>
    /// Lets the saves made inside write archived records: archive and restore themselves, purge and cascade
    /// deletion, and background upkeep of their files.
    /// </summary>
    public IDisposable AllowArchivedChanges()
    {
        _archivedChangesAllowed++;
        return new ArchivedChangesScope(this);
    }

    private sealed class ArchivedChangesScope(AppDbContext db) : IDisposable
    {
        public void Dispose() => db._archivedChangesAllowed--;
    }

    private Dictionary<Type, HashSet<int>>? ArchivedTargets()
    {
        if (_archivedChangesAllowed > 0) return null;
        var targets = ArchivedRecordGuard.Collect(this);
        return targets.Values.Any(ids => ids.Count > 0) ? targets : null;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        SyncUserDepartments();
        var changesPermissions = PermissionCacheStamp.IsAffectedBy(ChangeTracker);
        var targets = ArchivedTargets();
        var saved = targets is null
            ? base.SaveChanges(acceptAllChangesOnSuccess)
            // shortcut: blocks on the async path; no request has a synchronization context to deadlock on.
            : SaveGuardedAsync(targets, acceptAllChangesOnSuccess, CancellationToken.None).GetAwaiter().GetResult();
        if (changesPermissions) PermissionCacheStamp.Invalidate();
        return saved;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        SyncUserDepartments();
        var changesPermissions = PermissionCacheStamp.IsAffectedBy(ChangeTracker);
        var targets = ArchivedTargets();
        var saved = targets is null
            ? await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken)
            : await SaveGuardedAsync(targets, acceptAllChangesOnSuccess, cancellationToken);
        if (changesPermissions) PermissionCacheStamp.Invalidate();
        return saved;
    }

    private async Task<int> SaveGuardedAsync(
        Dictionary<Type, HashSet<int>> targets, bool acceptAllChangesOnSuccess, CancellationToken ct)
    {
        await using var tx = Database.IsRelational() && Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        await ArchivedRecordGuard.VerifyAsync(this, targets, ct);
        var saved = await base.SaveChangesAsync(false, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        if (acceptAllChangesOnSuccess) ChangeTracker.AcceptAllChanges();
        return saved;
    }

    /// <summary>
    /// A role that belongs to a department decides its holder's department, so every write path
    /// (services, seeders, tests) stays consistent. A role without a department keeps only a
    /// department chosen in the same save; otherwise it is cleared, so nobody keeps heading a
    /// department they have left. To keep the current value, mark the property modified.
    /// </summary>
    // shortcut: synchronous lookups, also under SaveChangesAsync; they run only when a user is
    // created or changes role, or a role changes department. Make async if that becomes frequent.
    private void SyncUserDepartments()
    {
        foreach (var role in ChangeTracker.Entries<Role>()
                     .Where(entry => entry.State == EntityState.Modified &&
                         entry.Property(item => item.RoleGroupId).IsModified)
                     .Select(entry => entry.Entity).ToList())
            foreach (var holder in Users.Where(user => user.RoleEntityId == role.Id).ToList()
                         .Where(user => user.RoleEntityId == role.Id))
                SetDepartment(holder, role.RoleGroup, role.RoleGroupId);

        foreach (var entry in ChangeTracker.Entries<ApplicationUser>()
                     .Where(entry => entry.State == EntityState.Added ||
                         entry.State == EntityState.Modified && entry.Property(user => user.RoleEntityId).IsModified)
                     .ToList())
        {
            var user = entry.Entity;
            RoleGroup? group = null;
            int? groupId = null;
            // Trust the navigation only when it is the role the id points at; a changed id may leave it stale.
            if (user.RoleEntity is { } role && (user.RoleEntityId is null || role.Id == user.RoleEntityId))
                (group, groupId) = (role.RoleGroup, role.RoleGroupId);
            else if (user.RoleEntityId is int roleId)
            {
                var local = Roles.Local.FirstOrDefault(item => item.Id == roleId);
                (group, groupId) = (local?.RoleGroup, local is not null
                    ? local.RoleGroupId
                    : Roles.AsNoTracking().Where(item => item.Id == roleId).Select(item => item.RoleGroupId).FirstOrDefault());
            }

            if (group is not null || groupId is not null)
                SetDepartment(user, group, groupId);
            else if (entry.State == EntityState.Modified &&
                     !entry.Property(item => item.DepartmentRoleGroupId).IsModified)
                SetDepartment(user, null, null);
        }
    }

    // Prefer the navigation: a department added in the same save only has a temporary key until then.
    private static void SetDepartment(ApplicationUser user, RoleGroup? group, int? groupId)
    {
        if (group is not null)
        {
            user.Department = group;
            return;
        }

        if (groupId is null) user.Department = null;
        user.DepartmentRoleGroupId = groupId;
    }
}
