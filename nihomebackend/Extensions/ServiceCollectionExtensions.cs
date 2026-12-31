using System.Text;
using AutoMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using NihomeBackend.Authorization;
using NihomeBackend.Data;
using NihomeBackend.Infrastructure;
using NihomeBackend.Infrastructure.OpenApi;
using NihomeBackend.Models;
using NihomeBackend.Services;
using NihomeBackend.Services.GoogleDrive;
using NihomeBackend.Services.HardDelete;

namespace NihomeBackend.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddOpenApiServices(this IServiceCollection services)
    {
        services.AddControllers(options =>
            {
                options.Filters.Add<PermissionAuthorizationFilter>();
                // Files sent beforehand in resumable chunks reach any upload endpoint as form files.
                options.Filters.Add<UploadSessionFormFilter>();
                options.Filters.Add<LockedApproverFilter>();
                options.Filters.Add<Services.Audit.FileDownloadAuditFilter>();
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
                options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            });

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
            options.OperationFilter<IdempotencyHeaderOperationFilter>());

        return services;
    }

    /// <summary>
    /// Keys that encrypt stored secrets (Google Drive Client Secret, refresh
    /// token). Without a persisted key ring IIS keeps them in memory, so every
    /// redeploy or app-pool recycle made the saved secrets unreadable. A
    /// configured DataProtection:KeysPath still wins; otherwise the key ring
    /// is kept in the application database.
    /// </summary>
    public static IServiceCollection AddNiconDataProtection(
        this IServiceCollection services, IConfiguration configuration)
    {
        var dataProtection = services.AddDataProtection().SetApplicationName("Nicon");
        var keysPath = configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        else
            dataProtection.PersistKeysToDbContext<AppDbContext>();
        return services;
    }

    public static IServiceCollection AddAuthAndEmail(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddMemoryCache();

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("DefaultConnection"),
                sql =>
                {
                    sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                    sql.CommandTimeout(60);
                }));

        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));
        services.Configure<EmailSettings>(configuration.GetSection("EmailSettings"));
        services.AddNiconDataProtection(configuration);
        services.AddHttpClient(nameof(GoogleDriveOAuthService), client =>
            client.Timeout = TimeSpan.FromSeconds(30));

        var jwtSection = configuration.GetSection("Jwt");
        var activeKeyId = jwtSection["ActiveKeyId"];
        var activeKey = jwtSection.GetSection("Keys")[activeKeyId ?? string.Empty];
        var issuer = jwtSection["Issuer"];
        var audience = jwtSection["Audience"];

        services.AddAuthentication(options =>
        {
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.Events = new JwtBearerEvents { OnTokenValidated = TwoFactorService.ValidateSessionAsync };
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = issuer,
                ValidAudience = audience,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(activeKey ?? "development-fallback-key-change-me"))
            };
        });

        services.AddAuthorization();
        services.AddAutoMapper(cfg => cfg.AddProfile<Mappings.AutoMapperProfile>());
        services.AddScoped<PasswordService>();
        services.AddScoped<JwtService>();
        services.AddScoped<RefreshTokenService>();
        services.AddScoped<OtpService>();
        services.AddSingleton<LoginThrottle>();
        services.AddScoped<TwoFactorService>();
        services.AddScoped<CompanyEmailRule>();
        services.AddScoped<UserService>();
        services.AddScoped<IdempotencyService>();
        services.AddScoped<OperationalProjectIdempotencyGuard>();
        services.AddScoped<ProjectTeamIdempotencyGuard>();
        services.AddSingleton<FingerprintService>();
        services.AddScoped<PermissionService>();
        services.AddScoped<IPermissionService>(provider => new CachedPermissionService(
            provider.GetRequiredService<PermissionService>(), provider.GetRequiredService<IMemoryCache>()));
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IRbacMatrixExporter, RbacMatrixExporter>();
        services.AddScoped<IMasterDataService, MasterDataService>();
        services.AddScoped<IWorkflowConfigService, WorkflowConfigService>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ILeadService, LeadService>();
        services.AddScoped<CustomerWriteIdempotencyGuard>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ICustomerDocumentService, CustomerDocumentService>();
        services.AddScoped<IVendorService, VendorService>();
        services.AddScoped<IOpportunityService, OpportunityService>();
        services.AddScoped<IOpportunityClosureInvariantService, OpportunityClosureInvariantService>();
        services.AddScoped<IDesignProjectCreatedNotifier, DesignProjectCreatedNotifier>();
        services.AddScoped<IQuoteDocumentService, QuoteDocumentService>();
        services.AddScoped<IQuoteSpreadsheetService, QuoteSpreadsheetService>();
        services.AddScoped<IQuoteService, QuoteService>();
        services.AddScoped<QuoteApprovalEmailService>();
        services.AddScoped<IQuoteApprovalEmailService>(provider => provider.GetRequiredService<QuoteApprovalEmailService>());
        services.AddScoped<ApprovalEmailService>();
        services.AddScoped<ContractAppendixEmails>();
        services.AddScoped<PermitExemptionEmails>();
        services.AddScoped<VariationOrderEmails>();
        services.AddScoped<ProcurementEmails>();
        services.AddScoped<WorkTaskEmails>();
        services.AddScoped<OpportunityAssessmentEmails>();
        services.AddScoped<TenderStageEmails>();
        services.AddScoped<DesignTaskEmails>();
        services.AddScoped<IfcReleaseEmails>();
        services.AddScoped<DesignReviewEmails>();
        services.AddHostedService<ApprovalEmailWorker>();
        services.AddSingleton<IUtf8CsvParser, Utf8CsvParser>();
        services.AddSingleton<IMaterialRateSpreadsheetService, MaterialRateSpreadsheetService>();
        services.AddScoped<IMaterialRateService, MaterialRateService>();
        services.AddScoped<IBoqCatalogWorkbookService, BoqCatalogWorkbookService>();
        services.AddScoped<BoqConfiguredWorkbookService>();
        services.AddScoped<IContractService, ContractService>();
        services.AddScoped<ContractExecutionProgressService>();
        services.AddScoped<ContractCareActivityService>();
        services.AddScoped<ContractReminderService>();
        services.AddScoped<ContractReviewService>();
        services.AddScoped<IContractBoqCeilingService, ContractBoqCeilingService>();
        services.AddScoped<OpportunityAssessmentService>();
        services.AddHostedService<ContractReminderWorker>();
        services.AddScoped<WorkPackageApprovalEmailService>();
        services.AddScoped<ProjectScheduleNotifier>();
        services.AddScoped<ProjectClosureEmails>();
        services.AddScoped<ContractCareIdempotencyGuard>();
        services.AddScoped<ContinuationCreateIdempotencyGuard>();
        services.AddScoped<ContractMilestoneNotificationService>();
        services.AddScoped<WarrantyReminderService>();
        services.AddScoped<ComplaintOverdueReminderService>();
        services.AddScoped<EquipmentReminderService>();
        services.AddScoped<IPaymentDemandTemplateService, PaymentDemandTemplateService>();
        services.AddScoped<IPaymentDemandService, PaymentDemandService>();
        services.AddHostedService<ContractMilestoneDueWorker>();
        services.AddScoped<IContractAppendixService, ContractAppendixService>();
        services.AddScoped<IContractAttachmentService, ContractAttachmentService>();
        services.AddScoped<ICapabilityDocumentService, CapabilityDocumentService>();
        services.AddScoped<ITenderService, TenderService>();
        services.AddScoped<ITenderEstimateService, TenderEstimateService>();
        services.AddScoped<ISurveyService, SurveyService>();
        services.AddScoped<ISurveyConditionService, SurveyConditionService>();
        services.AddScoped<ISurveyMediaService, SurveyMediaService>();
        services.AddScoped<ISurveyMediaStorageService, SurveyMediaStorageService>();
        services.AddScoped<IProjectDriveSyncProcessor, ProjectDriveSyncProcessor>();
        services.AddScoped<IProjectDriveFolderService, ProjectDriveFolderService>();
        services.AddScoped<IProjectDriveAccessSync, ProjectDriveAccessSync>();
        services.AddSingleton<IProjectDriveClaimRenewer, ProjectDriveClaimRenewer>();
        services.AddSingleton<IProjectDriveClaimLease, ProjectDriveClaimLease>();
        services.AddScoped<IGoogleDriveSettingsStore, GoogleDriveSettingsStore>();
        services.AddScoped<GoogleDriveOAuthService>();
        services.AddScoped<IGoogleDriveAdapter, GoogleDriveAdapter>();
        services.AddSingleton(new HardDeleteFileOptions());
        services.AddScoped<IHardDeleteFileService, HardDeleteFileService>();
        services.AddScoped<IProjectHardDeletePlanService, ProjectHardDeletePlanService>();
        services.AddScoped<ICrmHardDeletePlanService, CrmHardDeletePlanService>();
        services.AddScoped<IBusinessRootHardDeletePlanService, BusinessRootHardDeletePlanService>();
        services.AddScoped<IBusinessRootHardDeleteService, BusinessRootHardDeleteService>();
        services.AddScoped<IHardDeleteResourceHandler, DesignProjectHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, OperationalProjectHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, CustomerHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, LeadHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, TenderHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, QuoteHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, OpportunityHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, ContractHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, SurveyHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, VendorHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandler, CapabilityDocumentHardDeleteHandler>();
        services.AddScoped<IHardDeleteResourceHandlerRegistry, HardDeleteResourceHandlerRegistry>();
        services.AddScoped<IHardDeleteOperationService, HardDeleteOperationService>();
        services.AddScoped<IVendorDocumentUploadCleanupService, VendorDocumentUploadCleanupService>();
        services.AddScoped<UploadSessionService>();
        services.AddScoped<IOperationalProjectService, OperationalProjectService>();
        services.AddScoped<IProjectAccessService, ProjectAccessService>();
        services.AddScoped<IRequestLanguage, RequestLanguage>();
        services.AddScoped<ILegacyProjectTeamSyncService, LegacyProjectTeamSyncService>();
        services.AddScoped<IProjectTeamService, ProjectTeamService>();
        services.AddScoped<IDepartmentWorkPackageService, DepartmentWorkPackageService>();
        services.AddScoped<ITenderPlanningService, TenderPlanningService>();
        services.AddScoped<IVariationOrderService, VariationOrderService>();
        services.AddScoped<IVariationOrderConfirmationService, VariationOrderConfirmationService>();
        services.AddScoped<IScheduleExtensionService, ScheduleExtensionService>();
        services.AddScoped<IComplaintWorkTaskService, ComplaintWorkTaskService>();
        services.AddScoped<IProjectComplaintService, ProjectComplaintService>();
        services.AddScoped<IProjectClosureService, ProjectClosureService>();
        services.AddScoped<IEquipmentService, EquipmentService>();
        services.AddScoped<IEquipmentAttachmentService, EquipmentAttachmentService>();
        services.AddScoped<IEquipmentTransferService, EquipmentTransferService>();
        services.AddScoped<IEquipmentRequestService, EquipmentRequestService>();
        services.AddScoped<IRfiService, RfiService>();
        services.AddScoped<ISiteSubmittalService, SiteSubmittalService>();
        services.AddScoped<ISiteSubmittalRegisterExportService, SiteSubmittalRegisterExportService>();
        services.AddScoped<IMaterialSampleService, MaterialSampleService>();
        services.AddScoped<IMaterialSampleRegisterExportService, MaterialSampleRegisterExportService>();
        services.AddScoped<IRfiRegisterExportService, RfiRegisterExportService>();
        services.AddScoped<MyWorkService>();
        services.AddScoped<IPersonalTaskService, PersonalTaskService>();
        services.AddScoped<PendingApprovalService>();
        services.AddScoped<IApprovalDelegationService, ApprovalDelegationService>();
        services.AddScoped<DailyWorkReportService>();
        services.AddScoped<WorkTaskAttachmentService>();
        services.AddScoped<WorkTaskAttachmentIdempotencyGuard>();
        services.AddScoped<ProjectAssignmentAttachmentService>();
        services.AddScoped<ProjectAssignmentCommentService>();
        services.AddScoped<ProjectAssignmentAttachmentIdempotencyGuard>();
        services.AddScoped<KpiCalculator>();
        services.AddScoped<IKpiService, KpiService>();
        services.AddHostedService<KpiCalculationBackgroundService>();
        services.AddScoped<IDetailDesignScheduleService, DetailDesignScheduleService>();
        services.AddScoped<IProjectScheduleService, ProjectScheduleService>();
        services.AddScoped<IProjectScheduleProgressService, ProjectScheduleProgressService>();
        services.AddScoped<IDesignAcceptanceMilestoneService, DesignAcceptanceMilestoneService>();
        services.AddScoped<IDesignReviewService, DesignReviewService>();
        services.AddScoped<IDesignRecordCancellationService, DesignRecordCancellationService>();
        services.AddScoped<IProjectReportService, ProjectReportService>();
        services.AddScoped<CmPortfolioService>();
        services.AddScoped<ProjectDocumentService>();
        services.AddScoped<IProjectDocumentService>(provider => provider.GetRequiredService<ProjectDocumentService>());
        services.AddScoped<IProjectDocumentStagingService>(provider => provider.GetRequiredService<ProjectDocumentService>());
        services.AddScoped<ILockedRecordPdfService, LockedRecordPdfService>();
        services.AddScoped<IProjectDocumentStorageService, ProjectDocumentStorageService>();
        services.AddScoped<IDesignProjectService, DesignProjectService>();
        services.AddScoped<IBusinessDocumentStorageService, BusinessDocumentStorageService>();
        services.AddScoped<ProjectBoqWorkbookService>();
        services.AddScoped<IPermitChecklistService, PermitChecklistService>();
        services.AddScoped<IPermitRemovalService, PermitRemovalService>();
        services.AddScoped<IPermitExemptionService, PermitExemptionService>();
        services.AddScoped<IHrRequestService, HrRequestService>();
        services.AddScoped<IPermitDesignTaskService, PermitDesignTaskService>();
        services.AddScoped<ILegalActivationService, LegalActivationService>();
        services.AddScoped<LegalChecklistTemplateService>();
        services.AddScoped<IConceptOptionService, ConceptOptionService>();
        services.AddScoped<IConceptDossierService, ConceptDossierService>();
        services.AddScoped<IBasicDesignDocService, BasicDesignDocService>();
        services.AddScoped<IShopDrawingService, ShopDrawingService>();
        services.AddScoped<IDrawingRevisionService, DrawingRevisionService>();
        services.AddScoped<IIfcReleaseService, IfcReleaseService>();
        services.AddScoped<ProcurementIfcService>();
        services.AddScoped<IConstructionTaskService, ConstructionTaskService>();
        services.AddScoped<ISiteDiaryService, SiteDiaryService>();
        services.AddScoped<IPunchItemService, PunchItemService>();
        services.AddScoped<IPunchEvidenceService, PunchEvidenceService>();
        services.AddScoped<IHseViolationService, HseViolationService>();
        services.AddScoped<IHseFineService, HseFineService>();
        services.AddScoped<IHseIncidentAlerts, HseIncidentAlerts>();
        services.AddScoped<IHseViolationEvidenceService, HseViolationEvidenceService>();
        services.AddScoped<IConstructionOperationsService, ConstructionOperationsService>();
        services.AddScoped<ISiteRecordArchiveService, SiteRecordArchiveService>();
        services.AddScoped<ISiteArchivePolicy, ConstructionTaskArchivePolicy>();
        services.AddScoped<ISiteArchivePolicy, PunchItemArchivePolicy>();
        services.AddScoped<ISiteArchivePolicy, HseViolationArchivePolicy>();
        services.AddScoped<ISiteArchivePolicy, QaQcDossierArchivePolicy>();
        services.AddScoped<ISiteArchivePolicy, ResourceRequestArchivePolicy>();
        services.AddScoped<ISiteArchivePolicy, QsBatchArchivePolicy>();
        services.AddScoped<ISalesRecordArchiveService, SalesRecordArchiveService>();
        services.AddSingleton<QuoteSendGate>();
        services.AddScoped<ISalesArchivePolicy, CustomerArchivePolicy>();
        services.AddScoped<ISalesArchivePolicy, LeadArchivePolicy>();
        services.AddScoped<ISalesArchivePolicy, OpportunityArchivePolicy>();
        services.AddScoped<ISalesArchivePolicy, QuoteArchivePolicy>();
        services.AddScoped<ISalesArchivePolicy, SurveyArchivePolicy>();
        services.AddScoped<ISalesArchivePolicy, TenderArchivePolicy>();
        services.AddScoped<ISalesArchivePolicy, CapabilityArchivePolicy>();
        services.AddScoped<IQuantityPlanService, QuantityPlanService>();
        services.AddScoped<IBoqComparisonService, BoqComparisonService>();
        services.AddScoped<IConstructionRegisterService, ConstructionRegisterService>();
        services.AddScoped<IQaQcAcceptanceService, QaQcAcceptanceService>();
        services.AddScoped<CmScheduleService>();
        services.AddScoped<IConstructionPreparationChangeService, ConstructionPreparationChangeService>();
        services.AddScoped<ConstructionPreparationChangeNotifier>();
        services.AddScoped<CmScheduleNotifier>();
        services.AddScoped<QuantityPlanNotifier>();
        services.AddHostedService<CmScheduleWorker>();
        services.AddHostedService<ProjectScheduleProgressWorker>();
        services.AddScoped<IRollingPlanService, RollingPlanService>();
        services.AddHostedService<RollingPlanWorker>();
        services.AddHostedService<HrResignationWorker>();
        services.AddScoped<ConstructionProcurementService>();
        services.AddScoped<IProcurementService, ProcurementService>();
        services.AddScoped<IProcurementRegisterService, ProcurementRegisterService>();

        services.AddScoped<RfqService>();
        services.AddScoped<RfqIdempotencyGuard>();
        services.AddScoped<DesignReviewCommentIdempotencyGuard>();
        services.AddScoped<BasicDesignDocReplayGuard>();
        services.AddScoped<ComplaintReplayGuard>();
        services.AddScoped<ConceptOptionReplayGuard>();
        services.AddScoped<ContractReplayGuard>();
        services.AddScoped<EquipmentRequestReplayGuard>();
        services.AddScoped<EquipmentTransferReplayGuard>();
        services.AddScoped<KpiReplayGuard>();
        services.AddScoped<LeadReplayGuard>();
        services.AddScoped<OpportunityReplayGuard>();
        services.AddScoped<PaymentBatchReplayGuard>();
        services.AddScoped<PaymentRequestReplayGuard>();
        services.AddScoped<PermitDesignAssignmentReplayGuard>();
        services.AddScoped<PermitReplayGuard>();
        services.AddScoped<PunchItemReplayGuard>();
        services.AddScoped<ProjectClosureReplayGuard>();
        services.AddScoped<ProjectScheduleReplayGuard>();
        services.AddScoped<QuoteReplayGuard>();
        services.AddScoped<RfiAssignmentReplayGuard>();
        services.AddScoped<RfqSelectionReplayGuard>();
        services.AddScoped<ShopDrawingReplayGuard>();
        services.AddScoped<SurveyReplayGuard>();
        services.AddScoped<TenderReplayGuard>();
        services.AddScoped<VendorRfqReplayGuard>();
        services.AddScoped<WorkPackageReplayGuard>();
        services.AddScoped<WorkTaskReplayGuard>();
        services.AddHostedService<RfqOverdueWorker>();
        services.AddScoped<IProjectMeetingService, ProjectMeetingService>();
        services.AddScoped<IWeeklySummaryService, WeeklySummaryService>();
        services.AddScoped<WorkTaskOverdueReminderService>();
        services.AddHostedService<WorkTaskOverdueReminderWorker>();
        services.AddScoped<CrmDueReminderService>();
        services.AddScoped<SalesFunnelService>();
        services.AddScoped<DesignApprovalInboxService>();
        services.AddScoped<ContactLeadService>();
        services.AddHostedService<CrmReminderWorker>();
        services.AddScoped<IfcApprovalReminderService>();
        services.AddHostedService<IfcApprovalReminderWorker>();
        services.AddScoped<MaterialSampleReminderService>();
        services.AddHostedService<MaterialSampleReminderWorker>();
        services.AddScoped<IMaterialAlertService, MaterialAlertService>();
        services.AddScoped<IContractReceiptService, ContractReceiptService>();
        services.AddScoped<ICashFlowService, CashFlowService>();
        services.AddScoped<IFinanceOverviewService, FinanceOverviewService>();
        services.AddScoped<IVoucherService, VoucherService>();
        services.AddScoped<ITaxTaskService, TaxTaskService>();
        services.AddScoped<ILoanService, LoanService>();
        services.AddScoped<IProjectProfitService, ProjectProfitService>();
        services.AddScoped<IWorkOverviewService, WorkOverviewService>();
        services.AddScoped<ICostPlanService, CostPlanService>();
        services.AddScoped<IFinanceService, FinanceService>();
        services.AddScoped<IPaymentBatchService, PaymentBatchService>();
        services.AddScoped<PaymentBatchEmails>();
        services.AddScoped<IAcceptanceRecordService, AcceptanceRecordService>();
        services.AddScoped<IAsBuiltDocumentService, AsBuiltDocumentService>();
        services.AddScoped<IHandoverRecordService, HandoverRecordService>();
        services.AddScoped<HostedImageService>();
        services.AddScoped<AsBuiltDocumentCategoryService>();

        // Content services
        services.AddScoped<ActivityService>();
        services.AddScoped<ActivityCategoryService>();
        services.AddScoped<EmploymentTypeService>();
        services.AddScoped<RecruitmentDropdownOptionService>();
        services.AddScoped<JobPositionService>();
        services.AddScoped<JobApplicationService>();
        services.AddScoped<SiteSettingsService>();
        services.AddScoped<NewsService>();
        services.AddScoped<NewsCategoryService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<ProjectCategoryService>();
        services.AddScoped<ServiceItemService>();
        services.AddScoped<LogoService>();
        services.AddScoped<ProcessService>();
        services.AddScoped<SlideshowService>();
        services.AddScoped<AboutSectionService>();
        services.AddScoped<ContactMessageService>();

        // Translation services
        services.AddScoped<TranslationService>();
        services.AddScoped<EntityTranslationService>();

        services.AddScoped<IManagedFileReferenceProvider, ManagedFileReferenceProvider>();
        services.AddScoped<IOrphanedManagedFileCleanupService, OrphanedManagedFileCleanupService>();
        services.AddHostedService<OrphanedManagedFileCleanupWorker>();
        services.AddHostedService<DisabledWorkTaskRetentionWorker>();
        services.AddHostedService<VendorDocumentUploadCleanupWorker>();
        services.AddHostedService<UploadSessionCleanupWorker>();
        services.AddHostedService<ProjectDriveSyncService>();
        services.AddHostedService<HardDeleteRetryWorker>();

        // Audit logging (non-blocking queue + background writer + retention sweeper)
        services.AddHttpContextAccessor();
        services.AddSingleton<Services.Audit.AuditLogQueue>();
        services.AddSingleton<Services.Audit.IAuditLogger, Services.Audit.AuditLogger>();
        services.AddHostedService<Services.Audit.AuditLogWriterService>();
        services.AddHostedService<Services.Audit.AuditLogRetentionService>();

        return services;
    }
}
