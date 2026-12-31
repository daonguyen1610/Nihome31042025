import { Suspense } from "react";
import { useSearchParams } from "react-router-dom";
import { PageTabs } from "@/components/admin/ListLayout";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageLoading } from "@/components/PageState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { lazyWithReload } from "@/lib/lazyWithReload";
import Forbidden from "@/pages/Forbidden";

const Customers = lazyWithReload(() => import("./Customers"));
const Opportunities = lazyWithReload(() => import("./Opportunities"));

const tabs = [
  { value: "customers", label: "nav.customers", permission: ADMIN_PERMS.customers },
  { value: "opportunities", label: "nav.opportunities", permission: ADMIN_PERMS.opportunities },
] as const;

export default function CustomersWorkspace() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params, setParams] = useSearchParams();
  const permitted = tabs.filter((tab) => has(tab.permission));
  const active = permitted.find((tab) => tab.value === params.get("tab")) ?? permitted[0];
  if (!active) return <Forbidden />;

  return (
    <AdminLayout>
      <PageTabs
        label={t("nav.customers")}
        tabs={permitted.map(({ value, label }) => ({ value, label: t(label) }))}
        value={active.value}
        onChange={(value) => setParams(value === "customers" ? {} : { tab: value })}
        panel={
          <Suspense fallback={<PageLoading />}>
            {active.value === "customers" ? <Customers /> : <Opportunities embedded />}
          </Suspense>
        }
      />
    </AdminLayout>
  );
}
