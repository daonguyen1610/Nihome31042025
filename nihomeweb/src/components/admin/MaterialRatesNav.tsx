import { Link, useLocation } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { useI18n } from "@/lib/i18n";

// Switches between the investment-rate catalogs and the BOQ template library.
export function MaterialRatesNav({ active }: { active: "investment" | "boq" }) {
  const { t } = useI18n();
  const { search } = useLocation();
  return (
    <nav
      className="erp-surface flex w-fit gap-1 rounded-xl border bg-card p-1"
      aria-label={t("materialRates.catalogType.navigation")}
    >
      <Button
        variant={active === "investment" ? "secondary" : "ghost"}
        size="sm"
        className={
          active === "investment"
            ? "rounded-lg bg-warning-soft font-semibold text-warning-strong shadow-xs hover:bg-warning-soft"
            : "rounded-lg text-muted-foreground hover:text-foreground"
        }
        asChild
      >
        <Link
          to={{ pathname: "/admin/material-rates/investment", search }}
          aria-current={active === "investment" ? "page" : undefined}
        >
          {t("materialRates.catalogType.investment")}
        </Link>
      </Button>
      <Button
        variant={active === "boq" ? "secondary" : "ghost"}
        size="sm"
        className={
          active === "boq"
            ? "rounded-lg bg-warning-soft font-semibold text-warning-strong shadow-xs hover:bg-warning-soft"
            : "rounded-lg text-muted-foreground hover:text-foreground"
        }
        asChild
      >
        <Link
          to={{ pathname: "/admin/material-rates/boq", search }}
          aria-current={active === "boq" ? "page" : undefined}
        >
          {t("materialRates.catalogType.boq")}
        </Link>
      </Button>
    </nav>
  );
}
