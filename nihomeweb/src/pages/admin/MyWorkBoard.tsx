import { useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { MoveHorizontal } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { useI18n } from "@/lib/i18n";
import { formatDate } from "@/lib/displaySettings";
import { extractApiError } from "@/lib/apiError";
import { cn } from "@/lib/utils";
import { newIdempotencyKey } from "@/lib/api";
import { operationalProjectsApi } from "@/services/admin/operationalProjectsApi";
import type { MyWorkItem } from "@/services/admin/myWorkApi";

const PILL_TONES = {
  neutral: "bg-muted text-muted-foreground",
  info: "bg-info-soft text-info-strong",
  warning: "bg-warning-soft text-warning-strong",
  danger: "bg-danger-soft text-danger-strong",
} as const;

/** The shared status pill: a tone from DESIGN.md and always a written label. */
export function WorkPill({
  tone,
  children,
}: {
  tone: keyof typeof PILL_TONES;
  children: ReactNode;
}) {
  return (
    <span
      className={cn(
        "inline-flex shrink-0 items-center whitespace-nowrap rounded-full px-2.5 py-0.5 text-xs font-medium",
        PILL_TONES[tone],
      )}
    >
      {children}
    </span>
  );
}

const COLUMNS = ["todo", "doing", "review", "done"] as const;
type Column = (typeof COLUMNS)[number];

/** A completed task is Xong unless its assigner still has to confirm it. */
function columnOf(item: MyWorkItem): Column {
  if (item.status === "Planned" || item.status === "NotStarted") return "todo";
  if (item.status === "Verified") return "done";
  if (item.status === "Completed") return item.requiresVerification ? "review" : "done";
  return "doing";
}

/**
 * Where a card can be sent. The server still decides who may do it. Nothing goes back to Mới,
 * design tasks are updated in their dossier, and a confirmed task is closed.
 */
function targetsOf(item: MyWorkItem): Column[] {
  if (item.source !== "WorkTask" || item.status === "Verified" || item.relation === "Related")
    return [];
  const targets: Column[] = item.requiresVerification
    ? ["doing", "review", "done"]
    : ["doing", "done"];
  return targets.filter((column) => column !== columnOf(item));
}

function sendMove(item: MyWorkItem, target: Column) {
  const packageId = item.containerId!;
  const rowVersion = item.rowVersion!;
  if (target === "done" && item.requiresVerification)
    return operationalProjectsApi.verifyWorkTask(
      packageId,
      item.id,
      rowVersion,
      newIdempotencyKey(),
    );
  const reopened = item.status === "Completed";
  return operationalProjectsApi.updateWorkTaskProgress(
    packageId,
    item.id,
    target === "doing"
      ? {
          status: "InProgress",
          progressPercent: reopened ? 99 : Math.min(99, Math.max(1, item.progressPercent)),
          rowVersion,
        }
      : { status: "Completed", progressPercent: 100, rowVersion },
    newIdempotencyKey(),
  );
}

export default function MyWorkBoard({
  items,
  onChanged,
}: {
  items: MyWorkItem[];
  /** Called after a move, and after a refused one so the cards show the current state. */
  onChanged: () => void;
}) {
  const { t, lang } = useI18n();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [moved, setMoved] = useState<string | null>(null);
  const [dragged, setDragged] = useState<MyWorkItem | null>(null);
  const columnName = (column: Column) => t(`myWork.board.column.${column}`);

  const move = async (item: MyWorkItem, target: Column) => {
    if (busy || !targetsOf(item).includes(target)) return;
    setBusy(true);
    setError(null);
    setMoved(null);
    try {
      await sendMove(item, target);
      setMoved(t("myWork.board.moved", { code: item.code, column: columnName(target) }));
    } catch (err) {
      setError(`${item.code}: ${extractApiError(err, t("myWork.board.moveError"), t)}`);
    } finally {
      setBusy(false);
      onChanged();
    }
  };

  return (
    <div className="space-y-3">
      <p className="max-w-[75ch] text-sm text-muted-foreground">{t("myWork.board.hint")}</p>
      {error && (
        <p role="alert" className="rounded-lg bg-danger-soft px-4 py-3 text-sm text-danger-strong">
          {error}
        </p>
      )}
      <p role="status" className={cn("text-sm text-success-strong", !moved && "sr-only")}>
        {moved}
      </p>
      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-4">
        {COLUMNS.map((column) => {
          const cards = items.filter((item) => columnOf(item) === column);
          return (
            <section
              key={column}
              aria-labelledby={`my-work-board-${column}`}
              className="min-h-32 rounded-lg border bg-muted/60 p-3"
              onDragOver={(event) => {
                if (dragged && targetsOf(dragged).includes(column)) event.preventDefault();
              }}
              onDrop={(event) => {
                event.preventDefault();
                if (dragged) void move(dragged, column);
                setDragged(null);
              }}
            >
              <h2 id={`my-work-board-${column}`} className="px-1 text-sm font-semibold">
                {columnName(column)}{" "}
                <span className="font-normal tabular-nums text-muted-foreground">
                  ({cards.length})
                </span>
              </h2>
              {cards.length === 0 && (
                <p className="mt-3 px-1 text-sm text-muted-foreground">
                  {t("myWork.board.emptyColumn")}
                </p>
              )}
              <ul className="mt-3 space-y-2">
                {cards.map((item) => {
                  const targets = targetsOf(item);
                  return (
                    <li
                      key={`${item.source}-${item.id}`}
                      data-testid={`board-card-${item.source}-${item.id}`}
                      draggable={targets.length > 0 && !busy}
                      onDragStart={() => setDragged(item)}
                      onDragEnd={() => setDragged(null)}
                      className={cn(
                        "space-y-2 rounded-md border bg-card p-3 text-sm",
                        targets.length > 0 && !busy && "cursor-grab active:cursor-grabbing",
                      )}
                    >
                      <div className="flex items-start justify-between gap-2">
                        <Link
                          to={item.linkUrl}
                          className="min-w-0 font-medium underline-offset-4 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                        >
                          {item.title}
                        </Link>
                        {targets.length > 0 && (
                          <DropdownMenu>
                            <DropdownMenuTrigger asChild>
                              <Button
                                type="button"
                                variant="ghost"
                                size="icon"
                                className="h-8 w-8 shrink-0"
                                disabled={busy}
                                aria-label={t("myWork.board.moveFor", {
                                  code: item.code,
                                  title: item.title,
                                })}
                              >
                                <MoveHorizontal className="h-4 w-4" aria-hidden="true" />
                              </Button>
                            </DropdownMenuTrigger>
                            <DropdownMenuContent align="end">
                              {targets.map((target) => (
                                <DropdownMenuItem
                                  key={target}
                                  onSelect={() => void move(item, target)}
                                >
                                  {t("myWork.board.moveTo", { column: columnName(target) })}
                                </DropdownMenuItem>
                              ))}
                            </DropdownMenuContent>
                          </DropdownMenu>
                        )}
                      </div>
                      <p className="text-muted-foreground">
                        {[item.code, item.containerCode, item.containerName]
                          .filter(Boolean)
                          .join(" · ")}
                      </p>
                      {item.relation === "Created" && (
                        <p className="text-muted-foreground">
                          {t("myWork.assignedTo", { name: item.assigneeName ?? "" })}
                        </p>
                      )}
                      {(item.plannedEnd || item.isOverdue) && (
                        <div className="flex flex-wrap items-center gap-2">
                          {item.plannedEnd && (
                            <span className="tabular-nums">
                              {t("myWork.due", {
                                date: formatDate(item.plannedEnd, lang, { timeZone: "UTC" }),
                              })}
                            </span>
                          )}
                          {item.isOverdue && (
                            <WorkPill tone="warning">
                              {t("myWork.overdueDays", { days: item.overdueDays ?? 0 })}
                            </WorkPill>
                          )}
                        </div>
                      )}
                      {item.source === "DesignTask" && (
                        <p className="text-muted-foreground">
                          {t(`designProjects.schedule.status.${item.status}`)}.{" "}
                          {t("myWork.board.readOnly")}
                        </p>
                      )}
                    </li>
                  );
                })}
              </ul>
            </section>
          );
        })}
      </div>
    </div>
  );
}
