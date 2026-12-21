import { useRef, useState, useSyncExternalStore } from "react";
import {
  DndContext,
  PointerSensor,
  useDraggable,
  useSensor,
  useSensors,
  type DragEndEvent,
  type DragMoveEvent,
} from "@dnd-kit/core";
import { ChevronDown, ChevronRight, Diamond, Plus } from "lucide-react";
import { ScheduleFrameBadge } from "@/components/admin/schedule/ScheduleFrameBadge";
import { TimelineHeader, TodayLine } from "@/components/admin/schedule/ScheduleTimelineParts";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { DATE_2DIGIT, formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { buildTreeRows, visibleTreeRows } from "@/lib/projectScheduleTree";
import { matchesAllTerms } from "@/lib/searchMatch";
import {
  barPosition,
  buildTimeline,
  dayGridStyle,
  dayNumber,
  daysFromPixels,
  durationDays,
  isoFromDayNumber,
  resizeEnd,
  rowsWithAncestors,
  shiftByDays,
  type DateRange,
  type Timeline,
} from "@/lib/scheduleTimeline";
import { cn } from "@/lib/utils";
import type { ScheduleFrameResponse } from "@/services/admin/types/operationalProjects";

const DAY_ZOOM_PIXELS = 28;
/** Below this a one-day drag is too fine to aim at. */
const MIN_FIT_DAY_PIXELS = 4;
/** Past this many rows the chart is unreadable; the user narrows the filter instead. */
const MAX_ROWS = 500;
const DRAG_THRESHOLD_PIXELS = 4;
/** Dragging needs a mouse-like pointer and room; phones view and tap. */
const DRAG_MEDIA = "(pointer: fine) and (min-width: 768px)";
const SILENT = () => undefined;
/** Same row layout as the master schedule table: WBS, work item, duration, start, finish, timeline. */
const COLUMNS =
  "grid grid-cols-[var(--gantt-name)_1fr] @min-[1000px]:grid-cols-[6rem_var(--gantt-name)_5rem_5.5rem_5.5rem_1fr]";
const WIDE_CELL = "hidden px-2 py-2 text-xs tabular-nums text-muted-foreground @min-[1000px]:block";

export interface GanttRow {
  nodeId: string;
  /** "" for a root row. */
  parentNodeId: string;
  wbsCode: string;
  kind: "group" | "task" | "milestone";
  /** A master-schedule milestone shown as a group row. */
  isMilestone?: boolean;
  /** The title; the WBS code has its own column. */
  label: string;
  /** Owner, predecessors and the like, under the label. */
  meta?: string;
  start: string | null;
  end: string | null;
  /** The master-schedule window the row must stay in. */
  frame: DateRange | null;
  scheduleFrame?: ScheduleFrameResponse | null;
  progressPercent?: number;
  overdue?: boolean;
  canDrag: boolean;
  onAdd?: () => void;
}

interface ScheduleGanttProps {
  rows: GanttRow[];
  emptyText: string;
  onOpen: (row: GanttRow) => void;
  /** Resolves false when nothing was saved; the bar then goes back. */
  onMove?: (row: GanttRow, next: DateRange) => Promise<boolean>;
}

type DragMode = "move" | "resize";

function useCanPointerDrag() {
  return useSyncExternalStore(
    (notify) => {
      const media = window.matchMedia(DRAG_MEDIA);
      media.addEventListener("change", notify);
      return () => media.removeEventListener("change", notify);
    },
    () => window.matchMedia(DRAG_MEDIA).matches,
  );
}

function dragResult(mode: DragMode, range: DateRange, days: number): DateRange {
  return mode === "move" ? shiftByDays(range, days) : resizeEnd(range, days);
}

function Bar({
  row,
  range,
  timeline,
  draggable,
  label,
  resizeLabel,
  onOpen,
}: {
  row: GanttRow;
  range: DateRange;
  timeline: Timeline;
  draggable: boolean;
  label: string;
  resizeLabel: string;
  onOpen: () => void;
}) {
  const move = useDraggable({ id: `move:${row.nodeId}`, disabled: !draggable });
  const resize = useDraggable({ id: `resize:${row.nodeId}`, disabled: !draggable });
  const start = dayNumber(range.start)!;
  const end = dayNumber(range.end)!;
  const position = barPosition(timeline, start, end);
  const milestone = row.kind === "milestone";
  const frameEnd = dayNumber(row.frame?.end);
  const overrunShare =
    frameEnd != null && end > frameEnd ? Math.min(1, (end - frameEnd) / (end - start + 1)) : 0;
  const explained = row.scheduleFrame?.overrunState === "OverrunExplained";
  return (
    <div
      className="group absolute inset-y-0"
      style={{
        // A bar dragged past the axis keeps a sliver at the edge instead of vanishing.
        left: `max(min(0px, calc(6px - ${position.width}%)), min(${position.left}%, calc(100% - 6px)))`,
        width: `${position.width}%`,
        minWidth: "6px",
      }}
    >
      <button
        type="button"
        ref={move.setNodeRef}
        {...move.listeners}
        onClick={onOpen}
        aria-label={label}
        title={label}
        className={cn(
          "absolute inset-0 flex items-center justify-center focus-visible:outline focus-visible:outline-2 focus-visible:outline-ring",
          draggable && "cursor-grab active:cursor-grabbing",
        )}
      >
        {milestone ? (
          <span className="size-2.5 rotate-45 rounded-[1px] bg-warning" />
        ) : (
          <span
            className={cn(
              "relative block h-2 w-full overflow-hidden rounded-sm",
              row.overdue ? "bg-danger/25" : "bg-info/25",
            )}
          >
            <span
              className={cn("absolute inset-y-0 left-0", row.overdue ? "bg-danger" : "bg-info")}
              style={{ width: `${Math.min(Math.max(row.progressPercent ?? 0, 0), 100)}%` }}
            />
            {overrunShare > 0 && (
              <span
                className={cn(
                  "absolute inset-y-0 right-0 border-l-2 border-background",
                  explained ? "bg-warning/80" : "bg-destructive/80",
                )}
                style={{ width: `${overrunShare * 100}%` }}
              />
            )}
          </span>
        )}
      </button>
      {draggable && !milestone && (
        <span
          ref={resize.setNodeRef}
          {...resize.listeners}
          title={resizeLabel}
          className="absolute top-1/2 h-4 -translate-y-1/2 -right-1 w-2.5 cursor-ew-resize rounded-sm border-r-2 border-foreground/50 opacity-0 group-hover:opacity-100 group-focus-within:opacity-100"
          aria-hidden
        />
      )}
    </div>
  );
}

/** Task bars against their master-schedule window; drag to move, drag the right edge to resize. */
export function ScheduleGantt(props: ScheduleGanttProps) {
  const { t } = useI18n();
  const [search, setSearch] = useState("");
  if (props.rows.length <= MAX_ROWS) return <GanttChart {...props} />;

  const rows = search.trim()
    ? rowsWithAncestors(props.rows, (row) =>
        matchesAllTerms(`${row.wbsCode} ${row.label} ${row.meta ?? ""}`, search),
      )
    : props.rows;
  return (
    <div className="space-y-2">
      <Input
        className="h-9 w-full sm:w-64"
        value={search}
        placeholder={t("scheduleGantt.searchItems")}
        aria-label={t("scheduleGantt.searchItems")}
        onChange={(event) => setSearch(event.target.value)}
      />
      {rows.length > MAX_ROWS ? (
        <p className="rounded-lg border border-dashed border-border p-6 text-center text-sm text-muted-foreground">
          {t("scheduleGantt.tooManyRows", { count: rows.length })}
        </p>
      ) : (
        <GanttChart {...props} rows={rows} emptyText={t("common.noResults")} />
      )}
    </div>
  );
}

/** The bar of a master-schedule item or phase, drawn as the master schedule draws it. */
function SummaryBar({
  position,
  milestone,
  solid,
}: {
  position: { left: number; width: number };
  milestone: boolean;
  solid: boolean;
}) {
  if (milestone)
    return (
      <span
        className="absolute top-1/2 size-2.5 -translate-x-1/2 -translate-y-1/2 rotate-45 rounded-[1px] bg-warning"
        style={{ left: `${position.left + position.width / 2}%` }}
        aria-hidden
      />
    );
  return (
    <span
      className={cn(
        "absolute top-1/2 h-2 -translate-y-1/2 rounded-sm",
        solid ? "bg-info/70" : "bg-info/25",
      )}
      style={{ left: `${position.left}%`, width: `${position.width}%`, minWidth: "3px" }}
      aria-hidden
    />
  );
}

function GanttChart({ rows, emptyText, onOpen, onMove }: ScheduleGanttProps) {
  const { t, lang } = useI18n();
  const [zoom, setZoom] = useState<"fit" | "day">("fit");
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(new Set());
  const [preview, setPreview] = useState<{ nodeId: string; range: DateRange } | null>(null);
  const [saving, setSaving] = useState<{ nodeId: string; range: DateRange } | null>(null);
  const trackRef = useRef<HTMLDivElement>(null);
  const [trackWidth, setTrackWidth] = useState(0);
  const pointerDrag = useCanPointerDrag();
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: DRAG_THRESHOLD_PIXELS } }),
  );

  const measureTrack = (node: HTMLDivElement | null) => {
    trackRef.current = node;
    if (node && node.offsetWidth !== trackWidth) setTrackWidth(node.offsetWidth);
  };

  if (rows.length === 0)
    return (
      <p className="rounded-lg border border-dashed border-border p-6 text-center text-sm text-muted-foreground">
        {emptyText}
      </p>
    );
  const dates = rows.flatMap((row) =>
    [row.start, row.end, row.frame?.start, row.frame?.end]
      .map((value) => dayNumber(value))
      .filter((value): value is number => value != null),
  );
  const timeline = buildTimeline({
    starts: dates,
    ends: dates,
    today: dayNumber(todayIsoDate()),
    format: {
      day: (date) => formatDate(date, lang, { day: "2-digit", month: "2-digit", timeZone: "UTC" }),
      month: (date) =>
        lang === "vi"
          ? `T${date.getUTCMonth() + 1}`
          : formatDate(date, lang, { month: "short", timeZone: "UTC" }),
    },
  });
  if (!timeline) return null;

  const tree = visibleTreeRows(buildTreeRows(rows), collapsed);
  const byId = new Map(rows.map((row) => [row.nodeId, row]));
  const canDragAny = Boolean(onMove) && rows.some((row) => row.canDrag);
  const tooFine =
    zoom === "fit" && trackWidth > 0 && trackWidth / timeline.total < MIN_FIT_DAY_PIXELS;
  const day = (value: string) => formatDate(value, lang, DATE_2DIGIT);
  const duration = (range: DateRange | null) => {
    const days = range && durationDays(range.start, range.end);
    if (!days) return "—";
    return t(days === 1 ? "scheduleUx.day" : "scheduleUx.days", { count: days });
  };
  // Items with sub-items draw a solid summary bar, as in the master schedule.
  const summaryIds = new Set(
    rows.filter((row) => row.kind === "group").map((row) => row.parentNodeId),
  );

  const rangeAfter = (event: DragMoveEvent | DragEndEvent) => {
    const [mode, ...rest] = String(event.active.id).split(":");
    const row = byId.get(rest.join(":"));
    if (!row?.start || !row.end) return null;
    const current = { start: row.start.slice(0, 10), end: row.end.slice(0, 10) };
    const days = daysFromPixels(event.delta.x, trackRef.current?.offsetWidth ?? 0, timeline.total);
    return { row, current, next: dragResult(mode as DragMode, current, days) };
  };
  const onDragEnd = async (event: DragEndEvent) => {
    setPreview(null);
    const result = rangeAfter(event);
    if (!result || !onMove) return;
    const { row, current, next } = result;
    if (next.start === current.start && next.end === current.end) return;
    setSaving({ nodeId: row.nodeId, range: next });
    try {
      await onMove(row, next);
    } finally {
      setSaving(null);
    }
  };
  const toggle = (nodeId: string) =>
    setCollapsed((current) => {
      const next = new Set(current);
      if (!next.delete(nodeId)) next.add(nodeId);
      return next;
    });

  const shown = preview ?? saving;
  const shownRow = shown && byId.get(shown.nodeId);
  const nameCell = "sticky left-0 z-10 min-w-0 border-r border-border px-2 py-2";

  return (
    <section aria-label={t("scheduleGantt.title")} className="@container space-y-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex gap-1">
          {(["fit", "day"] as const).map((value) => (
            <Button
              key={value}
              type="button"
              size="sm"
              variant={zoom === value ? "secondary" : "ghost"}
              aria-pressed={zoom === value}
              onClick={() => setZoom(value)}
            >
              {t(`scheduleGantt.zoom.${value}`)}
            </Button>
          ))}
        </div>
      </div>
      {onMove && canDragAny && (
        <p className="text-xs text-muted-foreground">
          {t(pointerDrag ? "scheduleGantt.dragHint" : "scheduleGantt.readOnlyMobile")}
        </p>
      )}
      {tooFine && pointerDrag && canDragAny && (
        <p className="text-xs text-muted-foreground">{t("scheduleGantt.zoomHint")}</p>
      )}
      <p className="sr-only" role="status">
        {shown && shownRow
          ? t("scheduleGantt.movedTo", {
              name: shownRow.label,
              start: day(shown.range.start),
              end: day(shown.range.end),
            })
          : ""}
      </p>
      <DndContext
        sensors={sensors}
        accessibility={{
          announcements: {
            onDragStart: SILENT,
            onDragOver: SILENT,
            onDragEnd: SILENT,
            onDragCancel: SILENT,
          },
          screenReaderInstructions: { draggable: "" },
        }}
        onDragMove={(event) => {
          const result = rangeAfter(event);
          if (result) setPreview({ nodeId: result.row.nodeId, range: result.next });
        }}
        onDragCancel={() => setPreview(null)}
        onDragEnd={(event) => void onDragEnd(event)}
      >
        <div
          className="overflow-x-auto rounded-lg border border-border bg-card [--gantt-fixed:0rem] [--gantt-name:clamp(11rem,32vw,20rem)] @min-[1000px]:[--gantt-fixed:22rem]"
          tabIndex={0}
          role="region"
          aria-label={t("scheduleGantt.title")}
        >
          <div
            style={
              zoom === "day"
                ? {
                    width: `calc(var(--gantt-name) + var(--gantt-fixed) + ${timeline.total * DAY_ZOOM_PIXELS}px)`,
                  }
                : undefined
            }
          >
            <div
              className={cn(
                COLUMNS,
                "border-b border-border text-xs font-medium text-muted-foreground",
              )}
            >
              <div className={WIDE_CELL}>{t("scheduleUx.wbs")}</div>
              <div className={cn(nameCell, "bg-card pl-9")}>{t("scheduleUx.workItem")}</div>
              <div className={WIDE_CELL}>{t("scheduleUx.duration")}</div>
              <div className={WIDE_CELL}>{t("operationalProjects.schedule.start")}</div>
              <div className={WIDE_CELL}>{t("operationalProjects.schedule.end")}</div>
              <div ref={measureTrack} className="min-w-0">
                <TimelineHeader timeline={timeline} />
                {zoom === "day" && (
                  <div className="flex" aria-hidden>
                    {Array.from({ length: timeline.total }, (_, index) => (
                      <span
                        key={index}
                        className="min-w-0 flex-1 text-center text-[10px] tabular-nums text-muted-foreground"
                      >
                        {Number(isoFromDayNumber(timeline.start + index).slice(8))}
                      </span>
                    ))}
                  </div>
                )}
              </div>
            </div>
            {tree.map(({ item: row, depth, hasChildren }) => {
              const moved = shown?.nodeId === row.nodeId ? shown.range : null;
              const range =
                moved ??
                (row.start && row.end
                  ? { start: row.start.slice(0, 10), end: row.end.slice(0, 10) }
                  : null);
              const frameStart = dayNumber(row.frame?.start);
              const frameEnd = dayNumber(row.frame?.end);
              const band =
                frameStart != null && frameEnd != null
                  ? barPosition(timeline, frameStart, frameEnd)
                  : null;
              const label = range
                ? `${row.wbsCode} · ${row.label}: ${day(range.start)} – ${day(range.end)}`
                : row.label;
              const title = `${row.wbsCode} · ${row.label}`;
              const top = depth === 0 && row.kind === "group" ? "bg-muted" : "bg-card";
              return (
                <div
                  key={row.nodeId}
                  className={cn(COLUMNS, "border-b border-border/60 last:border-0", top)}
                >
                  <div className={cn(WIDE_CELL, "break-words font-medium")}>{row.wbsCode}</div>
                  <div className={cn(nameCell, top)}>
                    <div
                      className="flex min-w-0 items-start gap-1"
                      style={{ paddingLeft: `${depth * 16}px` }}
                    >
                      <span className="-mt-1 flex size-7 shrink-0 items-center justify-center">
                        {hasChildren ? (
                          <button
                            type="button"
                            className="inline-flex size-7 items-center justify-center rounded text-muted-foreground focus-visible:outline focus-visible:outline-2"
                            aria-expanded={!collapsed.has(row.nodeId)}
                            aria-label={t(
                              collapsed.has(row.nodeId)
                                ? "scheduleUx.expandItem"
                                : "scheduleUx.collapseItem",
                              { name: row.label },
                            )}
                            onClick={() => toggle(row.nodeId)}
                          >
                            {collapsed.has(row.nodeId) ? (
                              <ChevronRight className="size-4" />
                            ) : (
                              <ChevronDown className="size-4" />
                            )}
                          </button>
                        ) : row.isMilestone || row.kind === "milestone" ? (
                          <Diamond className="size-3 text-muted-foreground" aria-hidden />
                        ) : null}
                      </span>
                      <div className="min-w-0 flex-1 text-sm leading-snug">
                        <span className="me-1 text-xs tabular-nums text-muted-foreground @min-[1000px]:hidden">
                          {row.wbsCode}
                        </span>
                        {row.kind === "group" ? (
                          <span className={cn("break-words", depth === 0 && "font-medium")}>
                            {row.label}
                          </span>
                        ) : (
                          <button
                            type="button"
                            className="break-words text-left underline-offset-2 hover:underline focus-visible:outline focus-visible:outline-2"
                            onClick={() => onOpen(row)}
                          >
                            {row.label}
                          </button>
                        )}
                        {row.meta && (
                          <p className="break-words text-xs text-muted-foreground">{row.meta}</p>
                        )}
                        {range && (
                          <p className="text-xs tabular-nums text-muted-foreground @min-[1000px]:hidden">
                            <span className="whitespace-nowrap">{day(range.start)} –</span>{" "}
                            <span className="whitespace-nowrap">{day(range.end)}</span>
                            <span className="block">{duration(range)}</span>
                          </p>
                        )}
                        <ScheduleFrameBadge frame={row.scheduleFrame} />
                      </div>
                      {row.onAdd && (
                        <Button
                          type="button"
                          size="icon"
                          variant="ghost"
                          className="size-7 shrink-0"
                          aria-label={`${t("scheduleGantt.addTask")}: ${title}`}
                          title={t("scheduleGantt.addTask")}
                          onClick={row.onAdd}
                        >
                          <Plus className="size-4" />
                        </Button>
                      )}
                    </div>
                  </div>
                  <div className={cn(WIDE_CELL, "whitespace-nowrap")}>
                    {row.isMilestone || row.kind === "milestone"
                      ? t("scheduleUx.milestone")
                      : duration(range)}
                  </div>
                  <div className={cn(WIDE_CELL, "whitespace-nowrap")}>
                    {range ? day(range.start) : "—"}
                  </div>
                  <div className={cn(WIDE_CELL, "whitespace-nowrap")}>
                    {range ? day(range.end) : "—"}
                  </div>
                  <div
                    className="relative min-h-10 min-w-0 overflow-hidden"
                    style={dayGridStyle(timeline, zoom === "day")}
                  >
                    {band && row.kind !== "group" && (
                      <span
                        className="absolute inset-y-2 rounded-sm bg-muted"
                        style={{ left: `${band.left}%`, width: `${band.width}%` }}
                        aria-hidden
                      />
                    )}
                    {row.kind === "group" && range && (
                      <SummaryBar
                        position={barPosition(
                          timeline,
                          dayNumber(range.start)!,
                          dayNumber(range.end)!,
                        )}
                        milestone={Boolean(row.isMilestone)}
                        solid={summaryIds.has(row.nodeId)}
                      />
                    )}
                    {range && row.kind !== "group" && (
                      <Bar
                        row={row}
                        range={range}
                        timeline={timeline}
                        draggable={pointerDrag && row.canDrag && Boolean(onMove) && !saving}
                        label={label}
                        resizeLabel={t("scheduleGantt.resize", { name: row.label })}
                        onOpen={() => onOpen(row)}
                      />
                    )}
                    <TodayLine timeline={timeline} />
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      </DndContext>
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-xs text-muted-foreground">
        <span className="inline-flex items-center gap-1.5">
          <span className="h-2 w-4 rounded-sm bg-info/25" aria-hidden />
          {t("scheduleUx.duration")}
        </span>
        <span className="inline-flex items-center gap-1.5">
          <span className="size-2 rotate-45 bg-warning" aria-hidden />
          {t("scheduleUx.milestone")}
        </span>
        <span className="inline-flex items-center gap-1.5">
          <span className="h-2 w-4 rounded-sm bg-muted" aria-hidden />
          {t("scheduleGantt.legend.frame")}
        </span>
        <span className="inline-flex items-center gap-1.5">
          <span className="h-3 w-px bg-info" aria-hidden />
          {t("scheduleUx.today")}
        </span>
      </div>
    </section>
  );
}
