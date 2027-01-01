import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { Deadline } from "@/components/admin/RegisterTable";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { useUiError } from "@/hooks/useUiError";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useConfirm } from "@/components/ui/confirmation";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import {
  ArrowLeft,
  Ban,
  CheckCheck,
  ChevronDown,
  ChevronUp,
  Download,
  FileText,
  History,
  Link2,
  ListChecks,
  Loader2,
  MoreHorizontal,
  Pencil,
  Plus,
  Save,
  Send,
  ThumbsDown,
  ThumbsUp,
  Trash2,
  Upload,
  User,
  XCircle,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { candidatesWithoutEmail, personOption, reachableWhen } from "@/lib/people";
import { selectQuoteFinanceReview } from "@/lib/financeReview";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
} from "@/components/admin/RecordArchive";
import { quoteArchiveApi } from "@/services/admin/recordArchiveApi";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { QuoteBoqLines } from "@/components/admin/QuoteBoqLines";
import { QuoteProjectBoqSource } from "@/components/admin/QuoteProjectBoqSource";
import { OTHER_BOQ_TEMPLATE } from "@/lib/boqWorkbook";
import { QuoteProgressPanel } from "@/components/admin/QuoteProgressPanel";
import { WorkflowStep } from "@/components/admin/WorkflowStep";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DEFAULT_REMINDER_DAYS, ReminderDaysField } from "@/components/admin/ReminderDaysField";
import QuoteRateFields from "@/components/admin/QuoteRateFields";
import QuoteContractLinkDialog from "@/components/admin/QuoteContractLinkDialog";
import { isContractReadyQuote } from "@/lib/contractQuotes";
import { isValidEmail } from "@/lib/validation";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import {
  isPendingApprover,
  quoteActionButtons,
  quoteArchiveNeedsApproval,
  type QuoteAction,
} from "@/lib/quoteActions";
import BlockedNote from "@/components/admin/BlockedNote";
import { KeyFigureStrip } from "@/components/admin/KeyFigureStrip";
import { useAppSelector } from "@/store";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { isConcurrencyConflict } from "@/lib/apiError";
import { formatFileSize, groupNumber } from "@/lib/numberFormat";
import { toVietnameseCurrencyWords } from "@/lib/vietnameseWords";
import { calculateQuoteTotals, validateQuoteValues } from "@/lib/quoteTotals";
import { isValidVietnameseOverrideReason } from "@/lib/quoteRate";
import { PageLoading, PageError, InlineWarning } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { MoneyInput } from "@/components/ui/money-input";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  adminApi,
  type QuoteDocumentResponse,
  type QuoteEmailPreviewResponse,
  type QuoteApprovalChainStep,
  type QuoteApprovalPreview,
  QUOTE_TYPES,
  type QuoteMethod,
  type QuoteProjectBoq,
  type QuoteType,
  type QuoteResponse,
  type QuoteStatus,
  type QuoteVersionResponse,
  type QuoteVersionsResponse,
  type UpdateQuoteRequest,
  type MaterialRateRevisionResponse,
  type InputPriceOfferResponse,
  type DepartmentWorkPackageResponse,
} from "@/services/adminApi";
import {
  formatDate,
  formatDateTime,
  formatMoney,
  formatNumber,
  normalizeCurrency,
  toDateTimeLocalValue,
  todayIsoDate,
  useDisplaySettings,
} from "@/lib/displaySettings";
import { InfoTip } from "@/components/ui/info-tip";

// Matches the server-side body limit in QuoteService.SendToCustomerAsync.
import { QUOTE_STATUS_STYLES as STATUS_STYLES, quoteStatusLabelKey } from "@/lib/crmStatusStyles";

const QUOTE_EMAIL_BODY_MAX = 8000;
type WorkflowKind = QuoteAction;
type QuoteErrorField = keyof UpdateQuoteRequest | "total";
type QuoteFieldErrors = Partial<Record<QuoteErrorField, string>>;

const WORKFLOW_BY_STATUS: Record<QuoteStatus, WorkflowKind[]> = {
  Draft: ["submit"],
  PendingApproval: ["approve", "rejectInternal", "cancel"],
  Approved: ["send", "customerReject", "cancel"],
  SentToCustomer: ["customerReject", "cancel"],
  CustomerApproved: [],
  Rejected: [],
  Expired: ["customerReject", "cancel"],
  Cancelled: [],
};

/**
 * Whether a Draft item edit should hit the API. When status is one of these
 * the update route spawns a new version server-side (spec NIH-84 AC #4).
 */
function toFormState(q: QuoteResponse): UpdateQuoteRequest {
  return {
    rowVersion: q.rowVersion,
    method: q.method !== "File" && q.status === "Draft" && q.grandTotal === 0 ? null : q.method,
    subtotalBeforeTax: q.method === "File" ? q.subtotal : undefined,
    projectNameText: q.projectNameText ?? null,
    type: q.type ?? null,
    expectedCost: q.expectedCost ?? null,
    ownerUserId: q.ownerUserId ?? null,
    inputPriceOfferId: q.inputPriceOfferId ?? null,
    areaSqm: q.areaSqm ?? null,
    unitPricePerSqm: q.unitPricePerSqm ?? null,
    materialRateCatalogId: q.materialRateCatalogId ?? null,
    pricingEffectiveDate: q.pricingEffectiveDate ?? null,
    rateOverrideReason: q.rateOverrideReason ?? null,
    packageDescription: q.packageDescription ?? "",
    projectBoqRevisionId: q.projectBoqRevisionId ?? null,
    items: [],
    discountPercent: q.discountPercent,
    vatPercent: q.vatPercent,
    validUntil: q.validUntil,
    expiryReminderDays: q.expiryReminderDays,
    note: q.note ?? "",
  };
}

/** Server-side rounding: match the QuoteService implementation. */
function computePreview(
  method: NonNullable<UpdateQuoteRequest["method"]>,
  form: UpdateQuoteRequest,
  boqSubtotal: number,
): { subtotal: number; grandTotal: number } {
  return calculateQuoteTotals(method, { ...form, boqSubtotal });
}

// -------- Component --------

const AdminQuoteDetail = () => {
  const uiError = useUiError();
  const confirmAction = useConfirm();
  const { id } = useParams();
  const quoteId = Number(id);
  const navigate = useNavigate();
  const { t, lang } = useI18n();
  // The per-file limit from Settings, so the picker refuses what the server would.
  const quoteUploadLimitMb = useUploadLimit("quotes");
  const { toast } = useToast();
  const display = useDisplaySettings();
  const { has } = usePermissions();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);

  const canManage = has(ADMIN_PERMS.quotesManage);
  const canSeeAllQuotes = has(ADMIN_PERMS.quotesViewAll);
  const canViewWorkPackages = has(ADMIN_PERMS.workPackages);
  const canManageWorkPackages = has(ADMIN_PERMS.workPackagesManage);
  const canApprove = has(ADMIN_PERMS.quotesApprove);
  const onBehalfOf = useOnBehalfDecisions();
  const canSend = has(ADMIN_PERMS.quotesSend);
  const canOverrideRate = has(ADMIN_PERMS.quotesRateOverride);
  const canManageContracts = has(ADMIN_PERMS.contractsManage);
  const [linkContractOpen, setLinkContractOpen] = useState(false);
  const [linkProjectOpen, setLinkProjectOpen] = useState(false);
  const [projectOptions, setProjectOptions] = useState<{ value: string; label: string }[]>([]);
  const [projectToLink, setProjectToLink] = useState<string | null>(null);
  const [projectLinkBusy, setProjectLinkBusy] = useState(false);
  const [projectLinkError, setProjectLinkError] = useState<string | null>(null);

  const [quote, setQuote] = useState<QuoteResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState<UpdateQuoteRequest | null>(null);
  const [approvedInputOffers, setApprovedInputOffers] = useState<InputPriceOfferResponse[]>([]);
  const [inputPricePackages, setInputPricePackages] = useState<DepartmentWorkPackageResponse[]>([]);
  const [financeReviewPackages, setFinanceReviewPackages] = useState<
    DepartmentWorkPackageResponse[]
  >([]);
  const [inputOffersUnavailable, setInputOffersUnavailable] = useState(false);
  const [financeReviewUnavailable, setFinanceReviewUnavailable] = useState(false);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saveConflict, setSaveConflict] = useState(false);
  const [fieldErrors, setFieldErrors] = useState<QuoteFieldErrors>({});
  const [activeTab, setActiveTab] = useState("content");
  const [effectiveRevision, setEffectiveRevision] = useState<MaterialRateRevisionResponse | null>(
    null,
  );
  const [exportingSpreadsheet, setExportingSpreadsheet] = useState(false);
  // The approved project BOQ applied in this edit session but not saved yet.
  const [pendingBoq, setPendingBoq] = useState<QuoteProjectBoq | null>(null);
  // The project's latest approved BOQ: undefined while loading, null when there is none.
  const [projectBoq, setProjectBoq] = useState<QuoteProjectBoq | null | undefined>(undefined);
  const [projectBoqError, setProjectBoqError] = useState<string | null>(null);

  const [versions, setVersions] = useState<QuoteVersionsResponse | null>(null);
  const [versionsLoading, setVersionsLoading] = useState(false);
  const [selectedVersion, setSelectedVersion] = useState<QuoteVersionResponse | null>(null);

  const [documents, setDocuments] = useState<QuoteDocumentResponse[] | null>(null);
  const [documentsLoading, setDocumentsLoading] = useState(false);
  const [documentsError, setDocumentsError] = useState<string | null>(null);
  const [documentFiles, setDocumentFiles] = useState<File[]>([]);
  const [uploadAsMain, setUploadAsMain] = useState(false);
  const [documentLabel, setDocumentLabel] = useState("");
  const [uploadingDocument, setUploadingDocument] = useState(false);
  const [deletingDocumentId, setDeletingDocumentId] = useState<number | null>(null);

  const [workflow, setWorkflow] = useState<WorkflowKind | null>(null);
  const [workflowNote, setWorkflowNote] = useState("");
  const [workflowBusy, setWorkflowBusy] = useState(false);
  const [extendValidityOpen, setExtendValidityOpen] = useState(false);
  const [newValidUntil, setNewValidUntil] = useState("");
  const [validityNote, setValidityNote] = useState("");
  const [validityBusy, setValidityBusy] = useState(false);
  const [validityError, setValidityError] = useState("");
  const [sendPreview, setSendPreview] = useState<QuoteEmailPreviewResponse | null>(null);
  const [sendDraft, setSendDraft] = useState<QuoteEmailPreviewResponse | null>(null);
  const [htmlBodyOpen, setHtmlBodyOpen] = useState(false);
  // The approval chain from Cấu hình → Luồng duyệt, and the person chosen for each step.
  const [approvalChain, setApprovalChain] = useState<QuoteApprovalChainStep[]>([]);
  const [chosenApprovers, setChosenApprovers] = useState<(number | null)[]>([]);
  const chosenApproverIds = chosenApprovers.filter((id): id is number => id != null);
  // People without a valid email cannot be emailed, so they are not offered (FR-042).
  const emailRequired = useApprovalEmailSwitches()("quote.approval-requested");
  const reachable = useMemo(() => reachableWhen(emailRequired), [emailRequired]);
  const noEmail = candidatesWithoutEmail(approvalChain, emailRequired);
  const chainReady =
    approvalChain.length > 0 && approvalChain.every((_, index) => chosenApprovers[index] != null);
  const [approvalPreview, setApprovalPreview] = useState<QuoteApprovalPreview | null>(null);
  const [approvalError, setApprovalError] = useState("");

  // ---------- data load ----------

  const load = useCallback(
    async (discardEdits = false) => {
      if (!Number.isFinite(quoteId)) return;
      setLoading(true);
      setError(null);
      try {
        const { data } = await adminApi.getQuote(quoteId);
        setQuote(data);
        setForm(toFormState(data));
        if (discardEdits || data.archivedAt) {
          setPendingBoq(null);
          setEditing(false);
          setSaveConflict(false);
          setSaveError(null);
          setFieldErrors({});
        }
        setProjectBoqError(null);
        adminApi
          .getQuoteProjectBoq(quoteId)
          .then((response) => setProjectBoq(response.data.latest))
          .catch((reason) => {
            setProjectBoq(null);
            setProjectBoqError(uiError(reason));
          });
        setInputOffersUnavailable(false);
        setFinanceReviewUnavailable(false);
        // Show requests tied to this quote. Keep legacy opportunity-level offers
        // selectable so existing quotes can still be priced after this change.
        if (data.operationalProjectId && canViewWorkPackages) {
          try {
            const packages = [];
            let page = 1;
            while (true) {
              const response = await adminApi.listWorkPackages({
                purpose: "ProcurementInputPricing",
                operationalProjectId: data.operationalProjectId,
                page,
                pageSize: 100,
              });
              packages.push(...response.data.items);
              if (page * response.data.pageSize >= response.data.totalCount) break;
              page += 1;
            }
            const linkedPackages = packages.filter(
              (item) => item.sourceQuoteId === data.id && item.status !== "Cancelled",
            );
            setInputPricePackages(linkedPackages);
            setApprovedInputOffers(
              packages
                .filter(
                  (item) =>
                    item.sourceQuoteId === data.id ||
                    (item.sourceQuoteId == null && item.sourceOpportunityId === data.opportunityId),
                )
                .flatMap((item) => item.inputPriceOffers)
                .filter(
                  (offer) =>
                    offer.status === "Approved" && offer.validUntil.slice(0, 10) >= todayIsoDate(),
                ),
            );
          } catch {
            setInputPricePackages([]);
            setApprovedInputOffers([]);
            setInputOffersUnavailable(true);
          }
        } else {
          setInputPricePackages([]);
          setApprovedInputOffers([]);
          setInputOffersUnavailable(!canViewWorkPackages);
        }
        if (data.status === "Approved" && data.operationalProjectId && canViewWorkPackages) {
          try {
            const linkedPackages: DepartmentWorkPackageResponse[] = [];
            let page = 1;
            while (true) {
              const response = await adminApi.listWorkPackages({
                purpose: "FinanceCommercialReview",
                sourceQuoteId: data.id,
                page,
                pageSize: 100,
              });
              linkedPackages.push(...response.data.items);
              if (page * response.data.pageSize >= response.data.totalCount) break;
              page += 1;
            }
            setFinanceReviewPackages(linkedPackages);
          } catch {
            setFinanceReviewPackages([]);
            setFinanceReviewUnavailable(true);
          }
        } else {
          setFinanceReviewPackages([]);
        }
      } catch (err) {
        if (discardEdits) setSaveError(uiError(err));
        else setError(uiError(err));
      } finally {
        setLoading(false);
      }
    },
    [canViewWorkPackages, quoteId, uiError],
  );

  useEffect(() => {
    void load();
  }, [load]);

  const loadVersions = useCallback(async () => {
    if (!Number.isFinite(quoteId)) return;
    setVersionsLoading(true);
    try {
      const { data } = await adminApi.getQuoteVersions(quoteId);
      setVersions(data);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setVersionsLoading(false);
    }
  }, [quoteId, toast, t, uiError]);

  const loadDocuments = useCallback(async () => {
    if (!Number.isFinite(quoteId)) return;
    setDocumentsLoading(true);
    setDocumentsError(null);
    try {
      const { data } = await adminApi.listQuoteDocuments(quoteId);
      setDocuments(data);
    } catch (err) {
      setDocumentsError(uiError(err));
    } finally {
      setDocumentsLoading(false);
    }
  }, [quoteId, uiError]);

  // ---------- BOQ source ----------

  const applyProjectBoq = (revision: QuoteProjectBoq) => {
    if (!form) return;
    setPendingBoq(revision);
    setForm({
      ...form,
      projectBoqRevisionId: revision.revisionId,
      // A kept-file BOQ has no lines: start from the total typed at upload, if any.
      boqManualSubtotal:
        revision.templateCode === OTHER_BOQ_TEMPLATE && revision.total > 0 ? revision.total : null,
    });
  };

  // "Mẫu BOQ khác" (spec 006 FR-004b): the BOQ is only a file, so Sales types the quote value.
  const otherBoq =
    projectBoq?.templateCode === OTHER_BOQ_TEMPLATE &&
    form?.projectBoqRevisionId === projectBoq.revisionId;
  const manualSubtotal = otherBoq
    ? (form?.boqManualSubtotal ??
      (form?.projectBoqRevisionId === quote?.projectBoqRevisionId ? (quote?.subtotal ?? 0) : 0))
    : null;
  const boqSubtotal = otherBoq
    ? (manualSubtotal ?? 0)
    : pendingBoq && form?.projectBoqRevisionId === pendingBoq.revisionId
      ? pendingBoq.total
      : (quote?.subtotal ?? 0);

  // ---------- save + workflow ----------

  const handleSave = async () => {
    if (!quote || quote.archivedAt || !form || saving || saveConflict) return;
    setSaveError(null);
    setFieldErrors({});
    const invalid = (message: string, ...fields: QuoteErrorField[]) => {
      setFieldErrors(Object.fromEntries(fields.map((field) => [field, message])));
      setActiveTab("content");
    };
    if (!form.method) {
      return invalid(t("quotes.validation.methodRequired"), "method");
    }
    // The approved project BOQ is itself approved input pricing for a BOQ quote.
    if (quote.grandTotal === 0 && form.method === "Boq" && !form.projectBoqRevisionId) {
      return invalid(t("quotes.validation.inputPriceRequired"), "inputPriceOfferId");
    }
    if (form.method === "Boq" && !form.projectBoqRevisionId) {
      return invalid(t("quotes.projectBoq.required"), "projectBoqRevisionId");
    }
    if (form.method === "Boq" && otherBoq && !((manualSubtotal ?? 0) > 0)) {
      return invalid(
        t("quotes.error.boqManualSubtotalRequired", {
          revision: projectBoq!.revisionNumber,
        }),
        "boqManualSubtotal",
      );
    }
    const validationIssue = validateQuoteValues(form.method, { ...form, boqSubtotal });
    if (validationIssue) {
      const message = t(`quotes.validation.${validationIssue}`);
      const percentages = ["discountPercent", "vatPercent"] as const;
      const unitCosts = ["areaSqm", "unitPricePerSqm"] as const;
      switch (validationIssue) {
        case "percentRange":
          return invalid(
            message,
            ...percentages.filter((field) => !(form[field] >= 0 && form[field] <= 100)),
          );
        case "unitCostRequired":
          return invalid(
            message,
            ...unitCosts.filter((field) => !Number.isFinite(form[field]) || !(form[field]! > 0)),
          );
        case "numericPrecision": {
          const numberFields =
            form.method === "UnitCost" ? [...percentages, ...unitCosts] : percentages;
          return invalid(
            message,
            ...numberFields.filter((field) => Number(form[field]?.toFixed(2)) !== form[field]),
          );
        }
        case "amountTooLarge":
          return invalid(message, "total");
      }
    }
    if (form.method === "UnitCost") {
      if (!form.materialRateCatalogId || !form.pricingEffectiveDate) {
        const fields: QuoteErrorField[] = [];
        if (!form.materialRateCatalogId) fields.push("materialRateCatalogId");
        if (!form.pricingEffectiveDate) fields.push("pricingEffectiveDate");
        return invalid(t("quotes.validation.rateSelectionRequired"), ...fields);
      }
      if (!effectiveRevision) {
        return invalid(t("quotes.validation.noEffectiveRate"), "pricingEffectiveDate");
      }
      const isOverride = form.unitPricePerSqm !== Number(effectiveRevision.totalRatePerSqm);
      if (isOverride && !canOverrideRate) {
        return invalid(t("quotes.validation.overridePermission"), "unitPricePerSqm");
      }
      if (isOverride && !isValidVietnameseOverrideReason(form.rateOverrideReason)) {
        return invalid(t("quotes.validation.overrideReason"), "rateOverrideReason");
      }
    }
    setSaving(true);
    try {
      const { data } = await adminApi.updateQuote(quote.id, {
        ...form,
        // A BOQ quote copies its lines from the project BOQ on the server.
        ...(form.method === "Boq"
          ? {
              materialRateCatalogId: null,
              pricingEffectiveDate: null,
              items: [],
              boqManualSubtotal: otherBoq ? manualSubtotal : null,
            }
          : { projectBoqRevisionId: null }),
        packageDescription: form.packageDescription?.trim() || undefined,
        note: form.note?.trim() || undefined,
        validUntil: form.validUntil || null,
      });
      setQuote(data);
      setForm(toFormState(data));
      setPendingBoq(null);
      setEditing(false);
      toast({ title: t("quotes.updated") });
      // If we're viewing the Versions tab, refresh it too.
      if (versions) void loadVersions();
    } catch (err) {
      if (isConcurrencyConflict(err)) setSaveConflict(true);
      else setSaveError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  const downloadSpreadsheet = async () => {
    if (!quote) return;
    setExportingSpreadsheet(true);
    try {
      const { data } = await adminApi.exportQuoteSpreadsheet(quote.id, lang);
      const url = URL.createObjectURL(data);
      const link = document.createElement("a");
      link.href = url;
      link.download = `${quote.code}.xlsx`;
      link.click();
      URL.revokeObjectURL(url);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setExportingSpreadsheet(false);
    }
  };

  const runWorkflow = async (kind?: WorkflowKind) => {
    const targetWorkflow = kind ?? workflow;
    if (!targetWorkflow || !quote || quote.archivedAt) return;
    setWorkflowBusy(true);
    try {
      const body = { note: workflowNote.trim() || undefined, rowVersion: quote.rowVersion };
      const fn: Record<WorkflowKind, () => Promise<{ data: QuoteResponse }>> = {
        submit: () =>
          adminApi.submitQuote(quote.id, {
            ...body,
            approverUserIds: chosenApproverIds,
            previewToken: approvalPreview!.previewToken,
          }),
        approve: () => adminApi.approveQuote(quote.id, body),
        rejectInternal: () => adminApi.rejectQuoteInternal(quote.id, body),
        send: () =>
          adminApi.sendQuoteToCustomer(quote.id, {
            ...body,
            toEmail: sendDraft?.toEmail ?? "",
            subject: sendDraft?.subject ?? "",
            body: sendDraft?.body ?? "",
            languageCode: lang,
          }),
        customerReject: () => adminApi.markQuoteCustomerRejected(quote.id, body),
        cancel: () => adminApi.cancelQuote(quote.id, body),
      };
      const { data } = await fn[targetWorkflow]();
      setQuote(data);
      setForm(toFormState(data));
      setWorkflow(null);
      setSendPreview(null);
      setSendDraft(null);
      setApprovalPreview(null);
      setWorkflowNote("");
      const done: Partial<Record<WorkflowKind, string>> = {
        submit: "quotes.done.submit",
        approve: "quotes.done.approve",
        rejectInternal: "quotes.done.rejectInternal",
      };
      // Approving a step before the last passes the quote to the next approver.
      const doneKey =
        targetWorkflow === "approve" && data.status === "PendingApproval"
          ? "quotes.done.approveStep"
          : done[targetWorkflow];
      toast({
        title: doneKey
          ? t(doneKey, { code: data.code, name: data.approvalApproverName ?? "" })
          : t(workflowLabelKey(targetWorkflow)),
      });
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
      if (isConcurrencyConflict(err)) await load();
    } finally {
      setWorkflowBusy(false);
    }
  };

  const handleWorkflowClick = async (k: WorkflowKind) => {
    if (quote?.archivedAt) return;
    if (k === "submit" && quote) {
      setWorkflowBusy(true);
      setApprovalError("");
      setApprovalPreview(null);
      try {
        const { data } = await adminApi.getQuoteApprovalChain(quote.id);
        setApprovalChain(data);
        setChosenApprovers(data.map(() => null));
        setWorkflowNote("");
        setWorkflow(k);
      } catch (err) {
        toast({
          title: t("common.error"),
          description: uiError(err),
          variant: "destructive",
        });
      } finally {
        setWorkflowBusy(false);
      }
      return;
    }
    if (k === "send" && quote) {
      setWorkflowBusy(true);
      try {
        const { data } = await adminApi.getQuoteEmailPreview(quote.id);
        setWorkflowNote("");
        setSendPreview(data);
        setSendDraft(data);
        setHtmlBodyOpen(false);
        setWorkflow(k);
      } catch (err) {
        toast({
          title: t("common.error"),
          description: uiError(err),
          variant: "destructive",
        });
      } finally {
        setWorkflowBusy(false);
      }
      return;
    }
    setWorkflowNote("");
    setWorkflow(k);
  };

  // Sales takes back a waiting quote whose approver can no longer decide it.
  const withdrawApproval = async () => {
    if (
      !quote ||
      quote.archivedAt ||
      !(await confirmAction(t("quotes.approval.withdrawToDraftConfirm"), {
        destructive: false,
        confirmLabel: t("quotes.approval.withdrawAction"),
      }))
    )
      return;
    setWorkflowBusy(true);
    try {
      const { data } = await adminApi.withdrawQuoteApproval(quote.id, {
        rowVersion: quote.rowVersion,
      });
      setQuote(data);
      setForm(toFormState(data));
      toast({ title: t("quotes.done.withdrawApproval", { code: data.code }) });
    } catch (err) {
      toast({ title: t("common.error"), description: uiError(err), variant: "destructive" });
      if (isConcurrencyConflict(err)) await load();
    } finally {
      setWorkflowBusy(false);
    }
  };

  const previewApprovalEmail = async () => {
    if (!quote || !chainReady) return;
    setWorkflowBusy(true);
    setApprovalError("");
    setApprovalPreview(null);
    try {
      const { data } = await adminApi.previewQuoteApprovalEmail(quote.id, {
        approverUserIds: chosenApproverIds,
        rowVersion: quote.rowVersion,
      });
      setApprovalPreview(data);
    } catch (err) {
      setApprovalError(uiError(err));
    } finally {
      setWorkflowBusy(false);
    }
  };

  const handleUploadDocument = async () => {
    if (
      !quote ||
      quote.archivedAt ||
      documentFiles.length === 0 ||
      (uploadAsMain && documentFiles.length !== 1)
    )
      return;
    setUploadingDocument(true);
    const failed: string[] = [];
    let uploaded = 0;
    try {
      for (const file of documentFiles) {
        try {
          await adminApi.uploadQuoteDocument(
            quote.id,
            file,
            documentLabel,
            uploadAsMain,
            uploadAsMain ? quote.rowVersion : undefined,
          );
          uploaded += 1;
        } catch (err) {
          failed.push(`${file.name}: ${uiError(err)}`);
        }
      }
    } finally {
      setDocumentFiles([]);
      setUploadingDocument(false);
    }
    if (uploaded > 0) {
      setDocumentLabel("");
      await Promise.all([loadDocuments(), load()]);
      setUploadAsMain(false);
      toast({ title: t("quotes.document.uploaded") });
    }
    if (failed.length > 0) {
      toast({
        title: t("common.error"),
        description: failed.join(" · "),
        variant: "destructive",
      });
    }
  };

  const handleDeleteDocument = async (documentId: number) => {
    if (!quote || quote.archivedAt || !(await confirmAction(t("quotes.document.deleteConfirm"))))
      return;
    setDeletingDocumentId(documentId);
    try {
      await adminApi.deleteQuoteDocument(quote.id, documentId, quote.rowVersion);
      await load();
      setDocuments((current) => current?.filter((document) => document.id !== documentId) ?? []);
      toast({ title: t("quotes.document.deleted") });
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setDeletingDocumentId(null);
    }
  };

  const preview = useMemo(() => {
    if (!quote || !form?.method) return null;
    return computePreview(form.method, form, boqSubtotal);
  }, [quote, form, boqSubtotal]);

  // -------- render --------

  if (!Number.isFinite(quoteId))
    return (
      <AdminLayout>
        <PageError message={t("common.notFound")} />
      </AdminLayout>
    );
  if (loading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error)
    return (
      <AdminLayout>
        <PageError message={error} onRetry={() => void load()} />
      </AdminLayout>
    );
  if (!quote || !form) return null;

  const fieldErrorProps = (field: QuoteErrorField, hintId?: string) => ({
    "aria-invalid": fieldErrors[field] ? true : undefined,
    "aria-describedby":
      [hintId, fieldErrors[field] ? `quote-error-${field}` : undefined].filter(Boolean).join(" ") ||
      undefined,
  });
  const fieldError = (field: QuoteErrorField) =>
    fieldErrors[field] && (
      <p id={`quote-error-${field}`} role="alert" className="text-sm text-destructive">
        {fieldErrors[field]}
      </p>
    );

  // Amounts in the edit form come verbatim from the selected catalog or project BOQ, so
  // the form's currency follows that source until the save adopts it.
  const appliedBoq =
    pendingBoq && form.projectBoqRevisionId === pendingBoq.revisionId ? pendingBoq : null;
  const previewCurrency =
    (editing
      ? form.method === "Boq"
        ? appliedBoq?.currency
        : effectiveRevision?.currency
      : null) ?? quote.currency;

  // While editing the form's price and cost give a live margin; otherwise the server's number stands.
  const livePrice = (preview?.subtotal ?? quote.subtotal) * (1 - form.discountPercent / 100);
  const marginPercent = editing
    ? form.expectedCost == null || livePrice <= 0
      ? null
      : Math.round(((livePrice - form.expectedCost) / livePrice) * 1000) / 10
    : (quote.expectedMarginPercent ?? null);

  const activeWordsCurrency = editing && preview ? previewCurrency : quote.currency;
  const fileQuote = quote.method === "File";
  const statusKinds = WORKFLOW_BY_STATUS[quote.status].filter(
    (action) => !fileQuote || action !== "send",
  );
  const awaitingInputPrice = !fileQuote && quote.status === "Draft" && quote.grandTotal === 0;
  const lastSubmit = [...quote.approvalLogs].reverse().find((log) => log.action === "Submit");
  // Every method except the area rate prices from the project BOQ.
  const boqPricing =
    !fileQuote && form.method !== "UnitCost" && !(awaitingInputPrice && !form.method);
  const unpricedLines = quote.items.filter((item) => item.priceMissing).length;
  const isTerminal =
    quote.status === "CustomerApproved" ||
    quote.status === "Rejected" ||
    quote.status === "Cancelled";
  // Sales can price the quote once an approved input price or project BOQ exists.
  const priceSourceReady = approvedInputOffers.length > 0 || projectBoq != null;
  // Who decides now, from the chain fixed when the quote was sent. A quote sent before
  // chains has one approver, the chosen Procurement Manager.
  const approvalSteps = quote.approvalSteps ?? [];
  const decideOnBehalfOf = onBehalfOf("Quote", quote.id);
  const currentStepIndex = approvalSteps.findIndex((step) => step.state === "Current");
  const currentStep = approvalSteps[currentStepIndex];
  const nextApprover = currentStep ? approvalSteps[currentStepIndex + 1] : undefined;
  // A later approver who can no longer approve would stop the quote when it reaches them.
  const laterApproverUnavailable = approvalSteps.find(
    (step) => step.state === "Waiting" && step.available === false,
  );
  const currentApproval =
    quote.status !== "PendingApproval"
      ? undefined
      : currentStep
        ? {
            name: currentStep.approverName,
            role: currentStep.name,
            current: currentStepIndex + 1,
            total: approvalSteps.length,
            available: quote.approvalApproverAvailable !== false,
          }
        : {
            name: quote.approvalApproverName ?? "—",
            // A quote sent before approval chains waits for the head of Cung ứng.
            role: `${t("rbac.role.DEPT_HEAD.label")} · ${t("rbac.group.procurement")}`,
            current: 1,
            total: 1,
            available: quote.approvalApproverAvailable !== false,
          };
  // The server lets only the owner, or someone who sees every quote, change one.
  const reachesQuote = canSeeAllQuotes || quote.ownerUserId === currentUserId;
  const readOnly = Boolean(quote.archivedAt);
  const canMove = reachesQuote && (canApprove || !quoteArchiveNeedsApproval(quote.status));
  const mayChange = !readOnly && canManage && reachesQuote;
  // Taking a quote back is a change, so it stays with its owner (or someone who sees every
  // quote), even though everyone in the chain can read it.
  const canWithdraw = mayChange;
  const canExtendValidity =
    !readOnly &&
    canApprove &&
    (quote.status === "Approved" ||
      quote.status === "SentToCustomer" ||
      quote.status === "Expired");
  // Later than the current expiry and no earlier than tomorrow, as the server requires.
  const currentValidity = quote.validUntil?.slice(0, 10) ?? "";
  const today = todayIsoDate();
  const nextValidityDay = new Date(currentValidity > today ? currentValidity : today);
  nextValidityDay.setUTCDate(nextValidityDay.getUTCDate() + 1);
  const earliestValidityDate = nextValidityDay.toISOString().slice(0, 10);
  const resetValidityDialog = () => {
    setExtendValidityOpen(false);
    setNewValidUntil("");
    setValidityNote("");
    setValidityError("");
  };
  const extendValidity = async () => {
    if (!canExtendValidity || validityBusy || newValidUntil < earliestValidityDate) return;
    setValidityBusy(true);
    setValidityError("");
    try {
      await adminApi.extendQuoteValidity(quote.id, {
        newValidUntil: `${newValidUntil}T23:59:59Z`,
        note: validityNote.trim() || undefined,
        rowVersion: quote.rowVersion,
      });
      resetValidityDialog();
      await load();
      toast({ title: t("quotes.done.extendValidity") });
    } catch (err) {
      setValidityError(uiError(err));
      // Someone else may have moved the expiry: show the current one and its minimum.
      await load();
    } finally {
      setValidityBusy(false);
    }
  };
  const decides = quote.approvalApproverUserId === currentUserId || !!decideOnBehalfOf;
  const approverOnly = isPendingApprover(statusKinds, { canApprove, decides });
  const workflowButtons = quoteActionButtons(readOnly ? [] : statusKinds, {
    canApprove,
    decides,
    canManage,
    canSend,
    reaches: reachesQuote,
  });
  // Approving now would stop: the next person can no longer approve, so say so up front.
  const nextApproverBlocked = nextApprover?.available === false;
  const showEditToggle =
    !readOnly &&
    canManage &&
    !editing &&
    !isTerminal &&
    quote.status !== "PendingApproval" &&
    reachesQuote;
  const primaryInputPackage =
    inputPricePackages.find((item) => item.status !== "Completed") ?? inputPricePackages[0];
  const primaryFinancePackage = selectQuoteFinanceReview(financeReviewPackages, quote.version);
  const financeApproved = quote.financeReviewApproved === true;
  const sendNeedsFinanceReview =
    !fileQuote && !editing && quote.status === "Approved" && !quote.isExpired && !financeApproved;

  // A quote the customer or an approver has signed off on is the point where a
  // contract can be raised from it.
  // One contract per quote: the server refuses a second, so the page does not offer it.
  const contractRaised = quote.contractId != null;
  const canRaiseContract =
    !readOnly && canManageContracts && !editing && !contractRaised && isContractReadyQuote(quote);
  const canLinkProject =
    fileQuote &&
    !readOnly &&
    !editing &&
    reachesQuote &&
    has(ADMIN_PERMS.quotesLinkProject) &&
    quote.operationalProjectId == null &&
    (quote.status === "Draft" ||
      (quote.status === "Approved" && quote.validUntil != null && !quote.isExpired));
  const openProjectLink = async () => {
    setProjectOptions([]);
    setProjectToLink(null);
    setProjectLinkError(null);
    setLinkProjectOpen(true);
    setProjectLinkBusy(true);
    try {
      const { data } = await adminApi.listOperationalProjects({
        customerId: quote.customerId,
        pageSize: 100,
      });
      setProjectOptions(
        data.items
          .filter((project) => project.status !== "Completed" && project.status !== "Cancelled")
          .map((project) => ({ value: String(project.id), label: project.name })),
      );
    } catch (err) {
      setProjectLinkError(uiError(err));
    } finally {
      setProjectLinkBusy(false);
    }
  };
  const linkProject = async () => {
    if (!projectToLink) return;
    setProjectLinkBusy(true);
    setProjectLinkError(null);
    try {
      await adminApi.linkQuoteProject(quote.id, Number(projectToLink), quote.rowVersion);
      setLinkProjectOpen(false);
      await load();
    } catch (err) {
      setProjectLinkError(uiError(err));
      if (isConcurrencyConflict(err)) await load();
    } finally {
      setProjectLinkBusy(false);
    }
  };
  const canLinkContract = canRaiseContract && quote.customerId != null;

  // Build with URLSearchParams so absent optional references do not reach the
  // contract form as the string "undefined".
  const goToContractForm = () => {
    const params = new URLSearchParams({ fromQuote: String(quote.id), quoteCode: quote.code });
    if (quote.opportunityId) params.set("opportunityId", String(quote.opportunityId));
    if (quote.customerId) params.set("customerId", String(quote.customerId));
    if (quote.operationalProjectId)
      params.set("operationalProjectId", String(quote.operationalProjectId));
    if (quote.grandTotal > 0) params.set("value", String(quote.grandTotal));
    if (quote.type) params.set("quoteType", quote.type);
    navigate(`/admin/contracts?${params.toString()}`);
  };
  const cancelAction = workflowButtons.find(({ action }) => action === "cancel");
  const blockedReasons =
    editing || readOnly
      ? []
      : [
          ...new Set([
            ...workflowButtons.flatMap((button) => button.blocked ?? []),
            ...(canManage && !approverOnly && !reachesQuote ? (["notOwner"] as const) : []),
          ]),
        ];

  return (
    <AdminLayout>
      {/* ---------- Header ---------- */}
      <section
        className="mb-4 flex min-w-0 flex-col gap-4 rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card p-5 erp-surface"
        data-testid="quote-detail-header"
      >
        <div className="min-w-0 w-full">
          <div className="mb-1.5 flex items-center gap-2 text-sm text-muted-foreground">
            <Button variant="ghost" size="sm" asChild className="h-7 px-2">
              <Link to="/admin/quotes" aria-label={t("form.back")}>
                <ArrowLeft className="h-4 w-4" />
              </Link>
            </Button>
            <span className="min-w-0 [overflow-wrap:anywhere]">
              {t("quotes.field.opportunity")}:{" "}
              {quote.opportunityName ?? t("quotes.field.noOpportunity")}
            </span>
          </div>
          <h1 className="text-xl font-semibold tracking-tight sm:text-2xl flex flex-wrap items-center gap-2.5">
            <span className="min-w-0 max-w-full break-all font-mono">{quote.code}</span>
            <Badge
              variant="outline"
              className={cn("max-w-full whitespace-normal text-xs", STATUS_STYLES[quote.status])}
            >
              {t(quoteStatusLabelKey(quote.status))}
            </Badge>
            <span className="rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-medium text-foreground">
              V{quote.version}
            </span>
            <ArchivedBadge record={quote} />
          </h1>
          <RecordArchiveInfo record={quote} />
          {quote.customerName && (
            <p className="mt-1.5 text-sm text-muted-foreground [overflow-wrap:anywhere]">
              <User className="mr-1 inline h-3.5 w-3.5" />
              {t("quotes.field.customer")}:{" "}
              <span className="font-medium text-foreground/90">
                {quote.customerName} <ArchivedBadge archived={quote.customerArchived} />
              </span>
            </p>
          )}
          {(quote.projectName ?? quote.projectNameText) && (
            <p className="mt-1 text-sm text-muted-foreground [overflow-wrap:anywhere]">
              {t("quotes.field.projectNameText")}:{" "}
              <span className="font-medium text-foreground/90">
                {quote.projectName ?? quote.projectNameText}
              </span>
            </p>
          )}
          {currentApproval && (
            <p className="mt-2 flex flex-wrap items-baseline gap-x-3 gap-y-1 text-sm [overflow-wrap:anywhere]">
              <span>{t("approvalEmail.awaiting", { name: currentApproval.name })}</span>
              <Deadline date={toDateTimeLocalValue(currentStep?.dueAt).slice(0, 10)} />
            </p>
          )}
        </div>

        <div className="grid w-full min-w-0 gap-2 sm:flex sm:flex-wrap [&_button]:h-auto [&_button]:min-h-10 [&_button]:whitespace-normal [&_svg]:shrink-0">
          {!editing && canManageWorkPackages && quote.operationalProjectId && (
            <>
              {!fileQuote && quote.status === "Draft" && (!readOnly || primaryInputPackage) && (
                <Button
                  variant={awaitingInputPrice && !showEditToggle ? "default" : "outline"}
                  asChild
                >
                  <Link
                    to={
                      primaryInputPackage
                        ? `/admin/work-packages/${primaryInputPackage.id}`
                        : `/admin/work-packages?create=1&purpose=ProcurementInputPricing&projectId=${quote.operationalProjectId}${quote.opportunityId == null ? "" : `&opportunityId=${quote.opportunityId}`}&quoteId=${quote.id}&quoteCode=${encodeURIComponent(quote.code)}`
                    }
                  >
                    {primaryInputPackage ? (
                      <Link2 className="mr-1.5 h-4 w-4" />
                    ) : (
                      <Plus className="mr-1.5 h-4 w-4" />
                    )}
                    {t(
                      primaryInputPackage
                        ? "quotes.action.viewInputPriceRequest"
                        : "quotes.action.requestInputPrice",
                    )}
                  </Link>
                </Button>
              )}
              {quote.status === "Approved" && financeReviewUnavailable && (
                <p className="w-full text-xs text-muted-foreground">
                  {t("quotes.financeReview.unavailable")}
                </p>
              )}
              {quote.status === "Approved" &&
                !financeReviewUnavailable &&
                (!readOnly || primaryFinancePackage) && (
                  <Button variant={sendNeedsFinanceReview ? "default" : "outline"} asChild>
                    <Link
                      to={
                        primaryFinancePackage
                          ? `/admin/work-packages/${primaryFinancePackage.id}`
                          : `/admin/work-packages?create=1&purpose=FinanceCommercialReview&projectId=${quote.operationalProjectId}${quote.opportunityId == null ? "" : `&opportunityId=${quote.opportunityId}`}&quoteId=${quote.id}&quoteCode=${encodeURIComponent(quote.code)}`
                      }
                    >
                      {primaryFinancePackage ? (
                        <Link2 className="mr-1.5 h-4 w-4" />
                      ) : (
                        <CheckCheck className="mr-1.5 h-4 w-4" />
                      )}
                      {t(
                        primaryFinancePackage
                          ? "quotes.action.viewFinanceReview"
                          : "quotes.action.requestFinanceReview",
                      )}
                    </Link>
                  </Button>
                )}
            </>
          )}
          {canLinkProject && (
            <Button variant="outline" onClick={() => void openProjectLink()}>
              <Link2 className="mr-1.5 h-4 w-4" />
              {t("quotes.action.linkProject")}
            </Button>
          )}
          {!editing && canExtendValidity && (
            <Button variant="outline" onClick={() => setExtendValidityOpen(true)}>
              {t("quotes.action.extendValidity")}
            </Button>
          )}
          {!editing && !awaitingInputPrice && (
            <Button
              variant="outline"
              data-testid="quote-download-excel"
              onClick={() => void downloadSpreadsheet()}
              disabled={exportingSpreadsheet}
            >
              {exportingSpreadsheet ? (
                <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
              ) : (
                <Download className="mr-1.5 h-4 w-4" />
              )}
              {t("quotes.action.downloadExcel")}
            </Button>
          )}
          {showEditToggle && (
            <Button
              variant={awaitingInputPrice ? "default" : "outline"}
              data-testid="quote-edit"
              disabled={!reachesQuote}
              onClick={() => {
                setActiveTab("content");
                setEditing(true);
              }}
            >
              <Pencil className="mr-1.5 h-4 w-4" />
              {t(awaitingInputPrice ? "quotes.action.prepareOutput" : "common.edit")}
            </Button>
          )}
          {!editing &&
            workflowButtons.some(
              (button) => !button.blocked && button.action.match(/^(approve|rejectInternal)$/),
            ) && <OnBehalfBadge name={decideOnBehalfOf} />}
          {!editing &&
            workflowButtons
              .filter(({ action }) => action !== "cancel")
              .filter(({ action }) => action !== "submit" || !awaitingInputPrice)
              .map(({ action: k, blocked }) => (
                <Button
                  key={k}
                  variant={
                    blocked ||
                    k === "rejectInternal" ||
                    k === "customerReject" ||
                    (k === "send" && (quote.isExpired || !financeApproved))
                      ? "outline"
                      : "default"
                  }
                  onClick={() => handleWorkflowClick(k)}
                  disabled={
                    workflowBusy ||
                    !!blocked ||
                    // Both cases are explained on the page.
                    (k === "approve" || k === "rejectInternal"
                      ? quote.approvalApproverAvailable === false
                      : k === "send" && (quote.isExpired || !financeApproved))
                  }
                >
                  {workflowIcon(k)}
                  {t(workflowLabelKey(k))}
                </Button>
              ))}
          {canRaiseContract && (
            <Button variant="outline" onClick={goToContractForm}>
              <FileText className="mr-1.5 h-4 w-4" />
              {t("quotes.createContract.action")}
            </Button>
          )}
          {canLinkContract && (
            <Button
              variant="outline"
              data-testid="quote-link-contract"
              onClick={() => setLinkContractOpen(true)}
            >
              <Link2 className="mr-1.5 h-4 w-4" />
              {t("quoteLink.fromQuote.action")}
            </Button>
          )}
          {contractRaised && (
            <Button variant="outline" asChild data-testid="quote-open-contract">
              <Link to={`/admin/contracts/${quote.contractId}`}>
                <FileText className="mr-1.5 h-4 w-4" />
                {t("quotes.contractRaised.open", { number: quote.contractNumber ?? "" })}
              </Link>
            </Button>
          )}
          {!editing && (
            <RecordArchiveActions
              record={quote}
              name={quote.code}
              api={quoteArchiveApi}
              canArchive={canMove && !workflowBusy && has(ADMIN_PERMS.quotesArchive)}
              canRestore={canMove && has(ADMIN_PERMS.quotesRestore)}
              canPurge={reachesQuote && has(ADMIN_PERMS.quotesPurge)}
              showArchivedInfo={false}
              onChanged={(change) => {
                if (change === "purged") navigate("/admin/quotes");
                else void load(true);
              }}
            />
          )}
          {!editing && cancelAction && (
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <Button variant="outline" data-testid="quote-more-actions">
                  <MoreHorizontal className="mr-1.5 h-4 w-4" aria-hidden="true" />
                  {t("common.actions")}
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="w-56">
                <DropdownMenuItem
                  disabled={workflowBusy || !!cancelAction.blocked}
                  onSelect={() => handleWorkflowClick("cancel")}
                >
                  <Ban className="h-4 w-4" aria-hidden="true" />
                  {t("quotes.action.cancel")}
                </DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
          )}
          {blockedReasons.map((reason) => (
            <BlockedNote key={reason} reason={reason} />
          ))}
          {sendNeedsFinanceReview &&
            workflowButtons.some((button) => button.action === "send" && !button.blocked) && (
              <p
                className="w-full text-xs text-muted-foreground"
                data-testid="quote-send-finance-blocked"
              >
                {t(
                  quote.operationalProjectId
                    ? "quotes.blocked.financeReviewRequired"
                    : "quotes.blocked.projectRequiredForFinance",
                )}
              </p>
            )}
        </div>
      </section>

      <KeyFigureStrip
        className="mb-4"
        columns={4}
        items={[
          {
            label: t("quotes.field.grandTotal"),
            value: formatMoney(quote.grandTotal, quote.currency),
            valueClassName: "font-mono text-xl font-semibold text-info-strong",
          },
          {
            label: t("quotes.field.method"),
            value: awaitingInputPrice
              ? t("quotes.method.notSelected")
              : t(`quotes.method.${quote.method}`),
            valueClassName: "text-base font-medium",
          },
          {
            label: t("quotes.field.validUntil"),
            value: (
              <>
                {quote.validUntil ? formatDate(quote.validUntil.slice(0, 10)) : "—"}
                {quote.isExpired && (
                  <Badge variant="outline" className={cn("ml-2", STATUS_TONE_CLASSES.late)}>
                    {t("quotes.status.Expired")}
                  </Badge>
                )}
              </>
            ),
            valueClassName: "font-mono text-base font-medium",
          },
          {
            label: t("quotes.field.owner"),
            value: quote.ownerName ?? "—",
            valueClassName: "text-base font-medium",
          },
        ]}
      />

      <DelegatedDecisionHistory
        source="Quote"
        recordId={quote.id}
        version={quote.rowVersion}
        className="mb-4"
      />
      {quote.method === "Boq" && unpricedLines > 0 && (
        // A warning only: sending for approval and to the customer stay open.
        <InlineWarning message={t("quotes.unpricedLines", { count: groupNumber(unpricedLines) })} />
      )}
      <QuoteProgressPanel
        archived={readOnly}
        fileQuote={fileQuote}
        hasProject={quote.operationalProjectId != null}
        currentApproval={currentApproval}
        contractNumber={quote.contractNumber ?? undefined}
        status={quote.status}
        grandTotal={quote.grandTotal}
        priceSourceReady={priceSourceReady}
        financeApproved={financeApproved}
      >
        {fileQuote && quote.opportunityId == null && (
          <p className="mt-2 text-sm text-muted-foreground">{t("quotes.progress.gateSkipped")}</p>
        )}
        {quote.approvalApproverUserId && (
          <div
            className="mt-3 border-t border-border/80 pt-3 text-sm"
            data-testid="quote-approval-email-status"
          >
            {(quote.approvalSteps?.length ?? 0) <= 1 && (
              <p className="font-medium">
                {t("quotes.approval.recipient")}: {quote.approvalApproverName ?? "—"}
              </p>
            )}
            {(quote.approvalSteps?.length ?? 0) > 1 && (
              <ol className="space-y-2" data-testid="quote-approval-steps">
                {quote.approvalSteps!.map((step, index) => (
                  <WorkflowStep
                    key={`${step.order}-${index}`}
                    state={
                      step.state === "Approved"
                        ? "done"
                        : step.state === "Current"
                          ? "current"
                          : "next"
                    }
                    marker={index + 1}
                  >
                    <span className="min-w-0">
                      <span className="block font-medium text-foreground">
                        {step.approverName}
                        <span className="font-normal text-muted-foreground"> · {step.name}</span>
                      </span>
                      <span
                        className={
                          step.state === "Approved"
                            ? "block text-xs text-success-strong"
                            : step.state === "Current"
                              ? "block text-xs font-medium text-foreground"
                              : "block text-xs text-muted-foreground"
                        }
                      >
                        {t(`quotes.approval.stepState.${step.state}`)}
                        {step.state === "Approved" && step.decidedAt
                          ? ` ${formatDateTime(step.decidedAt)}`
                          : step.state === "Current" && step.dueAt
                            ? ` · ${t("quotes.approval.dueAt", { at: formatDateTime(step.dueAt) })}`
                            : ""}
                      </span>
                      {step.state !== "Approved" && step.available === false && (
                        <span className="block text-xs font-medium text-destructive">
                          {t("quotes.approval.stepUnavailable")}
                        </span>
                      )}
                    </span>
                  </WorkflowStep>
                ))}
              </ol>
            )}
            {quote.approvalEmailStatus && (
              <p className="mt-1 text-muted-foreground">
                {t(`quotes.approval.status.${quote.approvalEmailStatus}`)}
              </p>
            )}
            {quote.status === "PendingApproval" &&
              quote.approvalApproverAvailable !== false &&
              quote.approvalApproverUserId !== currentUserId && (
                <p className="mt-1 text-muted-foreground">
                  {t("quotes.approval.onlyChosen", { name: quote.approvalApproverName ?? "—" })}
                </p>
              )}
            {quote.status === "PendingApproval" && laterApproverUnavailable && (
              <p role="alert" className="mt-1 text-destructive">
                {t("quotes.approval.laterUnavailable", {
                  name: laterApproverUnavailable.approverName,
                })}
              </p>
            )}
            {quote.status === "PendingApproval" && quote.approvalApproverAvailable === false && (
              <p role="alert" className="mt-1 text-destructive">
                {t("quotes.approval.currentNotEligible", {
                  name: quote.approvalApproverName ?? "—",
                })}
              </p>
            )}
            {!readOnly && quote.status === "PendingApproval" && canManage && !approverOnly && (
              <div className="mt-2 space-y-2">
                <p className="text-muted-foreground">{t("quotes.approval.pendingLocked")}</p>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={workflowBusy || !canWithdraw}
                  onClick={() => void withdrawApproval()}
                  data-testid="quote-withdraw-approval"
                >
                  {t("quotes.approval.withdrawToDraft")}
                </Button>
              </div>
            )}
            {quote.status === "PendingApproval" &&
              !canWithdraw &&
              quote.approvalApproverAvailable === false && (
                <p className="mt-1 text-muted-foreground">
                  {t("quotes.approval.withdrawByOwner", { owner: quote.ownerName ?? "—" })}
                </p>
              )}
            {quote.approvalEmailStatus === "NeedsAction" && (
              <p className="mt-1 text-destructive">{t("quotes.approval.needsReviewAction")}</p>
            )}
            {(quote.approvalEmailStatus === "Pending" ||
              quote.approvalEmailStatus === "Sending") && (
              <Button variant="outline" size="sm" className="mt-2" onClick={() => void load()}>
                {t("common.refresh")}
              </Button>
            )}
          </div>
        )}
      </QuoteProgressPanel>

      {awaitingInputPrice && !editing && (
        <div className="mb-4 rounded-lg border border-warning/40 bg-warning-soft p-4 text-sm text-warning-strong">
          {t(
            inputOffersUnavailable
              ? "quotes.inputPrice.unavailable"
              : approvedInputOffers.length > 0
                ? "quotes.inputPrice.readyForOutput"
                : projectBoq != null
                  ? "quotes.inputPrice.readyFromProjectBoq"
                  : "quotes.inputPrice.awaitingApproval",
          )}
        </div>
      )}

      {inputPricePackages.length > 0 && (
        <section
          className="mb-4 overflow-hidden rounded-xl border bg-card"
          data-testid="quote-input-requests"
        >
          <div className="border-b p-4">
            <h2 className="font-semibold flex items-center gap-2">
              {t("quotes.inputPrice.requests")}
              <InfoTip>{t("quotes.inputPrice.requestHelp")}</InfoTip>
            </h2>
          </div>
          <div className="divide-y">
            {inputPricePackages.map((item) => (
              <div key={item.id} className="space-y-3 p-4" data-testid="quote-input-request">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Link
                    className="min-w-0 font-medium text-primary hover:underline"
                    to={`/admin/work-packages/${item.id}`}
                  >
                    {item.code} · {item.name}
                  </Link>
                  <Badge variant="outline">{t(`workPackages.status.${item.status}`)}</Badge>
                </div>
                {item.inputPriceOffers.length === 0 ? (
                  <p className="text-sm text-muted-foreground">
                    {t("workPackages.inputPrice.empty")}
                  </p>
                ) : (
                  <>
                    <div className="flex flex-wrap gap-2 text-xs">
                      {(["Draft", "Submitted", "Approved", "Rejected"] as const).map((status) => {
                        const count = item.inputPriceOffers.filter(
                          (offer) => offer.status === status,
                        ).length;
                        return count > 0 ? (
                          <Badge key={status} variant="secondary">
                            {t(`workPackages.businessStatus.${status}`)}: {groupNumber(count)}
                          </Badge>
                        ) : null;
                      })}
                    </div>
                    <div className="divide-y rounded-lg border text-sm">
                      {item.inputPriceOffers.map((offer) => (
                        <div
                          key={offer.id}
                          className="flex flex-col gap-1 p-3 sm:flex-row sm:items-center sm:justify-between sm:gap-3"
                        >
                          <span className="min-w-0 break-words">
                            {offer.vendorName} · {offer.supplierReference}
                          </span>
                          <Badge className="w-fit shrink-0" variant="outline">
                            {t(`workPackages.businessStatus.${offer.status}`)}
                          </Badge>
                        </div>
                      ))}
                    </div>
                  </>
                )}
              </div>
            ))}
          </div>
        </section>
      )}

      {/* ---------- Body ---------- */}
      <Tabs
        value={activeTab}
        className="w-full"
        onValueChange={(v) => {
          setActiveTab(v);
          if (v === "versions" && !versions) void loadVersions();
          if ((v === "documents" || v === "workflow") && documents === null && !documentsLoading)
            void loadDocuments();
        }}
      >
        <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
          <TabsTrigger value="content">
            <ListChecks className="mr-1.5 h-4 w-4" />
            {t("quotes.tab.content")}
          </TabsTrigger>
          <TabsTrigger value="versions">
            <History className="mr-1.5 h-4 w-4" />
            {t("quotes.tab.versions")}
          </TabsTrigger>
          <TabsTrigger value="documents">
            <FileText className="mr-1.5 h-4 w-4" />
            {t("quotes.tab.documents")}
          </TabsTrigger>
          <TabsTrigger value="workflow">{t("quotes.tab.workflow")}</TabsTrigger>
        </ScrollableTabsList>

        {/* ---------- CONTENT ---------- */}
        <TabsContent value="content" className="mt-4">
          <div className="grid gap-4 xl:grid-cols-[minmax(0,1fr)_320px] xl:gap-6">
            <div className="min-w-0 space-y-4">
              <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
                <section className="p-5">
                  <h3 className="mb-3 text-sm font-semibold">{t("quotes.section.terms")}</h3>
                  <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
                    <FormField label={t("quotes.field.type")}>
                      <Select
                        value={form.type ?? ""}
                        disabled={!editing}
                        onValueChange={(value) =>
                          setForm({ ...form, type: value === "none" ? null : (value as QuoteType) })
                        }
                      >
                        <SelectTrigger data-testid="quote-type">
                          <SelectValue placeholder={t("quotes.type.notSet")} />
                        </SelectTrigger>
                        <SelectContent>
                          {fileQuote && (
                            <SelectItem value="none">{t("quotes.type.notSet")}</SelectItem>
                          )}
                          {QUOTE_TYPES.map((type) => (
                            <SelectItem key={type} value={type}>
                              {t(`contracts.type.${type}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FormField>
                    <FormField label={t("quotes.field.expectedCost")}>
                      <MoneyInput
                        showZero={form.expectedCost != null}
                        data-testid="quote-expected-cost"
                        value={form.expectedCost ?? 0}
                        disabled={!editing}
                        onChange={(value) => setForm({ ...form, expectedCost: value })}
                      />
                    </FormField>
                    {fileQuote ? (
                      <FormField label={t("quotes.field.subtotalBeforeTax")}>
                        <MoneyInput
                          value={form.subtotalBeforeTax ?? 0}
                          disabled={!editing}
                          onChange={(value) => setForm({ ...form, subtotalBeforeTax: value })}
                        />
                      </FormField>
                    ) : (
                      <FormField label={t("quotes.field.discountPercent")}>
                        <Input
                          {...fieldErrorProps("discountPercent")}
                          type="number"
                          min={0}
                          max={100}
                          value={form.discountPercent}
                          disabled={!editing}
                          onChange={(e) =>
                            setForm({ ...form, discountPercent: Number(e.target.value) })
                          }
                        />
                        {fieldError("discountPercent")}
                      </FormField>
                    )}
                    <FormField label={t("quotes.field.vatPercent")}>
                      <Input
                        {...fieldErrorProps("vatPercent")}
                        type="number"
                        min={0}
                        max={100}
                        value={form.vatPercent}
                        disabled={!editing}
                        onChange={(e) => setForm({ ...form, vatPercent: Number(e.target.value) })}
                      />
                      {fieldError("vatPercent")}
                    </FormField>
                    <FormField label={t("quotes.field.validUntil")}>
                      <Input
                        type="date"
                        value={form.validUntil?.slice(0, 10) ?? ""}
                        disabled={!editing}
                        onChange={(e) =>
                          setForm({
                            ...form,
                            validUntil: e.target.value ? `${e.target.value}T23:59:59Z` : null,
                          })
                        }
                      />
                    </FormField>
                    {fileQuote && !quote.operationalProjectId && (
                      <FormField label={t("quotes.field.projectNameText")}>
                        <Input
                          value={form.projectNameText ?? ""}
                          disabled={!editing}
                          maxLength={300}
                          onChange={(event) =>
                            setForm({ ...form, projectNameText: event.target.value || null })
                          }
                        />
                      </FormField>
                    )}
                    <ReminderDaysField
                      id="quote-expiry-reminder-days"
                      labelClassName={FORM_FIELD_LABEL}
                      value={form.expiryReminderDays ?? DEFAULT_REMINDER_DAYS}
                      disabled={!editing}
                      onChange={(days) => setForm({ ...form, expiryReminderDays: days })}
                    />
                    <FormField label={t("quotes.field.note")}>
                      <Input
                        value={form.note ?? ""}
                        disabled={!editing}
                        onChange={(e) => setForm({ ...form, note: e.target.value })}
                      />
                    </FormField>
                  </div>
                </section>
                {(!fileQuote || form.inputPriceOfferId || approvedInputOffers.length > 0) && (
                  <div className="p-5">
                    <FormField label={t("quotes.field.inputPriceOffer")}>
                      {editing ? (
                        <Select
                          value={form.inputPriceOfferId ? String(form.inputPriceOfferId) : "none"}
                          onValueChange={(value) =>
                            setForm({
                              ...form,
                              inputPriceOfferId: value === "none" ? null : Number(value),
                              // The offer may cover only part of the work, so the cost stays editable.
                              expectedCost:
                                value === "none"
                                  ? form.expectedCost
                                  : (approvedInputOffers.find((offer) => offer.id === Number(value))
                                      ?.subtotal ?? form.expectedCost),
                            })
                          }
                        >
                          <SelectTrigger {...fieldErrorProps("inputPriceOfferId")}>
                            <SelectValue placeholder={t("quotes.inputPrice.none")} />
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value="none">{t("quotes.inputPrice.none")}</SelectItem>
                            {approvedInputOffers.map((offer) => (
                              <SelectItem key={offer.id} value={String(offer.id)}>
                                {offer.vendorName} · {offer.supplierReference} ·{" "}
                                {formatMoney(offer.grandTotal, offer.currency)}
                              </SelectItem>
                            ))}
                          </SelectContent>
                        </Select>
                      ) : (
                        <p className="text-sm font-medium">
                          {quote.inputPriceOfferId
                            ? `${quote.inputPriceVendorName ?? "—"} · ${quote.inputPriceSupplierReference ?? "—"}`
                            : t("quotes.inputPrice.none")}
                        </p>
                      )}
                      {fieldError("inputPriceOfferId")}
                    </FormField>
                    <p className="mt-2 text-xs text-muted-foreground">
                      {t("quotes.inputPrice.hint")}
                    </p>
                  </div>
                )}
                {editing && awaitingInputPrice && (
                  <div className="p-5">
                    <FormField label={t("quotes.field.method")} required>
                      <Select
                        required
                        value={form.method ?? undefined}
                        onValueChange={(value) =>
                          setForm({
                            ...form,
                            method: value as QuoteMethod,
                            areaSqm: null,
                            unitPricePerSqm: null,
                            materialRateCatalogId: null,
                            pricingEffectiveDate: null,
                            rateOverrideReason: null,
                            packageDescription: "",
                            projectBoqRevisionId: null,
                            items: [],
                          })
                        }
                      >
                        <SelectTrigger
                          data-testid="quote-output-method"
                          {...fieldErrorProps("method")}
                        >
                          <SelectValue placeholder={t("quotes.method.notSelected")} />
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="UnitCost">{t("quotes.method.UnitCost")}</SelectItem>
                          <SelectItem value="Boq">{t("quotes.method.Boq")}</SelectItem>
                        </SelectContent>
                      </Select>
                      {fieldError("method")}
                    </FormField>
                  </div>
                )}
                {form.method === "UnitCost" && (
                  <div className="space-y-3 p-5">
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                      <FormField label={t("quotes.field.areaSqm")} required={editing}>
                        <Input
                          {...fieldErrorProps("areaSqm")}
                          required={editing}
                          type="number"
                          value={form.areaSqm ?? ""}
                          disabled={!editing}
                          onChange={(e) =>
                            setForm({
                              ...form,
                              areaSqm: e.target.value ? Number(e.target.value) : null,
                            })
                          }
                        />
                        {fieldError("areaSqm")}
                      </FormField>
                    </div>
                    {editing ? (
                      <QuoteRateFields
                        errors={fieldErrors}
                        catalogId={form.materialRateCatalogId}
                        pricingDate={form.pricingEffectiveDate}
                        unitPrice={form.unitPricePerSqm}
                        overrideReason={form.rateOverrideReason}
                        rateSource={quote.rateSource}
                        currency={quote.currency}
                        canOverride={canOverrideRate}
                        onEffectiveRevisionChange={setEffectiveRevision}
                        onChange={(patch) =>
                          setForm((current) => (current ? { ...current, ...patch } : current))
                        }
                      />
                    ) : (
                      <RateProvenance value={quote} t={t} />
                    )}
                    <div>
                      <FormField label={t("quotes.field.packageDescription")}>
                        <Textarea
                          rows={3}
                          value={form.packageDescription ?? ""}
                          disabled={!editing}
                          onChange={(e) => setForm({ ...form, packageDescription: e.target.value })}
                        />
                      </FormField>
                    </div>
                  </div>
                )}
                {boqPricing && (
                  <>
                    <div>
                      <QuoteProjectBoqSource
                        latest={projectBoq}
                        error={projectBoqError}
                        projectId={quote.operationalProjectId}
                        currentRevisionNumber={quote.projectBoqRevisionNumber}
                        selectedRevisionId={form.projectBoqRevisionId}
                        savedRevisionId={quote.projectBoqRevisionId}
                        editing={editing}
                        onApply={applyProjectBoq}
                      />
                      <div className="px-5 pb-4 empty:hidden">
                        {fieldError("projectBoqRevisionId")}
                      </div>
                    </div>
                    {otherBoq && (
                      <div className="p-5">
                        <FormField label={t("quotes.projectBoq.manualSubtotal")} required={editing}>
                          <MoneyInput
                            value={manualSubtotal ?? 0}
                            onChange={(value) => setForm({ ...form, boqManualSubtotal: value })}
                            disabled={!editing}
                            {...fieldErrorProps(
                              "boqManualSubtotal",
                              "quote-boq-manual-subtotal-hint",
                            )}
                            data-testid="quote-boq-manual-subtotal"
                          />
                          <p
                            id="quote-boq-manual-subtotal-hint"
                            className="text-xs text-muted-foreground"
                          >
                            {t("quotes.projectBoq.manualSubtotalHint")}
                          </p>
                          {fieldError("boqManualSubtotal")}
                        </FormField>
                      </div>
                    )}
                    {!editing && quote.materialRateCatalogId ? (
                      <div className="p-5">
                        <RateProvenance value={quote} t={t} />
                      </div>
                    ) : null}
                  </>
                )}
              </div>
              {boqPricing && (
                <QuoteBoqLines
                  items={
                    pendingBoq && form.projectBoqRevisionId === pendingBoq.revisionId
                      ? null
                      : quote.items
                  }
                  currency={previewCurrency}
                />
              )}
            </div>

            {/* ---------- Summary side panel ---------- */}
            <aside className="space-y-2 rounded-lg border bg-card p-4 text-sm">
              <div className="flex items-center justify-between">
                <span className="text-muted-foreground">{t("quotes.field.subtotal")}</span>
                <span className="font-medium">
                  {formatMoney(preview?.subtotal ?? quote.subtotal, previewCurrency)}
                </span>
              </div>
              {!fileQuote && (
                <div className="flex items-center justify-between text-muted-foreground">
                  <span>{t("quotes.field.discountPercent")}</span>
                  <span>{form.discountPercent}%</span>
                </div>
              )}
              <div className="flex items-center justify-between text-muted-foreground">
                <span>{t("quotes.field.vatPercent")}</span>
                <span>{form.vatPercent}%</span>
              </div>
              <div
                className="flex items-center justify-between text-muted-foreground"
                data-testid="quote-expected-margin"
              >
                <span>{t("quotes.field.expectedMargin")}</span>
                <span>
                  {marginPercent === null ? t("quotes.margin.none") : formatMargin(marginPercent)}
                </span>
              </div>
              <div className="my-2 border-t" />
              <div className="flex items-center justify-between">
                <span className="font-semibold">{t("quotes.field.grandTotal")}</span>
                <span className="text-lg font-semibold text-primary">
                  {formatMoney(preview?.grandTotal ?? quote.grandTotal, previewCurrency)}
                </span>
              </div>
              {fieldError("total")}
              <p className="break-words text-xs italic text-muted-foreground">
                <span className="mr-1 font-medium not-italic">
                  {t("quotes.field.grandTotalInWords")}
                  {display.currency !== normalizeCurrency(activeWordsCurrency)
                    ? ` (${normalizeCurrency(activeWordsCurrency)})`
                    : ""}
                  :
                </span>
                {editing && preview
                  ? toVietnameseCurrencyWords(preview.grandTotal, previewCurrency)
                  : quote.grandTotalInWords}
              </p>
              {editing && preview && preview.grandTotal !== quote.grandTotal && (
                <p className="mt-2 rounded bg-warning-soft p-2 text-xs text-warning-strong">
                  {t("quotes.preview.unsaved")}
                </p>
              )}
            </aside>
          </div>
        </TabsContent>

        <TabsContent value="documents" className="mt-4 space-y-4">
          {quote.status === "PendingApproval" && (
            <p className="text-sm text-muted-foreground">{t("quotes.error.fileEditLocked")}</p>
          )}
          {mayChange && quote.status !== "PendingApproval" && (
            <div className="grid gap-3 rounded-lg border bg-card p-4 md:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] md:items-end">
              <div className="space-y-1.5">
                <Label htmlFor="quote-document-file">{t("quotes.document.file")}</Label>
                {fileQuote && !isTerminal && (
                  <label className="flex items-center gap-2 text-sm">
                    <input
                      type="checkbox"
                      checked={uploadAsMain}
                      disabled={uploadingDocument}
                      onChange={(event) => {
                        setUploadAsMain(event.target.checked);
                        setDocumentFiles([]);
                      }}
                    />
                    {t("quotes.documents.main")}
                  </label>
                )}
                <MultiFilePicker
                  id="quote-document-file"
                  files={documentFiles}
                  onChange={setDocumentFiles}
                  accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
                  maxSizeMb={quoteUploadLimitMb}
                  hint={t("quotes.document.fileTypes")}
                  disabled={uploadingDocument}
                  testId="quote-document-file"
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="quote-document-label">{t("quotes.document.label")}</Label>
                <Input
                  id="quote-document-label"
                  value={documentLabel}
                  onChange={(event) => setDocumentLabel(event.target.value)}
                  maxLength={300}
                  placeholder={t("quotes.document.labelPlaceholder")}
                />
              </div>
              <Button
                type="button"
                variant="outline"
                onClick={() => void handleUploadDocument()}
                disabled={
                  documentFiles.length === 0 ||
                  uploadingDocument ||
                  (uploadAsMain && documentFiles.length !== 1)
                }
              >
                {uploadingDocument ? (
                  <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                ) : (
                  <Upload className="mr-1.5 h-4 w-4" />
                )}
                {uploadingDocument ? t("quotes.document.uploading") : t("quotes.document.upload")}
              </Button>
            </div>
          )}

          {documentsLoading ? (
            <PageLoading />
          ) : documentsError ? (
            <PageError message={documentsError} onRetry={() => void loadDocuments()} />
          ) : documents?.length === 0 ? (
            <p className="rounded-lg border border-dashed p-8 text-center text-sm text-muted-foreground">
              {t("quotes.document.empty")}
            </p>
          ) : documents ? (
            <ul className="grid gap-3 lg:grid-cols-2">
              {documents.map((document) => (
                <li
                  key={document.id}
                  className="flex min-w-0 items-start gap-3 rounded-lg border bg-card p-3"
                >
                  <div className="rounded-md bg-muted p-2">
                    <FileText className="h-5 w-5 text-muted-foreground" />
                  </div>
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-medium" title={document.originalFileName}>
                      {document.label || document.originalFileName}
                    </p>
                    {document.label && (
                      <p
                        className="truncate text-xs text-muted-foreground"
                        title={document.originalFileName}
                      >
                        {document.originalFileName}
                      </p>
                    )}
                    {document.isMain && (
                      <Badge variant="outline">{t("quotes.documents.main")}</Badge>
                    )}
                    {document.addedAfterApproval && (
                      <Badge variant="outline">{t("quotes.documents.addedAfterApproval")}</Badge>
                    )}
                    <p className="text-xs text-muted-foreground">
                      {formatFileSize(document.fileSize)} · {formatDateTime(document.createdAt)}
                    </p>
                    {document.uploadedByName && (
                      <p className="truncate text-xs text-muted-foreground">
                        {t("quotes.document.uploadedBy").replace("{name}", document.uploadedByName)}
                      </p>
                    )}
                  </div>
                  <div className="flex shrink-0 flex-wrap gap-1">
                    <AdminFilePreview
                      url={document.filePath}
                      fileName={document.originalFileName}
                      contentType={document.contentType}
                      fetchFile={async () =>
                        (await adminApi.getQuoteDocumentContent(quote.id, document.id)).data
                      }
                    />
                    <OwnedFileDriveActions
                      projectId={quote.operationalProjectId}
                      entityType="QuoteDocument"
                      recordId={document.id}
                      path={document.filePath}
                      fileName={document.originalFileName}
                    />
                    {mayChange &&
                      quote.status !== "PendingApproval" &&
                      (!document.isMain || quote.status === "Draft") &&
                      (!lastSubmit ||
                        new Date(document.createdAt) > new Date(lastSubmit.createdAt)) && (
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon"
                          disabled={deletingDocumentId === document.id}
                          onClick={() => void handleDeleteDocument(document.id)}
                          title={t("common.delete")}
                          aria-label={t("common.delete")}
                        >
                          {deletingDocumentId === document.id ? (
                            <Loader2 className="h-4 w-4 animate-spin" />
                          ) : (
                            <Trash2 className="h-4 w-4" />
                          )}
                        </Button>
                      )}
                  </div>
                </li>
              ))}
            </ul>
          ) : null}
        </TabsContent>

        {/* ---------- VERSIONS ---------- */}
        <TabsContent value="versions" className="mt-4">
          {versionsLoading ? (
            <PageLoading />
          ) : versions === null ? (
            <div className="rounded-lg border p-6 text-center text-sm text-muted-foreground">
              {t("common.loading")}...
            </div>
          ) : (
            <div className="space-y-2">
              <p className="rounded-lg border border-dashed bg-muted/20 p-3 text-sm text-muted-foreground">
                {t("quotes.version.description")}
              </p>
              {versions.versions
                .slice()
                .sort((a, b) => b.version - a.version)
                .map((v) => (
                  <button
                    type="button"
                    key={v.version}
                    className={cn(
                      "w-full rounded-lg border p-3 text-left text-sm transition-colors hover:border-primary/50 hover:bg-muted/30 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2",
                      v.isCurrent ? "border-primary bg-primary/5" : "bg-card",
                    )}
                    onClick={() => setSelectedVersion(v)}
                    aria-label={`${t("quotes.version.view")} V${v.version}`}
                  >
                    <div className="flex items-center justify-between">
                      <div className="flex items-center gap-2 font-medium">
                        V{v.version}
                        {v.isCurrent && (
                          <Badge variant="outline" className="text-primary">
                            {t("quotes.version.current")}
                          </Badge>
                        )}
                      </div>
                      <div className="text-right">
                        <div className="font-medium">{formatMoney(v.grandTotal, v.currency)}</div>
                        <div className="text-xs text-muted-foreground">
                          {formatDateTime(v.capturedAt)}
                        </div>
                      </div>
                    </div>
                    <div className="mt-1 flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
                      <span>
                        {t(`quotes.method.${v.method}`)} · {t("quotes.field.subtotal")}{" "}
                        {formatMoney(v.subtotal, v.currency)} · VAT {v.vatPercent}%
                      </span>
                      <span className="font-medium text-primary">{t("quotes.version.view")}</span>
                    </div>
                  </button>
                ))}
            </div>
          )}
        </TabsContent>

        {/* ---------- WORKFLOW LOG ---------- */}
        <TabsContent value="workflow" className="mt-4">
          <div className="rounded-lg border bg-card p-4">
            <ul className="space-y-2 text-sm">
              {quote.approvalLogs.map((l) => (
                <li key={l.id} className="border-b pb-2 last:border-b-0 last:pb-0">
                  <div className="flex flex-wrap items-center justify-between gap-1">
                    <span className="font-medium">{translateAction(l.action, t)}</span>
                    <span className="text-xs text-muted-foreground">
                      {formatDateTime(l.createdAt)}
                    </span>
                  </div>
                  <div className="text-xs text-muted-foreground">
                    {l.fromStatus ? `${translateStatus(l.fromStatus, t)} → ` : ""}
                    {translateStatus(l.toStatus, t)}
                    {l.byUserName ? ` · ${l.byUserName}` : ""}
                  </div>
                  {l.evidence && (
                    <div className="text-xs text-muted-foreground">
                      V{l.evidence.quoteVersion} ·{" "}
                      {formatMoney(l.evidence.grandTotal, quote.currency)}
                    </div>
                  )}
                  {l.evidence &&
                    documents
                      ?.filter(
                        (document) =>
                          document.id === l.evidence?.mainDocumentId ||
                          l.evidence?.attachmentDocumentIds.includes(document.id),
                      )
                      .map((document) => (
                        <div key={document.id} className="flex items-center gap-2 text-xs">
                          {document.id === l.evidence?.mainDocumentId && (
                            <Badge variant="outline">{t("quotes.documents.main")}</Badge>
                          )}
                          <span>{document.originalFileName}</span>
                          <AdminFilePreview
                            url={document.filePath}
                            fileName={document.originalFileName}
                            contentType={document.contentType}
                            fetchFile={async () =>
                              (await adminApi.getQuoteDocumentContent(quote.id, document.id)).data
                            }
                          />
                        </div>
                      ))}
                  {l.note && <div className="mt-1 text-xs italic">"{l.note}"</div>}
                </li>
              ))}
              {quote.approvalLogs.length === 0 && (
                <li className="text-center text-muted-foreground">—</li>
              )}
            </ul>
          </div>
        </TabsContent>
      </Tabs>

      {editing && (
        <div className="sticky bottom-0 z-10 mt-4 space-y-2 rounded-lg border bg-card p-3">
          {saveConflict && (
            <div className="flex flex-wrap items-center gap-2">
              <p role="alert" className="text-sm text-destructive">
                {t("quotes.edit.saveConflict")}
              </p>
              <Button variant="outline" onClick={() => void load(true)}>
                {t("quotes.edit.discardAndLoad")}
              </Button>
            </div>
          )}
          {saveError && (
            <p role="alert" className="text-sm text-destructive">
              {saveError}
            </p>
          )}
          <div className="flex flex-wrap justify-end gap-2">
            <Button
              variant="outline"
              disabled={saving}
              onClick={() => {
                if (saveConflict) {
                  void load(true);
                  return;
                }
                setForm(toFormState(quote));
                setPendingBoq(null);
                setEditing(false);
                setSaveError(null);
                setFieldErrors({});
              }}
            >
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="quote-save"
              onClick={() => void handleSave()}
              disabled={saving || saveConflict}
            >
              {saving && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
              <Save className="mr-1.5 h-4 w-4" />
              {t("common.save")}
            </Button>
          </div>
        </div>
      )}

      <Dialog
        open={extendValidityOpen}
        onOpenChange={(open) => !open && !validityBusy && resetValidityDialog()}
      >
        <DialogContent className="sm:max-w-md" aria-describedby="quote-validity-date-hint">
          <DialogHeader>
            <DialogTitle>{t("quotes.action.extendValidity")}</DialogTitle>
            <DialogDescription id="quote-validity-date-hint">
              {t("quotes.validity.hint", {
                date: currentValidity ? formatDate(currentValidity) : "—",
                min: formatDate(earliestValidityDate),
              })}
            </DialogDescription>
          </DialogHeader>
          <form
            className="space-y-4"
            onSubmit={(event) => {
              event.preventDefault();
              void extendValidity();
            }}
          >
            <div className="space-y-1.5">
              <Label htmlFor="quote-validity-date">{t("quotes.validity.newDate")}</Label>
              <Input
                id="quote-validity-date"
                type="date"
                required
                min={earliestValidityDate}
                value={newValidUntil}
                disabled={validityBusy}
                aria-describedby="quote-validity-date-hint"
                aria-invalid={!!newValidUntil && newValidUntil < earliestValidityDate}
                onChange={(event) => setNewValidUntil(event.target.value)}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="quote-validity-note">{t("quotes.validity.optionalNote")}</Label>
              <Textarea
                id="quote-validity-note"
                className="text-base md:text-[13px]"
                rows={3}
                maxLength={1900}
                value={validityNote}
                disabled={validityBusy}
                onChange={(event) => setValidityNote(event.target.value)}
              />
            </div>
            {validityError && (
              <p role="alert" className="text-sm text-destructive">
                {validityError}
              </p>
            )}
            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                disabled={validityBusy}
                onClick={resetValidityDialog}
              >
                {t("common.cancel")}
              </Button>
              <Button
                type="submit"
                disabled={
                  !canExtendValidity || validityBusy || newValidUntil < earliestValidityDate
                }
              >
                {validityBusy && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
                {t("quotes.action.extendValidity")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>

      {/* ---------- Workflow note dialog ---------- */}
      <Dialog open={!!workflow && !readOnly} onOpenChange={(o) => !o && setWorkflow(null)}>
        <DialogContent
          className={
            workflow === "send" || workflow === "submit"
              ? "sm:max-w-2xl max-h-[90vh] overflow-y-auto"
              : "sm:max-w-md"
          }
        >
          <DialogHeader>
            <DialogTitle>{workflow && t(workflowLabelKey(workflow))}</DialogTitle>
            <DialogDescription>
              {workflow === "approve" || workflow === "rejectInternal"
                ? workflow === "approve" && nextApproverBlocked
                  ? t("quotes.decide.approveStepBlocked", {
                      current: currentApproval!.current + 1,
                      total: currentApproval!.total,
                      name: nextApprover!.approverName,
                    })
                  : workflow === "approve" && nextApprover
                    ? t("quotes.decide.approveStepHint", {
                        code: quote.code,
                        current: currentApproval!.current,
                        total: currentApproval!.total,
                        name: nextApprover.approverName,
                      })
                    : t(
                        fileQuote && workflow === "approve"
                          ? "quotes.decide.fileApproveHint"
                          : `quotes.decide.${workflow}Hint`,
                        { code: quote.code },
                      )
                : t(
                    workflow === "submit"
                      ? "quotes.approval.chainHint"
                      : workflow === "send"
                        ? "quotes.email.previewHint"
                        : "quotes.action.noteOptional",
                  )}
            </DialogDescription>
          </DialogHeader>
          {workflow === "submit" && (
            <div className="space-y-3">
              <ol className="space-y-3" data-testid="quote-approval-chain">
                {approvalChain.map((step, index) => {
                  const role = step.name;
                  // One person approves one step: people chosen for another step are not offered.
                  const takenElsewhere = new Set(
                    chosenApprovers.filter((id, otherIndex) => otherIndex !== index && id != null),
                  );
                  const options = step.candidates.filter(
                    (c) => !takenElsewhere.has(c.id) && reachable(c),
                  );
                  return (
                    <li
                      key={`${step.order}-${index}`}
                      className="space-y-1.5 rounded-md border p-3"
                    >
                      <p className="text-sm font-medium">
                        {t("quotes.approval.stepTitle", { n: index + 1, role })}
                      </p>
                      <div
                        data-testid={
                          index === 0
                            ? "quote-approval-approver"
                            : `quote-approval-approver-${index}`
                        }
                      >
                        <SearchableSelect
                          ariaLabel={t("quotes.approval.stepTitle", { n: index + 1, role })}
                          value={chosenApprovers[index]?.toString() ?? null}
                          onChange={(value) => {
                            setChosenApprovers((prev) =>
                              prev.map((id, other) => (other === index ? Number(value) : id)),
                            );
                            setApprovalPreview(null);
                            setApprovalError("");
                          }}
                          placeholder={t("quotes.approval.selectApprover")}
                          options={options.map((candidate) => personOption(candidate, t))}
                        />
                      </div>
                      {step.candidates.length === 0 && (
                        <p role="alert" className="text-sm text-destructive">
                          {t("quotes.approval.noCandidatesForStep", { role })}
                        </p>
                      )}
                    </li>
                  );
                })}
              </ol>
              {noEmail.length > 0 && (
                <p role="alert" className="text-sm text-destructive">
                  {t("contracts.review.noEmailHidden", {
                    names: noEmail.map((person) => person.name).join(", "),
                  })}
                </p>
              )}
              <Button
                type="button"
                variant="outline"
                disabled={!chainReady || workflowBusy}
                onClick={() => void previewApprovalEmail()}
              >
                {t("quotes.approval.preview")}
              </Button>
              {approvalError && (
                <p role="alert" className="text-sm text-destructive">
                  {approvalError}
                </p>
              )}
              {approvalPreview && (
                <div
                  className="space-y-2 rounded-md border p-3"
                  data-testid="quote-approval-preview"
                >
                  <p>
                    <strong>{t("quotes.approval.to")}:</strong> {approvalPreview.toEmail}
                  </p>
                  <p className="break-words">
                    <strong>{t("quotes.approval.cc")}:</strong>{" "}
                    {approvalPreview.ccEmails.length
                      ? approvalPreview.ccEmails.join(", ")
                      : t("quotes.approval.noCc")}
                  </p>
                  {approvalPreview.emailEnabled ? (
                    <>
                      <p>
                        <strong>{t("quotes.email.subject")}:</strong> {approvalPreview.subject}
                      </p>
                      <iframe
                        title={t("quotes.approval.preview")}
                        srcDoc={approvalPreview.body}
                        sandbox=""
                        className="h-64 w-full rounded-md border bg-card"
                      />
                      <p className="text-xs text-muted-foreground">
                        {t("quotes.approval.queuedHint")}
                      </p>
                    </>
                  ) : (
                    <p role="status">{t("approvalEmail.disabledNotice")}</p>
                  )}
                </div>
              )}
            </div>
          )}
          {workflow === "send" && sendDraft && (
            <div className="space-y-3">
              <div className="space-y-1">
                <Label htmlFor="quote-email-to">{t("quotes.email.to")}</Label>
                <Input
                  id="quote-email-to"
                  type="email"
                  maxLength={150}
                  value={sendDraft.toEmail}
                  onChange={(event) => setSendDraft({ ...sendDraft, toEmail: event.target.value })}
                />
                {(!sendDraft.toEmail.trim() || !isValidEmail(sendDraft.toEmail)) && (
                  <p className="text-xs text-destructive">
                    {t(sendDraft.toEmail.trim() ? "quotes.email.invalid" : "quotes.email.required")}
                  </p>
                )}
              </div>
              <div className="space-y-1">
                <Label htmlFor="quote-email-subject">{t("quotes.email.subject")}</Label>
                <Input
                  id="quote-email-subject"
                  maxLength={200}
                  value={sendDraft.subject}
                  disabled={!sendPreview?.canEdit}
                  onChange={(event) => setSendDraft({ ...sendDraft, subject: event.target.value })}
                />
                {!sendDraft.subject.trim() && (
                  <p className="text-xs text-destructive">{t("quotes.email.subjectRequired")}</p>
                )}
              </div>
              <div className="space-y-1">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Label htmlFor="quote-email-body">{t("quotes.email.body")}</Label>
                  <span
                    className={cn(
                      "text-xs tabular-nums",
                      sendDraft.body.length > QUOTE_EMAIL_BODY_MAX
                        ? "text-destructive"
                        : "text-muted-foreground",
                    )}
                  >
                    {formatNumber(sendDraft.body.length)} / {formatNumber(QUOTE_EMAIL_BODY_MAX)}
                  </span>
                </div>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  aria-expanded={htmlBodyOpen}
                  aria-controls="quote-email-body"
                  onClick={() => setHtmlBodyOpen((open) => !open)}
                >
                  {htmlBodyOpen ? (
                    <ChevronUp className="mr-1.5 h-4 w-4" />
                  ) : (
                    <ChevronDown className="mr-1.5 h-4 w-4" />
                  )}
                  {t(htmlBodyOpen ? "quotes.email.hideHtml" : "quotes.email.showHtml")}
                </Button>
                <Textarea
                  id="quote-email-body"
                  rows={10}
                  className={cn("font-mono text-xs", !htmlBodyOpen && "hidden")}
                  value={sendDraft.body}
                  disabled={!sendPreview?.canEdit}
                  onChange={(event) => setSendDraft({ ...sendDraft, body: event.target.value })}
                />
                {sendDraft.body.length > QUOTE_EMAIL_BODY_MAX && (
                  <p className="text-xs text-destructive">
                    {t("quotes.email.tooLong", { max: formatNumber(QUOTE_EMAIL_BODY_MAX) })}
                  </p>
                )}
                {!sendDraft.body.trim() && (
                  <p className="text-xs text-destructive">{t("quotes.email.bodyRequired")}</p>
                )}
                {sendDraft.body.trim() && !sendDraft.body.trimStart().startsWith("<") && (
                  <p className="text-xs text-destructive">{t("quotes.email.htmlRequired")}</p>
                )}
              </div>
              <div className="space-y-1">
                <span>{t("quotes.email.renderedPreview")}</span>
                <iframe
                  title={t("quotes.email.renderedPreview")}
                  srcDoc={sendDraft.body}
                  sandbox=""
                  className="h-72 w-full rounded-md border bg-card"
                />
              </div>
              <div
                className="flex flex-wrap items-center gap-x-1 gap-y-2 rounded-md border bg-muted/30 p-3 text-sm"
                data-testid="quote-email-attachment"
              >
                <span className="font-medium">{t("quotes.email.attachment")}:</span>
                {/* Same export endpoint and language the send request attaches. */}
                <Button
                  type="button"
                  variant="link"
                  className="h-auto p-0"
                  title={t("quotes.action.downloadExcel")}
                  onClick={() => void downloadSpreadsheet()}
                  disabled={exportingSpreadsheet}
                >
                  {exportingSpreadsheet ? (
                    <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                  ) : (
                    <Download className="mr-1.5 h-4 w-4" />
                  )}
                  <span className="break-all">{sendDraft.attachmentFileName}</span>
                </Button>
              </div>
            </div>
          )}
          {workflow !== "send" && (
            <Textarea
              aria-label={t("a11yUi.reason")}
              required={workflow === "rejectInternal" || workflow === "customerReject"}
              maxLength={2000}
              rows={4}
              value={workflowNote}
              onChange={(e) => setWorkflowNote(e.target.value)}
              placeholder={t(
                workflow === "rejectInternal" ? "quotes.decide.rejectReason" : "quotes.field.note",
              )}
            />
          )}
          {(workflow === "rejectInternal" || workflow === "customerReject") &&
            !workflowNote.trim() && (
              <p className="text-xs text-muted-foreground">
                {t(
                  workflow === "customerReject"
                    ? "quotes.error.unsuccessfulReasonRequired"
                    : "quotes.error.returnReasonRequired",
                )}
              </p>
            )}
          <DialogFooter className="sticky bottom-0 z-10 border-t bg-background pt-3">
            <Button variant="outline" onClick={() => setWorkflow(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void runWorkflow()}
              disabled={
                workflowBusy ||
                (workflow === "submit" && !approvalPreview) ||
                ((workflow === "rejectInternal" || workflow === "customerReject") &&
                  !workflowNote.trim()) ||
                (workflow === "approve" && nextApproverBlocked) ||
                (workflow === "send" &&
                  (!sendDraft ||
                    !isValidEmail(sendDraft.toEmail) ||
                    !sendDraft.toEmail.trim() ||
                    !sendDraft.subject.trim() ||
                    !sendDraft.body.trim() ||
                    sendDraft.body.length > QUOTE_EMAIL_BODY_MAX ||
                    !sendDraft.body.trimStart().startsWith("<")))
              }
            >
              {workflowBusy && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
              {t(
                workflow === "send" ||
                  workflow === "submit" ||
                  workflow === "approve" ||
                  workflow === "rejectInternal" ||
                  workflow === "customerReject"
                  ? workflowLabelKey(workflow)
                  : "common.save",
              )}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={selectedVersion !== null}
        onOpenChange={(open) => !open && setSelectedVersion(null)}
      >
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-4xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle className="flex flex-wrap items-center gap-2">
              {t("quotes.version.snapshot")} V{selectedVersion?.version}
              {selectedVersion?.isCurrent && (
                <Badge variant="outline" className="text-primary">
                  {t("quotes.version.current")}
                </Badge>
              )}
            </DialogTitle>
            <DialogDescription>
              {selectedVersion && (
                <>
                  {t("quotes.version.capturedAt")}: {formatDateTime(selectedVersion.capturedAt)}
                </>
              )}
            </DialogDescription>
          </DialogHeader>
          {selectedVersion && <QuoteVersionDetails version={selectedVersion} t={t} />}
          <DialogFooter>
            <Button variant="outline" onClick={() => setSelectedVersion(null)}>
              {t("common.close")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      {canLinkContract && (
        <QuoteContractLinkDialog
          mode="fromQuote"
          quote={{
            id: quote.id,
            code: quote.code,
            customerId: quote.customerId!,
            opportunityId: quote.opportunityId,
            operationalProjectId: quote.operationalProjectId,
            method: quote.method,
          }}
          open={linkContractOpen}
          onOpenChange={setLinkContractOpen}
          onLinked={(contract) => navigate(`/admin/contracts/${contract.id}`)}
        />
      )}
      <Dialog open={linkProjectOpen} onOpenChange={setLinkProjectOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("quotes.action.linkProject")}</DialogTitle>
          </DialogHeader>
          <FieldScope>
            <Label>{t("contracts.field.operationalProject")}</Label>
            <SearchableSelect
              value={projectToLink}
              onChange={setProjectToLink}
              options={projectOptions}
              disabled={projectLinkBusy}
              placeholder={t("contracts.field.operationalProject")}
            />
          </FieldScope>
          {!projectLinkBusy && !projectLinkError && projectOptions.length === 0 && (
            <p className="text-sm text-muted-foreground">{t("quotes.linkProject.empty")}</p>
          )}
          {projectLinkError && (
            <p role="alert" className="text-sm text-destructive">
              {projectLinkError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setLinkProjectOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={projectLinkBusy || !projectToLink || !canLinkProject}
              onClick={() => void linkProject()}
            >
              {t("quotes.action.linkProject")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

// -------- helpers --------

/** Map the backend PascalCase action name to the shared t() key. */
function translateAction(action: string, t: (k: string) => string): string {
  const map: Record<string, string> = {
    Create: "quotes.log.create",
    Update: "quotes.log.update",
    Submit: "quotes.action.submit",
    Approve: "quotes.action.approve",
    ApproveStep: "quotes.log.approveStep",
    WithdrawApproval: "quotes.log.withdrawApproval",
    RejectInternal: "quotes.action.rejectInternal",
    Send: "quotes.action.send",
    CustomerApprove: "quotes.action.customerApprove",
    CustomerReject: "quotes.action.markUnsuccessful",
    Reopen: "quotes.action.reopen",
    LinkProject: "quotes.action.linkProject",
    Cancel: "quotes.action.cancel",
    ExtendValidity: "quotes.log.extendValidity",
    NewVersion: "quotes.log.newVersion",
  };
  const key = map[action];
  if (!key) return action;
  const translated = t(key);
  return translated === key ? action : translated;
}

/** Backend enum → translated status label; leaves unknown values as-is. */
function translateStatus(status: string, t: (k: string) => string): string {
  const key = quoteStatusLabelKey(status);
  const translated = t(key);
  return translated === key ? status : translated;
}

const workflowLabelKey = (action: WorkflowKind) =>
  action === "customerReject" ? "quotes.action.markUnsuccessful" : `quotes.action.${action}`;

function workflowIcon(k: WorkflowKind) {
  const cls = "mr-1.5 h-4 w-4";
  switch (k) {
    case "submit":
      return <ThumbsUp className={cls} />;
    case "approve":
      return <CheckCheck className={cls} />;
    case "rejectInternal":
      return <ThumbsDown className={cls} />;
    case "send":
      return <Send className={cls} />;
    case "customerReject":
      return <XCircle className={cls} />;
    case "cancel":
      return <Ban className={cls} />;
  }
}

/** One decimal in the user's locale, so 20 shows as "20,0%" in Vietnamese. */
const formatMargin = (percent: number) =>
  `${formatNumber(percent, null, { minimumFractionDigits: 1, maximumFractionDigits: 1 })}%`;

const FORM_FIELD_LABEL = "text-xs text-muted-foreground";

const FormField = ({
  label,
  children,
  required,
}: {
  label: string;
  children: React.ReactNode;
  required?: boolean;
}) => (
  <FieldScope>
    <Label className={FORM_FIELD_LABEL}>
      {label}
      {required && <span aria-hidden> *</span>}
    </Label>
    {children}
  </FieldScope>
);

const QuoteVersionDetails = ({
  version,
  t,
}: {
  version: QuoteVersionResponse;
  t: (k: string, params?: Record<string, string | number>) => string;
}) => (
  <div className="space-y-4">
    <div className="divide-y divide-border/80 rounded-xl border border-border">
      <dl className="grid grid-cols-2 gap-x-6 gap-y-4 p-5 text-sm sm:grid-cols-4">
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.method")}</dt>
          <dd className="font-medium">{t(`quotes.method.${version.method}`)}</dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.subtotal")}</dt>
          <dd className="font-medium">{formatMoney(version.subtotal, version.currency)}</dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.discountPercent")}</dt>
          <dd className="font-medium">{version.discountPercent}%</dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.vatPercent")}</dt>
          <dd className="font-medium">{version.vatPercent}%</dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.type")}</dt>
          <dd className="font-medium">
            {version.type ? t(`contracts.type.${version.type}`) : t("quotes.type.notSet")}
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.expectedCost")}</dt>
          <dd className="font-medium">
            {version.expectedCost == null
              ? "—"
              : formatMoney(version.expectedCost, version.currency)}
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted-foreground">{t("quotes.field.expectedMargin")}</dt>
          <dd className="font-medium">
            {version.expectedMarginPercent == null
              ? t("quotes.margin.none")
              : formatMargin(version.expectedMarginPercent)}
          </dd>
        </div>
      </dl>

      {version.method === "UnitCost" && (
        <div className="grid gap-x-6 gap-y-4 p-5 text-sm sm:grid-cols-2">
          <div>
            <div className="text-xs text-muted-foreground">{t("quotes.field.areaSqm")}</div>
            <div className="font-medium">
              {version.areaSqm ? groupNumber(version.areaSqm) : "—"}
            </div>
          </div>
          <div>
            <div className="text-xs text-muted-foreground">{t("quotes.field.unitPricePerSqm")}</div>
            <div className="font-medium">
              {version.unitPricePerSqm != null
                ? formatMoney(version.unitPricePerSqm, version.currency)
                : "—"}
            </div>
          </div>
          <div className="sm:col-span-2">
            <div className="text-xs text-muted-foreground">
              {t("quotes.field.packageDescription")}
            </div>
            <div className="mt-1 whitespace-pre-wrap">{version.packageDescription || "—"}</div>
          </div>
          <div className="sm:col-span-2">
            <RateProvenance value={version} t={t} />
          </div>
        </div>
      )}

      <div className="flex items-center justify-between gap-3 p-5">
        <span className="font-semibold">{t("quotes.field.grandTotal")}</span>
        <span className="text-xl font-semibold text-primary">
          {formatMoney(version.grandTotal, version.currency)}
        </span>
      </div>
    </div>

    {version.method !== "UnitCost" && (
      <QuoteBoqLines items={version.items} currency={version.currency} />
    )}
  </div>
);

type RateProvenanceValue = Pick<
  QuoteResponse | QuoteVersionResponse,
  | "materialRateCatalogCode"
  | "materialRateCatalogName"
  | "materialRateRevisionVersion"
  | "pricingEffectiveDate"
  | "catalogUnitPricePerSqm"
  | "unitPricePerSqm"
  | "rateSource"
  | "rateOverrideReason"
  | "currency"
>;

const RateProvenance = ({
  value,
  t,
}: {
  value: RateProvenanceValue;
  t: (key: string) => string;
}) => (
  <dl className="grid gap-x-6 gap-y-4 text-sm sm:grid-cols-2 lg:grid-cols-3">
    <div>
      <dt className="text-xs text-muted-foreground">{t("quotes.field.materialRateCatalog")}</dt>
      <dd className="font-medium">
        {value.materialRateCatalogCode
          ? `${value.materialRateCatalogCode} · ${value.materialRateCatalogName ?? ""}`
          : "—"}
      </dd>
    </div>
    <div>
      <dt className="text-xs text-muted-foreground">{t("quotes.field.materialRateRevision")}</dt>
      <dd className="font-medium">
        {value.materialRateRevisionVersion != null ? `V${value.materialRateRevisionVersion}` : "—"}
      </dd>
    </div>
    <div>
      <dt className="text-xs text-muted-foreground">{t("quotes.field.pricingEffectiveDate")}</dt>
      <dd className="font-medium">{value.pricingEffectiveDate ?? "—"}</dd>
    </div>
    <div>
      <dt className="text-xs text-muted-foreground">{t("quotes.field.catalogRate")}</dt>
      <dd className="font-medium">
        {value.catalogUnitPricePerSqm != null
          ? `${formatMoney(value.catalogUnitPricePerSqm, value.currency)}/m²`
          : "—"}
      </dd>
    </div>
    <div>
      <dt className="text-xs text-muted-foreground">{t("quotes.field.appliedRate")}</dt>
      <dd className="font-medium">
        {value.unitPricePerSqm != null
          ? `${formatMoney(value.unitPricePerSqm, value.currency)}/m²`
          : "—"}
      </dd>
    </div>
    <div>
      <dt className="text-xs text-muted-foreground">{t("quotes.field.rateSource")}</dt>
      <dd className="font-medium">{t(`quotes.rateSource.${value.rateSource}`)}</dd>
    </div>
    {value.rateOverrideReason && (
      <div className="sm:col-span-2 lg:col-span-3">
        <dt className="text-xs text-muted-foreground">{t("quotes.field.rateOverrideReason")}</dt>
        <dd>{value.rateOverrideReason}</dd>
      </div>
    )}
  </dl>
);

export default AdminQuoteDetail;
