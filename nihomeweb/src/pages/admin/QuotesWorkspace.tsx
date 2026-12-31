import { Suspense } from "react";
import { useNavigate } from "react-router-dom";
import { PageTabs } from "@/components/admin/ListLayout";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageLoading } from "@/components/PageState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { lazyWithReload } from "@/lib/lazyWithReload";
import Forbidden from "@/pages/Forbidden";

const Quotes = lazyWithReload(() => import("./Quotes"));
const MaterialRates = lazyWithReload(() => import("./MaterialRates"));
const BoqTemplateLibrary = lazyWithReload(() => import("./BoqTemplateLibrary"));

const tabs = [
  { value: "quotes", labelKey: "nav.quotes", permission: ADMIN_PERMS.quotes, to: "/admin/quotes" },
  {
    value: "rates",
    labelKey: "materialRates.tabs.rates",
    permission: ADMIN_PERMS.materialRates,
    to: "/admin/material-rates/investment",
  },
] as const;

export default function QuotesWorkspace({ section }: { section?: "investment" | "boq" }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const permitted = tabs.filter((tab) => has(tab.permission));
  const active = section ? permitted.find((tab) => tab.value === "rates") : permitted[0];
  if (!active) return <Forbidden />;

  const Panel =
    active.value === "quotes" ? Quotes : section === "boq" ? BoqTemplateLibrary : MaterialRates;
  return (
    <AdminLayout>
      <PageTabs
        label={t("nav.quotes")}
        tabs={permitted.map((tab) => ({ value: tab.value, label: t(tab.labelKey) }))}
        value={active.value}
        onChange={(next) => {
          const tab = permitted.find((item) => item.value === next);
          if (tab) navigate(tab.to);
        }}
        panel={
          <Suspense fallback={<PageLoading />}>
            <Panel />
          </Suspense>
        }
      />
    </AdminLayout>
  );
}
