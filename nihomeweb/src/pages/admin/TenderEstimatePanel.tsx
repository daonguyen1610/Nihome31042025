import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  CheckCircle2,
  Download,
  FileSpreadsheet,
  Loader2,
  Send,
  Upload,
  XCircle,
} from "lucide-react";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { TENDER_STATUS_STYLES } from "@/lib/crmStatusStyles";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { formatMoney } from "@/lib/displaySettings";
import {
  adminApi,
  type CsvImportError,
  type TenderEstimateRevisionResponse,
  type TenderResponse,
  type TenderReadinessResponse,
  type TenderStatus,
} from "@/services/adminApi";
import { isTenderChecklistEvidenceReady } from "./tenderChecklist";
import { randomId } from "@/lib/randomId";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

type Props = {
  tender: TenderResponse;
  canManage: boolean;
  canSubmit: boolean;
  canMarkResult: boolean;
  canApprove: boolean;
  planReady: boolean;
  financeReady: boolean;
  onTenderChanged: (tender: TenderResponse) => void;
  /** Tells the page whether an approved estimate exists, for the readiness list. */
  onApprovedChange?: (approved: boolean) => void;
};

const estimateStatusTone: Record<TenderEstimateRevisionResponse["status"], StatusTone> = {
  Draft: "neutral",
  Submitted: "info",
  Approved: "success",
  Rejected: "danger",
};

const saveBlob = (blob: Blob, fileName: string) => {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = fileName;
  anchor.click();
  URL.revokeObjectURL(url);
};

const importErrorsFrom = (error: unknown): CsvImportError[] => {
  const response = (error as { response?: { data?: { errors?: CsvImportError[] } } }).response;
  return Array.isArray(response?.data?.errors) ? response.data.errors : [];
};

export default function TenderEstimatePanel({
  tender,
  canManage,
  canSubmit,
  canMarkResult,
  canApprove,
  planReady,
  financeReady,
  onTenderChanged,
  onApprovedChange,
}: Props) {
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const fileRef = useRef<HTMLInputElement>(null);
  const [revisions, setRevisions] = useState<TenderEstimateRevisionResponse[]>([]);
  const [selectedId, setSelectedId] = useState<number | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [decisionNote, setDecisionNote] = useState("");
  const [importErrors, setImportErrors] = useState<CsvImportError[]>([]);
  const [readiness, setReadiness] = useState<TenderReadinessResponse | null>(null);
  const [submitOpen, setSubmitOpen] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [submissionChannel, setSubmissionChannel] = useState("");
  const [receiptReference, setReceiptReference] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const [{ data }, readinessResponse] = await Promise.all([
        adminApi.listTenderEstimates(tender.id),
        adminApi.getTenderReadiness(tender.id),
      ]);
      setRevisions(data);
      onApprovedChange?.(data.some((revision) => revision.status === "Approved"));
      setReadiness(readinessResponse.data);
      setSelectedId((current) =>
        current && data.some((revision) => revision.id === current)
          ? current
          : (data[0]?.id ?? null),
      );
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setLoading(false);
    }
  }, [tender.id, toast, t, uiError, onApprovedChange]);

  useEffect(() => {
    void load();
  }, [load]);

  const selected = useMemo(
    () => revisions.find((revision) => revision.id === selectedId) ?? null,
    [revisions, selectedId],
  );
  const approved = revisions.some((revision) => revision.status === "Approved");
  const checklistReady = isTenderChecklistEvidenceReady(tender);
  const canSubmitTender =
    (tender.status === "Preparing" || tender.status === "Submitted") &&
    readiness?.canSubmit === true;
  const terminal = ["Won", "Lost", "Cancelled"].includes(tender.status);

  const money = (value: number, currency: string) => formatMoney(value, currency);

  const downloadTemplate = async () => {
    setBusy(true);
    try {
      saveBlob(
        (await adminApi.downloadTenderEstimateTemplate(tender.id)).data,
        "tender-estimate-template.csv",
      );
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setBusy(false);
    }
  };

  const importFile = async (file?: File) => {
    if (!file) return;
    setBusy(true);
    setImportErrors([]);
    try {
      await adminApi.importTenderEstimate(tender.id, file);
      toast({ title: t("tenders.estimate.imported") });
      await load();
    } catch (error) {
      const errors = importErrorsFrom(error);
      setImportErrors(errors);
      if (errors.length === 0) {
        toast({
          title: t("common.error"),
          description: uiError(error),
          variant: "destructive",
        });
      }
    } finally {
      setBusy(false);
      if (fileRef.current) fileRef.current.value = "";
    }
  };

  const decide = async (action: "submit" | "approve" | "reject") => {
    if (!selected) return;
    setBusy(true);
    try {
      if (action === "submit")
        await adminApi.submitTenderEstimate(tender.id, selected.id, decisionNote.trim() || null);
      if (action === "approve")
        await adminApi.approveTenderEstimate(tender.id, selected.id, decisionNote.trim() || null);
      if (action === "reject")
        await adminApi.rejectTenderEstimate(tender.id, selected.id, decisionNote.trim() || null);
      setDecisionNote("");
      toast({ title: t(`tenders.estimate.${action}Success`) });
      await load();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setBusy(false);
    }
  };

  const transition = async (status: TenderStatus) => {
    setBusy(true);
    try {
      const { data } = await adminApi.transitionTender(tender.id, {
        status,
        note: decisionNote.trim() || null,
      });
      onTenderChanged(data);
      setDecisionNote("");
      toast({ title: t("tenders.lifecycle.updated") });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setBusy(false);
    }
  };

  const submitTender = async () => {
    if (busy || !submissionChannel.trim()) return;
    setSubmitError(null);
    setBusy(true);
    try {
      const { data } = await adminApi.submitTender(
        tender.id,
        {
          submissionChannel: submissionChannel.trim(),
          receiptReference: receiptReference.trim() || null,
          note: decisionNote.trim() || null,
          rowVersion: tender.rowVersion,
        },
        randomId(),
      );
      onTenderChanged(data);
      setSubmitOpen(false);
      setSubmissionChannel("");
      setReceiptReference("");
      setDecisionNote("");
      toast({ title: t("tenders.lifecycle.submitSuccess") });
      await load();
    } catch (error) {
      setSubmitError(uiError(error));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="space-y-4">
      <section className="rounded-lg border bg-card p-4 " data-testid="tender-lifecycle">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-semibold">{t("tenders.lifecycle.title")}</h2>
            <p className="mt-1 text-sm text-muted-foreground">
              {t(`tenders.lifecycle.help.${tender.status}`)}
            </p>
          </div>
          <Badge variant="outline" className={TENDER_STATUS_STYLES[tender.status]}>
            {t(`tenders.status.${tender.status}`)}
          </Badge>
        </div>
        {(tender.status === "Preparing" || tender.status === "Submitted") && (
          <div className="mt-3 grid gap-2 sm:grid-cols-2">
            <div
              className={`rounded-md border p-3 text-sm ${checklistReady ? "border-success/30 bg-success-soft" : "border-warning/40 bg-warning-soft"}`}
            >
              {checklistReady ? (
                <CheckCircle2 className="mr-2 inline h-4 w-4" />
              ) : (
                <XCircle className="mr-2 inline h-4 w-4" />
              )}
              {checklistReady
                ? t("tenders.lifecycle.checklistEvidenceReady")
                : t("tenders.lifecycle.checklistEvidenceGate").replace(
                    "{percent}",
                    String(tender.checklistCompletionPercent),
                  )}
            </div>
            <div
              className={`rounded-md border p-3 text-sm ${approved ? "border-success/30 bg-success-soft" : "border-warning/40 bg-warning-soft"}`}
            >
              {approved ? (
                <CheckCircle2 className="mr-2 inline h-4 w-4" />
              ) : (
                <XCircle className="mr-2 inline h-4 w-4" />
              )}
              {approved
                ? t("tenders.lifecycle.estimateApproved")
                : t("tenders.lifecycle.estimateGate")}
            </div>
            <div
              className={`rounded-md border p-3 text-sm ${planReady ? "border-success/30 bg-success-soft" : "border-warning/40 bg-warning-soft"}`}
            >
              {planReady ? (
                <CheckCircle2 className="mr-2 inline h-4 w-4" />
              ) : (
                <XCircle className="mr-2 inline h-4 w-4" />
              )}
              {planReady ? t("tenders.lifecycle.planReady") : t("tenders.lifecycle.planGate")}
            </div>
            <div
              className={`rounded-md border p-3 text-sm ${financeReady ? "border-success/30 bg-success-soft" : "border-warning/40 bg-warning-soft"}`}
            >
              {financeReady ? (
                <CheckCircle2 className="mr-2 inline h-4 w-4" />
              ) : (
                <XCircle className="mr-2 inline h-4 w-4" />
              )}
              {financeReady
                ? t("tenders.lifecycle.financeReady")
                : t("tenders.lifecycle.financeGate")}
            </div>
          </div>
        )}
        {readiness && readiness.blockers.length > 0 ? (
          <div
            className="mt-3 rounded-md border border-warning/40 bg-warning-soft p-3"
            data-testid="tender-readiness-blockers"
          >
            <div className="text-sm font-medium text-warning-strong">
              {t("tenders.lifecycle.blockersTitle")}
            </div>
            <ul className="mt-2 list-disc space-y-1 pl-5 text-sm text-warning-strong">
              {readiness.blockers.map((blocker) => (
                <li key={`${blocker.code}-${blocker.message}`}>{blocker.message}</li>
              ))}
            </ul>
          </div>
        ) : null}
        {!terminal && (canSubmit || canMarkResult) && (
          <div className="mt-3 flex flex-wrap gap-2">
            {(tender.status === "Preparing" || tender.status === "Submitted") && canSubmit && (
              <Button
                data-testid="tender-submit"
                disabled={busy || !canSubmitTender}
                onClick={() => {
                  setSubmitError(null);
                  setSubmitOpen(true);
                }}
              >
                <Send className="mr-2 h-4 w-4" />
                {t(
                  tender.status === "Submitted"
                    ? "tenders.lifecycle.resubmit"
                    : "tenders.lifecycle.submit",
                )}
              </Button>
            )}
            {canMarkResult && (
              <Button
                data-testid="tender-cancel"
                variant="outline"
                disabled={busy}
                onClick={() => void transition("Cancelled")}
              >
                <XCircle className="mr-2 h-4 w-4" />
                {t("tenders.lifecycle.cancel")}
              </Button>
            )}
          </div>
        )}
      </section>

      <Dialog open={submitOpen} onOpenChange={(open) => !busy && setSubmitOpen(open)}>
        <DialogContent className="w-[calc(100vw-2rem)] max-w-lg">
          <DialogHeader>
            <DialogTitle>{t("tenders.lifecycle.submitDialogTitle")}</DialogTitle>
            <DialogDescription>{t("tenders.lifecycle.submitDialogHint")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            <FieldScope className="space-y-1">
              <Label>
                {t("tenders.lifecycle.submissionChannel")} <span aria-hidden>*</span>
              </Label>
              <Input
                value={submissionChannel}
                onChange={(event) => setSubmissionChannel(event.target.value)}
                maxLength={80}
                required
              />
            </FieldScope>
            <FieldScope className="space-y-1">
              <Label>{t("tenders.lifecycle.receiptReference")}</Label>
              <Input
                value={receiptReference}
                onChange={(event) => setReceiptReference(event.target.value)}
                maxLength={200}
              />
            </FieldScope>
          </div>
          {submitError && (
            <p role="alert" className="text-sm text-destructive">
              {submitError}
            </p>
          )}
          <DialogFooter className="sticky bottom-0 z-10 border-t bg-card py-2">
            <Button variant="outline" onClick={() => setSubmitOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="tender-submit-confirm"
              onClick={() => void submitTender()}
              disabled={busy || !submissionChannel.trim()}
            >
              {busy && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
              {t("tenders.lifecycle.submit")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <section
        className="min-w-0 rounded-lg border bg-card p-3 sm:p-4"
        data-testid="tender-estimates"
      >
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="font-semibold flex items-center gap-2">
              {t("tenders.estimate.title")}
              <InfoTip>{t("tenders.estimate.hint")}</InfoTip>
            </h2>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              variant="outline"
              size="sm"
              disabled={busy}
              onClick={() => void downloadTemplate()}
            >
              <Download className="mr-2 h-4 w-4" />
              {t("tenders.estimate.downloadTemplate")}
            </Button>
            {canManage && tender.status === "Preparing" && (
              <>
                <input
                  ref={fileRef}
                  className="hidden"
                  type="file"
                  accept=".csv,text/csv"
                  onChange={(event) => void importFile(event.target.files?.[0])}
                />
                <Button size="sm" disabled={busy} onClick={() => fileRef.current?.click()}>
                  <Upload className="mr-2 h-4 w-4" />
                  {t("tenders.estimate.import")}
                </Button>
              </>
            )}
          </div>
        </div>

        {canManage && tender.status === "Preparing" && (
          <p className="mt-2 text-sm text-muted-foreground">
            {t("tenders.estimate.csvFileRequirements")}
          </p>
        )}

        {importErrors.length > 0 && (
          <div
            className="mt-3 rounded-md border border-destructive/20 bg-destructive/10 p-3"
            role="alert"
          >
            <p className="font-medium text-danger-strong">{t("tenders.estimate.importErrors")}</p>
            <ul className="mt-1 space-y-1 text-sm text-destructive">
              {importErrors.map((error, index) => (
                <li key={`${error.row}-${error.column}-${index}`}>
                  {t("tenders.estimate.errorLocation")
                    .replace("{row}", groupNumber(error.row) || "—")
                    .replace("{column}", groupNumber(error.column) || "—")}
                  : {error.message}
                </li>
              ))}
            </ul>
          </div>
        )}

        {loading ? (
          <div className="mt-4 flex items-center gap-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" />
            {t("common.loading")}
          </div>
        ) : revisions.length === 0 ? (
          <div className="mt-4 rounded-md border border-dashed p-6 text-center text-sm text-muted-foreground">
            <FileSpreadsheet className="mx-auto mb-2 h-6 w-6" />
            {t("tenders.estimate.empty")}
          </div>
        ) : (
          <div className="mt-4 grid gap-4 lg:grid-cols-[15rem_minmax(0,1fr)]">
            <div className="grid min-w-0 gap-2 sm:grid-cols-2 lg:block lg:space-y-2">
              {revisions.map((revision) => (
                <button
                  key={revision.id}
                  type="button"
                  onClick={() => setSelectedId(revision.id)}
                  className={`min-w-0 rounded-md border p-3 text-left lg:w-full ${revision.id === selectedId ? "border-primary bg-primary/5" : "hover:bg-muted/40"}`}
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-medium">
                      {t("tenders.estimate.revision").replace(
                        "{version}",
                        String(revision.versionNumber),
                      )}
                    </span>
                    <StatusPill tone={estimateStatusTone[revision.status]}>
                      {t(`tenders.estimate.status.${revision.status}`)}
                    </StatusPill>
                  </div>
                  <p className="mt-1 truncate text-xs text-muted-foreground">
                    {revision.sourceFileName}
                  </p>
                </button>
              ))}
            </div>
            {selected && (
              <div className="min-w-0 space-y-3">
                <div className="grid gap-2 sm:grid-cols-2 xl:grid-cols-4">
                  {(["costSubtotal", "bidSubtotal", "vatAmount", "grandBidTotal"] as const).map(
                    (field) => (
                      <div key={field} className="rounded-md bg-muted/40 p-3">
                        <div className="text-xs text-muted-foreground">
                          {t(`tenders.estimate.${field}`)}
                        </div>
                        <div className="mt-1 font-semibold tabular-nums">
                          {money(selected[field], selected.currency)}
                        </div>
                      </div>
                    ),
                  )}
                </div>
                <div
                  className="@container min-w-0 max-w-full overflow-hidden rounded-md border"
                  data-testid="tender-estimate-lines-scroll"
                >
                  <table
                    role="table"
                    className="block w-full text-sm [overflow-wrap:anywhere] @[48rem]:table @[48rem]:table-fixed"
                  >
                    <thead
                      role="rowgroup"
                      className="sr-only bg-muted/50 @[48rem]:not-sr-only @[48rem]:table-header-group"
                    >
                      <tr role="row">
                        {[
                          "code",
                          "description",
                          "unit",
                          "quantity",
                          "unitCost",
                          "bidUnitPrice",
                          "bidAmount",
                        ].map((key) => (
                          <th
                            role="columnheader"
                            scope="col"
                            key={key}
                            className="px-2 py-2 text-left text-xs"
                          >
                            {t(`tenders.estimate.line.${key}`)}
                          </th>
                        ))}
                      </tr>
                    </thead>
                    <tbody role="rowgroup" className="block divide-y @[48rem]:table-row-group">
                      {selected.lines.map((line) => (
                        <tr
                          role="row"
                          key={line.id}
                          className="block p-3 @[48rem]:table-row @[48rem]:p-0"
                        >
                          <td
                            role="cell"
                            className="block font-mono text-xs @[48rem]:table-cell @[48rem]:p-2"
                          >
                            {line.itemCode}
                          </td>
                          <td
                            role="cell"
                            className="mb-2 block font-medium @[48rem]:mb-0 @[48rem]:table-cell @[48rem]:p-2 @[48rem]:font-normal"
                          >
                            {line.description}
                          </td>
                          {(
                            [
                              ["unit", line.unit],
                              ["quantity", groupNumber(line.quantity)],
                              ["unitCost", money(line.unitCost, selected.currency)],
                              ["bidUnitPrice", money(line.bidUnitPrice, selected.currency)],
                              ["bidAmount", money(line.bidAmount, selected.currency)],
                            ] as const
                          ).map(([label, value]) => (
                            <td
                              role="cell"
                              key={label}
                              className="grid grid-cols-[minmax(0,1fr)_minmax(0,1fr)] gap-x-3 py-0.5 @[48rem]:table-cell @[48rem]:p-2"
                            >
                              <span aria-hidden className="text-muted-foreground @[48rem]:hidden">
                                {t(`tenders.estimate.line.${label}`)}
                              </span>
                              <span className="block text-right tabular-nums">{value}</span>
                            </td>
                          ))}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                {((canManage && selected.status === "Draft") ||
                  (canApprove && selected.status === "Submitted")) && (
                  <div className="rounded-md border p-3">
                    <Textarea
                      aria-label={t("a11yUi.reason")}
                      value={decisionNote}
                      onChange={(event) => setDecisionNote(event.target.value)}
                      maxLength={2000}
                      placeholder={t("tenders.estimate.notePlaceholder")}
                    />
                    <div className="mt-2 flex flex-wrap gap-2">
                      {canManage && selected.status === "Draft" && (
                        <Button size="sm" disabled={busy} onClick={() => void decide("submit")}>
                          <Send className="mr-2 h-4 w-4" />
                          {t("tenders.estimate.submit")}
                        </Button>
                      )}
                      {canApprove && selected.status === "Submitted" && (
                        <>
                          <Button size="sm" disabled={busy} onClick={() => void decide("approve")}>
                            <CheckCircle2 className="mr-2 h-4 w-4" />
                            {t("tenders.estimate.approve")}
                          </Button>
                          <Button
                            size="sm"
                            variant="destructiveOutline"
                            disabled={busy}
                            onClick={() => void decide("reject")}
                          >
                            <XCircle className="mr-2 h-4 w-4" />
                            {t("tenders.estimate.reject")}
                          </Button>
                        </>
                      )}
                    </div>
                  </div>
                )}
              </div>
            )}
          </div>
        )}
      </section>
    </div>
  );
}
