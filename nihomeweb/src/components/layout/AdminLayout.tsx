import { ReactNode, useEffect, useMemo, useRef, useState } from "react";
import { UploadTray } from "@/components/admin/UploadTray";
import { Link, useLocation, useNavigate } from "react-router-dom";
import {
  LayoutDashboard,
  LayoutList,
  FileText,
  Newspaper,
  Building2,
  Inbox,
  Briefcase,
  Settings as SettingsIcon,
  LogOut,
  ExternalLink,
  Menu,
  X,
  PanelLeftClose,
  PanelLeftOpen,
  ChevronDown,
  ChevronRight,
  FolderTree,
  Users,
  UserCog,
  ShieldCheck,
  History,
  Award,
  Handshake,
  Building,
  Image as ImageIcon,
  Info,
  Cog,
  Truck,
  Wrench,
  Workflow,
  Mail,
  Send,
  Languages,
  SlidersHorizontal,
  Database,
  Bell,
  ConciergeBell,
  UserPlus,
  UserRound,
  Target,
  FileSpreadsheet,
  KeyRound,
  ClipboardList,
  ClipboardPen,
  ListTodo,
  NotebookPen,
  PenTool,
  Scale,
  HardHat,
  ClipboardCheck,
  User as UserIcon,
  BriefcaseBusiness,
  ChartNoAxesCombined,
  ShoppingCart,
  Landmark,
  Wallet,
  Boxes,
  FileCheck,
  FileCheck2,
  PackageCheck,
  CircleDollarSign,
  FileDiff,
  CalendarClock,
  MessageCircleQuestion,
  MessageSquareWarning,
  MonitorCheck,
  Search,
} from "lucide-react";
import { cn } from "@/lib/utils";
import { logout } from "@/lib/auth";
import { PhotoSummary } from "@/components/PhotoSession";
import { useI18n } from "@/lib/i18n";
import { useAppSelector } from "@/store";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS, COMPLAINT_PERMS } from "@/lib/adminPermissions";
import LanguageToggle from "@/components/LanguageToggle";
import { NotificationBell } from "@/components/layout/NotificationBell";
import { CommandJumpDialog, type JumpNavEntry } from "@/components/layout/CommandJumpDialog";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import logoNicon from "@/assets/logo-nicon.png";
import type { LucideIcon } from "lucide-react";

import { VisibleNavContext } from "@/components/layout/visibleNav";
import {
  departmentAreas,
  hasOverviewContent,
  overviewPath,
  type DepartmentAreaId,
} from "@/pages/admin/departmentAreas";

const SIDEBAR_STORAGE_KEY = "nicon.admin.sidebar.collapsed";

type NavItem = {
  to: string;
  label: string;
  icon: LucideIcon;
  end?: boolean;
  /** Permission code required to see this entry. Omitted = always visible. */
  permission?: string | readonly string[];
  /** Hide this entry when the user already has a role-specific entry for the same route. */
  hideWhen?: readonly string[];
};
type NavGroup = { id: string; label: string; icon: LucideIcon; items: NavItem[] };
const overviewAreas = Object.keys(departmentAreas) as DepartmentAreaId[];

const PROCUREMENT_EXECUTION_PATH = "/admin/procurement-control/execution";

function matchesNavRoute(to: string, pathname: string, search: string, end = false) {
  const [routePath, routeSearch] = to.split("?");
  const matchesPath = pathname === routePath || (!end && pathname.startsWith(`${routePath}/`));
  const params = new URLSearchParams(search);
  return (
    matchesPath &&
    Array.from(new URLSearchParams(routeSearch)).every(([key, value]) => params.get(key) === value)
  );
}

/** Distinct jewel-toned icon colors for each module group on the deep navy sidebar. */
const GROUP_ICON_COLOR: Record<string, string> = {
  crm: "text-blue-400",
  design: "text-violet-400",
  procurement: "text-amber-400",
  finance: "text-emerald-400",
  permits: "text-cyan-400",
  "construction-bch": "text-orange-400",
  "construction-cm": "text-rose-400",
  analytics: "text-indigo-400",
  content: "text-teal-400",
  branding: "text-pink-400",
  processes: "text-sky-400",
  users: "text-blue-300",
  config: "text-slate-300",
};

const TOP_ITEM_ICON_COLOR: Record<string, string> = {
  "/admin": "text-rose-400",
  "/admin/notifications": "text-amber-400",
  "/admin/my-work": "text-sky-400",
  "/admin/hr-requests": "text-lime-400",
  "/admin/daily-reports": "text-teal-400",
  "/admin/work-packages": "text-indigo-400",
  "/admin/complaints": "text-orange-400",
};

/** Which part of the company each menu group belongs to; groups keep their own order. */
const NAV_SECTIONS: { labelKey: string; groupIds: string[] }[] = [
  {
    labelKey: "nav.section.projects",
    groupIds: [
      "crm",
      "design",
      "procurement",
      "finance",
      "permits",
      "construction-bch",
      "construction-cm",
    ],
  },
  { labelKey: "nav.section.company", groupIds: ["analytics", "content", "branding", "processes"] },
  { labelKey: "nav.section.admin", groupIds: ["users", "config"] },
];

const AdminLayout = ({ children }: { children: ReactNode }) => {
  const location = useLocation();
  const navigate = useNavigate();
  const { t } = useI18n();
  const [open, setOpen] = useState(false);
  const [collapsed, setCollapsed] = useState<boolean>(() => {
    if (typeof window === "undefined") return false;
    try {
      return window.localStorage.getItem(SIDEBAR_STORAGE_KEY) === "1";
    } catch {
      return false;
    }
  });
  useEffect(() => {
    try {
      window.localStorage.setItem(SIDEBAR_STORAGE_KEY, collapsed ? "1" : "0");
    } catch {
      /* ignore quota / privacy-mode errors */
    }
  }, [collapsed]);
  // The `collapsed` preference is desktop-only: the mobile drawer must always
  // render the full labelled nav even when the desktop layout was last left
  // collapsed. Track viewport via matchMedia so `effectiveCollapsed` flips
  // back to false whenever we drop below the `lg` breakpoint (1024px).
  const [isDesktop, setIsDesktop] = useState<boolean>(() => {
    if (typeof window === "undefined" || !window.matchMedia) return true;
    return window.matchMedia("(min-width: 1024px)").matches;
  });
  useEffect(() => {
    if (typeof window === "undefined" || !window.matchMedia) return;
    const mql = window.matchMedia("(min-width: 1024px)");
    const handler = (e: MediaQueryListEvent) => setIsDesktop(e.matches);
    mql.addEventListener("change", handler);
    return () => mql.removeEventListener("change", handler);
  }, []);
  const effectiveCollapsed = collapsed && isDesktop;
  const user = useAppSelector((state) => state.auth.user);
  const { permissions } = usePermissions();

  const dashboardItem: NavItem = useMemo(
    () => ({
      to: "/admin",
      label: t("dash.wo.pageTitle"),
      icon: LayoutDashboard,
      end: true,
      permission: ADMIN_PERMS.dashboard,
    }),
    [t],
  );
  const notificationsItem: NavItem = useMemo(
    () => ({
      to: "/admin/notifications",
      label: t("notify.title"),
      icon: Bell,
      permission: ADMIN_PERMS.notifications,
    }),
    [t],
  );
  const workPackagesItem: NavItem = useMemo(
    () => ({
      to: "/admin/work-packages",
      label: t("nav.workPackages"),
      icon: ClipboardList,
      permission: ADMIN_PERMS.workPackages,
    }),
    [t],
  );
  const myWorkItem: NavItem = useMemo(
    () => ({
      to: "/admin/my-work",
      label: t("nav.myWork"),
      icon: ListTodo,
      permission: ADMIN_PERMS.workPackages,
    }),
    [t],
  );
  const hrRequestsItem: NavItem = useMemo(
    () => ({
      to: "/admin/hr-requests",
      label: t("nav.hrRequests"),
      icon: ClipboardPen,
      permission: ADMIN_PERMS.hrRequests,
    }),
    [t],
  );
  const dailyReportItem: NavItem = useMemo(
    () => ({
      to: "/admin/daily-reports",
      label: t("nav.dailyReports"),
      icon: NotebookPen,
      permission: ADMIN_PERMS.workPackages,
    }),
    [t],
  );
  const complaintsItem: NavItem = useMemo(
    () => ({
      to: "/admin/complaints",
      label: t("nav.complaints"),
      icon: MessageSquareWarning,
      permission: COMPLAINT_PERMS,
    }),
    [t],
  );

  const rawGroups: NavGroup[] = useMemo(
    () => [
      {
        id: "crm",
        label: t("nav.crm"),
        icon: UserPlus,
        items: [
          // The order NICON works in (feedback row 31): customer, project, lead, opportunity,
          // survey, quote, tender, contract, then reports and reference material.
          {
            to: "/admin/customers",
            label: t("nav.customers"),
            icon: UserRound,
            permission: ADMIN_PERMS.customers,
          },
          {
            to: "/admin/operational-projects",
            label: t("nav.operationalProjects"),
            icon: BriefcaseBusiness,
            permission: ADMIN_PERMS.operationalProjects,
          },
          {
            to: "/admin/leads",
            label: t("nav.leads"),
            icon: UserPlus,
            permission: ADMIN_PERMS.leads,
          },
          {
            to: "/admin/opportunities",
            label: t("nav.opportunities"),
            icon: Target,
            permission: ADMIN_PERMS.opportunities,
          },
          {
            to: "/admin/surveys",
            label: t("nav.surveys"),
            icon: ClipboardList,
            permission: ADMIN_PERMS.surveys,
          },
          {
            to: "/admin/quotes",
            label: t("nav.quotes"),
            icon: FileSpreadsheet,
            permission: ADMIN_PERMS.quotes,
          },
          {
            to: "/admin/tenders",
            label: t("nav.tenders"),
            icon: Briefcase,
            permission: ADMIN_PERMS.tenders,
          },
          {
            to: "/admin/contracts",
            label: t("nav.contracts"),
            icon: FileText,
            permission: ADMIN_PERMS.contracts,
          },
          {
            to: "/admin/reports/projects",
            label: t("nav.projectReports"),
            icon: ChartNoAxesCombined,
            permission: ADMIN_PERMS.projectReports,
          },
          {
            to: "/admin/material-rates",
            label: t("nav.materialRates"),
            icon: Database,
            permission: ADMIN_PERMS.materialRates,
          },
          {
            to: "/admin/capability-documents",
            label: t("nav.capabilityDocs"),
            icon: FolderTree,
            permission: ADMIN_PERMS.capabilityDocs,
          },
        ],
      },
      {
        id: "design",
        label: t("nav.design"),
        icon: PenTool,
        items: [
          {
            to: "/admin/design-projects",
            label: t("nav.designProjects"),
            icon: PenTool,
            permission: ADMIN_PERMS.designProjects,
          },
          {
            to: "/admin/design-approvals",
            label: t("nav.designApprovals"),
            icon: ClipboardCheck,
            permission: ADMIN_PERMS.designProjects,
          },
        ],
      },
      {
        id: "procurement",
        label: t("nav.procurement"),
        icon: Truck,
        items: [
          {
            to: "/admin/procurement-control/rfqs",
            label: t("rfq.title"),
            icon: ShoppingCart,
            permission: ADMIN_PERMS.procurementRfqs,
          },
          {
            to: "/admin/procurement-control",
            label: t("nav.procurementControl"),
            icon: ShoppingCart,
            permission: [
              ADMIN_PERMS.procurement,
              ADMIN_PERMS.procurementMaterialRequests,
              ADMIN_PERMS.procurementResources,
              ADMIN_PERMS.procurementIfc,
              ADMIN_PERMS.procurementMaterialAlerts,
            ],
          },
          {
            to: PROCUREMENT_EXECUTION_PATH,
            label: t("procurement.execution.title"),
            icon: FileText,
            permission: [ADMIN_PERMS.procurementContractLines, ADMIN_PERMS.procurementWarehouse],
          },
          {
            to: "/admin/vendors",
            label: t("nav.vendors"),
            icon: Truck,
            permission: ADMIN_PERMS.vendors,
          },
          {
            to: "/admin/equipment",
            label: t("nav.equipment"),
            icon: Wrench,
            permission: ADMIN_PERMS.equipment,
          },
        ],
      },
      {
        id: "finance",
        label: t("nav.finance"),
        icon: Landmark,
        items: [
          {
            to: "/admin/finance/contracts",
            label: t("nav.primaryContracts"),
            icon: FileText,
            permission: [ADMIN_PERMS.contractsViewAll, ADMIN_PERMS.contractsViewUpstreamAll],
          },
          {
            to: "/admin/finance/input-contracts",
            label: t("nav.inputContracts"),
            icon: FileText,
            permission: [ADMIN_PERMS.contractsViewAll, ADMIN_PERMS.contractsViewDownstreamAll],
          },
          {
            to: "/admin/finance/cash-flow",
            label: t("nav.cashFlow"),
            icon: Wallet,
            permission: ADMIN_PERMS.financeCashFlow,
          },
          {
            to: "/admin/finance/project-profit",
            label: t("nav.projectProfit"),
            icon: ChartNoAxesCombined,
            permission: ADMIN_PERMS.financeProfit,
          },
          {
            to: "/admin/finance-control",
            label: t("nav.financeControl"),
            icon: Landmark,
            permission: [
              ADMIN_PERMS.financePayments,
              ADMIN_PERMS.financePeriods,
              ADMIN_PERMS.financeCorrections,
            ],
          },
        ],
      },
      {
        id: "permits",
        label: t("nav.permits"),
        icon: Scale,
        items: [
          {
            to: "/admin/permits",
            label: t("nav.permitList"),
            icon: Scale,
            permission: ADMIN_PERMS.permits,
          },
        ],
      },
      {
        id: "construction-bch",
        label: t("nav.constructionBch"),
        icon: HardHat,
        items: [
          {
            to: "/admin/construction/cm/schedule",
            label: t("nav.constructionProgress"),
            icon: ChartNoAxesCombined,
            permission: ADMIN_PERMS.constructionTasks,
            hideWhen: [ADMIN_PERMS.constructionCmPreparation, ADMIN_PERMS.constructionTasksManage],
          },
          {
            to: "/admin/construction/bch/operations",
            label: t("nav.constructionBchOperations"),
            icon: HardHat,
            permission: [
              ADMIN_PERMS.constructionResourceRequests,
              ADMIN_PERMS.constructionDiary,
              ADMIN_PERMS.rollingPlans,
            ],
          },
          {
            to: "/admin/construction/bch/qa-qc",
            label: t("nav.constructionQaQc"),
            icon: FileCheck2,
            permission: [
              ADMIN_PERMS.constructionQaQc,
              ADMIN_PERMS.constructionPunch,
              ADMIN_PERMS.constructionAcceptance,
              ADMIN_PERMS.constructionHse,
            ],
          },
          {
            to: "/admin/construction/bch/qs",
            label: t("nav.constructionQs"),
            icon: CircleDollarSign,
            permission: ADMIN_PERMS.constructionQs,
          },
          {
            to: "/admin/construction/variation-orders",
            label: t("nav.variationOrders"),
            icon: FileDiff,
            permission: ADMIN_PERMS.variationOrders,
          },
          {
            to: "/admin/construction/schedule-extensions",
            label: t("nav.scheduleExtensions"),
            icon: CalendarClock,
            permission: ADMIN_PERMS.scheduleExtensions,
          },
          {
            to: "/admin/construction/rfis",
            label: t("nav.rfis"),
            icon: MessageCircleQuestion,
            permission: ADMIN_PERMS.rfis,
          },
          {
            to: "/admin/construction/site-submittals",
            label: t("nav.siteSubmittals"),
            icon: FileCheck,
            permission: ADMIN_PERMS.shopDrawings,
          },
          {
            to: "/admin/construction/material-samples",
            label: t("nav.materialSamples"),
            icon: PackageCheck,
            permission: ADMIN_PERMS.materialSamples,
          },
        ],
      },
      {
        id: "construction-cm",
        label: t("nav.constructionCm"),
        icon: MonitorCheck,
        items: [
          {
            to: "/admin/construction/cm/schedule",
            label: t("construction.cm.area.schedule"),
            icon: ChartNoAxesCombined,
            permission: [
              ADMIN_PERMS.constructionCmPreparation,
              ADMIN_PERMS.constructionTasksManage,
            ],
          },
          {
            to: "/admin/construction/cm/commercial",
            label: t("construction.cm.area.quantityCost"),
            icon: Boxes,
            permission: [
              ADMIN_PERMS.constructionResourceRequestsReview,
              ADMIN_PERMS.constructionQsReview,
            ],
          },
          {
            to: "/admin/construction/cm/quality",
            label: t("construction.cm.area.quality"),
            icon: ClipboardCheck,
            permission: [
              ADMIN_PERMS.constructionQaQcReview,
              ADMIN_PERMS.constructionPunchVerify,
              ADMIN_PERMS.constructionAcceptanceApprove,
              ADMIN_PERMS.constructionAsBuiltApprove,
              ADMIN_PERMS.constructionHandoverComplete,
            ],
          },
          {
            to: "/admin/construction/cm/safety",
            label: t("construction.cm.area.safety"),
            icon: ShieldCheck,
            permission: [ADMIN_PERMS.constructionHseConfirm, ADMIN_PERMS.constructionHseClose],
          },
          {
            to: "/admin/construction/cm/contracts",
            label: t("construction.cm.area.contracts"),
            icon: FileText,
            permission: ADMIN_PERMS.contracts,
          },
        ],
      },
      {
        id: "analytics",
        label: t("nav.analytics"),
        icon: ChartNoAxesCombined,
        items: [
          {
            to: "/admin/kpi",
            label: t("nav.kpi"),
            icon: ChartNoAxesCombined,
            permission: ADMIN_PERMS.kpi,
            end: true,
          },
          {
            to: "/admin/kpi/configuration",
            label: t("nav.kpiConfiguration"),
            icon: SlidersHorizontal,
            permission: ADMIN_PERMS.kpiManage,
          },
        ],
      },
      {
        id: "content",
        label: t("nav.content"),
        icon: FileText,
        items: [
          {
            to: "/admin/activities",
            label: t("nav.activities"),
            icon: FileText,
            permission: ADMIN_PERMS.activities,
          },
          {
            to: "/admin/news",
            label: t("nav.news"),
            icon: Newspaper,
            permission: ADMIN_PERMS.news,
          },
          {
            to: "/admin/projects",
            label: t("nav.websiteProjects"),
            icon: Building2,
            permission: ADMIN_PERMS.projects,
          },
          {
            to: "/admin/services",
            label: t("nav.services"),
            icon: ConciergeBell,
            permission: ADMIN_PERMS.services,
          },
          {
            to: "/admin/recruitment",
            label: t("nav.recruitment"),
            icon: Briefcase,
            permission: ADMIN_PERMS.recruitment,
          },
          {
            to: "/admin/contacts",
            label: t("nav.contacts"),
            icon: Inbox,
            permission: ADMIN_PERMS.contacts,
          },
          {
            to: "/admin/categories",
            label: t("nav.categories"),
            icon: FolderTree,
            permission: ADMIN_PERMS.categories,
          },
        ],
      },
      {
        id: "branding",
        label: t("nav.branding"),
        icon: ImageIcon,
        items: [
          {
            to: "/admin/clients",
            label: t("nav.clients"),
            icon: Handshake,
            permission: ADMIN_PERMS.logos,
          },
          {
            to: "/admin/partners",
            label: t("nav.partners"),
            icon: Building,
            permission: ADMIN_PERMS.logos,
          },
          {
            to: "/admin/suppliers",
            label: t("nav.suppliers"),
            icon: Truck,
            permission: ADMIN_PERMS.logos,
          },
          {
            to: "/admin/awards",
            label: t("nav.awards"),
            icon: Award,
            permission: ADMIN_PERMS.logos,
          },
          { to: "/admin/about", label: t("nav.about"), icon: Info, permission: ADMIN_PERMS.about },
        ],
      },
      {
        id: "processes",
        label: t("nav.processes"),
        icon: Workflow,
        items: [
          {
            to: "/admin/processes/general",
            label: t("proc.general"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/ptcskh",
            label: t("proc.ptcskh"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/dt",
            label: t("proc.dt"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/tk",
            label: t("proc.tk"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/tc",
            label: t("proc.tc"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/ttqtct",
            label: t("proc.ttqtct"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/qlns",
            label: t("proc.qlns"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
          {
            to: "/admin/processes/mhdgncu",
            label: t("proc.mhdgncu"),
            icon: FileText,
            permission: ADMIN_PERMS.processes,
          },
        ],
      },
      {
        id: "users",
        label: t("nav.users"),
        icon: Users,
        items: [
          {
            to: "/admin/users",
            label: t("nav.userManagement"),
            icon: UserCog,
            permission: ADMIN_PERMS.users,
          },
          {
            to: "/admin/roles",
            label: t("nav.roleManagement"),
            icon: ShieldCheck,
            permission: ADMIN_PERMS.rbacRoles,
          },
        ],
      },
      {
        id: "config",
        label: t("nav.config"),
        icon: Cog,
        items: [
          {
            to: "/admin/settings",
            label: t("settings.title"),
            icon: SlidersHorizontal,
            permission: ADMIN_PERMS.settings,
          },
          {
            to: "/admin/translations",
            label: t("nav.translations"),
            icon: Languages,
            permission: [ADMIN_PERMS.translations, ADMIN_PERMS.entityTranslations],
          },
          {
            to: "/admin/master-data",
            label: t("nav.masterData"),
            icon: Database,
            permission: ADMIN_PERMS.masterData,
          },
          {
            to: "/admin/workflows",
            label: t("nav.workflows"),
            icon: Workflow,
            permission: ADMIN_PERMS.workflow,
          },
          {
            to: "/admin/email-templates",
            label: t("set.emailTemplates"),
            icon: Mail,
            permission: ADMIN_PERMS.emailTemplates,
          },
          {
            to: "/admin/email-queue",
            label: t("approvalQueue.page.title"),
            icon: Send,
            permission: ADMIN_PERMS.settings,
          },
          {
            to: "/admin/activity-log",
            label: t("nav.activityLog"),
            icon: History,
            permission: ADMIN_PERMS.activityLog,
          },
        ],
      },
    ],
    [t],
  );

  const groups: NavGroup[] = useMemo(
    () =>
      rawGroups
        .map((g) => {
          const items = g.items.filter((it) => {
            const scopedFinanceReader =
              (permissions.has(ADMIN_PERMS.contractsViewUpstreamAll) ||
                permissions.has(ADMIN_PERMS.contractsViewDownstreamAll)) &&
              !permissions.has(ADMIN_PERMS.contractsViewAll) &&
              !permissions.has(ADMIN_PERMS.contractsManage);
            if (it.to === "/admin/contracts" && scopedFinanceReader) return false;
            if (
              it.to === PROCUREMENT_EXECUTION_PATH &&
              !permissions.has(ADMIN_PERMS.procurement) &&
              !permissions.has(ADMIN_PERMS.procurementWarehouse)
            )
              return false;
            if (it.hideWhen?.some((permission) => permissions.has(permission))) return false;
            return (
              !it.permission ||
              (Array.isArray(it.permission)
                ? it.permission.some((permission) => permissions.has(permission))
                : permissions.has(it.permission as string))
            );
          });
          // The overview never shows a group by itself: it joins one that already has a page.
          const area = overviewAreas.find((id) => departmentAreas[id].groupId === g.id);
          if (items.length && area && hasOverviewContent(area, (code) => permissions.has(code)))
            items.unshift({
              to: overviewPath(area),
              label: t("nav.overview"),
              icon: LayoutList,
              end: true,
            });
          return { ...g, items };
        })
        .filter((g) => g.items.length > 0),
    [rawGroups, permissions, t],
  );

  const visiblePaths = useMemo(
    () => new Set(groups.flatMap((g) => g.items.map((item) => item.to))),
    [groups],
  );

  const showDashboard =
    !dashboardItem.permission || permissions.has(dashboardItem.permission as string);
  const showNotifications =
    !notificationsItem.permission || permissions.has(notificationsItem.permission as string);
  const showWorkPackages =
    !workPackagesItem.permission || permissions.has(workPackagesItem.permission as string);
  const showComplaints = COMPLAINT_PERMS.some((code) => permissions.has(code));
  const showHrRequests = permissions.has(ADMIN_PERMS.hrRequests);

  // Group expand/collapse: keep group containing active route open
  const initialOpen = useMemo(() => {
    const map: Record<string, boolean> = {};
    groups.forEach((g) => {
      map[g.id] = g.items.some((it) =>
        matchesNavRoute(it.to, location.pathname, location.search, it.end),
      );
    });
    return map;
  }, [groups, location.pathname, location.search]);

  const [openGroups, setOpenGroups] = useState<Record<string, boolean>>(initialOpen);
  useEffect(() => {
    setOpenGroups((current) => {
      const next = { ...current };
      groups.forEach((group) => {
        if (
          group.items.some((item) =>
            matchesNavRoute(item.to, location.pathname, location.search, item.end),
          )
        ) {
          next[group.id] = true;
        }
      });
      return next;
    });
  }, [groups, location.pathname, location.search]);

  const menuButtonRef = useRef<HTMLButtonElement>(null);
  const closeButtonRef = useRef<HTMLButtonElement>(null);
  const sidebarRef = useRef<HTMLElement>(null);
  const [jumpOpen, setJumpOpen] = useState(false);
  useEffect(() => {
    if (!open || isDesktop) return;
    const menuButton = menuButtonRef.current;
    const frame = requestAnimationFrame(() => closeButtonRef.current?.focus());
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        setOpen(false);
        return;
      }
      if (event.key !== "Tab" || !sidebarRef.current) return;
      const focusable = Array.from(
        sidebarRef.current.querySelectorAll<HTMLElement>(
          'a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])',
        ),
      ).filter((el) => el.getClientRects().length > 0);
      if (focusable.length === 0) return;
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      const active = document.activeElement as HTMLElement | null;
      if (!active || !sidebarRef.current.contains(active)) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
      } else if (event.shiftKey && active === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && active === last) {
        event.preventDefault();
        first.focus();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener("keydown", onKeyDown);
      menuButton?.focus();
    };
  }, [open, isDesktop]);

  const toggleGroup = (id: string) => setOpenGroups((s) => ({ ...s, [id]: !s[id] }));

  // Breadcrumb: derive from current path against the flat item list.
  const flatItems = useMemo(() => {
    const all: JumpNavEntry[] = [
      { to: dashboardItem.to, label: dashboardItem.label, icon: dashboardItem.icon },
      { to: notificationsItem.to, label: notificationsItem.label, icon: notificationsItem.icon },
      { to: workPackagesItem.to, label: workPackagesItem.label, icon: workPackagesItem.icon },
      { to: myWorkItem.to, label: myWorkItem.label, icon: myWorkItem.icon },
      { to: dailyReportItem.to, label: dailyReportItem.label, icon: dailyReportItem.icon },
      { to: complaintsItem.to, label: complaintsItem.label, icon: complaintsItem.icon },
      { to: hrRequestsItem.to, label: hrRequestsItem.label, icon: hrRequestsItem.icon },
    ];
    // Only visible items: a hidden shortcut must not name the breadcrumb's department.
    for (const g of groups) {
      for (const it of g.items) {
        all.push({ to: it.to, label: it.label, groupLabel: g.label, icon: it.icon });
      }
    }
    return all;
  }, [
    dashboardItem,
    notificationsItem,
    workPackagesItem,
    myWorkItem,
    dailyReportItem,
    complaintsItem,
    hrRequestsItem,
    groups,
  ]);

  const breadcrumb = useMemo(() => {
    const crumbs: { label: string; to?: string }[] = [{ label: t("dash.wo.pageTitle"), to: "/admin" }];
    if (location.pathname === "/admin/approval-delegations") {
      return [
        ...crumbs,
        { label: myWorkItem.label, to: myWorkItem.to },
        { label: t("delegation.title") },
      ];
    }
    // find longest matching route so nested routes still resolve correctly
    const matches = flatItems
      .filter((it) => matchesNavRoute(it.to, location.pathname, location.search))
      .sort((a, b) => b.to.length - a.to.length);
    const current = matches[0];
    if (!current) return crumbs;
    if (current.to === "/admin") return crumbs;
    if (current.groupLabel) crumbs.push({ label: current.groupLabel });
    const [routePath] = current.to.split("?");
    const isNestedDetail = location.pathname !== routePath;
    crumbs.push({ label: current.label, to: isNestedDetail ? current.to : undefined });
    return crumbs;
  }, [flatItems, location.pathname, location.search, myWorkItem, t]);

  // The top items are listed for the breadcrumb even when this account cannot open them.
  const hiddenTopItems = useMemo(
    () => [
      ...(showDashboard ? [] : [dashboardItem.to]),
      ...(showNotifications ? [] : [notificationsItem.to]),
      ...(showWorkPackages ? [] : [myWorkItem.to, dailyReportItem.to, workPackagesItem.to]),
      ...(showComplaints ? [] : [complaintsItem.to]),
      ...(showHrRequests ? [] : [hrRequestsItem.to]),
    ],
    [
      showDashboard,
      showNotifications,
      showWorkPackages,
      showComplaints,
      showHrRequests,
      dashboardItem.to,
      notificationsItem.to,
      myWorkItem.to,
      dailyReportItem.to,
      workPackagesItem.to,
      complaintsItem.to,
      hrRequestsItem.to,
    ],
  );
  const permittedJumpItems = useMemo(
    () =>
      flatItems.filter(
        (item, index) =>
          !hiddenTopItems.includes(item.to) &&
          flatItems.findIndex((other) => other.to === item.to) === index,
      ),
    [flatItems, hiddenTopItems],
  );
  const openResult = (to: string) => {
    setOpen(false);
    navigate(to);
  };

  // Every group has an "Overview", so its tab also names the group.
  const pageName = location.pathname.startsWith("/admin/overview/")
    ? breadcrumb
        .slice(-2)
        .map((crumb) => crumb.label)
        .reverse()
        .join(" · ")
    : breadcrumb[breadcrumb.length - 1]?.label;
  useEffect(() => {
    if (pageName) document.title = `${pageName} · Nicon`;
    return () => {
      document.title = "Nicon";
    };
  }, [pageName]);

  // Keep body scoped so portaled dialogs, popovers and select menus inherit admin tokens.
  useEffect(() => {
    document.body.classList.add("admin-scope");
    return () => {
      document.body.classList.remove("admin-scope");
    };
  }, []);

  const renderItem = (item: NavItem, groupLabel?: string, accentClass?: string) => {
    const matches = matchesNavRoute(item.to, location.pathname, location.search, item.end);
    const active =
      matches &&
      !flatItems.some(
        (other) =>
          other.to.length > item.to.length &&
          matchesNavRoute(other.to, location.pathname, location.search),
      );
    const iconTint = accentClass ?? TOP_ITEM_ICON_COLOR[item.to] ?? "text-slate-400";
    const link = (
      <Link
        key={item.to}
        to={item.to}
        onClick={() => setOpen(false)}
        aria-label={effectiveCollapsed ? item.label : undefined}
        aria-current={active ? "page" : undefined}
        className={cn(
          "relative flex items-center gap-2.5 rounded-lg text-[13px] font-medium transition-[background-color,color,transform,box-shadow] duration-150 ease-out focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-400 pointer-coarse:min-h-11",
          effectiveCollapsed ? "px-2.5 py-2 justify-center" : "px-2.5 py-1.5",
          active
            ? "bg-white/[0.12] font-semibold text-white ring-1 ring-inset ring-white/[0.14] before:absolute before:left-0 before:top-1.5 before:bottom-1.5 before:w-[3px] before:rounded-r-full before:bg-[#EF4444]"
            : "text-slate-300/85 hover:bg-white/[0.07] hover:text-white",
          !active && !effectiveCollapsed && "hover:translate-x-[2px]",
        )}
      >
        <item.icon
          className={cn(
            "h-4 w-4 shrink-0 transition-colors",
            active ? iconTint : iconTint,
            active && "brightness-125",
          )}
          strokeWidth={active ? 2.15 : 1.75}
          aria-hidden
        />
        {!effectiveCollapsed && <span className="min-w-0 leading-snug">{item.label}</span>}
      </Link>
    );
    if (!effectiveCollapsed) return link;
    return (
      <Tooltip key={item.to} delayDuration={150}>
        <TooltipTrigger asChild>{link}</TooltipTrigger>
        <TooltipContent side="right" className="text-xs">
          {groupLabel ? <span className="text-muted-foreground">{groupLabel} · </span> : null}
          <span className="font-medium">{item.label}</span>
        </TooltipContent>
      </Tooltip>
    );
  };

  return (
    <div className="admin-scope min-h-dvh flex bg-workspace">
      <a
        href="#admin-content"
        className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-50 focus:rounded-md focus:border focus:bg-card focus:px-4 focus:py-2 focus:text-sm focus:font-medium"
      >
        {t("nav.skipToContent")}
      </a>
      {/* Sidebar — Deep Modern Navy with jewel color-coded module icons */}
      <aside
        data-admin-sidebar=""
        ref={sidebarRef}
        role={!isDesktop && open ? "dialog" : undefined}
        aria-modal={!isDesktop && open ? true : undefined}
        aria-label={t("dash.wo.pageTitle")}
        className={cn(
          "fixed lg:sticky top-0 left-0 z-40 h-dvh transition-[transform,width,visibility] duration-200 ease-out bg-gradient-to-b from-[#0F172A] via-[#131F38] to-[#0D1526] text-slate-200 border-r border-slate-800/80 shadow-[4px_0_24px_-8px_rgba(15,23,42,0.35)] flex flex-col",
          effectiveCollapsed ? "lg:w-16" : "lg:w-64",
          "w-64",
          open ? "translate-x-0" : "-translate-x-full max-lg:invisible lg:translate-x-0",
        )}
      >
        <div
          className={cn(
            "h-[52px] border-b border-white/[0.08] flex items-center justify-between shrink-0",
            effectiveCollapsed ? "px-2 justify-center" : "px-4",
          )}
        >
          <Link
            to="/admin"
            className="flex items-center gap-2 min-w-0 rounded-lg bg-white px-2.5 py-1 shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-400"
          >
            <img
              src={logoNicon}
              alt="NICON"
              className={cn(
                "w-auto object-contain transition-[height] duration-150",
                effectiveCollapsed ? "h-6" : "h-7",
              )}
            />
          </Link>
          <button
            ref={closeButtonRef}
            type="button"
            onClick={() => setOpen(false)}
            className="flex h-9 w-9 pointer-coarse:h-11 pointer-coarse:w-11 items-center justify-center rounded-md bg-white/10 text-slate-200 transition hover:bg-white/20 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-400 lg:hidden"
            aria-label={t("nav.closeSidebar")}
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <nav className="flex-1 overflow-y-auto px-2.5 pb-5 pt-3 space-y-0.5">
          <>
            {!effectiveCollapsed && (
              <p className="px-2.5 pb-1 pt-0.5 text-xs font-semibold uppercase tracking-[0.08em] text-slate-400/80">
                {t("nav.section.mine")}
              </p>
            )}
            {/* Dashboard */}
            {showDashboard && renderItem(dashboardItem)}
            {showNotifications && renderItem(notificationsItem)}
            {showWorkPackages && renderItem(myWorkItem)}
            {showWorkPackages && renderItem(dailyReportItem)}
            {showWorkPackages && renderItem(workPackagesItem)}
            {showComplaints && renderItem(complaintsItem)}
            {showHrRequests && renderItem(hrRequestsItem)}

            {/* Groups */}
            {groups.map((g, index) => {
              const section = NAV_SECTIONS.find((entry) => entry.groupIds.includes(g.id));
              const startsSection =
                section &&
                !groups.slice(0, index).some((other) => section.groupIds.includes(other.id));
              const groupActive = g.items.some((it) =>
                matchesNavRoute(it.to, location.pathname, location.search, it.end),
              );
              const isOpen = openGroups[g.id] ?? false;
              const groupAccent = GROUP_ICON_COLOR[g.id] ?? "text-slate-300";
              if (effectiveCollapsed) {
                // In collapsed mode: keep direct icon links separated by group with tooltips.
                return (
                  <div key={g.id} className="mt-2 space-y-0.5 border-t border-white/[0.08] pt-2">
                    {g.items.map((item) => renderItem(item, g.label, groupAccent))}
                  </div>
                );
              }
              return (
                <div key={g.id} className="pt-0.5">
                  {startsSection && (
                    <p className="mt-3 border-t border-white/[0.08] px-2.5 pb-1 pt-3 text-xs font-semibold uppercase tracking-[0.08em] text-slate-400/80">
                      {t(section.labelKey)}
                    </p>
                  )}
                  <button
                    onClick={() => toggleGroup(g.id)}
                    aria-expanded={isOpen}
                    aria-controls={`admin-nav-group-${g.id}`}
                    className={cn(
                      "w-full flex items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-[13px] font-medium transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-400 pointer-coarse:min-h-11",
                      groupActive
                        ? "bg-white/[0.08] text-white font-semibold"
                        : "text-slate-300/90 hover:bg-white/[0.06] hover:text-white",
                    )}
                  >
                    <g.icon
                      className={cn("h-4 w-4 shrink-0 transition-colors", groupAccent)}
                      strokeWidth={groupActive ? 2.1 : 1.8}
                      aria-hidden
                    />
                    <span className="min-w-0 flex-1 text-left leading-snug">{g.label}</span>
                    <ChevronDown
                      className={cn(
                        "w-3.5 h-3.5 shrink-0 text-slate-400 transition-transform duration-200 ease-out",
                        isOpen ? "rotate-180 text-white" : "",
                      )}
                      aria-hidden
                    />
                  </button>
                  <div
                    id={`admin-nav-group-${g.id}`}
                    aria-hidden={!isOpen}
                    className={cn(
                      "grid transition-[grid-template-rows,opacity] duration-200 ease-out",
                      isOpen ? "grid-rows-[1fr] opacity-100" : "grid-rows-[0fr] opacity-0",
                    )}
                  >
                    <div className="overflow-hidden">
                      {isOpen && (
                        <div className="ml-4 mt-0.5 space-y-0.5 border-l border-slate-700/80 pl-2 py-0.5">
                          {g.items.map((item) => renderItem(item, g.label, groupAccent))}
                        </div>
                      )}
                    </div>
                  </div>
                </div>
              );
            })}
          </>
        </nav>

        <div className="px-2.5 py-3 border-t border-white/[0.08] space-y-0.5">
          <Link
            to="/"
            title={effectiveCollapsed ? t("nav.viewSite") : undefined}
            className={cn(
              "flex items-center gap-2.5 rounded-lg text-[13px] font-medium hover:bg-white/[0.07] transition-colors duration-150 text-slate-300 hover:text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-400 pointer-coarse:min-h-11",
              effectiveCollapsed ? "px-2.5 py-2 justify-center" : "px-2.5 py-1.5",
            )}
          >
            <ExternalLink className="w-4 h-4 shrink-0 text-sky-400" aria-hidden />{" "}
            {!effectiveCollapsed && t("nav.viewSite")}
          </Link>
          <button
            type="button"
            onClick={logout}
            title={effectiveCollapsed ? t("nav.logout") : undefined}
            className={cn(
              "w-full flex items-center gap-2.5 rounded-lg text-[13px] font-medium hover:bg-rose-500/15 transition-colors duration-150 text-rose-400 hover:text-rose-300 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-rose-400 pointer-coarse:min-h-11",
              effectiveCollapsed ? "px-2.5 py-2 justify-center" : "px-2.5 py-1.5",
            )}
          >
            <LogOut className="w-4 h-4 shrink-0" aria-hidden />{" "}
            {!effectiveCollapsed && t("nav.logout")}
          </button>
        </div>
      </aside>

      {open && (
        <button
          type="button"
          onClick={() => setOpen(false)}
          className="fixed inset-0 z-30 bg-slate-950/45 backdrop-blur-[2px] transition-opacity duration-200 lg:hidden"
          aria-label={t("nav.closeSidebar")}
        />
      )}

      {/* Main — Crisp luminous white topbar + airy porcelain canvas */}
      <div className="flex-1 min-w-0 flex flex-col bg-workspace">
        {/* Compact 52px global topbar modeled after Attio / Midday / Jobber */}
        <header className="sticky top-0 z-20 flex h-[52px] items-center gap-2 border-b border-border/85 bg-white/95 px-4 backdrop-blur-md sm:gap-3 sm:px-5 lg:px-6">
          <button
            ref={menuButtonRef}
            type="button"
            onClick={() => setOpen(true)}
            className="lg:hidden h-9 w-9 pointer-coarse:h-11 pointer-coarse:w-11 rounded-md bg-slate-100 border border-slate-200 hover:bg-slate-200/70 flex items-center justify-center transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            aria-label={t("nav.openSidebar")}
          >
            <Menu className="w-4 h-4" aria-hidden />
          </button>
          <button
            type="button"
            onClick={() => setCollapsed((c) => !c)}
            className="hidden lg:flex h-8 w-8 rounded-md text-slate-500 hover:bg-slate-100 hover:text-slate-900 items-center justify-center transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            aria-label={t("nav.toggleSidebar")}
            title={collapsed ? t("nav.expand") : t("nav.collapse")}
          >
            {collapsed ? (
              <PanelLeftOpen className="w-4 h-4" aria-hidden />
            ) : (
              <PanelLeftClose className="w-4 h-4" aria-hidden />
            )}
          </button>

          {/* Breadcrumb */}
          <nav
            aria-label="breadcrumb"
            className="hidden md:flex min-w-0 items-center gap-1.5 text-[13px] text-muted-foreground"
          >
            {breadcrumb.map((c, i) => {
              const isLast = i === breadcrumb.length - 1;
              return (
                <span key={`${c.label}-${i}`} className="flex items-center gap-1.5 min-w-0">
                  {i > 0 && (
                    <ChevronRight className="w-3.5 h-3.5 shrink-0 opacity-40" aria-hidden />
                  )}
                  {c.to ? (
                    <Link
                      to={c.to}
                      className={cn(
                        "truncate rounded-sm pointer-coarse:py-1 transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
                        isLast &&
                          "font-semibold text-foreground underline-offset-4 hover:underline",
                      )}
                    >
                      {c.label}
                    </Link>
                  ) : (
                    <span className={cn("truncate", isLast && "text-foreground font-semibold")}>
                      {c.label}
                    </span>
                  )}
                </span>
              );
            })}
          </nav>

          <div className="ml-auto flex items-center gap-2 sm:gap-2.5">
            <button
              type="button"
              onClick={() => setJumpOpen(true)}
              aria-label={t("nav.findPage")}
              className="inline-flex h-8 pointer-coarse:h-11 items-center gap-2 rounded-lg border border-border/90 bg-slate-50/85 px-2.5 text-[12.5px] text-slate-500 transition-[border-color,background-color,color] duration-150 hover:border-slate-300 hover:bg-white hover:text-slate-900 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring lg:w-56"
            >
              <Search className="h-3.5 w-3.5 shrink-0 text-slate-400" aria-hidden />
              <span className="hidden lg:inline flex-1 text-left truncate">
                {t("nav.findPage")}
              </span>
              <kbd className="hidden xl:inline-flex items-center rounded border border-border/80 bg-white px-1.5 py-0.5 font-mono text-xs font-medium text-slate-500">
                Ctrl K
              </kbd>
            </button>
            <LanguageToggle />
            <NotificationBell />
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <button
                  type="button"
                  className="group flex items-center gap-2 pl-2 md:border-l md:border-slate-200 rounded-full md:rounded-lg p-1 hover:bg-slate-100/90 transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:min-h-11"
                  aria-label={t("nav.userMenu")}
                >
                  <div className="w-8 h-8 rounded-full bg-gradient-to-br from-[#2563EB] to-[#4F46E5] text-white shadow-sm ring-2 ring-transparent transition-[box-shadow,transform] duration-150 group-hover:ring-blue-200 group-hover:scale-[1.03] flex items-center justify-center font-semibold text-xs">
                    {user?.fullName?.[0]?.toUpperCase() ?? "A"}
                  </div>
                  <div className="hidden md:block text-xs text-left">
                    <p className="font-semibold leading-tight text-foreground">
                      {user?.fullName ?? "Admin"}
                    </p>
                    <p className="text-xs text-muted-foreground">
                      {user?.email ?? "admin@nicon.vn"}
                    </p>
                  </div>
                </button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="w-56">
                <DropdownMenuLabel className="font-normal">
                  <p className="text-sm font-medium">{user?.fullName ?? "Admin"}</p>
                  <p className="text-xs text-muted-foreground">{user?.email ?? "admin@nicon.vn"}</p>
                </DropdownMenuLabel>
                <DropdownMenuSeparator />
                <DropdownMenuItem asChild>
                  <Link to="/my-profile">
                    <UserIcon className="mr-2 h-4 w-4" />
                    {t("nav.myProfile")}
                  </Link>
                </DropdownMenuItem>
                <DropdownMenuItem asChild>
                  <Link to="/my-profile?tab=security">
                    <KeyRound className="mr-2 h-4 w-4" />
                    {t("nav.changePassword")}
                  </Link>
                </DropdownMenuItem>
                <DropdownMenuSeparator />
                <DropdownMenuItem
                  onClick={logout}
                  className="text-destructive focus:text-destructive"
                >
                  <LogOut className="mr-2 h-4 w-4" />
                  {t("nav.logout")}
                </DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
          </div>
        </header>

        <main
          id="admin-content"
          tabIndex={-1}
          className="flex-1 overflow-x-clip bg-workspace p-4 sm:p-5 lg:px-7 lg:py-6"
        >
          <div className="mx-auto w-full max-w-[1560px]">
            <PhotoSummary />
            <VisibleNavContext.Provider value={visiblePaths}>{children}</VisibleNavContext.Provider>
          </div>
        </main>
      </div>
      <CommandJumpDialog
        open={jumpOpen}
        onOpenChange={setJumpOpen}
        items={permittedJumpItems}
        onSelect={openResult}
      />
      <UploadTray />
    </div>
  );
};

export default AdminLayout;
