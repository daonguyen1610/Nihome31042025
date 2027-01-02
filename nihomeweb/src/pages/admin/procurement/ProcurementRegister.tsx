import { RequestSource } from "./components/ProcurementPanels";
import { ControlCode } from "./components/ControlRecord";
import { contractStatusTone } from "@/lib/contractStatus";
import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageHeader } from "@/components/admin/ListLayout";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { WorkspaceTabList, workspaceTabClass } from "@/components/admin/WorkspaceTabList";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { usePermissions } from "@/hooks/usePermissions";
import { useAppSelector } from "@/store";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import api from "@/lib/api";
import { ProjectRegisterTable } from "@/components/admin/ProjectRegisterTable";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";
import { ConstructionListPanel } from "@/pages/admin/construction/ConstructionListPanel";
import { ConstructionProjectFilter } from "@/pages/admin/construction/ConstructionProjectFilter";
import { ConstructionProjectFilterContext } from "@/pages/admin/construction/constructionProjectFilterContext";
import { emptyConstructionListFilters } from "@/pages/admin/construction/useConstructionProjectPage";
import {
  alertStatusTone,
  procurementGroupPath,
  procurementTabGroups,
  type ProcurementGroup,
} from "./components/procurementValues";

import { procurementWorkQueues, purchasingTabHref, purchasingTabs } from "./procurementNavigation";

const workspaceLabels = {
  overview: "nav.overview",
  resourceControl: "procurement.tabs.resourceControl",
} as const;

const registers = {
  rfqs: ["procurement.tabs.rfqs", "rfq.status", ADMIN_PERMS.procurementRfqs],
  boq: ["procurement.tabs.boq", "procurement.status", ADMIN_PERMS.procurement],
  requests: [
    "procurement.tabs.requests",
    "procurement.status",
    ADMIN_PERMS.procurementMaterialRequests,
  ],
  alerts: [
    "procurement.tabs.alerts",
    "procurement.alerts.status",
    ADMIN_PERMS.procurementMaterialAlerts,
  ],
  resources: [
    "construction.handoff.title",
    "construction.handoff",
    ADMIN_PERMS.procurementResources,
  ],
  ifc: ["procurement.ifc.title", "procurement.ifc", ADMIN_PERMS.procurementIfc],
  contracts: [
    "procurement.tabs.contracts",
    "contracts.status",
    ADMIN_PERMS.procurementContractLines,
  ],
  warehouse: ["procurement.tabs.warehouse", "procurement.status", ADMIN_PERMS.procurementWarehouse],
  ratings: ["procurement.tabs.ratings", "procurement.status", ADMIN_PERMS.procurementRatings],
} as const;

type Register = keyof typeof registers;

export function ProcurementTabList({
  tabs,
  title,
}: {
  tabs: readonly (Register | keyof typeof workspaceLabels)[];
  title: string;
}) {
  const { t } = useI18n();
  return (
    <WorkspaceTabList
      aria-label={title}
      previousLabel={t("common.prev")}
      nextLabel={t("common.next")}
    >
      {tabs.map((tab) => (
        <TabsTrigger key={tab} value={tab} className={workspaceTabClass}>
          {t(
            tab === "overview" || tab === "resourceControl"
              ? workspaceLabels[tab]
              : registers[tab][0],
          )}
        </TabsTrigger>
      ))}
    </WorkspaceTabList>
  );
}
type Group = ProcurementGroup | "rfqs";

interface Row {
  id: number;
  projectId: number;
  projectCode: string;
  projectName: string;
  code: string;
  title?: string;
  fromSiteProposal?: boolean;
  siteProposalId?: number | null;
  siteProposalCode?: string | null;
  status: string;
  kind?: "receipt" | "issue";
  updatedAt: string;
}

interface Result {
  items: Row[];
  total: number;
  page: number;
  pageSize: number;
  statusOptions: string[];
}

const base = "/admin/procurement-control";
const workspace = (register: Register, projectId: number) => {
  if (register === "rfqs") return `${base}/rfqs?projectId=${projectId}`;
  const group = procurementTabGroups.execution.some((item) => item === register)
    ? "execution"
    : "control";
  return `${procurementGroupPath[group]}?projectId=${projectId}&tab=${register}`;
};

function detailLink(register: Register, row: Row) {
  const path = `${base}/projects/${row.projectId}`;
  switch (register) {
    case "rfqs":
      return `${workspace(register, row.projectId)}&rfqId=${row.id}`;
    case "boq":
      return `${path}/boq/${row.id}`;
    case "requests":
      return `${path}/material-requests/${row.id}`;
    case "alerts":
      return `${path}/material-alerts/${row.id}`;
    case "warehouse":
      return `${path}/warehouse/${row.kind}/${row.id}`;
    case "contracts":
      return `/admin/contracts/${row.id}`;
    default:
      return workspace(register, row.projectId);
  }
}

const contractTones: Partial<Record<string, StatusTone>> = contractStatusTone;
const tones: Partial<Record<string, StatusTone>> = {
  Draft: "neutral",
  Approved: "success",
  Awarded: "success",
  Issued: "info",
  TenderApproved: "success",
  Resolved: "success",
  Fulfilled: "success",
  PartiallyFulfilled: "warning",
  InProgress: "info",
  UnderReview: "warning",
  AwaitingContract: "warning",
  ContractLinked: "info",
  Acknowledged: "info",
  Rejected: "danger",
  Open: "warning",
  Submitted: "info",
  UnderEvaluation: "info",
  PendingSiteCheck: "warning",
  ReturnedForRevision: "warning",
  Posted: "success",
  Supplied: "success",
  received: "success",
  pending: "warning",
  Signed: "success",
};

export function ProcurementRegister({ group }: { group: Group }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const requested = params.get("tab");
  const tabs: readonly Register[] =
    group === "control"
      ? (["boq", "requests"] as const).filter((tab) => has(registers[tab][2]))
      : purchasingTabs(has);
  const queue =
    requested && Object.hasOwn(procurementWorkQueues, requested)
      ? (requested as keyof typeof procurementWorkQueues)
      : group === "control" && tabs.length === 0
        ? (Object.keys(procurementWorkQueues) as (keyof typeof procurementWorkQueues)[]).find(
            (tab) => has(procurementWorkQueues[tab].permission),
          )
        : undefined;
  const active = group === "rfqs" ? "rfqs" : (tabs.find((tab) => tab === requested) ?? tabs[0]);
  if (group === "execution" && active === "rfqs")
    return <Navigate replace to={purchasingTabHref(active, params)} />;
  if (queue && group === "control") {
    return (
      <div className="space-y-4">
        <PageHeader
          title={t(registers[queue][0])}
          actions={
            <Button asChild variant="outline">
              <Link
                to={
                  params.get("scope") && (tabs.length > 0 || has(ADMIN_PERMS.workPackages))
                    ? `/admin/procurement-control?projectId=${params.get("scope")}`
                    : "/admin/overview/procurement"
                }
              >
                {t("nav.overview")}
              </Link>
            </Button>
          }
        />
        {has(procurementWorkQueues[queue].permission) ? (
          <RegisterList key={queue} register={queue} />
        ) : (
          <PageEmpty message={t("forbidden.title")} />
        )}
      </div>
    );
  }
  if (group !== "rfqs") {
    const other = group === "control" ? "execution" : "control";
    if (
      (other === "execution" ? purchasingTabs(has) : procurementTabGroups.control).some(
        (tab) => (!active || requested === tab) && has(registers[tab][2]),
      )
    ) {
      return (
        <Navigate
          replace
          to={{ pathname: procurementGroupPath[other], search: params.toString() }}
        />
      );
    }
  }
  const title = t(
    group === "rfqs"
      ? "procurement.execution.title"
      : group === "control"
        ? "procurement.title"
        : "procurement.execution.title",
  );
  const description = t(
    group === "rfqs"
      ? "rfq.subtitle"
      : group === "control"
        ? "procurement.control.subtitle"
        : "procurement.execution.subtitle",
  );

  return (
    <div className="space-y-4">
      <PageHeader title={title} description={description} />
      {active === "requests" && (
        <p className="text-sm text-muted-foreground">{t("procurement.request.intakeHint")}</p>
      )}
      {!active ? (
        <PageEmpty message={t("common.noResults")} />
      ) : (
        <Tabs
          value={active}
          activationMode="manual"
          onValueChange={(value) => {
            if (group !== "control") {
              navigate(purchasingTabHref(value, params));
              return;
            }
            const next = new URLSearchParams(params);
            next.set("tab", value);
            next.delete("page");
            next.delete("status");
            setParams(next, { replace: true });
          }}
        >
          <ProcurementTabList tabs={tabs} title={title} />
          {tabs.map((tab) => (
            <TabsContent key={tab} value={tab} className="mt-4 animate-none">
              {active === tab && <RegisterList register={tab} />}
            </TabsContent>
          ))}
        </Tabs>
      )}
    </div>
  );
}

function RegisterList({ register }: { register: Register }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const uiError = useUiError();
  const [params, setParams] = useSearchParams();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const projectId = Number(params.get("scope")) || null;
  const page = Math.max(1, Number(params.get("page")) || 1);
  const status = params.get("status") ?? "";
  const [typed, setTyped] = useState(params.get("search") ?? "");
  const [projectSearch, setProjectSearch] = useState("");
  const search = params.get("search") ?? "";
  const term = useDebouncedValue(typed.trim());
  const lookupTerm = useDebouncedValue(projectSearch.trim());
  const registerTones: Partial<Record<string, StatusTone>> =
    register === "contracts" ? contractTones : register === "alerts" ? alertStatusTone : tones;
  const canReadProjects = has(ADMIN_PERMS.operationalProjects);
  const canList = register !== "contracts" || has(ADMIN_PERMS.contracts);

  useEffect(() => {
    if (search === term) return;
    const next = new URLSearchParams(params);
    if (term) next.set("search", term);
    else next.delete("search");
    next.delete("page");
    setParams(next, { replace: true });
  }, [params, search, setParams, term]);

  function update(key: string, value: string) {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    if (key !== "page") next.delete("page");
    setParams(next, { replace: true });
  }

  const projects = useQuery({
    enabled: canReadProjects,
    queryKey: ["procurement-project-options", userId, lookupTerm],
    queryFn: async () =>
      (await adminApi.listOperationalProjects({ search: lookupTerm, page: 1, pageSize: 20 })).data
        .items,
  });
  const selected = useQuery({
    queryKey: ["procurement-project-option", userId, projectId],
    queryFn: async () =>
      adminApi
        .listOperationalProjects({ projectId: projectId!, page: 1, pageSize: 1 })
        .then(({ data }) => data.items[0] ?? null),
    enabled: canReadProjects && Boolean(projectId),
  });
  const list = useQuery({
    queryKey: ["procurement-register", userId, register, projectId, status, search, page],
    queryFn: async ({ signal }) =>
      (
        await api.get<Result>(`/procurement/registers/${register}`, {
          params: {
            projectId,
            status: status || undefined,
            search: search || undefined,
            page,
            pageSize: 20,
          },
          signal,
        })
      ).data,
    enabled: canList,
  });
  const options = projects.data ?? [];
  const selectedOption = selected.data;
  const projectOptions = options.map(({ id, code, name }) => ({ id, code, name }));
  if (selectedOption && projectId && !projectOptions.some(({ id }) => id === projectId)) {
    projectOptions.unshift({ id: projectId, code: selectedOption.code, name: selectedOption.name });
  }

  function clearProject() {
    const next = new URLSearchParams(params);
    next.delete("scope");
    next.delete("status");
    next.delete("search");
    next.delete("page");
    setParams(next, { replace: true });
    setTyped("");
    setProjectSearch("");
  }

  return (
    <ConstructionProjectFilterContext.Provider
      value={{
        projectId,
        projects: projectOptions,
        search: projectSearch,
        setSearch: setProjectSearch,
        loading: projects.isFetching,
        testId: "procurement-project-filter",
        select: (value) => {
          update("scope", value === "all" ? "" : value);
          setProjectSearch("");
        },
      }}
    >
      <ConstructionListPanel
        filters={{ ...emptyConstructionListFilters, search: typed, status }}
        onChange={(next) => {
          setTyped(next.search);
          if (next.status !== status) update("status", next.status);
        }}
        statuses={list.data?.statusOptions ?? []}
        statusPrefix={registers[register][1]}
        projectFilter={<ConstructionProjectFilter compact />}
        clearProject={projectId ? clearProject : undefined}
        tools={
          projectId && selectedOption ? (
            <Button variant="outline" asChild>
              <Link to={workspace(register, projectId)}>
                {t("procurement.register.openWorkspace")}
              </Link>
            </Button>
          ) : undefined
        }
        footer={
          list.data && list.data.total > 0 ? (
            <ListPagination
              page={list.data.page}
              pageSize={list.data.pageSize}
              total={list.data.total}
              onPageChange={(next) => update("page", String(next))}
            />
          ) : undefined
        }
      >
        {projects.isError && (
          <PageError message={uiError(projects.error)} onRetry={() => void projects.refetch()} />
        )}
        {!canList ? (
          <PageEmpty message={t("procurement.contractRegistry.permission")} />
        ) : list.isLoading ? (
          <PageLoading />
        ) : list.isError ? (
          <PageError message={uiError(list.error)} onRetry={() => void list.refetch()} />
        ) : (
          <ProjectRegisterTable
            testId="procurement-register"
            register={register}
            rows={list.data?.items ?? []}
            emptyMessage={t("common.noResults")}
            record={(row) => (
              <>
                <Link
                  to={detailLink(register, row)}
                  aria-label={[row.code, row.title, row.projectCode].filter(Boolean).join(" · ")}
                  className="flex flex-wrap items-center gap-2 font-medium after:absolute after:inset-0 focus-visible:ring-2 focus-visible:ring-ring"
                >
                  <ControlCode code={row.code} />
                  {row.title && (
                    <span className="line-clamp-2 min-w-0 break-words">{row.title}</span>
                  )}
                </Link>
                {register === "requests" && (
                  <p className="relative z-10 text-xs text-muted-foreground">
                    <RequestSource row={{ ...row, operationalProjectId: row.projectId }} t={t} />
                  </p>
                )}
                {row.kind && (
                  <p className="text-xs text-muted-foreground">
                    {t(`procurement.warehouse.${row.kind}`)}
                  </p>
                )}
              </>
            )}
            status={(row) => (
              <StatusPill
                className="max-w-full whitespace-normal"
                tone={registerTones[row.status] ?? "neutral"}
              >
                {t(`${registers[register][1]}.${row.status}`)}
              </StatusPill>
            )}
          />
        )}
      </ConstructionListPanel>
    </ConstructionProjectFilterContext.Provider>
  );
}
