import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Download, FileText, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import {
  MaterialSampleLinesEditor,
  SampleLineCard,
  SampleField,
  editorRow,
  validateRows,
  type Feedback,
} from "./MaterialSampleLinesEditor";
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
import { extractApiField, extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatNumber, formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { rowAction } from "@/lib/utils";
import { adminApi } from "@/services/adminApi";
import {
  materialSamplesApi,
  type MaterialSample,
  type MaterialSampleBoqLineOption,
  type MaterialSampleRecipient,
  type MaterialSampleLineResult,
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
const FILE_ACCEPT = ".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg";

type Step = "create" | "edit" | "submit" | "result" | "cancel";

interface Values {
  submittedDate: string;
  recipient: MaterialSampleRecipient;
  needByDate: string;
  files: File[];
  results: (Omit<MaterialSampleLineResult, "result"> & { result: MaterialSampleResult | "" })[];
  resultDate: string;
  confirmation: File | null;
  reason: string;
}

/** Trình duyệt mẫu vật tư (NICON PH-06): the slip a site sends to the owner or consultant for each material. */
export function MaterialSamplesPage() {
  const { t } = useI18n();
  return (
    <ConstructionWorkspaceShell
      title={t("materialSamples.title")}
      description={t("materialSamples.description")}
      testId="material-samples-page"
      touchFriendly
    >
      {({ projectId, browse }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList register="materialSamples" projectId={projectId} />
        ) : (
          <MaterialSamplesPanel key={projectId} projectId={projectId} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

function MaterialSamplesPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [params] = useSearchParams();
  const [items, setItems] = useState<MaterialSample[]>([]);
  const [options, setOptions] = useState<MaterialSampleBoqLineOption[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<number | null>(Number(params.get("id")) || null);
  const [step, setStep] = useState<Step | null>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [projectOpen, setProjectOpen] = useState(false);
  const mayManage = has(ADMIN_PERMS.materialSamplesManage);
  const canManage = mayManage && projectOpen;

  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("id");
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

  // The workspace scope exposes the project ID but not its lifecycle status.
  useEffect(() => {
    if (!mayManage) return;
    let active = true;
    async function loadOptions() {
      try {
        const { data } = await adminApi.getOperationalProject(projectId);
        if (!active || data.status === "Completed" || data.status === "Cancelled") return;
        setProjectOpen(true);
        const response = await materialSamplesApi.boqLines(projectId);
        if (active) setOptions(response.data);
      } catch (cause) {
        if (active) setActionError(uiError(cause));
      }
    }
    void loadOptions();
    return () => {
      active = false;
    };
  }, [projectId, mayManage, uiError]);

  function saved(data: MaterialSample, message: string) {
    if (!items.some((item) => item.id === data.id)) readTotal(total + 1);
    setItems((rows) =>
      rows.some((x) => x.id === data.id)
        ? rows.map((x) => (x.id === data.id ? data : x))
        : [data, ...rows],
    );
    setSelectedId(data.id);
    toast({ title: t(message), description: t(`materialSamples.status.${data.status}`) });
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

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  const selected = items.find((x) => x.id === selectedId) ?? null;
  const date = (value: string | null) =>
    value ? formatDate(value, lang, { timeZone: "UTC" }) : "—";
  const statusBadge = (item: MaterialSample) => (
    <ConstructionStatusBadge tone={MATERIAL_SAMPLE_STATUS_TONE[item.status] ?? "muted"}>
      {t(`materialSamples.status.${item.status}`)}
    </ConstructionStatusBadge>
  );

  return (
    <div className="min-w-0 space-y-4 [overflow-wrap:anywhere]" data-testid="material-samples">
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      <div className="flex flex-wrap justify-end gap-2 [&>button]:h-auto [&>button]:whitespace-normal">
        <Button variant="outline" onClick={() => void exportRegister("xlsx")} disabled={busy}>
          <Download className="mr-2 h-4 w-4" />
          {t("materialSamples.export")}
        </Button>
        <Button variant="outline" onClick={() => void exportRegister("docx")} disabled={busy}>
          <Download className="mr-2 h-4 w-4" />
          {t("materialSamples.exportWord")}
        </Button>
        {canManage ? (
          <Button onClick={() => setStep("create")} disabled={busy}>
            <Plus className="mr-2 h-4 w-4" />
            {t("materialSamples.new")}
          </Button>
        ) : null}
      </div>
      {actionError ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {items.length === 0 ? (
        <PageEmpty
          message={t(canManage ? "materialSamples.emptyManage" : "materialSamples.empty")}
        />
      ) : (
        <>
          <div className="space-y-2 sm:hidden">
            {items.map((item) => (
              <button
                key={item.id}
                type="button"
                aria-pressed={selectedId === item.id}
                onClick={() => setSelectedId(item.id)}
                className="block w-full space-y-1 rounded-md border bg-card p-3 text-left text-sm aria-pressed:border-brand"
              >
                <span className="block font-semibold">
                  {item.code} · {item.summary}
                </span>
                <span className="block">
                  {t("materialSamples.lineCountLabel")} · {formatNumber(item.lineCount)}
                </span>
                <span className="block">
                  {t("materialSamples.col.needBy")} · {date(item.needByDate)}
                </span>
                {statusBadge(item)}
                {item.lateDays > 0 && (
                  <span className="block text-danger-strong">
                    {t("materialSamples.late", { days: formatNumber(item.lateDays) })}
                  </span>
                )}
              </button>
            ))}
          </div>
          <div className="erp-surface hidden overflow-x-auto rounded-xl border border-border/80 bg-card sm:block">
            <table className="w-full text-sm">
              <thead className="border-b border-border/80 bg-workspace/90 text-left text-xs font-medium text-muted-foreground">
                <tr>
                  <th className="px-4 py-3 font-medium">{t("materialSamples.col.number")}</th>
                  <th className="px-4 py-3 font-medium">{t("materialSamples.col.material")}</th>
                  <th className="hidden px-4 py-3 font-medium sm:table-cell">
                    {t("materialSamples.lineCountLabel")}
                  </th>
                  <th className="hidden px-4 py-3 font-medium sm:table-cell">
                    {t("materialSamples.col.needBy")}
                  </th>
                  <th className="px-4 py-3 font-medium">{t("materialSamples.col.status")}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border/70">
                {items.map((item) => (
                  <tr
                    key={item.id}
                    className={`cursor-pointer ${item.id === selectedId ? "bg-warning-soft" : ""}`}
                    {...rowAction(() => setSelectedId(item.id))}
                  >
                    <td className="whitespace-nowrap px-4 py-3">
                      <span className="inline-flex rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong">
                        {item.code}
                      </span>
                    </td>
                    <td className="min-w-[10rem] px-4 py-3 sm:min-w-[14rem]">
                      <span className="block font-medium text-foreground">{item.summary}</span>
                    </td>
                    <td className="px-4 py-3 tabular-nums">{formatNumber(item.lineCount)}</td>
                    <td className="hidden whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums sm:table-cell">
                      {date(item.needByDate)}
                    </td>
                    <td className="px-4 py-3">
                      {statusBadge(item)}
                      {item.lateDays > 0 ? (
                        <span className="mt-1 block text-xs font-semibold text-danger-strong">
                          {t("materialSamples.late", { days: formatNumber(item.lateDays) })}
                        </span>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {selected ? (
        <section
          className="erp-surface animate-erp-reveal space-y-3 rounded-xl border border-border/80 border-t-[3px] border-t-warning/50 bg-card p-5"
          aria-live="polite"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="space-y-1">
              <h2 className="font-semibold">
                {selected.code}. {selected.summary}
              </h2>
            </div>
            {statusBadge(selected)}
          </div>
          {canManage ? <Actions item={selected} busy={busy} onStep={setStep} /> : null}
          {selected.lines.map((line) => (
            <SampleLineCard key={line.id} line={line} />
          ))}
          {selected.status === "Cancelled" ? (
            <p className="text-sm text-muted-foreground">
              {t("materialSamples.cancelledNotice", { reason: selected.cancelReason ?? "" })}
            </p>
          ) : null}
          <Rounds
            item={selected}
            onDownload={(round, fileId, name) => void download(selected, round, fileId, name)}
          />
        </section>
      ) : null}

      {step && canManage && (
        <StepDialog
          key={step}
          projectId={projectId}
          step={step}
          item={step === "create" ? null : selected}
          options={options}
          onClose={(refresh) => {
            setStep(null);
            setActionError(null);
            if (refresh) void load();
          }}
          onSaved={saved}
        />
      )}
    </div>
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
  return (
    <ol className="space-y-3" aria-label={t("materialSamples.rounds")}>
      {item.rounds.map((round) => (
        <li key={round.id} className="space-y-1 rounded-md border p-3 text-sm">
          <p className="font-medium">
            {t("materialSamples.round.title", {
              round: formatNumber(round.round),
              recipient: t(`materialSamples.recipient.${round.recipient}`),
              date: date(round.submittedDate),
              needBy: date(round.needByDate),
            })}
          </p>
          {round.lines.map((line) => (
            <SampleLineCard key={line.id} line={line} />
          ))}
          <div className="flex flex-wrap gap-2">
            {round.files.map((file) => (
              <Button
                key={file.id}
                variant="outline"
                className="h-auto max-w-full whitespace-normal text-left"
                size="sm"
                onClick={() => onDownload(round, file.id, file.fileName)}
              >
                <FileText className="mr-2 h-4 w-4" />
                {file.fileName}
              </Button>
            ))}
          </div>
          {round.result ? (
            <>
              <p
                className={`whitespace-pre-wrap font-medium ${round.result === "Failed" ? "text-danger-strong" : ""}`}
              >
                {t("materialSamples.round.result", {
                  result: t(`materialSamples.result.${round.result}`),
                  date: round.resultDate ? date(round.resultDate) : "",
                  comment: "",
                })}
              </p>
              {round.confirmation ? (
                <Button
                  variant="outline"
                  className="h-auto max-w-full whitespace-normal break-all text-left"
                  size="sm"
                  onClick={() => onDownload(round, null, round.confirmation!.fileName)}
                >
                  <FileText className="mr-2 h-4 w-4" />
                  {t("materialSamples.round.confirmation", { name: round.confirmation.fileName })}
                </Button>
              ) : null}
            </>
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
      className="h-auto max-w-full whitespace-normal"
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
  return <div className="flex flex-wrap gap-2">{next[item.status]}</div>;
}

function StepDialog({
  step: initialStep,
  projectId,
  item,
  options,
  onClose,
  onSaved,
}: {
  step: Step;
  projectId: number;
  item: MaterialSample | null;
  options: MaterialSampleBoqLineOption[];
  onClose: (refresh?: boolean) => void;
  onSaved: (item: MaterialSample, message: string) => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const today = todayIsoDate();
  const lastRound = item?.rounds[item.rounds.length - 1];
  const pending = item?.rounds.find((round) => !round.result);
  const [step, setStep] = useState(initialStep);
  const [busy, setBusy] = useState(false);
  const [key, setKey] = useState(randomId);
  const [stale, setStale] = useState(false);
  const [error, setError] = useState<Feedback>(null);
  const [rows, setRows] = useState(() => (item ? item.lines.map(editorRow) : [editorRow()]));
  const [v, setV] = useState<Values>(() => ({
    submittedDate: today,
    recipient: lastRound?.recipient ?? "Owner",
    needByDate: item?.needByDate ?? "",
    files: [],
    results:
      pending?.lines.map((line) => ({
        roundLineId: String(line.id),
        result: "",
        comment: "",
      })) ?? [],
    resultDate: today,
    confirmation: null,
    reason: "",
  }));
  const editing = step === "create" || step === "edit";
  const savedLines = [...(item?.lines ?? [])].sort((a, b) => a.lineNumber - b.lineNumber);
  const missingCode = savedLines.find((line) => !line.materialCode?.trim());
  function changed() {
    setError(null);
    setKey(randomId());
  }
  function set(patch: Partial<Values>) {
    changed();
    setV((current) => ({ ...current, ...patch }));
  }
  useEffect(() => {
    if (!error || busy) return;
    const control = document.getElementById(error.id);
    if (!control && error.id !== "ms-error") {
      setError({ id: "ms-error", message: error.message });
      return;
    }
    control?.focus();
    control?.scrollIntoView({ block: "center" });
  }, [error, busy]);

  function problem(id: string, message: string) {
    setError({ id, message });
  }
  function editCode(id: number) {
    setStep("edit");
    problem(`line-${id}-materialCode`, t("materialSamples.codeRequired"));
  }
  async function submit(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    const required = t("materialSamples.validation.required");
    const results: MaterialSampleLineResult[] = [];
    if (editing) {
      const invalid = validateRows(rows, t);
      if (invalid) return setError(invalid);
    } else if (step === "submit") {
      if (missingCode) return editCode(missingCode.id);
      if (!v.submittedDate) return problem("submittedDate", required);
      if (v.submittedDate > today)
        return problem("submittedDate", t("materialSamples.error.dateInvalid"));
      if (!v.needByDate) return problem("needByDate", required);
      if (v.needByDate < v.submittedDate)
        return problem("needByDate", t("materialSamples.validation.needBy"));
      if (!v.files.length || v.files.length > MAX_FILES)
        return problem("files", t("materialSamples.validation.files"));
      if (v.files.some((file) => file.size > MAX_FILE_BYTES))
        return problem("files", t("materialSamples.validation.fileSize"));
    } else if (step === "result") {
      if (!v.results.length) return problem("ms-error", t("materialSamples.error.resultInvalid"));
      for (const { roundLineId, result, comment } of v.results) {
        if (!result)
          return problem(`result-${roundLineId}-result`, t("materialSamples.error.resultInvalid"));
        if (result !== "Passed" && !comment.trim())
          return problem(`result-${roundLineId}-comment`, t("materialSamples.validation.comment"));
        results.push({ roundLineId, result, comment: comment.trim() });
      }
      if (!v.resultDate) return problem("resultDate", required);
      if (v.resultDate > today || (pending && v.resultDate < pending.submittedDate))
        return problem("resultDate", t("materialSamples.error.dateInvalid"));
      if (!v.confirmation) return problem("confirmation", required);
      if (v.confirmation.size > MAX_FILE_BYTES)
        return problem("confirmation", t("materialSamples.validation.fileSize"));
    } else if (!v.reason.trim()) return problem("reason", required);

    // An index identifies a position in this request, never the permanent line number.
    const keys =
      step === "result"
        ? results.map((x) => x.roundLineId)
        : step === "submit"
          ? savedLines.map((x) => String(x.id))
          : rows.map((x) => x.key);
    setBusy(true);
    setError(null);
    try {
      const details = {
        lines: rows.map(({ input }) => ({
          ...input,
          materialCode: input.materialCode?.trim() || null,
          note: input.note?.trim() || null,
          contractStartDate: input.contractStartDate || null,
        })),
      };
      if (step === "create") {
        const { data } = await materialSamplesApi.create(projectId, details, key);
        onSaved(data, "materialSamples.saved");
      } else if (item) {
        const { id, rowVersion } = item;
        if (step === "edit") {
          const { data } = await materialSamplesApi.update(projectId, id, details, rowVersion, key);
          onSaved(data, "materialSamples.saved");
          if (initialStep === "submit") {
            setRows(data.lines.map(editorRow));
            setStep("submit");
            changed();
            requestAnimationFrame(() => document.getElementById("submittedDate")?.focus());
            return;
          }
        } else if (step === "submit") {
          const { submittedDate, recipient, needByDate, files } = v;
          const { data } = await materialSamplesApi.submit(
            projectId,
            id,
            { submittedDate, recipient, needByDate },
            files,
            rowVersion,
            key,
          );
          onSaved(data, "materialSamples.submitted");
        } else if (step === "result") {
          const { data } = await materialSamplesApi.recordResult(
            projectId,
            id,
            { resultDate: v.resultDate, results },
            v.confirmation!,
            rowVersion,
            key,
          );
          onSaved(data, "materialSamples.resultRecorded");
        } else {
          const { data } = await materialSamplesApi.cancel(
            projectId,
            id,
            v.reason.trim(),
            rowVersion,
            key,
          );
          onSaved(data, "materialSamples.cancelled");
        }
      }
      onClose();
    } catch (cause) {
      const message = uiError(cause);
      if ((cause as { response?: { status?: number } })?.response?.status === 409) setStale(true);
      const field = extractApiField(cause) ?? "";
      const match = /^(lines|results)\[(\d+)\]\.(\w+)$/.exec(field);
      if (match) {
        const [, collection, index, property] = match;
        const rowKey = keys[Number(index)];
        if (
          rowKey &&
          collection === "lines" &&
          (editing || step === "submit") &&
          rows.some((row) => row.key === rowKey && Object.hasOwn(row.input, property))
        ) {
          if (step === "submit") {
            setKey(randomId());
            setStep("edit");
          }
          return problem(`line-${rowKey}-${property}`, message);
        }
        if (
          rowKey &&
          collection === "results" &&
          step === "result" &&
          (property === "result" || property === "comment")
        )
          return problem(`result-${rowKey}-${property}`, message);
      }
      const shared =
        step === "submit"
          ? ["submittedDate", "recipient", "needByDate", "files"]
          : step === "result"
            ? ["resultDate", "confirmation"]
            : step === "cancel"
              ? ["reason"]
              : [];
      problem(shared.includes(field) ? field : "ms-error", message);
    } finally {
      setBusy(false);
    }
  }

  const dateInput = (
    id: "submittedDate" | "needByDate" | "resultDate",
    label: string,
    min?: string,
    max?: string,
  ) => (
    <SampleField id={id} label={t(label)} error={error}>
      {(props) => (
        <Input
          {...props}
          type="date"
          min={min}
          max={max}
          value={v[id]}
          onChange={(e) => set({ [id]: e.target.value })}
        />
      )}
    </SampleField>
  );

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose(stale)}>
      <DialogContent className="sm:max-w-2xl [overflow-wrap:anywhere]" aria-describedby={undefined}>
        <DialogHeader>
          <DialogTitle>{t(`materialSamples.dialog.${step}`)}</DialogTitle>
        </DialogHeader>
        <form noValidate onSubmit={submit} className="space-y-3">
          {error?.id === "ms-error" && (
            <p id="ms-error" tabIndex={-1} role="alert" className="text-sm text-danger-strong">
              {error.message}
            </p>
          )}
          <fieldset disabled={busy} className="min-w-0 space-y-3">
            {editing && (
              <MaterialSampleLinesEditor
                item={item}
                rows={rows}
                options={options}
                error={error}
                onChange={(next) => {
                  changed();
                  setRows(next);
                }}
              />
            )}
            {initialStep === "submit" && (
              <fieldset disabled={editing} hidden={editing} className="min-w-0 space-y-3">
                {missingCode && (
                  <div className="space-y-2">
                    <p className="text-sm text-danger-strong">
                      {t("materialSamples.codeRequired")}
                    </p>
                    <Button
                      type="button"
                      variant="outline"
                      onClick={() => editCode(missingCode.id)}
                    >
                      {t("materialSamples.action.edit")}
                    </Button>
                  </div>
                )}
                {savedLines.map((line) => (
                  <SampleLineCard key={line.id} line={line} />
                ))}
                <p className="text-sm text-muted-foreground">{t("materialSamples.submitHint")}</p>
                <div className="grid gap-3 sm:grid-cols-2">
                  {dateInput(
                    "submittedDate",
                    "materialSamples.field.submittedDate",
                    undefined,
                    today,
                  )}
                  <SampleField
                    id="recipient"
                    label={t("materialSamples.field.recipient")}
                    error={error}
                  >
                    {(props) => (
                      <Select
                        disabled={busy}
                        value={v.recipient}
                        onValueChange={(value) =>
                          set({ recipient: value as MaterialSampleRecipient })
                        }
                      >
                        <SelectTrigger {...props}>
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {RECIPIENTS.map((r) => (
                            <SelectItem key={r} value={r}>
                              {t(`materialSamples.recipient.${r}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    )}
                  </SampleField>
                  {dateInput("needByDate", "materialSamples.field.needBy", v.submittedDate)}
                </div>
                <SampleField id="files" label={t("materialSamples.field.files")} error={error}>
                  {(props) => (
                    <Input
                      {...props}
                      type="file"
                      multiple
                      accept={FILE_ACCEPT}
                      onChange={(e) => set({ files: Array.from(e.target.files ?? []) })}
                    />
                  )}
                </SampleField>
                {v.files.length > 0 && (
                  <ul className="text-sm">
                    {v.files.map((file, i) => (
                      <li key={i}>{file.name}</li>
                    ))}
                  </ul>
                )}
              </fieldset>
            )}
            {step === "result" && (
              <>
                {pending?.lines.map((line, index) => {
                  const entry = v.results[index];
                  const update = (patch: Partial<MaterialSampleLineResult>) =>
                    set({ results: v.results.map((x) => (x === entry ? { ...x, ...patch } : x)) });
                  return (
                    <SampleLineCard key={line.id} line={line}>
                      <SampleField
                        id={`result-${line.id}-result`}
                        label={t("materialSamples.field.result")}
                        error={error}
                      >
                        {(props) => (
                          <Select
                            disabled={busy}
                            value={entry.result}
                            onValueChange={(value) =>
                              update({ result: value as MaterialSampleResult })
                            }
                          >
                            <SelectTrigger {...props}>
                              <SelectValue placeholder={t("materialSamples.choose")} />
                            </SelectTrigger>
                            <SelectContent>
                              {RESULTS.map((r) => (
                                <SelectItem key={r} value={r}>
                                  {t(`materialSamples.result.${r}`)}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        )}
                      </SampleField>
                      <SampleField
                        id={`result-${line.id}-comment`}
                        label={t("materialSamples.field.comment")}
                        required={!!entry.result && entry.result !== "Passed"}
                        error={error}
                      >
                        {(props) => (
                          <Textarea
                            {...props}
                            maxLength={2000}
                            value={entry.comment}
                            onChange={(e) => update({ comment: e.target.value })}
                          />
                        )}
                      </SampleField>
                    </SampleLineCard>
                  );
                })}
                {dateInput(
                  "resultDate",
                  "materialSamples.field.resultDate",
                  pending?.submittedDate,
                  today,
                )}
                <SampleField
                  id="confirmation"
                  label={t("materialSamples.field.confirmation")}
                  error={error}
                >
                  {(props) => (
                    <Input
                      {...props}
                      type="file"
                      accept={FILE_ACCEPT}
                      onChange={(e) => set({ confirmation: e.target.files?.[0] ?? null })}
                    />
                  )}
                </SampleField>
              </>
            )}
            {step === "cancel" && (
              <SampleField
                id="reason"
                label={t("materialSamples.field.cancelReason")}
                error={error}
              >
                {(props) => (
                  <Textarea
                    {...props}
                    value={v.reason}
                    maxLength={500}
                    onChange={(e) => set({ reason: e.target.value })}
                  />
                )}
              </SampleField>
            )}
          </fieldset>
          <DialogFooter>
            <Button type="button" variant="outline" disabled={busy} onClick={() => onClose(stale)}>
              {t("common.cancel")}
            </Button>
            <Button
              type="submit"
              disabled={busy || (step === "submit" && !!missingCode)}
              className="h-auto whitespace-normal"
            >
              {t(`materialSamples.confirm.${step}`)}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
