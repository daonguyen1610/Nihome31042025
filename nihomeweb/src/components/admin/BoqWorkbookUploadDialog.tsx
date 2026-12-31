import { useEffect, useState, type ReactNode } from "react";
import { AlertTriangle, Download, FileCheck2, UploadCloud } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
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
import { MoneyInput } from "@/components/ui/money-input";
import { useConfirm } from "@/components/ui/confirmation";
import {
  boqWorkbookProblem,
  OTHER_BOQ_TEMPLATE,
  saveBlob,
  type BoqWorkbookProblem,
} from "@/lib/boqWorkbook";
import { useI18n } from "@/lib/i18n";
import { formatVnd, groupNumber } from "@/lib/numberFormat";
import {
  adminApi,
  type BoqTemplateResponse,
  type ProjectBoqWorkbookPreviewResponse,
  type ContractResponse,
} from "@/services/adminApi";

const selectClass = "h-10 w-full min-w-0 rounded-md border bg-background px-3 text-sm";

function ProblemView({ problem }: { problem: BoqWorkbookProblem }) {
  const { t } = useI18n();
  if ("message" in problem)
    return (
      <p role="alert" className="text-sm text-destructive">
        {problem.message}
      </p>
    );
  return (
    <div
      role="alert"
      className="space-y-2 rounded-lg border border-destructive/40 bg-destructive/5 p-3"
      data-testid="boq-workbook-issues"
    >
      <p className="text-sm font-medium text-destructive">
        {t("boqWorkbook.issuesTitle", { count: problem.count })}
      </p>
      {problem.count > problem.issues.length && (
        <p className="text-xs text-muted-foreground">
          {t("boqWorkbook.issuesMore", { shown: problem.issues.length, count: problem.count })}
        </p>
      )}
      <ul className="max-h-60 space-y-2 overflow-auto">
        {problem.issues.map((issue, index) => (
          <li key={index} className="rounded-md border bg-background p-2 text-sm">
            {issue.sheet && (
              <p className="text-xs font-semibold text-muted-foreground">
                {issue.cell
                  ? t("boqWorkbook.issueCell", { sheet: issue.sheet, cell: issue.cell })
                  : t("boqWorkbook.issueSheet", { sheet: issue.sheet })}
              </p>
            )}
            <p>{t(issue.messageKey, { limit: issue.limit ?? "" })}</p>
          </li>
        ))}
      </ul>
    </div>
  );
}

type Figure = { label: string; value: ReactNode; strong?: boolean };

// Label and value pairs of the upload preview, for one sheet or for the whole workbook.
function Figures({ figures }: { figures: Figure[] }) {
  return (
    <dl className="grid grid-cols-2 gap-x-3 gap-y-1 text-sm sm:grid-cols-[1fr_auto]">
      {figures.map(({ label, value, strong }) => (
        <div className="contents" key={label}>
          <dt className="text-muted-foreground">{label}</dt>
          <dd
            className={strong ? "text-right font-semibold tabular-nums" : "text-right tabular-nums"}
          >
            {value}
          </dd>
        </div>
      ))}
    </dl>
  );
}

function PreviewSheets({
  sheets,
  collapsed,
}: {
  sheets: ProjectBoqWorkbookPreviewResponse["sheets"];
  collapsed: boolean;
}) {
  const { t } = useI18n();
  const list = sheets.map((sheet) => (
    <Figures
      key={sheet.name}
      figures={[
        { label: t("boqWorkbook.sheet"), value: <span className="font-medium">{sheet.name}</span> },
        { label: t("boqWorkbook.items"), value: groupNumber(sheet.itemCount) },
        { label: t("boqWorkbook.skipped"), value: groupNumber(sheet.skippedCount) },
        { label: t("boqWorkbook.missingPrices"), value: groupNumber(sheet.missingPriceCount) },
        { label: t("boqWorkbook.missingUnits"), value: groupNumber(sheet.missingUnitCount) },
        ...((sheet.negativeQuantityCount ?? 0) > 0
          ? [
              {
                label: t("boqWorkbook.negativeQuantities"),
                value: groupNumber(sheet.negativeQuantityCount ?? 0),
              },
            ]
          : []),
        { label: t("boqWorkbook.total"), value: formatVnd(sheet.total), strong: true },
      ]}
    />
  ));
  if (!collapsed) return <div className="divide-y divide-border/80 [&>dl]:py-2">{list}</div>;
  return (
    <details className="text-sm" data-testid="boq-workbook-sheet-list">
      <summary className="cursor-pointer select-none text-muted-foreground transition-colors hover:text-foreground">
        {t("boqWorkbook.sheetList", { count: sheets.length })}
      </summary>
      <div className="mt-3 max-h-72 divide-y divide-border/80 overflow-auto [&>dl]:py-3">
        {list}
      </div>
    </details>
  );
}

// More sheets than this are summed up first and listed one by one only on request.
const SHEETS_SHOWN_OPEN = 3;

// Where the BOQ is uploaded: the project page (a contract BOQ, so a signed contract is required)
// or an input-price work package (a tender BOQ), whose forms come from the BOQ template library.
export type BoqUploadTarget =
  | { kind: "project"; projectId: number; contracts: ContractResponse[] }
  | { kind: "workPackage"; workPackageId: number };

export function BoqWorkbookUploadDialog({
  target,
  open,
  onOpenChange,
  onCreated,
}: {
  target: BoqUploadTarget;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onCreated: (revision: { id: number }) => void;
}) {
  const { t } = useI18n();
  const [templates, setTemplates] = useState<BoqTemplateResponse[]>([]);
  const [templateCode, setTemplateCode] = useState("");
  const [contractId, setContractId] = useState("");
  const [file, setFile] = useState<File | null>(null);
  const [preview, setPreview] = useState<ProjectBoqWorkbookPreviewResponse | null>(null);
  const [accepted, setAccepted] = useState(false);
  const [problem, setProblem] = useState<BoqWorkbookProblem | null>(null);
  const [busy, setBusy] = useState(false);
  const [manualTotal, setManualTotal] = useState(0);
  const confirm = useConfirm();
  const other = templateCode === OTHER_BOQ_TEMPLATE;
  // The confirm button stays off until the person has read the warnings, and says so beside it.
  const needsAcceptance = Boolean(preview && preview.warningCount > 0 && !accepted);

  useEffect(() => {
    if (!open) return;
    setFile(null);
    setPreview(null);
    setProblem(null);
    setManualTotal(0);
    setContractId(
      target.kind === "project" && target.contracts.length === 1
        ? String(target.contracts[0].id)
        : "",
    );
    (target.kind === "project"
      ? adminApi.getBoqTemplates(target.projectId)
      : adminApi.listBoqLibrary()
    )
      .then(({ data }) => {
        // "Mẫu BOQ khác" is a fixed system choice, not a template in the library.
        setTemplates([
          ...data,
          { code: OTHER_BOQ_TEMPLATE, nameKey: "boqWorkbook.template.other", file: "" },
        ]);
        setTemplateCode((current) => current || (data[0]?.code ?? ""));
      })
      .catch(async (error) => setProblem(await boqWorkbookProblem(error, t)));
    // The target identity, not the object, decides when the template list reloads.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, target.kind === "project" ? target.projectId : target.workPackageId, t]);

  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    setProblem(null);
    try {
      await action();
    } catch (error) {
      setProblem(await boqWorkbookProblem(error, t));
    } finally {
      setBusy(false);
    }
  };
  const choose = (next: File | null) => {
    setFile(next);
    setPreview(null);
    setProblem(null);
  };
  const template = templates.find((item) => item.code === templateCode);

  return (
    <Dialog
      open={open}
      onOpenChange={(value) => {
        if (!busy) onOpenChange(value);
      }}
    >
      <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{t("boqWorkbook.title")}</DialogTitle>
          <DialogDescription>{t("boqWorkbook.hint")}</DialogDescription>
        </DialogHeader>
        <div className="space-y-4">
          <div className="grid gap-2">
            <Label htmlFor="boq-workbook-template">{t("boqWorkbook.template")}</Label>
            <div className="flex flex-col gap-2 sm:flex-row">
              <select
                id="boq-workbook-template"
                aria-describedby={other ? "boq-workbook-other-hint" : undefined}
                className={selectClass}
                value={templateCode}
                disabled={busy}
                onChange={(event) => {
                  setTemplateCode(event.target.value);
                  choose(null);
                }}
              >
                {templates.map((item) => (
                  <option key={item.code} value={item.code}>
                    {t(item.nameKey)}
                  </option>
                ))}
              </select>
              <Button
                type="button"
                variant="outline"
                className="shrink-0"
                disabled={busy || !template || other}
                data-testid="boq-workbook-template-download"
                onClick={() =>
                  void run(async () => {
                    const { data } =
                      target.kind === "project"
                        ? await adminApi.downloadBoqTemplate(target.projectId, template!.code)
                        : await adminApi.downloadBoqLibraryFile(template!.code);
                    saveBlob(data, template!.file);
                  })
                }
              >
                <Download className="mr-2 h-4 w-4" />
                {t("boqWorkbook.download")}
              </Button>
            </div>
            {other && (
              <p id="boq-workbook-other-hint" className="text-xs text-muted-foreground">
                {t("boqWorkbook.otherHint")}
              </p>
            )}
          </div>
          {template?.descriptionKey && (
            <p className="text-xs text-muted-foreground">{t(template.descriptionKey)}</p>
          )}
          {target.kind === "project" && (
            <div className="grid gap-2">
              <Label htmlFor="boq-workbook-contract">{t("boqWorkbook.contract")}</Label>
              <select
                id="boq-workbook-contract"
                className={selectClass}
                value={contractId}
                disabled={busy}
                onChange={(event) => setContractId(event.target.value)}
              >
                <option value="" disabled>
                  {t("procurement.boq.selectSignedContract")}
                </option>
                {target.contracts.map((contract) => (
                  <option key={contract.id} value={contract.id}>
                    {contract.contractNumber}
                  </option>
                ))}
              </select>
              <p className="text-xs text-muted-foreground">{t("boqWorkbook.contractRequired")}</p>
            </div>
          )}
          <Label
            className="flex min-h-28 cursor-pointer flex-col items-center justify-center rounded-lg border-2 border-dashed bg-background px-4 py-5 text-center transition-colors hover:border-primary/60 focus-within:ring-2 focus-within:ring-ring"
            onDragOver={(event) => event.preventDefault()}
            onDrop={(event) => {
              event.preventDefault();
              if (!busy) choose(event.dataTransfer.files?.[0] ?? null);
            }}
          >
            <UploadCloud className="h-7 w-7 text-primary" />
            <span className="mt-2 text-sm font-medium">{t("boqWorkbook.select")}</span>
            <span className="mt-1 text-xs text-muted-foreground">{t("boqWorkbook.fileLimit")}</span>
            <Input
              aria-label={t("boqWorkbook.file")}
              type="file"
              accept=".xlsx"
              className="sr-only"
              disabled={busy}
              onChange={(event) => {
                choose(event.target.files?.[0] ?? null);
                event.target.value = "";
              }}
            />
          </Label>
          {file && (
            <div className="flex flex-col gap-3 rounded-md border p-3 sm:flex-row sm:items-center sm:justify-between">
              <div className="flex min-w-0 items-center gap-2">
                <FileCheck2 className="h-5 w-5 shrink-0 text-success-strong" />
                <span className="break-all text-sm font-medium">{file.name}</span>
              </div>
              <Button
                type="button"
                variant={preview ? "outline" : "default"}
                disabled={busy || !templateCode}
                data-testid="boq-workbook-validate"
                onClick={() =>
                  void run(async () => {
                    const { data } =
                      target.kind === "project"
                        ? await adminApi.previewProjectBoqWorkbook(
                            target.projectId,
                            templateCode,
                            file,
                          )
                        : await adminApi.previewWorkPackageBoq(
                            target.workPackageId,
                            templateCode,
                            file,
                          );
                    setPreview(data);
                    setAccepted(false);
                  })
                }
              >
                {t("boqWorkbook.validate")}
              </Button>
            </div>
          )}
          {problem && <ProblemView problem={problem} />}
          {preview && (
            <section className="space-y-3 rounded-lg border p-3" data-testid="boq-workbook-preview">
              <h3 className="text-sm font-semibold">{t("boqWorkbook.previewTitle")}</h3>
              {other && (
                <div className="grid gap-2">
                  <p className="text-sm">{t("boqWorkbook.otherPreview")}</p>
                  <Label htmlFor="boq-workbook-manual-total">{t("boqWorkbook.manualTotal")}</Label>
                  <MoneyInput
                    id="boq-workbook-manual-total"
                    value={manualTotal}
                    onChange={setManualTotal}
                    disabled={busy}
                    aria-describedby="boq-workbook-manual-total-hint"
                    data-testid="boq-workbook-manual-total"
                  />
                  <p id="boq-workbook-manual-total-hint" className="text-xs text-muted-foreground">
                    {t("boqWorkbook.manualTotalHint")}
                  </p>
                </div>
              )}
              {preview.sheets.length > SHEETS_SHOWN_OPEN && (
                <Figures
                  figures={[
                    {
                      label: t("boqWorkbook.sheetsRead"),
                      value: groupNumber(preview.sheets.length),
                    },
                    { label: t("boqWorkbook.items"), value: groupNumber(preview.itemCount) },
                    { label: t("boqWorkbook.skipped"), value: groupNumber(preview.skippedCount) },
                    {
                      label: t("boqWorkbook.missingPrices"),
                      value: groupNumber(preview.missingPriceCount),
                    },
                    {
                      label: t("boqWorkbook.missingUnits"),
                      value: groupNumber(preview.missingUnitCount),
                    },
                    {
                      label: t("boqWorkbook.negativeQuantities"),
                      value: groupNumber(preview.negativeQuantityCount ?? 0),
                    },
                    {
                      label: t("boqWorkbook.total"),
                      value: formatVnd(preview.total),
                      strong: true,
                    },
                  ]}
                />
              )}
              <PreviewSheets
                sheets={preview.sheets}
                collapsed={preview.sheets.length > SHEETS_SHOWN_OPEN}
              />
              {preview.skippedCount > 0 && (
                <p className="text-xs text-muted-foreground">{t("boqWorkbook.skippedHint")}</p>
              )}
              {[
                preview.missingPriceCount > 0 &&
                  // A work-package BOQ needs every price, whatever the template (FR-045).
                  (preview.allowsUnpricedSubmit && target.kind === "project"
                    ? "boqWorkbook.unpriced.previewHint"
                    : "boqWorkbook.missingPriceHint"),
                preview.missingUnitCount > 0 && "boqWorkbook.missingUnitHint",
                (preview.negativeQuantityCount ?? 0) > 0 && "boqWorkbook.negativeQuantityHint",
              ]
                .filter((key): key is string => Boolean(key))
                .map((key) => (
                  <p
                    key={key}
                    className="flex gap-2 rounded-md border border-warning/70 bg-warning-soft p-2 text-xs text-warning-strong"
                  >
                    <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
                    {t(key)}
                  </p>
                ))}
              {preview.warningCount > 0 && (
                <div
                  className="space-y-2 rounded-md border border-warning/70 bg-warning-soft p-3 text-warning-strong"
                  data-testid="boq-workbook-warnings"
                >
                  <p className="flex gap-2 text-sm font-medium">
                    <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
                    {t("boqWorkbook.warningsTitle", { count: preview.warningCount })}
                  </p>
                  <ul className="max-h-48 space-y-1 overflow-auto text-sm">
                    {preview.warnings.map((warning, index) => (
                      <li key={index}>
                        {warning.sheet && (
                          <span className="font-semibold">
                            {warning.cell
                              ? t("boqWorkbook.issueCell", {
                                  sheet: warning.sheet,
                                  cell: warning.cell,
                                })
                              : t("boqWorkbook.issueSheet", { sheet: warning.sheet })}
                            :{" "}
                          </span>
                        )}
                        {t(`boqWorkbook.warning.${warning.code}`, { limit: warning.limit ?? "" })}
                      </li>
                    ))}
                  </ul>
                  <div className="flex items-start gap-2">
                    <Checkbox
                      id="boq-workbook-accept-warnings"
                      className="mt-0.5"
                      checked={accepted}
                      disabled={busy}
                      data-testid="boq-workbook-accept-warnings"
                      onCheckedChange={(checked) => setAccepted(checked === true)}
                    />
                    <Label htmlFor="boq-workbook-accept-warnings" className="text-sm font-medium">
                      {t("boqWorkbook.acceptWarnings")}
                    </Label>
                  </div>
                </div>
              )}
            </section>
          )}
        </div>
        <div role="status" className="text-sm text-muted-foreground sm:text-right">
          {needsAcceptance && (
            <p id="boq-workbook-confirm-hint">{t("boqWorkbook.confirmNeedsAccept")}</p>
          )}
        </div>
        <DialogFooter>
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={() => onOpenChange(false)}
          >
            {t("common.cancel")}
          </Button>
          <Button
            type="button"
            variant={preview ? "default" : "outline"}
            disabled={
              busy ||
              !preview ||
              !file ||
              needsAcceptance ||
              (target.kind === "project" && !contractId)
            }
            data-testid="boq-workbook-confirm"
            aria-describedby={needsAcceptance ? "boq-workbook-confirm-hint" : undefined}
            onClick={() =>
              void run(async () => {
                // A missing total is a reminder, never a block (owner decision 2026-12-07).
                if (
                  other &&
                  manualTotal <= 0 &&
                  !(await confirm(t("boqWorkbook.noTotalConfirm"), {
                    confirmLabel: t("boqWorkbook.saveWithoutTotal"),
                  }))
                )
                  return;
                const body = {
                  templateCode,
                  file: file!,
                  sourceHash: preview!.sourceHash,
                  acceptWarnings: accepted,
                  manualTotal: other && manualTotal > 0 ? manualTotal : undefined,
                };
                const { data } =
                  target.kind === "project"
                    ? await adminApi.importProjectBoqWorkbook(target.projectId, {
                        ...body,
                        upstreamContractId: Number(contractId),
                      })
                    : await adminApi.importWorkPackageBoq(target.workPackageId, body);
                onCreated(data);
              })
            }
          >
            {t("boqWorkbook.confirm")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
