import { FormEvent, useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import { Plus } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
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
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { rowAction } from "@/lib/utils";
import {
  COMPLAINT_KINDS,
  complaintsApi,
  type Complaint,
  type ComplaintKind,
  type ComplaintReferences,
  type ComplaintResolutionMode,
  type ComplaintStatus,
} from "@/services/complaintsApi";

const selectClass =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";

const STATUS_TONE: Record<ComplaintStatus, string> = {
  New: "border-warning/40 text-warning-strong",
  Assigned: "border-info/40 text-info-strong",
  InProgress: "border-info/40 text-info-strong",
  Closed: "border-success/40 text-success-strong",
};

type Dialogs = "create" | "assign" | "resolve" | "close" | "reopen" | null;

/** Phiếu khiếu nại và bảo hành (PH-12, Q-06): nhân viên lập → BGĐ phân công → PM xử lý và đóng. */
export default function Complaints() {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [searchParams] = useSearchParams();
  const [items, setItems] = useState<Complaint[]>([]);
  const [references, setReferences] = useState<ComplaintReferences | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<number | null>(
    () => Number(searchParams.get("complaintId")) || null,
  );
  const [dialog, setDialog] = useState<Dialogs>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const canCreate = has(ADMIN_PERMS.complaintsCreate);
  // What a half-finished save already sent, so pressing Save again never files a second ticket or uploads a file twice.
  const sent = useRef<{ ticket: Complaint | null; photos: number }>({ ticket: null, photos: 0 });
  const closeDialog = () => {
    sent.current = { ticket: null, photos: 0 };
    setDialog(null);
  };

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [list, refs] = await Promise.all([complaintsApi.list(), complaintsApi.references()]);
      setItems(list.data);
      setReferences(refs.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  const selected = items.find((x) => x.id === selectedId) ?? null;

  async function run(action: () => Promise<{ data: Complaint }>, message: string) {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      setItems((rows) =>
        rows.some((x) => x.id === data.id)
          ? rows.map((x) => (x.id === data.id ? data : x))
          : [data, ...rows],
      );
      setSelectedId(data.id);
      setDialog(null);
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      return false;
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminLayout>
      <div className="space-y-4" data-testid="complaints-page">
        <PageHeader
          title={t("complaints.title")}
          count={items.length}
          description={t("complaints.description")}
          actions={
            canCreate ? (
              <Button onClick={() => setDialog("create")} disabled={busy || !references}>
                <Plus className="mr-2 h-4 w-4" />
                {t("complaints.new")}
              </Button>
            ) : null
          }
        />
        {loading ? <PageLoading /> : null}
        {error ? <PageError message={error} onRetry={() => void load()} /> : null}
        {!loading && !error && items.length === 0 ? (
          <PageEmpty message={t("complaints.empty")} />
        ) : null}
        {!loading && !error && items.length > 0 ? (
          <div className="overflow-x-auto rounded-lg border">
            <table className="w-full text-sm">
              <thead className="bg-muted/40 text-left text-xs text-muted-foreground">
                <tr>
                  <th className="p-3">{t("complaints.code")}</th>
                  <th className="hidden p-3 md:table-cell">{t("complaints.field.project")}</th>
                  <th className="p-3">{t("complaints.field.kind")}</th>
                  <th className="hidden p-3 sm:table-cell">{t("complaints.field.receivedOn")}</th>
                  <th className="hidden p-3 md:table-cell">{t("complaints.assignee")}</th>
                  <th className="p-3">{t("complaints.statusLabel")}</th>
                </tr>
              </thead>
              <tbody>
                {items.map((item) => (
                  <tr
                    key={item.id}
                    className={`cursor-pointer border-t hover:bg-muted/30 ${item.id === selectedId ? "bg-muted/40" : ""}`}
                    {...rowAction(() => setSelectedId(item.id))}
                  >
                    <td className="whitespace-nowrap p-3 font-medium">{item.code}</td>
                    <td className="hidden p-3 md:table-cell">
                      {item.projectCode} · {item.projectName}
                    </td>
                    <td className="p-3">{t(`complaints.kind.${item.kind}`)}</td>
                    <td className="hidden p-3 sm:table-cell">
                      {formatDate(item.receivedOn, lang)}
                    </td>
                    <td className="hidden p-3 md:table-cell">{item.assigneeName ?? "—"}</td>
                    <td className="p-3">
                      <Badge variant="outline" className={STATUS_TONE[item.status]}>
                        {t(`complaints.status.${item.status}`)}
                      </Badge>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : null}
        {actionError && dialog === null ? (
          <p role="alert" className="text-sm text-danger-strong">
            {actionError}
          </p>
        ) : null}
        {selected ? (
          <ComplaintDetail
            complaint={selected}
            busy={busy}
            onOpen={(next) => {
              setActionError(null);
              setDialog(next);
            }}
            onRun={run}
          />
        ) : null}
      </div>

      {dialog === "create" && references ? (
        <CreateDialog
          references={references}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(draft, photos) =>
            run(async () => {
              let ticket = sent.current.ticket ?? (await complaintsApi.create(draft)).data;
              sent.current.ticket = ticket;
              for (const photo of photos.slice(sent.current.photos)) {
                ticket = (await complaintsApi.addFile(ticket.id, "Photo", photo)).data;
                sent.current = { ticket, photos: sent.current.photos + 1 };
              }
              closeDialog();
              return { data: ticket };
            }, t("complaints.created"))
          }
        />
      ) : null}
      {dialog === "assign" && selected && references ? (
        <AssignDialog
          complaint={selected}
          references={references}
          busy={busy}
          error={actionError}
          onClose={() => setDialog(null)}
          onSubmit={(userId) =>
            run(
              () => complaintsApi.assign(selected.id, userId, selected.rowVersion),
              t("complaints.assigned"),
            )
          }
        />
      ) : null}
      {dialog === "resolve" && selected ? (
        <ResolveDialog
          busy={busy}
          error={actionError}
          onClose={() => setDialog(null)}
          onSubmit={(mode, note) =>
            run(
              () => complaintsApi.resolution(selected.id, mode, note, selected.rowVersion),
              t("complaints.resolved"),
            )
          }
        />
      ) : null}
      {dialog === "close" && selected ? (
        <CloseDialog
          complaint={selected}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(body, file) =>
            run(async () => {
              if (file && sent.current.ticket?.id !== selected.id) {
                const uploaded = await complaintsApi.addFile(
                  selected.id,
                  "CustomerConfirmation",
                  file,
                );
                sent.current = { ticket: uploaded.data, photos: 0 };
              }
              const current = sent.current.ticket ?? selected;
              const closed = await complaintsApi.close(selected.id, body, current.rowVersion);
              closeDialog();
              return closed;
            }, t("complaints.closed"))
          }
        />
      ) : null}
      {dialog === "reopen" && selected ? (
        <ReopenDialog
          busy={busy}
          error={actionError}
          onClose={() => setDialog(null)}
          onSubmit={(reason) =>
            run(
              () => complaintsApi.reopen(selected.id, reason, selected.rowVersion),
              t("complaints.reopened"),
            )
          }
        />
      ) : null}
    </AdminLayout>
  );
}

function ComplaintDetail({
  complaint,
  busy,
  onOpen,
  onRun,
}: {
  complaint: Complaint;
  busy: boolean;
  onOpen: (dialog: Exclude<Dialogs, null>) => void;
  onRun: (action: () => Promise<{ data: Complaint }>, message: string) => Promise<boolean>;
}) {
  const { t, lang } = useI18n();
  const resolvable = complaint.status === "Assigned" || complaint.status === "InProgress";
  return (
    <section className="space-y-3 rounded-lg border p-4" data-testid="complaint-detail">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h2 className="text-base font-semibold">
            {complaint.code} · {t(`complaints.kind.${complaint.kind}`)}
          </h2>
          <p className="whitespace-pre-line text-sm text-muted-foreground">{complaint.content}</p>
        </div>
        <Badge variant="outline" className={STATUS_TONE[complaint.status]}>
          {t(`complaints.status.${complaint.status}`)}
        </Badge>
      </div>
      <dl className="grid gap-2 text-sm sm:grid-cols-2 lg:grid-cols-3">
        <Field label={t("complaints.field.project")}>
          {complaint.projectCode} · {complaint.projectName}
        </Field>
        <Field label={t("complaints.field.customer")}>{complaint.customerName}</Field>
        <Field label={t("complaints.field.receivedOn")}>
          {formatDate(complaint.receivedOn, lang)}
        </Field>
        <Field label={t("complaints.createdBy")}>{complaint.createdByName}</Field>
        <Field label={t("complaints.assignee")}>{complaint.assigneeName ?? "—"}</Field>
        {complaint.resolutionMode ? (
          <Field label={t("complaints.resolutionLabel")}>
            {t(`complaints.mode.${complaint.resolutionMode}`)}: {complaint.resolutionNote}
          </Field>
        ) : null}
        {complaint.status === "Closed" ? (
          <>
            <Field label={t("complaints.confirmation")}>
              {complaint.customerConfirmationNote
                ? `${complaint.customerConfirmationNote} (${formatDate(complaint.customerConfirmedOn, lang)})`
                : t("complaints.confirmationFile")}
            </Field>
            <Field label={t("complaints.conclusion")}>
              {complaint.isJustified ? t("complaints.justified") : t("complaints.notJustified")}
            </Field>
          </>
        ) : null}
        <Field label={t("complaints.files")} wide>
          {complaint.files.length === 0 ? (
            "—"
          ) : (
            <ul className="space-y-1">
              {complaint.files.map((file) => (
                <li key={file.id} className="flex items-center gap-2">
                  <span className="min-w-0 break-all">
                    {t(`complaints.fileKind.${file.kind}`)}: {file.fileName}
                  </span>
                  <AdminFilePreview
                    fileName={file.fileName}
                    fetchFile={async () => (await complaintsApi.file(complaint.id, file.id)).data}
                  />
                </li>
              ))}
            </ul>
          )}
        </Field>
      </dl>
      {complaint.status === "New" && !complaint.canAssign ? (
        <p className="text-sm text-muted-foreground">{t("complaints.waitingAssign")}</p>
      ) : null}
      <div className="flex flex-wrap gap-2">
        {complaint.canAssign ? (
          <Button variant="outline" disabled={busy} onClick={() => onOpen("assign")}>
            {complaint.assigneeUserId ? t("complaints.reassign") : t("complaints.assign")}
          </Button>
        ) : null}
        {complaint.canHandle && resolvable ? (
          <Button disabled={busy} onClick={() => onOpen("resolve")}>
            {t("complaints.resolve")}
          </Button>
        ) : null}
        {complaint.canHandle && complaint.status === "InProgress" ? (
          <Button disabled={busy} onClick={() => onOpen("close")}>
            {t("complaints.close")}
          </Button>
        ) : null}
        {complaint.canHandle && complaint.status === "Closed" ? (
          <Button variant="outline" disabled={busy} onClick={() => onOpen("reopen")}>
            {t("complaints.reopen")}
          </Button>
        ) : null}
      </div>
      {complaint.improvement ? (
        <ImprovementForm complaint={complaint} busy={busy} onRun={onRun} />
      ) : null}
      <div>
        <h3 className="text-sm font-semibold">{t("complaints.history")}</h3>
        <ul className="mt-1 space-y-1 text-sm text-muted-foreground">
          {complaint.events.map((event, index) => (
            <li key={index}>
              {formatDateTime(event.createdAt, lang)} · {event.actorName} ·{" "}
              {t(`complaints.status.${event.toStatus}`)}
              {event.note ? ` — ${event.note}` : ""}
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function Field({ label, children, wide }: { label: string; children: ReactNode; wide?: boolean }) {
  return (
    <div className={wide ? "sm:col-span-2 lg:col-span-4" : undefined}>
      <dt className="text-muted-foreground">{label}</dt>
      <dd>{children}</dd>
    </div>
  );
}

function ImprovementForm({
  complaint,
  busy,
  onRun,
}: {
  complaint: Complaint;
  busy: boolean;
  onRun: (action: () => Promise<{ data: Complaint }>, message: string) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const improvement = complaint.improvement!;
  const [cause, setCause] = useState(improvement.cause ?? "");
  const [prevention, setPrevention] = useState(improvement.prevention ?? "");
  const canEdit = complaint.canHandle && improvement.ownerUserId === complaint.assigneeUserId;
  return (
    <div className="space-y-2 rounded-md border p-3" data-testid="complaint-improvement">
      <h3 className="text-sm font-semibold">
        {t("complaints.improvement")}
        {improvement.doneAt ? ` · ${t("complaints.improvementDone")}` : ""}
      </h3>
      <p className="text-sm text-muted-foreground">
        {t("complaints.improvementOwner", { name: improvement.ownerName })}
      </p>
      <div className="space-y-1">
        <Label htmlFor="improvement-cause">{t("complaints.cause")}</Label>
        <Textarea
          id="improvement-cause"
          value={cause}
          disabled={!canEdit}
          maxLength={2000}
          onChange={(e) => setCause(e.target.value)}
        />
      </div>
      <div className="space-y-1">
        <Label htmlFor="improvement-prevention">{t("complaints.prevention")}</Label>
        <Textarea
          id="improvement-prevention"
          value={prevention}
          disabled={!canEdit}
          maxLength={2000}
          onChange={(e) => setPrevention(e.target.value)}
        />
      </div>
      {canEdit ? (
        <div className="flex flex-wrap gap-2">
          <Button
            variant="outline"
            disabled={busy}
            onClick={() =>
              void onRun(
                () =>
                  complaintsApi.saveImprovement(complaint.id, { cause, prevention, done: false }),
                t("complaints.improvementSaved"),
              )
            }
          >
            {t("complaints.saveImprovement")}
          </Button>
          {improvement.doneAt ? null : (
            <Button
              disabled={busy || !cause.trim() || !prevention.trim()}
              onClick={() =>
                void onRun(
                  () =>
                    complaintsApi.saveImprovement(complaint.id, { cause, prevention, done: true }),
                  t("complaints.improvementSaved"),
                )
              }
            >
              {t("complaints.markImprovementDone")}
            </Button>
          )}
        </div>
      ) : null}
    </div>
  );
}

function DialogShell({
  title,
  description,
  error,
  busy,
  submitLabel,
  onClose,
  onSubmit,
  children,
}: {
  title: string;
  description?: string;
  error: string | null;
  busy: boolean;
  submitLabel: string;
  onClose: () => void;
  onSubmit: () => void;
  children: ReactNode;
}) {
  const { t } = useI18n();
  const submit = (event: FormEvent) => {
    event.preventDefault();
    onSubmit();
  };
  return (
    <Dialog open onOpenChange={(open) => (open ? null : onClose())}>
      <DialogContent>
        <form onSubmit={submit} className="space-y-3">
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
            <DialogDescription className={description ? undefined : "sr-only"}>
              {description ?? title}
            </DialogDescription>
          </DialogHeader>
          {children}
          {error ? (
            <p role="alert" className="text-sm text-danger-strong">
              {error}
            </p>
          ) : null}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy}>
              {submitLabel}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function CreateDialog({
  references,
  busy,
  error,
  onClose,
  onSubmit,
}: {
  references: ComplaintReferences;
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSubmit: (
    draft: {
      operationalProjectId: number;
      kind: ComplaintKind;
      content: string;
      receivedOn: string;
    },
    photos: File[],
  ) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [projectId, setProjectId] = useState("");
  const [kind, setKind] = useState<ComplaintKind>("Complaint");
  const [content, setContent] = useState("");
  const [receivedOn, setReceivedOn] = useState(todayIsoDate());
  const [photos, setPhotos] = useState<File[]>([]);
  const project = references.projects.find((x) => String(x.id) === projectId);
  return (
    <DialogShell
      title={t("complaints.new")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.create")}
      onClose={onClose}
      onSubmit={() =>
        void onSubmit(
          { operationalProjectId: Number(projectId), kind, content, receivedOn },
          photos,
        )
      }
    >
      <div className="space-y-1">
        <Label htmlFor="complaint-project">{t("complaints.field.project")} *</Label>
        <select
          id="complaint-project"
          className={selectClass}
          value={projectId}
          required
          onChange={(e) => setProjectId(e.target.value)}
        >
          <option value="">{t("complaints.pickProject")}</option>
          {references.projects.map((item) => (
            <option key={item.id} value={item.id}>
              {item.code} · {item.name}
            </option>
          ))}
        </select>
        {project ? (
          <p className="text-xs text-muted-foreground">
            {t("complaints.field.customer")}: {project.customerName}
          </p>
        ) : null}
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="space-y-1">
          <Label htmlFor="complaint-kind">{t("complaints.field.kind")} *</Label>
          <select
            id="complaint-kind"
            className={selectClass}
            value={kind}
            onChange={(e) => setKind(e.target.value as ComplaintKind)}
          >
            {COMPLAINT_KINDS.map((value) => (
              <option key={value} value={value}>
                {t(`complaints.kind.${value}`)}
              </option>
            ))}
          </select>
        </div>
        <div className="space-y-1">
          <Label htmlFor="complaint-received">{t("complaints.field.receivedOn")} *</Label>
          <Input
            id="complaint-received"
            type="date"
            required
            max={todayIsoDate()}
            value={receivedOn}
            onChange={(e) => setReceivedOn(e.target.value)}
          />
        </div>
      </div>
      <div className="space-y-1">
        <Label htmlFor="complaint-content">{t("complaints.field.content")} *</Label>
        <Textarea
          id="complaint-content"
          required
          maxLength={4000}
          placeholder={t("complaints.contentExample")}
          value={content}
          onChange={(e) => setContent(e.target.value)}
        />
      </div>
      <div className="space-y-1">
        <Label htmlFor="complaint-photos">{t("complaints.field.photos")}</Label>
        <Input
          id="complaint-photos"
          type="file"
          multiple
          accept="image/png,image/jpeg"
          onChange={(e) => setPhotos(Array.from(e.target.files ?? []))}
        />
      </div>
    </DialogShell>
  );
}

function AssignDialog({
  complaint,
  references,
  busy,
  error,
  onClose,
  onSubmit,
}: {
  complaint: Complaint;
  references: ComplaintReferences;
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSubmit: (userId: number) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const handlers = references.handlers.filter((x) => x.userId !== complaint.createdByUserId);
  const [userId, setUserId] = useState(
    complaint.assigneeUserId ? String(complaint.assigneeUserId) : "",
  );
  return (
    <DialogShell
      title={t("complaints.assign")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.assignSubmit")}
      onClose={onClose}
      onSubmit={() => void onSubmit(Number(userId))}
    >
      {handlers.length === 0 ? (
        <p role="alert" className="text-sm text-warning-strong">
          {t("complaints.noHandler")}
        </p>
      ) : (
        <div className="space-y-1">
          <Label htmlFor="complaint-assignee">{t("complaints.assignee")} *</Label>
          <select
            id="complaint-assignee"
            className={selectClass}
            value={userId}
            required
            onChange={(e) => setUserId(e.target.value)}
          >
            <option value="">{t("complaints.pickHandler")}</option>
            {handlers.map((item) => (
              <option key={item.userId} value={item.userId}>
                {item.name}
              </option>
            ))}
          </select>
        </div>
      )}
    </DialogShell>
  );
}

function ResolveDialog({
  busy,
  error,
  onClose,
  onSubmit,
}: {
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSubmit: (mode: ComplaintResolutionMode, note: string) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [mode, setMode] = useState<ComplaintResolutionMode>("WrittenReply");
  const [note, setNote] = useState("");
  return (
    <DialogShell
      title={t("complaints.resolve")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.resolveSubmit")}
      onClose={onClose}
      onSubmit={() => void onSubmit(mode, note)}
    >
      <div className="space-y-1">
        <Label htmlFor="complaint-mode">{t("complaints.resolutionLabel")} *</Label>
        <select
          id="complaint-mode"
          className={selectClass}
          value={mode}
          onChange={(e) => setMode(e.target.value as ComplaintResolutionMode)}
        >
          <option value="WrittenReply">{t("complaints.mode.WrittenReply")}</option>
          <option value="FixPlan">{t("complaints.mode.FixPlan")}</option>
        </select>
        <p className="text-xs text-muted-foreground">{t(`complaints.modeHint.${mode}`)}</p>
      </div>
      <div className="space-y-1">
        <Label htmlFor="complaint-note">{t("complaints.resolutionNote")} *</Label>
        <Textarea
          id="complaint-note"
          required
          maxLength={4000}
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
      </div>
    </DialogShell>
  );
}

function CloseDialog({
  complaint,
  busy,
  error,
  onClose,
  onSubmit,
}: {
  complaint: Complaint;
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSubmit: (
    body: {
      customerConfirmationNote: string;
      customerConfirmedOn: string | null;
      isJustified: boolean;
    },
    file: File | null,
  ) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [note, setNote] = useState("");
  const [confirmedOn, setConfirmedOn] = useState(todayIsoDate());
  const [file, setFile] = useState<File | null>(null);
  const [justified, setJustified] = useState<"" | "yes" | "no">("");
  // After a reopening only a newer file counts, the same rule the server applies.
  const reopenedAt = complaint.events
    .filter((x) => x.fromStatus === "Closed")
    .reduce((latest, x) => (x.createdAt > latest ? x.createdAt : latest), "");
  const hasFile =
    file !== null ||
    complaint.files.some((x) => x.kind === "CustomerConfirmation" && x.createdAt > reopenedAt);
  return (
    <DialogShell
      title={t("complaints.close")}
      description={t("complaints.closeRule")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.closeSubmit")}
      onClose={onClose}
      onSubmit={() =>
        void onSubmit(
          {
            customerConfirmationNote: note,
            customerConfirmedOn: note.trim() ? confirmedOn : null,
            isJustified: justified === "yes",
          },
          file,
        )
      }
    >
      <div className="space-y-1">
        <Label htmlFor="complaint-confirm-file">{t("complaints.confirmationFileLabel")}</Label>
        <Input
          id="complaint-confirm-file"
          type="file"
          accept=".pdf,.doc,.docx,.png,.jpg,.jpeg"
          onChange={(e) => setFile(e.target.files?.[0] ?? null)}
        />
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="space-y-1">
          <Label htmlFor="complaint-confirm-note">
            {t("complaints.confirmationNote")}
            {hasFile ? "" : " *"}
          </Label>
          <Textarea
            id="complaint-confirm-note"
            maxLength={2000}
            required={!hasFile}
            value={note}
            onChange={(e) => setNote(e.target.value)}
          />
        </div>
        <div className="space-y-1">
          <Label htmlFor="complaint-confirm-date">{t("complaints.confirmedOn")}</Label>
          <Input
            id="complaint-confirm-date"
            type="date"
            max={todayIsoDate()}
            value={confirmedOn}
            onChange={(e) => setConfirmedOn(e.target.value)}
          />
        </div>
      </div>
      <div className="space-y-1">
        <Label htmlFor="complaint-justified">{t("complaints.conclusion")} *</Label>
        <select
          id="complaint-justified"
          className={selectClass}
          required
          value={justified}
          onChange={(e) => setJustified(e.target.value as "" | "yes" | "no")}
        >
          <option value="">{t("complaints.pickConclusion")}</option>
          <option value="yes">{t("complaints.justified")}</option>
          <option value="no">{t("complaints.notJustified")}</option>
        </select>
      </div>
    </DialogShell>
  );
}

function ReopenDialog({
  busy,
  error,
  onClose,
  onSubmit,
}: {
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSubmit: (reason: string) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [reason, setReason] = useState("");
  return (
    <DialogShell
      title={t("complaints.reopen")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.reopenSubmit")}
      onClose={onClose}
      onSubmit={() => void onSubmit(reason)}
    >
      <div className="space-y-1">
        <Label htmlFor="complaint-reason">{t("complaints.reopenReason")} *</Label>
        <Textarea
          id="complaint-reason"
          required
          maxLength={1000}
          value={reason}
          onChange={(e) => setReason(e.target.value)}
        />
      </div>
    </DialogShell>
  );
}
