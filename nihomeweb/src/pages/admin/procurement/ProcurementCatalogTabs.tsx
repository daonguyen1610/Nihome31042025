import { useLocation, useNavigate } from "react-router-dom";

import { PageTabs } from "@/components/admin/ListLayout";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";
import { catalogTabs } from "./procurementNavigation";

export function ProcurementCatalogTabs() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const { pathname } = useLocation();
  const navigate = useNavigate();
  const tabs = catalogTabs.filter((tab) => has(tab.permission));
  if (tabs.length < 2) return null;

  return (
    <PageTabs
      label={t("procurement.catalog.title")}
      tabs={tabs.map((tab) => ({ value: tab.to, label: t(tab.labelKey) }))}
      value={pathname}
      onChange={(to) => navigate(to)}
    />
  );
}
