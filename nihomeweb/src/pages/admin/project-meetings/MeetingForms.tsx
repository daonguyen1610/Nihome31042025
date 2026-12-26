import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { useScheduleOverrunPrompt } from "@/components/admin/schedule/useScheduleOverrunPrompt";
import { PageError } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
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
import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { useUiError } from "@/hooks/useUiError";
import { newIdempotencyKey } from "@/lib/api";
import { formatDate, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { personOption, reachableWhen } from "@/lib/people";
import { publishedScheduleItems } from "@/lib/scheduleFrame";
import { operationalProjectsApi } from "@/services/admin/operationalProjectsApi";
import {
  projectMeetingsApi,
  type MeetingConclusion,
  type MeetingDraft,
  type MeetingPerson,
  type ProjectMeeting,
} from "@/services/admin/projectMeetingsApi";
import { useAppSelector } from "@/store";

const LIMITS = { title: 200, attendees: 1000, content: 4000, conclusion: 300, conclusions: 50 };

type FormProps = {
  projectId: number;
  onClose: () => void;
  onSaved: (meeting: ProjectMeeting) => void;
};

type FormError = { message: string; field?: string };

function MeetingFormDialog({
  title,
  description,
  saveLabel,
  busy,
  dirty,
  disabled,
  error,
  onClose,
  onSubmit,
  children,
}: {
  title: string;
  description: string;
  saveLabel: string;
  busy: boolean;
  dirty: boolean;
  disabled?: boolean;
  error: FormError | null;
  onClose: () => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void;
  children: ReactNode;
}) {
  const { t } = useI18n();
  const form = useRef<HTMLFormElement>(null);
  useEffect(() => {
    if (error?.field) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [error]);

  function guardDismiss(event: Event) {
    if (dirty || busy) event.preventDefault();
  }

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent
        className="flex flex-col overflow-hidden sm:max-w-xl"
        onInteractOutside={guardDismiss}
        onEscapeKeyDown={guardDismiss}
      >
        <DialogHeader className="shrink-0 pr-8 text-left">
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{description}</DialogDescription>
        </DialogHeader>
        <form
          ref={form}
          noValidate
          onSubmit={onSubmit}
          className="flex min-h-0 flex-col gap-4"
          aria-busy={busy}
        >
          <div className="-mx-1 min-h-0 min-w-0 space-y-4 overflow-y-auto overflow-x-hidden overscroll-contain p-1 [overflow-wrap:anywhere]">
            <fieldset disabled={busy} className="min-w-0 space-y-4">
              {children}
            </fieldset>
            {!error?.field && <AdminFieldError message={error?.message} />}
          </div>
          <AdminFormFooter>
            <Button type="button" variant="outline" disabled={busy} onClick={onClose}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy || disabled}>
              {busy ? t("common.saving") : saveLabel}
            </Button>
          </AdminFormFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function MeetingEditor({
  projectId,
  meeting,
  onClose,
  onSaved,
}: FormProps & { meeting?: ProjectMeeting }) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const today = todayIsoDate();
  const errorId = useId();
  const [draft, setDraft] = useState({
    meetingDate: meeting?.meetingDate ?? today,
    title: meeting?.title ?? "",
    attendees: meeting?.attendees ?? "",
    content: meeting?.content ?? "",
  });
  const [rowVersion] = useState(meeting?.rowVersion);
  const [rows, setRows] = useState<
    (Omit<MeetingConclusion, "id"> & { id: number | null; key: string })[]
  >(() => meeting?.conclusions.map((row) => ({ ...row, key: String(row.id) })) ?? []);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<FormError | null>(null);
  const [initial] = useState({ draft, rows });
  const dirty =
    draft.meetingDate !== initial.draft.meetingDate ||
    draft.title !== initial.draft.title ||
    draft.attendees !== initial.draft.attendees ||
    draft.content !== initial.draft.content ||
    rows.length !== initial.rows.length ||
    rows.some((row, index) => {
      const original = initial.rows[index];
      return row.id !== original.id || row.text !== original.text;
    });
  const attempt = useRef<{ body: string; key: string } | null>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    if (meeting && !rowVersion) return setError({ message: t("meetings.error.changed") });
    if (!draft.meetingDate || draft.meetingDate > today)
      return setError({ field: "meetingDate", message: t("meetings.error.date") });
    if (!draft.title.trim())
      return setError({ field: "title", message: t("meetings.error.title") });
    const blank = rows.find((row) => !row.text.trim());
    if (blank) return setError({ field: blank.key, message: t("meetings.error.conclusion") });
    const body: MeetingDraft = {
      ...draft,
      conclusions: rows.map(({ id, text }) => ({ id, text })),
    };
    setBusy(true);
    setError(null);
    try {
      const serialized = JSON.stringify(body);
      if (attempt.current?.body !== serialized) {
        attempt.current = { body: serialized, key: newIdempotencyKey() };
      }
      const { data } = meeting
        ? await projectMeetingsApi.update(projectId, meeting.id, body, rowVersion)
        : await projectMeetingsApi.create(projectId, body, attempt.current.key);
      onSaved(data);
      toast({ title: t("meetings.saved") });
    } catch (cause) {
      setError({ message: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <MeetingFormDialog
      title={t(meeting ? "meetings.edit" : "meetings.create")}
      description={t("meetings.editorHint")}
      saveLabel={t("meetings.save")}
      dirty={dirty}
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={submit}
    >
      <FieldScope className="space-y-1.5">
        <Label>
          {t("meetings.date")} <span aria-hidden="true">*</span>
        </Label>
        <Input
          type="date"
          required
          max={today}
          aria-invalid={error?.field === "meetingDate"}
          aria-describedby={error?.field === "meetingDate" ? errorId : undefined}
          value={draft.meetingDate}
          onChange={(event) => {
            if (error?.field === "meetingDate") setError(null);
            setDraft({ ...draft, meetingDate: event.target.value });
          }}
          className="w-full min-w-0 pointer-coarse:min-h-11"
        />
        {error?.field === "meetingDate" && <AdminFieldError id={errorId} message={error.message} />}
      </FieldScope>
      <FieldScope className="space-y-1.5">
        <Label>
          {t("meetings.title")} <span aria-hidden="true">*</span>
        </Label>
        <Input
          required
          maxLength={LIMITS.title}
          aria-invalid={error?.field === "title"}
          aria-describedby={error?.field === "title" ? errorId : undefined}
          className="pointer-coarse:min-h-11"
          value={draft.title}
          onChange={(event) => {
            if (error?.field === "title") setError(null);
            setDraft({ ...draft, title: event.target.value });
          }}
        />
        {error?.field === "title" && <AdminFieldError id={errorId} message={error.message} />}
      </FieldScope>
      <FieldScope className="space-y-1.5">
        <Label>{t("meetings.attendees")}</Label>
        <Textarea
          rows={2}
          maxLength={LIMITS.attendees}
          value={draft.attendees}
          onChange={(event) => setDraft({ ...draft, attendees: event.target.value })}
        />
      </FieldScope>
      <FieldScope className="space-y-1.5">
        <Label>{t("meetings.content")}</Label>
        <Textarea
          rows={3}
          maxLength={LIMITS.content}
          value={draft.content}
          onChange={(event) => setDraft({ ...draft, content: event.target.value })}
        />
      </FieldScope>
      <div className="space-y-3">
        {rows.map((row, index) => (
          <FieldScope key={row.key} className="space-y-1.5 rounded-lg border p-3">
            <Label>{t("meetings.numberedConclusion", { number: formatNumber(index + 1) })} *</Label>
            <Textarea
              rows={2}
              required
              maxLength={LIMITS.conclusion}
              autoFocus={row.id === null}
              aria-invalid={error?.field === row.key}
              aria-describedby={error?.field === row.key ? errorId : undefined}
              className="read-only:resize-none read-only:border-transparent read-only:bg-muted read-only:shadow-none"
              readOnly={Boolean(row.task)}
              value={row.text}
              onChange={(event) => {
                if (error?.field === row.key) setError(null);
                setRows(
                  rows.map((item) =>
                    item.key === row.key ? { ...item, text: event.target.value } : item,
                  ),
                );
              }}
            />
            {error?.field === row.key && <AdminFieldError id={errorId} message={error.message} />}
            {row.task ? (
              <p className="text-sm text-muted-foreground">{t("meetings.lockedNote")}</p>
            ) : (
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  if (error?.field === row.key) setError(null);
                  setRows(rows.filter((item) => item.key !== row.key));
                }}
              >
                {t("meetings.removeConclusion")}
              </Button>
            )}
          </FieldScope>
        ))}
        {rows.length < LIMITS.conclusions ? (
          <Button
            type="button"
            variant="outline"
            onClick={() =>
              setRows([...rows, { id: null, text: "", task: null, key: newIdempotencyKey() }])
            }
          >
            {t("meetings.addConclusion")}
          </Button>
        ) : (
          <p className="text-sm text-muted-foreground">
            {t("meetings.conclusionLimit", { count: formatNumber(LIMITS.conclusions) })}
          </p>
        )}
      </div>
    </MeetingFormDialog>
  );
}

export function MeetingTaskForm({
  projectId,
  minuteId,
  conclusion,
  assignees,
  confirmers,
  onClose,
  onSaved,
}: FormProps & {
  minuteId: number;
  conclusion: MeetingConclusion;
  assignees: MeetingPerson[];
  confirmers: MeetingPerson[];
}) {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const today = todayIsoDate();
  const errorId = useId();
  const [assignee, setAssignee] = useState("");
  const [confirmer, setConfirmer] = useState("");
  const [dueOn, setDueOn] = useState("");
  const [scheduleNodeId, setScheduleNodeId] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<FormError | null>(null);
  const { withReason, dialog } = useScheduleOverrunPrompt();
  const emailOn = useApprovalEmailSwitches();
  const canConfirm = reachableWhen(emailOn("work-task.confirm-requested"));
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const schedule = useQuery({
    queryKey: ["meeting-assignment-schedule", projectId, userId],
    queryFn: async () => (await operationalProjectsApi.getProjectSchedule(projectId)).data,
    retry: false,
  });
  const projectSchedule = schedule.data;
  const scheduleReady = schedule.isSuccess && !schedule.isFetching;
  const scheduleItems = publishedScheduleItems(projectSchedule).filter(
    (item) => item.plannedStart <= today,
  );
  const noMilestones = Boolean(projectSchedule?.publishedRevisionId && !scheduleItems.length);
  const selectedItem = scheduleItems.find(({ nodeId }) => nodeId === scheduleNodeId);
  const otherConfirmers = confirmers.filter(({ id }) => String(id) !== assignee);
  const eligibleConfirmers = otherConfirmers.filter(canConfirm);
  const hiddenConfirmers = otherConfirmers.filter((person) => !canConfirm(person));
  const hasAssignee = assignees.some(({ id }) => String(id) === assignee);
  const hasConfirmer = eligibleConfirmers.some(({ id }) => String(id) === confirmer);

  if (assignee && !hasAssignee) setAssignee("");
  if (confirmer && !hasConfirmer) setConfirmer("");

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy || !scheduleReady || noMilestones) return;
    if (!hasAssignee) return setError({ field: "assignee", message: t("meetings.chooseAssignee") });
    if (!hasConfirmer)
      return setError({ field: "confirmer", message: t("meetings.chooseConfirmer") });
    if (projectSchedule?.publishedRevisionId && !selectedItem)
      return setError({
        field: "milestone",
        message: t("workPackages.validation.masterWbsRequired"),
      });
    if (!dueOn || dueOn < today)
      return setError({ field: "dueOn", message: t("meetings.error.due") });
    setBusy(true);
    setError(null);
    try {
      const saved = await withReason((scheduleOverrunReason) =>
        projectMeetingsApi.assignTask(projectId, minuteId, conclusion.id, {
          assigneeUserId: Number(assignee),
          confirmerUserId: Number(confirmer),
          dueOn,
          projectScheduleNodeId: selectedItem?.nodeId,
          scheduleOverrunReason,
        }),
      );
      if (!saved) return;
      onSaved(saved.data);
      toast({ title: t("meetings.taskAssigned") });
    } catch (cause) {
      setError({ message: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <MeetingFormDialog
      title={t("meetings.assign")}
      description={conclusion.text}
      saveLabel={t("meetings.assign")}
      busy={busy}
      dirty={Boolean(assignee || confirmer || dueOn || scheduleNodeId)}
      disabled={!scheduleReady || noMilestones || !assignees.length || !eligibleConfirmers.length}
      error={error}
      onClose={onClose}
      onSubmit={submit}
    >
      <MeetingPersonSelect
        error={error?.field === "assignee" ? error.message : undefined}
        label={t("meetings.assignee")}
        placeholder={t("meetings.chooseAssignee")}
        empty={t("meetings.noAssignees")}
        people={assignees}
        value={assignee}
        onChange={(value) => {
          if (error?.field === "assignee") setError(null);
          setAssignee(value);
          if (value === confirmer) setConfirmer("");
        }}
        disabled={busy}
      />
      <MeetingPersonSelect
        error={error?.field === "confirmer" ? error.message : undefined}
        label={t("meetings.confirmer")}
        placeholder={t("meetings.chooseConfirmer")}
        empty={
          otherConfirmers.length
            ? undefined
            : t(confirmers.length ? "meetings.noOtherConfirmer" : "meetings.noConfirmers")
        }
        people={eligibleConfirmers}
        value={confirmer}
        onChange={(value) => {
          if (error?.field === "confirmer") setError(null);
          setConfirmer(value);
        }}
        disabled={busy}
      />
      {hiddenConfirmers.length > 0 && (
        <p role="alert" className="text-xs text-destructive">
          {t("contracts.review.noEmailHidden", {
            names: hiddenConfirmers.map((person) => person.name).join(", "),
          })}
        </p>
      )}
      {!scheduleReady &&
        (schedule.isError && !schedule.isFetching ? (
          <PageError message={uiError(schedule.error)} onRetry={() => void schedule.refetch()} />
        ) : (
          <p role="status" className="text-sm text-muted-foreground">
            {t("common.loading")}
          </p>
        ))}
      {projectSchedule?.publishedRevisionId && (
        <FieldScope className="space-y-1.5">
          <Label>
            {t("operationalProjects.schedule.milestone")} <span aria-hidden="true">*</span>
          </Label>
          <Select
            required
            disabled={busy || noMilestones}
            value={selectedItem?.nodeId ?? ""}
            onValueChange={(value) => {
              if (error?.field === "milestone") setError(null);
              setScheduleNodeId(value);
            }}
          >
            <SelectTrigger
              aria-invalid={error?.field === "milestone" && !noMilestones}
              aria-describedby={error?.field === "milestone" && !noMilestones ? errorId : undefined}
              className="h-auto min-h-9 text-left text-base sm:text-sm pointer-coarse:min-h-11 [&>span]:line-clamp-none"
            >
              <SelectValue placeholder={t("operationalProjects.schedule.chooseMilestone")} />
            </SelectTrigger>
            <SelectContent className="w-[var(--radix-select-trigger-width)]">
              {scheduleItems.map((item) => (
                <SelectItem
                  key={item.nodeId}
                  value={item.nodeId}
                  className="[overflow-wrap:anywhere] pointer-coarse:min-h-11"
                >
                  {item.wbsCode} · {item.title} ({formatDate(item.plannedStart, lang)} –{" "}
                  {formatDate(item.plannedEnd, lang)})
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          {error?.field === "milestone" && !noMilestones ? (
            <AdminFieldError id={errorId} message={error.message} />
          ) : (
            scheduleReady &&
            !selectedItem && (
              <p className="text-xs text-muted-foreground">
                {t(
                  noMilestones
                    ? "meetings.noStartedMilestones"
                    : "operationalProjects.schedule.milestoneRequired",
                )}
              </p>
            )
          )}
        </FieldScope>
      )}
      <FieldScope className="space-y-1.5">
        <Label>
          {t("meetings.due")} <span aria-hidden="true">*</span>
        </Label>
        <Input
          required
          type="date"
          min={today}
          aria-invalid={error?.field === "dueOn"}
          aria-describedby={error?.field === "dueOn" ? errorId : undefined}
          value={dueOn}
          onChange={(event) => {
            if (error?.field === "dueOn") setError(null);
            setDueOn(event.target.value);
          }}
          className="w-full min-w-0 pointer-coarse:min-h-11"
        />
        {error?.field === "dueOn" && <AdminFieldError id={errorId} message={error.message} />}
      </FieldScope>
      {dialog}
    </MeetingFormDialog>
  );
}

function MeetingPersonSelect({
  error,
  label,
  placeholder,
  empty,
  people,
  value,
  onChange,
  disabled,
}: {
  error?: string;
  label: string;
  placeholder: string;
  empty?: string;
  people: MeetingPerson[];
  value: string;
  onChange: (value: string) => void;
  disabled: boolean;
}) {
  const { t } = useI18n();
  const errorId = useId();
  return (
    <FieldScope className="space-y-1.5">
      <Label>
        {label} <span aria-hidden="true">*</span>
      </Label>
      <SearchableSelect
        aria-invalid={Boolean(error)}
        aria-describedby={error ? errorId : undefined}
        required
        disabled={disabled || !people.length}
        value={value}
        onChange={onChange}
        options={people.map((person) => personOption(person, t))}
        placeholder={placeholder}
        className="text-base sm:text-sm"
      />
      <AdminFieldError id={errorId} message={error} />
      {!people.length && empty && <p className="text-sm text-muted-foreground">{empty}</p>}
    </FieldScope>
  );
}
