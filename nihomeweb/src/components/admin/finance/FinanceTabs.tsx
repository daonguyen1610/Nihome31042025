import { useLocation, useNavigate } from "react-router-dom";

import { PageTabs } from "@/components/admin/ListLayout";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";

import { financeSections, permittedTabs, type FinanceSectionId } from "./financeSections";

/** The tabs of a finance menu page; each tab keeps its own address. */
export function FinanceTabs({ section }: { section: FinanceSectionId }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const tabs = permittedTabs(section, has);
  if (tabs.length < 2) return null;
  return (
    <PageTabs
      label={t(financeSections[section].labelKey)}
      tabs={tabs.map((tab) => ({ value: tab.to, label: t(tab.labelKey) }))}
      value={pathname}
      onChange={(to) => navigate(to)}
    />
  );
}
