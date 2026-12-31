import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useEffect, useState, type ReactNode } from "react";
import { personOption } from "@/lib/people";
import { FinanceTabs } from "@/components/admin/finance/FinanceTabs";
import { ListPanelFrame, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import {
  DatePair,
  RecordName,
  RegisterPanel,
  RegisterTable,
} from "@/components/admin/RegisterTable";
import { PersonChip } from "@/components/admin/PersonChip";
import { SearchableSelect, type SearchableSelectOption } from "@/components/ui/searchable-select";
import { Link, useSearchParams } from "react-router-dom";
import {
  Banknote,
  CalendarClock,
  Check,
  CircleDollarSign,
  FileClock,
  Pencil,
  Plus,
  RefreshCw,
  RotateCcw,
  Search,
  Send,
  ShieldCheck,
  X,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import {
  InlineWarning,
  ListSkeleton,
  PageEmpty,
  PageError,
  PageLoading,
} from "@/components/PageState";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { BudgetPosition } from "./BudgetPosition";
import { PaymentBatchPanel } from "@/pages/admin/finance/PaymentBatchPanel";
import {
  adminApi,
  type AccountingCorrectionResponse,
  type AccountingPeriodResponse,
  type ContractResponse,
  type OperationalProjectListItemResponse,
  type PaymentAttachmentRequest,
  type PaymentRequestResponse,
  type PaymentReferencesResponse,
  type UserDirectoryItemResponse,
} from "@/services/adminApi";
import { useAppSelector } from "@/store";
import {
  dateTimeLocalToIso,
  formatDate as formatCalendarDate,
  formatDateTime,
  formatMoney,
  normalizeCurrency,
  todayIsoDate,
  toDateTimeLocalValue,
  formatNumber,
  useDisplaySettings,
} from "@/lib/displaySettings";
import { MoneyInput } from "@/components/ui/money-input";
import { getActiveCurrency, groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

type Translate = (key: string, params?: Record<string, string | number>) => string;
type CreateDialog = "payment" | "period" | "correction" | null;
type ActionKind =
  | "paymentSubmitNoQs"
  | "paymentValidateNoQs"
  | "paymentValidateFine"
  | "paymentRevise"
  | "paymentReject"
  | "paymentPay"
  | "paymentReverse"
  | "paymentCancel"
  | "periodClose"
  | "correctionApprove"
  | "correctionReject"
  | "correctionReverse";
type ActionTarget = {
  fine?: { due: number; refund: number; currency: string };
  kind: ActionKind;
  id: number;
  rowVersion: string;
  currency?: string;
  onSuccess?: () => Promise<void>;
};

/** The server refuses to record a run line as paid before the run's pay day. */
const waitsForPayDay = (row: PaymentRequestResponse) =>
  row.status === "Approved" && Boolean(row.batchPayDate) && row.batchPayDate! > todayIsoDate();

type UserOption = Pick<UserDirectoryItemResponse, "id" | "fullName" | "email">;

const currentLocalDateTime = () => toDateTimeLocalValue(new Date());

const toLocalDateTime = (value: string) => toDateTimeLocalValue(value);

const currentPeriod = () => {
  const [year, month] = todayIsoDate().split("-").map(Number);
  return { year, month };
};

const emptyAttachment = (): PaymentAttachmentRequest => ({ fileName: "", filePath: "" });
const emptyPayment = () => ({
  contractId: 0,
  vendorId: 0,
  contractPaymentMilestoneId: 0,
  constructionQsBatchId: 0,
  supplierInvoiceNumber: "",
  invoiceDate: todayIsoDate(),
  invoiceAmount: 0,
  currency: getActiveCurrency(),
  receivedAt: currentLocalDateTime(),
  assignedAccountantUserId: 0,
  attachments: [emptyAttachment()],
});
const emptyCorrection = () => ({
  operationalProjectId: 0,
  accountingPeriodId: 0,
  sourceEntityType: "PaymentRequest",
  sourceEntityId: 0,
  reasonCode: "",
  originalValue: 0,
  correctedValue: 0,
  currency: getActiveCurrency(),
  note: "",
  responsibleAccountantUserId: 0,
});

const statusClass: Record<string, string> = {
  Draft: STATUS_TONE_CLASSES.neutral,
  UnderValidation: STATUS_TONE_CLASSES.info,
  ReadyForApproval: STATUS_TONE_CLASSES.warning,
  Approved: STATUS_TONE_CLASSES.success,
  Paid: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  Cancelled: STATUS_TONE_CLASSES.muted,
  Open: STATUS_TONE_CLASSES.info,
  Closing: STATUS_TONE_CLASSES.warning,
  Closed: STATUS_TONE_CLASSES.neutral,
  Submitted: STATUS_TONE_CLASSES.info,
  Reversed: STATUS_TONE_CLASSES.danger,
};

const PAYMENT_STATUSES = [
  "Draft",
  "UnderValidation",
  "ReadyForApproval",
  "Approved",
  "Paid",
  "Reversed",
  "Rejected",
  "Cancelled",
] as const;

const SOURCE_TYPES = ["PaymentRequest", "ContractPaymentMilestone", "Contract"];
type CorrectionSource = Pick<AccountingCorrectionResponse, "sourceEntityType" | "sourceEntityId">;

const hostRelativePath = (value: string) =>
  value.startsWith("/") &&
  !value.startsWith("//") &&
  !value.includes("\\") &&
  !value.includes("..") &&
  !value.includes("://");

const FinanceControlPage = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);

  const canViewPayments = has(ADMIN_PERMS.financePayments);
  const canManagePayments = has(ADMIN_PERMS.financePaymentsManage);
  const canApprovePayments = has(ADMIN_PERMS.financePaymentsApprove);
  const canPayPayments = has(ADMIN_PERMS.financePaymentsPay);
  const canViewPeriods = has(ADMIN_PERMS.financePeriods);
  const canClosePeriods = has(ADMIN_PERMS.financePeriodsClose);
  const canViewCorrections = has(ADMIN_PERMS.financeCorrections);
  const canManageCorrections = has(ADMIN_PERMS.financeCorrectionsManage);
  const canApproveCorrections = has(ADMIN_PERMS.financeCorrectionsApprove);
  const canReverseCorrections = has(ADMIN_PERMS.financeCorrectionsReverse);

  const [payments, setPayments] = useState<PaymentRequestResponse[]>([]);
  const [periods, setPeriods] = useState<AccountingPeriodResponse[]>([]);
  const [corrections, setCorrections] = useState<AccountingCorrectionResponse[]>([]);
  const [contracts, setContracts] = useState<ContractResponse[]>([]);
  const [paymentReferences, setPaymentReferences] = useState<PaymentReferencesResponse | null>(
    null,
  );
  const [paymentReferencesError, setPaymentReferencesError] = useState("");
  const [paymentReferencesRetry, setPaymentReferencesRetry] = useState(0);
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [accountants, setAccountants] = useState<PaymentReferencesResponse["accountants"]>([]);
  const [lookupAvailable, setLookupAvailable] = useState({
    contracts: true,
    projects: true,
    users: true,
  });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [dialog, setDialog] = useState<CreateDialog>(null);
  const [action, setAction] = useState<ActionTarget | null>(null);
  const isNoQsAction =
    action?.kind === "paymentSubmitNoQs" || action?.kind === "paymentValidateNoQs";
  const [reason, setReason] = useState("");
  const [actionDate, setActionDate] = useState("");
  const [actionRate, setActionRate] = useState(0);
  const [reduceFine, setReduceFine] = useState(false);
  const [fineLimit, setFineLimit] = useState(0);
  const [fineReason, setFineReason] = useState("");
  const { usdVndRate } = useDisplaySettings();
  const [formError, setFormError] = useState<string | null>(null);
  // A server error in the same dialog must not mark a valid reason as invalid.
  const reasonInvalid = Boolean(formError) && reason.trim().length < 3;
  const [paymentForm, setPaymentForm] = useState(emptyPayment);
  const [editingPayment, setEditingPayment] = useState<PaymentRequestResponse | null>(null);
  const [periodForm, setPeriodForm] = useState(currentPeriod);
  const [correctionForm, setCorrectionForm] = useState(emptyCorrection);

  // The tab lives in the URL so a payment, a notification or the approval inbox can open the run.
  const [searchParams, setSearchParams] = useSearchParams();
  const tabs = [
    ...(canViewPayments ? ["payments", "batches"] : []),
    ...(canViewPeriods ? ["periods"] : []),
    ...(canViewCorrections ? ["corrections"] : []),
  ];
  const requestedTab = searchParams.get("tab") ?? "";
  const activeTab = tabs.includes(requestedTab) ? requestedTab : tabs[0];

  const loadFinance = useCallback(
    async (quiet = false) => {
      if (!quiet) setLoading(true);
      setError(null);
      try {
        const [paymentResult, periodResult, correctionResult] = await Promise.all([
          canViewPayments
            ? adminApi.listPaymentRequests()
            : Promise.resolve({ data: [] as PaymentRequestResponse[] }),
          canViewPeriods
            ? adminApi.listAccountingPeriods()
            : Promise.resolve({ data: [] as AccountingPeriodResponse[] }),
          canViewCorrections
            ? adminApi.listAccountingCorrections()
            : Promise.resolve({ data: [] as AccountingCorrectionResponse[] }),
        ]);
        setPayments(paymentResult.data);
        setPeriods(periodResult.data);
        setCorrections(correctionResult.data);
      } catch (reasonValue) {
        setError(uiError(reasonValue));
      } finally {
        setLoading(false);
      }
    },
    [canViewCorrections, canViewPayments, canViewPeriods, uiError],
  );

  useEffect(() => {
    void loadFinance();
  }, [loadFinance]);

  useEffect(() => {
    let cancelled = false;
    Promise.all([
      collectLookupPages((page) => adminApi.listContracts({ pageSize: 200, page }))
        .then((response) => response.data.items)
        .catch(() => null),
      collectLookupPages((page) => adminApi.listOperationalProjects({ pageSize: 200, page }))
        .then((response) => response.data.items)
        .catch(() => null),
      adminApi
        .getPaymentReferences()
        .then((response) => response.data.accountants)
        .catch(() => null),
    ]).then(([contractRows, projectRows, userRows]) => {
      if (cancelled) return;
      setLookupAvailable({
        contracts: contractRows != null,
        projects: projectRows != null,
        users: userRows != null,
      });
      setContracts(
        (contractRows ?? []).filter(
          (contract) =>
            contract.direction === "Downstream" &&
            !["Draft", "Cancelled"].includes(contract.status),
        ),
      );
      setProjects(projectRows ?? []);
      setAccountants(userRows ?? []);
    });
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    if (dialog !== "payment" || !canManagePayments) return;
    let cancelled = false;
    setPaymentReferences(null);
    setPaymentReferencesError("");
    adminApi
      .getPaymentReferences()
      .then((response) => {
        if (!cancelled) setPaymentReferences(response.data);
      })
      .catch((reasonValue) => {
        if (!cancelled) setPaymentReferencesError(uiError(reasonValue));
      });
    return () => {
      cancelled = true;
    };
  }, [dialog, canManagePayments, paymentReferencesRetry, uiError]);

  // The voucher tab hands over the contract the person chose there (007 FR-071).
  const requestedContract = Number(searchParams.get("newRequestFor")) || 0;
  useEffect(() => {
    if (!requestedContract || !canManagePayments) return;
    setFormError(null);
    setEditingPayment(null);
    setPaymentForm({ ...emptyPayment(), contractId: requestedContract });
    setDialog("payment");
    setSearchParams({ tab: "payments" }, { replace: true });
  }, [requestedContract, canManagePayments, setSearchParams]);

  useEffect(() => {
    const chosen = paymentReferences?.contracts.find((x) => x.id === paymentForm.contractId);
    if (chosen?.vendorId && !paymentForm.vendorId)
      setPaymentForm((current) => ({ ...current, vendorId: chosen.vendorId ?? 0 }));
  }, [paymentReferences, paymentForm.contractId, paymentForm.vendorId]);

  const status = (value: string) => (
    <Badge variant="outline" className={statusClass[value] ?? ""}>
      {t(`finance.status.${value}`)}
    </Badge>
  );
  const formatDate = (value?: string | null) =>
    value
      ? formatDateTime(value, lang, {
          day: "2-digit",
          month: "2-digit",
          year: "numeric",
          hour: "2-digit",
          minute: "2-digit",
        })
      : "-";
  const formatDay = (value?: string | null) => (value ? formatCalendarDate(value, lang) : "-");
  // Names the record a correction points at; the id stays only when that record is not loaded.
  const sourceLabel = ({ sourceEntityType: type, sourceEntityId: id }: CorrectionSource) => {
    const code =
      type === "PaymentRequest"
        ? payments.find((payment) => payment.id === id)?.code
        : type === "Contract"
          ? contracts.find((contract) => contract.id === id)?.contractNumber
          : contracts
              .flatMap((contract) =>
                contract.paymentMilestones.map((milestone) => ({
                  id: milestone.id,
                  label: `${contract.contractNumber} · ${milestone.name}`,
                })),
              )
              .find((milestone) => milestone.id === id)?.label;
    return `${SOURCE_TYPES.includes(type) ? t(`finance.source.${type}`) : type} ${code ?? `#${id}`}`;
  };

  const runMutation = async (
    operation: () => Promise<unknown>,
    successKey: string,
    closeDialog = true,
  ) => {
    setBusy(true);
    setFormError(null);
    try {
      await operation();
      if (closeDialog) setDialog(null);
      setAction(null);
      setReason("");
      toast({ title: t(successKey) });
      await loadFinance();
    } catch (reasonValue) {
      const message = uiError(reasonValue);
      setFormError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const openCreate = (kind: Exclude<CreateDialog, null>) => {
    setFormError(null);
    if (kind === "payment") {
      setEditingPayment(null);
      setPaymentForm(emptyPayment());
    }
    if (kind === "period") setPeriodForm(currentPeriod());
    if (kind === "correction") setCorrectionForm(emptyCorrection());
    setDialog(kind);
  };

  const openEditPayment = (row: PaymentRequestResponse) => {
    setFormError(null);
    setEditingPayment(row);
    setPaymentForm({
      contractId: row.contractId,
      vendorId: row.vendorId,
      contractPaymentMilestoneId: row.contractPaymentMilestoneId ?? 0,
      constructionQsBatchId: row.constructionQsBatchId ?? 0,
      supplierInvoiceNumber: row.supplierInvoiceNumber,
      invoiceDate: row.invoiceDate.slice(0, 10),
      invoiceAmount: row.invoiceAmount,
      // Edits stay in the record's own currency; the API keeps it on save.
      currency: normalizeCurrency(row.currency),
      receivedAt: toLocalDateTime(row.receivedAt),
      assignedAccountantUserId: row.assignedAccountantUserId,
      attachments: row.attachments.map((item) => ({
        fileName: item.fileName,
        filePath: item.filePath,
      })),
    });
    setDialog("payment");
  };

  const savePayment = () => {
    const attachments = paymentForm.attachments.filter(
      (item) => item.fileName.trim() || item.filePath.trim(),
    );
    const valid =
      paymentForm.contractId > 0 &&
      paymentForm.vendorId > 0 &&
      paymentForm.supplierInvoiceNumber.trim().length > 0 &&
      paymentForm.invoiceDate &&
      paymentForm.invoiceAmount > 0 &&
      /^[A-Z]{3}$/.test(paymentForm.currency) &&
      paymentForm.receivedAt &&
      paymentForm.assignedAccountantUserId > 0 &&
      attachments.every(
        (item) => item.fileName.trim().length > 0 && hostRelativePath(item.filePath.trim()),
      );
    const receivedAt = dateTimeLocalToIso(paymentForm.receivedAt);
    if (!valid || !receivedAt) {
      setFormError(t("finance.validation.payment"));
      return;
    }
    const payload = {
      ...paymentForm,
      supplierInvoiceNumber: paymentForm.supplierInvoiceNumber.trim(),
      receivedAt,
      contractPaymentMilestoneId: paymentForm.contractPaymentMilestoneId || null,
      constructionQsBatchId: paymentForm.constructionQsBatchId || null,
      attachments: attachments.map((item) => ({
        fileName: item.fileName.trim(),
        filePath: item.filePath.trim(),
      })),
    };
    void runMutation(
      () =>
        editingPayment
          ? adminApi.updatePaymentRequest(editingPayment.id, {
              ...payload,
              rowVersion: editingPayment.rowVersion,
            })
          : adminApi.createPaymentRequest(payload),
      editingPayment ? "finance.success.paymentUpdated" : "finance.success.paymentCreated",
    );
  };

  const createPeriod = () => {
    if (
      periodForm.year < 2000 ||
      periodForm.year > 9999 ||
      periodForm.month < 1 ||
      periodForm.month > 12
    ) {
      setFormError(t("finance.validation.period"));
      return;
    }
    void runMutation(
      () => adminApi.createAccountingPeriod(periodForm.year, periodForm.month),
      "finance.success.periodCreated",
    );
  };

  const createCorrection = () => {
    const valid =
      correctionForm.operationalProjectId > 0 &&
      correctionForm.accountingPeriodId > 0 &&
      /^[A-Za-z][A-Za-z0-9]*$/.test(correctionForm.sourceEntityType) &&
      correctionForm.sourceEntityId > 0 &&
      /^[A-Z][A-Z0-9_]*$/.test(correctionForm.reasonCode) &&
      correctionForm.originalValue !== correctionForm.correctedValue &&
      /^[A-Z]{3}$/.test(correctionForm.currency) &&
      correctionForm.responsibleAccountantUserId > 0;
    if (!valid) {
      setFormError(t("finance.validation.correction"));
      return;
    }
    void runMutation(
      () =>
        adminApi.createAccountingCorrection({
          ...correctionForm,
          reasonCode: correctionForm.reasonCode.trim(),
          note: correctionForm.note.trim() || null,
        }),
      "finance.success.correctionCreated",
    );
  };

  const openAction = (target: ActionTarget) => {
    setFormError(null);
    setReason("");
    setActionDate(todayIsoDate());
    setActionRate(usdVndRate);
    setReduceFine(false);
    setFineLimit(0);
    setFineReason("");
    setAction(target);
  };
  const executeAction = () => {
    if (!action) return;
    const reasonValue = reason.trim() || undefined;
    const reasonRequired =
      isNoQsAction ||
      [
        "paymentReject",
        "paymentCancel",
        "paymentRevise",
        "paymentReverse",
        "periodClose",
        "correctionReject",
        "correctionReverse",
      ].includes(action.kind);
    if (reasonRequired && (reasonValue?.length ?? 0) < 3) {
      setFormError(t("finance.validation.reason"));
      return;
    }
    if (action.fine && reduceFine && fineReason.trim().length < 3) {
      setFormError(t("finance.validation.reason"));
      return;
    }
    const validate = () =>
      adminApi.validatePaymentRequest(
        action.id,
        action.rowVersion,
        reasonValue,
        action.fine && reduceFine
          ? { fineDeductionLimit: fineLimit, fineReductionReason: fineReason.trim() }
          : undefined,
      );
    const operations: Record<ActionKind, () => Promise<unknown>> = {
      paymentSubmitNoQs: () =>
        adminApi.submitPaymentRequest(action.id, action.rowVersion, reasonValue),
      paymentValidateNoQs: validate,
      paymentValidateFine: validate,
      paymentRevise: () =>
        adminApi.revisePaymentRequest(action.id, action.rowVersion, reasonValue ?? ""),
      paymentReject: () =>
        adminApi.decidePaymentRequest(action.id, false, action.rowVersion, reasonValue),
      paymentPay: () =>
        adminApi.payPaymentRequest(
          action.id,
          action.rowVersion,
          reasonValue,
          action.currency && action.currency !== "VND" ? actionRate : null,
        ),
      paymentReverse: () =>
        adminApi.reversePaymentRequest(action.id, action.rowVersion, reasonValue ?? "", actionDate),
      paymentCancel: () => adminApi.cancelPaymentRequest(action.id, action.rowVersion, reasonValue),
      periodClose: () => adminApi.closeAccountingPeriod(action.id, action.rowVersion, reasonValue),
      correctionApprove: () =>
        adminApi.decideAccountingCorrection(action.id, true, action.rowVersion, reasonValue),
      correctionReject: () =>
        adminApi.decideAccountingCorrection(action.id, false, action.rowVersion, reasonValue),
      correctionReverse: () =>
        adminApi.reverseAccountingCorrection(action.id, action.rowVersion, reasonValue ?? ""),
    };
    void runMutation(
      async () => {
        await operations[action.kind]();
        await action.onSuccess?.();
      },
      `finance.success.${action.kind}`,
      false,
    );
  };

  if (loading)
    return (
      <AdminLayout>
        <ListSkeleton rows={6} />
      </AdminLayout>
    );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("financeNav.tab.control")}
          description={t("finance.subtitle")}
          actions={
            <Button
              variant="outline"
              size="icon"
              title={t("finance.refresh")}
              aria-label={t("finance.refresh")}
              onClick={() => void loadFinance()}
              disabled={busy}
            >
              <RefreshCw className={busy ? "h-4 w-4 animate-spin" : "h-4 w-4"} />
            </Button>
          }
        />
        <FinanceTabs section="cash" />

        {error ? (
          <PageError message={error} onRetry={() => void loadFinance()} />
        ) : (
          <div className="space-y-5">
            <Tabs
              value={activeTab}
              onValueChange={(tab) => setSearchParams({ tab }, { replace: true })}
              className="space-y-4"
            >
              <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
                {canViewPayments && (
                  <TabsTrigger value="payments">
                    <CircleDollarSign className="mr-2 h-4 w-4" />
                    {t("finance.tabs.payments")} ({groupNumber(payments.length)})
                  </TabsTrigger>
                )}
                {canViewPayments && (
                  <TabsTrigger value="batches">
                    <Banknote className="mr-2 h-4 w-4" />
                    {t("finance.tabs.batches")}
                  </TabsTrigger>
                )}
                {canViewPeriods && (
                  <TabsTrigger value="periods">
                    <CalendarClock className="mr-2 h-4 w-4" />
                    {t("finance.tabs.periods")} ({groupNumber(periods.length)})
                  </TabsTrigger>
                )}
                {canViewCorrections && (
                  <TabsTrigger value="corrections">
                    <FileClock className="mr-2 h-4 w-4" />
                    {t("finance.tabs.corrections")} ({groupNumber(corrections.length)})
                  </TabsTrigger>
                )}
              </ScrollableTabsList>
              {canViewPayments && (
                <TabsContent value="payments">
                  <PaymentsPanel
                    rows={payments}
                    canManage={canManagePayments}
                    canApprove={canApprovePayments}
                    canPay={canPayPayments}
                    canReverse={canReverseCorrections}
                    initialQuery={searchParams.get("request") ?? ""}
                    initialStatus={searchParams.get("status")}
                    currentUserId={currentUserId}
                    busy={busy}
                    status={status}
                    formatDate={formatDate}
                    formatDay={formatDay}
                    t={t}
                    onCreate={() => openCreate("payment")}
                    onEdit={openEditPayment}
                    onSubmit={(row) => {
                      if (row.requiresQs && !row.constructionQsBatchId) {
                        openAction({
                          kind: "paymentSubmitNoQs",
                          id: row.id,
                          rowVersion: row.rowVersion,
                        });
                        return;
                      }
                      void runMutation(
                        () => adminApi.submitPaymentRequest(row.id, row.rowVersion),
                        "finance.success.paymentSubmitted",
                        false,
                      );
                    }}
                    onValidate={(row) => {
                      const fine =
                        row.eligibleFineAmount || row.eligibleRefundAmount
                          ? {
                              due: row.eligibleFineAmount,
                              refund: row.eligibleRefundAmount,
                              currency: row.currency,
                            }
                          : undefined;
                      const noQs = row.requiresQs && !row.constructionQsBatchId && !row.noQsReason;
                      if (noQs || fine) {
                        openAction({
                          kind: noQs ? "paymentValidateNoQs" : "paymentValidateFine",
                          id: row.id,
                          rowVersion: row.rowVersion,
                          fine,
                        });
                        return;
                      }
                      void runMutation(
                        () => adminApi.validatePaymentRequest(row.id, row.rowVersion),
                        "finance.success.paymentValidated",
                        false,
                      );
                    }}
                    onAction={openAction}
                  />
                </TabsContent>
              )}
              {canViewPayments && (
                <TabsContent value="batches">
                  <PaymentBatchPanel
                    onChanged={() => void loadFinance(true)}
                    onPay={(item, refresh) =>
                      openAction({
                        kind: "paymentPay",
                        id: item.paymentRequestId,
                        rowVersion: item.paymentRowVersion,
                        currency: item.currency,
                        onSuccess: refresh,
                      })
                    }
                  />
                </TabsContent>
              )}
              {canViewPeriods && (
                <TabsContent value="periods">
                  <PeriodsPanel
                    rows={periods}
                    canClose={canClosePeriods}
                    busy={busy}
                    status={status}
                    formatDate={formatDate}
                    formatDay={formatDay}
                    t={t}
                    onCreate={() => openCreate("period")}
                    onStart={(row) =>
                      void runMutation(
                        () => adminApi.startClosingAccountingPeriod(row.id, row.rowVersion),
                        "finance.success.periodClosing",
                        false,
                      )
                    }
                    onClose={(row) =>
                      openAction({ kind: "periodClose", id: row.id, rowVersion: row.rowVersion })
                    }
                  />
                </TabsContent>
              )}
              {canViewCorrections && (
                <TabsContent value="corrections">
                  <CorrectionsPanel
                    rows={corrections}
                    canManage={canManageCorrections}
                    canApprove={canApproveCorrections}
                    canReverse={canReverseCorrections}
                    currentUserId={currentUserId}
                    busy={busy}
                    status={status}
                    formatDate={formatDate}
                    sourceLabel={sourceLabel}
                    t={t}
                    onCreate={() => openCreate("correction")}
                    onSubmit={(row) =>
                      void runMutation(
                        () => adminApi.submitAccountingCorrection(row.id, row.rowVersion),
                        "finance.success.correctionSubmitted",
                        false,
                      )
                    }
                    onAction={openAction}
                  />
                </TabsContent>
              )}
            </Tabs>
          </div>
        )}
      </div>

      <Dialog
        open={dialog != null}
        onOpenChange={(open) => {
          if (!open && !busy) setDialog(null);
        }}
      >
        <DialogContent className="max-h-[92vh] w-[95vw] max-w-3xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {dialog === "payment" && editingPayment
                ? t("finance.dialog.payment.editTitle")
                : dialog
                  ? t(`finance.dialog.${dialog}.title`)
                  : ""}
            </DialogTitle>
            <DialogDescription>
              {dialog === "payment"
                ? t("finance.dialog.payment.payableDescription")
                : dialog
                  ? t(`finance.dialog.${dialog}.description`)
                  : ""}
            </DialogDescription>
          </DialogHeader>
          {dialog === "payment" &&
            (paymentReferencesError ? (
              <PageError
                message={paymentReferencesError}
                onRetry={() => setPaymentReferencesRetry((value) => value + 1)}
              />
            ) : !paymentReferences ? (
              <PageLoading />
            ) : !paymentReferences.contracts.length || !paymentReferences.accountants.length ? (
              <PageEmpty message={t("finance.payments.referencesEmpty")} />
            ) : (
              <PaymentForm
                form={paymentForm}
                setForm={setPaymentForm}
                contracts={paymentReferences.contracts}
                vendors={paymentReferences.vendors}
                accountants={paymentReferences.accountants}
                qsBatches={paymentReferences.qsBatches}
                unavailableQsCode={editingPayment?.constructionQsCode}
                t={t}
              />
            ))}
          {dialog === "payment" && paymentForm.contractId > 0 && (
            <BudgetPosition contractId={paymentForm.contractId} />
          )}
          {dialog === "period" && <PeriodForm form={periodForm} setForm={setPeriodForm} t={t} />}
          {dialog === "correction" && (
            <CorrectionForm
              form={correctionForm}
              setForm={setCorrectionForm}
              periods={periods}
              projects={projects}
              contracts={contracts}
              payments={payments}
              accountants={accountants}
              lookupAvailable={lookupAvailable}
              t={t}
            />
          )}
          {formError && (
            <p className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialog(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={
                dialog === "payment"
                  ? savePayment
                  : dialog === "period"
                    ? createPeriod
                    : createCorrection
              }
              disabled={
                busy ||
                (dialog === "payment" &&
                  (!paymentReferences?.contracts.length || !paymentReferences.accountants.length))
              }
            >
              {busy
                ? t("common.saving")
                : dialog === "payment" && editingPayment
                  ? t("finance.action.save")
                  : t("finance.action.create")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={action != null}
        onOpenChange={(open) => {
          if (!open && !busy) setAction(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {action ? t(`finance.actionDialog.${action.kind}.title`) : ""}
            </DialogTitle>
            <DialogDescription>
              {t(
                isNoQsAction
                  ? `finance.actionDialog.${action.kind}.description`
                  : "finance.actionDialog.description",
              )}
            </DialogDescription>
          </DialogHeader>
          {action?.kind === "paymentPay" && action.currency && action.currency !== "VND" ? (
            <div className="space-y-2">
              <Label htmlFor="finance-action-rate">{t("cashFlow.field.rate")}</Label>
              <MoneyInput
                id="finance-action-rate"
                decimalScale={6}
                value={actionRate}
                onChange={setActionRate}
              />
            </div>
          ) : null}
          {action?.fine ? (
            <div className="space-y-2 rounded-md border border-border p-3">
              {action.fine.refund > 0 && (
                <p className="text-sm font-medium">
                  {t("finance.fine.refund")}:{" "}
                  {formatMoney(action.fine.refund, action.fine.currency)}
                </p>
              )}
              {action.fine.due > 0 && (
                <>
                  <p className="text-sm font-medium">
                    {t("finance.fine.due")}: {formatMoney(action.fine.due, action.fine.currency)}
                  </p>
                  <label className="flex items-center gap-2 text-sm">
                    <input
                      type="checkbox"
                      checked={reduceFine}
                      onChange={(event) => {
                        setReduceFine(event.target.checked);
                        if (event.target.checked) setFineLimit(action.fine!.due);
                      }}
                    />
                    {t("finance.fine.reduce")}
                  </label>
                </>
              )}
              {reduceFine && (
                <>
                  <Label htmlFor="finance-fine-limit">
                    {t("hse.fine.moneyLabel", {
                      label: t("finance.fine.limit"),
                      currency: action.fine.currency,
                    })}
                  </Label>
                  <MoneyInput
                    id="finance-fine-limit"
                    decimalScale={2}
                    showZero
                    value={fineLimit}
                    onChange={setFineLimit}
                  />
                  <Label htmlFor="finance-fine-reason">{t("finance.fine.reductionReason")} *</Label>
                  <Textarea
                    id="finance-fine-reason"
                    maxLength={2000}
                    value={fineReason}
                    onChange={(event) => setFineReason(event.target.value)}
                  />
                </>
              )}
            </div>
          ) : null}
          {action?.kind === "paymentReverse" ? (
            <div className="space-y-2">
              <Label htmlFor="finance-action-date">{t("cashFlow.field.reversedOn")}</Label>
              <Input
                id="finance-action-date"
                type="date"
                max={todayIsoDate()}
                value={actionDate}
                onChange={(event) => setActionDate(event.target.value)}
              />
            </div>
          ) : null}
          <div className="space-y-2">
            <Label htmlFor="finance-action-reason">
              {t("finance.field.reason")}
              {isNoQsAction ? " *" : ""}
            </Label>
            <Textarea
              id="finance-action-reason"
              maxLength={2000}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
              aria-required={isNoQsAction || undefined}
              aria-invalid={reasonInvalid || undefined}
              aria-describedby={reasonInvalid ? "finance-action-error" : undefined}
              placeholder={isNoQsAction ? undefined : t("finance.actionDialog.reasonPlaceholder")}
            />
          </div>
          {formError && (
            <p id="finance-action-error" className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setAction(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              variant={
                action &&
                [
                  "paymentReject",
                  "paymentCancel",
                  "paymentReverse",
                  "correctionReject",
                  "correctionReverse",
                ].includes(action.kind)
                  ? "destructive"
                  : "default"
              }
              onClick={executeAction}
              disabled={busy}
            >
              {action ? t(`finance.action.${action.kind}`) : ""}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

const Data = ({ label, children }: { label: string; children: ReactNode }) => (
  <div className="min-w-0">
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className="mt-0.5 break-words text-sm">{children}</dd>
  </div>
);
const ActionButton = ({
  icon,
  children,
  ...props
}: React.ComponentProps<typeof Button> & { icon: ReactNode }) => (
  <Button size="sm" {...props}>
    {icon}
    {children}
  </Button>
);

const FinePart = ({ label, amount }: { label: string; amount: string }) => (
  <>
    {label}: <span className="font-mono">{amount}</span> ·{" "}
  </>
);

const PaymentsPanel = ({
  rows,
  canManage,
  canApprove,
  canPay,
  canReverse,
  initialQuery,
  initialStatus,
  currentUserId,
  busy,
  status,
  formatDate,
  formatDay,
  t,
  onCreate,
  onEdit,
  onSubmit,
  onValidate,
  onAction,
}: {
  rows: PaymentRequestResponse[];
  canManage: boolean;
  canApprove: boolean;
  canPay: boolean;
  canReverse: boolean;
  initialQuery: string;
  initialStatus: string | null;
  currentUserId?: number;
  busy: boolean;
  status: (value: string) => ReactNode;
  formatDate: (value?: string | null) => string;
  formatDay: (value?: string | null) => string;
  t: Translate;
  onCreate: () => void;
  onEdit: (row: PaymentRequestResponse) => void;
  onSubmit: (row: PaymentRequestResponse) => void;
  onValidate: (row: PaymentRequestResponse) => void;
  onAction: (target: ActionTarget) => void;
}) => {
  const [query, setQuery] = useState(initialQuery);
  const [statusFilter, setStatusFilter] = useState<string>(
    () => PAYMENT_STATUSES.find((value) => value === initialStatus) ?? "",
  );
  const needle = query.trim().toLowerCase();
  const visibleRows = rows.filter((row) => {
    if (statusFilter && row.status !== statusFilter) return false;
    if (!needle) return true;
    return [row.code, row.supplierInvoiceNumber, row.vendorName, row.contractNumber].some((value) =>
      value?.toLowerCase().includes(needle),
    );
  });

  const counts: Record<string, number> = {};
  for (const row of rows) counts[row.status] = (counts[row.status] ?? 0) + 1;

  return (
    <ListPanelFrame
      views={
        <ListTabs
          label={t("finance.field.status")}
          tabs={statusTabs(
            t("finance.payments.allStatuses"),
            PAYMENT_STATUSES,
            counts,
            statusFilter,
            (value) => t(`finance.status.${value}`),
          )}
          value={statusFilter}
          onChange={setStatusFilter}
        />
      }
      toolbar={
        <>
          <h2 className="sr-only">{t("finance.payments.title")}</h2>
          <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              aria-label={t("finance.payments.search")}
              className="pl-9"
              placeholder={t("finance.payments.search")}
              value={query}
              onChange={(event) => setQuery(event.target.value)}
            />
          </div>
          <InfoTip>{t("finance.payments.description")}</InfoTip>
          {canManage && (
            <Button className="ml-auto" onClick={onCreate}>
              <Plus className="mr-2 h-4 w-4" />
              {t("finance.payments.create")}
            </Button>
          )}
        </>
      }
    >
      {visibleRows.length === 0 ? (
        <div className="p-3">
          <PageEmpty
            message={t(rows.length ? "finance.payments.noMatches" : "finance.payments.empty")}
          />
        </div>
      ) : (
        <div className="divide-y divide-border/80">
          {visibleRows.map((row) => (
            <article className="space-y-3 p-4 sm:px-5" key={row.id}>
              <header className="flex flex-wrap items-start justify-between gap-x-6 gap-y-2">
                <div className="min-w-0">
                  <h3 className="break-words font-semibold">{row.vendorName}</h3>
                  <p className="mt-1 break-words text-xs text-muted-foreground">
                    <span className="font-mono text-foreground/80">{row.code}</span>
                    {" · "}
                    <span className="font-mono">{row.supplierInvoiceNumber}</span>
                    {(row.revisionNumber ?? 1) > 1 && (
                      <span className="font-semibold text-warning-strong">
                        {" · "}
                        {t("finance.field.revision")} {row.revisionNumber}
                      </span>
                    )}
                  </p>
                </div>
                <div className="flex flex-col items-start gap-1 sm:items-end">
                  <p className="font-mono text-lg font-semibold tabular-nums tracking-tight text-foreground">
                    {formatMoney(row.invoiceAmount, row.currency)}
                  </p>
                  {(row.fineDeduction !== 0 || row.fineRefund > 0) && (
                    <p className="text-sm tabular-nums text-muted-foreground">
                      {row.fineDeduction + row.fineRefund > 0 && (
                        <FinePart
                          label={t("finance.fine.deduction")}
                          amount={formatMoney(row.fineDeduction + row.fineRefund, row.currency)}
                        />
                      )}
                      {row.fineRefund > 0 && (
                        <FinePart
                          label={t("finance.fine.refund")}
                          amount={formatMoney(row.fineRefund, row.currency)}
                        />
                      )}
                      {t("finance.fine.net")}:{" "}
                      <span className="font-mono font-semibold text-foreground">
                        {formatMoney(row.netAmount, row.currency)}
                      </span>
                    </p>
                  )}
                  {status(row.status)}
                </div>
              </header>
              {row.fineRecheckRequired && (
                <p role="alert" className="text-sm text-warning-strong">
                  {t("finance.fine.recheck")}
                </p>
              )}
              <dl className="grid grid-cols-2 gap-x-6 gap-y-3 lg:grid-cols-[2fr_repeat(4,minmax(0,1fr))]">
                <Data label={t("finance.field.payableContract")}>
                  <span className="font-mono text-[13px]">{row.contractNumber}</span>
                </Data>
                <Data label={t("finance.field.invoiceDate")}>
                  <span className="font-mono text-[13px]">{formatDay(row.invoiceDate)}</span>
                </Data>
                <Data label={t("finance.field.receivedAt")}>
                  <span className="font-mono text-[13px]">{formatDate(row.receivedAt)}</span>
                </Data>
                <Data label={t("finance.field.accountant")}>
                  <PersonChip
                    name={row.assignedAccountantName ?? `#${row.assignedAccountantUserId}`}
                    size="xs"
                  />
                </Data>
                {row.constructionQsBatchId && (
                  <Data label={t("finance.field.downstreamQs")}>
                    <span className="font-mono text-[13px]">
                      {row.constructionQsCode ?? `#${row.constructionQsBatchId}`}
                    </span>
                  </Data>
                )}
              </dl>
              {row.requiresQs && !row.constructionQsBatchId && (
                <div className="space-y-1.5 text-sm [overflow-wrap:anywhere]">
                  <p className="font-medium">{t("finance.qs.noBatch")}</p>
                  {row.noQsReason && (
                    <p className="text-muted-foreground">
                      {t("finance.qs.reason", { reason: row.noQsReason })}
                    </p>
                  )}
                  {row.pendingQsCodes?.length > 0 && (
                    <InlineWarning
                      message={t("finance.qs.pending", { codes: row.pendingQsCodes.join(", ") })}
                    />
                  )}
                </div>
              )}
              {row.attachments.length > 0 && (
                <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm">
                  <span className="text-xs font-medium text-muted-foreground">
                    {t("finance.field.attachments")}
                  </span>
                  {row.attachments.map((item) => (
                    <a
                      className="text-primary underline-offset-4 hover:underline"
                      href={item.filePath}
                      target="_blank"
                      rel="noreferrer noopener"
                      key={item.id}
                    >
                      {item.fileName}
                    </a>
                  ))}
                </div>
              )}
              {(row.revisions?.length ?? 0) > 0 && (
                <details className="border-t pt-3">
                  <summary className="cursor-pointer text-sm font-medium">
                    {t("finance.field.priorRevisions")} ({groupNumber(row.revisions.length)})
                  </summary>
                  <ol className="mt-3 divide-y">
                    {row.revisions.map((revision) => (
                      <li
                        className="py-3 text-sm first:pt-0 last:pb-0"
                        key={revision.revisionNumber}
                      >
                        <p className="font-medium">
                          {t("finance.field.revision")} {revision.revisionNumber} ·{" "}
                          {t(`finance.status.${revision.status}`)}
                        </p>
                        <p>{revision.supplierInvoiceNumber}</p>
                        <p>
                          {formatMoney(revision.invoiceAmount, revision.currency)} · QS{" "}
                          {revision.constructionQsBatchId === row.constructionQsBatchId &&
                          row.constructionQsCode
                            ? row.constructionQsCode
                            : `#${revision.constructionQsBatchId ?? "-"}`}
                        </p>
                        <p className="text-muted-foreground">
                          {formatDate(revision.capturedAt)} · {revision.revisionReason}
                        </p>
                        {revision.attachments.map((attachment) => (
                          <a
                            key={attachment.id}
                            href={attachment.filePath}
                            target="_blank"
                            rel="noreferrer noopener"
                            className="mr-3 text-primary underline-offset-4 hover:underline"
                          >
                            {attachment.fileName}
                          </a>
                        ))}
                      </li>
                    ))}
                  </ol>
                </details>
              )}
              <details className="border-t pt-3">
                <summary className="cursor-pointer text-sm font-medium">
                  {t("finance.field.timeline")} ({groupNumber(row.events.length)})
                </summary>
                <ol className="mt-3 space-y-3 border-l pl-4">
                  {row.events.map((event) => (
                    <li key={event.id}>
                      <div className="flex flex-wrap items-center gap-2">
                        {event.fromStatus && (
                          <span className="text-xs text-muted-foreground">
                            {t(`finance.status.${event.fromStatus}`)} {"->"}
                          </span>
                        )}
                        {status(event.toStatus)}
                      </div>
                      <p className="mt-1 text-xs text-muted-foreground">
                        {event.changedByName ?? `#${event.changedByUserId}`} ·{" "}
                        {formatDate(event.changedAt)}
                      </p>
                      {event.reason && (
                        <p className="mt-1 text-sm [overflow-wrap:anywhere]">{event.reason}</p>
                      )}
                    </li>
                  ))}
                </ol>
              </details>
              {row.status === "Reversed" && (
                <p className="mt-2 text-sm text-destructive">
                  {t("cashFlow.reversedNote", {
                    date: formatDay(row.reversedOn),
                    reason: row.reversalReason ?? "",
                  })}
                </p>
              )}
              {row.decisionReason && (
                <div className="rounded-md bg-muted/50 px-3 py-2">
                  <p className="text-xs font-medium text-muted-foreground">
                    {t("finance.field.decisionReason")}
                  </p>
                  <p className="mt-0.5 text-sm">{row.decisionReason}</p>
                </div>
              )}
              {row.batchId && row.batchPayDate && (
                <p className="text-sm text-muted-foreground">
                  {t(
                    waitsForPayDay(row)
                      ? "finance.payments.inBatchPayLater"
                      : "finance.payments.inBatch",
                    { code: row.batchCode ?? "", date: formatDay(row.batchPayDate) },
                  )}{" "}
                  <Link
                    className="font-medium text-primary underline underline-offset-4"
                    to={`/admin/finance-control?tab=batches&batch=${row.batchId}`}
                  >
                    {t("finance.payments.openBatch")}
                  </Link>
                </p>
              )}
              <div className="flex flex-wrap justify-end gap-2 empty:hidden">
                {canManage && row.status === "Draft" && (
                  <ActionButton
                    variant="outline"
                    disabled={busy}
                    onClick={() => onEdit(row)}
                    icon={<Pencil className="mr-2 h-4 w-4" />}
                  >
                    {t("finance.action.edit")}
                  </ActionButton>
                )}
                {canManage &&
                  (row.status === "Rejected" ||
                    // A changed fine blocks approval and payment until its accountant revises.
                    (row.fineRecheckRequired && row.assignedAccountantUserId === currentUserId) ||
                    (Boolean(row.constructionQsBatchId) &&
                      ["UnderValidation", "ReadyForApproval", "Approved"].includes(
                        row.status,
                      ))) && (
                    <ActionButton
                      variant="outline"
                      disabled={busy}
                      onClick={() =>
                        onAction({
                          kind: "paymentRevise",
                          id: row.id,
                          rowVersion: row.rowVersion,
                        })
                      }
                      icon={<RotateCcw className="mr-2 h-4 w-4" />}
                    >
                      {t("finance.action.paymentRevise")}
                    </ActionButton>
                  )}
                {canManage && row.status === "Draft" && (
                  <ActionButton
                    variant="outline"
                    disabled={busy}
                    onClick={() => onSubmit(row)}
                    icon={<Send className="mr-2 h-4 w-4" />}
                  >
                    {t("finance.action.submit")}
                  </ActionButton>
                )}
                {canManage &&
                  row.status === "UnderValidation" &&
                  row.assignedAccountantUserId === currentUserId && (
                    <ActionButton
                      variant="outline"
                      disabled={busy || row.attachments.length === 0}
                      onClick={() => onValidate(row)}
                      icon={<ShieldCheck className="mr-2 h-4 w-4" />}
                    >
                      {t("finance.action.validate")}
                    </ActionButton>
                  )}
                {canManage &&
                  row.status === "UnderValidation" &&
                  row.assignedAccountantUserId === currentUserId &&
                  row.attachments.length === 0 && (
                    <p className="basis-full text-sm text-muted-foreground">
                      {t("finance.validate.needsAttachment")}
                    </p>
                  )}
                {canApprove &&
                  ["UnderValidation", "ReadyForApproval"].includes(row.status) &&
                  !row.batchId && (
                    <ActionButton
                      variant="outline"
                      className="text-destructive hover:text-destructive"
                      disabled={busy}
                      onClick={() =>
                        onAction({
                          kind: "paymentReject",
                          id: row.id,
                          rowVersion: row.rowVersion,
                        })
                      }
                      icon={<X className="mr-2 h-4 w-4" />}
                    >
                      {t("finance.action.reject")}
                    </ActionButton>
                  )}
                {canPay && row.status === "Approved" && !waitsForPayDay(row) && (
                  <ActionButton
                    variant="outline"
                    disabled={busy}
                    onClick={() =>
                      onAction({
                        kind: "paymentPay",
                        id: row.id,
                        rowVersion: row.rowVersion,
                        currency: row.currency,
                      })
                    }
                    icon={<Banknote className="mr-2 h-4 w-4" />}
                  >
                    {t("finance.action.pay")}
                  </ActionButton>
                )}
                {canReverse && row.status === "Paid" && (
                  <ActionButton
                    variant="outline"
                    disabled={busy}
                    onClick={() =>
                      onAction({
                        kind: "paymentReverse",
                        id: row.id,
                        rowVersion: row.rowVersion,
                      })
                    }
                    icon={<RotateCcw className="mr-2 h-4 w-4" />}
                  >
                    {t("finance.action.paymentReverse")}
                  </ActionButton>
                )}
                {canApprove && row.status === "Approved" && (
                  <ActionButton
                    variant="outline"
                    disabled={busy}
                    onClick={() =>
                      onAction({
                        kind: "paymentCancel",
                        id: row.id,
                        rowVersion: row.rowVersion,
                      })
                    }
                    icon={<X className="mr-2 h-4 w-4" />}
                  >
                    {t("finance.action.cancelPayment")}
                  </ActionButton>
                )}
              </div>
            </article>
          ))}
        </div>
      )}
    </ListPanelFrame>
  );
};

const PeriodsPanel = ({
  rows,
  canClose,
  busy,
  status,
  formatDate,
  formatDay,
  t,
  onCreate,
  onStart,
  onClose,
}: {
  rows: AccountingPeriodResponse[];
  canClose: boolean;
  busy: boolean;
  status: (value: string) => ReactNode;
  formatDate: (value?: string | null) => string;
  formatDay: (value?: string | null) => string;
  t: Translate;
  onCreate: () => void;
  onStart: (row: AccountingPeriodResponse) => void;
  onClose: (row: AccountingPeriodResponse) => void;
}) => (
  <RegisterPanel
    actions={
      <>
        <InfoTip>{t("finance.periods.description")}</InfoTip>
        {canClose && (
          <Button onClick={onCreate}>
            <Plus className="mr-2 h-4 w-4" />
            {t("finance.periods.create")}
          </Button>
        )}
      </>
    }
  >
    <RegisterTable
      label={t("finance.periods.title")}
      rows={rows}
      emptyMessage={t("finance.periods.empty")}
      columns={[
        {
          header: t("finance.tabs.periods"),
          cell: (row) => (
            <>
              <h3 className="font-mono text-base font-semibold tracking-tight">
                {String(row.month).padStart(2, "0")}/{row.year}
              </h3>
              <p className="mt-1 text-xs text-muted-foreground">
                {formatDay(row.periodStartUtc)} – {formatDay(row.periodEndUtc)}
              </p>
            </>
          ),
        },
        { header: t("finance.field.status"), cell: (row) => status(row.status) },
        { header: t("finance.field.closingAt"), cell: (row) => formatDate(row.closingAt) },
        { header: t("finance.field.closedAt"), cell: (row) => formatDate(row.closedAt) },
        { header: t("finance.field.decisionReason"), cell: (row) => row.closeReason || "—" },
        {
          header: t("common.actions"),
          cell: (row) =>
            canClose && row.status === "Open" ? (
              <ActionButton
                variant="outline"
                disabled={busy}
                onClick={() => onStart(row)}
                icon={<CalendarClock className="mr-2 h-4 w-4" />}
              >
                {t("finance.action.startClosing")}
              </ActionButton>
            ) : canClose && row.status === "Closing" ? (
              <ActionButton
                variant="outline"
                disabled={busy}
                onClick={() => onClose(row)}
                icon={<ShieldCheck className="mr-2 h-4 w-4" />}
              >
                {t("finance.action.closePeriod")}
              </ActionButton>
            ) : (
              "—"
            ),
        },
      ]}
    />
  </RegisterPanel>
);

const CorrectionsPanel = ({
  rows,
  canManage,
  canApprove,
  canReverse,
  currentUserId,
  busy,
  status,
  formatDate,
  sourceLabel,
  t,
  onCreate,
  onSubmit,
  onAction,
}: {
  rows: AccountingCorrectionResponse[];
  canManage: boolean;
  canApprove: boolean;
  canReverse: boolean;
  currentUserId?: number;
  busy: boolean;
  status: (value: string) => ReactNode;
  formatDate: (value?: string | null) => string;
  sourceLabel: (row: CorrectionSource) => string;
  t: Translate;
  onCreate: () => void;
  onSubmit: (row: AccountingCorrectionResponse) => void;
  onAction: (target: ActionTarget) => void;
}) => (
  <RegisterPanel
    actions={
      <>
        <InfoTip>{t("finance.corrections.description")}</InfoTip>
        {canManage && (
          <Button onClick={onCreate}>
            <Plus className="mr-2 h-4 w-4" />
            {t("finance.corrections.create")}
          </Button>
        )}
      </>
    }
  >
    <RegisterTable
      label={t("finance.corrections.title")}
      rows={rows}
      emptyMessage={t("finance.corrections.empty")}
      columns={[
        {
          header: t("finance.field.project"),
          className: "w-1/2",
          cell: (row) => {
            // An amount never breaks between its figure and its currency sign.
            const money = (value: number) =>
              formatMoney(value, row.currency).replace(/\s/g, "\u00a0");
            return (
              <>
                <RecordName
                  title={row.projectName}
                  code={row.code}
                  meta={[row.periodLabel, sourceLabel(row), row.reasonCode]}
                />
                <span className="mt-2 block">
                  <PersonChip
                    name={row.responsibleAccountantName ?? `#${row.responsibleAccountantUserId}`}
                    size="xs"
                  />
                </span>
                <div className="mt-2">
                  <DatePair
                    rows={[
                      [t("finance.field.originalValue"), money(row.originalValue)],
                      [t("finance.field.correctedValue"), money(row.correctedValue)],
                      [t("finance.field.delta"), money(row.correctedValue - row.originalValue)],
                    ]}
                  />
                </div>
                {row.note && <p className="mt-2 text-sm">{row.note}</p>}
              </>
            );
          },
        },
        {
          header: t("finance.field.status"),
          cell: (row) => (
            <>
              {status(row.status)}
              <details className="mt-2">
                <summary className="cursor-pointer text-xs font-medium">
                  {t("finance.field.timeline")}
                </summary>
                <ol className="mt-2 space-y-1 border-l pl-3 text-xs">
                  <li>{t("finance.status.Draft")}</li>
                  {(
                    [
                      ["Submitted", row.submittedAt],
                      ["Approved", row.approvedAt],
                      ["Rejected", row.rejectedAt],
                      ["Reversed", row.reversedAt],
                    ] as const
                  ).map(
                    ([step, at]) =>
                      at && (
                        <li key={step}>
                          {t(`finance.status.${step}`)} · {formatDate(at)}
                        </li>
                      ),
                  )}
                </ol>
              </details>
              {row.decisionReason && (
                <p className="mt-2 text-xs">
                  <span className="text-muted-foreground">
                    {t("finance.field.decisionReason")}:
                  </span>{" "}
                  {row.decisionReason}
                </p>
              )}
            </>
          ),
        },
        {
          header: t("common.actions"),
          cell: (row) => (
            <div className="flex flex-wrap gap-2">
              {canManage && row.status === "Draft" && !row.reversalOfCorrectionId && (
                <ActionButton
                  variant="outline"
                  disabled={busy}
                  onClick={() => onSubmit(row)}
                  icon={<Send className="mr-2 h-4 w-4" />}
                >
                  {t("finance.action.submit")}
                </ActionButton>
              )}
              {canApprove &&
                row.status === "Submitted" &&
                row.responsibleAccountantUserId !== currentUserId &&
                row.recordedByUserId !== currentUserId &&
                row.submittedByUserId !== currentUserId && (
                  <>
                    <ActionButton
                      variant="outline"
                      disabled={busy}
                      onClick={() =>
                        onAction({
                          kind: "correctionApprove",
                          id: row.id,
                          rowVersion: row.rowVersion,
                        })
                      }
                      icon={<Check className="mr-2 h-4 w-4" />}
                    >
                      {t("finance.action.approve")}
                    </ActionButton>
                    <ActionButton
                      variant="outline"
                      className="text-destructive hover:text-destructive"
                      disabled={busy}
                      onClick={() =>
                        onAction({
                          kind: "correctionReject",
                          id: row.id,
                          rowVersion: row.rowVersion,
                        })
                      }
                      icon={<X className="mr-2 h-4 w-4" />}
                    >
                      {t("finance.action.reject")}
                    </ActionButton>
                  </>
                )}
              {canReverse && row.status === "Approved" && !row.reversalOfCorrectionId && (
                <ActionButton
                  variant="outline"
                  className="text-destructive hover:text-destructive"
                  disabled={busy}
                  onClick={() =>
                    onAction({ kind: "correctionReverse", id: row.id, rowVersion: row.rowVersion })
                  }
                  icon={<RotateCcw className="mr-2 h-4 w-4" />}
                >
                  {t("finance.action.reverse")}
                </ActionButton>
              )}
            </div>
          ),
        },
      ]}
    />
  </RegisterPanel>
);

const IdChoice = ({
  id,
  label,
  value,
  onChange,
  available,
  options,
  placeholder,
  fallbackPlaceholder,
}: {
  id: string;
  label: string;
  value: number;
  onChange: (value: number) => void;
  available: boolean;
  options: Array<{
    id: number;
    label: string;
    hint?: string;
    department?: SearchableSelectOption["department"];
  }>;
  placeholder: string;
  fallbackPlaceholder: string;
}) => (
  <div className="space-y-2">
    <Label htmlFor={id}>{label}</Label>
    {available ? (
      <SearchableSelect
        id={id}
        ariaLabel={label}
        value={value ? String(value) : undefined}
        onChange={(next) => onChange(Number(next))}
        placeholder={placeholder}
        options={options.map((option) => ({ ...option, value: String(option.id) }))}
      />
    ) : (
      <Input
        id={id}
        type="number"
        grouping={false}
        min={1}
        value={value || ""}
        onChange={(event) => onChange(Number(event.target.value))}
        placeholder={fallbackPlaceholder}
      />
    )}
  </div>
);

const PaymentForm = ({
  form,
  setForm,
  contracts,
  vendors,
  accountants,
  qsBatches,
  unavailableQsCode,
  t,
}: {
  form: ReturnType<typeof emptyPayment>;
  setForm: React.Dispatch<React.SetStateAction<ReturnType<typeof emptyPayment>>>;
  contracts: PaymentReferencesResponse["contracts"];
  vendors: PaymentReferencesResponse["vendors"];
  accountants: PaymentReferencesResponse["accountants"];
  qsBatches: PaymentReferencesResponse["qsBatches"];
  unavailableQsCode?: string | null;
  t: Translate;
}) => {
  const selectedContract = contracts.find((contract) => contract.id === form.contractId);
  const showNoQsWarning = selectedContract?.requiresQs && !form.constructionQsBatchId;
  const vendorOptions = selectedContract?.vendorId
    ? vendors.filter((vendor) => vendor.id === selectedContract.vendorId)
    : vendors;
  return (
    <div className="min-w-0 space-y-5">
      <div className="grid min-w-0 gap-4 sm:grid-cols-2">
        <IdChoice
          id="finance-contract"
          label={t("finance.field.payableContract")}
          value={form.contractId}
          available={true}
          options={contracts.map((contract) => ({
            id: contract.id,
            label: `${contract.contractNumber}${contract.vendorName ? ` · ${contract.vendorName}` : ""}`,
          }))}
          placeholder={t("finance.lookup.payableContract")}
          fallbackPlaceholder={t("finance.lookup.contractId")}
          onChange={(value) => {
            const contract = contracts.find((item) => item.id === value);
            setForm((current) => ({
              ...current,
              contractId: value,
              vendorId: contract?.vendorId ?? 0,
              contractPaymentMilestoneId: 0,
              constructionQsBatchId: 0,
            }));
          }}
        />
        <IdChoice
          id="finance-vendor"
          label={t("finance.field.vendor")}
          value={form.vendorId}
          available={true}
          options={vendorOptions.map((vendor) => ({
            id: vendor.id,
            label: `${vendor.vendorCode} · ${vendor.companyName}`,
          }))}
          placeholder={t("finance.lookup.vendor")}
          fallbackPlaceholder={t("finance.lookup.vendorId")}
          onChange={(value) => setForm((current) => ({ ...current, vendorId: value }))}
        />
        {selectedContract?.paymentMilestones.length ? (
          <div className="space-y-2">
            <Label htmlFor="finance-milestone">{t("finance.field.milestone")}</Label>
            <Select
              value={
                form.contractPaymentMilestoneId ? String(form.contractPaymentMilestoneId) : "none"
              }
              onValueChange={(value) =>
                setForm((current) => ({
                  ...current,
                  contractPaymentMilestoneId: value === "none" ? 0 : Number(value),
                }))
              }
            >
              <SelectTrigger id="finance-milestone">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="none">{t("finance.lookup.noMilestone")}</SelectItem>
                {selectedContract.paymentMilestones.map((item) => (
                  <SelectItem key={item.id} value={String(item.id)}>
                    {item.order}. {item.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        ) : null}
        <div className="space-y-2">
          <Label htmlFor="finance-downstream-qs">{t("finance.field.downstreamQs")}</Label>
          <Select
            value={form.constructionQsBatchId ? String(form.constructionQsBatchId) : "none"}
            onValueChange={(value) =>
              setForm((current) => ({
                ...current,
                constructionQsBatchId: value === "none" ? 0 : Number(value),
              }))
            }
          >
            <SelectTrigger
              id="finance-downstream-qs"
              aria-describedby={showNoQsWarning ? "finance-downstream-qs-warning" : undefined}
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="none">{t("finance.lookup.noDownstreamQs")}</SelectItem>
              {form.constructionQsBatchId &&
                !qsBatches.some(
                  (item) =>
                    item.id === form.constructionQsBatchId && item.contractId === form.contractId,
                ) && (
                  <SelectItem value={String(form.constructionQsBatchId)} disabled>
                    {unavailableQsCode ?? `#${form.constructionQsBatchId}`} ·{" "}
                    {t("finance.lookup.qsUnavailable")}
                  </SelectItem>
                )}
              {qsBatches
                .filter((item) => item.contractId === form.contractId)
                .map((item) => (
                  <SelectItem key={item.id} value={String(item.id)}>
                    {item.code} · {formatNumber(item.certifiedAmount)}
                  </SelectItem>
                ))}
            </SelectContent>
          </Select>
          {showNoQsWarning && (
            <div id="finance-downstream-qs-warning">
              <InlineWarning message={t("finance.qs.draftWarning")} />
            </div>
          )}
          <p className="text-sm text-muted-foreground">{t("finance.lookup.qsApprovalHint")}</p>
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-invoice-number">{t("finance.field.invoiceNumber")}</Label>
          <Input
            id="finance-invoice-number"
            maxLength={120}
            value={form.supplierInvoiceNumber}
            onChange={(event) =>
              setForm((current) => ({ ...current, supplierInvoiceNumber: event.target.value }))
            }
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-invoice-date">{t("finance.field.invoiceDate")}</Label>
          <Input
            id="finance-invoice-date"
            type="date"
            value={form.invoiceDate}
            onChange={(event) =>
              setForm((current) => ({ ...current, invoiceDate: event.target.value }))
            }
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-invoice-amount">{t("finance.field.amount")}</Label>
          <Input
            id="finance-invoice-amount"
            type="number"
            min={0.01}
            step="any"
            value={form.invoiceAmount || ""}
            onChange={(event) =>
              setForm((current) => ({ ...current, invoiceAmount: Number(event.target.value) }))
            }
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-currency">{t("finance.field.currency")}</Label>
          <p id="finance-currency" className="pt-2 text-sm font-medium">
            {form.currency}
          </p>
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-received">{t("finance.field.receivedAt")}</Label>
          <Input
            id="finance-received"
            type="datetime-local"
            value={form.receivedAt}
            onChange={(event) =>
              setForm((current) => ({ ...current, receivedAt: event.target.value }))
            }
          />
        </div>
        <IdChoice
          id="finance-accountant"
          label={t("finance.field.accountant")}
          value={form.assignedAccountantUserId}
          available={true}
          options={accountants.map((user) => ({
            id: user.id,
            ...personOption(user, t),
          }))}
          placeholder={t("finance.lookup.accountant")}
          fallbackPlaceholder={t("finance.lookup.userId")}
          onChange={(value) =>
            setForm((current) => ({ ...current, assignedAccountantUserId: value }))
          }
        />
      </div>
      <div className="space-y-3">
        <div className="flex items-center justify-between gap-3">
          <div>
            <span>{t("finance.field.attachments")}</span>
            <p className="text-xs text-muted-foreground">{t("finance.attachment.help")}</p>
          </div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={form.attachments.length >= 20}
            onClick={() =>
              setForm((current) => ({
                ...current,
                attachments: [...current.attachments, emptyAttachment()],
              }))
            }
          >
            <Plus className="mr-2 h-4 w-4" />
            {t("finance.action.addAttachment")}
          </Button>
        </div>
        {form.attachments.map((attachment, index) => (
          <div className="grid gap-3 border-t pt-3 sm:grid-cols-[1fr_2fr_auto]" key={index}>
            <FieldScope className="space-y-2">
              <Label>{t("finance.field.fileName")}</Label>
              <Input
                maxLength={260}
                value={attachment.fileName}
                onChange={(event) =>
                  setForm((current) => ({
                    ...current,
                    attachments: current.attachments.map((item, itemIndex) =>
                      itemIndex === index ? { ...item, fileName: event.target.value } : item,
                    ),
                  }))
                }
              />
            </FieldScope>
            <FieldScope className="space-y-2">
              <Label>{t("finance.field.filePath")}</Label>
              <Input
                maxLength={500}
                value={attachment.filePath}
                placeholder="/documents/invoice.pdf"
                onChange={(event) =>
                  setForm((current) => ({
                    ...current,
                    attachments: current.attachments.map((item, itemIndex) =>
                      itemIndex === index ? { ...item, filePath: event.target.value } : item,
                    ),
                  }))
                }
              />
            </FieldScope>
            <Button
              className="self-end"
              type="button"
              variant="ghost"
              size="icon"
              aria-label={t("finance.action.removeAttachment")}
              onClick={() =>
                setForm((current) => ({
                  ...current,
                  attachments: current.attachments.filter((_, itemIndex) => itemIndex !== index),
                }))
              }
            >
              <X className="h-4 w-4" />
            </Button>
          </div>
        ))}
      </div>
    </div>
  );
};

const PeriodForm = ({
  form,
  setForm,
  t,
}: {
  form: { year: number; month: number };
  setForm: React.Dispatch<React.SetStateAction<{ year: number; month: number }>>;
  t: Translate;
}) => (
  <div className="grid gap-4 sm:grid-cols-2">
    <div className="space-y-2">
      <Label htmlFor="finance-period-year">{t("finance.field.year")}</Label>
      <Input
        id="finance-period-year"
        type="number"
        grouping={false}
        min={2000}
        max={9999}
        value={form.year}
        onChange={(event) =>
          setForm((current) => ({ ...current, year: Number(event.target.value) }))
        }
      />
    </div>
    <div className="space-y-2">
      <Label htmlFor="finance-period-month">{t("finance.field.month")}</Label>
      <Input
        id="finance-period-month"
        type="number"
        grouping={false}
        min={1}
        max={12}
        value={form.month}
        onChange={(event) =>
          setForm((current) => ({ ...current, month: Number(event.target.value) }))
        }
      />
    </div>
  </div>
);

const CorrectionForm = ({
  form,
  setForm,
  periods,
  projects,
  contracts,
  payments,
  accountants,
  lookupAvailable,
  t,
}: {
  form: ReturnType<typeof emptyCorrection>;
  setForm: React.Dispatch<React.SetStateAction<ReturnType<typeof emptyCorrection>>>;
  periods: AccountingPeriodResponse[];
  projects: OperationalProjectListItemResponse[];
  contracts: ContractResponse[];
  payments: PaymentRequestResponse[];
  accountants: PaymentReferencesResponse["accountants"];
  lookupAvailable: { projects: boolean; users: boolean };
  t: Translate;
}) => {
  const projectContracts = contracts.filter(
    (contract) => contract.operationalProjectId === form.operationalProjectId,
  );
  const sourceOptions =
    form.sourceEntityType === "Contract"
      ? projectContracts.map((contract) => ({ id: contract.id, label: contract.contractNumber }))
      : form.sourceEntityType === "ContractPaymentMilestone"
        ? projectContracts.flatMap((contract) =>
            contract.paymentMilestones.map((milestone) => ({
              id: milestone.id,
              label: `${contract.contractNumber} · ${milestone.name}`,
            })),
          )
        : payments
            .filter(
              (payment) =>
                payment.status === "Paid" &&
                projectContracts.some((contract) => contract.id === payment.contractId),
            )
            .map((payment) => ({
              id: payment.id,
              label: `${payment.code} · ${payment.supplierInvoiceNumber}`,
            }));
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <IdChoice
        id="finance-project"
        label={t("finance.field.project")}
        value={form.operationalProjectId}
        available={lookupAvailable.projects}
        options={projects.map((project) => ({
          id: project.id,
          label: `${project.code} · ${project.name}`,
        }))}
        placeholder={t("finance.lookup.project")}
        fallbackPlaceholder={t("finance.lookup.projectId")}
        onChange={(value) =>
          setForm((current) => ({ ...current, operationalProjectId: value, sourceEntityId: 0 }))
        }
      />
      <IdChoice
        id="finance-closed-period"
        label={t("finance.field.period")}
        value={form.accountingPeriodId}
        available={periods.length > 0}
        options={periods
          .filter((period) => period.status === "Closed")
          .map((period) => ({
            id: period.id,
            label: `${String(period.month).padStart(2, "0")}/${period.year}`,
          }))}
        placeholder={t("finance.lookup.closedPeriod")}
        fallbackPlaceholder={t("finance.lookup.periodId")}
        onChange={(value) => setForm((current) => ({ ...current, accountingPeriodId: value }))}
      />
      <div className="space-y-2">
        <Label htmlFor="finance-source-type">{t("finance.field.sourceType")}</Label>
        <Select
          value={form.sourceEntityType}
          onValueChange={(value) =>
            setForm((current) => ({ ...current, sourceEntityType: value, sourceEntityId: 0 }))
          }
        >
          <SelectTrigger id="finance-source-type">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {SOURCE_TYPES.map((value) => (
              <SelectItem key={value} value={value}>
                {t(`finance.source.${value}`)}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </div>
      <IdChoice
        id="finance-source-id"
        label={t("finance.field.source")}
        value={form.sourceEntityId}
        available={sourceOptions.length > 0}
        options={sourceOptions}
        placeholder={t("finance.lookup.source")}
        fallbackPlaceholder={t("finance.lookup.sourceId")}
        onChange={(value) => setForm((current) => ({ ...current, sourceEntityId: value }))}
      />
      <div className="space-y-2">
        <Label htmlFor="finance-reason-code">{t("finance.field.reasonCode")}</Label>
        <Input
          id="finance-reason-code"
          maxLength={80}
          value={form.reasonCode}
          onChange={(event) =>
            setForm((current) => ({ ...current, reasonCode: event.target.value.toUpperCase() }))
          }
          placeholder="AMOUNT_ERROR"
        />
      </div>
      <IdChoice
        id="finance-responsible-accountant"
        label={t("finance.field.accountant")}
        value={form.responsibleAccountantUserId}
        available={lookupAvailable.users}
        options={accountants.map((user) => ({
          id: user.id,
          ...personOption(user, t),
        }))}
        placeholder={t("finance.lookup.accountant")}
        fallbackPlaceholder={t("finance.lookup.userId")}
        onChange={(value) =>
          setForm((current) => ({ ...current, responsibleAccountantUserId: value }))
        }
      />
      <div className="space-y-2">
        <Label htmlFor="finance-original-value">{t("finance.field.originalValue")}</Label>
        <Input
          id="finance-original-value"
          type="number"
          step="any"
          value={form.originalValue}
          onChange={(event) =>
            setForm((current) => ({ ...current, originalValue: Number(event.target.value) }))
          }
        />
      </div>
      <div className="space-y-2">
        <Label htmlFor="finance-corrected-value">{t("finance.field.correctedValue")}</Label>
        <Input
          id="finance-corrected-value"
          type="number"
          step="any"
          value={form.correctedValue}
          onChange={(event) =>
            setForm((current) => ({ ...current, correctedValue: Number(event.target.value) }))
          }
        />
      </div>
      <div className="space-y-2">
        <Label htmlFor="finance-correction-currency">{t("finance.field.currency")}</Label>
        <p id="finance-correction-currency" className="pt-2 text-sm font-medium">
          {form.currency}
        </p>
      </div>
      <div className="space-y-2 sm:col-span-2">
        <Label htmlFor="finance-correction-note">{t("finance.field.note")}</Label>
        <Textarea
          id="finance-correction-note"
          maxLength={4000}
          value={form.note}
          onChange={(event) => setForm((current) => ({ ...current, note: event.target.value }))}
        />
      </div>
    </div>
  );
};

export default FinanceControlPage;
