import { useEffect, useState, type ReactNode } from "react";
import { ArrowLeft, Paperclip } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { Progress } from "@/components/ui/progress";
import { formatDate } from "@/lib/displaySettings";
import { formatFileSize } from "@/lib/numberFormat";
import { adminApi } from "@/services/adminApi";
import type {
  DepartmentWorkPackageResponse,
  DepartmentWorkTaskAttachmentResponse,
  DepartmentWorkTaskResponse,
} from "@/services/admin/types/operationalProjects";
import { taskPath } from "./taskPath";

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
};

export function WorkTaskDetail({
  t,
  lang,
  detail,
  task,
  summary,
  attachmentsOpen,
  onOpenAttachments,
}: Props) {
  const location = useLocation();
  const back = (
    <Button
      variant="ghost"
      asChild
      className="-ml-3 h-auto min-h-11 max-w-full justify-start whitespace-normal py-2 text-left"
    >
      <Link
        data-testid="work-task-back"
        to={`/admin/work-packages/${detail.id}`}
        state={location.state}
      >
        <ArrowLeft className="mr-2 h-4 w-4 shrink-0" />
        <span className="min-w-0 [overflow-wrap:anywhere]">
          {detail.code} · {detail.name}
        </span>
      </Link>
    </Button>
  );
  if (!task)
    return (
      <div className="space-y-4">
        {back}
        <p className="rounded-xl border bg-card p-8 text-center text-sm text-muted-foreground">
          {t("workPackages.taskDetail.notFound")}
        </p>
      </div>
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
    ["workPackages.field.department", t(task.departmentLabelKey)],
    ["workPackages.field.start", date(task.plannedStart)],
    ["workPackages.field.end", date(task.plannedEnd)],
    ["workPackages.taskDetail.actualStart", day(task.actualStart)],
    ["workPackages.taskDetail.completedAt", day(task.completedAt)],
    ["workPackages.taskDetail.verifiedAt", day(task.verifiedAt)],
    [
      "workPackages.taskDetail.kpi",
      task.kpiDefinitionNameKey ? t(task.kpiDefinitionNameKey) : t("workPackages.taskDetail.noKpi"),
    ],
    ["workPackages.field.cc", task.ccUserNames.join(", ") || "—"],
  ];
  const related = (title: string, items: DepartmentWorkTaskResponse[]) =>
    items.length > 0 && (
      <section className="rounded-xl border bg-card">
        <h2 className="border-b p-4 font-semibold">{t(title)}</h2>
        <ul className="divide-y">
          {items.map((item) => (
            <li key={item.id}>
              <Link
                to={taskPath(detail.id, item.id)}
                state={location.state}
                className="flex min-h-11 flex-wrap items-center justify-between gap-2 px-4 py-2 text-sm hover:bg-muted/50"
              >
                <span className="min-w-0 break-words">
                  {item.wbsCode} · {item.title}
                </span>
                <span className="shrink-0 text-muted-foreground">
                  {t(`workPackages.taskStatus.${item.status}`)} · {item.progressPercent}%
                </span>
              </Link>
            </li>
          ))}
        </ul>
      </section>
    );

  return (
    <div className="space-y-4" data-testid="work-task-detail">
      {back}
      <section className="rounded-xl border bg-card">
        {summary}
        <Progress value={task.progressPercent} className="mx-4 mb-4 w-auto" />
      </section>
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_20rem]">
        <div className="min-w-0 space-y-4">
          <section className="rounded-xl border bg-card p-4">
            <h2 className="font-semibold">{t("workPackages.field.description")}</h2>
            <p className="mt-2 whitespace-pre-wrap break-words text-sm">
              {task.description || t("workPackages.taskDetail.noDescription")}
            </p>
          </section>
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
        </div>
        <dl className="divide-y rounded-xl border bg-card text-sm">
          {facts.map(([label, value]) => (
            <div key={label} className="flex items-start justify-between gap-3 px-4 py-2.5">
              <dt className="text-muted-foreground">{t(label)}</dt>
              <dd className="min-w-0 break-words text-right font-medium">{value}</dd>
            </div>
          ))}
        </dl>
      </div>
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
    <section className="rounded-xl border bg-card">
      <div className="flex items-center justify-between gap-3 border-b p-4">
        <h2 className="font-semibold">{t("workPackages.attachments.title")}</h2>
        <Button variant="outline" size="sm" onClick={onOpen}>
          <Paperclip className="mr-1.5 h-4 w-4" />
          {t("workPackages.taskDetail.openFiles")}
        </Button>
      </div>
      {failed ? (
        <p role="alert" className="p-4 text-sm text-destructive">
          {t("workPackages.taskDetail.filesFailed")}
        </p>
      ) : files && files.length === 0 ? (
        <p className="p-4 text-sm text-muted-foreground">{t("workPackages.taskDetail.noFiles")}</p>
      ) : (
        <ul className="divide-y">
          {files?.map((file) => (
            <li key={file.id} className="flex flex-wrap justify-between gap-2 px-4 py-2 text-sm">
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
