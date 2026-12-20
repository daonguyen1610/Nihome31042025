import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { personOption, reachableWhen } from "@/lib/people";
import { Link } from "react-router-dom";
import { useUiError } from "@/hooks/useUiError";
import { Fragment, useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
import { useAppSelector } from "@/store";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { Button, buttonVariants } from "@/components/ui/button";
import { InfoTip } from "@/components/ui/info-tip";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { PageError, PageLoading } from "@/components/PageState";
import { ConstructionStatusBadge } from "@/pages/admin/construction/constructionUi";
import {
  ScheduleActualCell,
  ScheduleLinkedWorkList,
  ScheduleProgressList,
  ScheduleProgressSummary,
  ScheduleProgressToolbar,
  type ScheduleRowFilter,
  type ScheduleView,
} from "@/pages/admin/ProjectScheduleProgress";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { usePermissions } from "@/hooks/usePermissions";
import { useProjectScheduleProgress } from "@/hooks/useProjectScheduleProgress";
import { cn } from "@/lib/utils";
import {
  AlertTriangle,
  ChevronDown,
  ChevronRight,
  ChevronsDownUp,
  ChevronsUpDown,
  Diamond,
  FileUp,
  Maximize2,
  Minimize2,
  Plus,
  Trash2,
} from "lucide-react";
import {
  adminApi,
  type ProjectScheduleItemResponse,
  type ProjectScheduleProgressRowResponse,
  type ProjectScheduleLink,
  type ProjectScheduleResponse,
  type ProjectScheduleEmailPreviewResponse,
  type ProjectScheduleRevisionResponse,
  type SaveProjectScheduleItemRequest,
} from "@/services/adminApi";
import { useToast } from "@/hooks/use-toast";
import { DATE_2DIGIT, formatDate } from "@/lib/displaySettings";
import { todayIsoDate } from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";
import { saveBlob } from "@/lib/boqWorkbook";
import { extractDownloadError } from "@/lib/apiError";
import { buildTreeRows, compareWbsCode, visibleTreeRows } from "@/lib/projectScheduleTree";
import { groupNumber } from "@/lib/numberFormat";

interface ProjectMasterScheduleProps {
  projectId: number;
  projectStart?: string | null;
  projectEnd?: string | null;
}

interface DraftItem {
  nodeId: string;
  parentNodeId: string;
  wbsCode: string;
  title: string;
  plannedStart: string;
  plannedEnd: string;
  sortOrder: number;
  /** Kept from an MS Project import (NICON PRD v2 answer 11) and saved with the draft. */
  isMilestone: boolean;
  baselineStart: string | null;
  baselineEnd: string | null;
  predecessors: ProjectScheduleLink[];
}

const DAY_MS = 86_400_000;

const makeDefaultItem = (start?: string | null, end?: string | null): DraftItem => ({
  nodeId: randomId(),
  parentNodeId: "",
  wbsCode: "1",
  title: "",
  plannedStart: start?.slice(0, 10) ?? localDateToday(),
  plannedEnd: end?.slice(0, 10) ?? localDateToday(),
  sortOrder: 0,
  isMilestone: false,
  baselineStart: null,
  baselineEnd: null,
  predecessors: [],
});

type ScheduleDiffStatus = "Added" | "Removed" | "Changed";

interface ScheduleDiffRow {
  key: string;
  status: ScheduleDiffStatus;
  wbsCode: string;
  title: string;
  detail?: string;
}

const SCHEDULE_STATUS_TONE = {
  Draft: "muted",
  PendingApproval: "info",
  Published: "success",
  Rejected: "danger",
} as const;

function localDateToday() {
  return todayIsoDate();
}

function dayNumber(value?: string | null): number | null {
  if (!value) return null;
  const utc = Date.parse(value.slice(0, 10));
  return Number.isFinite(utc) ? utc / DAY_MS : null;
}

function durationDays(start?: string | null, end?: string | null): number | null {
  const startDay = dayNumber(start);
  const endDay = dayNumber(end);
  if (startDay == null || endDay == null) return null;
  return Math.max(1, endDay - startDay + 1);
}

function collectDescendantIds(items: DraftItem[], nodeId: string): Set<string> {
  const children = new Map<string, string[]>();
  for (const item of items) {
    if (!item.parentNodeId) continue;
    const siblings = children.get(item.parentNodeId) ?? [];
    siblings.push(item.nodeId);
    children.set(item.parentNodeId, siblings);
  }
  const result = new Set<string>();
  const stack = [...(children.get(nodeId) ?? [])];
  while (stack.length > 0) {
    const id = stack.pop()!;
    if (result.has(id) || id === nodeId) continue;
    result.add(id);
    stack.push(...(children.get(id) ?? []));
  }
  return result;
}

function suggestWbsCode(items: DraftItem[], parentNodeId = "") {
  const parent = items.find((item) => item.nodeId === parentNodeId);
  const siblings = items.filter((item) => item.parentNodeId === parentNodeId);
  const prefix = parent ? `${parent.wbsCode}.` : "";
  const ordinals = siblings
    .map((item) => {
      const code = parent ? item.wbsCode.slice(prefix.length) : item.wbsCode;
      return /^\d+$/.test(code) ? Number(code) : 0;
    })
    .filter(Number.isSafeInteger);
  return `${prefix}${Math.max(0, ...ordinals) + 1}`;
}

const fromItem = (item: ProjectScheduleItemResponse): DraftItem => ({
  nodeId: item.nodeId,
  parentNodeId: item.parentNodeId ?? "",
  wbsCode: item.wbsCode,
  title: item.title,
  plannedStart: item.plannedStart,
  plannedEnd: item.plannedEnd,
  sortOrder: item.sortOrder,
  isMilestone: item.isMilestone ?? false,
  baselineStart: item.baselineStart ?? null,
  baselineEnd: item.baselineEnd ?? null,
  predecessors: item.predecessors ?? [],
});

/** "1.1 FS, 2.2 SS +2d": each link by its predecessor's WBS code, type and lag. */
const linksLabel = (item: DraftItem, byId: Map<string, DraftItem>) =>
  item.predecessors
    .map((link) => {
      const from = byId.get(link.predecessorNodeId);
      if (!from) return null;
      const lag = link.lagDays
        ? ` ${link.lagDays > 0 ? "+" : ""}${groupNumber(link.lagDays)}d`
        : "";
      return `${from.wbsCode} ${link.type}${lag}`;
    })
    .filter(Boolean)
    .join(", ");

function useScheduleLinkedWork(projectId: number, version: number | undefined) {
  const { t } = useI18n();
  const panelId = useId();
  const trigger = useRef<HTMLButtonElement>(null);
  const [openId, setOpenId] = useState<string | null>(null);
  useEffect(() => setOpenId(null), [projectId, version]);

  function close() {
    trigger.current?.focus();
    setOpenId(null);
  }

  function linkedWork(row: ProjectScheduleProgressRowResponse) {
    if (!row.linkedCount) return null;
    const expanded = openId === row.nodeId;
    return (
      <Button
        ref={expanded ? trigger : undefined}
        type="button"
        variant="ghost"
        size="sm"
        aria-expanded={expanded}
        aria-controls={expanded ? panelId : undefined}
        onClick={() => setOpenId(expanded ? null : row.nodeId)}
        onKeyDown={(event) => {
          if (expanded && event.key === "Escape") {
            event.preventDefault();
            close();
          }
        }}
        className="h-auto min-h-8 max-w-full gap-1 whitespace-normal px-1 text-start text-primary aria-expanded:bg-muted max-sm:min-h-11"
      >
        <span>{t("projectScheduleProgress.rowWork", { count: groupNumber(row.linkedCount) })}</span>
        <ChevronDown className={cn("size-4", expanded && "rotate-180")} aria-hidden />
        <span className="sr-only"> · {row.wbsCode}</span>
      </Button>
    );
  }

  function workPanel(row: ProjectScheduleProgressRowResponse) {
    if (!version || openId !== row.nodeId || !row.linkedCount) return null;
    return (
      <div
        id={panelId}
        role="region"
        aria-label={t("projectScheduleProgress.work.title", { wbs: row.wbsCode })}
        onKeyDown={(event) => {
          if (event.key === "Escape") {
            event.preventDefault();
            close();
          }
        }}
        className="rounded-md border bg-muted/20"
      >
        <ScheduleLinkedWorkList
          projectId={projectId}
          version={version}
          nodeId={row.nodeId}
          linkedCount={row.linkedCount}
        />
      </div>
    );
  }
  return { linkedWork, workPanel };
}

export const ProjectMasterSchedule = ({
  projectId,
  projectStart,
  projectEnd,
}: ProjectMasterScheduleProps) => {
  // Only people with a valid email can be chosen while the request is emailed to them (FR-042).
  const emailRequired = useApprovalEmailSwitches()("project-schedule.approval-requested");
  const canReceive = useMemo(() => reachableWhen(emailRequired), [emailRequired]);
  const reachable = useCallback(
    <T extends { email?: string | null }>(options: T[]) => options.filter(canReceive),
    [canReceive],
  );
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const onBehalfOf = useOnBehalfDecisions();
  const monthLabel = useMemo(() => {
    return (date: Date) =>
      lang === "vi"
        ? `T${date.getUTCMonth() + 1}`
        : formatDate(date, lang, { month: "short", timeZone: "UTC" });
  }, [lang]);
  const formatScheduleDate = useCallback(
    (value?: string | null) => {
      if (!value) return "—";
      return formatDate(value, lang, DATE_2DIGIT);
    },
    [lang],
  );
  const formatDuration = useCallback(
    (days: number | null) => {
      if (days == null) return "—";
      return t(days === 1 ? "scheduleUx.day" : "scheduleUx.days", { count: days });
    },
    [t],
  );
  const currentUserId = useAppSelector((state) => state.auth.user?.userId ?? null);
  const canManage =
    has(ADMIN_PERMS.operationalProjectsManage) && has(ADMIN_PERMS.opportunitiesManage);
  const [schedule, setSchedule] = useState<ProjectScheduleResponse | null>(null);
  const [revisionId, setRevisionId] = useState<number | null>(null);
  const [items, setItems] = useState<DraftItem[]>([]);
  const itemsById = useMemo(() => new Map(items.map((item) => [item.nodeId, item])), [items]);
  const [changeReason, setChangeReason] = useState("");
  const [approverId, setApproverId] = useState("");
  const [reviewComment, setReviewComment] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [collapsed, setCollapsed] = useState<Set<string>>(() => new Set());
  // Phones start on the list; wider screens on the Gantt (issue #644).
  const [view, setView] = useState<ScheduleView>(() =>
    window.matchMedia("(min-width: 768px)").matches ? "gantt" : "list",
  );
  const [fromDate, setFromDate] = useState("");
  const [toDate, setToDate] = useState("");
  const [rowFilter, setRowFilter] = useState<ScheduleRowFilter>("all");

  useEffect(() => {
    setFromDate("");
    setToDate("");
    setRowFilter("all");
  }, [projectId, revisionId]);
  const rowsRef = useRef<HTMLDivElement>(null);
  const expandRef = useRef<HTMLButtonElement>(null);
  const [fullscreen, setFullscreen] = useState<"native" | "window" | null>(null);

  useEffect(() => {
    const syncFullscreen = () => {
      if (document.fullscreenElement === rowsRef.current && rowsRef.current) {
        setFullscreen("native");
      } else {
        setFullscreen((mode) => (mode === "native" ? null : mode));
      }
    };
    document.addEventListener("fullscreenchange", syncFullscreen);
    return () => document.removeEventListener("fullscreenchange", syncFullscreen);
  }, []);

  useEffect(() => {
    if (!fullscreen) return;
    const button = expandRef.current;
    // The in-window fallback covers the page but leaves its controls in the tab order.
    const covered: HTMLElement[] = [];
    if (fullscreen === "window") {
      let branch: HTMLElement | null = rowsRef.current;
      while (branch?.parentElement && branch !== document.body) {
        for (const sibling of Array.from(branch.parentElement.children)) {
          if (sibling instanceof HTMLElement && sibling !== branch && !sibling.inert) {
            sibling.inert = true;
            covered.push(sibling);
          }
        }
        branch = branch.parentElement;
      }
    }
    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    const escape = (event: KeyboardEvent) => {
      if (event.key === "Escape" && !event.defaultPrevented) {
        if (document.fullscreenElement === rowsRef.current && rowsRef.current) {
          void document.exitFullscreen();
        } else setFullscreen(null);
      }
    };
    document.addEventListener("keydown", escape);
    return () => {
      for (const element of covered) element.inert = false;
      document.body.style.overflow = previousOverflow;
      document.removeEventListener("keydown", escape);
      button?.focus({ preventScroll: true });
    };
  }, [fullscreen]);

  async function toggleFullscreen() {
    const rows = rowsRef.current;
    if (!rows) return;
    if (document.fullscreenElement === rows) {
      await document.exitFullscreen();
    } else if (fullscreen) {
      setFullscreen(null);
    } else {
      try {
        await rows.requestFullscreen();
      } catch {
        // Some mobile browsers only allow fullscreen for video.
        if (rows.isConnected) setFullscreen("window");
      }
    }
  }
  const [editorOpen, setEditorOpen] = useState(false);
  const [deleteTarget, setDeleteTarget] = useState<{
    nodeId: string;
    title: string;
    count: number;
  } | null>(null);
  // Switching away from an unsaved new revision would discard it, so the choice
  // waits here until the user confirms.
  const [pendingRevision, setPendingRevision] = useState<ProjectScheduleRevisionResponse | null>(
    null,
  );
  const errorRef = useRef<HTMLDivElement>(null);
  const openPublished = useRef(
    new URLSearchParams(window.location.search).get("view") === "progress",
  );
  const [emailPreview, setEmailPreview] = useState<ProjectScheduleEmailPreviewResponse | null>(
    null,
  );
  const [previewIndex, setPreviewIndex] = useState(0);
  const [pendingEmailAction, setPendingEmailAction] = useState<
    ((previewToken: string) => Promise<void>) | null
  >(null);

  useEffect(() => {
    if (error) errorRef.current?.scrollIntoView({ block: "nearest" });
  }, [error]);

  const reload = useCallback(async () => {
    const response = await adminApi.getProjectSchedule(projectId);
    setSchedule(response.data);
    const editableRevision = response.data.revisions.find(
      (item) => item.status === "Draft" || item.status === "Rejected",
    );
    // A late-schedule alert opens the version in force, not the newer draft being edited.
    const inForce = openPublished.current
      ? response.data.revisions.find((item) => item.id === response.data.publishedRevisionId)
      : undefined;
    openPublished.current = false;
    const selectedRevision = inForce ?? editableRevision ?? response.data.revisions[0];
    setRevisionId(selectedRevision?.id ?? null);
    setItems(
      selectedRevision
        ? selectedRevision.items.map(fromItem)
        : [makeDefaultItem(projectStart, projectEnd)],
    );
    setChangeReason(selectedRevision?.changeReason ?? "");
    setApproverId(selectedRevision?.approverUserId?.toString() ?? "");
    setReviewComment("");
    setCollapsed(new Set());
    setEditorOpen(canManage && response.data.revisions.length === 0);
    setError(null);
  }, [canManage, projectEnd, projectId, projectStart]);

  useEffect(() => {
    void reload().catch((reason: unknown) => setError(uiError(reason, t("common.error"))));
  }, [reload, t, uiError]);

  const selected = useMemo(
    () => schedule?.revisions.find((item) => item.id === revisionId) ?? null,
    [revisionId, schedule],
  );
  const canEditSelected =
    !selected || selected.status === "Draft" || selected.status === "Rejected";
  const editableDraft = canManage && canEditSelected;
  const approverOptions = reachable(schedule?.approverOptions ?? []);
  const approversWithoutEmail = (schedule?.approverOptions ?? []).filter(
    (user) => !canReceive(user),
  );
  const noEmailNote = approversWithoutEmail.length > 0 && (
    <p role="alert" className="text-sm text-destructive">
      {t("contracts.review.noEmailHidden", {
        names: approversWithoutEmail.map((user) => user.name).join(", "),
      })}
    </p>
  );
  const hasEditableRevision = Boolean(
    schedule?.revisions.some((revision) => revision.status !== "Published"),
  );
  const currentPublished =
    schedule?.revisions.find((revision) => revision.id === schedule.publishedRevisionId) ?? null;
  const isSuperseded =
    selected?.status === "Published" && selected.id !== schedule?.publishedRevisionId;
  // Plan against actual only makes sense for the version in force (issue #644).
  const viewingPublished = selected != null && selected.id === schedule?.publishedRevisionId;
  const {
    progress,
    error: progressError,
    rowByNode: progressRows,
  } = useProjectScheduleProgress(projectId, viewingPublished ? selected.version : null);
  const showActual = progress != null;
  const { linkedWork, workPanel } = useScheduleLinkedWork(projectId, progress?.revisionVersion);
  const isDirty = useMemo(() => {
    if (!selected) return items.length > 0;
    const comparable = (value: DraftItem[]) =>
      value
        .map((item) => ({
          nodeId: item.nodeId,
          parentNodeId: item.parentNodeId,
          wbsCode: item.wbsCode.trim(),
          title: item.title.trim(),
          plannedStart: item.plannedStart,
          plannedEnd: item.plannedEnd,
          sortOrder: item.sortOrder,
          isMilestone: item.isMilestone,
          baselineStart: item.baselineStart,
          baselineEnd: item.baselineEnd,
          predecessors: item.predecessors.toSorted((left, right) =>
            left.predecessorNodeId.localeCompare(right.predecessorNodeId),
          ),
        }))
        .sort((left, right) => left.nodeId.localeCompare(right.nodeId));
    return (
      changeReason.trim() !== (selected.changeReason ?? "").trim() ||
      JSON.stringify(comparable(items)) !== JSON.stringify(comparable(selected.items.map(fromItem)))
    );
  }, [changeReason, items, selected]);
  const showEditor = editorOpen && editableDraft;
  const revisionSelectDisabled = busy || (isDirty && selected != null);
  const nextVersion = useMemo(
    () =>
      (schedule?.revisions.reduce((max, revision) => Math.max(max, revision.version), 0) ?? 0) + 1,
    [schedule],
  );

  // Draft, rejected and new revisions all work on the same live copy. Published
  // and pending revisions are read from the server response.
  const viewItems = useMemo(
    () =>
      selected && selected.status !== "Draft" && selected.status !== "Rejected"
        ? selected.items.map(fromItem)
        : items,
    [items, selected],
  );
  const invalidRange = Boolean(
    (fromDate && toDate && fromDate > toDate) || fromDate.length > 10 || toDate.length > 10,
  );
  const rangeStart = invalidRange ? null : dayNumber(fromDate);
  const rangeEnd = invalidRange ? null : dayNumber(toDate);
  const rangeItems = useMemo(() => {
    if (rangeStart == null && rangeEnd == null) return viewItems;
    return viewItems.filter((item) => {
      const start = dayNumber(item.plannedStart);
      const end = dayNumber(item.plannedEnd);
      return (
        start != null &&
        end != null &&
        (rangeStart == null || end >= rangeStart) &&
        (rangeEnd == null || start <= rangeEnd)
      );
    });
  }, [viewItems, rangeStart, rangeEnd]);
  const rangeProgress = useMemo(() => {
    if (!progress || rangeItems === viewItems) return progress;
    const ids = new Set(rangeItems.map((item) => item.nodeId));
    return { ...progress, rows: progress.rows.filter((row) => ids.has(row.nodeId)) };
  }, [progress, rangeItems, viewItems]);
  const treeRows = useMemo(() => buildTreeRows(rangeItems), [rangeItems]);
  const branchIds = useMemo(
    () => treeRows.filter((row) => row.hasChildren).map((row) => row.item.nodeId),
    [treeRows],
  );
  const hasCollapsedBranch = branchIds.some((id) => collapsed.has(id));
  const showTree = !showActual || rowFilter === "all";
  const toggleAllBranches = () => {
    setCollapsed((current) => {
      const next = new Set(current);
      for (const id of branchIds) {
        if (hasCollapsedBranch) next.delete(id);
        else next.add(id);
      }
      return next;
    });
  };
  // A status filter lists the matching leaf items on their own, in WBS order, without the tree.
  const visibleRows = useMemo(
    () =>
      showTree
        ? visibleTreeRows(treeRows, collapsed)
        : treeRows
            .filter((row) => progressRows.get(row.item.nodeId)?.status === rowFilter)
            .map((row) => ({ ...row, depth: 1, hasChildren: false })),
    [progressRows, rowFilter, showTree, treeRows, collapsed],
  );
  const listMode = showActual && view === "list";
  const showLateItems = () => {
    setFromDate("");
    setToDate("");
    setRowFilter("Delayed");
    rowsRef.current?.focus({ preventScroll: true });
    rowsRef.current?.scrollIntoView({
      block: "start",
      behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth",
    });
  };
  const editorTree = useMemo(() => (showEditor ? buildTreeRows(items) : []), [items, showEditor]);
  const editorRows = useMemo(() => visibleTreeRows(editorTree, collapsed), [collapsed, editorTree]);
  const sortedItems = useMemo(
    () =>
      showEditor
        ? items.toSorted((left, right) => compareWbsCode(left.wbsCode, right.wbsCode))
        : [],
    [items, showEditor],
  );
  const descendantIds = useMemo(
    () =>
      new Map(
        editorTree.map(
          ({ item }) => [item.nodeId, collectDescendantIds(items, item.nodeId)] as const,
        ),
      ),
    [items, editorTree],
  );

  const scheduleBounds = useMemo(() => {
    const starts = viewItems
      .map((item) => item.plannedStart)
      .filter(Boolean)
      .sort();
    const ends = viewItems
      .map((item) => item.plannedEnd)
      .filter(Boolean)
      .sort();
    return {
      start: starts[0] ?? projectStart?.slice(0, 10) ?? null,
      end: ends[ends.length - 1] ?? projectEnd?.slice(0, 10) ?? null,
    };
  }, [projectEnd, projectStart, viewItems]);
  const totalDuration = durationDays(scheduleBounds.start, scheduleBounds.end);
  const milestoneCount = viewItems.filter((item) => item.isMilestone).length;
  const outsideFrameCount = useMemo(() => {
    const frameStart = dayNumber(projectStart);
    const frameEnd = dayNumber(projectEnd);
    if (frameStart == null || frameEnd == null) return 0;
    return viewItems.filter((item) => {
      const start = dayNumber(item.plannedStart);
      const end = dayNumber(item.plannedEnd);
      return start == null || end == null || start < frameStart || end > frameEnd;
    }).length;
  }, [projectEnd, projectStart, viewItems]);

  const timeline = useMemo(() => {
    const starts = viewItems
      .map((item) => dayNumber(item.plannedStart))
      .filter((value): value is number => value != null);
    const ends = viewItems
      .map((item) => dayNumber(item.plannedEnd))
      .filter((value): value is number => value != null);
    const frameStart = dayNumber(projectStart);
    const frameEnd = dayNumber(projectEnd);
    if (frameStart != null) starts.push(frameStart);
    if (frameEnd != null) ends.push(frameEnd);
    if (starts.length === 0 || ends.length === 0) return null;

    const start = rangeStart ?? Math.min(...starts);
    const end = rangeEnd ?? Math.max(...ends);
    if (end < start) return null;
    const total = Math.max(1, end - start + 1);
    const days =
      total <= 62
        ? Array.from({ length: total }, (_, index) => {
            const date = new Date((start + index) * DAY_MS);
            return formatDate(date, lang, { day: "2-digit", month: "2-digit", timeZone: "UTC" });
          })
        : [];
    const months: Array<{
      key: string;
      left: number;
      width: number;
      label: string;
      /** The range starts or ends inside this month, so the column is narrower. */
      partial: boolean;
    }> = [];
    const first = new Date(start * DAY_MS);
    let year = first.getUTCFullYear();
    let month = first.getUTCMonth();
    // A partially typed year must not create thousands of month columns.
    const longRange = total > 3660;
    while (!days.length && !longRange) {
      const date = new Date(0);
      const monthStart = date.setUTCFullYear(year, month, 1) / DAY_MS;
      const nextMonthStart = new Date(date).setUTCMonth(month + 1) / DAY_MS;
      const visibleStart = Math.max(start, monthStart);
      const visibleEnd = Math.min(end + 1, nextMonthStart);
      if (visibleEnd > visibleStart) {
        months.push({
          key: `${year}-${month}`,
          left: ((visibleStart - start) / total) * 100,
          width: ((visibleEnd - visibleStart) / total) * 100,
          label: monthLabel(date),
          partial: visibleStart > monthStart || visibleEnd < nextMonthStart,
        });
      }
      if (nextMonthStart > end) break;
      month += 1;
      if (month > 11) {
        month = 0;
        year += 1;
      }
    }

    // The year sits in its own band above the months so a month label never has
    // to carry four digits and get clipped in a narrow column.
    const years: Array<{ key: string; left: number; width: number; label: string }> = [];
    if (longRange) {
      for (let i = 0; i < 5; i++) {
        const label = String(
          new Date((start + Math.floor((total * i) / 5)) * DAY_MS).getUTCFullYear(),
        );
        years.push({ key: label, label, left: i * 20, width: 20 });
      }
    }
    for (const month of months) {
      const yearKey = month.key.slice(0, month.key.indexOf("-"));
      const current = years[years.length - 1];
      if (current?.key === yearKey) {
        current.width = month.left + month.width - current.left;
      } else {
        years.push({ key: yearKey, left: month.left, width: month.width, label: yearKey });
      }
    }

    const today = dayNumber(localDateToday());
    return {
      start,
      total,
      months,
      days,
      period: [start, end]
        .map((day) => formatDate(new Date(day * DAY_MS), lang, { ...DATE_2DIGIT, timeZone: "UTC" }))
        .join(" – "),
      years,
      // Every month is labelled while the axis has room for it. Longer spans
      // fall back to every second or third month so labels stay readable; each
      // label then spans the months it stands for instead of being clipped.
      labelEvery: months.length > 12 ? Math.ceil(months.length / 12) : 1,
      todayLeft:
        today != null && today >= start && today <= end
          ? ((today - start + 0.5) / total) * 100
          : null,
      frameLeft: frameStart != null ? ((frameStart - start) / total) * 100 : null,
      frameWidth:
        frameStart != null && frameEnd != null ? ((frameEnd - frameStart + 1) / total) * 100 : null,
    };
  }, [lang, monthLabel, projectEnd, projectStart, rangeStart, rangeEnd, viewItems]);

  const barStyle = useCallback(
    (item: DraftItem) => {
      if (!timeline) return null;
      const start = dayNumber(item.plannedStart);
      const end = dayNumber(item.plannedEnd);
      if (start == null || end == null) return null;
      return {
        left: `${((start - timeline.start) / timeline.total) * 100}%`,
        width: `${Math.max(((end - start + 1) / timeline.total) * 100, 0.6)}%`,
      };
    },
    [timeline],
  );
  const milestoneStyle = useCallback(
    (item: DraftItem) => {
      if (!timeline) return null;
      const start = dayNumber(item.plannedStart);
      if (start == null) return null;
      return { left: `${((start - timeline.start + 0.5) / timeline.total) * 100}%` };
    },
    [timeline],
  );

  const diffBaseline = useMemo(() => {
    const published = (schedule?.revisions ?? [])
      .filter((revision) => revision.status === "Published")
      .sort((left, right) => right.version - left.version);
    if (selected?.status === "Published") {
      return published.find((revision) => revision.version < selected.version) ?? null;
    }
    return published[0] ?? null;
  }, [schedule, selected]);

  const diffRows = useMemo<ScheduleDiffRow[]>(() => {
    if (!diffBaseline) return [];
    const currentItems =
      revisionId == null || selected?.status === "Draft" || selected?.status === "Rejected"
        ? items
        : (selected?.items.map(fromItem) ?? []);
    const baselineItems = diffBaseline.items.map(fromItem);
    const baselineById = new Map(baselineItems.map((item) => [item.nodeId, item]));
    const currentById = new Map(currentItems.map((item) => [item.nodeId, item]));
    const rows: ScheduleDiffRow[] = [];

    for (const current of currentItems) {
      const previous = baselineById.get(current.nodeId);
      if (!previous) {
        rows.push({
          key: `added-${current.nodeId}`,
          status: "Added",
          wbsCode: current.wbsCode,
          title: current.title,
        });
        continue;
      }

      const details: string[] = [];
      if (previous.wbsCode.trim() !== current.wbsCode.trim()) {
        details.push(`${t("scheduleUx.wbs")}: ${previous.wbsCode} → ${current.wbsCode}`);
      }
      if (previous.title.trim() !== current.title.trim()) {
        details.push(`${t("scheduleUx.workItem")}: ${previous.title} → ${current.title}`);
      }
      if (previous.parentNodeId !== current.parentNodeId) {
        const previousParent = previous.parentNodeId
          ? (baselineById.get(previous.parentNodeId)?.wbsCode ?? "—")
          : t("scheduleUx.rootItem");
        const currentParent = current.parentNodeId
          ? (currentById.get(current.parentNodeId)?.wbsCode ?? "—")
          : t("scheduleUx.rootItem");
        details.push(`${t("scheduleUx.parentItem")}: ${previousParent} → ${currentParent}`);
      }
      if (previous.plannedStart !== current.plannedStart) {
        details.push(
          `${t("operationalProjects.schedule.start")}: ${formatScheduleDate(previous.plannedStart)} → ${formatScheduleDate(current.plannedStart)}`,
        );
      }
      if (previous.plannedEnd !== current.plannedEnd) {
        details.push(
          `${t("operationalProjects.schedule.end")}: ${formatScheduleDate(previous.plannedEnd)} → ${formatScheduleDate(current.plannedEnd)}`,
        );
      }
      if (previous.isMilestone !== current.isMilestone) {
        details.push(
          `${t("scheduleUx.import.milestone")}: ${previous.isMilestone ? "✓" : "—"} → ${current.isMilestone ? "✓" : "—"}`,
        );
      }
      const previousLinks = linksLabel(previous, baselineById);
      const currentLinks = linksLabel(current, currentById);
      if (previousLinks !== currentLinks) {
        details.push(
          t("scheduleUx.import.after", {
            links: `${previousLinks || "—"} → ${currentLinks || "—"}`,
          }),
        );
      }
      if (
        previous.baselineStart !== current.baselineStart ||
        previous.baselineEnd !== current.baselineEnd
      ) {
        const span = (item: DraftItem) =>
          item.baselineStart && item.baselineEnd
            ? `${formatScheduleDate(item.baselineStart)} – ${formatScheduleDate(item.baselineEnd)}`
            : "—";
        details.push(
          t("scheduleUx.import.baselineChanged", { from: span(previous), to: span(current) }),
        );
      }
      if (details.length > 0) {
        rows.push({
          key: `changed-${current.nodeId}`,
          status: "Changed",
          wbsCode: current.wbsCode,
          title: current.title,
          detail: details.join(" · "),
        });
      }
    }

    for (const previous of baselineItems) {
      if (!currentById.has(previous.nodeId)) {
        rows.push({
          key: `removed-${previous.nodeId}`,
          status: "Removed",
          wbsCode: previous.wbsCode,
          title: previous.title,
        });
      }
    }
    return rows;
  }, [diffBaseline, formatScheduleDate, items, revisionId, selected, t]);

  const savePayload = (
    rowVersion?: string | null,
  ): {
    changeReason: string;
    items: SaveProjectScheduleItemRequest[];
    rowVersion?: string | null;
  } => ({
    changeReason: changeReason.trim(),
    rowVersion: rowVersion ?? null,
    items: items.map((item) => ({
      nodeId: item.nodeId,
      parentNodeId: item.parentNodeId || null,
      wbsCode: item.wbsCode.trim(),
      title: item.title.trim(),
      plannedStart: item.plannedStart,
      plannedEnd: item.plannedEnd,
      sortOrder: item.sortOrder,
      isMilestone: item.isMilestone,
      baselineStart: item.baselineStart,
      baselineEnd: item.baselineEnd,
      // A link to an item deleted from the draft goes with it.
      predecessors: item.predecessors.filter((link) => itemsById.has(link.predecessorNodeId)),
    })),
  });

  const validateSchedule = (): string | null => {
    if (items.length === 0) return t("operationalProjects.schedule.validation.atLeastOneItem");
    if (items.length > 500) return t("operationalProjects.schedule.validation.tooManyItems");

    const codes = new Set<string>();
    const byId = new Map(items.map((item) => [item.nodeId, item]));
    for (const [index, item] of items.entries()) {
      const code = item.wbsCode.trim();
      if (!code)
        return t("operationalProjects.schedule.validation.wbsRequired", { index: index + 1 });
      if (code.length > 80)
        return t("operationalProjects.schedule.validation.wbsTooLong", { index: index + 1 });
      const normalizedCode = code.toLocaleLowerCase();
      if (codes.has(normalizedCode))
        return t("operationalProjects.schedule.validation.wbsDuplicate", { code });
      codes.add(normalizedCode);

      const title = item.title.trim();
      if (!title)
        return t("operationalProjects.schedule.validation.titleRequired", { index: index + 1 });
      if (title.length > 300)
        return t("operationalProjects.schedule.validation.titleTooLong", { index: index + 1 });
      if (!item.plannedStart)
        return t("operationalProjects.schedule.validation.startRequired", { index: index + 1 });
      if (!item.plannedEnd)
        return t("operationalProjects.schedule.validation.endRequired", { index: index + 1 });
      if (item.plannedEnd < item.plannedStart)
        return t("operationalProjects.schedule.validation.dateOrder", { index: index + 1 });
    }

    for (const [index, item] of items.entries()) {
      if (!item.parentNodeId) continue;
      const parent = byId.get(item.parentNodeId);
      if (!parent || parent.nodeId === item.nodeId)
        return t("operationalProjects.schedule.validation.parentInvalid", { index: index + 1 });
      if (item.plannedStart < parent.plannedStart || item.plannedEnd > parent.plannedEnd)
        return t("operationalProjects.schedule.validation.parentDates", { index: index + 1 });
    }

    for (const item of items) {
      const visited = new Set<string>();
      let current: DraftItem | undefined = item;
      while (current?.parentNodeId) {
        if (visited.has(current.nodeId))
          return t("operationalProjects.schedule.validation.parentCycle");
        visited.add(current.nodeId);
        current = byId.get(current.parentNodeId);
      }
    }
    return null;
  };

  const startRevision = async () => {
    if (!schedule) return;
    const published = schedule.revisions.find((item) => item.id === schedule.publishedRevisionId);
    setItems(
      published ? published.items.map(fromItem) : [makeDefaultItem(projectStart, projectEnd)],
    );
    setChangeReason("");
    setApproverId("");
    setRevisionId(null);
    setCollapsed(new Set());
    setEditorOpen(true);
    setError(null);
  };

  const selectRevision = (revision: ProjectScheduleRevisionResponse) => {
    setRevisionId(revision.id);
    setItems(revision.items.map(fromItem));
    setChangeReason(revision.changeReason ?? "");
    setApproverId(revision.approverUserId?.toString() ?? "");
    setCollapsed(new Set());
    setEditorOpen(false);
    setError(null);
  };

  const persist = async (): Promise<ProjectScheduleRevisionResponse | null> => {
    const validationError = validateSchedule();
    if (validationError) {
      setError(validationError);
      return null;
    }
    setBusy(true);
    setError(null);
    try {
      const response =
        revisionId == null
          ? await adminApi.createProjectScheduleRevision(projectId, savePayload())
          : await adminApi.updateProjectScheduleRevision(
              projectId,
              revisionId,
              savePayload(schedule?.revisions.find((item) => item.id === revisionId)?.rowVersion),
            );
      setSchedule(response.data);
      const saved =
        response.data.revisions.find((item) => item.id === revisionId) ??
        response.data.revisions.find((item) => item.status === "Draft") ??
        response.data.revisions[0] ??
        null;
      setRevisionId(saved?.id ?? null);
      setItems(saved ? saved.items.map(fromItem) : []);
      setChangeReason(saved?.changeReason ?? "");
      const savedApprover = saved?.approverUserId?.toString();
      setApproverId((current) => savedApprover || current);
      return saved;
    } catch (reason) {
      setError(uiError(reason, t("common.error")));
      return null;
    } finally {
      setBusy(false);
    }
  };

  const save = async () => {
    const saved = await persist();
    if (saved) setToastSuccess("operationalProjects.schedule.saved");
  };

  const sendForApproval = async (target: ProjectScheduleRevisionResponse, previewToken: string) => {
    setBusy(true);
    setError(null);
    try {
      const response = await adminApi.submitProjectScheduleRevision(
        projectId,
        target.id,
        Number(approverId),
        target.rowVersion,
        previewToken,
      );
      setSchedule(response.data);
      setRevisionId(target.id);
      setEditorOpen(false);
      toast({ title: t("operationalProjects.schedule.submitted") });
    } catch (reason) {
      setError(uiError(reason, t("common.error")));
    } finally {
      setBusy(false);
    }
  };

  const showEmailPreview = async (
    target: ProjectScheduleRevisionResponse,
    action: "Submit" | "Publish",
    next: (previewToken: string) => Promise<void>,
  ) => {
    setBusy(true);
    setError(null);
    try {
      const response = await adminApi.previewProjectScheduleForAction(
        projectId,
        target.id,
        action,
        action === "Submit" ? Number(approverId) : undefined,
      );
      setEmailPreview(response.data);
      setPreviewIndex(0);
      setPendingEmailAction(() => next);
    } catch (reason) {
      setError(uiError(reason, t("common.error")));
    } finally {
      setBusy(false);
    }
  };

  const submit = async () => {
    if (!approverId || !canEditSelected) return;
    const version = selected?.version ?? nextVersion;
    if (version > 1 && !changeReason.trim()) {
      setError(t("scheduleUx.changeReasonRequired"));
      setEditorOpen(true);
      return;
    }
    // Saving a rejected revision puts it back into Draft on the server. Unsaved
    // edits and the first revision also need a save before the preview.
    const needsPersist =
      !selected || revisionId == null || isDirty || selected.status === "Rejected";
    const target = needsPersist ? await persist() : selected;
    if (!target || target.status !== "Draft") return;
    await showEmailPreview(target, "Submit", (token) => sendForApproval(target, token));
  };

  const reassign = async () => {
    if (!selected || selected.status !== "PendingApproval" || !approverId) return;
    await showEmailPreview(selected, "Submit", (token) => sendForApproval(selected, token));
  };

  const review = async (decision: "Approve" | "Reject") => {
    if (!selected) return;
    if (decision === "Approve") {
      await showEmailPreview(selected, "Publish", (token) =>
        performReview(selected, decision, token),
      );
      return;
    }
    await performReview(selected, decision);
  };

  const performReview = async (
    target: ProjectScheduleRevisionResponse,
    decision: "Approve" | "Reject",
    previewToken?: string,
  ) => {
    setBusy(true);
    setError(null);
    try {
      const response = await adminApi.reviewProjectScheduleRevision(
        projectId,
        target.id,
        decision,
        reviewComment,
        target.rowVersion,
        previewToken,
      );
      setSchedule(response.data);
      setRevisionId(target.id);
      setEditorOpen(false);
      setReviewComment("");
      toast({
        title: t(
          decision === "Approve"
            ? "operationalProjects.schedule.published"
            : "operationalProjects.schedule.rejected",
        ),
      });
    } catch (reason) {
      setError(uiError(reason, t("common.error")));
    } finally {
      setBusy(false);
    }
  };

  const setToastSuccess = (key: string) => toast({ title: t(key) });
  const displayTitle = (item: DraftItem) => item.title.trim() || t("scheduleUx.untitled");
  const toggleCollapsed = (nodeId: string) =>
    setCollapsed((current) => {
      const next = new Set(current);
      if (next.has(nodeId)) next.delete(nodeId);
      else next.add(nodeId);
      return next;
    });
  const patchItem = (nodeId: string, change: Partial<DraftItem>) =>
    setItems((current) => {
      const original = current.find((item) => item.nodeId === nodeId);
      if (!original) return current;

      const updated = {
        ...original,
        ...change,
      };
      if (change.parentNodeId !== undefined && change.parentNodeId !== original.parentNodeId) {
        updated.wbsCode = suggestWbsCode(current, change.parentNodeId);
      }

      const next = current.map((item) => (item.nodeId === nodeId ? updated : item));
      if (updated.wbsCode === original.wbsCode) return next;

      const oldPrefix = `${original.wbsCode}.`;
      const newPrefix = `${updated.wbsCode}.`;
      const descendants = collectDescendantIds(current, nodeId);
      return next.map((item) => {
        if (!descendants.has(item.nodeId) || !item.wbsCode.startsWith(oldPrefix)) return item;
        return {
          ...item,
          wbsCode: `${newPrefix}${item.wbsCode.slice(oldPrefix.length)}`,
        };
      });
    });
  const addChild = (parent: DraftItem) => {
    setItems((current) => {
      const child = makeDefaultItem(projectStart, projectEnd);
      child.parentNodeId = parent.nodeId;
      child.wbsCode = suggestWbsCode(current, parent.nodeId);
      child.plannedStart = parent.plannedStart;
      child.plannedEnd = parent.plannedEnd;
      return [...current, child];
    });
    setCollapsed((current) => {
      if (!current.has(parent.nodeId)) return current;
      const next = new Set(current);
      next.delete(parent.nodeId);
      return next;
    });
  };
  const addRootItem = () =>
    setItems((current) => {
      const item = makeDefaultItem(projectStart, projectEnd);
      item.wbsCode = suggestWbsCode(current);
      return [...current, item];
    });
  const requestDelete = (item: DraftItem) => {
    const descendants = collectDescendantIds(items, item.nodeId);
    if (descendants.size === 0) {
      setItems((current) => current.filter((entry) => entry.nodeId !== item.nodeId));
      return;
    }
    setDeleteTarget({
      nodeId: item.nodeId,
      title: displayTitle(item),
      count: descendants.size,
    });
  };
  const confirmDelete = () => {
    if (!deleteTarget) return;
    const target = deleteTarget;
    setItems((current) => {
      const descendants = collectDescendantIds(current, target.nodeId);
      return current.filter(
        (entry) => entry.nodeId !== target.nodeId && !descendants.has(entry.nodeId),
      );
    });
    setDeleteTarget(null);
  };

  const decideOnBehalfOf = selected ? onBehalfOf("ProjectSchedule", selected.id) : null;
  const isApprover =
    selected?.status === "PendingApproval" &&
    (selected.approverUserId === currentUserId || decideOnBehalfOf !== null);
  const stateText = t(
    isSuperseded
      ? "scheduleUx.masterState.Superseded"
      : `scheduleUx.masterState.${selected?.status ?? "Draft"}`,
    isSuperseded ? { version: currentPublished?.version ?? "" } : undefined,
  );
  const approverSelectOptions = approverOptions.map((user) => personOption(user, t));
  const importInputRef = useRef<HTMLInputElement>(null);
  const excelInputRef = useRef<HTMLInputElement>(null);
  const downloadExcelTemplate = async () => {
    setError(null);
    try {
      const { data } = await adminApi.downloadProjectScheduleTemplate(projectId, lang);
      saveBlob(data, `nicon-master-schedule-template-${lang}.xlsx`);
    } catch (reason) {
      // The body is a Blob, so read the server reason (403 only CRM, 404) out of it.
      setError(await extractDownloadError(reason, t("common.error"), t));
    }
  };
  const importMsProject = async (file: File) => {
    setBusy(true);
    setError(null);
    try {
      const { data } = await adminApi.importProjectSchedule(projectId, file);
      setItems(data.items.map(fromItem));
      setCollapsed(new Set());
      setChangeReason((current) =>
        current.trim()
          ? current
          : t(
              /.xlsx$/i.test(data.sourceName)
                ? "scheduleUx.import.excelReason"
                : "scheduleUx.import.reason",
              { file: data.sourceName },
            ),
      );
      toast({
        title: t("scheduleUx.import.done", { count: data.items.length, file: data.sourceName }),
        description: data.warnings.length
          ? [
              ...data.warnings.slice(0, 3).map((warning) =>
                t(`scheduleUx.import.warning.${warning.code}`, {
                  wbs: warning.wbs,
                  value: warning.value ?? "",
                }),
              ),
              ...(data.warnings.length > 3
                ? [t("scheduleUx.import.moreWarnings", { count: data.warnings.length - 3 })]
                : []),
            ].join(" ")
          : t("scheduleUx.import.review"),
      });
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setBusy(false);
      if (importInputRef.current) importInputRef.current.value = "";
      if (excelInputRef.current) excelInputRef.current.value = "";
    }
  };

  const renderEditor = () =>
    showEditor ? (
      <section aria-labelledby="schedule-editor-heading" className="space-y-3 border-t pt-4">
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div className="max-w-3xl space-y-1">
            <h3
              id="schedule-editor-heading"
              className="text-sm font-semibold flex items-center gap-2"
            >
              {t("scheduleUx.editSchedule")}
              <InfoTip>
                <p>{t("scheduleUx.masterFormGuide")}</p>
                <p>{t("scheduleUx.constructionOrderHint")}</p>
                <p>{t("scheduleUx.wbsCodeHelp")}</p>
              </InfoTip>
            </h3>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <input
              ref={importInputRef}
              type="file"
              accept=".xml,text/xml,application/xml"
              className="hidden"
              tabIndex={-1}
              aria-label={t("scheduleUx.import.file")}
              data-testid="schedule-import-input"
              onChange={(event) => {
                const file = event.target.files?.[0];
                if (file) void importMsProject(file);
              }}
            />
            <Button
              variant="outline"
              size="sm"
              disabled={busy}
              onClick={() => importInputRef.current?.click()}
            >
              <FileUp className="mr-1.5 h-4 w-4" aria-hidden />
              {t("scheduleUx.import.action")}
            </Button>
            <input
              ref={excelInputRef}
              type="file"
              accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
              className="hidden"
              tabIndex={-1}
              aria-label={t("scheduleUx.import.excelFile")}
              data-testid="schedule-import-excel-input"
              onChange={(event) => {
                const file = event.target.files?.[0];
                if (file) void importMsProject(file);
              }}
            />
            <Button
              variant="outline"
              size="sm"
              disabled={busy}
              onClick={() => excelInputRef.current?.click()}
            >
              <FileUp className="mr-1.5 h-4 w-4" aria-hidden />
              {t("scheduleUx.import.excelAction")}
            </Button>
            <Button variant="link" size="sm" onClick={() => void downloadExcelTemplate()}>
              {t("scheduleUx.import.excelTemplate")}
            </Button>
            <InfoTip>
              <p>{t("scheduleUx.import.help")}</p>
              <p>{t("scheduleUx.import.excelHelp")}</p>
            </InfoTip>
            <Button variant="ghost" size="sm" onClick={() => setEditorOpen(false)}>
              {t("scheduleUx.hideEditor")}
            </Button>
          </div>
        </div>
        <div className="space-y-1.5">
          <div className="flex items-center gap-2">
            <Label htmlFor="schedule-change-reason">
              {t("operationalProjects.schedule.changeReason")}
            </Label>
            <InfoTip>{t("scheduleUx.changeReasonHint")}</InfoTip>
          </div>
          <Textarea
            id="schedule-change-reason"
            value={changeReason}
            onChange={(event) => setChangeReason(event.target.value)}
            maxLength={2000}
            rows={3}
          />
        </div>
        <div
          className="-mx-4 overflow-x-auto border-y [contain:layout] sm:mx-0"
          role="region"
          aria-label={t("scheduleUx.editSchedule")}
          tabIndex={0}
        >
          <table className="w-full min-w-[900px] text-sm">
            <caption className="sr-only">{t("scheduleUx.editSchedule")}</caption>
            <thead className="bg-workspace/90">
              <tr className="border-b text-left text-[11px] font-semibold text-muted-foreground">
                <th scope="col" className="py-2 pl-3 pr-2 font-medium">
                  {t("scheduleUx.wbs")}
                </th>
                <th scope="col" className="py-2 pl-8 pr-2 font-medium">
                  {t("scheduleUx.workItem")}
                </th>
                <th scope="col" className="py-2 pr-2 font-medium">
                  {t("scheduleUx.parentItem")}
                </th>
                <th scope="col" className="py-2 pr-2 font-medium">
                  {t("operationalProjects.schedule.start")}
                </th>
                <th scope="col" className="py-2 pr-2 font-medium">
                  {t("operationalProjects.schedule.end")}
                </th>
                <th scope="col" className="whitespace-nowrap py-2 pr-2 font-medium">
                  {t("scheduleUx.duration")}
                </th>
                <th scope="col" className="py-2 pl-2 text-right font-medium">
                  <span className="sr-only">{t("common.edit")}</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {editorRows.map((row) => {
                const item = row.item;
                const blocked = descendantIds.get(item.nodeId);
                const parentCandidates = sortedItems.filter(
                  (parent) => parent.nodeId !== item.nodeId && !blocked?.has(parent.nodeId),
                );
                const selectedParent = item.parentNodeId
                  ? items.find((parent) => parent.nodeId === item.parentNodeId)
                  : null;
                const duration = durationDays(item.plannedStart, item.plannedEnd);
                return (
                  <tr
                    key={item.nodeId}
                    className={cn(
                      "border-b align-top last:border-0",
                      row.depth === 0 && "bg-muted/20",
                    )}
                  >
                    <td className="py-2 pl-3 pr-2">
                      <div className="space-y-1">
                        <Label htmlFor={`schedule-wbs-${item.nodeId}`} className="sr-only">
                          {t("scheduleUx.wbsCode")}
                        </Label>
                        <Input
                          id={`schedule-wbs-${item.nodeId}`}
                          value={item.wbsCode}
                          onChange={(event) =>
                            patchItem(item.nodeId, { wbsCode: event.target.value })
                          }
                          maxLength={80}
                          className="w-24"
                          aria-invalid={items.some(
                            (candidate) =>
                              candidate.nodeId !== item.nodeId &&
                              candidate.wbsCode.trim().toLocaleLowerCase() ===
                                item.wbsCode.trim().toLocaleLowerCase(),
                          )}
                        />
                      </div>
                    </td>
                    <td className="py-2 pr-2">
                      <div className="space-y-1">
                        <Label htmlFor={`schedule-title-${item.nodeId}`} className="sr-only">
                          {t("scheduleUx.workItem")}
                        </Label>
                        <div
                          className="flex items-start gap-1"
                          style={{ paddingLeft: `${row.depth * 16}px` }}
                        >
                          <span className="mt-1 flex h-7 w-7 shrink-0 items-center justify-center">
                            {row.hasChildren ? (
                              <button
                                type="button"
                                onClick={() => toggleCollapsed(item.nodeId)}
                                aria-expanded={!collapsed.has(item.nodeId)}
                                aria-label={t(
                                  collapsed.has(item.nodeId)
                                    ? "scheduleUx.expandItem"
                                    : "scheduleUx.collapseItem",
                                  { name: displayTitle(item) },
                                )}
                                className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded text-muted-foreground hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                              >
                                {collapsed.has(item.nodeId) ? (
                                  <ChevronRight className="h-4 w-4" />
                                ) : (
                                  <ChevronDown className="h-4 w-4" />
                                )}
                              </button>
                            ) : null}
                          </span>
                          <Input
                            id={`schedule-title-${item.nodeId}`}
                            value={item.title}
                            placeholder={t("scheduleUx.taskExample")}
                            onChange={(event) =>
                              patchItem(item.nodeId, { title: event.target.value })
                            }
                            maxLength={300}
                            className="min-w-[220px]"
                          />
                        </div>
                        {(item.isMilestone ||
                          item.predecessors.length > 0 ||
                          item.baselineStart) && (
                          <p
                            className="flex flex-wrap items-center gap-x-3 gap-y-0.5 text-xs text-muted-foreground"
                            style={{ paddingLeft: `${row.depth * 16 + 32}px` }}
                          >
                            {item.isMilestone && (
                              <span className="inline-flex items-center gap-1">
                                <Diamond className="h-3 w-3" aria-hidden />
                                {t("scheduleUx.import.milestone")}
                              </span>
                            )}
                            {item.predecessors.length > 0 && (
                              <span>
                                {t("scheduleUx.import.after", {
                                  links: linksLabel(item, itemsById),
                                })}
                              </span>
                            )}
                            {item.baselineStart && item.baselineEnd && (
                              <span>
                                {t("scheduleUx.import.baseline", {
                                  start: formatScheduleDate(item.baselineStart),
                                  end: formatScheduleDate(item.baselineEnd),
                                })}
                              </span>
                            )}
                          </p>
                        )}
                      </div>
                    </td>
                    <td className="py-2 pr-2">
                      <div className="space-y-1">
                        <Label htmlFor={`schedule-parent-${item.nodeId}`} className="sr-only">
                          {t("scheduleUx.parentItem")}
                        </Label>
                        <Select
                          value={item.parentNodeId || "none"}
                          onValueChange={(value) =>
                            patchItem(item.nodeId, {
                              parentNodeId: value === "none" ? "" : value,
                            })
                          }
                        >
                          <SelectTrigger
                            id={`schedule-parent-${item.nodeId}`}
                            className="min-w-[160px]"
                            title={
                              selectedParent
                                ? `${selectedParent.wbsCode} · ${displayTitle(selectedParent)}`
                                : t("scheduleUx.rootItem")
                            }
                          >
                            <SelectValue />
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value="none">{t("scheduleUx.rootItem")}</SelectItem>
                            {parentCandidates.map((parent) => (
                              <SelectItem key={parent.nodeId} value={parent.nodeId}>
                                {parent.wbsCode} · {displayTitle(parent)}
                              </SelectItem>
                            ))}
                          </SelectContent>
                        </Select>
                      </div>
                    </td>
                    <td className="py-2 pr-2">
                      <div className="space-y-1">
                        <Label htmlFor={`schedule-start-${item.nodeId}`} className="sr-only">
                          {t("operationalProjects.schedule.start")}
                        </Label>
                        <Input
                          id={`schedule-start-${item.nodeId}`}
                          type="date"
                          value={item.plannedStart}
                          onChange={(event) =>
                            patchItem(item.nodeId, { plannedStart: event.target.value })
                          }
                          className="min-w-[140px]"
                        />
                      </div>
                    </td>
                    <td className="py-2 pr-2">
                      <div className="space-y-1">
                        <Label htmlFor={`schedule-end-${item.nodeId}`} className="sr-only">
                          {t("operationalProjects.schedule.end")}
                        </Label>
                        <Input
                          id={`schedule-end-${item.nodeId}`}
                          type="date"
                          value={item.plannedEnd}
                          onChange={(event) =>
                            patchItem(item.nodeId, { plannedEnd: event.target.value })
                          }
                          className="min-w-[140px]"
                        />
                      </div>
                    </td>
                    <td className="whitespace-nowrap py-2 pr-2 align-middle text-xs tabular-nums text-muted-foreground">
                      {item.isMilestone ? t("scheduleUx.milestone") : formatDuration(duration)}
                    </td>
                    <td className="py-2 pl-2 align-middle">
                      <div className="flex items-center justify-end gap-1">
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon"
                          className="h-8 w-8"
                          onClick={() => addChild(item)}
                          aria-label={`${t("scheduleUx.addChild")}: ${displayTitle(item)}`}
                          title={t("scheduleUx.addChild")}
                        >
                          <Plus className="h-4 w-4" />
                        </Button>
                        <Button
                          type="button"
                          variant="ghost"
                          size="icon"
                          className="h-8 w-8 text-muted-foreground hover:text-destructive"
                          onClick={() => requestDelete(item)}
                          aria-label={`${t("common.delete")}: ${displayTitle(item)}`}
                          title={t("common.delete")}
                        >
                          <Trash2 className="h-4 w-4" />
                        </Button>
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" onClick={addRootItem}>
            {t("scheduleUx.addItem")}
          </Button>
          <Button
            variant="outline"
            onClick={() => void save()}
            disabled={busy || items.length === 0 || !isDirty}
          >
            {t("common.save")}
          </Button>
        </div>
      </section>
    ) : null;

  return (
    <section
      id="project-master-schedule"
      className="erp-surface space-y-5 rounded-xl border border-t-[3px] border-t-info bg-card p-4 sm:p-6"
    >
      <Dialog
        open={emailPreview !== null}
        onOpenChange={(open) => {
          if (!open) {
            setEmailPreview(null);
            setPendingEmailAction(null);
          }
        }}
      >
        <DialogContent className="max-w-3xl">
          <DialogHeader>
            <DialogTitle>
              {emailPreview?.emails.length === 0 && emailPreview.emailEnabled
                ? t("operationalProjects.schedule.email.noRecipientsTitle")
                : t("operationalProjects.schedule.email.previewTitle")}
            </DialogTitle>
          </DialogHeader>
          {emailPreview && emailPreview.emails.length > 0 && (
            <p className="text-sm text-muted-foreground">
              {t("operationalProjects.schedule.email.previewGuidance")}
            </p>
          )}
          {emailPreview?.emails.length ? (
            <>
              <Label htmlFor="schedule-email-recipient">
                {t("operationalProjects.schedule.email.recipient")}
              </Label>
              <Select
                value={String(previewIndex)}
                onValueChange={(value) => setPreviewIndex(Number(value))}
              >
                <SelectTrigger id="schedule-email-recipient">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {emailPreview.emails.map((preview, index) => (
                    <SelectItem key={preview.recipientUserId} value={String(index)}>
                      {preview.toEmail}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              <p className="text-sm font-semibold">{emailPreview.emails[previewIndex]?.subject}</p>
              <iframe
                title={t("operationalProjects.schedule.email.previewTitle")}
                sandbox=""
                srcDoc={emailPreview.emails[previewIndex]?.body}
                className="h-80 w-full rounded border bg-card"
              />
            </>
          ) : emailPreview?.emailEnabled === false ? (
            <p role="status" className="text-sm">
              {t("approvalEmail.disabledNotice")}
            </p>
          ) : (
            <p className="text-sm">{t("operationalProjects.schedule.email.noRecipients")}</p>
          )}
          <div className="flex justify-end gap-2">
            <Button
              variant="outline"
              onClick={() => {
                setEmailPreview(null);
                setPendingEmailAction(null);
              }}
            >
              {t("common.cancel")}
            </Button>
            <Button
              disabled={busy}
              onClick={() => {
                const action = pendingEmailAction;
                const token = emailPreview?.previewToken;
                setEmailPreview(null);
                setPendingEmailAction(null);
                if (action && token) void action(token);
              }}
            >
              {t("operationalProjects.schedule.email.continue")}
            </Button>
          </div>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={deleteTarget !== null}
        onOpenChange={(open) => {
          if (!open) setDeleteTarget(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("scheduleUx.deleteParentTitle")}</AlertDialogTitle>
            <AlertDialogDescription>
              {deleteTarget
                ? t("scheduleUx.deleteParentBody", {
                    title: deleteTarget.title,
                    count: deleteTarget.count,
                  })
                : ""}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("common.cancel")}</AlertDialogCancel>
            <AlertDialogAction
              className={buttonVariants({ variant: "destructive" })}
              onClick={confirmDelete}
            >
              {t("common.delete")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      <AlertDialog
        open={pendingRevision !== null}
        onOpenChange={(open) => {
          if (!open) setPendingRevision(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("scheduleUx.discardNewRevisionTitle")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("scheduleUx.discardNewRevisionBody", { version: nextVersion })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("common.cancel")}</AlertDialogCancel>
            <AlertDialogAction
              className={buttonVariants({ variant: "destructive" })}
              onClick={() => {
                if (pendingRevision) selectRevision(pendingRevision);
                setPendingRevision(null);
              }}
            >
              {t("scheduleUx.discardNewRevisionAction")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      <header className="flex flex-wrap items-start justify-between gap-x-6 gap-y-3 border-b pb-4">
        <div className="min-w-0 flex-[1_1_20rem]">
          <h2 className="flex items-center gap-2 text-base font-semibold">
            {t("operationalProjects.schedule.title")}
            <InfoTip>{t("scheduleUx.masterSubtitle")}</InfoTip>
          </h2>
          {selected && (
            <div className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-sm">
              <ConstructionStatusBadge tone={SCHEDULE_STATUS_TONE[selected.status]}>
                {t(`operationalProjects.schedule.status.${selected.status}`)}
              </ConstructionStatusBadge>
              <span className="text-muted-foreground">
                v{selected.version}
                {isSuperseded
                  ? ` · ${t("scheduleUx.revisionSuperseded")}`
                  : selected.status === "Published"
                    ? ` · ${t("scheduleUx.revisionCurrent")}`
                    : ""}
              </span>
              {selected.approverName && (
                <span className="text-muted-foreground">
                  {t("operationalProjects.schedule.assignedApprover", {
                    name: selected.approverName,
                  })}
                </span>
              )}
              <InfoTip>
                <p>{stateText}</p>
                {currentPublished && selected.id !== currentPublished.id && (
                  <p>
                    {t("scheduleUx.effectiveMasterSchedule", { version: currentPublished.version })}
                  </p>
                )}
              </InfoTip>
            </div>
          )}
          {!selected && canManage && (schedule?.revisions.length ?? 0) > 0 && (
            <div className="mt-2 flex flex-wrap items-center gap-2 text-sm">
              <ConstructionStatusBadge tone="muted">
                {t("operationalProjects.schedule.status.Draft")}
              </ConstructionStatusBadge>
              <span className="text-muted-foreground">v{nextVersion}</span>
              <InfoTip>{stateText}</InfoTip>
            </div>
          )}
        </div>
        {schedule && (
          <div className="flex w-full flex-col gap-2 sm:w-auto sm:flex-row sm:flex-wrap sm:items-start">
            {schedule.revisions.length > 0 && (
              <div className="w-full space-y-1 sm:w-56">
                <Select
                  value={revisionId?.toString() ?? "new"}
                  onValueChange={(value) => {
                    if (value === "new") {
                      if (revisionId == null) return;
                      void startRevision();
                      return;
                    }
                    const revision = schedule.revisions.find((entry) => entry.id === Number(value));
                    if (!revision) return;
                    if (isDirty) {
                      setPendingRevision(revision);
                      return;
                    }
                    selectRevision(revision);
                  }}
                  disabled={revisionSelectDisabled}
                >
                  <SelectTrigger
                    aria-label={t("operationalProjects.schedule.revision")}
                    className="w-full"
                  >
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {revisionId == null && (
                      <SelectItem value="new">
                        {`v${nextVersion} · ${t("operationalProjects.schedule.status.Draft")}`}
                      </SelectItem>
                    )}
                    {schedule.revisions.map((revision) => (
                      <SelectItem key={revision.id} value={revision.id.toString()}>
                        {`v${revision.version} · ${t(`operationalProjects.schedule.status.${revision.status}`)}${
                          revision.status === "Published" &&
                          revision.id !== schedule.publishedRevisionId
                            ? ` · ${t("scheduleUx.revisionSuperseded")}`
                            : ""
                        }`}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                {revisionSelectDisabled && selected && isDirty && (
                  <p className="text-xs text-muted-foreground">
                    {t("scheduleUx.saveBeforeSwitch")}
                  </p>
                )}
              </div>
            )}
            {isSuperseded && currentPublished && (
              <Button
                variant="outline"
                className="w-full sm:w-auto"
                onClick={() => selectRevision(currentPublished)}
              >
                {t("scheduleUx.currentRevision")}
              </Button>
            )}
            {schedule.publishedRevisionId != null && has(ADMIN_PERMS.constructionTasks) && (
              <Button asChild variant="outline" className="w-full sm:w-auto">
                <Link to={`/admin/construction/cm/schedule?projectId=${projectId}`}>
                  {t("projectScheduleProgress.openConstruction")}
                </Link>
              </Button>
            )}
            {canManage &&
              schedule.publishedRevisionId != null &&
              !hasEditableRevision &&
              revisionId != null && (
                <Button
                  variant="outline"
                  className="w-full sm:w-auto"
                  onClick={() => void startRevision()}
                  disabled={busy}
                >
                  {t("operationalProjects.schedule.newRevision")}
                </Button>
              )}
          </div>
        )}
      </header>

      <div className="space-y-4">
        {error && schedule && (
          <div
            ref={errorRef}
            role="alert"
            className="rounded-md border border-destructive/40 bg-destructive/5 p-3 text-sm"
          >
            {error}
          </div>
        )}
        {!schedule ? (
          error ? (
            <PageError message={error} onRetry={() => void reload()} />
          ) : (
            <PageLoading />
          )
        ) : (
          <>
            {selected?.status === "Rejected" && selected.reviewComment && (
              <div className="rounded-lg bg-destructive/5 p-3" role="note">
                <p className="text-sm font-medium text-destructive">
                  {t("operationalProjects.schedule.reviewComment")}
                </p>
                <p className="mt-1 whitespace-pre-line text-sm">{selected.reviewComment}</p>
              </div>
            )}

            {selected?.frameWarnings?.length ? (
              <div
                role="alert"
                className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
              >
                <p className="flex items-center gap-2 font-medium">
                  <AlertTriangle className="h-4 w-4 shrink-0" aria-hidden />
                  {t("operationalProjects.schedule.frameWarning.title", {
                    start: formatScheduleDate(schedule.contractStart),
                    end: formatScheduleDate(schedule.contractEnd),
                  })}
                </p>
                <ul className="mt-1 list-disc space-y-0.5 pl-10">
                  {selected.frameWarnings?.map((warning) => (
                    <li key={warning.wbsCode}>
                      {[
                        `${warning.wbsCode} ${warning.title}`,
                        warning.daysEarly > 0
                          ? t("operationalProjects.schedule.frameWarning.early", {
                              days: warning.daysEarly,
                            })
                          : null,
                        warning.daysLate > 0
                          ? t("operationalProjects.schedule.frameWarning.late", {
                              days: warning.daysLate,
                            })
                          : null,
                      ]
                        .filter(Boolean)
                        .join(" · ")}
                    </li>
                  ))}
                </ul>
              </div>
            ) : null}

            {editableDraft && (schedule.revisions.length > 0 || revisionId != null) && (
              <div className="rounded-lg bg-muted/50 p-3 sm:p-4">
                <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_auto] lg:items-end">
                  <div className="space-y-1.5">
                    <div className="flex items-center gap-2">
                      <Label htmlFor="schedule-approver">
                        {t("operationalProjects.schedule.approver")}
                      </Label>
                      <InfoTip>{t("scheduleUx.approverHint")}</InfoTip>
                    </div>
                    {approverOptions.length === 0 ? (
                      <p className="text-sm text-destructive">
                        {t("operationalProjects.schedule.noApprovers")}
                      </p>
                    ) : (
                      <SearchableSelect
                        id="schedule-approver"
                        className="w-full max-w-md"
                        value={approverId}
                        onChange={setApproverId}
                        options={approverSelectOptions}
                        placeholder={t("operationalProjects.schedule.chooseApprover")}
                        searchPlaceholder={t("common.search")}
                        emptyText={t("operationalProjects.schedule.noApprovers")}
                        ariaLabel={t("operationalProjects.schedule.approver")}
                        data-testid="schedule-approver"
                      />
                    )}
                    {noEmailNote}
                  </div>
                  <div className="flex flex-wrap gap-2">
                    <Button
                      className="w-full sm:w-auto"
                      onClick={() => void submit()}
                      disabled={busy || !approverId}
                    >
                      {t("operationalProjects.schedule.submit")}
                    </Button>
                    {!showEditor && (
                      <Button
                        className="w-full sm:w-auto"
                        variant="outline"
                        onClick={() => setEditorOpen(true)}
                      >
                        {t("scheduleUx.editSchedule")}
                      </Button>
                    )}
                  </div>
                </div>
              </div>
            )}

            {selected && (
              <DelegatedDecisionHistory
                source="ProjectSchedule"
                recordId={selected.id}
                version={selected.status}
              />
            )}
            {selected?.status === "PendingApproval" && isApprover && (
              <div className="rounded-lg bg-info-soft/60 p-3 sm:p-4">
                <p className="text-sm font-medium">
                  {t("scheduleUx.reviewAssigned", { version: selected.version })}
                </p>
                <OnBehalfBadge name={decideOnBehalfOf} />
                <div className="mt-3 max-w-lg space-y-1.5">
                  <div className="flex items-center gap-2">
                    <Label htmlFor="schedule-review-comment">
                      {t("operationalProjects.schedule.reviewComment")}
                    </Label>
                    <InfoTip>{t("scheduleUx.reviewCommentHint")}</InfoTip>
                  </div>
                  <Textarea
                    id="schedule-review-comment"
                    value={reviewComment}
                    onChange={(event) => setReviewComment(event.target.value)}
                    maxLength={2000}
                    rows={3}
                  />
                </div>
                <div className="mt-3 flex flex-wrap gap-2">
                  <Button
                    className="w-full sm:w-auto"
                    onClick={() => void review("Approve")}
                    disabled={busy}
                  >
                    {t("operationalProjects.schedule.approve")}
                  </Button>
                  <Button
                    className="w-full sm:w-auto"
                    variant="outline"
                    onClick={() => void review("Reject")}
                    disabled={busy || !reviewComment.trim()}
                  >
                    {t("operationalProjects.schedule.reject")}
                  </Button>
                </div>
              </div>
            )}

            {selected?.status === "PendingApproval" && !isApprover && (
              <div className="space-y-2">
                {canManage && (
                  <details className="text-sm">
                    <summary className="w-fit cursor-pointer text-muted-foreground underline-offset-4 hover:underline">
                      {t("operationalProjects.schedule.reassignApprover")}
                    </summary>
                    <div className="mt-2 flex flex-col gap-2 sm:flex-row sm:items-end">
                      <div className="w-full space-y-1.5 sm:max-w-md">
                        <Label htmlFor="schedule-reassign-approver">
                          {t("operationalProjects.schedule.approver")}
                        </Label>
                        {approverOptions.length === 0 ? (
                          <p className="text-sm text-destructive">
                            {t("operationalProjects.schedule.noApprovers")}
                          </p>
                        ) : (
                          <SearchableSelect
                            id="schedule-reassign-approver"
                            value={approverId}
                            onChange={setApproverId}
                            options={approverSelectOptions}
                            placeholder={t("operationalProjects.schedule.chooseApprover")}
                            searchPlaceholder={t("common.search")}
                            emptyText={t("operationalProjects.schedule.noApprovers")}
                            ariaLabel={t("operationalProjects.schedule.approver")}
                          />
                        )}
                        {noEmailNote}
                      </div>
                      <Button
                        variant="outline"
                        className="w-full sm:w-auto"
                        onClick={() => void reassign()}
                        disabled={
                          busy || !approverId || Number(approverId) === selected.approverUserId
                        }
                      >
                        {t("operationalProjects.schedule.reassign")}
                      </Button>
                    </div>
                  </details>
                )}
              </div>
            )}

            {schedule.revisions.length === 0 ? (
              canManage ? (
                <div className="space-y-4">
                  <div className="space-y-3">
                    <p className="text-sm font-medium">{t("scheduleUx.masterNew")}</p>
                    {!showEditor && (
                      <Button variant="outline" onClick={() => setEditorOpen(true)}>
                        {t("scheduleUx.editSchedule")}
                      </Button>
                    )}
                  </div>
                  {renderEditor()}
                </div>
              ) : (
                <p className="text-sm text-muted-foreground">{t("scheduleUx.masterNone")}</p>
              )
            ) : (
              <>
                {viewItems.length > 0 && (
                  <>
                    <div className="space-y-2">
                      <dl className="grid grid-cols-2 gap-x-6 gap-y-3 sm:grid-cols-3 lg:grid-cols-5">
                        <div>
                          <dt className="text-xs text-muted-foreground">
                            {t("operationalProjects.schedule.start")}
                          </dt>
                          <dd className="mt-0.5 text-sm font-medium tabular-nums">
                            {formatScheduleDate(scheduleBounds.start)}
                          </dd>
                        </div>
                        <div>
                          <dt className="text-xs text-muted-foreground">
                            {t("operationalProjects.schedule.end")}
                          </dt>
                          <dd className="mt-0.5 text-sm font-medium tabular-nums">
                            {formatScheduleDate(scheduleBounds.end)}
                          </dd>
                        </div>
                        <div>
                          <dt className="text-xs text-muted-foreground">
                            {t("scheduleUx.duration")}
                          </dt>
                          <dd className="mt-0.5 text-sm font-medium tabular-nums">
                            {formatDuration(totalDuration)}
                          </dd>
                        </div>
                        <div>
                          <dt className="text-xs text-muted-foreground">{t("scheduleUx.items")}</dt>
                          <dd className="mt-0.5 text-sm font-medium tabular-nums">
                            {groupNumber(viewItems.length)}
                          </dd>
                        </div>
                        <div>
                          <dt className="text-xs text-muted-foreground">
                            {t("scheduleUx.milestone")}
                          </dt>
                          <dd className="mt-0.5 text-sm font-medium tabular-nums">
                            {groupNumber(milestoneCount)}
                          </dd>
                        </div>
                      </dl>
                      {projectStart && projectEnd && (
                        <p className="text-xs text-muted-foreground">
                          {t("scheduleUx.projectFrame")}: {formatScheduleDate(projectStart)} –{" "}
                          {formatScheduleDate(projectEnd)}
                        </p>
                      )}
                      {progress && (
                        <ScheduleProgressSummary progress={progress} onShowLate={showLateItems} />
                      )}
                      {progressError && (
                        <p role="alert" className="text-xs text-muted-foreground">
                          {progressError}
                        </p>
                      )}
                    </div>

                    {outsideFrameCount > 0 && (
                      <div
                        className="flex items-start gap-2 rounded-md bg-warning-soft px-3 py-2 text-sm"
                        role="note"
                      >
                        <AlertTriangle
                          className="mt-0.5 h-4 w-4 shrink-0 text-foreground/70"
                          aria-hidden
                        />
                        <p>{t("scheduleUx.outsideFrame", { count: outsideFrameCount })}</p>
                      </div>
                    )}

                    <div
                      ref={rowsRef}
                      data-testid="master-schedule-rows"
                      role="region"
                      aria-label={t("scheduleUx.items")}
                      tabIndex={-1}
                      className={cn(
                        "@container scroll-mt-24 space-y-2",
                        fullscreen &&
                          "flex h-dvh w-full flex-col overflow-auto overscroll-contain bg-card px-4 pb-4 sm:px-6",
                        fullscreen === "window" && "fixed inset-0 z-50",
                      )}
                    >
                      <div
                        className={cn(
                          "flex flex-wrap items-center justify-between gap-2",
                          fullscreen && "sticky top-0 z-10 border-b bg-card py-2",
                        )}
                      >
                        <span className="me-auto text-sm font-semibold max-sm:basis-full">
                          {fullscreen
                            ? t("operationalProjects.schedule.title")
                            : t("scheduleUx.items")}
                          {fullscreen && selected && ` · v${selected.version}`}
                        </span>
                        {showTree && branchIds.length > 0 && (
                          <Button
                            type="button"
                            variant="ghost"
                            size="sm"
                            className="max-sm:min-h-11 px-2"
                            onClick={toggleAllBranches}
                          >
                            {hasCollapsedBranch ? (
                              <ChevronsUpDown aria-hidden />
                            ) : (
                              <ChevronsDownUp aria-hidden />
                            )}
                            {t(
                              hasCollapsedBranch
                                ? "scheduleUx.expandItem"
                                : "scheduleUx.collapseItem",
                              { name: t("common.all").toLocaleLowerCase() },
                            )}
                          </Button>
                        )}
                        <Button
                          ref={expandRef}
                          type="button"
                          variant="outline"
                          size="sm"
                          className="max-sm:min-h-11"
                          aria-expanded={!!fullscreen}
                          onClick={() => void toggleFullscreen()}
                        >
                          {fullscreen ? <Minimize2 aria-hidden /> : <Maximize2 aria-hidden />}
                          {t(
                            fullscreen
                              ? "emailTemplate.editor.minimize"
                              : "emailTemplate.editor.fullscreen",
                          )}
                        </Button>
                      </div>
                      <div className="flex flex-wrap items-end gap-2 rounded-lg border bg-muted/20 p-2.5">
                        <label className="min-w-0 flex-1 space-y-1 text-xs font-medium sm:flex-none">
                          {t("surveys.filter.dateFrom")}
                          <Input
                            type="date"
                            className="min-h-11 min-w-0 px-1 text-sm sm:min-h-9 sm:w-40"
                            value={fromDate}
                            onChange={(event) => setFromDate(event.target.value)}
                          />
                        </label>
                        <label className="min-w-0 flex-1 space-y-1 text-xs font-medium sm:flex-none">
                          {t("surveys.filter.dateTo")}
                          <Input
                            type="date"
                            className="min-h-11 min-w-0 px-1 text-sm sm:min-h-9 sm:w-40"
                            value={toDate}
                            aria-invalid={invalidRange}
                            onChange={(event) => setToDate(event.target.value)}
                          />
                        </label>
                        <div className="flex w-full flex-wrap items-center justify-between gap-2 @min-[680px]:w-auto @min-[680px]:flex-1">
                          {invalidRange ? (
                            <span role="alert" className="text-sm text-destructive">
                              {t("form.invalidDateRange")}
                            </span>
                          ) : (
                            timeline && (
                              <span
                                role="status"
                                className="py-2 text-xs tabular-nums text-muted-foreground"
                              >
                                {timeline.period} ·{" "}
                                <strong className="text-foreground">
                                  {formatDuration(timeline.total)}
                                </strong>
                              </span>
                            )
                          )}
                          {(fromDate || toDate) && (
                            <Button
                              type="button"
                              size="sm"
                              variant="ghost"
                              onClick={() => {
                                setFromDate("");
                                setToDate("");
                                setRowFilter("all");
                              }}
                            >
                              {t("common.reset")}
                            </Button>
                          )}
                        </div>
                      </div>
                      {rangeProgress && (
                        <ScheduleProgressToolbar
                          progress={rangeProgress}
                          filter={rowFilter}
                          onFilter={setRowFilter}
                          view={view}
                          onView={setView}
                        />
                      )}
                      {visibleRows.length === 0 ? (
                        <p
                          role="status"
                          className="border-y px-3 py-5 text-sm text-muted-foreground"
                        >
                          {t("common.noResults")}
                        </p>
                      ) : listMode ? (
                        <ScheduleProgressList
                          rows={visibleRows.map((row) => ({
                            nodeId: row.item.nodeId,
                            wbsCode: row.item.wbsCode,
                            title: displayTitle(row.item),
                            period: row.item.isMilestone
                              ? formatScheduleDate(row.item.plannedStart)
                              : `${formatScheduleDate(row.item.plannedStart)} – ${formatScheduleDate(row.item.plannedEnd)} · ${formatDuration(durationDays(row.item.plannedStart, row.item.plannedEnd))}`,
                            depth: row.depth,
                            hasChildren: row.hasChildren,
                            collapsed: collapsed.has(row.item.nodeId),
                            isMilestone: row.item.isMilestone,
                          }))}
                          progressRows={progressRows}
                          linkedWork={linkedWork}
                          workPanel={workPanel}
                          onToggle={toggleCollapsed}
                        />
                      ) : (
                        <div
                          className={cn(
                            "-mx-4 overflow-auto border-y [contain:layout] sm:mx-0",
                            fullscreen ? "min-h-48 flex-1" : "max-h-[75vh]",
                          )}
                        >
                          <table className="w-full min-w-[520px] table-fixed text-sm">
                            <caption className="sr-only">
                              {t("operationalProjects.schedule.title")} — {t("scheduleUx.items")}:{" "}
                              {groupNumber(viewItems.length)}
                            </caption>
                            <colgroup>
                              <col
                                className={cn(
                                  "hidden @min-[1000px]:table-column",
                                  showActual ? "w-[8%]" : "w-[9%]",
                                )}
                              />
                              <col
                                className={
                                  showActual
                                    ? "w-[41%] @min-[1000px]:w-[24%]"
                                    : "w-[45%] @min-[1000px]:w-[26%]"
                                }
                              />
                              <col
                                className={cn(
                                  "hidden @min-[1000px]:table-column",
                                  showActual ? "w-[7%]" : "w-[8%]",
                                )}
                              />
                              <col
                                className={cn(
                                  "hidden @min-[1000px]:table-column",
                                  showActual ? "w-[9%]" : "w-[10%]",
                                )}
                              />
                              <col
                                className={cn(
                                  "hidden @min-[1000px]:table-column",
                                  showActual ? "w-[9%]" : "w-[10%]",
                                )}
                              />
                              {showActual && <col className="w-[22%] @min-[1000px]:w-[11%]" />}
                              <col
                                className={
                                  showActual
                                    ? "w-[37%] @min-[1000px]:w-[32%]"
                                    : "w-[55%] @min-[1000px]:w-[37%]"
                                }
                              />
                            </colgroup>
                            <thead className="sticky top-0 z-[3] bg-card">
                              <tr className="border-b text-left text-xs text-muted-foreground">
                                <th
                                  scope="col"
                                  className="hidden py-2 pl-3 pr-3 font-medium @min-[1000px]:table-cell"
                                >
                                  {t("scheduleUx.wbs")}
                                </th>
                                <th
                                  scope="col"
                                  className="sticky left-0 z-[4] border-r bg-card py-2 pl-8 pr-3 font-medium"
                                >
                                  {t("scheduleUx.workItem")}
                                </th>
                                <th
                                  scope="col"
                                  className="hidden py-2 pr-3 font-medium @min-[1000px]:table-cell"
                                >
                                  {t("scheduleUx.duration")}
                                </th>
                                <th
                                  scope="col"
                                  className="hidden py-2 pr-3 font-medium @min-[1000px]:table-cell"
                                >
                                  {t("operationalProjects.schedule.start")}
                                </th>
                                <th
                                  scope="col"
                                  className="hidden py-2 pr-3 font-medium @min-[1000px]:table-cell"
                                >
                                  {t("operationalProjects.schedule.end")}
                                </th>
                                {showActual && (
                                  <th scope="col" className="px-1.5 py-2 font-medium">
                                    {t("projectScheduleProgress.actualVsPlan")}
                                  </th>
                                )}
                                <th scope="col" className="py-2 pl-3 font-medium">
                                  {t("scheduleUx.timeline")}
                                </th>
                              </tr>
                              {timeline && (
                                <tr className="border-b" aria-hidden>
                                  <th colSpan={showActual ? 2 : 1} className="p-0" />
                                  <th colSpan={4} className="hidden p-0 @min-[1000px]:table-cell" />
                                  <th scope="col" className="p-0">
                                    <div className="relative h-9">
                                      {timeline.days.length ? (
                                        <div
                                          className="flex h-full items-stretch"
                                          data-testid="schedule-days"
                                        >
                                          {timeline.days.map((date, index) => (
                                            <div
                                              key={index}
                                              title={date}
                                              className="relative min-w-0 flex-1 border-l"
                                            >
                                              {index % Math.ceil(timeline.total / 4) === 0 &&
                                                (timeline.total - index) * 4 >= timeline.total && (
                                                  <span className="pointer-events-none absolute left-1 top-2 z-[1] whitespace-nowrap bg-card text-xs tabular-nums">
                                                    {date}
                                                  </span>
                                                )}
                                            </div>
                                          ))}
                                        </div>
                                      ) : (
                                        <>
                                          {timeline.years.map((year) => (
                                            <div
                                              key={year.key}
                                              className="absolute top-0 h-4 border-l border-border/60"
                                              style={{
                                                left: `${year.left}%`,
                                                width: `${year.width}%`,
                                              }}
                                            >
                                              <span className="block truncate px-1 text-xs leading-4 text-muted-foreground">
                                                {year.label}
                                              </span>
                                            </div>
                                          ))}
                                          {timeline.months.map((month, index) => {
                                            // Partial edge columns are too narrow for a
                                            // label; the year band still covers them.
                                            const labelled =
                                              (!month.partial || timeline.months.length === 1) &&
                                              index % timeline.labelEvery === 0;
                                            const span = Math.min(
                                              timeline.labelEvery,
                                              timeline.months.length - index,
                                            );
                                            return (
                                              <div
                                                key={month.key}
                                                className="absolute bottom-0 top-4 border-l border-border/60"
                                                style={{
                                                  left: `${month.left}%`,
                                                  width: `${month.width}%`,
                                                }}
                                              >
                                                {labelled && (
                                                  <span
                                                    className="absolute inset-y-0 left-0 block truncate px-1 text-xs leading-5 text-muted-foreground"
                                                    style={{ width: `${span * 100}%` }}
                                                  >
                                                    {month.label}
                                                  </span>
                                                )}
                                              </div>
                                            );
                                          })}
                                        </>
                                      )}
                                      {timeline.todayLeft != null && (
                                        <span
                                          className="absolute inset-y-0 w-px bg-info"
                                          style={{ left: `${timeline.todayLeft}%` }}
                                        />
                                      )}
                                    </div>
                                  </th>
                                </tr>
                              )}
                            </thead>
                            <tbody>
                              {visibleRows.map((row) => {
                                const item = row.item;
                                const duration = durationDays(item.plannedStart, item.plannedEnd);
                                const bar = barStyle(item);
                                const milestone = milestoneStyle(item);
                                const progressRow = progressRows.get(item.nodeId);
                                const panel = progressRow && workPanel(progressRow);
                                return (
                                  <Fragment key={item.nodeId}>
                                    <tr
                                      className={cn(
                                        "group border-b transition-colors last:border-0 hover:bg-muted/30",
                                        row.depth === 0 && "bg-muted",
                                      )}
                                    >
                                      <td className="hidden @min-[1000px]:table-cell py-2 pl-3 pr-3 align-middle text-xs font-medium tabular-nums text-muted-foreground">
                                        {item.wbsCode}
                                      </td>
                                      <td
                                        className={cn(
                                          "sticky left-0 z-[1] border-r py-2 pr-3 align-middle group-hover:bg-muted",
                                          row.depth === 0 ? "bg-muted" : "bg-card",
                                        )}
                                      >
                                        <div
                                          className="flex min-w-0 items-start gap-1"
                                          style={{ paddingLeft: `${row.depth * 16}px` }}
                                        >
                                          {/* One 28px slot on every row keeps the
                                        chevron, the milestone mark and plain
                                        titles on the same left edge. */}
                                          <span className="-mt-1 flex h-7 w-7 shrink-0 items-center justify-center [@media(pointer:coarse)]:h-11 [@media(pointer:coarse)]:w-11">
                                            {row.hasChildren ? (
                                              <button
                                                type="button"
                                                onClick={() => toggleCollapsed(item.nodeId)}
                                                aria-expanded={!collapsed.has(item.nodeId)}
                                                aria-label={t(
                                                  collapsed.has(item.nodeId)
                                                    ? "scheduleUx.expandItem"
                                                    : "scheduleUx.collapseItem",
                                                  { name: displayTitle(item) },
                                                )}
                                                className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded text-muted-foreground [@media(pointer:coarse)]:h-11 [@media(pointer:coarse)]:w-11 hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                                              >
                                                {collapsed.has(item.nodeId) ? (
                                                  <ChevronRight className="h-4 w-4" />
                                                ) : (
                                                  <ChevronDown className="h-4 w-4" />
                                                )}
                                              </button>
                                            ) : item.isMilestone ? (
                                              <Diamond
                                                className="h-3 w-3 shrink-0 text-muted-foreground"
                                                aria-hidden
                                              />
                                            ) : null}
                                          </span>
                                          <span
                                            className={cn(
                                              "min-w-0 break-words",
                                              row.depth === 0 && "font-medium",
                                            )}
                                          >
                                            <span className="me-1 text-xs tabular-nums text-muted-foreground @min-[1000px]:hidden">
                                              {item.wbsCode}
                                            </span>
                                            {displayTitle(item)}
                                          </span>
                                        </div>
                                        <div className="mt-1 pl-2 text-xs tabular-nums text-muted-foreground @min-[1000px]:hidden">
                                          {formatScheduleDate(item.plannedStart)}
                                          {!item.isMilestone &&
                                            ` – ${formatScheduleDate(item.plannedEnd)}`}
                                          <span className="block">
                                            {item.isMilestone
                                              ? t("scheduleUx.milestone")
                                              : formatDuration(duration)}
                                          </span>
                                        </div>
                                      </td>
                                      <td className="hidden @min-[1000px]:table-cell whitespace-nowrap py-2 pr-3 align-middle text-xs tabular-nums text-muted-foreground">
                                        {item.isMilestone
                                          ? t("scheduleUx.milestone")
                                          : formatDuration(duration)}
                                      </td>
                                      <td className="hidden @min-[1000px]:table-cell whitespace-nowrap py-2 pr-3 align-middle text-xs tabular-nums">
                                        {formatScheduleDate(item.plannedStart)}
                                      </td>
                                      <td className="hidden @min-[1000px]:table-cell whitespace-nowrap py-2 pr-3 align-middle text-xs tabular-nums">
                                        {formatScheduleDate(item.plannedEnd)}
                                      </td>
                                      {showActual && (
                                        <td className="px-1.5 py-2 align-middle text-xs">
                                          <ScheduleActualCell row={progressRow}>
                                            {progressRow && linkedWork(progressRow)}
                                          </ScheduleActualCell>
                                        </td>
                                      )}
                                      <td className="py-2 align-middle">
                                        {timeline ? (
                                          <div
                                            className="relative h-8 overflow-hidden"
                                            style={
                                              timeline.days.length
                                                ? {
                                                    backgroundImage:
                                                      "linear-gradient(to right, hsl(var(--border)) 1px, transparent 1px)",
                                                    backgroundSize: `${100 / timeline.total}% 100%`,
                                                  }
                                                : undefined
                                            }
                                          >
                                            {timeline.frameLeft != null &&
                                              timeline.frameWidth != null && (
                                                <span
                                                  className="absolute inset-y-2 rounded-sm bg-muted/60"
                                                  style={{
                                                    left: `${timeline.frameLeft}%`,
                                                    width: `${timeline.frameWidth}%`,
                                                  }}
                                                  aria-hidden
                                                />
                                              )}
                                            {item.isMilestone && milestone ? (
                                              <span
                                                className="absolute top-1/2 h-2.5 w-2.5 -translate-x-1/2 -translate-y-1/2 rotate-45 rounded-[1px] bg-warning ring-2 ring-background"
                                                style={milestone}
                                                aria-hidden
                                              />
                                            ) : bar ? (
                                              <span
                                                className={cn(
                                                  "absolute top-1/2 h-2 -translate-y-1/2 overflow-hidden rounded-sm",
                                                  row.hasChildren
                                                    ? "bg-info/70"
                                                    : progressRow?.status === "Delayed"
                                                      ? "bg-danger/25"
                                                      : progressRow?.status === "OnTrack"
                                                        ? "bg-success/25"
                                                        : "bg-info/25",
                                                )}
                                                style={{ ...bar, minWidth: "3px" }}
                                                aria-hidden
                                              >
                                                {progressRow?.actualPercent != null && (
                                                  <span
                                                    className={cn(
                                                      "absolute inset-y-0 left-0",
                                                      progressRow.status === "Delayed"
                                                        ? "bg-danger"
                                                        : progressRow.status === "Early"
                                                          ? "bg-info"
                                                          : "bg-success",
                                                    )}
                                                    style={{
                                                      width: `${Math.min(Math.max(progressRow.actualPercent, 0), 100)}%`,
                                                    }}
                                                  />
                                                )}
                                              </span>
                                            ) : null}
                                            {timeline.todayLeft != null && (
                                              <span
                                                className="absolute inset-y-0 w-px bg-info"
                                                style={{ left: `${timeline.todayLeft}%` }}
                                                aria-hidden
                                              />
                                            )}
                                          </div>
                                        ) : (
                                          <span className="text-xs text-muted-foreground">—</span>
                                        )}
                                      </td>
                                    </tr>
                                    {panel && (
                                      <tr className="border-b">
                                        <td colSpan={7} className="p-2">
                                          {panel}
                                        </td>
                                      </tr>
                                    )}
                                  </Fragment>
                                );
                              })}
                            </tbody>
                          </table>
                        </div>
                      )}
                      {!listMode && (
                        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-xs text-muted-foreground">
                          <span className="inline-flex items-center gap-1.5">
                            <span className="h-2 w-4 rounded-sm bg-info/25" aria-hidden />
                            {t("scheduleUx.duration")}
                          </span>
                          <span className="inline-flex items-center gap-1.5">
                            <span className="h-2 w-2 rotate-45 bg-warning" aria-hidden />
                            {t("scheduleUx.milestone")}
                          </span>
                          {showActual &&
                            (["OnTrack", "Early", "Delayed"] as const).map((status) => (
                              <span key={status} className="inline-flex items-center gap-1.5">
                                <span
                                  className={cn(
                                    "h-2 w-4 rounded-sm",
                                    status === "Delayed"
                                      ? "bg-danger"
                                      : status === "Early"
                                        ? "bg-info"
                                        : "bg-success",
                                  )}
                                  aria-hidden
                                />
                                {t(`projectScheduleProgress.row.${status}`)}
                              </span>
                            ))}
                          {timeline?.todayLeft != null && (
                            <span className="inline-flex items-center gap-1.5">
                              <span className="h-3 w-px bg-info" aria-hidden />
                              {t("scheduleUx.today")}
                            </span>
                          )}
                          <span>{t("scheduleUx.timelineHint")}</span>
                        </div>
                      )}
                    </div>
                  </>
                )}

                {renderEditor()}

                {diffBaseline && (
                  <details className="border-t pt-3" open={selected?.status !== "Published"}>
                    <summary className="cursor-pointer py-2 text-sm font-medium">
                      {t("operationalProjects.schedule.diffTitle")} ({groupNumber(diffRows.length)})
                    </summary>
                    <div className="space-y-2 pt-2">
                      <p className="text-xs text-muted-foreground">
                        v{diffBaseline.version} → v{selected?.version ?? nextVersion}
                      </p>
                      {diffRows.length === 0 ? (
                        <p className="text-sm text-muted-foreground">
                          {t("operationalProjects.schedule.diffNone")}
                        </p>
                      ) : (
                        <ul className="space-y-2">
                          {diffRows.map((row) => (
                            <li
                              key={row.key}
                              className="flex flex-wrap items-baseline gap-x-3 gap-y-1 border-b pb-2 text-sm last:border-0 last:pb-0"
                            >
                              <ConstructionStatusBadge
                                tone={
                                  row.status === "Added"
                                    ? "success"
                                    : row.status === "Removed"
                                      ? "danger"
                                      : "warning"
                                }
                              >
                                {t(`operationalProjects.schedule.diff.${row.status}`)}
                              </ConstructionStatusBadge>
                              <span className="font-medium">{row.wbsCode}</span>
                              <span>{row.title}</span>
                              {row.detail && (
                                <span className="w-full text-muted-foreground sm:w-auto">
                                  {row.detail}
                                </span>
                              )}
                            </li>
                          ))}
                        </ul>
                      )}
                    </div>
                  </details>
                )}

                {!showEditor && selected?.changeReason && (
                  <details
                    className="border-t pt-3"
                    open={selected.status === "PendingApproval" ? true : undefined}
                  >
                    <summary className="cursor-pointer py-2 text-sm font-medium">
                      {t("scheduleUx.masterHistory")}
                    </summary>
                    <div className="space-y-2 pt-2">
                      <p className="text-sm font-medium">
                        {t("operationalProjects.schedule.changeReason")}
                      </p>
                      <p className="whitespace-pre-line text-sm text-muted-foreground">
                        {selected.changeReason}
                      </p>
                    </div>
                  </details>
                )}
              </>
            )}
          </>
        )}
      </div>
    </section>
  );
};
