import { useEffect, useState, type ReactNode } from "react";
import { Paperclip } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { DialogTitle } from "@/components/ui/dialog";
import { Progress } from "@/components/ui/progress";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate } from "@/lib/displaySettings";
import { formatFileSize } from "@/lib/numberFormat";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";
import type {
  DepartmentWorkPackageResponse,
  DepartmentWorkTaskAttachmentResponse,
  DepartmentWorkTaskResponse,
} from "@/services/admin/types/operationalProjects";
import { taskPath } from "./taskPath";
import { taskStatusKey } from "./workPackageFormatting";
import { TaskPriorityBadge, TaskPrioritySelect } from "@/components/admin/TaskPriority";
import { ScheduleOverrunHistory } from "@/components/admin/schedule/ScheduleOverrunHistory";
import { TaskPriorityHistory } from "@/components/admin/TaskPriorityHistory";
import type { TaskPriority } from "@/lib/taskPriority";

type Props = {
  t: (key: string) => string;
  lang: string;
  detail: DepartmentWorkPackageResponse;
  /** Missing when the id in the address is not a task of this work package. */
  task?: DepartmentWorkTaskResponse;
  /** The task's row, shared with the list so badges and actions stay the same. */
  summary: ReactNode;
  /** Reloads the file list after the attachment dialog closes. */
  attachmentsOpen: boolean;
  onOpenAttachments: () => void;
  onPriorityChange: (priority: TaskPriority) => void;
  onExplainOverrun?: (reason: string) => void;
};

/** Content of the task dialog. */
export function WorkTaskDetail({
  t,
  lang,
  detail,
  task,
  summary,
  attachmentsOpen,
  onOpenAttachments,
  onPriorityChange,
  onExplainOverrun,
}: Props) {
  const location = useLocation();
  const { t: translate } = useI18n();
  const { hasAll } = usePermissions();
  const canOpenMeeting = hasAll([ADMIN_PERMS.operationalProjects, ADMIN_PERMS.projectMeetingsView]);
  if (!task)
    return (
      <>
        <DialogTitle>{t("workPackages.taskDetail.title")}</DialogTitle>
        <p className="text-sm text-muted-foreground">{t("workPackages.taskDetail.notFound")}</p>
      </>
    );

  const date = (value?: string | null) =>
    value ? formatDate(value, lang, { timeZone: "UTC" }) : "—";
  const day = (value?: string | null) => (value ? formatDate(value, lang) : "—");
  const parent = detail.tasks.find((item) => item.id === task.parentTaskId);
  const subtasks = detail.tasks.filter((item) => item.parentTaskId === task.id);
  const predecessors = detail.tasks.filter((item) => task.predecessorTaskIds.includes(item.id));
  const facts: [string, string][] = [
    ["workPackages.field.assignee", task.assigneeName],
    ["workPackages.taskDetail.confirmer", task.approverName ?? "—"],
    ["workPackages.field.start", date(task.plannedStart)],
    ["workPackages.field.end", date(task.plannedEnd)],
    ["workPackages.taskDetail.actualStart", day(task.actualStart)],
    ["workPackages.taskDetail.completedAt", day(task.completedAt)],
    ["workPackages.taskDetail.verifiedAt", day(task.verifiedAt)],
    ["workPackages.field.cc", task.ccUserNames.join(", ") || "—"],
    // Last, so the date pairs stay side by side when the task scores no KPI.
    ["workPackages.field.department", t(task.departmentLabelKey)],
    ...(task.kpiDefinitionNameKey
      ? [["workPackages.taskDetail.kpi", t(task.kpiDefinitionNameKey)] as [string, string]]
      : []),
  ];
  const related = (title: string, items: DepartmentWorkTaskResponse[]) =>
    items.length > 0 && (
      <section>
        <h3 className="text-sm font-semibold">{t(title)}</h3>
        <ul className="mt-1 divide-y rounded-lg border">
          {items.map((item) => (
            <li key={item.id}>
              <Link
                to={taskPath(detail.id, item.id)}
                state={location.state}
                replace
                className="flex min-h-11 flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm hover:bg-muted/50"
              >
                <span className="min-w-0 break-words">
                  {item.wbsCode} · {item.title}
                </span>
                <span className="shrink-0 text-muted-foreground">
                  {t(taskStatusKey(item.status))} · {item.progressPercent}%
                </span>
              </Link>
            </li>
          ))}
        </ul>
      </section>
    );

  return (
    <div className="min-w-0 space-y-4" data-testid="work-task-detail">
      {summary}
      <Progress value={task.progressPercent} />
      {task.meetingSource && canOpenMeeting && (
        <Link
          to={`/admin/operational-projects/${task.meetingSource.operationalProjectId}?tab=meetings&meeting=${task.meetingSource.minuteId}`}
          className="inline-flex min-h-11 items-center text-sm text-primary underline [overflow-wrap:anywhere]"
        >
          {translate("meetings.taskSource", {
            title: task.meetingSource.title,
            date: formatDate(task.meetingSource.meetingDate, lang),
          })}
        </Link>
      )}
      <section>
        <h3 className="text-sm font-semibold">{t("workPackages.field.description")}</h3>
        <p className="mt-1 whitespace-pre-wrap break-words text-sm">
          {task.description || t("workPackages.taskDetail.noDescription")}
        </p>
      </section>
      <dl className="grid grid-cols-1 gap-2.5 border-y border-border/75 py-4 text-sm sm:grid-cols-2">
        <div className="min-w-0 rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
          <dt className="text-[11px] font-medium text-muted-foreground">
            {t("taskPriority.label")}
          </dt>
          <dd className="mt-1">
            {task.canSetPriority ? (
              <TaskPrioritySelect
                id="work-task-detail-priority"
                value={task.priority}
                onChange={onPriorityChange}
                className="h-9 w-full max-w-44"
              />
            ) : (
              <TaskPriorityBadge priority={task.priority} showMedium />
            )}
          </dd>
        </div>
        {facts.map(([label, value]) => (
          <div
            key={label}
            className="min-w-0 rounded-lg border border-border/60 bg-muted/15 px-3 py-2"
          >
            <dt className="text-[11px] font-medium text-muted-foreground">{t(label)}</dt>
            <dd className="mt-0.5 break-words font-medium text-foreground">{value}</dd>
          </div>
        ))}
      </dl>
      <TaskFiles
        t={t}
        lang={lang}
        packageId={detail.id}
        taskId={task.id}
        reload={attachmentsOpen}
        onOpen={onOpenAttachments}
      />
      {related("workPackages.taskDetail.parent", parent ? [parent] : [])}
      {related("workPackages.taskDetail.subtasks", subtasks)}
      {related("workPackages.taskDetail.predecessors", predecessors)}
      <ScheduleOverrunHistory
        frame={task.scheduleFrame}
        source="workTask"
        load={() => adminApi.getWorkTaskScheduleOverruns(detail.id, task.id)}
        version={task.rowVersion}
        onExplain={onExplainOverrun}
      />
      <TaskPriorityHistory
        load={() => adminApi.getWorkTaskPriorityHistory(detail.id, task.id)}
        version={task.rowVersion}
      />
    </div>
  );
}

function TaskFiles({
  t,
  lang,
  packageId,
  taskId,
  reload,
  onOpen,
}: {
  t: (key: string) => string;
  lang: string;
  packageId: number;
  taskId: number;
  reload: boolean;
  onOpen: () => void;
}) {
  const [files, setFiles] = useState<DepartmentWorkTaskAttachmentResponse[] | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (reload) return;
    let current = true;
    setFiles(null);
    setFailed(false);
    adminApi
      .listWorkTaskAttachments(packageId, taskId)
      .then((response) => current && setFiles(response.data))
      .catch(() => current && setFailed(true));
    return () => {
      current = false;
    };
  }, [packageId, taskId, reload]);

  return (
    <section>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-semibold">{t("workPackages.attachments.title")}</h3>
        <Button variant="outline" size="sm" onClick={onOpen}>
          <Paperclip className="mr-1.5 h-4 w-4" />
          {t("workPackages.taskDetail.openFiles")}
        </Button>
      </div>
      {failed ? (
        <p role="alert" className="mt-1 text-sm text-destructive">
          {t("workPackages.taskDetail.filesFailed")}
        </p>
      ) : files && files.length === 0 ? (
        <p className="mt-1 text-sm text-muted-foreground">{t("workPackages.taskDetail.noFiles")}</p>
      ) : (
        <ul className="mt-1 divide-y">
          {files?.map((file) => (
            <li key={file.id} className="flex flex-wrap justify-between gap-2 py-2 text-sm">
              <span className="min-w-0 break-words">{file.originalFileName}</span>
              <span className="shrink-0 text-muted-foreground">
                {formatFileSize(file.fileSize)} · {formatDate(file.createdAt, lang)}
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
