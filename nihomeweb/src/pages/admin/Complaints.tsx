import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { FormEvent, useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { useSearchParams } from "react-router-dom";
import { Plus, Search } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanel, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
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
import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { matchesAllTerms } from "@/lib/searchMatch";
import { StatusPill } from "@/components/admin/StatusPill";
import {
  COMPLAINT_KINDS,
  complaintTurn,
  complaintsApi,
  type Complaint,
  type ComplaintKind,
  type ComplaintReferences,
  type ComplaintResolutionMode,
  type ComplaintStatus,
} from "@/services/complaintsApi";
import {
  ComplaintDetailSheet,
  ComplaintStatusPill,
  type ComplaintDialog,
} from "./ComplaintDetailSheet";

const ALL_KINDS = "__all__";

const STATUS_ORDER: ComplaintStatus[] = ["New", "Assigned", "InProgress", "Closed"];

/** A quick view over the list: everything, what waits for this person, or one status. */
type View = "" | "mine" | ComplaintStatus;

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
  const [selectedId, setSelectedId] = useState<number | null>(null);
  // A notification link can arrive while the page is already open, so follow the address, not only the first load.
  const linkedId = Number(searchParams.get("complaintId")) || null;
  useEffect(() => {
    if (linkedId) setSelectedId(linkedId);
  }, [linkedId]);
  const [dialog, setDialog] = useState<ComplaintDialog | null>(null);
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [view, setView] = useState<View>("");
  const [search, setSearch] = useState("");
  const [kind, setKind] = useState<"" | ComplaintKind>("");
  const [filtersOpen, setFiltersOpen] = useState(false);
  const canCreate = has(ADMIN_PERMS.complaintsCreate);
  // What a half-finished save already sent, so pressing Save again never files a second ticket or uploads a file twice.
  const sent = useRef<{ ticket: Complaint | null; photos: number }>({ ticket: null, photos: 0 });
  const closeDialog = () => {
    sent.current = { ticket: null, photos: 0 };
    // A refusal shown inside the dialog must not reappear in the panel once the dialog is gone.
    setActionError(null);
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

  // Counts on the tabs follow the search and the type filter, so a tab never promises rows the list will not show.
  const matching = items.filter(
    (x) =>
      (!kind || x.kind === kind) &&
      (!search.trim() ||
        matchesAllTerms(
          `${x.code} ${x.projectCode} ${x.projectName} ${x.customerName} ${x.content}`,
          search,
        )),
  );
  const mineCount = matching.filter((x) => complaintTurn(x) !== null).length;
  const counts = Object.fromEntries(
    STATUS_ORDER.map((status) => [status, matching.filter((x) => x.status === status).length]),
  );
  const tabs = statusTabs<View>(
    t("common.all"),
    STATUS_ORDER,
    counts,
    view === "mine" ? "" : view,
    (status) => t(`complaints.status.${status}`),
  );
  if (mineCount > 0 || view === "mine") {
    tabs.splice(1, 0, {
      value: "mine",
      label: t("complaints.tab.mine"),
      count: mineCount,
      urgent: true,
    });
  }
  const visible = matching.filter((x) =>
    view === "" ? true : view === "mine" ? complaintTurn(x) !== null : x.status === view,
  );
  const narrowed = Boolean(search.trim() || kind || view);
  const clear = () => {
    setSearch("");
    setKind("");
    setView("");
  };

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
      <div className="space-y-5" data-testid="complaints-page">
        <PageHeader
          title={t("complaints.title")}
          count={loading || error ? undefined : items.length}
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
        <ListPanel
          views={
            items.length > 0 ? (
              <ListTabs<View>
                label={t("complaints.statusLabel")}
                tabs={tabs}
                value={view}
                onChange={setView}
              />
            ) : undefined
          }
          search={
            <div className="relative">
              <Search
                className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                aria-hidden
              />
              <Input
                className="pl-9"
                value={search}
                placeholder={t("complaints.search")}
                aria-label={t("complaints.search")}
                onChange={(e) => setSearch(e.target.value)}
              />
            </div>
          }
          filterCount={kind ? 1 : 0}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={narrowed ? clear : undefined}
          filters={
            <div className="space-y-1">
              <Label htmlFor="complaint-filter-kind">{t("complaints.field.kind")}</Label>
              <Select
                value={kind || ALL_KINDS}
                onValueChange={(value) =>
                  setKind(value === ALL_KINDS ? "" : (value as ComplaintKind))
                }
              >
                <SelectTrigger id="complaint-filter-kind">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_KINDS}>{t("complaints.allKinds")}</SelectItem>
                  {COMPLAINT_KINDS.map((value) => (
                    <SelectItem key={value} value={value}>
                      {t(`complaints.kind.${value}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          }
        >
          {loading ? (
            <PageLoading />
          ) : error ? (
            <div className="p-3">
              <PageError message={error} onRetry={() => void load()} />
            </div>
          ) : items.length === 0 ? (
            <div className="p-3">
              <PageEmpty message={t("complaints.empty")} />
            </div>
          ) : visible.length === 0 ? (
            <p className="p-6 text-center text-sm text-muted-foreground">
              {t("complaints.noMatch")}
            </p>
          ) : (
            <ul className="divide-y">
              {visible.map((item) => (
                <ComplaintRow
                  key={item.id}
                  item={item}
                  lang={lang}
                  current={item.id === selectedId}
                  onSelect={() => setSelectedId(item.id)}
                />
              ))}
            </ul>
          )}
        </ListPanel>
      </div>

      <ComplaintDetailSheet
        complaint={selected}
        busy={busy}
        error={dialog === null ? actionError : null}
        onClose={() => setSelectedId(null)}
        onOpen={(next) => {
          setActionError(null);
          setDialog(next);
        }}
        onRun={run}
      />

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
          onClose={closeDialog}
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
          complaint={selected}
          busy={busy}
          error={actionError}
          onClose={closeDialog}
          onSubmit={(body) =>
            run(
              () => complaintsApi.resolution(selected.id, body, selected.rowVersion),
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
          onClose={closeDialog}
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

/** One ticket: what happened first, then where it stands. A dot marks the ones waiting for this person. */
function ComplaintRow({
  item,
  lang,
  current,
  onSelect,
}: {
  item: Complaint;
  lang: string;
  current: boolean;
  onSelect: () => void;
}) {
  const { t } = useI18n();
  const turn = complaintTurn(item);

  return (
    <li>
      <button
        type="button"
        aria-current={current ? "true" : undefined}
        onClick={onSelect}
        className={cn(
          "grid w-full gap-x-4 gap-y-2 px-4 py-3.5 text-left transition-colors hover:bg-muted/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring md:grid-cols-[minmax(0,1fr)_13rem_9rem]",
          current && "bg-muted/50",
        )}
      >
        <span className="min-w-0">
          <span className="block break-words text-sm font-semibold md:line-clamp-2">
            {item.content}
          </span>
          <span className="mt-1 block break-words text-xs text-muted-foreground">
            <span className="whitespace-nowrap font-mono tabular-nums text-foreground/80">
              {item.code}
            </span>
            {` · ${t(`complaints.kind.${item.kind}`)} · ${item.customerName} · ${item.projectCode} · ${item.projectName}`}{" "}
            <ArchivedBadge archived={item.customerArchived} />
          </span>
        </span>
        <span className="flex min-w-0 flex-col items-start gap-1">
          <ComplaintStatusPill status={item.status} />
          {turn ? (
            <span className="flex items-start gap-1 text-xs font-medium">
              <span className="mt-1 h-2 w-2 shrink-0 rounded-full bg-primary" aria-hidden />
              {t(`complaints.turn.${turn}`)}
            </span>
          ) : (
            <span className="max-w-full break-words text-xs text-muted-foreground">
              {item.assigneeName ?? t("complaints.unassigned")}
            </span>
          )}
        </span>
        <span className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs tabular-nums text-muted-foreground md:flex-col md:items-end md:text-right">
          <span>
            {t("complaints.row.receivedDate", { date: formatDate(item.receivedOn, lang) })}
          </span>
          {item.lateEntryDays > 0 ? (
            <StatusPill tone="warning">
              {t("complaints.lateEntry", { days: item.lateEntryDays })}
            </StatusPill>
          ) : null}
          {item.dueOn ? (
            <span>{t("complaints.row.dueDate", { date: formatDate(item.dueOn, lang) })}</span>
          ) : null}
          {item.dueOn && item.isOverdue ? (
            <StatusPill tone="late">{t("complaints.overdue")}</StatusPill>
          ) : null}
        </span>
      </button>
    </li>
  );
}

/** Two or three options that all fit on screen: radio cards beat a dropdown that hides them. */
function Choice<T extends string>({
  id,
  label,
  value,
  options,
  onChange,
}: {
  id: string;
  label: string;
  value: T | "";
  options: { value: T; label: string }[];
  onChange: (value: T) => void;
}) {
  return (
    <div className="space-y-1">
      <p id={`${id}-label`} className="text-sm font-medium leading-none">
        {label} *
      </p>
      <RadioGroup
        aria-labelledby={`${id}-label`}
        className="grid-cols-2"
        value={value}
        required
        onValueChange={(next) => onChange(next as T)}
      >
        {options.map((option) => (
          <Label
            key={option.value}
            htmlFor={`${id}-${option.value}`}
            className={cn(
              "flex cursor-pointer items-center gap-2 rounded-md border px-3 py-2.5 text-sm font-normal transition-colors pointer-coarse:min-h-11",
              value === option.value ? "border-primary bg-primary/5" : "hover:bg-muted/40",
            )}
          >
            <RadioGroupItem id={`${id}-${option.value}`} value={option.value} />
            {option.label}
          </Label>
        ))}
      </RadioGroup>
    </div>
  );
}

function DialogShell({
  title,
  description,
  error,
  busy,
  submitLabel,
  canSubmit = true,
  onClose,
  onSubmit,
  children,
}: {
  title: string;
  description?: string;
  error: string | null;
  busy: boolean;
  submitLabel: string;
  canSubmit?: boolean;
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
    <Dialog open onOpenChange={(open) => (open || busy ? null : onClose())}>
      <DialogContent>
        <form onSubmit={submit} className="space-y-4">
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
            <Button type="submit" disabled={busy || !canSubmit}>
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
  const [customerName, setCustomerName] = useState("");
  const [projectId, setProjectId] = useState("");
  const [kind, setKind] = useState<ComplaintKind>("Complaint");
  const [content, setContent] = useState("");
  const [receivedOn, setReceivedOn] = useState(todayIsoDate());
  const [photos, setPhotos] = useState<File[]>([]);
  const project = references.projects.find((x) => String(x.id) === projectId);
  // shortcut: the references carry customer names only, add the id if two customers share a name.
  const customers = new Map(references.projects.map((x) => [x.customerName, x.customerArchived]));
  return (
    <DialogShell
      title={t("complaints.new")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.create")}
      canSubmit={projectId !== ""}
      onClose={onClose}
      onSubmit={() =>
        void onSubmit(
          { operationalProjectId: Number(projectId), kind, content, receivedOn },
          photos,
        )
      }
    >
      <div className="space-y-1">
        <Label htmlFor="complaint-customer">{t("complaints.field.customer")} *</Label>
        <SearchableSelect
          id="complaint-customer"
          required
          value={customerName}
          onChange={(value) => {
            if (value === customerName) return;
            setCustomerName(value);
            setProjectId("");
          }}
          placeholder={t("operationalProjects.selectCustomer")}
          searchPlaceholder={t("common.search")}
          options={Array.from(customers, ([name, archived]) => ({
            value: name,
            label: name,
            hint: archived ? t("recordArchive.status.archived") : undefined,
          }))}
        />
      </div>
      <div className="space-y-1">
        <Label htmlFor="complaint-project">{t("complaints.field.project")} *</Label>
        <SearchableSelect
          id="complaint-project"
          disabled={!customerName}
          value={projectId}
          onChange={setProjectId}
          placeholder={t("complaints.pickProject")}
          searchPlaceholder={t("complaints.searchProject")}
          options={references.projects
            .filter((item) => item.customerName === customerName)
            .map((item) => ({ value: String(item.id), label: `${item.code} · ${item.name}` }))}
        />
        {project?.customerArchived ? <ArchivedBadge archived /> : null}
      </div>
      <Choice<ComplaintKind>
        id="complaint-kind"
        label={t("complaints.field.kind")}
        value={kind}
        options={COMPLAINT_KINDS.map((value) => ({ value, label: t(`complaints.kind.${value}`) }))}
        onChange={setKind}
      />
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
  // Nobody is preselected: the person assigning picks the handler, also when reassigning.
  const [userId, setUserId] = useState("");
  return (
    <DialogShell
      title={t("complaints.assign")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.assignSubmit")}
      canSubmit={userId !== ""}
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
          <Select value={userId || undefined} onValueChange={setUserId} required>
            <SelectTrigger id="complaint-assignee">
              <SelectValue placeholder={t("complaints.pickHandler")} />
            </SelectTrigger>
            <SelectContent>
              {handlers.map((item) => (
                <SelectItem key={item.userId} value={String(item.userId)}>
                  {item.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
      )}
    </DialogShell>
  );
}

function ResolveDialog({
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
  onSubmit: (body: {
    mode: ComplaintResolutionMode;
    note: string;
    taskAssigneeUserId: number | null;
    taskDueOn: string | null;
  }) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [mode, setMode] = useState<ComplaintResolutionMode>("WrittenReply");
  const [note, setNote] = useState("");
  const [people, setPeople] = useState<{ userId: number; name: string }[]>([]);
  // Nobody is preselected: the handler picks who does the repair.
  const [personId, setPersonId] = useState("");
  const [dueOn, setDueOn] = useState("");
  const fixPlan = mode === "FixPlan";
  useEffect(() => {
    let active = true;
    complaintsApi
      .taskPeople(complaint.id)
      .then((response) => active && setPeople(response.data))
      .catch(() => active && setPeople([]));
    return () => {
      active = false;
    };
  }, [complaint.id]);
  return (
    <DialogShell
      title={t("complaints.resolve")}
      error={error}
      busy={busy}
      submitLabel={t("complaints.resolveSubmit")}
      canSubmit={!fixPlan || (personId !== "" && dueOn !== "")}
      onClose={onClose}
      onSubmit={() =>
        void onSubmit({
          mode,
          note,
          taskAssigneeUserId: fixPlan ? Number(personId) : null,
          taskDueOn: fixPlan ? dueOn : null,
        })
      }
    >
      <div className="space-y-1">
        <Label htmlFor="complaint-mode">{t("complaints.resolutionLabel")} *</Label>
        <Select value={mode} onValueChange={(value) => setMode(value as ComplaintResolutionMode)}>
          <SelectTrigger id="complaint-mode">
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="WrittenReply">{t("complaints.mode.WrittenReply")}</SelectItem>
            <SelectItem value="FixPlan">{t("complaints.mode.FixPlan")}</SelectItem>
          </SelectContent>
        </Select>
        <p className="text-xs text-muted-foreground">{t(`complaints.modeHint.${mode}`)}</p>
      </div>
      <div className="space-y-1">
        <Label htmlFor="complaint-note">{t("complaints.resolutionNote")} *</Label>
        <Textarea
          id="complaint-note"
          required
          maxLength={2000}
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
      </div>
      {fixPlan ? (
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="space-y-1">
            <Label htmlFor="complaint-task-person">{t("complaints.taskAssignee")} *</Label>
            <Select value={personId || undefined} onValueChange={setPersonId} required>
              <SelectTrigger id="complaint-task-person">
                <SelectValue placeholder={t("complaints.taskPick")} />
              </SelectTrigger>
              <SelectContent>
                {people.map((item) => (
                  <SelectItem key={item.userId} value={String(item.userId)}>
                    {item.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="complaint-task-due">{t("complaints.taskDue")} *</Label>
            <Input
              id="complaint-task-due"
              type="date"
              required
              min={complaint.receivedOn > todayIsoDate() ? complaint.receivedOn : todayIsoDate()}
              value={dueOn}
              onChange={(e) => setDueOn(e.target.value)}
            />
          </div>
        </div>
      ) : null}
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
      improvementDueOn: string | null;
    },
    file: File | null,
  ) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [note, setNote] = useState("");
  const [confirmedOn, setConfirmedOn] = useState(todayIsoDate());
  const [file, setFile] = useState<File | null>(null);
  const [justified, setJustified] = useState<"" | "yes" | "no">("");
  const [improvementDue, setImprovementDue] = useState(complaint.improvement?.dueOn ?? "");
  // A justified complaint gets an improvement task, which needs a due date.
  const needsImprovement =
    justified === "yes" && complaint.kind === "Complaint" && !complaint.improvement?.doneAt;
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
      canSubmit={justified !== "" && (!needsImprovement || improvementDue !== "")}
      onClose={onClose}
      onSubmit={() =>
        void onSubmit(
          {
            customerConfirmationNote: note,
            customerConfirmedOn: note.trim() ? confirmedOn : null,
            isJustified: justified === "yes",
            improvementDueOn: needsImprovement ? improvementDue : null,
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
            min={complaint.receivedOn}
            max={todayIsoDate()}
            value={confirmedOn}
            onChange={(e) => setConfirmedOn(e.target.value)}
          />
        </div>
      </div>
      <Choice<"yes" | "no">
        id="complaint-justified"
        label={t("complaints.conclusion")}
        value={justified}
        options={[
          { value: "yes", label: t("complaints.justified") },
          { value: "no", label: t("complaints.notJustified") },
        ]}
        onChange={setJustified}
      />
      {needsImprovement ? (
        <div className="space-y-1">
          <Label htmlFor="complaint-improvement-due">{t("complaints.improvementDueLabel")} *</Label>
          <Input
            id="complaint-improvement-due"
            type="date"
            required
            min={complaint.receivedOn}
            value={improvementDue}
            onChange={(e) => setImprovementDue(e.target.value)}
          />
          <p className="text-xs text-muted-foreground">{t("complaints.improvementDueHint")}</p>
        </div>
      ) : null}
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
