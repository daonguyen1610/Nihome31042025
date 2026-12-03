import { useState } from "react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { TRANSLATIONS_CHANGED_EVENT, useI18n, type Lang } from "@/lib/i18n";
import {
  adminApi,
  type KpiConfigurationResponse,
  type KpiMetricResponse,
  type SaveKpiCatalogueItemRequest,
} from "@/services/adminApi";

const LANGUAGES: Lang[] = ["vi", "en", "zh", "ja"];

/** Names, order and, for a new indicator, the calculation of one KPI catalogue item. */
export const KpiCatalogueDialog = ({
  item,
  metrics,
  onSaved,
  onClose,
}: {
  item: SaveKpiCatalogueItemRequest;
  metrics: KpiMetricResponse[];
  onSaved: (configuration: KpiConfigurationResponse) => void;
  onClose: () => void;
}) => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [names, setNames] = useState(item.names);
  const [sortOrder, setSortOrder] = useState(String(item.sortOrder));
  const [metricCode, setMetricCode] = useState(item.metricCode ?? "");
  const [busy, setBusy] = useState(false);
  const needsMetric = item.kind === "Indicator" && !item.id;
  const valid =
    (names.vi ?? "").trim().length >= 2 && sortOrder.trim() !== "" && (!needsMetric || metricCode);

  const save = async () => {
    setBusy(true);
    try {
      const response = await adminApi.saveKpiCatalogueItem({
        ...item,
        names,
        sortOrder: Number(sortOrder),
        metricCode: needsMetric ? metricCode : null,
      });
      window.dispatchEvent(new Event(TRANSLATIONS_CHANGED_EVENT));
      onSaved(response.data);
      toast({ title: t("kpi.config.saved") });
      onClose();
    } catch (reason) {
      toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>
            {t(`kpi.config.catalogue.${item.id ? "edit" : "add"}${item.kind}`)}
          </DialogTitle>
          <DialogDescription>
            {t(item.id ? "kpi.config.catalogue.editHelp" : "kpi.config.catalogue.addHelp")}
          </DialogDescription>
        </DialogHeader>
        <form
          className="space-y-4"
          onSubmit={(event) => {
            event.preventDefault();
            void save();
          }}
        >
          {needsMetric && (
            <FieldScope>
              <Label>{t("kpi.config.catalogue.metric")}</Label>
              <SearchableSelect
                value={metricCode}
                onChange={setMetricCode}
                ariaLabel={t("kpi.config.catalogue.metric")}
                options={metrics.map((metric) => ({
                  value: metric.code,
                  label: t(`kpi.metricName.${metric.code}`),
                  hint: `${metric.sourceModule} · ${t(`kpi.unitName.${metric.unit}`)}`,
                }))}
              />
            </FieldScope>
          )}
          {LANGUAGES.map((language) => (
            <FieldScope key={language}>
              <Label>{t(`adminRbac.groups.language.${language}`)}</Label>
              <Input
                maxLength={100}
                required={language === "vi"}
                placeholder={language === "vi" ? undefined : names.vi}
                value={names[language] ?? ""}
                onChange={(event) =>
                  setNames((current) => ({ ...current, [language]: event.target.value }))
                }
              />
            </FieldScope>
          ))}
          <FieldScope>
            <Label>{t("adminRbac.groups.sortOrder")}</Label>
            <Input
              type="number"
              inputMode="numeric"
              min={0}
              max={9999}
              value={sortOrder}
              onChange={(event) => setSortOrder(event.target.value)}
            />
          </FieldScope>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={!valid || busy}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};
