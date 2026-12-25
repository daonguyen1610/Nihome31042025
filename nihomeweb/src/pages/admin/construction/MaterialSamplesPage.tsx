import { useI18n } from "@/lib/i18n";
import { cloneElement, FormEvent, useCallback, useEffect, useState, type ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import { Ban, Check, Clock3, Download, FileText, Plus, X } from "lucide-react";
import { RecordHeader } from "@/components/admin/RecordHeader";
import { RecordStatusSummary } from "@/components/admin/RecordStatusSummary";
import { RecordFacts } from "@/components/admin/RecordFacts";
import { RecordAttachment, RecordTimeline } from "@/components/admin/RecordTimeline";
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
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";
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
import { MaterialSampleList, SampleDeadline } from "./MaterialSampleList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";

const RESULTS: MaterialSampleResult[] = ["Passed", "PassedWithComments", "Failed"];
const RECIPIENTS: MaterialSampleRecipient[] = ["Owner", "Consultant"];
// These two mirror MaterialSampleService.MaxFilesPerRound and BusinessDocumentStorageService.MaxFileSize; the server enforces them.
const MAX_FILES = 10;
const MAX_FILE_BYTES = 20 * 1024 * 1024;
const REQUIRED_DETAILS = [
  "name",
  "specification",
  "brand",
  "origin",
  "supplier",
  "usageLocation",
  "plannedSubmitDate",
] as const;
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
  const { has } = usePermissions();
  const [createProjectId, setCreateProjectId] = useState<number | null>(null);
  const recordId = Number(params.get("id")) || null;
  // `p` marks a slip opened from the project's list and keeps its page; otherwise Back goes to the register.
  const list = new URLSearchParams(params);
  list.delete("id");
  if (list.get("fromAll") === "1") list.delete("projectId");
  list.delete("fromAll");
  if (!list.has("p")) list.set("browse", "1");
  return (
    <ConstructionWorkspaceShell
      title={t("materialSamples.title")}
      description={t("materialSamples.description")}
      testId="material-samples-page"
      touchFriendly
      headerActions={({ projectId, closed }) =>
        !closed &&
        projectId != null &&
        has(ADMIN_PERMS.materialSamplesManage) && (
          <Button onClick={() => setCreateProjectId(projectId)}>
            <Plus className="mr-2 h-4 w-4" />
            {t("materialSamples.new")}
          </Button>
        )
      }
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
          <MaterialSampleList key={projectId ?? "all"} projectId={projectId} browse />
        ) : (
          <MaterialSamplesPanel
            key={projectId}
            projectId={projectId}
            closed={closed}
            closeCreate={createProjectId === projectId ? () => setCreateProjectId(null) : undefined}
          />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

const statusLabel = (item: MaterialSample) =>
  item.status === "Submitted"
    ? "materialSamples.view.Submitted"
    : `materialSamples.status.${item.status}`;

function MaterialSamplesPanel({
  projectId,
  closed,
  record,
  closeCreate,
}: {
  projectId: number;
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
  const [errorField, setErrorField] = useState<string | null>(null);
  const canManage = !closed && has(ADMIN_PERMS.materialSamplesManage);
  const step = canManage ? (closeCreate ? "create" : recordStep) : null;

  function closeStep() {
    closeCreate?.();
    setStep(null);
    setActionError(null);
    setErrorField(null);
  }

  const load = useCallback(async () => {
    if (!recordId) return;
    setLoading(true);
    setError(null);
    try {
      const { data } = await materialSamplesApi.list(projectId, { page: 1, recordId });
      setSelected(data[0] ?? null);
    } catch (cause) {
      setError(uiError(cause));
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

  async function run(action: () => Promise<{ data: MaterialSample }>, message: string) {
    setBusy(true);
    setActionError(null);
    setErrorField(null);
    try {
      const { data } = await action();
      if (record) setSelected(data);
      closeStep();
      if (!record) open(data.id);
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      const rejectedField = (cause as { response?: { data?: { field?: unknown } } })?.response?.data
        ?.field;
      if (typeof rejectedField === "string") setErrorField(rejectedField);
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

  if (record && loading && !selected) return <ListSkeleton rows={3} />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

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
                    {selected.name}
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
              actions={
                selected && canManage ? (
                  <Actions item={selected} busy={busy} onStep={setStep} />
                ) : undefined
              }
            />
            {selected && <SampleSummary item={selected} canManage={canManage} />}
          </div>
          {selected ? (
            <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1fr)_22rem]">
              <section className="erp-surface min-w-0 rounded-xl border border-border/80 bg-card p-4 sm:p-5">
                <h2 className="text-lg font-semibold leading-7">{t("materialSamples.rounds")}</h2>
                <Rounds
                  item={selected}
                  onDownload={(round, fileId, name) => void download(selected, round, fileId, name)}
                />
              </section>
              <Facts item={selected} />
            </div>
          ) : (
            <PageEmpty message={t("materialSamples.recordMissing")} />
          )}
        </>
      ) : (
        <MaterialSampleList
          projectId={projectId}
          canManage={canManage}
          toolbarActions={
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
          }
        />
      )}

      {step ? (
        <StepDialog
          key={`${step}-${selected?.id ?? "new"}`}
          step={step}
          item={step === "create" ? null : selected}
          options={options}
          busy={busy}
          error={actionError}
          errorField={errorField}
          onClearError={() => {
            setActionError(null);
            setErrorField(null);
          }}
          onClose={closeStep}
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
            await run(action, t(message));
          }}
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
  const title = waiting
    ? t("materialSamples.summary.waiting", {
        recipient: t(`materialSamples.recipient.${round.recipient}`),
        date: date(round.submittedDate),
      })
    : resultDate
      ? t("materialSamples.summary.resultOn", { date: date(resultDate) })
      : t(`materialSamples.summary.${item.status}`);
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
          {round?.resultComment && !waiting && (
            <p className="whitespace-pre-wrap break-words text-foreground">{round.resultComment}</p>
          )}
          {item.status === "Cancelled" && (
            <p>{t("materialSamples.cancelledNotice", { reason: item.cancelReason ?? "" })}</p>
          )}
        </>
      }
    />
  );
}

function Confirmation({
  round,
  onDownload,
}: {
  round: MaterialSampleRound;
  onDownload: DownloadRound;
}) {
  const { t } = useI18n();
  const file = round.confirmation;
  if (!file) return null;
  return (
    <RecordAttachment
      label={t("materialSamples.round.confirmation", { name: file.fileName })}
      onClick={() => onDownload(round, null, file.fileName)}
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
      groups={[
        {
          title: t("materialSamples.facts.material"),
          facts: [
            fact("specification", item.specification),
            fact("usageLocation", item.usageLocation),
          ],
        },
        {
          title: t("materialSamples.facts.supply"),
          facts: [
            fact("brand", item.brand),
            fact("origin", item.origin),
            fact("supplier", item.supplier),
          ],
        },
        {
          title: t("materialSamples.facts.planning"),
          facts: [
            fact("plannedSubmit", date(item.plannedSubmitDate)),
            fact("contractStart", date(item.contractStartDate)),
          ],
        },
        {
          title: t("materialSamples.col.boq"),
          facts: [
            {
              label: t("materialSamples.facts.boqItems"),
              value:
                item.boqLines.length > 0 ? (
                  <ul className="space-y-1">
                    {item.boqLines.map((line) => (
                      <li key={line.projectBoqLineId}>
                        <span className="font-mono text-xs">{line.itemCode}</span> ·{" "}
                        {line.description}
                      </li>
                    ))}
                  </ul>
                ) : null,
            },
          ],
        },
      ]}
    />
  );
}

function Rounds({ item, onDownload }: { item: MaterialSample; onDownload: DownloadRound }) {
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
        const changes = (["brand", "origin", "supplier", "usageLocation"] as const).filter(
          (field) => round[field] !== item[field],
        );
        return {
          id: round.id,
          icon: sampleIcon[status],
          title: t("materialSamples.round.heading", {
            round: round.round,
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
                </span>
              )}
            </>
          ),
          details:
            changes.length > 0 || round.resultComment ? (
              <>
                {changes.map((field) => (
                  <p key={field} className="break-words">
                    <span className="text-muted-foreground">
                      {t(`materialSamples.field.${field}`)}
                      {" · "}
                    </span>
                    {round[field] || t("common.empty")}
                  </p>
                ))}
                {round.resultComment && (
                  <p className="whitespace-pre-wrap break-words">{round.resultComment}</p>
                )}
              </>
            ) : null,
          attachments: (
            <>
              {round.files.map((file) => (
                <RecordAttachment
                  key={file.id}
                  label={file.fileName}
                  onClick={() => onDownload(round, file.id, file.fileName)}
                />
              ))}
              <Confirmation round={round} onDownload={onDownload} />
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
  errorField,
  onClearError,
  onClose,
  onSave,
}: {
  step: Step;
  item: MaterialSample | null;
  options: MaterialSampleBoqLineOption[];
  busy: boolean;
  error: string | null;
  errorField: string | null;
  onClearError: () => void;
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
  const [validated, setValidated] = useState(false);
  const set = (patch: Partial<Values>) => {
    setV((x) => ({ ...x, ...patch }));
    if (error) onClearError();
  };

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

  function validate(): Partial<Record<keyof Values, string>> {
    const required = "materialSamples.validation.fieldRequired";
    const fileSize = "materialSamples.validation.fileSize";
    const futureDate = "materialSamples.validation.futureDate";
    const errors: Partial<Record<keyof Values, string>> = {};
    if (step === "create" || step === "edit") {
      for (const key of REQUIRED_DETAILS) {
        if (!v[key].trim()) errors[key] = required;
      }
    } else if (step === "submit") {
      if (!v.submittedDate) errors.submittedDate = required;
      else if (v.submittedDate > today) errors.submittedDate = futureDate;
      if (!v.needByDate) errors.needByDate = required;
      else if (v.needByDate < v.submittedDate)
        errors.needByDate = "materialSamples.validation.needBy";
      if (v.files.length < 1 || v.files.length > MAX_FILES)
        errors.files = "materialSamples.validation.files";
      else if (v.files.some((file) => file.size > MAX_FILE_BYTES)) errors.files = fileSize;
    } else if (step === "result") {
      if (!v.resultDate) errors.resultDate = required;
      else if (v.resultDate > today) errors.resultDate = futureDate;
      else if (lastRound && v.resultDate < lastRound.submittedDate)
        errors.resultDate = "materialSamples.validation.resultDate";
      if (!v.confirmation) errors.confirmation = required;
      else if (v.confirmation.size > MAX_FILE_BYTES) errors.confirmation = fileSize;
      if (v.result !== "Passed" && !v.comment.trim())
        errors.comment = "materialSamples.validation.comment";
    } else if (!v.reason.trim()) {
      errors.reason = required;
    }
    return errors;
  }

  const errors = validated ? validate() : {};
  const fieldError = (key: keyof Values) =>
    errors[key] ? t(errors[key]) : errorField === key ? error : null;
  const errorText = (key: keyof Values) => {
    const message = fieldError(key);
    return (
      message && (
        <p id={`ms-${key}-error`} role="alert" className="text-sm text-danger-strong">
          {message}
        </p>
      )
    );
  };
  const fieldFeedback = (key: keyof Values, required: boolean, hint?: string) => ({
    "aria-required": required || undefined,
    "aria-invalid": Boolean(fieldError(key)) || undefined,
    "aria-describedby":
      [hint && `ms-${key}-hint`, fieldError(key) && `ms-${key}-error`].filter(Boolean).join(" ") ||
      undefined,
  });

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    const [firstError] = Object.keys(validate());
    setValidated(true);
    if (firstError) {
      if (error) onClearError();
      event.currentTarget.querySelector<HTMLElement>(`#ms-${firstError}`)?.focus();
    } else {
      onSave(v, idempotencyKey);
    }
  }

  const field = (
    key: keyof Values,
    label: string,
    control: JSX.Element,
    required = false,
    hint?: string,
  ) => (
    <div className="space-y-1.5">
      <Label htmlFor={`ms-${key}`}>
        {label}
        {required && (
          <span className="ml-0.5 text-destructive" aria-hidden="true">
            *
          </span>
        )}
      </Label>
      {control.type === Select
        ? control
        : cloneElement(control, fieldFeedback(key, required, hint))}
      {hint && (
        <p id={`ms-${key}-hint`} className="text-xs text-muted-foreground">
          {t(hint)}
        </p>
      )}
      {errorText(key)}
    </div>
  );
  const textInput = (key: keyof Values, label: string, maxLength: number) =>
    field(
      key,
      label,
      <Input
        id={`ms-${key}`}
        aria-label={label}
        value={v[key] as string}
        maxLength={maxLength}
        onChange={(e) => set({ [key]: e.target.value })}
      />,
      true,
    );
  const dateInput = (
    key: keyof Values,
    label: string,
    options: { min?: string; max?: string } = {},
  ) =>
    field(
      key,
      label,
      <Input
        id={`ms-${key}`}
        aria-label={label}
        type="date"
        {...options}
        value={v[key] as string}
        onChange={(e) => set({ [key]: e.target.value })}
      />,
      key !== "contractStartDate",
    );

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent
        aria-describedby={undefined}
        className="max-h-[90vh] overflow-y-auto sm:max-w-2xl"
        onEscapeKeyDown={(event) => busy && event.preventDefault()}
        onInteractOutside={(event) => busy && event.preventDefault()}
      >
        <DialogHeader>
          <DialogTitle>{t(`materialSamples.dialog.${step}`)}</DialogTitle>
        </DialogHeader>
        <form noValidate onSubmit={submit} className="space-y-3" aria-busy={busy}>
          {step === "create" || step === "edit" ? (
            <>
              <div className="grid gap-3 sm:grid-cols-2">
                <div className="sm:col-span-2">
                  {textInput("name", t("materialSamples.field.name"), 200)}
                </div>
                <div className="sm:col-span-2">
                  {field(
                    "specification",
                    t("materialSamples.field.specification"),
                    <Textarea
                      id="ms-specification"
                      aria-label={t("materialSamples.field.specification")}
                      value={v.specification}
                      maxLength={1000}
                      onChange={(e) => set({ specification: e.target.value })}
                    />,
                    true,
                  )}
                </div>
                {textInput("brand", t("materialSamples.field.brand"), 200)}
                {textInput("origin", t("materialSamples.field.origin"), 200)}
                {textInput("supplier", t("materialSamples.field.supplier"), 200)}
                {textInput("usageLocation", t("materialSamples.field.usageLocation"), 300)}
                {dateInput("contractStartDate", t("materialSamples.field.contractStart"))}
                {dateInput("plannedSubmitDate", t("materialSamples.field.plannedSubmit"))}
              </div>
              <fieldset
                className="space-y-2"
                aria-describedby={fieldError("boqLineIds") ? "ms-boqLineIds-error" : undefined}
              >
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
                {errorText("boqLineIds")}
              </fieldset>
            </>
          ) : null}
          {step === "submit" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {dateInput("submittedDate", t("materialSamples.field.submittedDate"), {
                max: today,
              })}
              {field(
                "recipient",
                t("materialSamples.field.recipient"),
                <Select
                  value={v.recipient}
                  onValueChange={(value) => set({ recipient: value as MaterialSampleRecipient })}
                >
                  <SelectTrigger
                    id="ms-recipient"
                    {...fieldFeedback("recipient", true)}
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
                true,
              )}
              {dateInput("needByDate", t("materialSamples.field.needBy"), {
                min: v.submittedDate,
              })}
              <div className="sm:col-span-2">
                {field(
                  "files",
                  t("materialSamples.field.files"),
                  <Input
                    id="ms-files"
                    aria-label={t("materialSamples.field.files")}
                    type="file"
                    multiple
                    accept={FILE_ACCEPT}
                    onChange={(e) => set({ files: Array.from(e.target.files ?? []) })}
                  />,
                  true,
                  "materialSamples.fileSizeHint",
                )}
              </div>
            </div>
          ) : null}
          {step === "result" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {field(
                "result",
                t("materialSamples.field.result"),
                <Select
                  value={v.result}
                  onValueChange={(value) => set({ result: value as MaterialSampleResult })}
                >
                  <SelectTrigger
                    id="ms-result"
                    {...fieldFeedback("result", true)}
                    aria-label={t("materialSamples.field.result")}
                  >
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
                true,
              )}
              {dateInput("resultDate", t("materialSamples.field.resultDate"), {
                min: lastRound?.submittedDate,
                max: today,
              })}
              <div className="sm:col-span-2">
                {field(
                  "comment",
                  t("materialSamples.field.comment"),
                  <Textarea
                    id="ms-comment"
                    aria-label={t("materialSamples.field.comment")}
                    value={v.comment}
                    maxLength={2000}
                    onChange={(e) => set({ comment: e.target.value })}
                  />,
                  v.result !== "Passed",
                )}
              </div>
              <div className="sm:col-span-2">
                {field(
                  "confirmation",
                  t("materialSamples.field.confirmation"),
                  <Input
                    id="ms-confirmation"
                    aria-label={t("materialSamples.field.confirmation")}
                    type="file"
                    accept={FILE_ACCEPT}
                    onChange={(e) => set({ confirmation: e.target.files?.[0] ?? null })}
                  />,
                  true,
                  "materialSamples.fileSizeHint",
                )}
              </div>
            </div>
          ) : null}
          {step === "cancel"
            ? field(
                "reason",
                t("materialSamples.field.cancelReason"),
                <Textarea
                  id="ms-reason"
                  aria-label={t("materialSamples.field.cancelReason")}
                  value={v.reason}
                  maxLength={500}
                  onChange={(e) => set({ reason: e.target.value })}
                />,
                true,
              )
            : null}
          {error && !errorField && (
            <p role="alert" className="text-sm text-danger-strong">
              {error}
            </p>
          )}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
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
