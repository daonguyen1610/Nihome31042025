import { useCallback, useEffect, useMemo, useState } from "react";
import { AlertTriangle, CheckCircle2, Save } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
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
import {
  adminApi,
  type KpiConfigurationResponse,
  type KpiDefinitionResponse,
  type KpiManagerCriterionResponse,
  type KpiOptionResponse,
  type KpiPositionResponse,
  type KpiSettingsResponse,
  type KpiTargetDirection,
} from "@/services/adminApi";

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

const KpiConfiguration = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const [configuration, setConfiguration] = useState<KpiConfigurationResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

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
        <header>
          <h1 className="text-2xl font-semibold">{t("kpi.definition.title")}</h1>
          <p className="mt-1 max-w-3xl text-sm text-muted-foreground">{t("kpi.config.subtitle")}</p>
        </header>
        <Tabs defaultValue="positions">
          <TabsList>
            <TabsTrigger value="positions">{t("kpi.config.tab.positions")}</TabsTrigger>
            <TabsTrigger value="settings">{t("kpi.config.tab.settings")}</TabsTrigger>
            <TabsTrigger value="criteria">{t("kpi.config.tab.criteria")}</TabsTrigger>
          </TabsList>
          <TabsContent value="positions" className="mt-4">
            <PositionsTab
              configuration={configuration}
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
          </TabsContent>
          <TabsContent value="settings" className="mt-4">
            <SettingsTab
              settings={configuration.settings}
              revisionReasons={configuration.revisionReasons}
              onSaved={(settings) =>
                setConfiguration((current) => (current ? { ...current, settings } : current))
              }
            />
          </TabsContent>
          <TabsContent value="criteria" className="mt-4">
            <CriteriaTab
              criteria={configuration.criteria}
              onSaved={(criteria) =>
                setConfiguration((current) => (current ? { ...current, criteria } : current))
              }
            />
          </TabsContent>
        </Tabs>
      </div>
    </AdminLayout>
  );
};

const useSave = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [busy, setBusy] = useState(false);
  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    try {
      await action();
      toast({ title: t("kpi.config.saved") });
    } catch (reason) {
      toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };
  return { busy, run };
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
  const { busy, run } = useSave();
  const [draft, setDraft] = useState({
    quantitativeSharePercent: String(settings.quantitativeSharePercent),
    scoreFloor: String(settings.scoreFloor),
    scoreCap: String(settings.scoreCap),
    lockDayOfMonth: String(settings.lockDayOfMonth),
    autoCalculationEnabled: settings.autoCalculationEnabled,
    requireQuantitativeData: settings.requireQuantitativeData,
    internalRevisionReasonCodes: settings.internalRevisionReasonCodes,
    paymentRunCutoffDay: settings.paymentRunCutoffDay,
    paymentRunPayDay: settings.paymentRunPayDay,
  });
  const field = (
    name: "quantitativeSharePercent" | "scoreFloor" | "scoreCap" | "lockDayOfMonth",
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
    </FieldScope>
  );

  return (
    <section className="max-w-3xl space-y-4 rounded-2xl border p-4">
      <div className="grid gap-4 sm:grid-cols-2">
        {field("quantitativeSharePercent", t("kpi.config.settings.quantitativeShareHelp"))}
        {field("lockDayOfMonth", t("kpi.config.settings.lockDayHelp"))}
        {field("scoreFloor", t("kpi.config.settings.scoreFloorHelp"))}
        {field("scoreCap", t("kpi.config.settings.scoreCapHelp"))}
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
              quantitativeSharePercent: Number(draft.quantitativeSharePercent),
              scoreFloor: Number(draft.scoreFloor),
              scoreCap: Number(draft.scoreCap),
              lockDayOfMonth: Number(draft.lockDayOfMonth),
              autoCalculationEnabled: draft.autoCalculationEnabled,
              requireQuantitativeData: draft.requireQuantitativeData,
              internalRevisionReasonCodes: draft.internalRevisionReasonCodes,
              paymentRunCutoffDay: draft.paymentRunCutoffDay,
              paymentRunPayDay: draft.paymentRunPayDay,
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

const PositionsTab = ({
  configuration,
  onSaved,
}: {
  configuration: KpiConfigurationResponse;
  onSaved: (position: KpiPositionResponse) => void;
}) => {
  const { t, lang } = useI18n();
  const number = useMemo(() => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }), [lang]);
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
      <p className="text-sm text-muted-foreground">{t("kpi.config.positions.help")}</p>
      <Accordion type="multiple" className="space-y-3">
        {configuration.positions.map((position) => {
          const readiness = readinessOf(position);
          return (
            <AccordionItem
              key={position.id}
              value={String(position.id)}
              className="rounded-2xl border px-4"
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
                      : position.roleCodes
                          .map((code) => {
                            const role = configuration.roles.find((item) => item.code === code);
                            return role?.labelKey ? t(role.labelKey) : (role?.name ?? code);
                          })
                          .join(", ")}
                  </span>
                </span>
              </AccordionTrigger>
              <AccordionContent className="pb-4">
                <PositionEditor
                  key={position.rowVersion}
                  position={position}
                  configuration={configuration}
                  mappedTo={mappedTo}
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

type IndicatorDraft = Omit<
  KpiDefinitionResponse,
  "weight" | "targetValue" | "zeroScoreValue" | "minimumAcceptableScore"
> & {
  weight: string;
  targetValue: string;
  zeroScoreValue: string;
  minimumAcceptableScore: string;
};

const PositionEditor = ({
  position,
  configuration,
  mappedTo,
  onSaved,
}: {
  position: KpiPositionResponse;
  configuration: KpiConfigurationResponse;
  mappedTo: Map<string, KpiPositionResponse>;
  onSaved: (position: KpiPositionResponse) => void;
}) => {
  const { t, lang } = useI18n();
  const { busy, run } = useSave();
  const number = useMemo(() => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }), [lang]);
  const [isActive, setIsActive] = useState(position.isActive);
  const [share, setShare] = useState(position.quantitativeSharePercent?.toString() ?? "");
  const [evaluator, setEvaluator] = useState(position.evaluatorRoleCode);
  const [roles, setRoles] = useState(position.roleCodes);
  const [indicators, setIndicators] = useState<IndicatorDraft[]>(
    position.indicators.map((item) => ({
      ...item,
      weight: String(percent(item.weight)),
      targetValue: item.targetValue?.toString() ?? "",
      zeroScoreValue: item.zeroScoreValue?.toString() ?? "",
      minimumAcceptableScore: item.minimumAcceptableScore?.toString() ?? "",
    })),
  );
  const activeWeight = indicators
    .filter((item) => item.isActive)
    .reduce((sum, item) => sum + (Number(item.weight) || 0), 0);
  const update = (id: number, change: Partial<IndicatorDraft>) =>
    setIndicators((current) =>
      current.map((item) => (item.id === id ? { ...item, ...change } : item)),
    );
  const roleName = (code: string) => {
    const role = configuration.roles.find((item) => item.code === code);
    return role?.labelKey ? t(role.labelKey) : (role?.name ?? code);
  };

  const save = () =>
    run(async () => {
      const response = await adminApi.updateKpiPosition(position.id, {
        isActive,
        quantitativeSharePercent: toNumber(share),
        evaluatorRoleCode: evaluator,
        roleCodes: roles,
        indicators: indicators.map((item) => ({
          id: item.id,
          weight: (Number(item.weight) || 0) / 100,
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
      <div className="grid gap-4 md:grid-cols-3">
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
        </FieldScope>
        <FieldScope>
          <Label>{t("kpi.config.positions.evaluator")}</Label>
          <Select value={evaluator} onValueChange={setEvaluator}>
            <SelectTrigger>
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {configuration.roles.map((role) => (
                <SelectItem key={role.code} value={role.code}>
                  {roleName(role.code)}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <p className="text-xs text-muted-foreground">{t("kpi.config.positions.evaluatorHelp")}</p>
        </FieldScope>
      </div>

      <fieldset className="space-y-2">
        <legend className="text-sm font-medium">{t("kpi.config.positions.roles")}</legend>
        <p className="text-xs text-muted-foreground">{t("kpi.config.positions.rolesHelp")}</p>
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
  onSaved,
}: {
  criteria: KpiManagerCriterionResponse[];
  onSaved: (criteria: KpiManagerCriterionResponse[]) => void;
}) => {
  const { t, lang } = useI18n();
  const { busy, run } = useSave();
  const number = useMemo(() => new Intl.NumberFormat(lang, { maximumFractionDigits: 2 }), [lang]);
  const [drafts, setDrafts] = useState(
    criteria.map((item) => ({ ...item, weightPercent: String(percent(item.weight)) })),
  );
  const total = drafts
    .filter((item) => item.isActive)
    .reduce((sum, item) => sum + (Number(item.weightPercent) || 0), 0);

  return (
    <section className="max-w-3xl space-y-4 rounded-2xl border p-4">
      <p className="text-sm text-muted-foreground">{t("kpi.config.criteria.help")}</p>
      <div className="space-y-3">
        {drafts.map((item) => (
          <div key={item.id} className="grid items-end gap-3 sm:grid-cols-[1fr_8rem_auto]">
            <p className="text-sm font-medium sm:pb-2">{t(item.nameKey)}</p>
            <FieldScope>
              <Label>{t("kpi.config.weightPercent")}</Label>
              <Input
                type="number"
                inputMode="decimal"
                min={0}
                max={100}
                value={item.weightPercent}
                onChange={(event) =>
                  setDrafts((current) =>
                    current.map((row) =>
                      row.id === item.id ? { ...row, weightPercent: event.target.value } : row,
                    ),
                  )
                }
              />
            </FieldScope>
            <label className="flex items-center gap-2 pb-2 text-sm">
              <Checkbox
                checked={item.isActive}
                onCheckedChange={(value) =>
                  setDrafts((current) =>
                    current.map((row) =>
                      row.id === item.id ? { ...row, isActive: value === true } : row,
                    ),
                  )
                }
              />
              {t("kpi.active")}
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
              setDrafts(
                response.data.map((row) => ({
                  ...row,
                  weightPercent: String(percent(row.weight)),
                })),
              );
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
