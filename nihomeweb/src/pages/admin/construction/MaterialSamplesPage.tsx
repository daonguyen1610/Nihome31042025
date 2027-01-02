import { useI18n } from "@/lib/i18n";
import { type FormEvent, useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import { Ban, Check, Clock3, Download, FileText, Plus, X } from "lucide-react";
import { isAxiosError } from "axios";
import { RecordHeader } from "@/components/admin/RecordHeader";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { refreshProjectDocumentIndex } from "@/hooks/useProjectDocumentIndex";
import { RecordStatusSummary } from "@/components/admin/RecordStatusSummary";
import { RecordFacts } from "@/components/admin/RecordFacts";
import { RecordAttachment, RecordTimeline } from "@/components/admin/RecordTimeline";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { extractApiField, extractDownloadError, isConcurrencyConflict } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";
import {
  materialSamplesApi,
  type MaterialSample,
  type MaterialSampleBoqLineOption,
  type MaterialSampleBuyerOption,
  type MaterialSampleLineResult,
  type MaterialSampleRecipient,
  type MaterialSampleResult,
  type MaterialSampleRound,
  type MaterialSampleRoundLine,
  type MaterialSampleStatus,
} from "@/services/materialSamplesApi";
import { MATERIAL_SAMPLE_STATUS_TONE } from "./constructionStatus";
import { ConstructionStatusBadge } from "./constructionUi";
import { MaterialSampleList, SampleDeadline } from "./MaterialSampleList";
import {
  editorRow,
  type Feedback,
  lineFeedbackId,
  MaterialSampleLinesEditor,
  SampleField,
  SampleLineCard,
  validateRows,
} from "./MaterialSampleLinesEditor";
import type { ConstructionWorkspaceShellProps } from "./ConstructionWorkspaceShell";

const RESULTS: MaterialSampleResult[] = ["Passed", "PassedWithComments", "Failed"];
const RECIPIENTS: MaterialSampleRecipient[] = ["Owner", "Consultant"];
// These two mirror MaterialSampleService.MaxFilesPerRound and BusinessDocumentStorageService.MaxFileSize; the server enforces them.
const MAX_FILES = 10;
const MAX_FILE_BYTES = 20 * 1024 * 1024;
const FILE_ACCEPT = ".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg";
const MAX_MATERIAL_CODE_LENGTH = 100;

function canEnterResultCode(
  line: MaterialSampleRoundLine | undefined,
  result: MaterialSampleResult | "",
) {
  return (
    !!line && !line.materialCode?.trim() && (result === "Passed" || result === "PassedWithComments")
  );
}

type Step = "create" | "edit" | "submit" | "result" | "cancel";

interface Values {
  submittedDate: string;
  recipient: MaterialSampleRecipient;
  needByDate: string;
  sampleBuyerUserId: string;
  sampleNeededOn: string;
  files: File[];
  results: (Omit<MaterialSampleLineResult, "result"> & { result: MaterialSampleResult | "" })[];
  resultDate: string;
  confirmation: File | null;
  reason: string;
}

export function useMaterialSamplesWorkspace(): Pick<
  ConstructionWorkspaceShellProps,
  "headerActions" | "recordView" | "children"
> {
  const { t } = useI18n();
  const [params, setParams] = useSearchParams();
  const { has } = usePermissions();
  const [createProjectId, setCreateProjectId] = useState<number | null>(null);
  useEffect(() => {
    const projectId = Number(params.get("projectId"));
    if (params.get("create") !== "1" || !Number.isSafeInteger(projectId) || projectId <= 0) return;
    if (has(ADMIN_PERMS.materialSamplesManage)) setCreateProjectId(projectId);
    const next = new URLSearchParams(params);
    next.delete("create");
    setParams(next, { replace: true });
  }, [has, params, setParams]);
  const recordId = Number(params.get("id")) || null;
  // `p` marks a slip opened from the project's list and keeps its page; otherwise Back goes to the register.
  const list = new URLSearchParams(params);
  list.delete("id");
  if (list.get("fromAll") === "1") list.delete("projectId");
  list.delete("fromAll");
  if (!list.has("p")) list.set("browse", "1");
  return {
    headerActions: ({ projectId, closed }) =>
      !closed &&
      projectId != null &&
      has(ADMIN_PERMS.materialSamplesManage) && (
        <Button onClick={() => setCreateProjectId(projectId)}>
          <Plus className="mr-2 h-4 w-4" />
          {t("materialSamples.new")}
        </Button>
      ),
    recordView: recordId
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
      : undefined,
    children: ({ projectId, browse, closed }) =>
      projectId == null ? (
        <MaterialSampleList key="all" projectId={null} browse />
      ) : (
        <MaterialSamplesPanel
          key={projectId}
          projectId={projectId}
          browse={browse}
          closed={closed}
          closeCreate={createProjectId === projectId ? () => setCreateProjectId(null) : undefined}
        />
      ),
  };
}

const statusLabel = (item: MaterialSample) =>
  item.status === "Submitted"
    ? "materialSamples.view.Submitted"
    : `materialSamples.status.${item.status}`;

function MaterialSamplesPanel({
  projectId,
  browse = false,
  closed,
  record,
  closeCreate,
}: {
  projectId: number;
  browse?: boolean;
  closed?: boolean;
  record?: { backTo: string; backLabel: string };
  closeCreate?: () => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [params, setParams] = useSearchParams();
  const recordId = record ? Number(params.get("id")) : null;
  const [selected, setSelected] = useState<MaterialSample | null>(null);
  const [options, setOptions] = useState<MaterialSampleBoqLineOption[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [recordStep, setStep] = useState<Step | null>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const canManage = !closed && has(ADMIN_PERMS.materialSamplesManage);
  const step = canManage ? (closeCreate ? "create" : recordStep) : null;

  function closeStep(refresh?: boolean) {
    closeCreate?.();
    setStep(null);
    setActionError(null);
    if (refresh) void load();
  }

  const load = useCallback(async () => {
    if (!recordId) return;
    setLoading(true);
    setError(null);
    try {
      const { data } = await materialSamplesApi.get(projectId, recordId);
      setSelected(data);
    } catch (cause) {
      if (isAxiosError(cause) && cause.response?.status === 404) setSelected(null);
      else setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [recordId, projectId, uiError]);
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
      if (!next.has("p")) next.set("p", "1");
      next.delete("browse");
      return next;
    });

  function saved(item: MaterialSample, message: string) {
    if (step === "submit" || step === "result") refreshProjectDocumentIndex(projectId);
    if (record) setSelected(item);
    else open(item.id);
    toast({ title: t(message) });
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

  async function exportDocument(
    format: "xlsx" | "docx",
    sample?: MaterialSample,
    roundId?: number,
  ) {
    setBusy(true);
    setActionError(null);
    try {
      const response = sample
        ? await materialSamplesApi.slip(projectId, sample.id, roundId)
        : await materialSamplesApi.exportRegister(projectId, format);
      const disposition = String(response.headers["content-disposition"] ?? "");
      const name =
        /filename="?([^";]+)"?/.exec(disposition)?.[1] ??
        (sample ? `TC-M06_${sample.code}.docx` : `TC-M05_VatLieu.${format}`);
      saveBlob(response.data, name);
      if (!sample) toast({ title: t("materialSamples.exported") });
    } catch (cause) {
      setActionError(await extractDownloadError(cause, t("common.error"), t));
    } finally {
      setBusy(false);
    }
  }

  if (record && loading && !selected) return <ListSkeleton rows={3} />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  return (
    <div className="min-w-0 space-y-4 [overflow-wrap:anywhere]" data-testid="material-samples">
      {actionError && !step ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {closed && !browse ? (
        <p className="text-sm text-muted-foreground">{t("materialSamples.error.projectClosed")}</p>
      ) : null}
      {record ? (
        <>
          <div
            ref={focusRecord}
            tabIndex={-1}
            className="erp-surface rounded-xl border border-border/80 border-t-[3px] border-t-accent-orange/50 bg-card p-4 focus:outline-none sm:p-5"
          >
            <RecordHeader
              backTo={record.backTo}
              backLabel={record.backLabel}
              title={
                selected ? (
                  <>
                    <span className="inline-flex whitespace-nowrap rounded-md border border-accent-orange/30 bg-accent-orange/10 px-2 py-0.5 align-middle font-mono text-xs font-medium text-orange-800">
                      {selected.code}
                    </span>{" "}
                    {selected.summary}
                  </>
                ) : (
                  t("materialSamples.title")
                )
              }
              badge={
                selected && (
                  <ConstructionStatusBadge tone={MATERIAL_SAMPLE_STATUS_TONE[selected.status]}>
                    {t(statusLabel(selected))}
                  </ConstructionStatusBadge>
                )
              }
              subtitle={
                selected && (
                  <>
                    {selected.status === "Failed" ? (
                      t("materialSamples.passedCount", {
                        passed: selected.lines.filter((line) => line.passed).length,
                        total: selected.lineCount,
                      })
                    ) : (
                      <>
                        {t("materialSamples.lineCountLabel")} · {formatNumber(selected.lineCount)}
                      </>
                    )}
                  </>
                )
              }
              actions={
                selected && canManage ? (
                  <Actions item={selected} busy={busy || loading} onStep={setStep} />
                ) : undefined
              }
            />
            {selected && <SampleSummary item={selected} canManage={canManage} />}
          </div>
          {selected ? (
            <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_22rem]">
              <div className="min-w-0 xl:col-start-2 xl:row-start-1">
                <Facts item={selected} />
              </div>
              <section className="erp-surface min-w-0 rounded-xl border border-border/80 bg-card p-4 sm:p-5 xl:col-start-1 xl:row-start-1">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h2 className="text-lg font-semibold leading-7">{t("materialSamples.rounds")}</h2>
                  {(selected.status === "Draft" ||
                    (selected.status === "Failed" &&
                      selected.lines.some((line) => !line.passed))) && (
                    <Button
                      variant="outline"
                      size="sm"
                      className="h-auto whitespace-normal"
                      disabled={busy}
                      onClick={() => void exportDocument("docx", selected)}
                    >
                      <Download aria-hidden />
                      {t("materialSamples.action.unsubmittedSlip")}
                    </Button>
                  )}
                </div>
                <Rounds
                  item={selected}
                  onSlip={(roundId) => void exportDocument("docx", selected, roundId)}
                  onDownload={(round, fileId, name) => void download(selected, round, fileId, name)}
                />
              </section>
            </div>
          ) : (
            <PageEmpty message={t("materialSamples.recordMissing")} />
          )}
        </>
      ) : (
        <MaterialSampleList
          projectId={projectId}
          browse={browse}
          canManage={!browse && canManage}
          toolbarActions={
            !browse && (
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button variant="outline" disabled={busy}>
                    <Download className="mr-2 h-4 w-4" />
                    {t("materialSamples.exportMenu")}
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="end">
                  <DropdownMenuItem onSelect={() => void exportDocument("xlsx")}>
                    {t("materialSamples.export")}
                  </DropdownMenuItem>
                  <DropdownMenuItem onSelect={() => void exportDocument("docx")}>
                    {t("materialSamples.exportWord")}
                  </DropdownMenuItem>
                </DropdownMenuContent>
              </DropdownMenu>
            )
          }
        />
      )}

      {step ? (
        <StepDialog
          key={`${step}-${selected?.id ?? "new"}`}
          projectId={projectId}
          step={step}
          item={step === "create" ? null : selected}
          options={options}
          onClose={closeStep}
          onSaved={saved}
        />
      ) : null}
    </div>
  );
}

const sampleIcon = {
  Draft: FileText,
  Submitted: Clock3,
  Passed: Check,
  PassedWithComments: Check,
  Failed: X,
  Cancelled: Ban,
};

type DownloadRound = (round: MaterialSampleRound, fileId: number | null, name: string) => void;

function SampleSummary({ item, canManage }: { item: MaterialSample; canManage: boolean }) {
  const { t, lang } = useI18n();
  const round = item.rounds.at(-1);
  const date = (value: string) => formatDate(value, lang, { timeZone: "UTC" });
  const waiting = round && item.status === "Submitted";
  const resultDate = round?.resultDate;
  const closedWithoutAnswer =
    (item.status === "Passed" || item.status === "PassedWithComments") &&
    round?.result === "Failed";
  const currentNumbers = new Set(item.lines.map((line) => line.lineNumber));
  const droppedLines = closedWithoutAnswer
    ? round.lines
        .filter((line) => !currentNumbers.has(line.lineNumber))
        .map(
          (line) =>
            `${t("materialSamples.lineNumber", { number: formatNumber(line.lineNumber) })} · ${line.name}`,
        )
        .join(", ")
    : "";
  const only = round?.lines.length === 1 ? round.lines[0] : null;
  // A slip closed by dropping its rejected line must not show that line's comment.
  const comment = only && currentNumbers.has(only.lineNumber) ? only.resultComment : null;
  const failedLines =
    item.status === "Failed" && round && round.lines.length > 1
      ? round.lines.filter((line) => line.result === "Failed")
      : [];
  const title = waiting
    ? t("materialSamples.summary.waiting", {
        recipient: t(`materialSamples.recipient.${round.recipient}`),
        date: date(round.submittedDate),
      })
    : resultDate
      ? t("materialSamples.summary.resultOn", { date: date(resultDate) })
      : item.status === "Draft" || item.status === "Cancelled"
        ? t(`materialSamples.summary.${item.status}`)
        : t(statusLabel(item));
  return (
    <RecordStatusSummary
      icon={sampleIcon[item.status]}
      title={title}
      details={
        <>
          {waiting && (
            <p>
              {t("materialSamples.summary.due", { date: date(round.needByDate) })}
              {" · "}
              <SampleDeadline
                status={item.status}
                needByDate={round.needByDate}
                daysUntilReply={item.daysUntilReply}
                lateDays={item.lateDays}
              />
            </p>
          )}
          {waiting && canManage && <p>{t("materialSamples.summary.recordAnswer")}</p>}
          {item.sampleNeededOn && (
            <p>
              {t("materialSamples.field.sampleNeededOn")}: {date(item.sampleNeededOn)}
              {item.sampleBuyerName && ` · ${item.sampleBuyerName}`}
            </p>
          )}
          {item.sampleOverdue && (
            <p className="text-warning-strong">{t("materialSamples.sampleOverdue")}</p>
          )}
          {canManage && item.status === "Failed" && item.lines.every((line) => line.passed) && (
            <p>{t("materialSamples.error.nothingToSubmit")}</p>
          )}
          {closedWithoutAnswer && <p>{t("materialSamples.summary.closedWithoutAnswer")}</p>}
          {droppedLines && (
            <p className="break-words">
              {t("materialSamples.summary.droppedLines", { lines: droppedLines })}
            </p>
          )}
          {comment && !waiting && (
            <p className="whitespace-pre-wrap break-words text-foreground">{comment}</p>
          )}
          {failedLines.length > 0 && (
            <div
              role="region"
              aria-label={t("materialSamples.result.Failed")}
              tabIndex={0}
              className="max-h-32 overflow-y-auto rounded-sm pr-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              <ul className="space-y-1 whitespace-pre-wrap text-foreground [overflow-wrap:anywhere]">
                {failedLines.map((line) => (
                  <li key={line.id}>
                    <span className="font-medium">
                      {t("materialSamples.lineNumber", { number: formatNumber(line.lineNumber) })}
                      {" · "}
                      {line.name}:
                    </span>{" "}
                    {line.resultComment}
                  </li>
                ))}
              </ul>
            </div>
          )}
          {item.status === "Cancelled" && (
            <p>{t("materialSamples.cancelledNotice", { reason: item.cancelReason ?? "" })}</p>
          )}
        </>
      }
    />
  );
}

function Facts({ item }: { item: MaterialSample }) {
  const { t, lang } = useI18n();
  const date = (value: string | null) =>
    value ? (
      <span className="font-mono tabular-nums">{formatDate(value, lang, { timeZone: "UTC" })}</span>
    ) : null;
  const fact = (field: string, value: ReactNode) => ({
    label: t(`materialSamples.field.${field}`),
    value: value || null,
  });
  return (
    <RecordFacts
      title={t("materialSamples.facts.title")}
      groups={item.lines.map((line) => ({
        title: t("materialSamples.lineNumber", { number: formatNumber(line.lineNumber) }),
        facts: [
          fact("name", line.name),
          fact("materialCode", line.materialCode),
          fact("specification", <span className="whitespace-pre-wrap">{line.specification}</span>),
          fact("usageLocation", line.usageLocation),
          fact("brand", line.brand),
          fact("origin", line.origin),
          fact("supplier", line.supplier),
          fact("plannedSubmit", date(line.plannedSubmitDate)),
          fact("contractStart", date(line.contractStartDate)),
          fact("note", line.note && <span className="whitespace-pre-wrap">{line.note}</span>),
          {
            label: t("materialSamples.facts.boqItems"),
            value: line.boqLines.length ? (
              <ul className="space-y-1">
                {line.boqLines.map((link) => (
                  <li key={link.projectBoqLineId}>
                    <span className="font-mono text-xs">{link.itemCode}</span> · {link.description}
                  </li>
                ))}
              </ul>
            ) : null,
          },
        ],
      }))}
    />
  );
}

function Rounds({
  item,
  onDownload,
  onSlip,
}: {
  item: MaterialSample;
  onDownload: DownloadRound;
  onSlip: (roundId: number) => void;
}) {
  const { t, lang } = useI18n();
  const date = (value: string) => (
    <time dateTime={value} className="font-mono tabular-nums">
      {formatDate(value, lang, { timeZone: "UTC" })}
    </time>
  );
  const meta = (key: string, value: string) => (
    <span>
      {t(`materialSamples.field.${key}`)}
      {" · "}
      {date(value)}
    </span>
  );
  if (item.rounds.length === 0) {
    return (
      <p className="bg-blueprint-grid mt-4 rounded-lg border border-dashed px-4 py-6 text-sm text-muted-foreground">
        {t("materialSamples.noRoundsNext")}
      </p>
    );
  }
  return (
    <RecordTimeline
      label={t("materialSamples.rounds")}
      entries={[...item.rounds].reverse().map((round) => {
        const status = round.result ?? "Submitted";
        const confirmation = round.confirmation;
        return {
          id: round.id,
          icon: sampleIcon[status],
          title: t("materialSamples.round.heading", {
            round: formatNumber(round.round),
            recipient: t(`materialSamples.recipient.${round.recipient}`),
          }),
          status: (
            <ConstructionStatusBadge tone={MATERIAL_SAMPLE_STATUS_TONE[status]}>
              {t(
                round.result
                  ? `materialSamples.result.${round.result}`
                  : "materialSamples.view.Submitted",
              )}
            </ConstructionStatusBadge>
          ),
          metadata: (
            <>
              {meta("submittedDate", round.submittedDate)}
              {round.submittedByName && (
                <span>
                  {t("materialSamples.round.submittedBy", { name: round.submittedByName })}
                </span>
              )}
              {meta("needBy", round.needByDate)}
              {round.resultDate && meta("resultDate", round.resultDate)}
              {round.resultRecordedByName && (
                <span>
                  {t("materialSamples.round.recordedBy", { name: round.resultRecordedByName })}
                  {round.resultRecordedAt && (
                    <>
                      {" · "}
                      <time dateTime={round.resultRecordedAt} className="font-mono tabular-nums">
                        {formatDateTime(round.resultRecordedAt, lang)}
                      </time>
                    </>
                  )}
                </span>
              )}
            </>
          ),
          details: (
            <div className="space-y-2">
              {round.lines.map((line) => (
                <SampleLineCard key={line.id} line={line} />
              ))}
            </div>
          ),
          attachments: (
            <>
              <Button
                variant="outline"
                size="sm"
                className="h-auto self-start whitespace-normal"
                onClick={() => onSlip(round.id)}
              >
                <Download aria-hidden />
                {t("materialSamples.action.slip")}
              </Button>
              {round.files.map((file) => (
                <div className="min-w-0 space-y-1" key={file.id}>
                  <RecordAttachment
                    label={file.fileName}
                    onClick={() => onDownload(round, file.id, file.fileName)}
                  />
                  <OwnedFileDriveActions
                    projectId={item.operationalProjectId}
                    entityType="MaterialSampleFile"
                    recordId={file.id}
                  />
                </div>
              ))}
              {confirmation && (
                <div className="min-w-0 space-y-1">
                  <RecordAttachment
                    label={t("materialSamples.round.confirmation", { name: confirmation.fileName })}
                    onClick={() => onDownload(round, null, confirmation.fileName)}
                  />
                  <OwnedFileDriveActions
                    projectId={item.operationalProjectId}
                    entityType="MaterialSampleRound"
                    recordId={round.id}
                  />
                </div>
              )}
            </>
          ),
        };
      })}
    />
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
      ...(item.lines.some((line) => !line.passed)
        ? [button("submit", "materialSamples.action.resubmit", true)]
        : []),
      button("edit", "materialSamples.action.edit"),
    ],
  };
  return next[item.status] ? <>{next[item.status]}</> : null;
}

function StepDialog({
  step: initialStep,
  projectId,
  item: initialItem,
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
  const confirm = useConfirm();
  const today = todayIsoDate();
  const codeLengthHint = t("materialSamples.maxCharacters", { max: MAX_MATERIAL_CODE_LENGTH });
  const [item, setItem] = useState(initialItem);
  const lastRound = item?.rounds[item.rounds.length - 1];
  const pending = item?.rounds.find((round) => !round.result);
  const formRef = useRef<HTMLFormElement>(null);
  const saving = useRef(false);
  const dirty = useRef({ lines: false, fields: false });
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
    sampleBuyerUserId: item?.sampleBuyerUserId?.toString() ?? "",
    sampleNeededOn: item?.sampleNeededOn ?? "",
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
  const [buyers, setBuyers] = useState<MaterialSampleBuyerOption[]>([]);
  const [buyerLoadError, setBuyerLoadError] = useState<string | null>(null);
  useEffect(() => {
    if (!editing) return;
    const controller = new AbortController();
    materialSamplesApi.buyers(projectId, controller.signal).then(
      ({ data }) => setBuyers(data),
      (cause) => {
        if (!controller.signal.aborted) setBuyerLoadError(uiError(cause));
      },
    );
    return () => controller.abort();
  }, [editing, projectId, uiError]);
  const savedLines = item?.lines.filter((line) => !line.passed) ?? [];
  function changed() {
    if (!stale) setError(null);
    setKey(randomId());
  }
  function set(patch: Partial<Values>) {
    dirty.current.fields = true;
    changed();
    setV((current) => ({ ...current, ...patch }));
  }
  async function dismiss() {
    if (saving.current) return;
    if (dirty.current.lines || dirty.current.fields) {
      const confirmed = await confirm(t("materialSamples.discardChanges"), {
        confirmLabel: t(stale ? "common.refresh" : "common.close"),
      });
      if (!confirmed) return;
    }
    onClose(stale);
  }
  useEffect(() => {
    if (!error || busy) return;
    const target = document.getElementById(error.id);
    if (target && formRef.current?.contains(target)) target.focus();
  }, [error, busy]);

  function problem(id: string, message: string) {
    setError({ id, message });
  }
  async function submit(event: FormEvent) {
    event.preventDefault();
    if (saving.current || stale) return;
    const required = t("materialSamples.validation.required");
    const results: MaterialSampleLineResult[] = [];
    if (editing) {
      if (Boolean(v.sampleBuyerUserId) !== Boolean(v.sampleNeededOn))
        return problem(
          v.sampleBuyerUserId ? "sampleNeededOn" : "sampleBuyerUserId",
          t("materialSamples.validation.preparationPair"),
        );
      if (v.sampleNeededOn && v.needByDate && v.sampleNeededOn > v.needByDate)
        return problem("sampleNeededOn", t("materialSamples.validation.preparationDate"));
      const invalid = validateRows(rows, t);
      if (invalid) return setError(invalid);
      if (item?.status === "Failed" && rows.every((row) => row.locked)) {
        const confirmed = await confirm(t("materialSamples.confirmApproval"), {
          destructive: false,
          confirmLabel: t("materialSamples.confirm.edit"),
        });
        if (!confirmed) return;
      }
    } else if (step === "submit") {
      if (!v.submittedDate) return problem("submittedDate", required);
      if (v.submittedDate > today)
        return problem("submittedDate", t("materialSamples.validation.futureDate"));
      if (!v.needByDate) return problem("needByDate", required);
      if (v.needByDate < v.submittedDate)
        return problem("needByDate", t("materialSamples.validation.needBy"));
      if (v.sampleNeededOn && v.needByDate < v.sampleNeededOn)
        return problem("needByDate", t("materialSamples.validation.preparationDate"));
      if (!v.files.length || v.files.length > MAX_FILES)
        return problem("files", t("materialSamples.validation.files"));
      if (v.files.some((file) => file.size > MAX_FILE_BYTES))
        return problem("files", t("materialSamples.validation.fileSize"));
    } else if (step === "result") {
      if (!v.results.length) return problem("ms-error", t("materialSamples.error.resultInvalid"));
      for (const [index, { roundLineId, result, comment, materialCode }] of v.results.entries()) {
        if (!result)
          return problem(`result-${roundLineId}-result`, t("materialSamples.error.resultInvalid"));
        if (result !== "Passed" && !comment.trim())
          return problem(`result-${roundLineId}-comment`, t("materialSamples.validation.comment"));
        const answer: MaterialSampleLineResult = { roundLineId, result, comment: comment.trim() };
        const code = materialCode?.trim();
        if (code && canEnterResultCode(pending?.lines[index], result)) {
          if (code.length > MAX_MATERIAL_CODE_LENGTH)
            return problem(`result-${roundLineId}-materialCode`, codeLengthHint);
          answer.materialCode = code;
        }
        results.push(answer);
      }
      if (!v.resultDate) return problem("resultDate", required);
      if (v.resultDate > today)
        return problem("resultDate", t("materialSamples.validation.futureDate"));
      if (pending && v.resultDate < pending.submittedDate)
        return problem("resultDate", t("materialSamples.validation.resultDate"));
      if (!v.confirmation) return problem("confirmation", required);
      if (v.confirmation.size > MAX_FILE_BYTES)
        return problem("confirmation", t("materialSamples.validation.fileSize"));
    } else if (!v.reason.trim()) return problem("reason", required);

    // An index identifies a position in this request, never the permanent line number.
    const keys =
      step === "result"
        ? results.map((x) => x.roundLineId)
        : step === "submit"
          ? [...savedLines].sort((a, b) => a.lineNumber - b.lineNumber).map((x) => String(x.id))
          : rows.map((x) => x.key);
    saving.current = true;
    setBusy(true);
    setError(null);
    try {
      const details = {
        sampleBuyerUserId: v.sampleBuyerUserId ? Number(v.sampleBuyerUserId) : null,
        sampleNeededOn: v.sampleNeededOn || null,
        lines: rows.map(({ input, locked }) =>
          locked
            ? input
            : {
                ...input,
                materialCode: input.materialCode?.trim() || null,
                name: input.name.trim(),
                specification: input.specification.trim(),
                brand: input.brand.trim(),
                origin: input.origin.trim(),
                supplier: input.supplier.trim(),
                usageLocation: input.usageLocation.trim(),
                note: input.note?.trim() || null,
                contractStartDate: input.contractStartDate || null,
              },
        ),
      };
      if (step === "create") {
        const { data } = await materialSamplesApi.create(projectId, details, key);
        onSaved(data, "materialSamples.saved");
      } else if (item) {
        const { id, rowVersion } = item;
        if (step === "edit") {
          const { data } = await materialSamplesApi.update(projectId, id, details, rowVersion, key);
          onSaved(data, "materialSamples.saved");
          if (
            initialStep === "submit" &&
            (data.status === "Draft" || data.status === "Failed") &&
            data.lines.some((line) => !line.passed)
          ) {
            dirty.current.lines = false;
            setItem(data);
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
      if (isConcurrencyConflict(cause)) {
        setStale(true);
        return problem("ms-error", t("common.error.CONCURRENT_UPDATE_RETRY"));
      }
      const message = uiError(cause);
      const field = extractApiField(cause) ?? "";
      const match = /^(lines|results)\[(\d+)\](?:\.(\w+))?$/.exec(field);
      if (match) {
        const [, collection, index, property] = match;
        const rowKey = keys[Number(index)];
        if (
          rowKey &&
          collection === "lines" &&
          (editing || step === "submit") &&
          rows.some((row) => row.key === rowKey)
        ) {
          if (step === "submit") {
            setKey(randomId());
            setStep("edit");
          }
          return problem(lineFeedbackId(rowKey, property), message);
        }
        if (rowKey && collection === "results" && step === "result")
          return problem(
            property === "result" || property === "comment" || property === "materialCode"
              ? `result-${rowKey}-${property}`
              : `result-${rowKey}`,
            message,
          );
      }
      const shared =
        step === "submit"
          ? ["submittedDate", "recipient", "needByDate", "files"]
          : step === "result"
            ? ["resultDate", "confirmation"]
            : step === "cancel"
              ? ["reason"]
              : ["sampleBuyerUserId", "sampleNeededOn"];
      problem(shared.includes(field) ? field : "ms-error", message);
    } finally {
      saving.current = false;
      setBusy(false);
    }
  }

  const dateInput = (
    id: "submittedDate" | "needByDate" | "resultDate" | "sampleNeededOn",
    label: string,
    min?: string,
    max?: string,
  ) => (
    <SampleField
      id={id}
      label={t(label)}
      required={id !== "sampleNeededOn" || Boolean(v.sampleBuyerUserId)}
      error={error}
      hint={
        id === "sampleNeededOn"
          ? t("materialSamples.hint.sampleNeededOn")
          : id === "needByDate"
            ? t("materialSamples.hint.replyNeededOn")
            : undefined
      }
    >
      {(props) => (
        <Input
          {...props}
          type="date"
          className="min-w-0"
          min={min}
          max={max}
          value={v[id]}
          onChange={(e) => set({ [id]: e.target.value })}
        />
      )}
    </SampleField>
  );

  return (
    <Dialog open onOpenChange={(open) => !open && void dismiss()}>
      <DialogContent
        className="construction-touch overscroll-contain sm:max-w-2xl [overflow-wrap:anywhere] max-md:[&_textarea]:text-base max-md:[&_[role=combobox]]:text-base"
        aria-describedby={undefined}
        onOpenAutoFocus={(event) => {
          const initialField =
            step === "submit"
              ? "submittedDate"
              : step === "result" && pending?.lines[0]
                ? `result-${pending.lines[0].id}-result`
                : null;
          const target = initialField && document.getElementById(initialField);
          if (target && formRef.current?.contains(target)) {
            event.preventDefault();
            target.focus();
          }
        }}
        onEscapeKeyDown={(event) => busy && event.preventDefault()}
        onInteractOutside={(event) => {
          if (saving.current || dirty.current.lines || dirty.current.fields) event.preventDefault();
        }}
      >
        <DialogHeader>
          <DialogTitle>{t(`materialSamples.dialog.${step}`)}</DialogTitle>
        </DialogHeader>
        <form ref={formRef} noValidate onSubmit={submit} className="space-y-3" aria-busy={busy}>
          {error?.id === "ms-error" && (
            <div id="ms-error" tabIndex={-1}>
              <AdminFieldError message={error.message} />
            </div>
          )}
          <fieldset disabled={busy} className="min-w-0 space-y-3">
            {editing && (
              <div className="grid gap-3 sm:grid-cols-2">
                <SampleField
                  id="sampleBuyerUserId"
                  required={Boolean(v.sampleNeededOn)}
                  label={t("materialSamples.field.sampleBuyer")}
                  error={error}
                >
                  {(props) => (
                    <Select
                      value={v.sampleBuyerUserId || "none"}
                      onValueChange={(value) =>
                        set({ sampleBuyerUserId: value === "none" ? "" : value })
                      }
                    >
                      <SelectTrigger {...props}>
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="none">{t("materialSamples.choose")}</SelectItem>
                        {item?.sampleBuyerUserId &&
                          !buyers.some((buyer) => buyer.id === item.sampleBuyerUserId) && (
                            <SelectItem value={String(item.sampleBuyerUserId)}>
                              {item.sampleBuyerName || item.sampleBuyerUserId}
                            </SelectItem>
                          )}
                        {buyers.map((buyer) => (
                          <SelectItem key={buyer.id} value={String(buyer.id)}>
                            {buyer.name}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  )}
                </SampleField>
                {dateInput(
                  "sampleNeededOn",
                  "materialSamples.field.sampleNeededOn",
                  undefined,
                  v.needByDate || undefined,
                )}
                {buyerLoadError && (
                  <p role="alert" className="text-sm text-danger-strong">
                    {buyerLoadError}
                  </p>
                )}
              </div>
            )}
            {editing && (
              <MaterialSampleLinesEditor
                item={item}
                rows={rows}
                options={options}
                error={error}
                onChange={(next) => {
                  dirty.current.lines = true;
                  changed();
                  setRows(next);
                }}
              />
            )}
            {initialStep === "submit" && (
              <fieldset disabled={editing} hidden={editing} className="min-w-0 space-y-3">
                <p className="text-sm font-medium">{t("materialSamples.linesToSubmit")}</p>
                {savedLines.map((line) => (
                  <SampleLineCard key={line.id} line={line} showBoqInSummary />
                ))}
                <p className="text-sm text-muted-foreground">
                  {t("materialSamples.submitLinesHint")}
                </p>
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
                <SampleField
                  id="files"
                  label={t("materialSamples.field.files")}
                  error={error}
                  hint={t("materialSamples.fileSizeHint")}
                >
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
                  const rowId = `result-${line.id}`;
                  const entry = v.results[index];
                  if (!entry) return null;
                  const rowError = error?.id === rowId ? error.message : null;
                  const update = (patch: Partial<MaterialSampleLineResult>) =>
                    set({ results: v.results.map((x) => (x === entry ? { ...x, ...patch } : x)) });
                  return (
                    <SampleLineCard key={line.id} line={line} showBoqInSummary>
                      {rowError && (
                        <div id={rowId} tabIndex={-1}>
                          <AdminFieldError message={rowError} />
                        </div>
                      )}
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
                      {canEnterResultCode(line, entry.result) && (
                        <SampleField
                          id={`${rowId}-materialCode`}
                          label={t("materialSamples.field.materialCode")}
                          required={false}
                          hint={`${t("materialSamples.resultCodeHint")} ${codeLengthHint}`}
                          error={error}
                        >
                          {(props) => (
                            <Input
                              {...props}
                              name={`results[${index}].materialCode`}
                              className="max-md:text-base"
                              maxLength={MAX_MATERIAL_CODE_LENGTH}
                              autoCapitalize="none"
                              spellCheck={false}
                              value={entry.materialCode ?? ""}
                              onChange={(e) => update({ materialCode: e.target.value })}
                            />
                          )}
                        </SampleField>
                      )}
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
                  hint={t("materialSamples.fileSizeHint")}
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
          <AdminFormFooter>
            <Button type="button" variant="outline" disabled={busy} onClick={() => void dismiss()}>
              {t(stale ? "common.refresh" : "common.cancel")}
            </Button>
            <Button type="submit" disabled={busy || stale}>
              {t(`materialSamples.confirm.${step}`)}
            </Button>
          </AdminFormFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
