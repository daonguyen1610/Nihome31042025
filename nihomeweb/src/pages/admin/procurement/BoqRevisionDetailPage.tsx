import { ControlBack, ControlProject } from "./components/ControlRecord";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useState } from "react";
import {
  History,
  FolderOpen,
  CheckCircle2,
  Check,
  Download,
  Edit3,
  FileSignature,
  Plus,
  Send,
  Trash2,
  X,
} from "lucide-react";
import { Link, useNavigate, useParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { InlineWarning, PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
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
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { boqTotalText, boqWorkbookProblem, saveBlob } from "@/lib/boqWorkbook";
import { hasSheetTabs } from "@/lib/boqSheets";
import { BoqForecastDialog } from "@/components/admin/BoqForecastDialog";
import { BoqLinesView } from "@/components/admin/BoqLinesView";
import { StatusPill } from "@/components/admin/StatusPill";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { HiddenProjectRecords } from "@/components/admin/HiddenProjectRecords";
import { useI18n } from "@/lib/i18n";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import {
  adminApi,
  type ContractResponse,
  type OperationalProjectResponse,
  type ProjectBoqLineResponse,
  type ProjectBoqRevisionRequest,
  type ProjectBoqRevisionResponse,
} from "@/services/adminApi";
import {
  formatDateTime,
  formatMoney,
  formatNumber,
  numberFormatter,
  DATE_TIME_2DIGIT,
} from "@/lib/displaySettings";
import { getActiveCurrency, groupNumber } from "@/lib/numberFormat";
import { randomId } from "@/lib/randomId";
import { InfoTip } from "@/components/ui/info-tip";
import { contractStatusClass } from "@/lib/contractStatus";
import { statusClass } from "./components/procurementValues";

type BoqLineDraft = ProjectBoqRevisionRequest["lines"][number] & { draftId: string };

const emptyLine = (): BoqLineDraft => ({
  draftId: randomId(),
  itemCode: "",
  description: "",
  unit: "",
  approvedQuantity: 1,
  budgetUnitPrice: 0,
});

const BoqRevisionDetailPage = () => {
  const uiError = useUiError();
  const navigate = useNavigate();
  const { projectId: projectIdParam, boqId: boqIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const boqId = Number(boqIdParam);
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const canReadContracts = has(ADMIN_PERMS.contracts);
  const canManage = has(ADMIN_PERMS.procurementManage);
  const canApprove = has(ADMIN_PERMS.procurementApprove);
  const onBehalfOf = useOnBehalfDecisions();
  const [project, setProject] = useState<OperationalProjectResponse | null>(null);
  const [boq, setBoq] = useState<ProjectBoqRevisionResponse | null>(null);
  const [forecastDialog, setForecastDialog] = useState<{
    line: ProjectBoqLineResponse;
    record: boolean;
  } | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const [decision, setDecision] = useState<boolean | null>(null);
  const [decisionReason, setDecisionReason] = useState("");
  // Editing keeps the revision's own currency; the API preserves it on save.
  const currency = boq?.currency ?? getActiveCurrency();
  const [upstreamContractId, setUpstreamContractId] = useState(0);
  const [upstreamContracts, setUpstreamContracts] = useState<ContractResponse[]>([]);
  const [lines, setLines] = useState<BoqLineDraft[]>([emptyLine()]);
  const [unpricedOpen, setUnpricedOpen] = useState(false);
  const [unpricedAck, setUnpricedAck] = useState(false);
  const [contractOpen, setContractOpen] = useState(false);
  const [contractId, setContractId] = useState(0);

  const load = async () => {
    if (!Number.isInteger(projectId) || projectId < 1 || !Number.isInteger(boqId) || boqId < 1) {
      setError(t("procurement.boq.detail.invalidRoute"));
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const [projectResponse, boqResponse, contractsResponse] = await Promise.all([
        adminApi.getOperationalProject(projectId),
        adminApi.getProjectBoqRevision(projectId, boqId),
        canReadContracts
          ? collectLookupPages((page) =>
              adminApi.listContracts({ operationalProjectId: projectId, pageSize: 200, page }),
            )
          : Promise.resolve({ data: { items: [] as ContractResponse[] } }),
      ]);
      setProject(projectResponse.data);
      setBoq(boqResponse.data);
      setUpstreamContracts(
        contractsResponse.data.items.filter(
          (contract) =>
            contract.direction === "Upstream" &&
            contract.signedDate &&
            !["Draft", "Cancelled"].includes(contract.status),
        ),
      );
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    void load();
    // Route params are the only load identity; translations do not change the resource.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [projectId, boqId]);

  const openEdit = () => {
    if (!boq) return;
    setUpstreamContractId(boq.upstreamContractId ?? 0);
    setLines(
      boq.lines.map((line) => ({
        draftId: String(line.id),
        itemCode: line.itemCode,
        description: line.description,
        unit: line.unit,
        approvedQuantity: line.approvedQuantity,
        budgetUnitPrice: line.budgetUnitPrice,
      })),
    );
    setFormError(null);
    setEditOpen(true);
  };

  const validateForm = () => {
    const normalizedCodes = lines.map((line) => line.itemCode.trim().toUpperCase());
    if (normalizedCodes.length !== new Set(normalizedCodes).size)
      return t("procurement.validation.duplicateItemCode");
    const valid =
      upstreamContractId > 0 &&
      /^[A-Z]{3}$/.test(currency) &&
      lines.length > 0 &&
      lines.every(
        (line) =>
          /^[A-Za-z0-9][A-Za-z0-9._/-]*$/.test(line.itemCode.trim()) &&
          line.description.trim().length > 0 &&
          line.unit.trim().length > 0 &&
          Number.isFinite(line.approvedQuantity) &&
          line.approvedQuantity >= 0 &&
          Number.isFinite(line.budgetUnitPrice) &&
          line.budgetUnitPrice >= 0,
      );
    return valid ? null : t("procurement.validation.boq");
  };

  const save = async () => {
    if (!boq) return;
    const validationError = validateForm();
    if (validationError) {
      setFormError(validationError);
      return;
    }
    setBusy(true);
    setFormError(null);
    try {
      const response = await adminApi.updateProjectBoqRevision(projectId, boq.id, {
        upstreamContractId,
        currency,
        sourceTenderEstimateRevisionId: boq.sourceTenderEstimateRevisionId,
        sourceContractAppendixId: boq.sourceContractAppendixId,
        rowVersion: boq.rowVersion,
        lines: lines.map(({ draftId: _, ...line }) => ({
          ...line,
          itemCode: line.itemCode.trim(),
          description: line.description.trim(),
          unit: line.unit.trim(),
        })),
      });
      setBoq(response.data);
      setEditOpen(false);
      toast({ title: t("procurement.success.boqUpdated") });
    } catch (reason) {
      const message = uiError(reason);
      setFormError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const submit = async (acknowledgeUnpricedLines = false) => {
    if (!boq) return;
    setBusy(true);
    try {
      const response = await adminApi.submitProjectBoqRevision(
        projectId,
        boq.id,
        boq.rowVersion,
        acknowledgeUnpricedLines,
      );
      setBoq(response.data);
      setUnpricedOpen(false);
      toast({ title: t("procurement.success.boqSubmitted") });
    } catch (reason) {
      const problem = await boqWorkbookProblem(reason, t);
      toast({
        title: t("common.error"),
        description: "message" in problem ? problem.message : uiError(reason),
        variant: "destructive",
      });
    } finally {
      setBusy(false);
    }
  };

  const downloadWorkbook = async () => {
    if (!boq) return;
    setBusy(true);
    try {
      const { data } = await adminApi.downloadBoqWorkbook(projectId, boq.id);
      saveBlob(data, boq.sourceFileName ?? `BOQ-R${boq.revisionNumber}.xlsx`);
    } catch (reason) {
      const problem = await boqWorkbookProblem(reason, t);
      toast({
        title: t("common.error"),
        description: "message" in problem ? problem.message : uiError(reason),
        variant: "destructive",
      });
    } finally {
      setBusy(false);
    }
  };

  const decide = async () => {
    if (!boq || decision == null) return;
    if (!decision && decisionReason.trim().length < 3) {
      setFormError(t("procurement.validation.rejectionReason"));
      return;
    }
    setBusy(true);
    setFormError(null);
    try {
      const response = await adminApi.decideProjectBoqRevision(
        projectId,
        boq.id,
        decision,
        boq.rowVersion,
        decisionReason.trim() || undefined,
      );
      setBoq(response.data);
      setDecision(null);
      setDecisionReason("");
      toast({
        title: t(decision ? "procurement.success.approved" : "procurement.success.rejected"),
      });
    } catch (reason) {
      const message = uiError(reason);
      setFormError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const convertToContract = async () => {
    if (!boq || !contractId) return;
    setBusy(true);
    setFormError(null);
    try {
      const response = await adminApi.convertProjectBoqToContract(
        projectId,
        boq.id,
        contractId,
        boq.rowVersion,
      );
      setBoq(response.data);
      setContractOpen(false);
      toast({ title: t("boqWorkbook.contractConvert.done") });
    } catch (reason) {
      const problem = await boqWorkbookProblem(reason, t);
      setFormError("message" in problem ? problem.message : uiError(reason));
    } finally {
      setBusy(false);
    }
  };

  const dateTime = (value?: string | null) =>
    value
      ? formatDateTime(value, lang, DATE_TIME_2DIGIT)
      : t("procurement.boq.detail.notAvailable");
  const money = (value: number, valueCurrency: string) => formatMoney(value, valueCurrency);

  const closeForecastDialog = (staleRevisionId?: number) => {
    setForecastDialog(null);
    if (staleRevisionId === undefined) return;
    if (staleRevisionId === boqId) {
      void load();
    } else {
      navigate(`/admin/procurement-control/projects/${projectId}/boq/${staleRevisionId}`);
    }
  };

  if (loading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error || !project || !boq)
    return (
      <AdminLayout>
        <div>
          <PageError
            message={error ?? t("procurement.boq.detail.notFound")}
            onRetry={() => void load()}
          />
        </div>
      </AdminLayout>
    );

  const canRecordForecast = has(ADMIN_PERMS.procurementForecast);
  const canViewVariationOrders = has(ADMIN_PERMS.variationOrders);
  const forecastNumber = numberFormatter({ maximumFractionDigits: 6 });
  const renderForecast = (line: ProjectBoqLineResponse) => {
    const forecast = line.forecast;
    if (!forecast) return null;

    const { due, latest, over, applies } = forecast;
    const canRecord = canRecordForecast && applies;
    return (
      <div className="mt-2 max-w-sm space-y-2 text-sm [overflow-wrap:anywhere]">
        {due && (
          <StatusPill tone="warning" className="max-w-full whitespace-normal">
            {t(latest ? "procurement.boq.forecast.outdated" : "procurement.boq.forecast.needed")}
          </StatusPill>
        )}
        {applies && latest && (
          <div>
            <p className="font-medium tabular-nums">
              {t("procurement.boq.forecast.latest", {
                quantity: forecastNumber.format(latest.quantity),
                unit: latest.unit,
                total: forecastNumber.format(latest.usedQuantity + latest.quantity),
              })}
            </p>
            <p className="text-xs text-muted-foreground">
              {t("procurement.boq.forecast.recordedBy", {
                name: latest.recordedByName,
                date: dateTime(latest.createdAt),
              })}
            </p>
          </div>
        )}
        {over != null && (
          <InlineWarning
            message={t("procurement.boq.forecast.over", {
              quantity: forecastNumber.format(over),
              unit: line.unit,
            })}
            action={
              canViewVariationOrders && (
                <Button
                  asChild
                  size="sm"
                  variant="outline"
                  className="h-auto min-h-8 whitespace-normal"
                >
                  <Link to={`/admin/construction/variation-orders?projectId=${projectId}`}>
                    {t("procurement.boq.forecast.openVo")}
                  </Link>
                </Button>
              )
            }
          />
        )}
        {(latest || canRecord) && (
          <div className="flex flex-wrap gap-2">
            {latest && (
              <Button
                type="button"
                size="sm"
                variant="ghost"
                className="h-auto min-h-8 whitespace-normal"
                onClick={() => setForecastDialog({ line, record: false })}
              >
                {t("procurement.boq.forecast.history")}
              </Button>
            )}
            {canRecord && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                className="h-auto min-h-8 whitespace-normal"
                onClick={() => setForecastDialog({ line, record: true })}
              >
                {t("procurement.boq.forecast.record")}
              </Button>
            )}
          </div>
        )}
      </div>
    );
  };

  const editable =
    canManage && !boq.hasWorkbook && (boq.status === "Draft" || boq.status === "Rejected");
  // A BOQ uploaded in an input-price work package is submitted and decided in that package.
  const reviewedHere = !boq.sourceWorkPackageId;
  // An uploaded BOQ without a contract is a tender BOQ, so its lines are not material allowances.
  const tenderBoq = boq.hasWorkbook && !boq.upstreamContractId;
  // FR-045: a template that allows it is sent with unpriced lines after the submitter confirms.
  const unpricedCount = boq.allowsUnpricedSubmit
    ? boq.lines.filter((line) => line.priceMissing).length
    : 0;
  const sent = boq.status !== "Draft" && boq.status !== "Rejected";
  // The sheet cards give way to tabs when the lines come from two or more sheets.
  const tabbed = hasSheetTabs(
    boq.lines,
    (boq.sheets ?? []).map((sheet) => sheet.name),
  );
  const lifecycle = [
    {
      tone: "bg-muted-foreground",
      label: t("procurement.boq.history.created"),
      value: boq.createdAt,
    },
    { tone: "bg-info", label: t("procurement.boq.history.submitted"), value: boq.submittedAt },
    {
      tone: boq.status === "Rejected" ? "bg-danger" : "bg-success",
      label:
        boq.status === "Rejected"
          ? t("procurement.boq.history.rejected")
          : t("procurement.boq.history.approved"),
      value: boq.rejectedAt ?? boq.approvedAt,
    },
    {
      tone: "bg-muted-foreground",
      label: t("procurement.boq.history.updated"),
      value: [boq.createdAt, boq.submittedAt, boq.approvedAt, boq.rejectedAt].includes(
        boq.updatedAt,
      )
        ? null
        : boq.updatedAt,
    },
  ].filter((item) => item.value);

  return (
    <AdminLayout>
      <div className="min-w-0 space-y-5">
        <ControlBack
          to="/admin/procurement-control?tab=boq"
          label={t("procurement.boq.detail.context")}
          customer={project.customerName}
        />
        <header className="erp-surface overflow-hidden rounded-xl border border-border bg-card">
          <div className="flex flex-col gap-4 p-4 sm:p-5 lg:flex-row lg:items-center lg:justify-between">
            <div className="min-w-0 space-y-2">
              <div className="flex flex-wrap items-center gap-2">
                <h1 className="mr-1 text-xl font-semibold tracking-tight sm:text-2xl">
                  {t("procurement.boq.detail.title", { revision: boq.revisionNumber })}
                </h1>
                <Badge variant="outline" className={statusClass[boq.status] ?? ""}>
                  {t(`procurement.status.${boq.status}`)}
                </Badge>
                {boq.isFinal && (
                  <span className="inline-flex items-center gap-1 text-xs font-medium text-info-strong">
                    <CheckCircle2 className="h-4 w-4" aria-hidden />
                    {t("procurement.boq.final")}
                  </span>
                )}
              </div>
              <ControlProject code={project.code} name={project.name} />
              {sent && unpricedCount > 0 && (
                <p className="mt-1 text-sm text-warning-strong" data-testid="boq-unpriced-note">
                  {t("boqWorkbook.unpriced.approverNote", { count: groupNumber(unpricedCount) })}
                </p>
              )}
            </div>
            <div className="min-w-0 border-t pt-3 lg:max-w-sm lg:border-l lg:border-t-0 lg:pl-6 lg:pt-0 lg:text-right">
              <p className="text-xs font-medium text-muted-foreground">
                {t("procurement.field.total")}
              </p>
              <p
                data-testid="boq-revision-total"
                className="mt-1 break-words text-2xl font-semibold tabular-nums tracking-tight sm:text-3xl"
              >
                {boqTotalText(
                  boq.lines.length,
                  boq.costTotal,
                  t("boqWorkbook.totalNotEntered"),
                  (total) => money(total, boq.currency),
                )}
              </p>
            </div>
          </div>
          <div className="flex flex-wrap items-center justify-between gap-3 border-t bg-workspace/50 px-4 py-3 sm:px-5">
            <dl
              aria-label={t("procurement.boq.detail.overview")}
              className="flex flex-wrap gap-x-8 gap-y-3"
            >
              <Datum
                label={t("procurement.field.preparedBy")}
                value={boq.preparedByName || t("procurement.boq.detail.notAvailable")}
              />
              <Datum
                label={t("procurement.boq.detail.lastUpdated")}
                value={dateTime(boq.updatedAt)}
              />
              {canReadContracts && boq.upstreamContractNumber && (
                <Datum
                  label={t("procurement.field.upstreamContract")}
                  value={boq.upstreamContractNumber}
                />
              )}
            </dl>
            <div className="flex flex-wrap gap-2 empty:hidden">
              {editable && (
                <Button variant="outline" onClick={openEdit}>
                  <Edit3 className="mr-2 h-4 w-4" />
                  {t("common.edit")}
                </Button>
              )}
              {canManage &&
                reviewedHere &&
                (boq.status === "Draft" || boq.status === "Rejected") && (
                  <Button
                    onClick={() => {
                      if (unpricedCount === 0) return void submit();
                      setUnpricedAck(false);
                      setUnpricedOpen(true);
                    }}
                    disabled={busy}
                  >
                    <Send className="mr-2 h-4 w-4" />
                    {t("procurement.action.submit")}
                  </Button>
                )}
              {canApprove && boq.status === "TenderApproved" && (
                <Button
                  onClick={() => {
                    setFormError(null);
                    setContractId(upstreamContracts.length === 1 ? upstreamContracts[0].id : 0);
                    setContractOpen(true);
                  }}
                  disabled={busy}
                  data-testid="boq-contract-convert"
                >
                  <FileSignature className="mr-2 h-4 w-4" />
                  {t("boqWorkbook.contractConvert.action")}
                </Button>
              )}
              {canApprove &&
                (boq.canDecide || onBehalfOf("BoqRevision", boq.id)) &&
                reviewedHere &&
                boq.status === "Submitted" && (
                  <>
                    <OnBehalfBadge name={onBehalfOf("BoqRevision", boq.id)} />
                    <Button
                      onClick={() => {
                        setFormError(null);
                        setDecisionReason("");
                        setDecision(true);
                      }}
                      disabled={busy}
                    >
                      <Check className="mr-2 h-4 w-4" />
                      {t("procurement.action.approve")}
                    </Button>
                    <Button
                      variant="destructiveOutline"
                      onClick={() => {
                        setFormError(null);
                        setDecisionReason("");
                        setDecision(false);
                      }}
                      disabled={busy}
                    >
                      <X className="mr-2 h-4 w-4" />
                      {t("procurement.action.reject")}
                    </Button>
                  </>
                )}
            </div>
          </div>
        </header>

        {boq.hasWorkbook && (
          <section
            aria-labelledby="boq-sheets-heading"
            className={tabbed ? "space-y-2" : "space-y-3 border-b pb-6"}
            data-testid="boq-workbook-sheets"
          >
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div>
                <h2
                  id="boq-sheets-heading"
                  className={tabbed ? "sr-only" : "flex items-center gap-2 text-lg font-semibold"}
                >
                  {t("boqWorkbook.sheetsTitle")}
                  {!tabbed && <InfoTip>{t("boqWorkbook.sheetsHint")}</InfoTip>}
                </h2>
                {boq.sourceFileName && (
                  <p className="mt-1 break-all text-xs text-muted-foreground">
                    {t("boqWorkbook.sourceFile", { file: boq.sourceFileName })}
                  </p>
                )}
              </div>
              <Button
                variant="outline"
                data-testid="boq-workbook-download"
                onClick={() => void downloadWorkbook()}
                disabled={busy}
              >
                <Download className="mr-2 h-4 w-4" />
                {t("boqWorkbook.downloadWorkbook")}
              </Button>
            </div>
            {!tabbed && (
              <ul className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                {(boq.sheets ?? []).map((sheet) => (
                  <li key={sheet.name} className="rounded-lg border p-3 text-sm">
                    <p className="break-words font-medium">{sheet.name}</p>
                    <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
                      <dt className="text-muted-foreground">{t("boqWorkbook.items")}</dt>
                      <dd className="text-right tabular-nums">{groupNumber(sheet.itemCount)}</dd>
                      <dt className="text-muted-foreground">{t("boqWorkbook.missingPrices")}</dt>
                      <dd className="text-right tabular-nums">
                        {groupNumber(sheet.missingPriceCount)}
                      </dd>
                      <dt className="text-muted-foreground">{t("boqWorkbook.total")}</dt>
                      <dd className="text-right font-semibold tabular-nums">
                        {money(sheet.total, boq.currency)}
                      </dd>
                    </dl>
                  </li>
                ))}
              </ul>
            )}
            {(boq.status === "Draft" || boq.status === "Rejected") && (
              <p className="text-xs text-muted-foreground">{t("boqWorkbook.readOnlyHint")}</p>
            )}
          </section>
        )}

        <section
          aria-labelledby="boq-lines-heading"
          className="erp-surface min-w-0 overflow-hidden rounded-xl border bg-card"
        >
          <BoqLinesView
            key={boq.id}
            title={
              <h2 id="boq-lines-heading" className="flex items-center gap-2 text-lg font-semibold">
                {t(
                  tenderBoq ? "boqWorkbook.tenderLinesTitle" : "procurement.boq.detail.linesTitle",
                )}
                <InfoTip>
                  {t(
                    tenderBoq
                      ? "boqWorkbook.tenderLinesHint"
                      : "procurement.boq.detail.linesDescription",
                  )}
                </InfoTip>
              </h2>
            }
            revisionTotal={boq.costTotal}
            lines={boq.lines}
            sheetOrder={(boq.sheets ?? []).map((sheet) => sheet.name)}
            currency={boq.currency}
            renderForecast={renderForecast}
          />
        </section>

        <div className="grid min-w-0 gap-5 lg:grid-cols-2">
          <section
            aria-labelledby="boq-context-heading"
            className="erp-surface min-w-0 space-y-3 rounded-xl border bg-card p-4 sm:p-5"
          >
            <h2
              id="boq-context-heading"
              className="flex items-center gap-2 text-base font-semibold"
            >
              <FolderOpen className="h-5 w-5 text-info-strong" aria-hidden />
              {t("procurement.boq.detail.businessContext")}
            </h2>
            <h3 className="text-sm font-semibold">
              {t("procurement.boq.detail.contracts", { count: project.contractCount })}
            </h3>
            {!canReadContracts ? (
              project.contractCount > 0 ? (
                <p className="text-sm text-muted-foreground">
                  {t("operationalProjects.cancel.hiddenContracts", {
                    count: project.contractCount,
                  })}
                </p>
              ) : (
                <HiddenProjectRecords kind="contracts" />
              )
            ) : project.contracts.length === 0 ? (
              <p className="text-sm text-muted-foreground">
                {t("procurement.boq.detail.noContracts")}
              </p>
            ) : (
              <ul className="divide-y border-y text-sm">
                {project.contracts.map((contract) => (
                  <li
                    key={contract.id}
                    className="flex flex-wrap items-center justify-between gap-2 py-3"
                  >
                    <Link
                      className="font-medium text-primary hover:underline"
                      to={`/admin/contracts/${contract.id}`}
                    >
                      {contract.contractNumber}
                    </Link>
                    <span className="text-muted-foreground">
                      {contract.vendorName ?? project.customerName}
                    </span>
                    <Badge variant="outline" className={contractStatusClass[contract.status]}>
                      {t(`contracts.status.${contract.status}`)}
                    </Badge>
                  </li>
                ))}
              </ul>
            )}
            <section aria-labelledby="boq-source-heading" className="space-y-2 border-t pt-3">
              <h3 id="boq-source-heading" className="text-sm font-semibold">
                {t("procurement.boq.detail.sources")}
              </h3>
              {!boq.sourceTenderEstimateRevisionId && !boq.sourceContractAppendixId ? (
                <p className="text-sm text-muted-foreground">
                  {t("procurement.boq.detail.noSources")}
                </p>
              ) : (
                <ul className="grid gap-2 text-sm sm:grid-cols-2">
                  {boq.sourceTenderEstimateRevisionId && (
                    <li>{t("procurement.boq.detail.tenderEstimate")}</li>
                  )}
                  {boq.sourceContractAppendixId && (
                    <li>{t("procurement.boq.detail.contractAppendix")}</li>
                  )}
                </ul>
              )}
            </section>
          </section>

          <section
            aria-labelledby="boq-history-heading"
            className="erp-surface min-w-0 space-y-3 rounded-xl border bg-card p-4 sm:p-5"
          >
            <h2
              id="boq-history-heading"
              className="flex items-center gap-2 text-base font-semibold"
            >
              <History className="h-5 w-5 text-info-strong" aria-hidden />
              {t("procurement.boq.detail.history")}
            </h2>
            <ol className="pl-1">
              {lifecycle.map((item) => (
                <li
                  key={item.label}
                  className="relative border-l pl-4 pb-4 last:border-transparent last:pb-0"
                >
                  <span
                    aria-hidden
                    className={`absolute -left-1 top-1.5 h-2 w-2 rounded-full ring-4 ring-card ${item.tone}`}
                  />
                  <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-1">
                    <p className="text-sm font-medium">{item.label}</p>
                    <p className="text-sm text-muted-foreground">{dateTime(item.value)}</p>
                  </div>
                </li>
              ))}
            </ol>
            <DelegatedDecisionHistory
              source="BoqRevision"
              recordId={boq.id}
              version={boq.rowVersion}
            />
            {boq.decisionReason && (
              <div className="border-l-2 border-danger/40 pl-3">
                <p className="text-xs font-medium text-muted-foreground">
                  {t("procurement.field.decisionReason")}
                </p>
                <p className="text-sm">{boq.decisionReason}</p>
              </div>
            )}
          </section>
        </div>
      </div>

      {forecastDialog?.line.forecast && (
        <BoqForecastDialog
          projectId={projectId}
          line={forecastDialog.line}
          used={forecastDialog.line.forecast.used}
          canRecord={
            forecastDialog.record && canRecordForecast && forecastDialog.line.forecast.applies
          }
          onSaved={(forecast) => {
            const lineId = forecastDialog.line.id;
            setBoq((current) =>
              current?.id === boq.id
                ? {
                    ...current,
                    lines: current.lines.map((line) =>
                      line.id === lineId ? { ...line, forecast } : line,
                    ),
                  }
                : current,
            );
          }}
          onClose={closeForecastDialog}
        />
      )}

      <Dialog
        open={editOpen}
        onOpenChange={(open) => {
          if (!busy) setEditOpen(open);
        }}
      >
        <DialogContent className="max-h-[92vh] w-[95vw] max-w-5xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {t("procurement.boq.edit.title", { revision: boq.revisionNumber })}
            </DialogTitle>
            <DialogDescription>{t("procurement.boq.edit.description")}</DialogDescription>
          </DialogHeader>
          <BoqForm
            upstreamContractId={upstreamContractId}
            setUpstreamContractId={setUpstreamContractId}
            upstreamContracts={upstreamContracts}
            currency={currency}
            lines={lines}
            setLines={setLines}
            t={t}
          />
          {formError && (
            <p className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter className="sticky bottom-0 z-10 border-t bg-card py-2">
            <Button variant="outline" onClick={() => setEditOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void save()} disabled={busy}>
              {busy ? t("common.saving") : t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={unpricedOpen}
        onOpenChange={(open) => {
          if (!busy) setUnpricedOpen(open);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("boqWorkbook.unpriced.confirmTitle")}</DialogTitle>
            <DialogDescription>
              {t("boqWorkbook.unpriced.confirmBody", { count: groupNumber(unpricedCount) })}
            </DialogDescription>
          </DialogHeader>
          <div className="flex items-start gap-2">
            <Checkbox
              id="boq-unpriced-ack"
              checked={unpricedAck}
              onCheckedChange={(checked) => setUnpricedAck(checked === true)}
              data-testid="boq-unpriced-ack"
            />
            <Label htmlFor="boq-unpriced-ack" className="text-sm leading-snug">
              {t("boqWorkbook.unpriced.confirmCheck")}
            </Label>
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setUnpricedOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void submit(true)}
              disabled={busy || !unpricedAck}
              data-testid="boq-unpriced-confirm"
            >
              {t("procurement.action.submit")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={contractOpen}
        onOpenChange={(open) => {
          if (!busy) setContractOpen(open);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("boqWorkbook.contractConvert.title")}</DialogTitle>
            <DialogDescription>{t("boqWorkbook.contractConvert.hint")}</DialogDescription>
          </DialogHeader>
          {upstreamContracts.length === 0 ? (
            <p className="rounded-md border border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong">
              {t(
                canReadContracts
                  ? "boqWorkbook.contractConvert.noContract"
                  : "boqWorkbook.contractConvert.noAccess",
              )}
            </p>
          ) : (
            <div className="space-y-2">
              <Label htmlFor="boq-contract-convert-contract">
                {t("procurement.field.upstreamContract")}
              </Label>
              <Select
                value={contractId ? String(contractId) : ""}
                onValueChange={(value) => setContractId(Number(value))}
              >
                <SelectTrigger id="boq-contract-convert-contract">
                  <SelectValue placeholder={t("procurement.boq.selectSignedContract")} />
                </SelectTrigger>
                <SelectContent>
                  {upstreamContracts.map((contract) => (
                    <SelectItem key={contract.id} value={String(contract.id)}>
                      {contract.contractNumber}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          )}
          {formError && (
            <p className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setContractOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void convertToContract()}
              disabled={busy || !contractId}
              data-testid="boq-contract-convert-confirm"
            >
              {t("boqWorkbook.contractConvert.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={decision != null}
        onOpenChange={(open) => {
          if (!open && !busy) setDecision(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(
                decision ? "procurement.decision.approveTitle" : "procurement.decision.rejectTitle",
              )}
            </DialogTitle>
            <DialogDescription>{t("procurement.decision.description")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="boq-decision-reason">
              {t("procurement.field.decisionReason")}
              {decision === false && <span aria-hidden> *</span>}
            </Label>
            <Textarea
              id="boq-decision-reason"
              required={decision === false}
              aria-invalid={!!formError}
              aria-describedby={formError ? "boq-decision-error" : undefined}
              maxLength={2000}
              value={decisionReason}
              onChange={(event) => setDecisionReason(event.target.value)}
              placeholder={t("procurement.decision.reasonPlaceholder")}
            />
          </div>
          {formError && (
            <p id="boq-decision-error" className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDecision(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              variant={decision ? "default" : "destructive"}
              onClick={() => void decide()}
              disabled={busy}
            >
              {t(decision ? "procurement.action.approve" : "procurement.action.reject")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

const Datum = ({ label, value }: { label: string; value: string }) => (
  <div className="min-w-0">
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className="mt-1 break-words text-sm font-medium">{value}</dd>
  </div>
);

type Translate = (key: string, params?: Record<string, string | number>) => string;

const BoqForm = ({
  upstreamContractId,
  setUpstreamContractId,
  upstreamContracts,
  currency,
  lines,
  setLines,
  t,
}: {
  upstreamContractId: number;
  setUpstreamContractId: (value: number) => void;
  upstreamContracts: ContractResponse[];
  currency: string;
  lines: BoqLineDraft[];
  setLines: React.Dispatch<React.SetStateAction<BoqLineDraft[]>>;
  t: Translate;
}) => (
  <div className="space-y-4">
    <div className="grid gap-3 sm:grid-cols-2">
      <FieldScope className="space-y-2">
        <Label>
          {t("procurement.field.upstreamContract")} <span aria-hidden>*</span>
        </Label>
        <Select
          required
          value={upstreamContractId ? String(upstreamContractId) : ""}
          onValueChange={(value) => setUpstreamContractId(Number(value))}
        >
          <SelectTrigger>
            <SelectValue placeholder={t("procurement.boq.selectSignedContract")} />
          </SelectTrigger>
          <SelectContent>
            {upstreamContracts.map((contract) => (
              <SelectItem key={contract.id} value={String(contract.id)}>
                {contract.contractNumber}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      </FieldScope>
      <div className="space-y-2">
        <Label htmlFor="boq-edit-currency">{t("procurement.field.currency")}</Label>
        <p id="boq-edit-currency" className="pt-2 text-sm font-medium">
          {currency}
        </p>
      </div>
    </div>
    <div className="space-y-3">
      <div className="flex items-center justify-between">
        <span>{t("procurement.field.lines")}</span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => setLines((current) => [...current, emptyLine()])}
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("procurement.action.addLine")}
        </Button>
      </div>
      {lines.map((line, index) => (
        <div
          className="grid gap-3 border-t pt-3 sm:grid-cols-2 xl:grid-cols-[minmax(0,1fr)_minmax(0,2fr)_minmax(0,1fr)_minmax(0,1fr)_minmax(0,1fr)_auto]"
          key={line.draftId}
        >
          <div>
            <Label htmlFor={`boq-edit-code-${index}`}>
              {t("procurement.field.itemCode")} <span aria-hidden>*</span>
            </Label>
            <Input
              id={`boq-edit-code-${index}`}
              required
              maxLength={80}
              value={line.itemCode}
              onChange={(event) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index ? { ...item, itemCode: event.target.value } : item,
                  ),
                )
              }
            />
          </div>
          <div>
            <Label htmlFor={`boq-edit-description-${index}`}>
              {t("procurement.field.description")} <span aria-hidden>*</span>
            </Label>
            <Input
              id={`boq-edit-description-${index}`}
              required
              maxLength={500}
              value={line.description}
              onChange={(event) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index ? { ...item, description: event.target.value } : item,
                  ),
                )
              }
            />
          </div>
          <div>
            <Label htmlFor={`boq-edit-unit-${index}`}>
              {t("procurement.field.unit")} <span aria-hidden>*</span>
            </Label>
            <Input
              id={`boq-edit-unit-${index}`}
              required
              maxLength={50}
              value={line.unit}
              onChange={(event) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index ? { ...item, unit: event.target.value } : item,
                  ),
                )
              }
            />
          </div>
          <div>
            <Label htmlFor={`boq-edit-quantity-${index}`}>
              {t("procurement.field.quantity")} <span aria-hidden>*</span>
            </Label>
            <Input
              id={`boq-edit-quantity-${index}`}
              required
              type="number"
              min={0}
              step="any"
              value={line.approvedQuantity}
              onChange={(event) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index
                      ? { ...item, approvedQuantity: Number(event.target.value) }
                      : item,
                  ),
                )
              }
            />
          </div>
          <div>
            <Label htmlFor={`boq-edit-price-${index}`}>
              {t("procurement.field.budgetPrice")} <span aria-hidden>*</span>
            </Label>
            <Input
              id={`boq-edit-price-${index}`}
              required
              type="number"
              min={0}
              step="any"
              value={line.budgetUnitPrice}
              onChange={(event) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index
                      ? { ...item, budgetUnitPrice: Number(event.target.value) }
                      : item,
                  ),
                )
              }
            />
          </div>
          <div className="self-end">
            <Button
              type="button"
              variant="ghost"
              size="icon"
              aria-label={t("procurement.action.removeLine")}
              title={t("procurement.action.removeLine")}
              disabled={lines.length === 1}
              onClick={() =>
                setLines((current) => current.filter((_, itemIndex) => itemIndex !== index))
              }
            >
              <Trash2 className="h-4 w-4 text-destructive" />
            </Button>
          </div>
        </div>
      ))}
    </div>
  </div>
);

export default BoqRevisionDetailPage;
