import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Download, FileText, Plus } from "lucide-react";
import { RecordHeader } from "@/components/admin/RecordHeader";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import {
  Dialog,
  DialogContent,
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
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { rowAction } from "@/lib/utils";
import {
  materialSamplesApi,
  type MaterialSample,
  type MaterialSampleBoqLineOption,
  type MaterialSampleRecipient,
  type MaterialSampleResult,
  type MaterialSampleRound,
  type MaterialSampleStatus,
} from "@/services/materialSamplesApi";
import { MATERIAL_SAMPLE_STATUS_TONE } from "./constructionStatus";
import { ConstructionStatusBadge } from "./constructionUi";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";

const RESULTS: MaterialSampleResult[] = ["Passed", "PassedWithComments", "Failed"];
const RECIPIENTS: MaterialSampleRecipient[] = ["Owner", "Consultant"];
// These two mirror MaterialSampleService.MaxFilesPerRound and BusinessDocumentStorageService.MaxFileSize; the server enforces them.
const MAX_FILES = 10;
const MAX_FILE_BYTES = 20 * 1024 * 1024;
/** Field order for naming the first missing value in the form. */
const REQUIRED_FIELDS: Array<[keyof Values, string]> = [
  ["name", "materialSamples.field.name"],
  ["specification", "materialSamples.field.specification"],
  ["brand", "materialSamples.field.brand"],
  ["origin", "materialSamples.field.origin"],
  ["supplier", "materialSamples.field.supplier"],
  ["usageLocation", "materialSamples.field.usageLocation"],
  ["plannedSubmitDate", "materialSamples.field.plannedSubmit"],
];
const FILE_ACCEPT = ".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg";

type Step = "create" | "edit" | "submit" | "result" | "cancel";

interface Values {
  name: string;
  specification: string;
  brand: string;
  origin: string;
  supplier: string;
  usageLocation: string;
  contractStartDate: string;
  plannedSubmitDate: string;
  boqLineIds: number[];
  submittedDate: string;
  recipient: MaterialSampleRecipient;
  needByDate: string;
  files: File[];
  result: MaterialSampleResult;
  resultDate: string;
  comment: string;
  confirmation: File | null;
  reason: string;
}

/** Trình duyệt mẫu vật tư (NICON PH-06): the slip a site sends to the owner or consultant for each material. */
export function MaterialSamplesPage() {
  const { t } = useI18n();
  const [params] = useSearchParams();
  const recordId = Number(params.get("id")) || null;
  // `p` marks a slip opened from the project's list and keeps its page; otherwise Back goes to the register.
  const list = new URLSearchParams(params);
  list.delete("id");
  if (!list.has("p")) list.set("browse", "1");
  return (
    <ConstructionWorkspaceShell
      title={t("materialSamples.title")}
      description={t("materialSamples.description")}
      testId="material-samples-page"
      touchFriendly
      recordView={
        recordId
          ? ({ projectId, closed }, projectLabel) =>
              projectId != null && (
                <div className="construction-touch" data-testid="material-samples-page">
                  <MaterialSamplesPanel
                    key={`${projectId}-${recordId}`}
                    projectId={projectId}
                    closed={closed}
                    record={{ backTo: `?${list}`, backLabel: projectLabel }}
                  />
                </div>
              )
          : undefined
      }
    >
      {({ projectId, browse, closed }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList register="materialSamples" projectId={projectId} />
        ) : (
          <MaterialSamplesPanel key={projectId} projectId={projectId} closed={closed} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

/** "Submitted" names the owner; a slip sent to the consultant says so. */
const statusLabel = (item: MaterialSample) =>
  item.status === "Submitted" && item.rounds.at(-1)?.recipient === "Consultant"
    ? "materialSamples.status.SubmittedConsultant"
    : `materialSamples.status.${item.status}`;

function MaterialSamplesPanel({
  projectId,
  closed,
  record,
}: {
  projectId: number;
  closed?: boolean;
  record?: { backTo: string; backLabel: string };
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [, setParams] = useSearchParams();
  const [items, setItems] = useState<MaterialSample[]>([]);
  const [options, setOptions] = useState<MaterialSampleBoqLineOption[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [step, setStep] = useState<Step | null>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const canManage = !closed && has(ADMIN_PERMS.materialSamplesManage);

  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage(
    "id",
    Number(new URLSearchParams(window.location.search).get("p")) || 1,
  );
  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const list = await materialSamplesApi.list(projectId, { page, recordId });
      readTotal(list.headers["x-total-count"]);
      setItems(list.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [page, recordId, readTotal, projectId, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  // The BOQ lines a slip can link to are only needed by a person who can write slips.
  useEffect(() => {
    if (!canManage) return;
    materialSamplesApi
      .boqLines(projectId)
      .then((response) => setOptions(response.data))
      .catch(() => setOptions([]));
  }, [projectId, canManage]);

  // The row that had keyboard focus is gone once the record opens.
  const focusRecord = useCallback((node: HTMLDivElement | null) => node?.focus(), []);

  const open = (id: number) =>
    setParams((current) => {
      const next = new URLSearchParams(current);
      next.set("id", String(id));
      next.set("p", String(page));
      next.delete("browse");
      return next;
    });

  async function run(action: () => Promise<{ data: MaterialSample }>, message: string) {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      if (!items.some((item) => item.id === data.id)) readTotal(total + 1);
      setItems((rows) =>
        rows.some((x) => x.id === data.id)
          ? rows.map((x) => (x.id === data.id ? data : x))
          : [data, ...rows],
      );
      if (!record) open(data.id);
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      // Another user changed the slip: load it again so the next try carries the current version.
      if ((cause as { response?: { status?: number } }).response?.status === 409) void load();
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function download(
    item: MaterialSample,
    round: MaterialSampleRound,
    fileId: number | null,
    name: string,
  ) {
    setActionError(null);
    try {
      const response =
        fileId === null
          ? await materialSamplesApi.confirmation(projectId, item.id, round.id)
          : await materialSamplesApi.file(projectId, item.id, round.id, fileId);
      saveBlob(response.data, name);
    } catch (cause) {
      setActionError(await extractDownloadError(cause, t("common.error"), t));
    }
  }

  async function exportRegister(format: "xlsx" | "docx") {
    setBusy(true);
    setActionError(null);
    try {
      const response = await materialSamplesApi.exportRegister(projectId, format);
      const disposition = String(response.headers["content-disposition"] ?? "");
      const name = /filename="?([^";]+)"?/.exec(disposition)?.[1] ?? `TC-M05_VatLieu.${format}`;
      saveBlob(response.data, name);
      toast({ title: t("materialSamples.exported") });
    } catch (cause) {
      setActionError(await extractDownloadError(cause, t("common.error"), t));
    } finally {
      setBusy(false);
    }
  }

  if (loading && items.length === 0) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  const selected = record ? (items.find((x) => x.id === recordId) ?? null) : null;
  const date = (value: string | null) =>
    value ? formatDate(value, lang, { timeZone: "UTC" }) : "—";
  const statusBadge = (item: MaterialSample) => (
    <ConstructionStatusBadge tone={MATERIAL_SAMPLE_STATUS_TONE[item.status] ?? "muted"}>
      {t(statusLabel(item))}
    </ConstructionStatusBadge>
  );
  const lateNote = (item: MaterialSample) =>
    item.lateDays > 0 ? (
      <span className="block text-xs font-semibold text-danger-strong">
        {t("materialSamples.late", { days: item.lateDays })}
      </span>
    ) : null;
  const codePill = (code: string) => (
    <span className="inline-flex whitespace-nowrap rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong">
      {code}
    </span>
  );
  const maker = (item: MaterialSample) => [item.brand, item.origin].filter(Boolean).join(" · ");

  return (
    <div className="space-y-4" data-testid="material-samples">
      {actionError && !step ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {closed ? (
        <p className="text-sm text-muted-foreground">{t("materialSamples.error.projectClosed")}</p>
      ) : null}
      {record ? (
        <>
          <div
            ref={focusRecord}
            tabIndex={-1}
            className="erp-surface rounded-xl border border-border/80 border-t-[3px] border-t-warning/50 bg-card p-4 focus:outline-none sm:p-5"
          >
            <RecordHeader
              backTo={record.backTo}
              backLabel={record.backLabel}
              title={
                selected ? (
                  <>
                    {codePill(selected.code)} {selected.name}
                  </>
                ) : (
                  t("materialSamples.title")
                )
              }
              badge={
                selected ? (
                  <>
                    {statusBadge(selected)}
                    {lateNote(selected)}
                  </>
                ) : undefined
              }
              subtitle={selected?.specification}
              actions={
                selected && canManage ? (
                  <Actions item={selected} busy={busy} onStep={setStep} />
                ) : undefined
              }
            />
            {selected?.status === "Cancelled" ? (
              <p className="mt-3 text-sm text-muted-foreground">
                {t("materialSamples.cancelledNotice", { reason: selected.cancelReason ?? "" })}
              </p>
            ) : null}
          </div>
          {selected ? (
            <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
              <aside className="erp-surface rounded-xl border border-border/80 bg-card p-4 xl:order-2">
                <Facts item={selected} />
              </aside>
              <section className="erp-surface space-y-3 rounded-xl border border-border/80 bg-card p-4 sm:p-5">
                <h2 className="font-semibold">{t("materialSamples.rounds")}</h2>
                <Rounds
                  item={selected}
                  onDownload={(round, fileId, name) => void download(selected, round, fileId, name)}
                />
              </section>
            </div>
          ) : (
            <PageEmpty message={t("materialSamples.empty")} />
          )}
        </>
      ) : (
        <>
          <div className="flex flex-wrap justify-end gap-2">
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <Button variant="outline" disabled={busy}>
                  <Download className="mr-2 h-4 w-4" />
                  {t("materialSamples.exportMenu")}
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end">
                <DropdownMenuItem onSelect={() => void exportRegister("xlsx")}>
                  {t("materialSamples.export")}
                </DropdownMenuItem>
                <DropdownMenuItem onSelect={() => void exportRegister("docx")}>
                  {t("materialSamples.exportWord")}
                </DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
            {canManage ? (
              <Button onClick={() => setStep("create")} disabled={busy}>
                <Plus className="mr-2 h-4 w-4" />
                {t("materialSamples.new")}
              </Button>
            ) : null}
          </div>
          {items.length === 0 ? (
            <PageEmpty
              message={t(canManage ? "materialSamples.emptyManage" : "materialSamples.empty")}
            />
          ) : (
            <div className="erp-surface overflow-x-auto rounded-xl border border-border/80 bg-card">
              <ul className="divide-y divide-border/70 sm:hidden">
                {items.map((item) => (
                  <li key={item.id}>
                    <button
                      type="button"
                      className="w-full space-y-1 px-4 py-3 text-left focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                      onClick={() => open(item.id)}
                    >
                      <span className="flex flex-wrap items-center justify-between gap-2">
                        {codePill(item.code)}
                        {statusBadge(item)}
                      </span>
                      <span className="block font-medium text-foreground">{item.name}</span>
                      <span className="block break-words text-xs text-muted-foreground">
                        {item.specification}
                      </span>
                      <span className="block text-xs text-muted-foreground">{maker(item)}</span>
                      {item.needByDate ? (
                        <span className="block text-xs text-muted-foreground">
                          {t("materialSamples.col.needBy")}: {date(item.needByDate)}
                        </span>
                      ) : null}
                      {lateNote(item)}
                    </button>
                  </li>
                ))}
              </ul>
              <table className="hidden w-full text-sm sm:table">
                <thead className="border-b border-border/80 bg-workspace/90 text-left text-xs font-medium text-muted-foreground">
                  <tr>
                    <th className="px-4 py-3 font-medium">{t("materialSamples.col.number")}</th>
                    <th className="px-4 py-3 font-medium">{t("materialSamples.col.material")}</th>
                    <th className="hidden px-4 py-3 font-medium md:table-cell">
                      {t("materialSamples.col.brand")}
                    </th>
                    <th className="px-4 py-3 font-medium">{t("materialSamples.col.needBy")}</th>
                    <th className="px-4 py-3 font-medium">{t("materialSamples.col.status")}</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-border/70">
                  {items.map((item) => (
                    <tr
                      key={item.id}
                      className="cursor-pointer hover:bg-muted/40"
                      {...rowAction(() => open(item.id))}
                    >
                      <td className="px-4 py-3">{codePill(item.code)}</td>
                      <td className="min-w-[14rem] px-4 py-3">
                        <span className="block font-medium text-foreground">{item.name}</span>
                        <span className="block max-w-[28rem] break-words text-xs text-muted-foreground">
                          {item.specification}
                        </span>
                      </td>
                      <td className="hidden px-4 py-3 text-muted-foreground md:table-cell">
                        {maker(item)}
                      </td>
                      <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums">
                        {date(item.needByDate)}
                        {lateNote(item)}
                      </td>
                      <td className="px-4 py-3">{statusBadge(item)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
              <div className="border-t border-border/80 px-4 py-3">
                <ListPagination
                  page={page}
                  pageSize={constructionProjectPageSize}
                  total={total}
                  onPageChange={setPage}
                  disabled={loading}
                />
              </div>
            </div>
          )}
        </>
      )}

      {step ? (
        <StepDialog
          key={`${step}-${selected?.id ?? "new"}`}
          step={step}
          item={step === "create" ? null : selected}
          options={options}
          busy={busy}
          error={actionError}
          onClose={() => {
            setStep(null);
            setActionError(null);
          }}
          onSave={async (values, key) => {
            const row = selected;
            const version = row?.rowVersion ?? "";
            const details = {
              name: values.name.trim(),
              specification: values.specification.trim(),
              brand: values.brand.trim(),
              origin: values.origin.trim(),
              supplier: values.supplier.trim(),
              usageLocation: values.usageLocation.trim(),
              contractStartDate: values.contractStartDate || null,
              plannedSubmitDate: values.plannedSubmitDate,
              boqLineIds: values.boqLineIds,
            };
            const calls: Record<Step, [() => Promise<{ data: MaterialSample }>, string]> = {
              create: [
                () => materialSamplesApi.create(projectId, details, key),
                "materialSamples.saved",
              ],
              edit: [
                () => materialSamplesApi.update(projectId, row!.id, details, version, key),
                "materialSamples.saved",
              ],
              submit: [
                () =>
                  materialSamplesApi.submit(
                    projectId,
                    row!.id,
                    {
                      submittedDate: values.submittedDate,
                      recipient: values.recipient,
                      needByDate: values.needByDate,
                    },
                    values.files,
                    version,
                    key,
                  ),
                "materialSamples.submitted",
              ],
              result: [
                () =>
                  materialSamplesApi.recordResult(
                    projectId,
                    row!.id,
                    {
                      result: values.result,
                      resultDate: values.resultDate,
                      comment: values.comment.trim(),
                    },
                    values.confirmation!,
                    version,
                    key,
                  ),
                "materialSamples.resultRecorded",
              ],
              cancel: [
                () =>
                  materialSamplesApi.cancel(projectId, row!.id, values.reason.trim(), version, key),
                "materialSamples.cancelled",
              ],
            };
            const [action, message] = calls[step];
            if (await run(action, t(message))) setStep(null);
          }}
        />
      ) : null}
    </div>
  );
}

/** What the slip is for; a field nobody filled in is left out instead of showing a dash. */
function Facts({ item }: { item: MaterialSample }) {
  const { t, lang } = useI18n();
  const date = (value: string | null) =>
    value ? formatDate(value, lang, { timeZone: "UTC" }) : null;
  const facts: Array<[string, string | null]> = [
    ["materialSamples.field.brand", item.brand],
    ["materialSamples.field.origin", item.origin],
    ["materialSamples.field.supplier", item.supplier],
    ["materialSamples.field.usageLocation", item.usageLocation],
    ["materialSamples.field.contractStart", date(item.contractStartDate)],
    ["materialSamples.field.plannedSubmit", date(item.plannedSubmitDate)],
  ];
  return (
    <dl className="grid gap-3 text-sm sm:grid-cols-2 xl:grid-cols-1">
      {facts
        .filter(([, value]) => value)
        .map(([label, value]) => (
          <div key={label}>
            <dt className="text-xs text-muted-foreground">{t(label)}</dt>
            <dd className="break-words">{value}</dd>
          </div>
        ))}
      <div>
        <dt className="text-xs text-muted-foreground">{t("materialSamples.col.boq")}</dt>
        <dd>
          {item.boqLines.length > 0 ? (
            <ul>
              {item.boqLines.map((line) => (
                <li key={line.projectBoqLineId} className="break-words">
                  <span className="font-mono text-xs">{line.itemCode}</span> · {line.description}
                </li>
              ))}
            </ul>
          ) : (
            t("materialSamples.boqLinesNone")
          )}
        </dd>
      </div>
    </dl>
  );
}

function Rounds({
  item,
  onDownload,
}: {
  item: MaterialSample;
  onDownload: (round: MaterialSampleRound, fileId: number | null, name: string) => void;
}) {
  const { t, lang } = useI18n();
  const date = (value: string) => formatDate(value, lang, { timeZone: "UTC" });
  if (item.rounds.length === 0)
    return <p className="text-sm text-muted-foreground">{t("materialSamples.noRounds")}</p>;
  const fileButton = (key: number | string, label: string, onClick: () => void) => (
    <Button
      key={key}
      variant="outline"
      className="h-auto max-w-full whitespace-normal break-all text-left"
      size="sm"
      onClick={onClick}
    >
      <FileText className="mr-2 h-4 w-4 shrink-0" />
      {label}
    </Button>
  );
  // The newest submission is the one people act on, so it comes first.
  return (
    <ol className="space-y-3" aria-label={t("materialSamples.rounds")}>
      {[...item.rounds].reverse().map((round) => (
        <li key={round.id} className="space-y-2 rounded-lg border border-border/80 p-3 text-sm">
          <p className="font-medium">
            {t("materialSamples.round.title", {
              round: round.round,
              recipient: t(`materialSamples.recipient.${round.recipient}`),
              date: date(round.submittedDate),
              needBy: date(round.needByDate),
            })}
          </p>
          <p className="text-muted-foreground">
            {t("materialSamples.round.material", {
              brand: round.brand,
              origin: round.origin,
              supplier: round.supplier,
              place: round.usageLocation,
            })}
          </p>
          <div className="flex flex-wrap gap-2">
            {round.files.map((file) =>
              fileButton(file.id, file.fileName, () => onDownload(round, file.id, file.fileName)),
            )}
          </div>
          {round.result ? (
            <div className="space-y-2 rounded-md bg-muted/50 p-3">
              <p
                className={`whitespace-pre-wrap ${round.result === "Failed" ? "text-danger-strong" : ""}`}
              >
                {t("materialSamples.round.result", {
                  result: t(`materialSamples.result.${round.result}`),
                  date: round.resultDate ? date(round.resultDate) : "",
                  comment: round.resultComment ?? "",
                })}
              </p>
              {round.confirmation
                ? fileButton(
                    "confirmation",
                    t("materialSamples.round.confirmation", { name: round.confirmation.fileName }),
                    () => onDownload(round, null, round.confirmation!.fileName),
                  )
                : null}
            </div>
          ) : (
            <p className="text-muted-foreground">{t("materialSamples.round.waiting")}</p>
          )}
        </li>
      ))}
    </ol>
  );
}

function Actions({
  item,
  busy,
  onStep,
}: {
  item: MaterialSample;
  busy: boolean;
  onStep: (step: Step) => void;
}) {
  const { t } = useI18n();
  const button = (step: Step, label: string, primary = false) => (
    <Button
      key={step}
      variant={primary ? "default" : "outline"}
      disabled={busy}
      onClick={() => onStep(step)}
    >
      {t(label)}
    </Button>
  );
  const next: Partial<Record<MaterialSampleStatus, JSX.Element[]>> = {
    Draft: [
      button("submit", "materialSamples.action.submit", true),
      button("edit", "materialSamples.action.edit"),
      button("cancel", "materialSamples.action.cancel"),
    ],
    Submitted: [button("result", "materialSamples.action.result", true)],
    Failed: [
      button("submit", "materialSamples.action.resubmit", true),
      button("edit", "materialSamples.action.edit"),
    ],
  };
  return next[item.status] ? <>{next[item.status]}</> : null;
}

function StepDialog({
  step,
  item,
  options,
  busy,
  error,
  onClose,
  onSave,
}: {
  step: Step;
  item: MaterialSample | null;
  options: MaterialSampleBoqLineOption[];
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSave: (values: Values, idempotencyKey: string) => void;
}) {
  const { t } = useI18n();
  const today = todayIsoDate();
  const lastRound = item?.rounds[item.rounds.length - 1] ?? null;
  // One key per dialog: a retry of the same submit or result is recognised and recorded once.
  const [idempotencyKey] = useState(randomId);
  const [v, setV] = useState<Values>({
    name: item?.name ?? "",
    specification: item?.specification ?? "",
    brand: item?.brand ?? "",
    origin: item?.origin ?? "",
    supplier: item?.supplier ?? "",
    usageLocation: item?.usageLocation ?? "",
    contractStartDate: item?.contractStartDate ?? "",
    plannedSubmitDate: item?.plannedSubmitDate ?? "",
    boqLineIds: item?.boqLines.map((x) => x.projectBoqLineId) ?? [],
    submittedDate: today,
    recipient: lastRound?.recipient ?? "Owner",
    needByDate: item?.needByDate ?? "",
    files: [],
    result: "Passed",
    resultDate: today,
    comment: "",
    confirmation: null,
    reason: "",
  });
  const [localError, setLocalError] = useState<string | null>(null);
  const set = (patch: Partial<Values>) => setV((x) => ({ ...x, ...patch }));

  // Lines already linked stay listed even after a newer BOQ replaced them, so editing never drops them silently.
  const lineOptions = [
    ...options,
    ...(item?.boqLines
      .filter((x) => !options.some((o) => o.id === x.projectBoqLineId))
      .map((x) => ({
        id: x.projectBoqLineId,
        itemCode: x.itemCode,
        description: x.description,
        unit: x.unit,
      })) ?? []),
  ];

  const missing = (): string | null => {
    const empty = (text: string) => !text.trim();
    if (step === "create" || step === "edit") {
      const gap = REQUIRED_FIELDS.find(([key]) => empty(v[key] as string));
      return gap ? t("materialSamples.validation.requiredField", { field: t(gap[1]) }) : null;
    }
    if (step === "submit") {
      if (!v.submittedDate || !v.needByDate) return t("materialSamples.validation.required");
      if (v.needByDate < v.submittedDate) return t("materialSamples.validation.needBy");
      if (v.files.length < 1 || v.files.length > MAX_FILES)
        return t("materialSamples.validation.files");
      if (v.files.some((file) => file.size > MAX_FILE_BYTES))
        return t("materialSamples.validation.fileSize");
      return null;
    }
    if (step === "result") {
      if (!v.resultDate || !v.confirmation) return t("materialSamples.validation.required");
      if (v.confirmation.size > MAX_FILE_BYTES) return t("materialSamples.validation.fileSize");
      if (v.result !== "Passed" && empty(v.comment)) return t("materialSamples.validation.comment");
      return null;
    }
    return empty(v.reason) ? t("materialSamples.validation.required") : null;
  };

  function submit(event: FormEvent) {
    event.preventDefault();
    const problem = missing();
    setLocalError(problem);
    if (!problem) onSave(v, idempotencyKey);
  }

  const field = (id: string, label: string, control: JSX.Element, required = false) => (
    <div className="space-y-1.5">
      <Label htmlFor={id}>
        {label}
        {required ? (
          <span className="ml-0.5 text-destructive" aria-hidden="true">
            *
          </span>
        ) : null}
      </Label>
      {control}
    </div>
  );
  const textInput = (id: string, label: string, key: keyof Values, maxLength: number) =>
    field(
      id,
      label,
      <Input
        id={id}
        value={v[key] as string}
        maxLength={maxLength}
        onChange={(e) => set({ [key]: e.target.value })}
      />,
    );
  const dateInput = (
    id: string,
    label: string,
    key: keyof Values,
    options: { min?: string; max?: string; "aria-required"?: boolean } = {},
  ) =>
    field(
      id,
      label,
      <Input
        id={id}
        type="date"
        {...options}
        value={v[key] as string}
        onChange={(e) => set({ [key]: e.target.value })}
      />,
      options["aria-required"],
    );

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{t(`materialSamples.dialog.${step}`)}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-3">
          {localError || error ? (
            <p role="alert" className="text-sm text-danger-strong">
              {localError ?? error}
            </p>
          ) : null}
          {step === "create" || step === "edit" ? (
            <>
              <div className="grid gap-3 sm:grid-cols-2">
                <div className="sm:col-span-2">
                  {textInput("ms-name", t("materialSamples.field.name"), "name", 200)}
                </div>
                <div className="sm:col-span-2">
                  {field(
                    "ms-spec",
                    t("materialSamples.field.specification"),
                    <Textarea
                      id="ms-spec"
                      aria-label={t("materialSamples.field.specification")}
                      value={v.specification}
                      maxLength={1000}
                      onChange={(e) => set({ specification: e.target.value })}
                    />,
                  )}
                </div>
                {textInput("ms-brand", t("materialSamples.field.brand"), "brand", 200)}
                {textInput("ms-origin", t("materialSamples.field.origin"), "origin", 200)}
                {textInput("ms-supplier", t("materialSamples.field.supplier"), "supplier", 200)}
                {textInput(
                  "ms-place",
                  t("materialSamples.field.usageLocation"),
                  "usageLocation",
                  300,
                )}
                {dateInput(
                  "ms-contract-start",
                  t("materialSamples.field.contractStart"),
                  "contractStartDate",
                )}
                {dateInput(
                  "ms-planned-submit",
                  t("materialSamples.field.plannedSubmit"),
                  "plannedSubmitDate",
                  { "aria-required": true },
                )}
              </div>
              <fieldset className="space-y-2">
                <legend className="text-sm font-medium">
                  {t("materialSamples.boqLinesLabel")}
                </legend>
                <p className="text-xs text-muted-foreground">{t("materialSamples.boqLinesHint")}</p>
                {lineOptions.length === 0 ? (
                  <p className="text-sm text-muted-foreground">
                    {t("materialSamples.boqLinesEmpty")}
                  </p>
                ) : (
                  <div className="max-h-48 space-y-1 overflow-y-auto rounded-md border p-2">
                    {lineOptions.map((line) => (
                      <label
                        key={line.id}
                        className="flex items-start gap-2 text-sm pointer-coarse:min-h-11 pointer-coarse:items-center"
                      >
                        <Checkbox
                          className="mt-0.5"
                          checked={v.boqLineIds.includes(line.id)}
                          onCheckedChange={(checked) =>
                            set({
                              boqLineIds:
                                checked === true
                                  ? [...v.boqLineIds, line.id]
                                  : v.boqLineIds.filter((id) => id !== line.id),
                            })
                          }
                        />
                        <span>
                          <span className="font-medium">{line.itemCode}</span> · {line.description}
                          {line.unit ? ` (${line.unit})` : ""}
                        </span>
                      </label>
                    ))}
                  </div>
                )}
              </fieldset>
            </>
          ) : null}
          {step === "submit" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {dateInput(
                "ms-submitted",
                t("materialSamples.field.submittedDate"),
                "submittedDate",
                {
                  max: today,
                },
              )}
              {field(
                "ms-recipient",
                t("materialSamples.field.recipient"),
                <Select
                  value={v.recipient}
                  onValueChange={(value) => set({ recipient: value as MaterialSampleRecipient })}
                >
                  <SelectTrigger
                    id="ms-recipient"
                    aria-label={t("materialSamples.field.recipient")}
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {RECIPIENTS.map((r) => (
                      <SelectItem key={r} value={r}>
                        {t(`materialSamples.recipient.${r}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>,
              )}
              {dateInput("ms-needby", t("materialSamples.field.needBy"), "needByDate", {
                min: v.submittedDate,
              })}
              <div className="sm:col-span-2">
                {field(
                  "ms-files",
                  t("materialSamples.field.files"),
                  <Input
                    id="ms-files"
                    aria-label={t("materialSamples.field.files")}
                    type="file"
                    multiple
                    accept={FILE_ACCEPT}
                    onChange={(e) => set({ files: Array.from(e.target.files ?? []) })}
                  />,
                )}
              </div>
            </div>
          ) : null}
          {step === "result" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {field(
                "ms-result",
                t("materialSamples.field.result"),
                <Select
                  value={v.result}
                  onValueChange={(value) => set({ result: value as MaterialSampleResult })}
                >
                  <SelectTrigger id="ms-result" aria-label={t("materialSamples.field.result")}>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {RESULTS.map((r) => (
                      <SelectItem key={r} value={r}>
                        {t(`materialSamples.result.${r}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>,
              )}
              {dateInput("ms-result-date", t("materialSamples.field.resultDate"), "resultDate", {
                min: lastRound?.submittedDate,
                max: today,
              })}
              <div className="sm:col-span-2">
                {field(
                  "ms-comment",
                  t("materialSamples.field.comment"),
                  <Textarea
                    id="ms-comment"
                    aria-label={t("materialSamples.field.comment")}
                    value={v.comment}
                    maxLength={2000}
                    onChange={(e) => set({ comment: e.target.value })}
                  />,
                )}
              </div>
              <div className="sm:col-span-2">
                {field(
                  "ms-confirmation",
                  t("materialSamples.field.confirmation"),
                  <Input
                    id="ms-confirmation"
                    aria-label={t("materialSamples.field.confirmation")}
                    type="file"
                    accept={FILE_ACCEPT}
                    onChange={(e) => set({ confirmation: e.target.files?.[0] ?? null })}
                  />,
                )}
              </div>
            </div>
          ) : null}
          {step === "cancel"
            ? field(
                "ms-reason",
                t("materialSamples.field.cancelReason"),
                <Textarea
                  id="ms-reason"
                  aria-label={t("materialSamples.field.cancelReason")}
                  value={v.reason}
                  maxLength={500}
                  onChange={(e) => set({ reason: e.target.value })}
                />,
              )
            : null}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy}>
              {t(`materialSamples.confirm.${step}`)}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
