import { useState, useRef } from "react";
import { Link, type To } from "react-router-dom";
import {
  CheckCircle2,
  Circle,
  Clock3,
  Loader2,
  MoveHorizontal,
  PlayCircle,
  type LucideIcon,
} from "lucide-react";
import { InlineWarning } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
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
import { statusToneClass } from "./construction/constructionStatus";
import { newIdempotencyKey } from "@/lib/api";
import { operationalProjectsApi } from "@/services/admin/operationalProjectsApi";
import type { MyWorkItem } from "@/services/admin/myWorkApi";
import { groupNumber } from "@/lib/numberFormat";
import { myWorkStatusKey, workPlace } from "./myWorkPlace";
import { TaskPriorityBadge } from "@/components/admin/TaskPriority";

const COLUMNS = ["todo", "doing", "review", "done"] as const;
type Column = (typeof COLUMNS)[number];
const COLUMN_ICON: Record<Column, LucideIcon> = {
  todo: Circle,
  doing: PlayCircle,
  review: Clock3,
  done: CheckCircle2,
};

/** A completed task is Xong unless its assigner still has to confirm it. */
function columnOf(item: MyWorkItem): Column {
  if (item.status === "Planned" || item.status === "NotStarted") return "todo";
  if (item.status === "Verified") return "done";
  if (item.status === "Completed") return item.requiresVerification ? "review" : "done";
  return "doing";
}

/**
 * Where a card can be sent. The server still decides who may do it. Nothing goes back to Mới,
 * design and construction tasks are read-only here, and a confirmed task is closed. Work that needs
 * confirmation reaches Xong only from Chờ xác nhận: confirming anything else is always refused.
 */
function targetsOf(item: MyWorkItem): Column[] {
  if (item.source !== "WorkTask" || item.status === "Verified" || item.relation === "Related")
    return [];
  const current = columnOf(item);
  // Only the person who confirms may close work that waits in Chờ xác nhận; the others can reopen it.
  const targets: Column[] =
    current === "review"
      ? item.canVerify
        ? ["doing", "done"]
        : ["doing"]
      : item.requiresVerification
        ? ["doing", "review"]
        : ["doing", "done"];
  return targets.filter((column) => column !== current);
}

/** The assigner who waits for the work to be confirmed decides: confirm it, or return it with a reason. */
const isAwaitingMyConfirmation = (item: MyWorkItem) =>
  item.canVerify && columnOf(item) === "review";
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
  return operationalProjectsApi.updateWorkTaskProgress(
    packageId,
    item.id,
    target === "doing"
      ? {
          status: "InProgress",
          // The server restores the earlier percent when this reopens a completed task.
          progressPercent: Math.min(99, Math.max(1, item.progressPercent)),
          rowVersion,
        }
      : { status: "Completed", progressPercent: 100, rowVersion },
    newIdempotencyKey(),
  );
}

export default function MyWorkBoard({
  items,
  loading,
  locked: frozen,
  onChanged,
  linkFor = (item) => item.linkUrl,
}: {
  items: MyWorkItem[];
  /** The period is reloading. */
  loading: boolean;
  /** The cards may be out of date (reloading, or the reload failed), so nothing moves. */
  locked: boolean;
  /** Called after a move, and after a refused one so the cards show the current state. */
  onChanged: () => void;
  /** Where a card opens; a self-added task opens its dialog instead of its work package. */
  linkFor?: (item: MyWorkItem) => To;
}) {
  const { t, lang } = useI18n();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [moved, setMoved] = useState<string | null>(null);
  // A ref, not state: the first dragover can fire before a re-render and would refuse the drop.
  const dragged = useRef<MyWorkItem | null>(null);
  const confirmAction = useConfirm();
  const [returning, setReturning] = useState<MyWorkItem | null>(null);
  const [returnReason, setReturnReason] = useState("");
  const columnName = (column: Column) => t(`myWork.board.column.${column}`);
  const locked = busy || frozen;

  /** Returns whether the server accepted the move. */
  const perform = async (
    item: MyWorkItem,
    target: Column,
    send: () => Promise<unknown>,
  ): Promise<boolean> => {
    setBusy(true);
    setError(null);
    setMoved(null);
    try {
      await send();
      setMoved(t("myWork.board.moved", { code: item.code, column: columnName(target) }));
      return true;
    } catch (err) {
      setError(`${item.code}: ${extractApiError(err, t("myWork.board.moveError"), t)}`);
      return false;
    } finally {
      setBusy(false);
      onChanged();
    }
  };

  const move = async (item: MyWorkItem, target: Column) => {
    if (locked || !targetsOf(item).includes(target)) return;
    if (isAwaitingMyConfirmation(item)) {
      if (target === "doing") {
        setReturning(item);
        setReturnReason("");
        return;
      }
      // Confirming ends the work, so ask first; the way back is Return, with a reason.
      const confirmed = await confirmAction(
        t("workPackages.confirmTask.message", { title: item.title }),
        { destructive: false, confirmLabel: t("workPackages.action.confirmTask") },
      );
      if (!confirmed) return;
    }
    await perform(item, target, () => sendMove(item, target));
  };

  const submitReturn = async () => {
    if (!returning || !returnReason.trim()) return;
    // The list reloads after a refused try, so a retry carries the current version.
    const item =
      items.find((card) => card.source === returning.source && card.id === returning.id) ??
      returning;
    const returned = await perform(item, "doing", () =>
      operationalProjectsApi.rejectWorkTask(
        item.containerId!,
        item.id,
        item.rowVersion!,
        returnReason.trim(),
        newIdempotencyKey(),
      ),
    );
    // On a refusal the dialog stays open with the reason the person typed.
    if (returned) setReturning(null);
  };

  return (
    <div className="space-y-3">
      <details className="text-sm">
        <summary className="w-fit cursor-pointer rounded-sm text-muted-foreground underline-offset-4 hover:text-foreground hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
          {t("myWork.board.howTo")}
        </summary>
        <p className="mt-2 max-w-[75ch] text-muted-foreground">{t("myWork.board.hint")}</p>
      </details>
      {error && <InlineWarning message={error} />}
      {loading && (
        <p className="flex items-center gap-2 text-sm text-muted-foreground">
          <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
          {t("myWork.loading")}
        </p>
      )}
      <p role="status" className={cn("text-sm text-success-strong", !moved && "sr-only")}>
        {moved}
      </p>
      <div
        aria-busy={loading}
        className={cn("grid gap-3 md:grid-cols-2 xl:grid-cols-4", frozen && "opacity-60")}
      >
        {COLUMNS.map((column) => {
          const cards = items.filter((item) => columnOf(item) === column);
          const ColumnIcon = COLUMN_ICON[column];
          return (
            <section
              key={column}
              aria-labelledby={`my-work-board-${column}`}
              className="min-h-32 rounded-lg bg-muted/70 p-3"
              onDragOver={(event) => {
                if (dragged.current && targetsOf(dragged.current).includes(column))
                  event.preventDefault();
              }}
              onDrop={(event) => {
                event.preventDefault();
                if (dragged.current) void move(dragged.current, column);
                dragged.current = null;
              }}
            >
              <h2
                id={`my-work-board-${column}`}
                className="flex items-center gap-2 px-1 text-sm font-semibold"
              >
                <ColumnIcon className="h-4 w-4 text-muted-foreground" aria-hidden="true" />
                <span>
                  {columnName(column)}{" "}
                  <span className="font-normal tabular-nums text-muted-foreground">
                    ({groupNumber(cards.length)})
                  </span>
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
                      draggable={targets.length > 0 && !locked}
                      onDragStart={() => {
                        dragged.current = item;
                      }}
                      onDragEnd={() => {
                        dragged.current = null;
                      }}
                      className={cn(
                        "space-y-2 rounded-md border bg-card p-3 text-sm",
                        targets.length > 0 && !locked && "cursor-grab active:cursor-grabbing",
                      )}
                    >
                      <div className="flex items-start justify-between gap-2">
                        <Link
                          to={linkFor(item)}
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
                                disabled={locked}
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
                                  {target === "doing" && isAwaitingMyConfirmation(item)
                                    ? t("workPackages.action.returnTask")
                                    : t("myWork.board.moveTo", { column: columnName(target) })}
                                </DropdownMenuItem>
                              ))}
                            </DropdownMenuContent>
                          </DropdownMenu>
                        )}
                      </div>
                      <p className="text-muted-foreground [overflow-wrap:anywhere]">
                        {workPlace(item, t)} <span className="tabular-nums">· {item.code}</span>
                      </p>
                      <TaskPriorityBadge priority={item.priority} />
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
                            <span className={statusToneClass("late")}>
                              {t("myWork.overdueDays", { days: item.overdueDays ?? 0 })}
                            </span>
                          )}
                        </div>
                      )}
                      {item.source !== "WorkTask" && (
                        <p className="text-muted-foreground">
                          {t(myWorkStatusKey(item))}.{" "}
                          {t(
                            item.source === "ConstructionTask"
                              ? "myWork.board.constructionReadOnly"
                              : "myWork.board.readOnly",
                          )}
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
      <Dialog open={returning !== null} onOpenChange={(open) => !open && setReturning(null)}>
        <DialogContent className="sm:max-w-md">
          <DialogHeader>
            <DialogTitle>{t("workPackages.reject.taskTitle")}</DialogTitle>
            <DialogDescription>
              {returning?.code} · {returning?.title}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-1.5">
            <Label htmlFor="my-work-return-reason">{t("workPackages.reject.reason")}</Label>
            <Textarea
              id="my-work-return-reason"
              maxLength={2000}
              value={returnReason}
              onChange={(event) => setReturnReason(event.target.value)}
            />
          </div>
          {error && <InlineWarning message={error} />}
          <DialogFooter>
            <Button variant="outline" onClick={() => setReturning(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              variant="destructive"
              disabled={busy || !returnReason.trim()}
              onClick={() => void submitReturn()}
            >
              {t("workPackages.action.returnTask")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
