import { formatDate } from "@/lib/displaySettings";

export const RFQ_FEW_QUOTES_ERRORS = {
  justificationRequired: "RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED",
  reasonNotAllowed: "RFQ_FEW_QUOTES_REASON_NOT_ALLOWED",
} as const;

/** The translation key of a coded KPI error or lock blocker, e.g. KPI_LOCK_REVIEW_MISSING. */
export const kpiCodeKey = (code: string) =>
  `kpi.error.${code
    .replace(/^KPI_/, "")
    .toLowerCase()
    .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`;

type Translate = (key: string, params?: Record<string, string | number>) => string;

export const BOQ_EXCESS_CONFIRM_REQUIRED = "BOQ_EXCESS_CONFIRM_REQUIRED";
export const LATE_REASON_REQUIRED = "RESOURCE_REQUEST_LATE_REASON_REQUIRED";

/**
 * Business errors with a stable code, and for some the values their message needs (a person,
 * a step, a role), so the reason reads in the user's language with those details. The one
 * table every error path uses.
 */
const CODED_ERRORS: Record<string, string> = {
  DESIGN_CONCEPT_EDIT_REQUIRED: "concepts.dossier.editRequired",
  BUSINESS_FILE_TOO_LARGE: "designFiles.tooLargeAskAdmin",
  TWO_FACTOR_CODE_INVALID: "auth.twoFactor.err.invalid",
  TWO_FACTOR_THROTTLED: "auth.twoFactor.err.throttled",
  TWO_FACTOR_LOCKED: "auth.twoFactor.err.locked",
  TWO_FACTOR_EXPIRED: "auth.twoFactor.err.expired",
  EMAIL_DOMAIN_NOT_ALLOWED: "adminSettings.emailDomain.notAllowed",
  EMAIL_DOMAIN_INVALID: "adminSettings.emailDomain.errInvalid",
  EMAIL_DOMAIN_WOULD_LOCK_OUT: "adminSettings.emailDomain.errLockOut",
  MEETING_DATE_INVALID: "meetings.error.date",
  MEETING_TITLE_INVALID: "meetings.error.title",
  MEETING_ATTENDEES_TOO_LONG: "meetings.error.attendees",
  MEETING_CONTENT_TOO_LONG: "meetings.error.content",
  MEETING_TOO_MANY_CONCLUSIONS: "meetings.error.tooManyConclusions",
  MEETING_CONCLUSION_INVALID: "meetings.error.conclusion",
  MEETING_CONCLUSION_LOCKED: "meetings.error.locked",
  MEETING_CHANGED: "meetings.error.changed",
  MEETING_DUE_INVALID: "meetings.error.due",
  MEETING_SCHEDULE_ITEM_INVALID: "meetings.error.scheduleItem",
  MEETING_SAME_PERSON: "meetings.error.samePerson",
  MEETING_ASSIGNEE_INVALID: "meetings.error.assignee",
  MEETING_CONFIRMER_INVALID: "meetings.error.confirmer",
  MEETING_NOT_ON_TEAM: "meetings.error.notOnTeam",
  MEETING_PROJECT_CLOSED: "meetings.error.projectClosed",
  WEEKLY_SUMMARY_TIME_INVALID: "meetings.error.summaryTime",
  SCHEDULE_OVERRUN_REASON_REQUIRED: "scheduleOverrun.error.reasonRequired",
  PAYMENT_BATCH_RUN_CHANGED: "finance.batch.error.runChanged",
  PAYMENT_BATCH_CUTOFF_NOT_PASSED: "finance.batch.error.cutoffNotPassed",
  PAYMENT_BATCH_EMPTY: "finance.batch.error.empty",
  PAYMENT_BATCH_NO_APPROVER: "finance.batch.error.noApprover",
  PAYMENT_BATCH_APPROVER_INVALID: "finance.batch.error.approverInvalid",
  PAYMENT_BATCH_NOT_APPROVER: "finance.batch.error.notApprover",
  PAYMENT_BATCH_SELF_APPROVAL: "finance.batch.error.selfApproval",
  PAYMENT_BATCH_ITEM_DECIDED: "finance.batch.error.itemDecided",
  PAYMENT_BATCH_REASON_REQUIRED: "finance.batch.error.reasonRequired",
  PAYMENT_BATCH_QS_INVALID: "finance.batch.error.qsInvalid",
  PAYMENT_BATCH_DECIDED: "finance.batch.error.decided",
  PAYMENT_APPROVE_IN_BATCH_ONLY: "finance.payments.error.batchOnly",
  PAYMENT_IN_BATCH: "finance.payments.error.inBatch",
  PAYMENT_BEFORE_PAY_DAY: "finance.payments.error.beforePayDay",
  HSE_INDEPENDENT_REVIEW_REQUIRED: "hse.independentReviewRequired",
  HSE_EVIDENCE_INVALID: "hse.error.evidenceInvalid",
  HSE_DUTY_FILE_INVALID: "hse.error.dutyFileInvalid",
  HSE_EVIDENCE_STATUS: "hse.error.evidenceStatus",
  HSE_EVIDENCE_ROUND_CHANGED: "hse.error.evidenceRoundChanged",
  HSE_REMEDIATION_INCOMPLETE: "hse.error.remediationIncomplete",
  HSE_CLOSE_EVIDENCE_REQUIRED: "hse.error.closeFilesMissing",
  HSE_REOPEN_STATUS: "hse.error.reopenStatus",
  HSE_EVIDENCE_MISSING: "hse.error.evidenceMissing",
  HSE_INCIDENT_KIND: "hse.error.incidentKind",
  HSE_INCIDENT_CAUSE_REQUIRED: "hse.error.incidentCauseRequired",
  HSE_DECLARATIONS_PENDING: "hse.error.declarationsPending",
  HSE_DECLARATION_INVALID: "hse.error.declarationInvalid",
  HSE_EXEMPTION_PM_ONLY: "hse.error.exemptionByManager",
  IFC_RELEASED_FILE_CHANGED: "procurement.ifc.fileChanged",
  CONTRACT_SIGNED_SCAN_REQUIRED: "contracts.detail.transition.needScan",
  CONTRACT_NOT_SIGNED: "contracts.cancel.error.notSigned",
  CONTRACT_TYPE_LOCKED_BY_PAYMENTS: "contracts.error.typeLockedByPayments",
  CONTRACT_NOTE_TOO_LONG: "contracts.cancel.error.noteTooLong",
  CONTRACT_CANCEL_REASON_INVALID: "contracts.cancel.error.reasonInvalid",
  CONTRACT_REVIEW_NOT_DRAFT: "contracts.review.error.notDraft",
  CONTRACT_REVIEW_REQUIRED: "contracts.review.error.required",
  CONTRACT_REVIEW_INVALID_REVIEWER: "contracts.review.error.invalidReviewer",
  CONTRACT_REVIEW_STEP_UNCHOSEN: "contracts.review.error.stepUnchosen",
  CONTRACT_REVIEW_EMPTY: "contracts.review.error.empty",
  CONTRACT_REVIEW_PERSON_TWICE: "contracts.review.error.personTwice",
  CONTRACT_REVIEW_REASON_REQUIRED: "contracts.review.error.reasonRequired",
  CONTRACT_REVIEW_NOT_PENDING: "contracts.review.error.notPending",
  CONTRACT_REVIEW_NOT_YOUR_TURN: "contracts.review.error.notYourTurn",
  CONTRACT_REVIEW_NOT_ALLOWED: "contracts.review.error.notEligible",
  CONTRACT_REVIEW_LOCKED: "contracts.review.error.locked",
  BOQ_LINE_NOT_SELECTABLE: "boqWorkbook.error.lineNotSelectable",
  BOQ_LINE_UNIT_MISSING: "boqWorkbook.error.lineUnitMissing",
  BOQ_FORECAST_QUANTITY_INVALID: "procurement.boq.forecast.error.quantity",
  BOQ_FORECAST_LINE_NOT_CURRENT: "procurement.boq.forecast.error.notCurrent",
  BOQ_FORECAST_STALE: "procurement.boq.forecast.error.stale",
  BOQ_FORECAST_NOT_APPLICABLE: "procurement.boq.forecast.error.notApplicable",
  PROCUREMENT_PROJECT_CLOSED: "procurement.error.projectClosed",
  [BOQ_EXCESS_CONFIRM_REQUIRED]: "procurement.boqExcess.changed",
  CONTRACT_BOQ_CEILING_EXCEEDED: "contracts.boqCeiling.error.exceeded",
  CONTRACT_BOQ_CEILING_MODE_INVALID: "contracts.boqCeiling.error.modeInvalid",
  OPPORTUNITY_GATE1_REQUIRED: "opportunities.assessment.error.gateRequired",
  QUOTE_OPPORTUNITY_SELECTION_MISMATCH: "quotes.opportunityPicker.selectionMismatch",
  QUOTE_OPPORTUNITY_PROJECT_REQUIRED: "quotes.opportunityPicker.linkProject",
  OPPORTUNITY_ASSESSMENT_INCOMPLETE: "opportunities.assessment.error.incomplete",
  OPPORTUNITY_ASSESSMENT_SURVEY_REQUIRED: "opportunities.assessment.error.surveyRequired",
  SURVEY_GATE1_EVIDENCE: "surveys.error.gateEvidence",
  OPPORTUNITY_ASSESSMENT_OWNER_ONLY: "opportunities.assessment.error.ownerOrViewAll",
  OPPORTUNITY_ASSESSMENT_NOT_DRAFT: "opportunities.assessment.error.notDraft",
  OPPORTUNITY_ASSESSMENT_NOTE_REQUIRED: "opportunities.assessment.error.noteRequired",
  OPPORTUNITY_ASSESSMENT_NOT_NEEDED: "opportunities.assessment.error.notNeeded",
  OPPORTUNITY_ASSESSMENT_STEP_UNCHOSEN: "opportunities.assessment.error.stepApproverMissing",
  OPPORTUNITY_ASSESSMENT_PERSON_TWICE: "opportunities.assessment.error.personTwice",
  OPPORTUNITY_ASSESSMENT_REASON_REQUIRED: "opportunities.assessment.error.reasonRequired",
  OPPORTUNITY_ASSESSMENT_STOP_REASON_REQUIRED: "opportunities.assessment.error.stopReasonRequired",
  OPPORTUNITY_ASSESSMENT_STOP_NOT_LAST: "opportunities.assessment.error.stopNotLast",
  OPPORTUNITY_ASSESSMENT_NOT_PENDING: "opportunities.assessment.error.notPending",
  OPPORTUNITY_ASSESSMENT_NOT_YOUR_TURN: "opportunities.assessment.error.notYourTurn",
  OPPORTUNITY_ASSESSMENT_NOT_ALLOWED: "opportunities.assessment.error.notEligible",
  CONTRACT_DIRECTION_LOCKED: "contracts.error.directionLocked",
  CONTRACT_DOWNSTREAM_DRAFT_ONLY: "contracts.error.downstreamDraftOnly",
  CONTRACT_REVIEWED_TERMS_LOCKED: "contracts.error.reviewedTermsLocked",
  CONTRACT_OPPORTUNITY_ACCESS_DENIED: "contracts.error.opportunityAccessDenied",
  CONTRACT_PROJECT_ACCESS_DENIED: "contracts.error.projectAccessDenied",
  CONTRACT_SCOPE_LOCKED: "contracts.error.scopeLocked",
  ACCEPTANCE_SELF_REVIEW: "acceptance.error.selfReview",
  ACCEPTANCE_REJECT_NEEDS_REVIEWER: "acceptance.error.rejectNeedsReviewer",
  SITE_DIARY_SELF_CONFIRM: "siteDiary.error.selfConfirm",
  LEGAL_MEMBER_INVALID: "people.legalMemberInvalid",
  LEGAL_CHANGE_REASON_REQUIRED: "legalTemplates.changeReasonRequired",
  LEGAL_TEMPLATE_PRIORITY_INVALID: "legalTemplates.priorityHint",
  LEGAL_TEMPLATE_TYPE_REQUIRED: "legalTemplates.pickTypeFirst",
  LEGAL_TEMPLATE_MATCH_INVALID: "legalTemplates.error.inactive",
  LEGAL_TEMPLATE_NOT_PUBLISHED: "legalTemplates.error.unavailable",
  CONCURRENCY_CONFLICT: "common.error.CONCURRENT_UPDATE_RETRY",
  LEGAL_DOCUMENTS_TOO_LONG: "legalTemplates.catalogue.documentsLimit",
  LEGAL_PROCESSING_DAYS_INVALID: "legalTemplates.catalogue.daysHint",
  LEGAL_PERMIT_REMOVE_BLOCKS_START: "permits.removal.gatesStart",
  LEGAL_PERMIT_REMOVE_STARTED: "permits.removal.started",
  LEGAL_PACKAGE_CLOSED: "permits.removal.packageClosed",
  LEGAL_REASON_REQUIRED: "permits.removal.reasonRequired",
  PERMIT_EXEMPTION_REASON_REQUIRED: "permits.exemption.error.reasonRequired",
  PERMIT_EXEMPTION_NOT_GATING: "permits.exemption.error.notGating",
  PERMIT_EXEMPTION_NOT_NEEDED: "permits.exemption.error.notNeeded",
  PERMIT_EXEMPTION_ALREADY_OPEN: "permits.exemption.error.alreadyOpen",
  PERMIT_EXEMPTION_STARTED: "permits.exemption.error.started",
  PERMIT_EXEMPTION_SELF_APPROVAL: "permits.exemption.error.selfApproval",
  PERMIT_EXEMPTION_NOT_PENDING: "permits.exemption.error.notPending",
  PERMIT_EXEMPTION_NOT_OPEN: "permits.exemption.error.notOpen",
  PERMIT_EXEMPTION_FORBIDDEN: "permits.exemption.error.forbidden",
  PUNCH_DESIGN_MEMBER_INVALID: "people.designMemberInvalid",
  WORK_PACKAGE_NOT_COMPLETABLE: "workPackages.error.notCompletable",
  WORK_TASK_SUBTASK_CONFIRMATION_REQUIRED: "workPackages.error.subtaskConfirmationRequired",
  WORK_TASK_SUBTASKS_NOT_READY: "workPackages.error.subtasksNotReady",
  WORK_TASK_OPERATE_FORBIDDEN: "workPackages.error.taskOperateForbidden",
  WORK_PACKAGE_PRICE_APPROVER_NOT_ELIGIBLE: "workPackages.error.priceApproverNotEligible",
  WORK_PACKAGE_PRICE_APPROVAL_REVOKED: "workPackages.error.priceApprovalRevoked",
  WORK_TASK_HIERARCHY_DEPENDENCY_INVALID: "workPackages.error.hierarchyDependency",
  OPERATIONAL_PROJECT_CUSTOMER_IN_USE: "operationalProjects.error.customerInUseWithArchived",
  OPERATIONAL_PROJECT_CODE_LOCKED: "operationalProjects.error.codeLocked",
  DESIGN_RECORDS_DELETE_PERMISSION_REQUIRED: "operationalProjects.error.designRecordsDeleteRight",
  PROJECT_COMPLETE_VIA_GATE_7: "operationalProjects.error.completeViaGate7",
  PROJECT_CANCEL_BLOCKED: "operationalProjects.error.cancelBlocked",
  PROJECT_CANCEL_REASON_REQUIRED: "operationalProjects.cancel.reasonRequired",
  PROJECT_CANCELLED_CONTRACT: "contracts.error.projectCancelled",
  PROJECT_CANCELLED_RECORD_ACTION: "operationalProjects.error.cancelledRecordAction",
  PROJECT_CLOSED_READ_ONLY: "operationalProjects.error.closedReadOnly",
  SITE_DIARY_HANDOVER_REQUIRED: "siteDiary.error.handoverRequired",
  SITE_DIARY_DATE_TAKEN: "siteDiary.error.dateTaken",
  SITE_DIARY_ARCHIVE_REASON_INVALID: "siteDiary.error.archiveReasonInvalid",
  SITE_DIARY_ALREADY_ARCHIVED: "siteDiary.error.alreadyArchived",
  SITE_DIARY_RESTORE_DATE_TAKEN: "siteDiary.error.restoreDateTaken",
  SITE_DIARY_RESTORE_EXPIRED: "siteDiary.error.restoreExpired",
  SITE_DIARY_NOT_ARCHIVED: "siteDiary.error.notArchived",
  SITE_DIARY_LOCKED_NEEDS_CONFIRM: "siteDiary.error.lockedNeedsConfirm",
  SITE_DIARY_DELETION_PLAN_CHANGED: "siteDiary.error.deletionPlanChanged",
  ARCHIVE_RETENTION_DAYS_INVALID: "archiveRetention.error.invalidDays",
  DESIGN_PROJECT_WITHOUT_PROJECT: "designProjects.error.withoutProject",
  DESIGN_PROJECT_OTHER_PROJECT: "designProjects.error.otherProject",
  CONSTRUCTION_PROJECT_REQUIRED: "construction.error.projectRequired",
  DESIGN_PUNCH_REQUIRES_DOSSIER: "punch.error.designNeedsDossier",
  PUNCH_CYCLE_CHANGED: "punch.error.cycleChanged",
  PUNCH_SOURCE_DOSSIER_FIXED: "punch.error.sourceDossierFixed",
  PUNCH_SOURCE_DOSSIER_DESIGN_ONLY: "punch.error.sourceDossierDesignOnly",
  PERSONAL_TASK_CLOSED: "myWork.error.personalClosed",
  PERSONAL_TASK_DATES: "myWork.error.personalDates",
  PERSONAL_TASK_NO_DEPARTMENT: "myWork.error.personalNoDepartment",
  CONSTRUCTION_CODE_CONFLICT: "construction.error.codeConflict",
  CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT: "construction.error.assigneeOutsideProject",
  CONSTRUCTION_ASSIGNEE_NO_TASK_VIEW: "construction.error.assigneeNoTaskView",
  CONSTRUCTION_PROGRESS_REPORTER_ONLY: "construction.error.progressReporterOnly",
  ROLLING_PLAN_WEEK_INVALID: "rollingPlans.error.weekInvalid",
  ROLLING_PLAN_NO_BASELINE: "rollingPlans.error.noBaseline",
  ROLLING_PLAN_EXISTS: "rollingPlans.error.exists",
  ROLLING_PLAN_LINE_INVALID: "rollingPlans.error.lineInvalid",
  ROLLING_PLAN_CAUSE_REQUIRED: "rollingPlans.error.causeRequired",
  ROLLING_PLAN_CLOSED: "rollingPlans.error.closed",
  ROLLING_PLAN_CAUSE_NOT_ALLOWED: "rollingPlans.error.causeNotAllowed",
  ROLLING_PLAN_LINE_LOCKED: "rollingPlans.error.lineLocked",
  APPROVAL_EMAIL_MISSING: "approvalEmail.error.missing",
  APPROVAL_RECIPIENT_LOCKED: "approvalEmail.error.locked",
  APPROVAL_NO_DECIDER: "approvalEmail.error.noDecider",
  DESIGN_STAGE_NOT_CURRENT: "designProjects.reviews.complete.error.DESIGN_STAGE_NOT_CURRENT",
  DESIGN_STAGE_FILES_MISSING: "designProjects.reviews.complete.error.DESIGN_STAGE_FILES_MISSING",
  DESIGN_STAGE_FILES_CHANGED: "designProjects.reviews.complete.error.DESIGN_STAGE_FILES_CHANGED",
  DESIGN_STAGE_REVIEW_OPEN: "designProjects.reviews.complete.error.DESIGN_STAGE_REVIEW_OPEN",
  DESIGN_STAGE_ACCEPTANCE_REQUIRED:
    "designProjects.reviews.complete.error.DESIGN_STAGE_ACCEPTANCE_REQUIRED",
  DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED:
    "designProjects.reviews.complete.error.DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED",
  DESIGN_STAGE_FEEDBACK_OPEN: "designProjects.reviews.complete.error.DESIGN_STAGE_FEEDBACK_OPEN",
  DESIGN_STAGE_DECISION_INVALID:
    "designProjects.reviews.complete.error.DESIGN_STAGE_DECISION_INVALID",
  DESIGN_STAGE_FORBIDDEN: "designProjects.reviews.complete.error.DESIGN_STAGE_FORBIDDEN",
  DESIGN_PROJECT_NOT_VIEWABLE: "construction.error.dossierNotViewable",
  DESIGN_PROJECT_NOT_FOUND: "construction.error.dossierNotFound",
  CONSTRUCTION_PROJECT_NOT_ON_TEAM: "construction.error.notOnTeam",
  CONSTRUCTION_RECORD_LOCKED: "recordArchive.error.locked",
  LOCKED_PDF_FAILED: "construction.error.lockedPdf",
  HANDOVER_RESPONSIBLE_CHANGE_FORBIDDEN: "handover.error.responsibleChangeForbidden",
  HANDOVER_TRIAL_RUN_REQUIRED: "handover.error.trialRunRequired",
  HANDOVER_TRIAL_RUN_NOTE_REQUIRED: "handover.error.trialRunNoteRequired",
  HANDOVER_RETURN_REASON_REQUIRED: "handover.error.returnReasonRequired",
  HANDOVER_REQUIRED_TEMPLATES_MISSING: "handover.error.requiredTemplatesMissing",
  REQUIRED_TEMPLATE_NOT_PUBLISHED: "construction.requiredTemplates.error.notPublished",
  REQUIRED_TEMPLATE_LISTED: "construction.requiredTemplates.error.listed",
  REQUIRED_TEMPLATE_APPROVED: "construction.requiredTemplates.error.approved",
  REQUIRED_TEMPLATE_REASON: "construction.requiredTemplates.error.reason",
  REQUIRED_TEMPLATE_STATE: "construction.requiredTemplates.error.state",
  REQUIRED_TEMPLATE_LOCKED: "construction.requiredTemplates.error.locked",
  PUNCH_CHANGED: "punch.error.changed",
  PUNCH_TRANSITION_REFUSED: "punch.error.transitionRefused",
  PUNCH_STATUS_REQUIRES_ACTION: "punch.error.statusRequiresAction",
  PUNCH_LOCKED: "punch.error.locked",
  PUNCH_PIN_INVALID: "punch.error.pinInvalid",
  PUNCH_EVIDENCE_INVALID: "punch.error.evidenceInvalid",
  PUNCH_EVIDENCE_MISSING: "punch.error.evidenceMissing",
  [RFQ_FEW_QUOTES_ERRORS.justificationRequired]: "rfq.error.fewQuotes",
  [RFQ_FEW_QUOTES_ERRORS.reasonNotAllowed]: "rfq.error.fewQuotesReasonNotAllowed",
  RFQ_MIN_QUOTES_INVALID: "rfq.settings.minimumQuotes.invalid",
  RFQ_DOCUMENTS_INVALID: "rfq.error.documentsInvalid",
  RFQ_VENDOR_INACTIVE: "rfq.error.vendorInactive",
  RFQ_TENDER_UNAVAILABLE: "rfq.tender.unavailable",
  RFQ_VENDOR_NOT_APPROVED: "rfq.error.vendorNotApproved",
  CONTRACT_VENDOR_NOT_APPROVED: "proc.vendors.error.notApproved",
  CONTRACT_VENDOR_UNUSABLE: "proc.vendors.error.unusableOnContract",
  VENDOR_NOT_APPROVED: "proc.vendors.error.alreadyApproved",
  VENDOR_ALREADY_APPROVED: "proc.vendors.error.alreadyApproved",
  VENDOR_SELF_APPROVAL: "proc.vendors.error.selfApproval",
  VENDOR_INACTIVE: "proc.vendors.error.inactive",
  VENDOR_APPROVAL_NOTE_INVALID: "proc.vendors.error.noteInvalid",
  RBAC_ROLE_GROUP_BY_DEPARTMENT: "adminRbac.error.roleGroupByDepartment",
  QUOTE_APPROVAL_NOT_PENDING: "quotes.error.notPending",
  QUOTE_APPROVAL_NOT_YOUR_TURN: "quotes.error.notYourTurn",
  QUOTE_APPROVAL_NOT_CHOSEN: "quotes.error.notChosen",
  QUOTE_APPROVAL_ROLE_LOST: "quotes.error.permissionLost",
  QUOTE_NEXT_APPROVER_UNAVAILABLE: "quotes.error.nextApproverNotEligible",
  QUOTE_MARGIN_BELOW_THRESHOLD: "quotes.error.marginBelowThreshold",
  QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED: "quotes.error.boqManualSubtotalRequired",
  QUOTE_MARGIN_THRESHOLD_INVALID: "quotes.marginThreshold.invalid",
  QUOTE_PENDING_LOCKED: "quotes.error.pendingLocked",
  QUOTE_APPROVAL_STEP_NO_APPROVER: "quotes.error.stepNoApprover",
  QUOTE_APPROVAL_STEP_UNCHOSEN: "quotes.error.stepUnchosen",
  QUOTE_APPROVAL_STEP_INVALID_APPROVER: "quotes.error.stepInvalidApprover",
  QUOTE_APPROVAL_CHAIN_CHANGED: "quotes.error.chainChanged",
  QUOTE_APPROVAL_PERSON_TWICE: "quotes.error.personTwice",
  QUOTE_RETURN_REASON_REQUIRED: "quotes.error.returnReasonRequired",
  QUOTE_FILE_EDIT_LOCKED: "quotes.error.fileEditLocked",
  QUOTE_FILE_LINK_FIELDS_IMMUTABLE: "quotes.error.fileLinkFieldsImmutable",
  QUOTE_FILE_CUSTOMER_EMAIL_DISABLED: "quotes.error.fileCustomerEmailDisabled",
  QUOTE_FILE_MAIN_REQUIRED: "quotes.error.fileMainRequired",
  QUOTE_FILE_MAIN_UPDATE_REQUIRED: "quotes.error.fileMainUpdateRequired",
  QUOTE_VALIDITY_REQUIRED: "quotes.error.validityRequired",
  QUOTE_TOTAL_REQUIRED: "quotes.error.totalRequired",
  QUOTE_TYPE_REQUIRED: "quotes.error.typeRequired",
  QUOTE_EXPECTED_COST_REQUIRED: "quotes.error.costRequired",
  QUOTE_FILE_FINANCE_APPROVAL_REQUIRED: "quotes.error.fileFinanceApprovalRequired",
  QUOTE_DOCUMENT_SUBMITTED_LOCKED: "quotes.error.documentSubmittedLocked",
  QUOTE_ACTIVE_CONTRACT_EXISTS: "quotes.error.activeContractExists",
  QUOTE_LINK_PROJECT_INVALID: "quotes.error.linkProjectInvalid",
  CONTRACT_QUOTE_NEEDS_PROJECT: "quotes.error.contractNeedsProject",
  CONTRACT_QUOTE_FINANCE_REVIEW_REQUIRED: "contracts.validation.quoteFinanceReviewRequired",
  CONTRACT_QUOTE_OUT_OF_SCOPE: "contracts.validation.quoteOutOfScope",
  TENDER_NAME_INVALID: "tenders.form.nameInvalid",
  TENDER_OPENING_BEFORE_RECEIPT: "tenders.form.openingBeforeReceipt",
  TENDER_SUBMISSION_DEADLINE_CANNOT_CLEAR: "tenders.deadline.cannotClear",
  GATE2_APPROVAL_REQUIRED: "tenders.plan.gateTwoApprovalRequired",
  TENDER_SUBMISSION_DEADLINE_REQUIRED: "tenders.deadline.requiredForGateTwo",
  TENDER_MARGIN_BELOW_THRESHOLD: "tenders.estimate.marginBelowThreshold",
  TENDER_LIBRARY_DOCUMENT_UNAVAILABLE: "tenders.plan.libraryDocumentUnavailable",
  DOSSIER_REQUIRED: "tenders.plan.dossierRequired",
  TENDER_PLAN_SECTION_INVALID: "tenders.plan.sectionInvalid",
  TENDER_CHECKLIST_SELF_VERIFY: "tenders.plan.selfVerify",
  TENDER_CHECKLIST_DUPLICATE_ITEM: "tenders.plan.duplicateItem",
  TENDER_CHECKLIST_ASSIGNEE_INVALID: "tenders.plan.assigneeInvalid",
  TENDER_CHECKLIST_FORBIDDEN: "tenders.plan.forbidden",
  TENDER_GATE_TWO_CHECKLIST_LOCKED: "tenders.plan.gateTwoLocked",
  TENDER_CHECKLIST_VERSION_REQUIRED: "tenders.plan.versionRequired",
  TENDER_CHECKLIST_VERSION_CONFLICT: "tenders.plan.versionConflict",
  OPPORTUNITY_QUOTE_PROJECT_CUSTOMER_MISMATCH: "quotes.error.opportunityProjectCustomerMismatch",
  QUOTE_UNSUCCESSFUL_REASON_REQUIRED: "quotes.error.unsuccessfulReasonRequired",
  QUOTE_APPROVAL_AUTHOR: "quotes.error.author",
  SHOP_REV_STAGE: "shopDrawing.rev.error.stage",
  SHOP_REV_NOT_RELEASED: "shopDrawing.rev.error.notReleased",
  SHOP_REV_SUPERSEDED: "shopDrawing.rev.error.superseded",
  SHOP_REV_OPEN_EXISTS: "shopDrawing.rev.error.openExists",
  SHOP_REV_REASON_INVALID: "shopDrawing.rev.error.reasonInvalid",
  SHOP_REV_NOTE_REQUIRED: "shopDrawing.rev.error.noteRequired",
  DRIVE_NOT_CONNECTED: "settings.drive.test.notConnected",
  DRIVE_INVALID_ROOT: "settings.drive.test.invalidRoot",
  DRIVE_RECONNECT_REQUIRED: "settings.drive.test.reconnectRequired",
  DRIVE_TEST_FAILED: "settings.drive.test.failed",
  DRIVE_FILE_MISSING: "operationalProjects.documents.error.fileMissing",
  DRIVE_CHECK_UNAVAILABLE: "operationalProjects.documents.error.checkUnavailable",
  DRIVE_FOLDER_MISSING: "operationalProjects.documents.error.folderMissing",
  DRIVE_FOLDER_MISPLACED: "operationalProjects.documents.error.folderMisplaced",
  DAILY_REPORT_NO_DEPARTMENT: "dailyReport.error.noDepartment",
  DAILY_REPORT_REVIEWED: "dailyReport.error.reviewed",
  DAILY_REPORT_OWN_REVIEW: "dailyReport.error.ownReview",
  USER_TOO_MANY_SUPER_ADMINS: "adminUsers.error.tooManySuperAdmins",
  USER_DEPARTMENT_REQUIRED: "adminUsers.validation.department",
  WORKFLOW_TOO_MANY_STEPS: "workflow.error.tooManySteps",
  WORKFLOW_QS_TWO_STEPS_REQUIRED: "workflow.error.qsTwoSteps",
  WORKFLOW_STEP_NAME_REQUIRED: "workflow.error.stepNameRequired",
  WORKFLOW_STEP_ROLES_REQUIRED: "workflow.error.stepRolesRequired",
  WORKFLOW_STEP_ROLE_INVALID: "workflow.error.stepRoleInvalid",
  APPROVAL_NO_HOLDER: "workflow.error.noHolder",
  MY_WORK_DUE_SOON_DAYS_INVALID: "myWork.error.dueSoonInvalid",
  WORK_TASK_OVERDUE_INTERVAL_INVALID: "myWork.error.overdueIntervalInvalid",
  PROJECT_RECORD_AUTHOR_CANNOT_DECIDE: "procurement.error.authorCannotDecide",
  PROJECT_RECORD_PM_OR_BOARD_ONLY: "procurement.error.pmOrBoardOnly",
  MATERIAL_REQUEST_BOARD_ONLY: "approval.limit.boardRequiredExceeded",
  BOARD_APPROVAL_LIMIT_UNSET: "approval.limit.boardRequiredUnset",
  BOARD_APPROVAL_LIMIT_EXCEEDED: "approval.limit.boardRequiredExceeded",
  RESOURCE_APPROVAL_WORKFLOW_REQUIRED: "procurement.error.resourceWorkflowRequired",
  RESOURCE_APPROVAL_CANDIDATE_REQUIRED: "procurement.error.resourceCandidateRequired",
  RESOURCE_APPROVAL_DISTINCT_APPROVERS_REQUIRED: "procurement.error.resourceDistinctApprovers",
  RESOURCE_APPROVAL_WRONG_DECIDER: "procurement.error.resourceWrongDecider",
  RESOURCE_APPROVAL_WRONG_SITE_CHECKER: "procurement.error.resourceWrongChecker",
  RESOURCE_APPROVAL_DECIDER_INVALID: "procurement.error.resourceDeciderInvalid",
  RESOURCE_APPROVAL_NOT_EDITABLE: "procurement.error.resourceNotEditable",
  RESOURCE_APPROVAL_RETURN_REASON_REQUIRED: "procurement.error.resourceReasonRequired",
  RESOURCE_APPROVAL_WRONG_STATE: "procurement.error.resourceWrongState",
  RESOURCE_APPROVAL_BOQ_REQUIRED: "procurement.error.resourceBoqRequired",
  RESOURCE_APPROVAL_BUDGET_REQUIRED: "procurement.error.resourceBudgetRequired",
  RESOURCE_APPROVAL_BOQ_EXCEEDED: "procurement.error.resourceBoqExceeded",
  MATERIAL_REQUEST_NEED_DATE_PAST: "procurement.error.requestDatePast",
  RESOURCE_REQUEST_LATE_REASON_REQUIRED: "procurement.error.lateReasonRequired",
  RESOURCE_REQUEST_LEAD_DAYS_INVALID: "procurement.error.leadDaysInvalid",
  CONSTRUCTION_EVIDENCE_LINKED: "error.CONSTRUCTION_EVIDENCE_LINKED",
  PROJECT_DOCUMENT_FINANCE_FOLDER: "error.PROJECT_DOCUMENT_FINANCE_FOLDER",
  PROJECT_DOCUMENT_NOT_READABLE: "error.PROJECT_DOCUMENT_NOT_READABLE",
  DESIGN_ACCEPTANCE_DOCUMENT_LINKED: "error.DESIGN_ACCEPTANCE_DOCUMENT_LINKED",
  DESIGN_REVIEW_DOCUMENT_SUBMITTED: "error.DESIGN_REVIEW_DOCUMENT_SUBMITTED",
  CONSTRUCTION_START_BLOCKED: "construction.cm.error.startBlocked",
  CONSTRUCTION_READINESS_NOT_EVALUATED: "construction.cm.error.notEvaluated",
  PROCUREMENT_LIMIT_INVALID: "procurement.limit.invalid",
  CONTRACT_APPENDIX_SUBMITTER_CANNOT_DECIDE: "contracts.error.appendixSubmitterCannotDecide",
  CONTRACT_APPENDIX_ARCHIVE_REASON_INVALID: "siteDiary.error.archiveReasonInvalid",
  CONTRACT_APPENDIX_LOCKED_NEEDS_APPROVER: "contracts.appendix.error.lockedNeedsApprover",
  CONTRACT_APPENDIX_ALREADY_ARCHIVED: "contracts.appendix.error.alreadyArchived",
  CONTRACT_APPENDIX_IN_USE: "contracts.appendix.error.inUse",
  CONTRACT_APPENDIX_NOT_ARCHIVED: "contracts.appendix.error.notArchived",
  CONTRACT_APPENDIX_RESTORE_EXPIRED: "contracts.appendix.error.restoreExpired",
  CONTRACT_APPENDIX_DELETION_PLAN_CHANGED: "contracts.appendix.error.planChanged",
  CONTRACT_APPENDIX_CONFIRMATION_MISMATCH: "contracts.appendix.error.confirmationMismatch",
  CONTRACT_APPENDIX_DELETION_BLOCKED: "contracts.appendix.error.deletionBlocked",
  RECORD_ARCHIVE_REASON_INVALID: "recordArchive.error.reason",
  RECORD_ALREADY_ARCHIVED: "recordArchive.error.alreadyArchived",
  RECORD_NOT_ARCHIVED: "recordArchive.error.notArchived",
  RECORD_ARCHIVED: "recordArchive.error.readOnly",
  RECORD_RESTORE_EXPIRED: "recordArchive.error.restoreExpired",
  RECORD_ARCHIVE_NEEDS_APPROVE: "recordArchive.error.needsApprovalPermission",
  RECORD_ARCHIVE_BLOCKED: "recordArchive.error.blocked",
  RECORD_ARCHIVE_IN_APPROVAL: "recordArchive.error.inApproval",
  RECORD_ARCHIVE_EMAIL_PENDING: "recordArchive.error.emailPending",
  RECORD_ARCHIVE_SENDING: "recordArchive.error.sending",
  RECORD_ARCHIVE_FILE_SYNCING: "recordArchive.error.fileSyncing",
  RECORD_PARENT_ARCHIVED: "recordArchive.error.parentArchived",
  CUSTOMER_ARCHIVE_BLOCKED: "customers.archive.error.blocked",
  CUSTOMER_ARCHIVE_PARENT: "customers.archive.error.parent",
  CUSTOMER_ARCHIVE_RELATED_PURGE: "customers.archive.error.relatedPurge",
  CUSTOMER_PURGE_FORBIDDEN: "customers.archive.error.purgePermission",
  CUSTOMER_PURGE_CONFLICT: "customers.archive.error.purgeConflict",
  RECORD_PURGE_IN_PROGRESS: "recordArchive.error.purgeInProgress",
  RECORD_IS_GATE_EVIDENCE: "recordArchive.error.evidenceInUse",
  RECORD_DELETION_PLAN_CHANGED: "recordArchive.error.planChanged",
  RECORD_CONFIRMATION_MISMATCH: "recordArchive.error.confirmation",
  RECORD_TITLE_TAKEN: "recordArchive.error.titleTaken",
  RECORD_HANDOVER_EXISTS: "recordArchive.error.handoverExists",
  RECORD_PURGE_BLOCKED: "recordArchive.error.purgeLinked",
  RECORD_ARCHIVE_CONFLICT: "recordArchive.error.bulkConflict",
  RECORD_ARCHIVE_BULK_LIMIT: "recordArchive.error.bulkLimit",
  RECORD_NOT_FOUND: "recordArchive.error.notFound",
  RECORD_SITE_ARCHIVE_BLOCKED: "recordArchive.error.siteBlocked",
  RECORD_QS_BATCH_ARCHIVED: "recordArchive.error.qsArchived",
  RECORD_SITE_PREDECESSOR_ARCHIVED: "recordArchive.error.predecessorArchived",
  RECORD_RESTORE_BOQ_CHANGED: "recordArchive.error.boqChanged",
  RECORD_RESTORE_BOQ_EXCEEDED: "recordArchive.error.boqExceeded",
  RECORD_RESTORE_WBS_REMOVED: "recordArchive.error.wbsRemoved",
  DELEGATION_DELEGATOR_INVALID: "delegation.error.delegatorInvalid",
  DELEGATION_DELEGATE_INVALID: "delegation.error.delegateInvalid",
  DELEGATION_PERMISSION_MISMATCH: "delegation.error.permissionMismatch",
  DELEGATION_HANDLE_PERMISSION_MISSING: "delegation.error.handlePermissionMissing",
  DELEGATION_DELEGATOR_NOT_HANDLER: "delegation.error.delegatorNotHandler",
  DELEGATION_START_IN_PAST: "delegation.error.startInPast",
  DELEGATION_END_BEFORE_START: "delegation.error.endBeforeStart",
  DELEGATION_SCOPE_INVALID: "delegation.error.scopeInvalid",
  DELEGATION_REASON_REQUIRED: "delegation.error.reasonRequired",
  DELEGATION_OVERLAP: "delegation.error.overlap",
  DELEGATION_REDELEGATION: "delegation.error.redelegation",
  DELEGATION_NOT_ALLOWED: "delegation.error.notAllowed",
  DELEGATION_BUSY: "delegation.error.busy",
  DELEGATION_NOT_REVOCABLE: "delegation.error.notRevocable",
  IFC_APPROVAL_FLOW_MISSING: "ifcRelease.error.IFC_APPROVAL_FLOW_MISSING",
  IFC_APPROVAL_FLOW_INVALID: "ifcRelease.error.flowInvalid",
  IFC_NOT_DRAFT: "ifcRelease.error.IFC_NOT_DRAFT",
  IFC_PENDING_LOCKED: "ifcRelease.error.IFC_PENDING_LOCKED",
  IFC_NOT_PENDING: "ifcRelease.error.IFC_NOT_PENDING",
  IFC_AUTHOR_IS_APPROVER: "ifcRelease.error.IFC_AUTHOR_IS_APPROVER",
  IFC_APPROVER_NOT_CHOSEN: "ifcRelease.error.approverNotChosen",
  IFC_APPROVER_TWICE: "ifcRelease.error.IFC_APPROVER_TWICE",
  IFC_NOT_YOUR_TURN: "ifcRelease.error.IFC_NOT_YOUR_TURN",
  IFC_NOT_ALLOWED: "ifcRelease.error.IFC_NOT_ALLOWED",
  IFC_APPROVER_ALREADY_DECIDED: "ifcRelease.error.IFC_APPROVER_ALREADY_DECIDED",
  IFC_RETURN_REASON_REQUIRED: "ifcRelease.error.IFC_RETURN_REASON_REQUIRED",
  IFC_WITHDRAW_NOT_AUTHOR: "ifcRelease.error.IFC_WITHDRAW_NOT_AUTHOR",
  PAYMENT_SITE_QS_REQUIRED: "finance.site.qsRequired",
  PAYMENT_SITE_FILE_REQUIRED: "finance.site.attachmentHelp",
  PAYMENT_SITE_ACCOUNTANT_INVALID: "financeControl.error.PAYMENT_SITE_ACCOUNTANT_INVALID",
  PAYMENT_FILE_LIMIT: "financeControl.error.PAYMENT_FILE_LIMIT",
  PAYMENT_FILE_INVALID: "financeControl.error.PAYMENT_FILE_INVALID",
  PAYMENT_FILE_DRAFT_ONLY: "financeControl.error.PAYMENT_FILE_DRAFT_ONLY",
  PAYMENT_FILE_INTERNAL_PATH: "financeControl.error.PAYMENT_FILE_INTERNAL_PATH",
  PAYMENT_FILE_PROJECT_CHANGE: "financeControl.error.PAYMENT_FILE_PROJECT_CHANGE",
  PAYMENT_OVER_CONTRACT: "financeControl.error.PAYMENT_OVER_CONTRACT",
  RECEIPT_CONTRACT_INVALID: "cashFlow.error.receiptContract",
  RECEIPT_AMOUNT_INVALID: "cashFlow.error.RECEIPT_AMOUNT_INVALID",
  RECEIPT_NOTE_INVALID: "cashFlow.error.RECEIPT_NOTE_INVALID",
  RECEIPT_DATE_INVALID: "cashFlow.error.RECEIPT_DATE_INVALID",
  CONTRACT_SETTLEMENT_BALANCE_DUE: "cashFlow.error.CONTRACT_SETTLEMENT_BALANCE_DUE",
  RECEIPT_EXCEEDS_CONTRACT: "cashFlow.error.RECEIPT_EXCEEDS_CONTRACT",
  RECEIPT_ACCOUNTANT_REQUIRED: "cashFlow.error.RECEIPT_ACCOUNTANT_REQUIRED",
  RECEIPT_ALREADY_REVERSED: "cashFlow.error.RECEIPT_ALREADY_REVERSED",
  RECEIPT_NOT_VERIFIABLE: "cashFlow.error.RECEIPT_NOT_VERIFIABLE",
  RECEIPT_REFERENCE_INVALID: "cashFlow.error.RECEIPT_REFERENCE_INVALID",
  RECEIPT_CONTRACT_LOCKED: "cashFlow.error.RECEIPT_CONTRACT_LOCKED",
  RECEIPT_VALUE_LOCKED: "cashFlow.error.RECEIPT_VALUE_LOCKED",
  RECEIPT_MILESTONE_LOCKED: "cashFlow.error.RECEIPT_MILESTONE_LOCKED",
  RECEIPT_PERCENT_LOCKED: "cashFlow.error.RECEIPT_PERCENT_LOCKED",
  MILESTONE_PAID_NEEDS_RECEIPT: "cashFlow.error.MILESTONE_PAID_NEEDS_RECEIPT",
  PAYMENT_NOT_REVERSIBLE: "cashFlow.error.PAYMENT_NOT_REVERSIBLE",
  CASH_RATE_INVALID: "cashFlow.error.CASH_RATE_INVALID",
  CASH_PERIOD_CLOSED: "cashFlow.error.CASH_PERIOD_CLOSED",
  CASH_REVERSAL_REASON_INVALID: "cashFlow.error.CASH_REVERSAL_REASON_INVALID",
  CASH_REVERSAL_DATE_INVALID: "cashFlow.error.CASH_REVERSAL_DATE_INVALID",
  CASH_YEAR_INVALID: "cashFlow.error.CASH_YEAR_INVALID",
  TAX_ASSIGNEE_NO_ACCESS: "taxTasks.error.assigneeNoAccess",
  TAX_CC_NO_ACCESS: "taxTasks.error.ccNoAccess",
  TAX_APPROVER_NO_ACCESS: "taxTasks.error.approverNoAccess",
  TAX_ASSIGNEE_NO_DEPARTMENT: "taxTasks.error.assigneeNoDepartment",
  TAX_APPROVER_REQUIRED: "taxTasks.error.approverRequired",
  LOAN_FIELD_INVALID: "loans.error.FIELD_INVALID",
  LOAN_OPENING_NOTE_REQUIRED: "loans.error.OPENING_NOTE_REQUIRED",
  LOAN_DATE_ORDER: "loans.error.DATE_ORDER",
  LOAN_NUMBER_DUPLICATE: "loans.error.NUMBER_DUPLICATE",
  LOAN_LIMIT_EXCEEDED: "loans.error.LIMIT_EXCEEDED",
  LOAN_AMOUNT_BELOW_USED: "loans.error.AMOUNT_BELOW_USED",
  LOAN_LOCKED_FIELD: "loans.error.LOCKED_FIELD",
  LOAN_HAS_DRAWDOWNS: "loans.error.HAS_DRAWDOWNS",
  LOAN_NOT_ACTIVE: "loans.error.NOT_ACTIVE",
  LOAN_NOT_SETTLEABLE: "loans.error.NOT_SETTLEABLE",
  LOAN_DRAWDOWN_HAS_REPAYMENT: "loans.error.DRAWDOWN_HAS_REPAYMENT",
  LOAN_SCHEDULE_EXCEEDS: "loans.error.SCHEDULE_EXCEEDS",
  LOAN_REPAYMENT_EXCEEDS: "loans.error.REPAYMENT_EXCEEDS",
  LOAN_REPAYMENT_REVERSED: "loans.error.REPAYMENT_REVERSED",
  LOAN_REASON_REQUIRED: "loans.error.REASON_REQUIRED",
  LOAN_FILE_INVALID: "loans.error.FILE_INVALID",
  LOAN_STALE: "loans.error.STALE",
  HSE_FINE_VIOLATION: "hse.fine.error.VIOLATION",
  HSE_FINE_CONTRACT: "hse.fine.error.CONTRACT",
  HSE_FINE_CLAUSES: "hse.fine.error.CLAUSES",
  HSE_FINE_AMOUNT: "hse.fine.error.AMOUNT",
  HSE_FINE_DOCUMENT: "hse.fine.error.DOCUMENT",
  HSE_FINE_STATE: "hse.fine.error.STATE",
  HSE_FINE_REASON: "hse.fine.error.REASON",
  HSE_FINE_WORKFLOW: "hse.fine.error.WORKFLOW",
  HSE_FINE_NO_APPROVER: "hse.fine.error.NO_APPROVER",
  HSE_FINE_APPROVER: "hse.fine.error.APPROVER",
  HSE_FINE_NOT_APPROVER: "hse.fine.error.NOT_APPROVER",
  HSE_FINE_DECISION: "hse.fine.error.DECISION",
  HSE_FINE_NOTICE: "hse.fine.error.NOTICE",
  HSE_FINE_CONSENT: "hse.fine.error.CONSENT",
  HSE_FINE_NOTICE_LOCKED: "hse.fine.error.NOTICE_LOCKED",
  HSE_FINE_COLLECTION_INVALID: "hse.fine.error.COLLECTION_INVALID",
  HSE_FINE_RECEIPT_DATE: "hse.fine.error.RECEIPT_DATE",
  HSE_FINE_RECEIPT_REFERENCE: "hse.fine.error.RECEIPT_REFERENCE",
  HSE_FINE_REVERSAL_DATE: "hse.fine.error.REVERSAL_DATE",
  HSE_FINE_RECEIPT_USED: "hse.fine.error.RECEIPT_USED",
  HSE_FINE_OPEN: "hse.fine.error.CANCEL_VIOLATION",
  HSE_FINE_LINKED: "hse.fine.error.LINKED",
  HSE_FINE_CONTRACT_LOCKED: "hse.fine.error.CONTRACT_LOCKED",
  HSE_FINE_LIMIT_INVALID: "hse.fine.error.LIMIT_INVALID",
  HSE_FINE_RECHECK_REQUIRED: "hse.fine.error.RECHECK_REQUIRED",
  HSE_FINE_RESTORE_REQUIRED: "hse.fine.error.RESTORE_REQUIRED",
  HSE_FINE_OVERFLOW: "hse.fine.error.OVERFLOW",
  CASH_OPENING_DATE_INVALID: "cashFlow.error.CASH_OPENING_DATE_INVALID",
  ACCOUNTING_RANGE_INVALID: "cashFlow.error.ACCOUNTING_RANGE_INVALID",
  ACCOUNTING_LAYOUT_INVALID: "cashFlow.error.ACCOUNTING_LAYOUT_INVALID",
  CASH_OPENING_AMOUNT_INVALID: "cashFlow.error.CASH_OPENING_AMOUNT_INVALID",
  CASH_OPENING_NOTE_INVALID: "cashFlow.error.CASH_OPENING_NOTE_INVALID",
  CASH_OPENING_EXISTS: "cashFlow.error.CASH_OPENING_EXISTS",
  PAYMENT_OVER_CONTRACT_QS: "financeControl.error.PAYMENT_OVER_CONTRACT_QS",
  PAYMENT_OVER_SETTLEMENT: "financeControl.error.PAYMENT_OVER_SETTLEMENT",
  PAYMENT_OVER_QS: "financeControl.error.PAYMENT_OVER_QS",
  PAYMENT_OVER_QS_CONTRACT: "financeControl.error.PAYMENT_OVER_QS_CONTRACT",
  PAYMENT_QS_REASON_REQUIRED: "financeControl.error.PAYMENT_QS_REASON_REQUIRED",
  CONCURRENT_UPDATE_RETRY: "common.error.CONCURRENT_UPDATE_RETRY",
  QS_OVER_BOQ: "construction.qs.error.QS_OVER_BOQ",
  QS_RESUBMIT_REQUIRED: "construction.qs.error.QS_RESUBMIT_REQUIRED",
  QS_STEP_NOT_PENDING: "construction.qs.error.QS_STEP_NOT_PENDING",
  QS_WITHDRAW_NOT_ALLOWED: "construction.qs.error.QS_WITHDRAW_NOT_ALLOWED",
  QS_TAKEOVER_NOT_ALLOWED: "construction.qs.error.QS_TAKEOVER_NOT_ALLOWED",
  RECORD_QS_BATCH_DISPATCHED: "construction.qs.error.RECORD_QS_BATCH_DISPATCHED",
  QS_NOTE_REQUIRED: "construction.qs.error.QS_NOTE_REQUIRED",
  QS_CREATOR_MUST_SUBMIT: "construction.qs.error.QS_CREATOR_MUST_SUBMIT",
  QS_APPROVAL_WORKFLOW_REQUIRED: "construction.qs.error.QS_APPROVAL_WORKFLOW_REQUIRED",
  QS_DISTINCT_APPROVERS_REQUIRED: "construction.qs.error.QS_DISTINCT_APPROVERS_REQUIRED",
  QS_CM_CANDIDATE_REQUIRED: "construction.qs.error.QS_CM_CANDIDATE_REQUIRED",
  QS_PM_CANDIDATE_REQUIRED: "construction.qs.error.QS_PM_CANDIDATE_REQUIRED",
  QS_INDEPENDENT_DECISION_REQUIRED: "construction.qs.error.QS_INDEPENDENT_DECISION_REQUIRED",
  QS_PM_CANNOT_CHECK: "construction.qs.error.QS_PM_CANNOT_CHECK",
  QS_NOT_ASSIGNED: "construction.qs.error.QS_NOT_ASSIGNED",
  QS_PREDECESSOR_CHANGED: "construction.qs.error.QS_PREDECESSOR_CHANGED",
  QS_BATCH_INACTIVE: "construction.qs.error.QS_BATCH_INACTIVE",
  QS_PM_APPROVAL_REQUIRED: "construction.qs.error.QS_PM_APPROVAL_REQUIRED",
  QS_OWNER_DISPATCH_UPSTREAM_ONLY: "construction.qs.error.QS_OWNER_DISPATCH_UPSTREAM_ONLY",
  QS_OWNER_DISPATCH_ALREADY_RECORDED: "construction.qs.error.QS_OWNER_DISPATCH_ALREADY_RECORDED",
  QS_ALL_PENDING_VO: "construction.qs.error.QS_ALL_PENDING_VO",
  QS_UNIT_MISMATCH: "construction.qs.error.QS_UNIT_MISMATCH",
  BOQ_COMPARISON_CONTRACT_INVALID: "construction.qs.comparison.error.contract",
  BOQ_COMPARISON_MONTH_INVALID: "construction.qs.comparison.error.month",
  QUANTITY_PLAN_EMAIL_PREVIEW_REQUIRED: "construction.qs.plan.error.EMAIL_PREVIEW_REQUIRED",
  QUANTITY_PLAN_NO_BOQ: "construction.qs.plan.error.NO_BOQ",
  QUANTITY_PLAN_PROJECT_CLOSED: "construction.qs.plan.error.PROJECT_CLOSED",
  QUANTITY_PLAN_PM_CANNOT_AUTHOR: "construction.qs.plan.error.PM_CANNOT_AUTHOR",
  QUANTITY_PLAN_MONTH_INVALID: "construction.qs.plan.error.MONTH_INVALID",
  QUANTITY_PLAN_QUANTITY_INVALID: "construction.qs.plan.error.QUANTITY_INVALID",
  QUANTITY_PLAN_LINE_UNKNOWN: "construction.qs.plan.error.LINE_UNKNOWN",
  QUANTITY_PLAN_DUPLICATE_CELL: "construction.qs.plan.error.DUPLICATE_CELL",
  QUANTITY_PLAN_MONTH_LOCKED: "construction.qs.plan.error.MONTH_LOCKED",
  QUANTITY_PLAN_STATE_INVALID: "construction.qs.plan.error.STATE_INVALID",
  QUANTITY_PLAN_OVER_BOQ: "construction.qs.plan.error.OVER_BOQ",
  QUANTITY_PLAN_UNCHANGED: "construction.qs.plan.error.UNCHANGED",
  QUANTITY_PLAN_EMPTY: "construction.qs.plan.error.EMPTY",
  QUANTITY_PLAN_REASON_REQUIRED: "construction.qs.plan.error.REASON_REQUIRED",
  QUANTITY_PLAN_APPROVER_REQUIRED: "construction.qs.plan.error.APPROVER_REQUIRED",
  QUANTITY_PLAN_SELF_APPROVAL: "construction.qs.plan.error.SELF_APPROVAL",
  QUANTITY_PLAN_NOTE_REQUIRED: "construction.qs.plan.error.NOTE_REQUIRED",
  VO_NEW_ITEM_PRICE_REQUIRED: "variationOrders.error.VO_NEW_ITEM_PRICE_REQUIRED",
  VO_BOQ_PRICE_MISSING: "variationOrders.error.VO_BOQ_PRICE_MISSING",
  VO_NEGATIVE_PRICE: "variationOrders.error.VO_NEGATIVE_PRICE",
  VO_BOQ_PRICE_LOCKED: "variationOrders.error.VO_BOQ_PRICE_LOCKED",
  VO_CONFIRMATION_NOT_ALLOWED: "variationOrders.client.error.VO_CONFIRMATION_NOT_ALLOWED",
  VO_CONFIRMATION_DATE_INVALID: "variationOrders.client.error.VO_CONFIRMATION_DATE_INVALID",
  VO_CONFIRMATION_FILE_REQUIRED: "variationOrders.client.error.VO_CONFIRMATION_FILE_REQUIRED",
  VO_CONFIRMATION_FILE_TOO_LARGE: "variationOrders.client.error.VO_CONFIRMATION_FILE_TOO_LARGE",
  VO_CONFIRMATION_FILE_TYPE: "variationOrders.client.error.VO_CONFIRMATION_FILE_TYPE",
  VO_CONFIRMATION_REASON_REQUIRED: "variationOrders.client.error.VO_CONFIRMATION_REASON_REQUIRED",
  VO_CONFIRMATION_PROJECT_CLOSED: "variationOrders.client.error.VO_CONFIRMATION_PROJECT_CLOSED",
  IFC_NO_ITEMS: "ifcRelease.error.IFC_NO_ITEMS",
  IFC_NO_RECIPIENTS: "ifcRelease.error.IFC_NO_RECIPIENTS",
  IFC_CLIENT_APPROVAL_MISSING: "ifcRelease.error.IFC_CLIENT_APPROVAL_MISSING",
  IFC_DRAWING_NOT_READY: "ifcRelease.error.IFC_DRAWING_NOT_READY",
  IFC_RECIPIENT_NOT_ELIGIBLE: "ifcRelease.error.IFC_RECIPIENT_NOT_ELIGIBLE",
};

/** Error-code prefixes whose texts live in a translation namespace; a code without its own text keeps the server message. */
const OPTIONAL_ERROR_NAMESPACES: readonly (readonly [prefix: string, namespace: string])[] = [
  ["COMPLAINT_", "complaints.error."],
  ["CLOSURE_", "projectClosure.error."],
  ["EQUIPMENT_", "equipment.error."],
];

/**
 * A blocked task lists plan weeks (ISO dates) and extension numbers beside record codes. Those two
 * are named, and because neither link can be removed the message adds that the task can be cancelled.
 */
function taskBlockedMessage(t: Translate, key: string, records: string): string {
  let cancellable = false;
  const names = records.split(", ").map((name) => {
    const week = /^\d{4}-\d{2}-\d{2}$/.test(name);
    if (!week && !/^GH-\d+$/.test(name)) return name;
    cancellable = true;
    return week
      ? t("recordArchive.ref.planWeek", { date: formatDate(name) })
      : t("recordArchive.ref.extension", { number: name });
  });
  const message = t(key, { records: names.join(", ") });
  return cancellable ? `${message} ${t("recordArchive.ref.cancelTask")}` : message;
}

/** The open records a cancel refusal names, and those it only counts, in the server's order. */
const CANCEL_CODE_LINES = [
  ["contractsCancellable", "contracts", "cancellable"],
  ["contractsSettled", "contracts", "settled"],
  ["materialRequests", "materialRequests", "visible"],
  ["paymentsToReject", "paymentRequests", "toReject"],
  ["paymentsApproved", "paymentRequests", "approved"],
  ["variationOrders", "variationOrders", "visible"],
] as const;
const CANCEL_HIDDEN_LINES = [
  ["hiddenContracts", "contracts"],
  ["hiddenMaterialRequests", "materialRequests"],
  ["hiddenPaymentRequests", "paymentRequests"],
  ["hiddenVariationOrders", "variationOrders"],
] as const;

function cancelBlockedMessage(t: Translate, params: Record<string, unknown>): string {
  const group = (name: string) => (params[name] ?? {}) as Record<string, unknown>;
  const lines = [
    t("operationalProjects.error.cancelBlocked", { projectCode: String(params.projectCode) }),
  ];
  for (const [key, name, field] of CANCEL_CODE_LINES) {
    const codes = group(name)[field];
    if (Array.isArray(codes) && codes.length > 0)
      lines.push(t(`operationalProjects.cancel.${key}`, { codes: codes.join(", ") }));
  }
  for (const [key, name] of CANCEL_HIDDEN_LINES) {
    const count = group(name).hiddenCount;
    if (typeof count === "number" && count > 0)
      lines.push(t(`operationalProjects.cancel.${key}`, { count }));
  }
  return lines.join(" ");
}

/** The localized message for a coded business error, or null when the code is not one of them. */
export function codedErrorMessage(data: unknown, t: Translate): string | null {
  if (!data || typeof data !== "object" || !("code" in data) || typeof data.code !== "string")
    return null;
  if (
    data.code === "DESIGN_STAGE_DECISION_INVALID" &&
    (data as { details?: { reuseOnly?: boolean } }).details?.reuseOnly === true
  )
    return t("designProjects.reviews.complete.reuseOptions");
  const key = data.code.startsWith("RFQ_SELECTION_")
    ? `rfq.error.selection.${data.code
        .slice("RFQ_SELECTION_".length)
        .toLowerCase()
        .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`
    : CODED_ERRORS[data.code];
  if (!key) return null;
  const nested =
    "params" in data && data.params && typeof data.params === "object"
      ? (data.params as Record<string, unknown>)
      : {};
  // The IFC endpoints send their context beside the code, not under params.
  const raw: Record<string, unknown> = /^(IFC_|APPROVAL_NO_HOLDER)/.test(data.code)
    ? { ...(data as Record<string, unknown>), ...nested }
    : nested;
  if (data.code === "PROJECT_CANCEL_BLOCKED") return cancelBlockedMessage(t, raw);
  if (data.code === "OPERATIONAL_PROJECT_CODE_LOCKED" && !raw.contract)
    return t("operationalProjects.rename.locked");
  const params: Record<string, string | number> = {};
  for (const [name, value] of Object.entries(raw))
    if (typeof value === "string" || typeof value === "number") params[name] = value;
  if (Array.isArray(raw.drawingCodes)) params.drawingCodes = raw.drawingCodes.join(", ");
  // The people a step cannot reach by email travel beside the code, not under params.
  if (
    /^APPROVAL_(EMAIL_MISSING|RECIPIENT_LOCKED)$/.test(data.code) &&
    "people" in data &&
    Array.isArray(data.people)
  )
    params.names = data.people.map((person: { name?: string }) => person.name ?? "").join(", ");
  // A role is named by its translation key, so it reads in the user's language.
  if (typeof raw.roleLabelKey === "string") params.role = t(raw.roleLabelKey);
  else if (typeof raw.roleName === "string") params.role = raw.roleName;
  if (data.code === "RECORD_SITE_ARCHIVE_BLOCKED" && typeof params.records === "string")
    return taskBlockedMessage(t, key, params.records);
  if (data.code === "CUSTOMER_ARCHIVE_BLOCKED") {
    const lines = [t(key)];
    for (const group of [
      "opportunities",
      "tenders",
      "quotes",
      "contracts",
      "designProjects",
      "projects",
      "complaints",
    ]) {
      if (Number(params[group]) > 0)
        lines.push(`${t(`customers.archive.blocker.${group}`)} (${params[group]})`);
    }
    if (params.hasValidStandaloneQuotes)
      lines.push(t("customers.archive.blocker.validStandaloneQuotes"));
    if (params.warrantyEndsOn)
      lines.push(
        t("customers.archive.blocker.warranty", {
          date: formatDate(String(params.warrantyEndsOn)),
        }),
      );
    if (params.workPackageCodes)
      lines.push(t("customers.archive.blocker.workPackages", { codes: params.workPackageCodes }));
    if (Number(params.workPackagesHidden) > 0)
      lines.push(
        t("customers.archive.blocker.workPackagesHidden", { count: params.workPackagesHidden }),
      );
    return lines.join("\n");
  }
  const message = t(key, params);
  return data.code === "MEETING_SCHEDULE_ITEM_INVALID" && message === key ? null : message;
}

/** One row a bulk archive kept, with its record name and the reason. */
export function archiveFailureLine(
  name: string,
  failure: { id: number; message: string; code?: string | null },
  t: Translate,
): string {
  return `${name}: ${codedErrorMessage(failure, t) ?? failure.message}`;
}

/**
 * Shared helper for extracting a human-friendly message from an error thrown
 * by an axios `adminApi.*` call. Used by every admin CRUD page so ModelState
 * validation errors and business-rule 400s show up in the toast instead of
 * the generic "Request failed with status code 400".
 *
 * Handles three response shapes:
 *  1. ASP.NET Core ValidationProblemDetails: `{ errors: { "Field": [ "msg" ] } }`
 *     → joins every field's messages so nothing is hidden from the user.
 *  2. Simple `{ message: "..." }` bodies from our service exceptions.
 *  3. Any other Error / value — falls back to `.message` then `String(err)`.
 */
export function extractApiError(err: unknown, fallback?: string, translate?: Translate): string {
  if (typeof err !== "object" || err === null) return fallback ?? String(err);

  const anyErr = err as {
    response?: { status?: number; data?: unknown };
    message?: string;
  };
  const data = anyErr.response?.data;

  if (data && typeof data === "object") {
    if (translate && "code" in data) {
      if (typeof data.code === "string" && data.code.startsWith("CM_SCHEDULE_")) {
        const text = translate(`cmSchedule.error.${data.code.slice("CM_SCHEDULE_".length)}`);
        // The server names the exact variable, tag or property to fix; the general rule alone hides it.
        const detail =
          data.code === "CM_SCHEDULE_emailTemplateInvalid" &&
          "message" in data &&
          typeof data.message === "string"
            ? ` ${data.message}`
            : "";
        return text + detail;
      }
      // HR_LEAVE_OVERLAP reads hrRequests.error.leaveOverlap; the server text names the blocked step.
      if (typeof data.code === "string" && data.code.startsWith("HR_")) {
        const key = `hrRequests.error.${data.code
          .slice("HR_".length)
          .toLowerCase()
          .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`;
        const detail =
          data.code === "HR_NO_APPROVER" && "message" in data && typeof data.message === "string"
            ? ` ${data.message}`
            : "";
        return translate(key) + detail;
      }
      if (typeof data.code === "string" && data.code.startsWith("SITE_SUBMITTAL_")) {
        return translate(
          `siteSubmittals.error.${data.code
            .slice("SITE_SUBMITTAL_".length)
            .toLowerCase()
            .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`,
        );
      }
      if (typeof data.code === "string" && data.code.startsWith("MATERIAL_SAMPLE_")) {
        if (data.code === "MATERIAL_SAMPLE_EXPORT_FORMAT_INVALID")
          return translate("common.exportFailed");
        return translate(
          `materialSamples.error.${data.code
            .slice("MATERIAL_SAMPLE_".length)
            .toLowerCase()
            .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`,
        );
      }
      if (typeof data.code === "string" && data.code.startsWith("QAQC_")) {
        return translate(
          `construction.qaQc.error.${data.code
            .slice("QAQC_".length)
            .toLowerCase()
            .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`,
        );
      }
      if (typeof data.code === "string" && data.code.startsWith("CM_PREPARATION_CHANGE_"))
        return translate(`error.${data.code}`);
      const errorCode = typeof data.code === "string" ? data.code : "";
      const optionalNamespace = OPTIONAL_ERROR_NAMESPACES.find(([prefix]) =>
        errorCode.startsWith(prefix),
      );
      if (optionalNamespace) {
        const [prefix, namespace] = optionalNamespace;
        const text = translate(
          `${namespace}${errorCode
            .slice(prefix.length)
            .toLowerCase()
            .replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase())}`,
        );
        // A code without its own text keeps the server's message below.
        if (!text.startsWith(namespace)) return text;
      }
      if (typeof data.code === "string" && data.code.startsWith("KPI_")) {
        return translate(kpiCodeKey(data.code));
      }
      const primaryNotApproved = data.code === "IFC_PRIMARY_FILE_NOT_APPROVED";
      if (primaryNotApproved || data.code === "IFC_PRIMARY_FILE_UNAVAILABLE") {
        const key = primaryNotApproved
          ? "procurement.ifc.primaryNotApproved"
          : "procurement.ifc.primaryUnavailable";
        const message = translate(key);
        return "drawingCode" in data && typeof data.drawingCode === "string"
          ? `${data.drawingCode}: ${message}`
          : message;
      }
      if (data.code === "MASTER_DATA_HOLIDAY_DATE" || data.code === "MASTER_DATA_HOLIDAY_DUPLICATE")
        return translate(`error.${data.code}`);
      const coded = codedErrorMessage(data, translate);
      if (coded) return coded;
    }
    if ("errors" in data && data.errors && typeof data.errors === "object") {
      // Imports list row errors ({ message, messageKey }); validation maps each
      // field to its messages. Never assume one shape: a crash here blanks the page.
      if (Array.isArray(data.errors)) {
        const rows = data.errors
          .map((item: unknown) => {
            if (typeof item === "string") return item;
            if (!item || typeof item !== "object") return "";
            const row = item as { message?: unknown; messageKey?: unknown };
            if (translate && typeof row.messageKey === "string") return translate(row.messageKey);
            return typeof row.message === "string" ? row.message : "";
          })
          .filter(Boolean);
        if (rows.length > 0) return rows.join(" · ");
      } else {
        return Object.entries(data.errors as Record<string, unknown>)
          .map(([field, messages]) => {
            const text = Array.isArray(messages) ? messages.join("; ") : String(messages);
            return `${field}: ${text}`;
          })
          .join(" · ");
      }
    }
    if ("message" in data && typeof (data as { message?: unknown }).message === "string") {
      return (data as { message: string }).message;
    }
    if ("detail" in data && typeof (data as { detail?: unknown }).detail === "string") {
      return (data as { detail: string }).detail;
    }
  }

  // A failed request with nothing readable from the server: staff must not see axios's
  // English text ("Request failed with status code 500").
  if ("response" in anyErr || "isAxiosError" in anyErr) {
    const localized = fallback ?? translate?.("auth.err.unexpected");
    if (localized) return localized;
  }
  return anyErr.message ?? fallback ?? String(err);
}

/** Download requests return Blob bodies even when the server sends JSON errors. */
export async function extractDownloadError(
  err: unknown,
  fallback?: string,
  translate?: (key: string) => string,
): Promise<string> {
  if (typeof err !== "object" || err === null) return extractApiError(err, fallback, translate);
  const response = (err as { response?: { data?: unknown } }).response;
  if (response?.data instanceof Blob && response.data.size <= 64 * 1024) {
    try {
      const data: unknown = JSON.parse(await response.data.text());
      return extractApiError(
        { response: { data }, message: extractApiError(err, fallback) },
        fallback,
        translate,
      );
    } catch {
      // Non-JSON/provider failures retain the original safe fallback.
    }
  }
  return extractApiError(err, fallback, translate);
}

export function isConcurrencyConflict(err: unknown): boolean {
  if (typeof err !== "object" || err === null) return false;
  const response = (err as { response?: { status?: number; data?: unknown } }).response;
  if (response?.status !== 409 || typeof response.data !== "object" || response.data === null) {
    return false;
  }
  const { code } = response.data as { code?: unknown };
  return code === "crm_concurrency_conflict" || code === "HR_CONFLICT";
}

/** Localized UI boundary: preserve safe API reasons; never expose runtime failures. */
export function getUiError(err: unknown, t: Translate, fallback?: string): string {
  const failure = err as {
    code?: string;
    name?: string;
    message?: string;
    response?: { status?: number; data?: unknown };
  } | null;
  if (failure?.code === "LOOKUP_INCOMPLETE") return t("common.lookupIncomplete");
  // The user stopped the upload from the upload tray (a chunked upload may stop between
  // requests, which rejects with an AbortError rather than an axios cancel).
  if (failure?.code === "ERR_CANCELED" || failure?.name === "AbortError")
    return t("upload.cancelled");
  // A chunked upload stopped: the session expired, or the connection kept dropping.
  if (failure?.code === "UPLOAD_SESSION_GONE") return t("upload.chunked.sessionGone");
  if (failure?.code === "UPLOAD_RETRIES_EXHAUSTED") return t("upload.chunked.retriesExhausted");
  if (!failure?.response) {
    const network =
      failure?.message === "Network Error" ||
      ["ERR_NETWORK", "ECONNABORTED", "ETIMEDOUT"].includes(failure?.code ?? "");
    return network ? t("auth.err.networkError") : (fallback ?? t("auth.err.unexpected"));
  }
  // The server closes an oversized upload with 413 and no explanation of its own.
  if (failure.response.status === 413) return t("upload.tooLargeForServer");
  if ((failure.response.status ?? 500) >= 500) return t("auth.err.unexpected");
  const data = failure.response.data;
  const hasReason =
    !!data &&
    typeof data === "object" &&
    (("message" in data && typeof data.message === "string") ||
      ("detail" in data && typeof data.detail === "string") ||
      ("errors" in data && typeof data.errors === "object" && data.errors !== null));
  // A bare refusal is not a failure: say it is about rights or a record out of reach.
  if (!hasReason && failure.response.status === 403) return t("common.err.forbidden");
  if (!hasReason && failure.response.status === 404) return t("common.err.notFoundOrNoAccess");
  if (!hasReason) return t("auth.err.unexpected");
  const message = extractApiError(err, t("auth.err.unexpected"), t);
  if (
    /\bat\s+\S+\([^)]*:\d+|\b(?:SqlException|System\.[A-Z]\w*Exception|TypeError|ReferenceError)\b|(?:\/app\/|[A-Z]:\\)/.test(
      message,
    )
  )
    return t("auth.err.unexpected");
  return message;
}

export function extractApiField(error: unknown): string | null {
  const field = (error as { response?: { data?: { field?: unknown } } } | null)?.response?.data
    ?.field;
  return typeof field === "string" ? field : null;
}
