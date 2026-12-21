import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Download, FileText, Plus } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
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
import { formatDate, formatDateTime, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { rowAction } from "@/lib/utils";
import {
  siteSubmittalsApi,
  type SiteSubmittal,
  type SiteSubmittalMember,
  type SiteSubmittalRound,
  type SiteSubmittalSource,
  type SiteSubmittalStatus,
} from "@/services/siteSubmittalsApi";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";

const STATUS_TONE: Record<SiteSubmittalStatus, string> = {
  Planned: "border-border text-muted-foreground",
  Submitted: "border-info/40 text-info-strong",
  ChangesRequested: "border-warning/40 text-warning-strong",
  Approved: "border-success/40 text-success-strong",
  Distributed: "border-success/40 text-success-strong",
  Recalled: "border-danger/40 text-danger-strong",
  Cancelled: "border-border text-muted-foreground",
};

const PLAN_SOURCES: SiteSubmittalSource[] = ["Nicon", "Subcontractor"];
const ISSUED_SOURCES: SiteSubmittalSource[] = ["Owner", "Consultant"];

type Step =
  | "plan"
  | "edit"
  | "issued"
  | "submit"
  | "changes"
  | "approve"
  | "distribute"
  | "recall"
  | "cancel";

interface Values {
  workItem: string;
  source: SiteSubmittalSource;
  contractStartDate: string;
  plannedSubmitDate: string;
  responsibleUserId: number;
  note: string;
  issuer: string;
  receivedDate: string;
  submittedDate: string;
  recipient: string;
  approvalRequiredDate: string;
  reviewedAt: string;
  reviewComment: string;
  reason: string;
  recipientUserIds: number[];
  file: File | null;
}

/** The latest round carries the opinion, approval and recipients the next step builds on. */
const latestRound = (item: SiteSubmittal) => item.submissions[item.submissions.length - 1] ?? null;

/** Sổ shop drawing (NICON PH-07): the TC-M04 register of drawings a site submits for approval. */
export function SiteSubmittalsPage() {
  const { t } = useI18n();
  return (
    <ConstructionWorkspaceShell
      title={t("siteSubmittals.title")}
      description={t("siteSubmittals.description")}
      testId="site-submittals-page"
      touchFriendly
    >
      {({ projectId, browse }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList
            key={projectId}
            register="siteSubmittals"
            projectId={projectId}
          />
        ) : (
          <SiteSubmittalsPanel key={projectId} projectId={projectId} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

function SiteSubmittalsPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [params] = useSearchParams();
  const [items, setItems] = useState<SiteSubmittal[]>([]);
  const [members, setMembers] = useState<SiteSubmittalMember[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<number | null>(Number(params.get("id")) || null);
  const [step, setStep] = useState<Step | null>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const canManage = has(ADMIN_PERMS.shopDrawingsManage);

  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("id");
  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [list, people] = await Promise.all([
        siteSubmittalsApi.list(projectId, { page, recordId }),
        siteSubmittalsApi.members(projectId),
      ]);
      readTotal(list.headers["x-total-count"]);
      setItems(list.data);
      setMembers(people.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [page, recordId, readTotal, projectId, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  async function run(action: () => Promise<{ data: SiteSubmittal }>, message: string) {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      setItems((rows) =>
        rows.some((x) => x.id === data.id)
          ? rows.map((x) => (x.id === data.id ? data : x))
          : [...rows, data],
      );
      setSelectedId(data.id);
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      // Another user changed the row: load it again so the next try carries the current version.
      if ((cause as { response?: { status?: number } }).response?.status === 409) void load();
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function exportRegister() {
    setBusy(true);
    setActionError(null);
    try {
      const response = await siteSubmittalsApi.exportRegister(projectId);
      const disposition = String(response.headers["content-disposition"] ?? "");
      const name = /filename="?([^";]+)"?/.exec(disposition)?.[1] ?? "TC-M04_ShopDrawings.xlsx";
      saveBlob(response.data, name);
      toast({ title: t("siteSubmittals.exported") });
    } catch (cause) {
      setActionError(await extractDownloadError(cause, t("common.error"), t));
    } finally {
      setBusy(false);
    }
  }

  async function download(item: SiteSubmittal, round: SiteSubmittalRound, approved: boolean) {
    setActionError(null);
    try {
      const response = await siteSubmittalsApi.file(projectId, item.id, round.id, approved);
      saveBlob(response.data, (approved ? round.approvedFileName : round.fileName) ?? "file");
    } catch (cause) {
      setActionError(await extractDownloadError(cause, t("common.error"), t));
    }
  }

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  const selected = items.find((x) => x.id === selectedId) ?? null;
  const date = (value: string | null) =>
    value ? formatDate(value, lang, { timeZone: "UTC" }) : "—";
  const sourceLabel = (source: SiteSubmittalSource) => t(`siteSubmittals.source.${source}`);
  // The register shows why a row is recalled or cancelled, so nobody builds from a withdrawn copy.
  const statusDetail = (item: SiteSubmittal) => {
    const recalled =
      item.status === "Recalled" ? item.submissions.findLast((x) => x.recalledAt) : undefined;
    const text = recalled
      ? t("siteSubmittals.recallInfo", {
          date: formatDateTime(recalled.recalledAt!, lang),
          name: recalled.recalledByName ?? "",
          reason: recalled.recallReason ?? "",
        })
      : item.status === "Cancelled"
        ? t("siteSubmittals.cancelledNotice", { reason: item.cancelReason ?? "" })
        : null;
    return text ? (
      <span className="mt-1 block max-w-[16rem] text-xs text-muted-foreground">{text}</span>
    ) : null;
  };
  const statusBadge = (item: SiteSubmittal) => (
    <Badge variant="outline" className={STATUS_TONE[item.status]}>
      {t(`siteSubmittals.status.${item.status}`)}
    </Badge>
  );

  return (
    <div className="space-y-4" data-testid="site-submittals">
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      <div className="erp-surface flex flex-col gap-3 rounded-xl border border-border/80 border-l-[3px] border-l-indigo/50 bg-card p-4 sm:flex-row sm:items-center sm:justify-between">
        <p className="text-sm text-foreground/85">{t("siteSubmittals.flow")}</p>
        {canManage ? (
          <div className="flex flex-wrap gap-2 shrink-0">
            <Button variant="outline" onClick={() => void exportRegister()} disabled={busy}>
              <Download className="mr-2 h-4 w-4" />
              {t("siteSubmittals.export")}
            </Button>
            <Button variant="outline" onClick={() => setStep("issued")} disabled={busy}>
              {t("siteSubmittals.recordIssued")}
            </Button>
            <Button onClick={() => setStep("plan")} disabled={busy}>
              <Plus className="mr-2 h-4 w-4" />
              {t("siteSubmittals.new")}
            </Button>
          </div>
        ) : null}
      </div>
      {actionError ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {items.length === 0 ? (
        <PageEmpty message={t(canManage ? "siteSubmittals.emptyManage" : "siteSubmittals.empty")} />
      ) : (
        <div className="erp-surface overflow-x-auto rounded-xl border border-border/80 bg-card">
          <table className="w-full text-sm">
            <thead className="border-b border-border/80 bg-workspace/90 text-left text-xs font-medium text-muted-foreground">
              <tr>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.number")}</th>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.workItem")}</th>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.contractStart")}</th>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.plannedSubmit")}</th>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.actualSubmit")}</th>
                <th className="px-3.5 py-3 font-medium">
                  {t("siteSubmittals.col.approvalRequired")}
                </th>
                <th className="px-3.5 py-3 font-medium">
                  {t("siteSubmittals.col.actualApproval")}
                </th>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.responsible")}</th>
                <th className="px-3.5 py-3 font-medium">{t("siteSubmittals.col.status")}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border/70">
              {items.map((item) => (
                <tr
                  key={item.id}
                  className={`cursor-pointer ${item.id === selectedId ? "bg-indigo/10" : ""}`}
                  {...rowAction(() => setSelectedId(item.id))}
                >
                  <td className="px-3.5 py-3">
                    <span className="inline-flex rounded-md border border-indigo/30 bg-indigo/10 px-2 py-0.5 font-mono text-xs font-medium text-indigo">
                      #{item.number}
                    </span>
                  </td>
                  <td className="min-w-[14rem] px-3.5 py-3">
                    <span className="block font-medium text-foreground">{item.workItem}</span>
                    <span className="block text-xs text-muted-foreground">
                      {sourceLabel(item.source)}
                    </span>
                  </td>
                  <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums">
                    {date(item.contractStartDate)}
                  </td>
                  <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums">
                    {date(item.plannedSubmitDate)}
                  </td>
                  <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums">
                    {date(item.actualSubmitDate)}
                  </td>
                  <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums">
                    {date(item.approvalRequiredDate)}
                  </td>
                  <td className="whitespace-nowrap px-3.5 py-3 font-mono text-xs tabular-nums">
                    {date(item.actualApprovalDate)}
                  </td>
                  <td className="px-3.5 py-3 text-muted-foreground">{item.responsibleName}</td>
                  <td className="px-3.5 py-3">
                    {statusBadge(item)}
                    {statusDetail(item)}
                    {item.lateDays > 0 ? (
                      <span className="mt-1 block text-xs font-semibold text-danger-strong">
                        {t("siteSubmittals.late", { days: item.lateDays })}
                      </span>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {selected ? (
        <section
          className="erp-surface animate-erp-reveal space-y-3 rounded-xl border border-border/80 border-t-[3px] border-t-indigo/50 bg-card p-5"
          aria-live="polite"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="space-y-1">
              <h2 className="font-semibold">
                {selected.number}. {selected.workItem}
              </h2>
              <p className="text-sm text-muted-foreground">
                {sourceLabel(selected.source)} · {selected.responsibleName}
                {selected.note ? ` · ${selected.note}` : ""}
              </p>
            </div>
            {statusBadge(selected)}
          </div>
          {selected.status === "Recalled" ? (
            <p role="status" className="text-sm font-medium text-danger-strong">
              {t("siteSubmittals.recalledNotice")}
            </p>
          ) : null}
          {selected.status === "Cancelled" ? (
            <p className="text-sm text-muted-foreground">
              {t("siteSubmittals.cancelledNotice", { reason: selected.cancelReason ?? "" })}
            </p>
          ) : null}
          <Rounds
            item={selected}
            lang={lang}
            onDownload={(round, approved) => void download(selected, round, approved)}
          />
          {canManage ? <Actions item={selected} busy={busy} onStep={setStep} /> : null}
        </section>
      ) : null}

      {step ? (
        <StepDialog
          key={`${step}-${selected?.id ?? "new"}`}
          step={step}
          item={step === "plan" || step === "issued" ? null : selected}
          members={members}
          busy={busy}
          error={actionError}
          onClose={() => {
            setStep(null);
            setActionError(null);
          }}
          onSave={async (values) => {
            const row = selected;
            const version = row?.rowVersion ?? "";
            const plan = {
              workItem: values.workItem.trim(),
              source: values.source,
              contractStartDate: values.contractStartDate || null,
              plannedSubmitDate: values.plannedSubmitDate || null,
              responsibleUserId: values.responsibleUserId,
              note: values.note.trim() || null,
            };
            const calls: Record<Step, [() => Promise<{ data: SiteSubmittal }>, string]> = {
              plan: [() => siteSubmittalsApi.create(projectId, plan), "siteSubmittals.saved"],
              edit: [
                () => siteSubmittalsApi.update(projectId, row!.id, plan, version),
                "siteSubmittals.saved",
              ],
              issued: [
                () =>
                  siteSubmittalsApi.createIssued(
                    projectId,
                    {
                      workItem: plan.workItem,
                      source: values.source,
                      receivedDate: values.receivedDate,
                      issuer: values.issuer.trim(),
                      responsibleUserId: values.responsibleUserId,
                      note: plan.note,
                    },
                    values.file!,
                  ),
                "siteSubmittals.savedIssued",
              ],
              submit: [
                () =>
                  siteSubmittalsApi.submit(
                    projectId,
                    row!.id,
                    {
                      submittedDate: values.submittedDate,
                      recipient: values.recipient.trim(),
                      approvalRequiredDate: values.approvalRequiredDate,
                    },
                    values.file!,
                    version,
                  ),
                "siteSubmittals.submitted",
              ],
              changes: [
                () =>
                  siteSubmittalsApi.requestChanges(
                    projectId,
                    row!.id,
                    { reviewComment: values.reviewComment.trim(), reviewedAt: values.reviewedAt },
                    version,
                  ),
                "siteSubmittals.changesRecorded",
              ],
              approve: [
                () =>
                  siteSubmittalsApi.approve(
                    projectId,
                    row!.id,
                    values.reviewedAt,
                    values.file!,
                    version,
                  ),
                "siteSubmittals.approved",
              ],
              distribute: [
                () =>
                  siteSubmittalsApi.distribute(
                    projectId,
                    row!.id,
                    values.recipientUserIds,
                    version,
                  ),
                "siteSubmittals.distributed",
              ],
              recall: [
                () => siteSubmittalsApi.recall(projectId, row!.id, values.reason.trim(), version),
                "siteSubmittals.recalled",
              ],
              cancel: [
                () => siteSubmittalsApi.cancel(projectId, row!.id, values.reason.trim(), version),
                "siteSubmittals.cancelled",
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

function Rounds({
  item,
  lang,
  onDownload,
}: {
  item: SiteSubmittal;
  lang: string;
  onDownload: (round: SiteSubmittalRound, approved: boolean) => void;
}) {
  const { t } = useI18n();
  const date = (value: string) => formatDate(value, lang, { timeZone: "UTC" });
  if (item.submissions.length === 0)
    return <p className="text-sm text-muted-foreground">{t("siteSubmittals.noRounds")}</p>;
  return (
    <ol className="space-y-3" aria-label={t("siteSubmittals.rounds")}>
      {item.submissions.map((round) => (
        <li key={round.id} className="space-y-1 rounded-md border p-3 text-sm">
          <p className="font-medium">
            {t(
              round.kind === "Issued"
                ? "siteSubmittals.round.issued"
                : "siteSubmittals.round.submitted",
              {
                round: round.round,
                date: date(round.submittedDate),
                recipient: round.recipient,
              },
            )}
          </p>
          <div className="flex flex-wrap gap-2">
            <Button variant="outline" size="sm" onClick={() => onDownload(round, false)}>
              <FileText className="mr-2 h-4 w-4" />
              {round.fileName}
            </Button>
            {round.approvedFileName ? (
              <Button variant="outline" size="sm" onClick={() => onDownload(round, true)}>
                <FileText className="mr-2 h-4 w-4" />
                {t("siteSubmittals.approvedCopy", { name: round.approvedFileName })}
              </Button>
            ) : null}
          </div>
          {round.reviewComment ? (
            <p className="whitespace-pre-wrap">
              {t("siteSubmittals.opinion", {
                date: round.reviewedAt ? date(round.reviewedAt) : "",
                comment: round.reviewComment,
              })}
            </p>
          ) : null}
          {round.recipients.length > 0 ? (
            <p>
              {t("siteSubmittals.distributedTo", {
                names: round.recipients.map((x) => x.name).join(", "),
              })}
            </p>
          ) : null}
          {round.recalledAt ? (
            <p className="font-medium text-danger-strong">
              {t("siteSubmittals.recallInfo", {
                date: formatDateTime(round.recalledAt, lang),
                name: round.recalledByName ?? "",
                reason: round.recallReason ?? "",
              })}
            </p>
          ) : null}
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
  item: SiteSubmittal;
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
  const issued = item.source === "Owner" || item.source === "Consultant";
  const next: Partial<Record<SiteSubmittalStatus, JSX.Element[]>> = {
    Planned: [
      button("submit", "siteSubmittals.action.submit", true),
      button("cancel", "siteSubmittals.action.cancel"),
    ],
    Submitted: [
      button("approve", "siteSubmittals.action.approve", true),
      button("changes", "siteSubmittals.action.changes"),
    ],
    ChangesRequested: [button("submit", "siteSubmittals.action.resubmit", true)],
    Approved: [button("distribute", "siteSubmittals.action.distribute", true)],
    Distributed: [
      button("distribute", "siteSubmittals.action.addRecipients"),
      button("recall", "siteSubmittals.action.recall"),
    ],
    Recalled: issued ? [] : [button("submit", "siteSubmittals.action.resubmit", true)],
  };
  return (
    <div className="flex flex-wrap gap-2">
      {next[item.status]}
      {item.status !== "Cancelled" ? button("edit", "siteSubmittals.action.edit") : null}
    </div>
  );
}

function StepDialog({
  step,
  item,
  members,
  busy,
  error,
  onClose,
  onSave,
}: {
  step: Step;
  item: SiteSubmittal | null;
  members: SiteSubmittalMember[];
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSave: (values: Values) => void;
}) {
  const { t } = useI18n();
  const today = todayIsoDate();
  const round = item ? latestRound(item) : null;
  const planned = step === "plan" || (step === "edit" && item?.status === "Planned");
  const [v, setV] = useState<Values>({
    workItem: step === "edit" ? (item?.workItem ?? "") : "",
    source: step === "issued" ? "Owner" : step === "edit" ? (item?.source ?? "Nicon") : "Nicon",
    contractStartDate: step === "edit" ? (item?.contractStartDate ?? "") : "",
    plannedSubmitDate: step === "edit" ? (item?.plannedSubmitDate ?? "") : "",
    responsibleUserId: step === "edit" ? (item?.responsibleUserId ?? 0) : 0,
    note: step === "edit" ? (item?.note ?? "") : "",
    issuer: "",
    receivedDate: today,
    submittedDate: today,
    recipient: "",
    approvalRequiredDate: "",
    reviewedAt: today,
    reviewComment: "",
    reason: "",
    recipientUserIds: [],
    file: null,
  });
  const [localError, setLocalError] = useState<string | null>(null);
  const set = (patch: Partial<Values>) => setV((x) => ({ ...x, ...patch }));
  const already = new Set(round?.recipients.map((x) => x.userId) ?? []);

  const missing = (): string | null => {
    const empty = (text: string) => !text.trim();
    const needsPlan = planned && (empty(v.workItem) || !v.plannedSubmitDate);
    const checks: Record<Step, boolean> = {
      plan: needsPlan || !v.responsibleUserId,
      edit: needsPlan || !v.responsibleUserId,
      issued:
        empty(v.workItem) || empty(v.issuer) || !v.receivedDate || !v.responsibleUserId || !v.file,
      submit: empty(v.recipient) || !v.submittedDate || !v.approvalRequiredDate || !v.file,
      changes: empty(v.reviewComment) || !v.reviewedAt,
      approve: !v.reviewedAt || !v.file,
      distribute: v.recipientUserIds.length === 0,
      recall: empty(v.reason),
      cancel: empty(v.reason),
    };
    if (checks[step]) return t("siteSubmittals.validation.required");
    if (step === "submit" && v.approvalRequiredDate < v.submittedDate)
      return t("siteSubmittals.validation.requiredDate");
    return null;
  };

  function submit(event: FormEvent) {
    event.preventDefault();
    const problem = missing();
    setLocalError(problem);
    if (!problem) onSave(v);
  }

  const person = (member: SiteSubmittalMember) =>
    member.position ? `${member.name} · ${member.position}` : member.name;
  const field = (id: string, label: string, control: JSX.Element) => (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      {control}
    </div>
  );
  const dateInput = (
    id: string,
    label: string,
    key: keyof Values,
    limits: { min?: string; max?: string } = {},
  ) =>
    field(
      id,
      label,
      <Input
        id={id}
        type="date"
        {...limits}
        value={v[key] as string}
        onChange={(e) => set({ [key]: e.target.value })}
      />,
    );
  const fileInput = (id: string, label: string) =>
    field(
      id,
      label,
      <Input
        id={id}
        type="file"
        accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
        onChange={(e) => set({ file: e.target.files?.[0] ?? null })}
      />,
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
  const responsible = field(
    "ss-responsible",
    t("siteSubmittals.field.responsible"),
    <Select
      value={v.responsibleUserId ? String(v.responsibleUserId) : undefined}
      onValueChange={(value) => set({ responsibleUserId: Number(value) })}
    >
      <SelectTrigger id="ss-responsible" aria-label={t("siteSubmittals.field.responsible")}>
        <SelectValue placeholder={t("siteSubmittals.choose")} />
      </SelectTrigger>
      <SelectContent>
        {members.map((m) => (
          <SelectItem key={m.userId} value={String(m.userId)}>
            {person(m)}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>,
  );
  const sources = step === "issued" ? ISSUED_SOURCES : PLAN_SOURCES;
  const sourceSelect = field(
    "ss-source",
    t("siteSubmittals.field.source"),
    <Select
      value={v.source}
      onValueChange={(value) => set({ source: value as SiteSubmittalSource })}
    >
      <SelectTrigger id="ss-source" aria-label={t("siteSubmittals.field.source")}>
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        {sources.map((s) => (
          <SelectItem key={s} value={s}>
            {t(`siteSubmittals.source.${s}`)}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>,
  );
  const noteInput = field(
    "ss-note",
    t("siteSubmittals.field.note"),
    <Textarea
      id="ss-note"
      aria-label={t("siteSubmittals.field.note")}
      value={v.note}
      maxLength={1000}
      onChange={(e) => set({ note: e.target.value })}
    />,
  );

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{t(`siteSubmittals.dialog.${step}`)}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-3">
          {localError || error ? (
            <p role="alert" className="text-sm text-danger-strong">
              {localError ?? error}
            </p>
          ) : null}
          {step === "plan" || step === "edit" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {planned ? (
                <>
                  {textInput("ss-work", t("siteSubmittals.field.workItem"), "workItem", 300)}
                  {sourceSelect}
                  {dateInput(
                    "ss-contract",
                    t("siteSubmittals.field.contractStart"),
                    "contractStartDate",
                  )}
                  {dateInput(
                    "ss-planned",
                    t("siteSubmittals.field.plannedSubmit"),
                    "plannedSubmitDate",
                  )}
                </>
              ) : null}
              {responsible}
              <div className="sm:col-span-2">{noteInput}</div>
            </div>
          ) : null}
          {step === "issued" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {textInput("ss-work", t("siteSubmittals.field.workItem"), "workItem", 300)}
              {sourceSelect}
              {textInput("ss-issuer", t("siteSubmittals.field.issuer"), "issuer", 200)}
              {dateInput("ss-received", t("siteSubmittals.field.receivedDate"), "receivedDate", {
                max: today,
              })}
              {responsible}
              {fileInput("ss-file", t("siteSubmittals.field.issuedFile"))}
              <div className="sm:col-span-2">{noteInput}</div>
            </div>
          ) : null}
          {step === "submit" ? (
            <div className="grid gap-3 sm:grid-cols-2">
              {dateInput("ss-submitted", t("siteSubmittals.field.submittedDate"), "submittedDate", {
                max: today,
              })}
              {textInput("ss-recipient", t("siteSubmittals.field.recipient"), "recipient", 200)}
              {dateInput(
                "ss-required",
                t("siteSubmittals.field.approvalRequired"),
                "approvalRequiredDate",
                { min: v.submittedDate },
              )}
              {fileInput("ss-file", t("siteSubmittals.field.submitFile"))}
            </div>
          ) : null}
          {step === "changes" || step === "approve" ? (
            <div className="space-y-3">
              {dateInput("ss-reviewed", t("siteSubmittals.field.reviewedAt"), "reviewedAt", {
                min: round?.submittedDate,
                max: today,
              })}
              {step === "changes"
                ? field(
                    "ss-comment",
                    t("siteSubmittals.field.reviewComment"),
                    <Textarea
                      id="ss-comment"
                      aria-label={t("siteSubmittals.field.reviewComment")}
                      value={v.reviewComment}
                      maxLength={2000}
                      onChange={(e) => set({ reviewComment: e.target.value })}
                    />,
                  )
                : fileInput("ss-file", t("siteSubmittals.field.approvedFile"))}
            </div>
          ) : null}
          {step === "distribute" ? (
            <fieldset className="space-y-2">
              <legend className="text-sm font-medium">
                {t("siteSubmittals.field.recipients")}
              </legend>
              <p className="text-xs text-muted-foreground">{t("siteSubmittals.recipientsHint")}</p>
              {members.map((m) => {
                const received = already.has(m.userId);
                const blocked = !m.canReceive && !received;
                return (
                  <label key={m.userId} className="flex items-start gap-2 text-sm">
                    <input
                      type="checkbox"
                      className="mt-1"
                      disabled={received || blocked}
                      checked={received || v.recipientUserIds.includes(m.userId)}
                      onChange={(e) =>
                        set({
                          recipientUserIds: e.target.checked
                            ? [...v.recipientUserIds, m.userId]
                            : v.recipientUserIds.filter((id) => id !== m.userId),
                        })
                      }
                    />
                    <span>
                      {person(m)}
                      {received ? (
                        <span className="block text-xs text-muted-foreground">
                          {t("siteSubmittals.alreadyReceived")}
                        </span>
                      ) : null}
                      {blocked ? (
                        <span className="block text-xs text-muted-foreground">
                          {t("siteSubmittals.cannotReceive")}
                        </span>
                      ) : null}
                    </span>
                  </label>
                );
              })}
            </fieldset>
          ) : null}
          {step === "recall" || step === "cancel"
            ? field(
                "ss-reason",
                t(
                  step === "recall"
                    ? "siteSubmittals.field.recallReason"
                    : "siteSubmittals.field.cancelReason",
                ),
                <Textarea
                  id="ss-reason"
                  aria-label={t(
                    step === "recall"
                      ? "siteSubmittals.field.recallReason"
                      : "siteSubmittals.field.cancelReason",
                  )}
                  value={v.reason}
                  maxLength={1000}
                  onChange={(e) => set({ reason: e.target.value })}
                />,
              )
            : null}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy}>
              {t(`siteSubmittals.confirm.${step}`)}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
