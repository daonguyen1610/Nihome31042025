import { ADMIN_PERMS } from "@/lib/adminPermissions";

const construction = "/admin/construction";
const bch = `${construction}/bch`;

export const cmScheduleMenuPermissions = [
  ADMIN_PERMS.constructionCmPreparation,
  ADMIN_PERMS.constructionTasksManage,
] as const;

export const bchSections = {
  operations: {
    path: `${bch}/operations`,
    labelKey: "nav.constructionBchOperations",
    tabs: [
      {
        value: "organization",
        labelKey: "construction.bch.organization.title",
        permission: ADMIN_PERMS.operationalProjects,
      },
      { value: "rollingPlan", labelKey: "nav.rollingPlans", permission: ADMIN_PERMS.rollingPlans },
      {
        value: "diary",
        labelKey: "siteDiary.diaryAndReports",
        permission: ADMIN_PERMS.constructionDiary,
        legacy: `${construction}/diary`,
      },
      {
        value: "resources",
        labelKey: "nav.constructionResourceRequests",
        permission: ADMIN_PERMS.constructionResourceRequests,
        legacy: `${bch}/resource-requests`,
      },
      {
        value: "payments",
        labelKey: "finance.site.title",
        permission: ADMIN_PERMS.financePaymentsRequest,
        alternativePermission: ADMIN_PERMS.financePayments,
      },
    ],
  },
  schedule: {
    path: `${bch}/schedule`,
    labelKey: "nav.constructionProgress",
    tabs: [
      {
        value: "plan",
        labelKey: "cmAreas.tab.plan",
        permission: ADMIN_PERMS.constructionTasks,
        hideWhen: cmScheduleMenuPermissions,
      },
      {
        value: "tasks",
        labelKey: "construction.bch.schedule.control",
        permission: ADMIN_PERMS.constructionTasks,
        hideWhen: cmScheduleMenuPermissions,
      },
      {
        value: "scheduleExtensions",
        labelKey: "nav.scheduleExtensions",
        permission: ADMIN_PERMS.scheduleExtensions,
        legacy: `${construction}/schedule-extensions`,
      },
    ],
  },
  commercial: {
    path: `${bch}/commercial`,
    labelKey: "construction.cm.area.quantityCost",
    tabs: [
      {
        value: "qs",
        labelKey: "nav.constructionQs",
        permission: ADMIN_PERMS.constructionQs,
        legacy: `${bch}/qs`,
      },
      {
        value: "variationOrders",
        labelKey: "nav.variationOrders",
        permission: ADMIN_PERMS.variationOrders,
        legacy: `${construction}/variation-orders`,
      },
    ],
  },
  quality: {
    path: `${bch}/qa-qc`,
    labelKey: "construction.bch.quality",
    tabs: [
      {
        value: "dossiers",
        labelKey: "nav.constructionQaQc",
        permission: ADMIN_PERMS.constructionQaQc,
      },
      {
        value: "punchlist",
        labelKey: "nav.constructionPunch",
        permission: ADMIN_PERMS.constructionPunch,
      },
      {
        value: "acceptance",
        labelKey: "nav.constructionAcceptance",
        permission: ADMIN_PERMS.constructionAcceptance,
      },
      {
        value: "materialSamples",
        labelKey: "nav.materialSamples",
        permission: ADMIN_PERMS.materialSamples,
        legacy: `${construction}/material-samples`,
      },
      {
        value: "siteSubmittals",
        labelKey: "nav.siteSubmittals",
        permission: ADMIN_PERMS.shopDrawings,
        legacy: `${construction}/site-submittals`,
      },
      {
        value: "rfis",
        labelKey: "nav.rfis",
        permission: ADMIN_PERMS.rfis,
        legacy: `${construction}/rfis`,
      },
    ],
  },
  safety: {
    path: `${bch}/safety`,
    labelKey: "construction.cm.area.safety",
    tabs: [
      {
        value: "safetyPlan",
        labelKey: "construction.bch.safety.plan",
        permission: ADMIN_PERMS.constructionHse,
      },
      { value: "hse", labelKey: "hse.title", permission: ADMIN_PERMS.constructionHse },
    ],
  },
} satisfies Record<string, { path: string; labelKey: string; tabs: BchTab[] }>;

type BchTab = {
  value: string;
  labelKey: string;
  permission: string;
  alternativePermission?: string;
  hideWhen?: readonly string[];
  legacy?: string;
};

export type BchSection = keyof typeof bchSections;

export function bchTabs(section: BchSection, has: (code: string) => boolean) {
  const tabs: readonly BchTab[] = bchSections[section].tabs;
  return tabs.filter(
    (tab) =>
      (has(tab.permission) ||
        Boolean(tab.alternativePermission && has(tab.alternativePermission))) &&
      !tab.hideWhen?.some(has),
  );
}

export function activeBchTab(tabs: readonly BchTab[], requested: string | null) {
  return tabs.find((tab) => tab.value === requested)?.value ?? tabs[0]?.value;
}

export const legacyBchRoutes = Object.values(bchSections).flatMap(({ path, tabs }) =>
  (tabs as readonly BchTab[]).flatMap(({ legacy, value, permission }) =>
    legacy ? [{ legacy, path, tab: value, permission }] : [],
  ),
);

export function legacyBchHref(pathname: string, tab: string, search: string, hash: string) {
  const next = new URLSearchParams(search);
  next.set("tab", tab);
  return { pathname, search: next.toString(), hash };
}
