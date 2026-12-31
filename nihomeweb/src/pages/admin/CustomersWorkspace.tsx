import { Suspense } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { PageTabs } from "@/components/admin/ListLayout";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageLoading } from "@/components/PageState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { lazyWithReload } from "@/lib/lazyWithReload";
import Forbidden from "@/pages/Forbidden";

const Customers = lazyWithReload(() => import("./Customers"));
const Leads = lazyWithReload(() => import("./Leads"));
const Opportunities = lazyWithReload(() => import("./Opportunities"));

const tabs = [
  { value: "customers", label: "customers.tabs.customers", permission: ADMIN_PERMS.customers },
  { value: "leads", label: "customers.tabs.leads", permission: ADMIN_PERMS.leads },
  { value: "opportunities", label: "nav.opportunities", permission: ADMIN_PERMS.opportunities },
] as const;

export default function CustomersWorkspace({
  legacyLeadRoute = false,
}: {
  legacyLeadRoute?: boolean;
}) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const permitted = tabs.filter((tab) => has(tab.permission));
  const requestedTab = legacyLeadRoute ? "leads" : params.get("tab");
  const active = permitted.find((tab) => tab.value === requestedTab) ?? permitted[0];
  if (!active) return <Forbidden />;

  return (
    <AdminLayout>
      <PageTabs
        label={t("nav.customers")}
        tabs={permitted.map(({ value, label }) => ({ value, label: t(label) }))}
        value={active.value}
        onChange={(value) => {
          if (value !== active.value)
            navigate(value === "customers" ? "/admin/customers" : `/admin/customers?tab=${value}`);
        }}
        panel={
          <Suspense fallback={<PageLoading />}>
            {active.value === "customers" && <Customers />}
            {active.value === "leads" && <Leads />}
            {active.value === "opportunities" && <Opportunities embedded />}
          </Suspense>
        }
      />
    </AdminLayout>
  );
}
