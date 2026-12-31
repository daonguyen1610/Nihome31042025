import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router-dom";
import { Plus } from "lucide-react";

import { PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { TaskPriorityBadge } from "@/components/admin/TaskPriority";
import AdminLayout from "@/components/layout/AdminLayout";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { taskStatusKey } from "@/pages/admin/work-packages/workPackageFormatting";
import { taxTasksApi, type TaxTask } from "@/services/admin/financeApi";
import { useAppSelector } from "@/store";

import { TaxTaskDialog } from "./TaxTaskDialog";

const ALL = "all";
const STATUSES = ["Planned", "InProgress", "Completed", "Verified", "Cancelled"];

const isOpen = (task: TaxTask) => task.status === "Planned" || task.status === "InProgress";

function DueBadge({ task }: { task: TaxTask }) {
  const { t } = useI18n();
  const days = task.daysToDue;
  if (days === null || (!task.isOverdue && !task.isDueSoon)) return null;
  if (task.isOverdue)
    return (
      <Badge variant="destructive">{t("taxTasks.overdue").replace("{days}", String(-days))}</Badge>
    );
  return (
    <Badge variant="outline" className="text-warning-strong">
      {days === 0 ? t("taxTasks.dueToday") : t("taxTasks.dueIn").replace("{days}", String(days))}
    </Badge>
  );
}

const Tax = () => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const queryClient = useQueryClient();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [params, setParams] = useSearchParams();
  const [editing, setEditing] = useState<TaxTask | "new" | null>(null);
  const [archiving, setArchiving] = useState<number | null>(null);
  const assignee = params.get("assignee") ?? ALL;
  const status = params.get("status") ?? ALL;
  const from = params.get("from") ?? "";
  const to = params.get("to") ?? "";
  const overdueOnly = params.get("overdue") === "1";
  const canManage = has(ADMIN_PERMS.financeTaxManage);
  const queryKey = ["tax-tasks", userId];
  const query = useQuery({
    queryKey,
    queryFn: async () => (await taxTasksApi.list()).data,
    retry: false,
  });

  const set = (name: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value && value !== ALL) next.set(name, value);
    else next.delete(name);
    setParams(next, { replace: true });
  };
  const refresh = () => void queryClient.invalidateQueries({ queryKey });

  const archive = async (task: TaxTask) => {
    // The second press confirms: an archived task leaves this list.
    if (archiving !== task.id) return setArchiving(task.id);
    try {
      await taxTasksApi.archive(task.id, task.rowVersion);
      toast({ title: t("taxTasks.archived") });
      refresh();
    } catch (failure) {
      toast({
        title: extractApiError(failure, t("taxTasks.error.save"), t),
        variant: "destructive",
      });
    }
    setArchiving(null);
  };

  const all = query.data ?? [];
  const tasks = all.filter(
    (task) =>
      (assignee === ALL || String(task.assigneeUserId) === assignee) &&
      (status === ALL || task.status === status) &&
      (!from || task.dueDate >= from) &&
      (!to || task.dueDate <= to) &&
      (!overdueOnly || task.isOverdue),
  );
  const assignees = [
    ...new Map(all.map((task) => [String(task.assigneeUserId), task.assigneeName ?? ""])),
  ];
  const filtered = tasks.length !== all.length;

  return (
    <div className="space-y-5">
      <PageHeader
        title={t("taxTasks.title")}
        description={t("taxTasks.description")}
        actions={
          canManage && (
            <Button onClick={() => setEditing("new")}>
              <Plus className="mr-2 h-4 w-4" />
              {t("taxTasks.create")}
            </Button>
          )
        }
      />

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <div className="min-w-0 space-y-1.5">
          <Label htmlFor="tax-assignee">{t("taxTasks.field.assignee")}</Label>
          <Select value={assignee} onValueChange={(value) => set("assignee", value)}>
            <SelectTrigger id="tax-assignee">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value={ALL}>{t("vouchers.filter.all")}</SelectItem>
              {assignees.map(([id, name]) => (
                <SelectItem key={id} value={id}>
                  {name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
        <div className="min-w-0 space-y-1.5">
          <Label htmlFor="tax-status">{t("taxTasks.field.status")}</Label>
          <Select value={status} onValueChange={(value) => set("status", value)}>
            <SelectTrigger id="tax-status">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value={ALL}>{t("vouchers.filter.all")}</SelectItem>
              {STATUSES.map((value) => (
                <SelectItem key={value} value={value}>
                  {t(taskStatusKey(value))}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>
        {(["from", "to"] as const).map((name) => (
          <div key={name} className="min-w-0 space-y-1.5">
            <Label htmlFor={`tax-${name}`}>{t(`taxTasks.field.due_${name}`)}</Label>
            <Input
              id={`tax-${name}`}
              type="date"
              value={name === "from" ? from : to}
              onChange={(event) => set(name, event.target.value)}
            />
          </div>
        ))}
      </div>
      {overdueOnly && (
        <Button variant="outline" size="sm" onClick={() => set("overdue", "")}>
          {t("taxTasks.showAll")}
        </Button>
      )}

      {query.isError ? (
        <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
      ) : query.isLoading ? (
        <ListSkeleton rows={5} />
      ) : tasks.length === 0 ? (
        <PageEmpty message={t(filtered ? "taxTasks.noMatch" : "taxTasks.empty")} />
      ) : (
        <ul className="divide-y overflow-hidden rounded-xl border bg-card">
          {tasks.map((task) => (
            <li
              key={task.id}
              className="flex flex-col gap-2 p-3 sm:flex-row sm:items-start sm:justify-between"
            >
              <div className="min-w-0">
                <p className="break-words font-medium">
                  <Link
                    className="text-primary underline-offset-2 hover:underline"
                    to={`/admin/work-packages/${task.workPackageId}?taskId=${task.id}`}
                  >
                    {task.title}
                  </Link>
                </p>
                <p className="break-words text-sm text-muted-foreground">
                  {t("taxTasks.field.dueDate")}: {formatDate(task.dueDate, lang)} ·{" "}
                  {task.assigneeName}
                </p>
                <div className="mt-1 flex flex-wrap items-center gap-1.5">
                  <Badge variant="outline">{t(taskStatusKey(task.status))}</Badge>
                  <DueBadge task={task} />
                  <TaskPriorityBadge priority={task.priority} />
                </div>
              </div>
              {canManage && (
                <div className="flex shrink-0 flex-wrap gap-2">
                  {isOpen(task) && (
                    <Button variant="outline" size="sm" onClick={() => setEditing(task)}>
                      {t("common.edit")}
                    </Button>
                  )}
                  <Button
                    variant={archiving === task.id ? "destructive" : "ghost"}
                    size="sm"
                    onClick={() => void archive(task)}
                  >
                    {t(archiving === task.id ? "taxTasks.archiveConfirm" : "taxTasks.archive")}
                  </Button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
      {editing && (
        <TaxTaskDialog
          task={editing === "new" ? undefined : editing}
          onClose={() => setEditing(null)}
          onSaved={refresh}
        />
      )}
    </div>
  );
};

const TaxPage = () => (
  <AdminLayout>
    <Tax />
  </AdminLayout>
);

export default TaxPage;
