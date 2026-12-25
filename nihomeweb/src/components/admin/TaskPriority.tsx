import { ChevronDown, ChevronUp, ChevronsUp, Minus, type LucideIcon } from "lucide-react";
import { FieldScope } from "@/components/ui/field-scope";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useI18n } from "@/lib/i18n";
import {
  DEFAULT_TASK_PRIORITY,
  TASK_PRIORITIES,
  TASK_PRIORITY_KEYS,
  type TaskPriority,
  type TaskPriorityFilterValue,
} from "@/lib/taskPriority";
import { cn } from "@/lib/utils";
import { PLAIN_TAG } from "@/components/admin/StatusPill";

// The chevrons say the level, so their colour is all a priority tag needs.
const STYLES: Record<TaskPriority, { tone: string; Icon: LucideIcon }> = {
  Low: { tone: "text-muted-foreground", Icon: ChevronDown },
  Medium: { tone: "text-muted-foreground", Icon: Minus },
  High: { tone: "text-warning-strong", Icon: ChevronUp },
  Urgent: { tone: "text-danger-strong", Icon: ChevronsUp },
};

/** Highest first, the order people look for in a list of choices. */
const CHOICES = [...TASK_PRIORITIES].reverse();

/** Medium is the normal case, so lists stay quiet about it unless asked. */
export function TaskPriorityBadge({
  priority,
  showMedium = false,
}: {
  priority: TaskPriority;
  showMedium?: boolean;
}) {
  const { t } = useI18n();
  if (priority === DEFAULT_TASK_PRIORITY && !showMedium) return null;
  const { tone, Icon } = STYLES[priority];
  return (
    <span className={cn("status-pill", PLAIN_TAG, tone !== "text-muted-foreground" && "font-bold")}>
      <Icon className={cn("size-3.5", tone)} aria-hidden />
      {t("taskPriority.badge", { level: t(TASK_PRIORITY_KEYS[priority]) })}
    </span>
  );
}

/** The four levels as select items, highest first. */
export function TaskPriorityOptions() {
  const { t } = useI18n();
  return CHOICES.map((priority) => {
    const { Icon } = STYLES[priority];
    return (
      <SelectItem key={priority} value={priority}>
        <span className="flex items-center gap-2">
          <Icon className="h-4 w-4" aria-hidden />
          {t(TASK_PRIORITY_KEYS[priority])}
        </span>
      </SelectItem>
    );
  });
}

export function TaskPrioritySelect({
  id,
  value,
  onChange,
  disabled,
  className,
}: {
  /** Omit inside a FieldScope, which links the control to its label. */
  id?: string;
  value: TaskPriority;
  onChange: (value: TaskPriority) => void;
  disabled?: boolean;
  className?: string;
}) {
  const { t } = useI18n();
  return (
    <Select
      value={value}
      disabled={disabled}
      onValueChange={(next) => onChange(next as TaskPriority)}
    >
      <SelectTrigger id={id} aria-label={t("taskPriority.label")} className={className}>
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        <TaskPriorityOptions />
      </SelectContent>
    </Select>
  );
}

/** Editing a task: moving the level to something else asks for the reason, which goes to the history. */
export function TaskPriorityReasonField({
  value,
  original,
  reason,
  onReasonChange,
}: {
  value: TaskPriority;
  original: TaskPriority;
  reason: string;
  onReasonChange: (reason: string) => void;
}) {
  const { t } = useI18n();
  if (value === original) return null;
  return (
    <FieldScope className="space-y-2">
      <Label>{t("taskPriority.reasonLabel")}</Label>
      <Textarea
        value={reason}
        rows={2}
        maxLength={500}
        required
        placeholder={t("taskPriority.reasonHelp")}
        onChange={(event) => onReasonChange(event.target.value)}
      />
    </FieldScope>
  );
}

export function TaskPriorityFilter({
  id,
  value,
  onChange,
  className,
}: {
  id: string;
  value: TaskPriorityFilterValue;
  onChange: (value: TaskPriorityFilterValue) => void;
  className?: string;
}) {
  const { t } = useI18n();
  return (
    <div className={cn("flex items-center gap-2", className)}>
      <Label htmlFor={id} className="shrink-0">
        {t("taskPriority.label")}
      </Label>
      <Select value={value} onValueChange={(next) => onChange(next as TaskPriorityFilterValue)}>
        <SelectTrigger id={id} className="w-full sm:w-44">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="all">{t("taskPriority.all")}</SelectItem>
          <TaskPriorityOptions />
        </SelectContent>
      </Select>
    </div>
  );
}
