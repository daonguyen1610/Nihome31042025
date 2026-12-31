import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useRef, useState } from "react";
import { AlertCircle, Loader2 } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import QuoteCatalogEmptyState from "@/components/admin/QuoteCatalogEmptyState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { formatNumber } from "@/lib/displaySettings";
import { buildCatalogSetupLink, quoteReturnTarget } from "@/lib/quoteCatalogSetup";
import { roundQuoteMoney } from "@/lib/quoteTotals";
import {
  adminApi,
  type MaterialRateCatalogResponse,
  type MaterialRateRevisionResponse,
} from "@/services/adminApi";

type RateField =
  "materialRateCatalogId" | "pricingEffectiveDate" | "unitPricePerSqm" | "rateOverrideReason";

interface QuoteRateFieldsProps {
  catalogId?: number | null;
  pricingDate?: string | null;
  unitPrice?: number | null;
  overrideReason?: string | null;
  rateSource?: "Catalog" | "Override" | "CatalogReference";
  /** Currency the applied rate is stored in when no catalog revision is resolved yet. */
  currency?: string | null;
  canOverride: boolean;
  disabled?: boolean;
  /** What Save found wrong, shown beside each control. */
  errors?: Partial<Record<RateField, string>>;
  onChange: (patch: {
    materialRateCatalogId?: number | null;
    pricingEffectiveDate?: string | null;
    unitPricePerSqm?: number | null;
    rateOverrideReason?: string | null;
  }) => void;
  onEffectiveRevisionChange?: (revision: MaterialRateRevisionResponse | null) => void;
}

const QuoteRateFields = ({
  catalogId,
  pricingDate,
  unitPrice,
  overrideReason,
  rateSource = "Catalog",
  currency,
  canOverride,
  disabled = false,
  errors = {},
  onChange,
  onEffectiveRevisionChange,
}: QuoteRateFieldsProps) => {
  const uiError = useUiError();
  const { t } = useI18n();
  const { has } = usePermissions();
  const { pathname, search } = useLocation();
  const [catalogs, setCatalogs] = useState<MaterialRateCatalogResponse[]>([]);
  const [catalogsLoaded, setCatalogsLoaded] = useState(false);
  const [revision, setRevision] = useState<MaterialRateRevisionResponse | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const lastResolvedKey = useRef<string | null>(null);
  const onChangeRef = useRef(onChange);
  const onEffectiveRevisionChangeRef = useRef(onEffectiveRevisionChange);

  useEffect(() => {
    onChangeRef.current = onChange;
    onEffectiveRevisionChangeRef.current = onEffectiveRevisionChange;
  }, [onChange, onEffectiveRevisionChange]);

  useEffect(() => {
    let cancelled = false;
    void adminApi
      .listMaterialRateCatalogs(undefined, false, "InvestmentRate")
      .then(({ data }) => {
        if (cancelled) return;
        setCatalogs(data);
        setCatalogsLoaded(true);
      })
      .catch((err) => {
        if (!cancelled) setError(uiError(err));
      });
    return () => {
      cancelled = true;
    };
  }, [uiError]);

  useEffect(() => {
    if (!catalogId || !pricingDate) {
      setRevision(null);
      setError(null);
      onEffectiveRevisionChangeRef.current?.(null);
      lastResolvedKey.current = null;
      return;
    }
    const key = `${catalogId}:${pricingDate}`;
    let cancelled = false;
    setLoading(true);
    setError(null);
    void adminApi
      .getEffectiveMaterialRateRevision(catalogId, pricingDate)
      .then(({ data }) => {
        if (cancelled) return;
        const quoteRate = roundQuoteMoney(Number(data.totalRatePerSqm));
        const quoteRevision = { ...data, totalRatePerSqm: String(quoteRate) };
        const selectionChanged =
          lastResolvedKey.current !== null && lastResolvedKey.current !== key;
        lastResolvedKey.current = key;
        setRevision(quoteRevision);
        onEffectiveRevisionChangeRef.current?.(quoteRevision);
        if (!canOverride || unitPrice == null || (selectionChanged && rateSource !== "Override")) {
          onChangeRef.current({ unitPricePerSqm: quoteRate, rateOverrideReason: null });
        }
      })
      .catch((err) => {
        if (cancelled) return;
        setRevision(null);
        onEffectiveRevisionChangeRef.current?.(null);
        setError(t("quotes.validation.noEffectiveRate"));
        if (!canOverride) onChangeRef.current({ unitPricePerSqm: null, rateOverrideReason: null });
        if ((err as { response?: { status?: number } }).response?.status !== 404) {
          setError(uiError(err));
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [canOverride, catalogId, pricingDate, rateSource, t, uiError, unitPrice]);

  const isOverride = Boolean(
    revision &&
    unitPrice != null &&
    unitPrice !== roundQuoteMoney(Number(revision.totalRatePerSqm)),
  );
  // The applied rate is entered in the catalog's currency: that is the currency
  // the quote adopts as its own, so every amount in the quote stays exact.
  const rateCurrency = revision?.currency ?? currency ?? "VND";
  const invalid = (field: RateField) => ({
    "aria-invalid": errors[field] ? true : undefined,
    "aria-describedby": errors[field] ? `quote-error-${field}` : undefined,
  });
  const message = (field: RateField) =>
    errors[field] && (
      <p id={`quote-error-${field}`} role="alert" className="text-sm text-destructive">
        {errors[field]}
      </p>
    );

  return (
    <div className="space-y-3">
      <div className="text-xs leading-relaxed text-muted-foreground">
        {t("quotes.rate.usageHint")}{" "}
        {has(ADMIN_PERMS.materialRates) && (
          <Link
            className="font-medium text-primary underline underline-offset-2"
            to={buildCatalogSetupLink("InvestmentRate", quoteReturnTarget(pathname, search), {
              create: false,
            })}
          >
            {t("quotes.rate.manageCatalogs")}
          </Link>
        )}
      </div>
      {catalogsLoaded && catalogs.length === 0 && (
        <QuoteCatalogEmptyState catalogType="InvestmentRate" />
      )}
      <div className="grid gap-3 sm:grid-cols-2">
        <FieldScope>
          <Label className="text-xs text-muted-foreground">
            {t("quotes.field.materialRateCatalog")} *
          </Label>
          <Select
            disabled={disabled}
            value={catalogId ? String(catalogId) : undefined}
            onValueChange={(value) => {
              setRevision(null);
              onEffectiveRevisionChangeRef.current?.(null);
              onChange({
                materialRateCatalogId: Number(value),
                unitPricePerSqm: null,
                rateOverrideReason: null,
              });
            }}
          >
            <SelectTrigger data-testid="quote-rate-catalog" {...invalid("materialRateCatalogId")}>
              <SelectValue placeholder={t("quotes.rate.selectCatalog")} />
            </SelectTrigger>
            <SelectContent>
              {catalogs.map((catalog) => (
                <SelectItem key={catalog.id} value={String(catalog.id)}>
                  {catalog.code} · {catalog.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          {message("materialRateCatalogId")}
        </FieldScope>
        <FieldScope>
          <Label className="text-xs text-muted-foreground">
            {t("quotes.field.pricingEffectiveDate")} *
          </Label>
          <Input
            type="date"
            data-testid="quote-rate-date"
            disabled={disabled}
            {...invalid("pricingEffectiveDate")}
            value={pricingDate?.slice(0, 10) ?? ""}
            onChange={(event) => {
              setRevision(null);
              onEffectiveRevisionChangeRef.current?.(null);
              onChange({
                pricingEffectiveDate: event.target.value || null,
                unitPricePerSqm: null,
                rateOverrideReason: null,
              });
            }}
          />
          {message("pricingEffectiveDate")}
        </FieldScope>
      </div>

      {loading && (
        <p className="flex items-center gap-2 text-xs text-muted-foreground">
          <Loader2 className="h-3.5 w-3.5 animate-spin" />
          {t("quotes.rate.loading")}
        </p>
      )}
      {error && (
        <p className="flex items-start gap-2 rounded bg-destructive/10 p-2 text-xs text-destructive">
          <AlertCircle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
          {error}
        </p>
      )}
      {revision && (
        <dl className="grid gap-x-6 gap-y-4 text-sm sm:grid-cols-3">
          <div>
            <dt className="text-xs text-muted-foreground">
              {t("quotes.field.materialRateRevision")}
            </dt>
            <dd className="font-medium">V{revision.version}</dd>
          </div>
          <div>
            <dt className="text-xs text-muted-foreground">{t("quotes.field.catalogRate")}</dt>
            <dd className="font-medium">
              {formatNumber(revision.totalRatePerSqm)} {revision.currency}/m²
            </dd>
          </div>
          <div>
            <dt className="text-xs text-muted-foreground">{t("quotes.field.rateSource")}</dt>
            <dd className="font-medium">
              {t(`quotes.rateSource.${isOverride ? "Override" : "Catalog"}`)}
            </dd>
          </div>
        </dl>
      )}

      <FieldScope>
        <Label className="text-xs text-muted-foreground">
          {t("quotes.field.appliedRate")}
          <span className="ml-1 font-normal text-muted-foreground">({rateCurrency})</span> *
        </Label>
        <Input
          type="number"
          inputMode="decimal"
          min={0.01}
          step={0.01}
          data-testid="quote-applied-rate"
          disabled={disabled || !canOverride}
          {...invalid("unitPricePerSqm")}
          value={unitPrice ?? ""}
          onChange={(event) =>
            onChange({ unitPricePerSqm: event.target.value ? Number(event.target.value) : null })
          }
        />
        {!canOverride && (
          <p className="mt-1 text-xs text-muted-foreground">{t("quotes.rate.catalogLocked")}</p>
        )}
        {message("unitPricePerSqm")}
      </FieldScope>

      {canOverride && isOverride && (
        <FieldScope>
          <Label className="text-xs text-muted-foreground">
            {t("quotes.field.rateOverrideReason")} *
          </Label>
          <Textarea
            disabled={disabled}
            minLength={10}
            maxLength={500}
            value={overrideReason ?? ""}
            onChange={(event) => onChange({ rateOverrideReason: event.target.value })}
            placeholder={t("quotes.rate.overrideReasonHint")}
            {...invalid("rateOverrideReason")}
          />
          {message("rateOverrideReason")}
        </FieldScope>
      )}
    </div>
  );
};

export default QuoteRateFields;
