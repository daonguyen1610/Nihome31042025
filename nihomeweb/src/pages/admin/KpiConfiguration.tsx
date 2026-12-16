import { useCallback, useEffect, useMemo, useState } from "react";
import { isAxiosError } from "axios";
import { AlertTriangle, CheckCircle2, Pencil, Plus, Save, Search } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading, PageNoMatches } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { Switch } from "@/components/ui/switch";
import { PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { useUrlChoice } from "@/hooks/useUrlChoice";
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from "@/components/ui/accordion";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { KpiCatalogueDialog } from "@/pages/admin/KpiCatalogueDialog";
import {
  adminApi,
  type KpiConfigurationResponse,
  type KpiDefinitionResponse,
  type KpiManagerCriterionResponse,
  type KpiOptionResponse,
  type KpiPositionResponse,
  type KpiSettingsResponse,
  type KpiTargetDirection,
  type SaveKpiCatalogueItemRequest,
} from "@/services/adminApi";
import { numberFormatter } from "@/lib/displaySettings";

const WEIGHT_TOLERANCE = 0.0001;
const toNumber = (value: string) => (value.trim() === "" ? null : Number(value));
const percent = (weight: number) => Math.round(weight * 10000) / 100;

/** Whether a position can be scored: active weights reach 100% and every active indicator has a target. */
const readinessOf = (position: KpiPositionResponse) => {
  const active = position.indicators.filter((item) => item.isActive);
  const weight = active.reduce((sum, item) => sum + item.weight, 0);
  const missingTargets = active.filter((item) => item.targetValue == null).length;
  return {
    weight,
    missingTargets,
    ready: Math.abs(weight - 1) <= WEIGHT_TOLERANCE && missingTargets === 0,
  };
};

const CONFIG_TABS = ["positions", "settings", "criteria"] as const;
type ConfigTab = (typeof CONFIG_TABS)[number];

const KpiConfiguration = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const [configuration, setConfiguration] = useState<KpiConfigurationResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState<SaveKpiCatalogueItemRequest | null>(null);
  const [tab, setTab] = useUrlChoice("tab", CONFIG_TABS);

  const load = useCallback(async () => {
    setError(null);
    try {
      setConfiguration((await adminApi.getKpiConfiguration()).data);
    } catch (reason) {
      setError(uiError(reason));
    }
  }, [uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  if (error)
    return (
      <AdminLayout>
        <PageError message={error} onRetry={() => void load()} />
      </AdminLayout>
    );
  if (!configuration)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader title={t("kpi.definition.title")} description={t("kpi.config.intro")} />
        <PageTabs<ConfigTab>
          label={t("kpi.definition.title")}
          value={tab}
          onChange={setTab}
          tabs={CONFIG_TABS.map((value) => ({ value, label: t(`kpi.config.tab.${value}`) }))}
        />
        {tab === "positions" && (
          <PositionsTab
            configuration={configuration}
            onEdit={setEditing}
            onSaved={(position) =>
              setConfiguration((current) =>
                current
                  ? {
                      ...current,
                      positions: current.positions.map((item) =>
                        item.id === position.id ? position : item,
                      ),
                    }
                  : current,
              )
            }
          />
        )}
        {tab === "settings" && (
          <SettingsTab
            settings={configuration.settings}
            revisionReasons={configuration.revisionReasons}
            onSaved={(settings) =>
              setConfiguration((current) => (current ? { ...current, settings } : current))
            }
          />
        )}
        {tab === "criteria" && (
          <CriteriaTab
            criteria={configuration.criteria}
            onEdit={setEditing}
            onSaved={(criteria) =>
              setConfiguration((current) => (current ? { ...current, criteria } : current))
            }
          />
        )}
      </div>
      {editing && (
        <KpiCatalogueDialog
          item={editing}
          metrics={configuration.metrics}
          onSaved={setConfiguration}
          onClose={() => setEditing(null)}
        />
      )}
    </AdminLayout>
  );
};

/** Saves with a toast; a refusal that names a field is shown at that field. */
const useSave = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [busy, setBusy] = useState(false);
  const [refused, setRefused] = useState<{ field: string; message: string } | null>(null);
  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    setRefused(null);
    try {
      await action();
      toast({ title: t("kpi.config.saved") });
    } catch (reason) {
      const message = uiError(reason);
      const field: unknown = isAxiosError(reason) ? reason.response?.data?.field : null;
      if (typeof field === "string") setRefused({ field, message });
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };
  const errorAt = (field: string) =>
    refused?.field === field ? (
      <p role="alert" className="mt-1 text-xs text-destructive">
        {refused.message}
      </p>
    ) : null;
  return { busy, run, errorAt };
};

/** Day numbers of the week, 0 = Sunday; 1 March 2026 is a Sunday. */
const WEEKDAYS = [1, 2, 3, 4, 5, 6, 0];
const weekdayName = (day: number, lang: string) =>
  new Date(2026, 2, 1 + day).toLocaleDateString(lang, { weekday: "long" });

const SettingsTab = ({
  settings,
  revisionReasons,
  onSaved,
}: {
  settings: KpiSettingsResponse;
  revisionReasons: KpiOptionResponse[];
  onSaved: (settings: KpiSettingsResponse) => void;
}) => {
  const { t, lang } = useI18n();
  const { busy, run, errorAt } = useSave();
  const [draft, setDraft] = useState({
    quantitativeSharePercent: String(settings.quantitativeSharePercent),
    scoreFloor: String(settings.scoreFloor),
    scoreCap: String(settings.scoreCap),
    lockDayOfMonth: String(settings.lockDayOfMonth),
    complaintDays: String(settings.complaintDays),
    autoCalculationEnabled: settings.autoCalculationEnabled,
    requireQuantitativeData: settings.requireQuantitativeData,
    internalRevisionReasonCodes: settings.internalRevisionReasonCodes,
    paymentRunCutoffDay: settings.paymentRunCutoffDay,
    paymentRunPayDay: settings.paymentRunPayDay,
    paymentRunCutoffHour: String(settings.paymentRunCutoffHour),
  });
  const field = (
    name:
      | "quantitativeSharePercent"
      | "scoreFloor"
      | "scoreCap"
      | "lockDayOfMonth"
      | "complaintDays"
      | "paymentRunCutoffHour",
    help: string,
  ) => (
    <FieldScope>
      <Label>{t(`kpi.config.settings.${name}`)}</Label>
      <Input
        type="number"
        inputMode="decimal"
        value={draft[name]}
        onChange={(event) => setDraft((current) => ({ ...current, [name]: event.target.value }))}
      />
      <p className="text-xs text-muted-foreground">{help}</p>
      {errorAt(name)}
    </FieldScope>
  );

  return (
    <section className="max-w-3xl space-y-4 rounded-xl border border-border/80 border-t-[3px] border-t-indigo-600 bg-card p-5 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]">
      <div className="grid gap-4 sm:grid-cols-2">
        {field("quantitativeSharePercent", t("kpi.config.settings.quantitativeShareHelp"))}
        {field("lockDayOfMonth", t("kpi.config.settings.lockDayHelp"))}
        {field("scoreFloor", t("kpi.config.settings.scoreFloorHelp"))}
        {field("scoreCap", t("kpi.config.settings.scoreCapHelp"))}
        {field("complaintDays", t("kpi.config.settings.complaintDaysHelp"))}
      </div>
      {(["autoCalculationEnabled", "requireQuantitativeData"] as const).map((name) => (
        <FieldScope key={name} className="flex items-start gap-3">
          <Switch
            checked={draft[name]}
            onCheckedChange={(value) => setDraft((current) => ({ ...current, [name]: value }))}
          />
          <div>
            <Label>{t(`kpi.config.settings.${name}`)}</Label>
            <p className="text-xs text-muted-foreground">{t(`kpi.config.settings.${name}Help`)}</p>
          </div>
        </FieldScope>
      ))}
      <div className="grid gap-4 border-t pt-4 sm:grid-cols-2">
        {(["paymentRunCutoffDay", "paymentRunPayDay"] as const).map((name) => (
          <FieldScope key={name}>
            <Label>{t(`kpi.config.settings.${name}`)}</Label>
            <Select
              value={String(draft[name])}
              onValueChange={(value) =>
                setDraft((current) => ({ ...current, [name]: Number(value) }))
              }
            >
              <SelectTrigger>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {WEEKDAYS.map((day) => (
                  <SelectItem key={day} value={String(day)}>
                    {weekdayName(day, lang)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <p className="text-xs text-muted-foreground">{t(`kpi.config.settings.${name}Help`)}</p>
          </FieldScope>
        ))}
        {field("paymentRunCutoffHour", t("kpi.config.settings.paymentRunCutoffHourHelp"))}
      </div>
      <fieldset className="space-y-2">
        <legend className="text-sm font-medium">
          {t("kpi.config.settings.internalRevisionReasons")}
        </legend>
        <p className="text-xs text-muted-foreground">
          {t("kpi.config.settings.internalRevisionReasonsHelp")}
        </p>
        <div className="grid gap-2 sm:grid-cols-2">
          {revisionReasons.map((reason) => (
            <label key={reason.code} className="flex items-center gap-2 text-sm">
              <Checkbox
                checked={draft.internalRevisionReasonCodes.includes(reason.code)}
                onCheckedChange={(checked) =>
                  setDraft((current) => ({
                    ...current,
                    internalRevisionReasonCodes:
                      checked === true
                        ? [...current.internalRevisionReasonCodes, reason.code]
                        : current.internalRevisionReasonCodes.filter(
                            (code) => code !== reason.code,
                          ),
                  }))
                }
              />
              {reason.labelKey ? t(reason.labelKey) : reason.name}
            </label>
          ))}
        </div>
      </fieldset>
      <Button
        disabled={busy}
        onClick={() =>
          void run(async () => {
            const response = await adminApi.updateKpiSettings({
              quantitativeSharePercent: toNumber(draft.quantitativeSharePercent),
              scoreFloor: toNumber(draft.scoreFloor),
              scoreCap: toNumber(draft.scoreCap),
              lockDayOfMonth: toNumber(draft.lockDayOfMonth),
              complaintDays: toNumber(draft.complaintDays),
              autoCalculationEnabled: draft.autoCalculationEnabled,
              requireQuantitativeData: draft.requireQuantitativeData,
              internalRevisionReasonCodes: draft.internalRevisionReasonCodes,
              paymentRunCutoffDay: draft.paymentRunCutoffDay,
              paymentRunPayDay: draft.paymentRunPayDay,
              paymentRunCutoffHour: Number(draft.paymentRunCutoffHour),
              rowVersion: settings.rowVersion,
            });
            onSaved(response.data);
          })
        }
      >
        <Save className="mr-2 h-4 w-4" />
        {t("kpi.config.settings.save")}
      </Button>
    </section>
  );
};

/** Leaves room between neighbours, so an item can be moved without renumbering the rest. */
const nextOrder = (items: { sortOrder: number }[]) =>
  Math.max(0, ...items.map((item) => item.sortOrder)) + 10;

const PositionsTab = ({
  configuration,
  onEdit,
  onSaved,
}: {
  configuration: KpiConfigurationResponse;
  onEdit: (item: SaveKpiCatalogueItemRequest) => void;
  onSaved: (position: KpiPositionResponse) => void;
}) => {
  const { t, lang } = useI18n();
  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);
  const [search, setSearch] = useState("");
  const rolesOf = (position: KpiPositionResponse) =>
    position.roleCodes
      .map((code) => {
        const role = configuration.roles.find((item) => item.code === code);
        return role?.labelKey ? t(role.labelKey) : (role?.name ?? code);
      })
      .join(", ");
  const query = search.trim().toLocaleLowerCase(lang);
  const shown = configuration.positions.filter(
    (position) =>
      !query ||
      `${t(position.nameKey)} ${rolesOf(position)}`.toLocaleLowerCase(lang).includes(query),
  );
  const mappedTo = useMemo(
    () =>
      new Map(
        configuration.positions.flatMap((position) =>
          position.roleCodes.map((code) => [code, position] as const),
        ),
      ),
    [configuration.positions],
  );

  return (
    <div className="space-y-3">
      <p className="max-w-3xl text-sm text-muted-foreground">{t("kpi.config.positions.help")}</p>
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border/80 bg-card p-3.5 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]">
        <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            type="search"
            aria-label={t("kpi.config.positions.search")}
            placeholder={t("kpi.config.positions.search")}
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            className="pl-9"
          />
        </div>
        <Button
          variant="outline"
          onClick={() =>
            onEdit({
              kind: "Position",
              sortOrder: nextOrder(configuration.positions),
              names: { vi: "" },
            })
          }
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("kpi.config.catalogue.addPosition")}
        </Button>
      </div>
      {shown.length === 0 && <PageNoMatches onClear={() => setSearch("")} />}
      <Accordion type="single" collapsible className="space-y-2.5">
        {shown.map((position) => {
          const readiness = readinessOf(position);
          const leftAccent = !position.isActive
            ? "border-l-slate-300"
            : readiness.ready
              ? "border-l-emerald-500"
              : "border-l-amber-400";
          return (
            <AccordionItem
              key={position.id}
              value={String(position.id)}
              className={`rounded-xl border border-border/80 border-l-[3px] ${leftAccent} bg-card px-4 shadow-[0_1px_4px_-1px_rgba(15,23,42,0.04)] transition-shadow hover:shadow-[0_3px_12px_-3px_rgba(15,23,42,0.08)]`}
            >
              <AccordionTrigger className="py-4 text-left hover:no-underline">
                <span className="flex min-w-0 flex-1 flex-wrap items-center gap-x-3 gap-y-1">
                  <span className="font-semibold">{t(position.nameKey)}</span>
                  {!position.isActive ? (
                    <Badge
                      variant="outline"
                      className="border-input bg-muted text-muted-foreground"
                    >
                      {t("kpi.config.positions.inactive")}
                    </Badge>
                  ) : (
                    <Badge
                      variant="outline"
                      className={
                        readiness.ready
                          ? "border-success/30 bg-success-soft text-success-strong"
                          : "border-warning/40 bg-warning-soft text-warning-strong"
                      }
                    >
                      {readiness.ready ? (
                        <CheckCircle2 className="mr-1 h-3 w-3" />
                      ) : (
                        <AlertTriangle className="mr-1 h-3 w-3" />
                      )}
                      {t(
                        readiness.ready
                          ? "kpi.guide.config.ready"
                          : "kpi.guide.config.needsAttention",
                      )}
                    </Badge>
                  )}
                  <span className="w-full text-xs font-normal text-muted-foreground sm:w-auto">
                    {t("kpi.guide.config.readiness", {
                      weight: number.format(readiness.weight * 100),
                      missing: readiness.missingTargets,
                    })}
                    {" · "}
                    {position.roleCodes.length === 0
                      ? t("kpi.config.positions.noRoles")
                      : rolesOf(position)}
                  </span>
                </span>
              </AccordionTrigger>
              <AccordionContent className="pb-4">
                <PositionEditor
                  key={position.rowVersion}
                  position={position}
                  configuration={configuration}
                  mappedTo={mappedTo}
                  onEdit={onEdit}
                  onSaved={onSaved}
                />
              </AccordionContent>
            </AccordionItem>
          );
        })}
      </Accordion>
    </div>
  );
};

interface IndicatorDraft {
  weight: string;
  targetValue: string;
  zeroScoreValue: string;
  minimumAcceptableScore: string;
  targetDirection: KpiTargetDirection;
  isActive: boolean;
}

const draftOf = (item: KpiDefinitionResponse): IndicatorDraft => ({
  weight: String(percent(item.weight)),
  targetValue: item.targetValue?.toString() ?? "",
  zeroScoreValue: item.zeroScoreValue?.toString() ?? "",
  minimumAcceptableScore: item.minimumAcceptableScore?.toString() ?? "",
  targetDirection: item.targetDirection,
  isActive: item.isActive,
});

const PositionEditor = ({
  position,
  configuration,
  mappedTo,
  onEdit,
  onSaved,
}: {
  position: KpiPositionResponse;
  configuration: KpiConfigurationResponse;
  mappedTo: Map<string, KpiPositionResponse>;
  onEdit: (item: SaveKpiCatalogueItemRequest) => void;
  onSaved: (position: KpiPositionResponse) => void;
}) => {
  const { t, lang } = useI18n();
  const { busy, run, errorAt } = useSave();
  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);
  const [isActive, setIsActive] = useState(position.isActive);
  const [share, setShare] = useState(position.quantitativeSharePercent?.toString() ?? "");
  const [roles, setRoles] = useState(position.roleCodes);
  // Only what was typed is kept here, so an indicator added or renamed meanwhile shows up.
  const [changes, setChanges] = useState<Record<number, Partial<IndicatorDraft>>>({});
  const indicators = position.indicators.map((item) => ({
    ...item,
    ...draftOf(item),
    ...changes[item.id],
  }));
  const activeWeight = indicators
    .filter((item) => item.isActive)
    .reduce((sum, item) => sum + (Number(item.weight) || 0), 0);
  const update = (id: number, change: Partial<IndicatorDraft>) =>
    setChanges((current) => ({ ...current, [id]: { ...current[id], ...change } }));
  const roleName = (code: string) => {
    const role = configuration.roles.find((item) => item.code === code);
    return role?.labelKey ? t(role.labelKey) : (role?.name ?? code);
  };

  const save = () =>
    run(async () => {
      const response = await adminApi.updateKpiPosition(position.id, {
        isActive,
        quantitativeSharePercent: toNumber(share),
        roleCodes: roles,
        indicators: indicators.map((item) => ({
          id: item.id,
          weight: item.weight.trim() === "" ? null : Number(item.weight) / 100,
          targetValue: toNumber(item.targetValue),
          zeroScoreValue:
            item.targetDirection === "LowerIsBetter" ? toNumber(item.zeroScoreValue) : null,
          minimumAcceptableScore: toNumber(item.minimumAcceptableScore),
          targetDirection: item.targetDirection,
          isActive: item.isActive,
          rowVersion: item.rowVersion,
        })),
        rowVersion: position.rowVersion,
      });
      onSaved(response.data);
    });

  return (
    <div className="space-y-4">
      <div className="grid gap-4 md:grid-cols-2">
        <FieldScope className="flex items-start gap-3">
          <Switch checked={isActive} onCheckedChange={setIsActive} />
          <div>
            <Label>{t("kpi.config.positions.active")}</Label>
            <p className="text-xs text-muted-foreground">{t("kpi.config.positions.activeHelp")}</p>
          </div>
        </FieldScope>
        <FieldScope>
          <Label>{t("kpi.config.positions.share")}</Label>
          <Input
            type="number"
            inputMode="numeric"
            min={0}
            max={100}
            placeholder={t("kpi.config.positions.shareDefault", {
              share: configuration.settings.quantitativeSharePercent,
            })}
            value={share}
            onChange={(event) => setShare(event.target.value)}
          />
          <p className="text-xs text-muted-foreground">{t("kpi.config.positions.shareHelp")}</p>
          {errorAt("quantitativeSharePercent")}
        </FieldScope>
      </div>

      <fieldset className="space-y-2">
        <legend className="text-sm font-medium">{t("kpi.config.positions.roles")}</legend>
        <p className="text-xs text-muted-foreground">{t("kpi.config.positions.rolesHelp")}</p>
        {errorAt("roleCodes")}
        <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
          {configuration.roles.map((role) => {
            const elsewhere = mappedTo.get(role.code);
            const taken = elsewhere !== undefined && elsewhere.id !== position.id;
            const id = `kpi-role-${position.id}-${role.code}`;
            return (
              <div key={role.code} className="flex items-start gap-2 text-sm">
                <Checkbox
                  id={id}
                  disabled={taken}
                  checked={roles.includes(role.code)}
                  onCheckedChange={(checked) =>
                    setRoles((current) =>
                      checked === true
                        ? [...current, role.code]
                        : current.filter((code) => code !== role.code),
                    )
                  }
                />
                <label htmlFor={id} className={taken ? "text-muted-foreground" : undefined}>
                  {roleName(role.code)}
                  {taken && (
                    <span className="block text-xs">
                      {t("kpi.config.positions.roleTaken", { position: t(elsewhere.nameKey) })}
                    </span>
                  )}
                </label>
              </div>
            );
          })}
        </div>
      </fieldset>

      <div className="flex flex-wrap gap-2">
        <Button
          variant="outline"
          size="sm"
          onClick={() =>
            onEdit({
              kind: "Position",
              id: position.id,
              sortOrder: position.sortOrder,
              names: position.names,
              rowVersion: position.rowVersion,
            })
          }
        >
          <Pencil className="mr-2 h-4 w-4" />
          {t("kpi.config.catalogue.editPosition")}
        </Button>
        <Button
          variant="outline"
          size="sm"
          onClick={() =>
            onEdit({
              kind: "Indicator",
              positionId: position.id,
              sortOrder: nextOrder(position.indicators),
              names: { vi: "" },
            })
          }
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("kpi.config.catalogue.addIndicator")}
        </Button>
      </div>
      <div className="overflow-x-auto">
        <table className="w-full min-w-[960px] text-sm">
          <thead>
            <tr className="border-b text-left text-xs font-medium text-muted-foreground">
              <th className="px-2 py-2">{t("kpi.metric")}</th>
              <th className="px-2 py-2">{t("kpi.config.weightPercent")}</th>
              <th className="px-2 py-2">{t("kpi.direction")}</th>
              <th className="px-2 py-2">{t("kpi.target")}</th>
              <th className="px-2 py-2">{t("kpi.config.zeroScoreValue")}</th>
              <th className="px-2 py-2">{t("kpi.threshold")}</th>
              <th className="px-2 py-2">{t("kpi.active")}</th>
            </tr>
          </thead>
          <tbody>
            {indicators.map((item) => {
              const label = t(item.nameKey);
              return (
                <tr key={item.id} className="border-b align-top last:border-b-0">
                  <td className="px-2 py-2">
                    <span className="font-medium">{label}</span>
                    <Button
                      variant="ghost"
                      size="icon"
                      className="ml-1 h-7 w-7"
                      aria-label={`${label}: ${t("kpi.config.catalogue.editIndicator")}`}
                      onClick={() =>
                        onEdit({
                          kind: "Indicator",
                          id: item.id,
                          sortOrder: item.sortOrder,
                          names: item.names,
                          rowVersion: item.rowVersion,
                        })
                      }
                    >
                      <Pencil className="h-3.5 w-3.5" />
                    </Button>
                    <div className="text-xs text-muted-foreground">
                      {item.sourceModule} · {t(`kpi.unitName.${item.unit}`)} · v{item.version}
                    </div>
                    {!item.hasSource && (
                      <Badge
                        variant="outline"
                        className="mt-1 border-input bg-muted text-muted-foreground"
                      >
                        {t("kpi.scoreStatus.SourceUnavailable")}
                      </Badge>
                    )}
                  </td>
                  <td className="px-2 py-2">
                    <Input
                      aria-label={`${label}: ${t("kpi.config.weightPercent")}`}
                      className="w-20"
                      type="number"
                      inputMode="decimal"
                      min={0}
                      max={100}
                      value={item.weight}
                      onChange={(event) => update(item.id, { weight: event.target.value })}
                    />
                    {errorAt(`indicators[${item.code}].weight`)}
                  </td>
                  <td className="px-2 py-2">
                    <Select
                      value={item.targetDirection}
                      onValueChange={(value) =>
                        update(item.id, { targetDirection: value as KpiTargetDirection })
                      }
                    >
                      <SelectTrigger
                        aria-label={`${label}: ${t("kpi.direction")}`}
                        className="w-40"
                      >
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="HigherIsBetter">
                          {t("kpi.direction.HigherIsBetter")}
                        </SelectItem>
                        <SelectItem value="LowerIsBetter">
                          {t("kpi.direction.LowerIsBetter")}
                        </SelectItem>
                      </SelectContent>
                    </Select>
                  </td>
                  <td className="px-2 py-2">
                    {item.unit === "Money" ? (
                      <MoneyInput
                        aria-label={`${label}: ${t("kpi.target")}`}
                        className="w-40"
                        placeholder={t("kpi.config.targetPlaceholder")}
                        value={toNumber(item.targetValue) ?? 0}
                        onChange={(value) =>
                          update(item.id, { targetValue: value ? String(value) : "" })
                        }
                      />
                    ) : (
                      <Input
                        aria-label={`${label}: ${t("kpi.target")}`}
                        className="w-40"
                        type="number"
                        inputMode="decimal"
                        min={0}
                        placeholder={t("kpi.config.targetPlaceholder")}
                        value={item.targetValue}
                        onChange={(event) => update(item.id, { targetValue: event.target.value })}
                      />
                    )}
                    {errorAt(`indicators[${item.code}].targetValue`)}
                  </td>
                  <td className="px-2 py-2">
                    {item.targetDirection === "LowerIsBetter" ? (
                      <Input
                        aria-label={`${label}: ${t("kpi.config.zeroScoreValue")}`}
                        className="w-28"
                        type="number"
                        inputMode="decimal"
                        min={0}
                        placeholder={
                          toNumber(item.targetValue)
                            ? number.format(Number(item.targetValue) * 2)
                            : ""
                        }
                        value={item.zeroScoreValue}
                        onChange={(event) =>
                          update(item.id, { zeroScoreValue: event.target.value })
                        }
                      />
                    ) : (
                      <span className="text-muted-foreground">—</span>
                    )}
                    {errorAt(`indicators[${item.code}].zeroScoreValue`)}
                  </td>
                  <td className="px-2 py-2">
                    <Input
                      aria-label={`${label}: ${t("kpi.threshold")}`}
                      className="w-20"
                      type="number"
                      inputMode="decimal"
                      min={0}
                      max={100}
                      value={item.minimumAcceptableScore}
                      onChange={(event) =>
                        update(item.id, { minimumAcceptableScore: event.target.value })
                      }
                    />
                    {errorAt(`indicators[${item.code}].minimumAcceptableScore`)}
                  </td>
                  <td className="px-2 py-2">
                    <Checkbox
                      aria-label={`${label}: ${t("kpi.active")}`}
                      checked={item.isActive}
                      onCheckedChange={(value) => update(item.id, { isActive: value === true })}
                    />
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <p className="text-xs text-muted-foreground">{t("kpi.config.scoringHelp")}</p>
      <div className="flex flex-wrap items-center gap-3">
        <Button onClick={() => void save()} disabled={busy}>
          <Save className="mr-2 h-4 w-4" />
          {t("kpi.config.positions.save")}
        </Button>
        <span
          className={
            Math.abs(activeWeight - 100) <= 0.01
              ? "text-sm text-muted-foreground"
              : "text-sm text-destructive"
          }
        >
          {t("kpi.config.weightTotal", { weight: number.format(activeWeight) })}
        </span>
      </div>
    </div>
  );
};

const CriteriaTab = ({
  criteria,
  onEdit,
  onSaved,
}: {
  criteria: KpiManagerCriterionResponse[];
  onEdit: (item: SaveKpiCatalogueItemRequest) => void;
  onSaved: (criteria: KpiManagerCriterionResponse[]) => void;
}) => {
  const { t, lang } = useI18n();
  const { busy, run } = useSave();
  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);
  const [changes, setChanges] = useState<
    Record<number, { weightPercent?: string; isActive?: boolean }>
  >({});
  const drafts = criteria.map((item) => ({
    ...item,
    weightPercent: String(percent(item.weight)),
    ...changes[item.id],
  }));
  const update = (id: number, change: { weightPercent?: string; isActive?: boolean }) =>
    setChanges((current) => ({ ...current, [id]: { ...current[id], ...change } }));
  const total = drafts
    .filter((item) => item.isActive)
    .reduce((sum, item) => sum + (Number(item.weightPercent) || 0), 0);

  return (
    <section className="max-w-3xl space-y-4 rounded-xl border border-border/80 border-t-[3px] border-t-indigo-600 bg-card p-5 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <p className="max-w-xl text-sm text-muted-foreground">{t("kpi.config.criteria.intro")}</p>
        <Button
          variant="outline"
          onClick={() =>
            onEdit({ kind: "Criterion", sortOrder: nextOrder(criteria), names: { vi: "" } })
          }
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("kpi.config.catalogue.addCriterion")}
        </Button>
      </div>
      <div className="divide-y rounded-md border">
        {/* Column names show once; each field keeps its own label for screen readers. */}
        <div className="hidden grid-cols-[1fr_8rem_6rem] gap-3 bg-muted/40 px-3 py-2 text-sm text-muted-foreground sm:grid">
          <span>{t("kpi.config.criteria.column")}</span>
          <span>{t("kpi.config.weightPercent")}</span>
          <span>{t("kpi.active")}</span>
        </div>
        {drafts.map((item) => (
          <div
            key={item.id}
            className="grid items-center gap-3 px-3 py-2 sm:grid-cols-[1fr_8rem_6rem]"
          >
            <p className="flex items-center gap-1 text-sm font-medium">
              {t(item.nameKey)}
              <Button
                variant="ghost"
                size="icon"
                className="h-7 w-7"
                aria-label={`${t(item.nameKey)}: ${t("kpi.config.catalogue.editCriterion")}`}
                onClick={() =>
                  onEdit({
                    kind: "Criterion",
                    id: item.id,
                    sortOrder: item.sortOrder,
                    names: item.names,
                    rowVersion: item.rowVersion,
                  })
                }
              >
                <Pencil className="h-3.5 w-3.5" />
              </Button>
            </p>
            <FieldScope className="space-y-1">
              <Label className="sm:sr-only">
                {t(item.nameKey)}: {t("kpi.config.weightPercent")}
              </Label>
              <Input
                type="number"
                inputMode="decimal"
                min={0}
                max={100}
                value={item.weightPercent}
                onChange={(event) => update(item.id, { weightPercent: event.target.value })}
              />
            </FieldScope>
            <label className="flex items-center gap-2 text-sm">
              <Checkbox
                checked={item.isActive}
                onCheckedChange={(value) => update(item.id, { isActive: value === true })}
                aria-label={`${t(item.nameKey)}: ${t("kpi.active")}`}
              />
              <span className="sm:sr-only">{t("kpi.active")}</span>
            </label>
          </div>
        ))}
      </div>
      <div className="flex flex-wrap items-center gap-3">
        <Button
          disabled={busy}
          onClick={() =>
            void run(async () => {
              const response = await adminApi.updateKpiManagerCriteria({
                criteria: drafts.map((item) => ({
                  id: item.id,
                  weight: (Number(item.weightPercent) || 0) / 100,
                  isActive: item.isActive,
                  rowVersion: item.rowVersion,
                })),
              });
              onSaved(response.data);
              setChanges({});
            })
          }
        >
          <Save className="mr-2 h-4 w-4" />
          {t("kpi.config.criteria.save")}
        </Button>
        <span
          className={
            Math.abs(total - 100) <= 0.01
              ? "text-sm text-muted-foreground"
              : "text-sm text-destructive"
          }
        >
          {t("kpi.config.weightTotal", { weight: number.format(total) })}
        </span>
      </div>
    </section>
  );
};

export default KpiConfiguration;
