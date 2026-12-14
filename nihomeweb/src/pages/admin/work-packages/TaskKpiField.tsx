import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Switch } from "@/components/ui/switch";
import type { TaskKpiState } from "./taskKpi";

type Props = {
  t: (key: string) => string;
  kpi: TaskKpiState;
  enabled: boolean;
  onEnabledChange: (enabled: boolean) => void;
  onChange: (definitionId: number) => void;
};

/** "Tính KPI" switch of a task; the indicator is only shown while it is on. */
export function TaskKpiField({ t, kpi, enabled, onEnabledChange, onChange }: Props) {
  return (
    <div className="space-y-3 rounded-md border p-3 sm:col-span-2">
      <label className="flex items-center justify-between gap-3 text-sm font-medium">
        {t("workPackages.kpi.enable")}
        <Switch
          checked={enabled}
          disabled={kpi.isParent}
          onCheckedChange={onEnabledChange}
          data-testid="task-kpi-switch"
        />
      </label>
      {kpi.isParent && (
        <p className="text-sm text-muted-foreground">{t("workPackages.kpi.parent")}</p>
      )}
      {enabled && !kpi.isParent && (
        <>
          {kpi.emptyReasonKey ? (
            <p role="status" className="text-sm text-warning-strong">
              {t(kpi.emptyReasonKey)}
            </p>
          ) : (
            <div className="space-y-2">
              <Select
                value={kpi.selected ? String(kpi.selected.id) : ""}
                onValueChange={(value) => onChange(Number(value))}
              >
                <SelectTrigger aria-label={t("workPackages.kpi.indicator")}>
                  <SelectValue placeholder={t("workPackages.kpi.select")} />
                </SelectTrigger>
                <SelectContent>
                  {kpi.choices.map((definition) => (
                    <SelectItem key={definition.id} value={String(definition.id)}>
                      {t(definition.nameKey)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              {kpi.keptOldLink && (
                <p className="text-sm text-warning-strong">{t("workPackages.kpi.keptOld")}</p>
              )}
              <p className="text-sm text-muted-foreground">{t("workPackages.kpi.hint")}</p>
            </div>
          )}
        </>
      )}
    </div>
  );
}
