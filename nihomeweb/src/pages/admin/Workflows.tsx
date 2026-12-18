import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useState } from "react";
import {
  Plus,
  Pencil,
  Trash2,
  Search as SearchIcon,
  ArrowUp,
  ArrowDown,
  ChevronRight,
  Info,
  AlertTriangle,
  Check,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import {
  adminApi,
  type ApprovalPermission,
  type ApprovalPermissionRole,
  type WorkflowConfig,
  type WorkflowStep,
  type WorkflowStepIssue,
  type UpsertWorkflowConfigRequest,
} from "@/services/adminApi";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Textarea } from "@/components/ui/textarea";
import { PageEmpty, PageError, PageLoading, PageNoMatches } from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { statusToneClass } from "@/pages/admin/construction/constructionStatus";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

// Same regex as the backend normalization: lowercase slug, digits, dash / dot.
const IDENTIFIER_RE = /^[a-z0-9][a-z0-9._-]{0,58}[a-z0-9]$|^[a-z0-9]$/;

/** Business actions people pick by name; their technical codes stay out of sight. */
const BUSINESS_ACTIONS = [
  { module: "quotes", action: "approve", labelKey: "workflow.business.quotesApprove" },
  { module: "contracts", action: "sign", labelKey: "workflow.business.contractsSign" },
  {
    module: "contracts",
    action: "purchase-within-limit",
    labelKey: "workflow.business.contractsPurchaseWithinLimit",
  },
  {
    module: "contracts",
    action: "purchase-over-limit",
    labelKey: "workflow.business.contractsPurchaseOverLimit",
  },
  { module: "opportunities", action: "gate1", labelKey: "workflow.business.opportunitiesGate1" },
  { module: "tenders", action: "submit", labelKey: "workflow.business.tendersSubmit" },
  {
    module: "tenders",
    action: "advance-stage",
    labelKey: "workflow.business.tendersAdvanceStage",
  },
  {
    module: "design.concepts",
    action: "approve",
    labelKey: "workflow.business.designConceptsApprove",
  },
  {
    module: "design.shop",
    action: "issue-for-construction",
    labelKey: "workflow.business.designShopIfc",
  },
] as const;
const OTHER_BUSINESS = "other";
const businessKeyOf = (module: string, action: string) => `${module}|${action}`;
/** The permissions offered for a known action; another action offers all of them. */
const PERMISSION_PREFIXES: Record<string, string> = {
  "quotes|approve": "approval.quotes.",
  "contracts|sign": "approval.contracts.",
  "contracts|purchase-within-limit": "approval.purchase-contracts.",
  "contracts|purchase-over-limit": "approval.purchase-contracts.",
  "opportunities|gate1": "approval.opportunities.",
  "tenders|submit": "approval.tenders.",
  "tenders|advance-stage": "approval.tenders.",
  "design.concepts|approve": "design.concepts.",
  "design.shop|issue-for-construction": "approval.ifc.",
};
const ALL_ROLES = "all";
type FilterKind = "group" | "role";
/** Lập → Kiểm tra → Phê duyệt; the server refuses more. The tender stage flow has one step per stage. */
const MAX_APPROVAL_STEPS = 3;
const isTenderStageFlow = (module: string, action: string) =>
  module === "tenders" && action === "advance-stage";
/** These flows pick one approver per step, so their steps take no co-approver permission. */
const ONE_APPROVER_FLOWS = [
  "quotes|approve",
  "tenders|submit",
  "tenders|advance-stage",
  "design.shop|issue-for-construction",
];
const takesCoApprovers = (module: string, action: string) =>
  !ONE_APPROVER_FLOWS.includes(businessKeyOf(module, action));
/** The step's permission, then its co-approver ones, without blanks (as the server reads them). */
const stepPermissions = (step: WorkflowStep) =>
  [step.approverPermission, ...(step.additionalApproverPermissions ?? [])]
    .map((code) => code.trim())
    .filter(Boolean);

type FormData = {
  module: string;
  action: string;
  name: string;
  description: string;
  isActive: boolean;
  sortOrder: number;
  steps: WorkflowStep[];
};

const blankStep = (order: number): WorkflowStep => ({
  order,
  name: "",
  approverPermission: "",
  additionalApproverPermissions: [],
  slaHours: 24,
  requireAllApprovers: false,
  conditionExpression: null,
});

const emptyForm: FormData = {
  module: "",
  action: "",
  name: "",
  description: "",
  isActive: true,
  sortOrder: 0,
  steps: [blankStep(1)],
};

const Workflows = () => {
  const confirmAction = useConfirm();
  const { t, tSource } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.workflowManage);

  const [workflows, setWorkflows] = useState<WorkflowConfig[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [permissions, setPermissions] = useState<ApprovalPermission[]>([]);
  const [query, setQuery] = useState("");

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [w, p] = await Promise.all([
        adminApi.listWorkflows(true),
        adminApi.listApprovalPermissions(),
      ]);
      setWorkflows(w.data);
      setPermissions(p.data);
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  // Who approves, by the permission's plain name.
  const labelKeyOf = useCallback(
    (code: string) => permissions.find((item) => item.code === code)?.labelKey,
    [permissions],
  );
  const permissionLabel = useCallback(
    (code: string) => {
      const key = labelKeyOf(code);
      return key ? t(key) : t("workflow.permissionUnknown");
    },
    [labelKeyOf, t],
  );
  // A blank step is saved under its permission's name in the source language (Vietnamese),
  // whatever language the administrator uses: forms collect source-language content only.
  const defaultStepName = useCallback(
    (code: string) => tSource(labelKeyOf(code) ?? "workflow.permissionUnknown"),
    [labelKeyOf, tSource],
  );

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return workflows;
    return workflows.filter(
      (w) =>
        w.name.toLowerCase().includes(q) ||
        w.steps.some((step) =>
          stepPermissions(step).some((code) => permissionLabel(code).toLowerCase().includes(q)),
        ),
    );
  }, [workflows, query, permissionLabel]);

  // Why nobody can approve a step of an active workflow, in words.
  const issueText = (issue: WorkflowStepIssue, stepNumber: number) =>
    t(`workflow.issue.${issue.issue}`, {
      n: stepNumber,
      permission: permissionLabel(issue.permission),
    });
  const issueFor = (w: WorkflowConfig | undefined, step: WorkflowStep) =>
    w?.stepIssues?.find(
      (issue) => issue.order === step.order && issue.permission === step.approverPermission,
    );

  const renderChain = (w: WorkflowConfig) => {
    const steps = w.steps.toSorted((a, b) => a.order - b.order);
    const issues = steps.flatMap((step, index) => {
      const issue = issueFor(w, step);
      return issue ? [{ issue, n: index + 1 }] : [];
    });
    return (
      <div className="space-y-1.5">
        <ol
          className="flex flex-wrap items-center gap-x-1.5 gap-y-1"
          aria-label={t("workflow.field.chain")}
        >
          {steps.map((step, index) => {
            const issue = issueFor(w, step);
            const blocked = issue != null;
            return (
              <li
                key={`${step.order}-${step.approverPermission}`}
                className="flex items-center gap-1.5"
              >
                {index > 0 && (
                  <ChevronRight
                    className="h-3.5 w-3.5 shrink-0 text-muted-foreground"
                    aria-hidden
                  />
                )}
                <span
                  className={
                    blocked
                      ? "inline-flex items-center gap-1.5 rounded-lg border border-danger/30 bg-danger-soft px-2.5 py-1 text-xs"
                      : "inline-flex items-center gap-1.5 rounded-lg border border-info/30 bg-info-soft px-2.5 py-1 text-xs"
                  }
                >
                  {blocked ? (
                    <AlertTriangle
                      className="h-3.5 w-3.5 shrink-0 text-danger-strong"
                      aria-hidden
                    />
                  ) : (
                    <span className="flex h-4 w-4 shrink-0 items-center justify-center rounded-full bg-info font-mono text-[11px] font-semibold tabular-nums text-white">
                      {groupNumber(index + 1)}
                    </span>
                  )}
                  <span className="font-medium text-foreground">
                    {stepPermissions(step).map(permissionLabel).join(" + ")}
                  </span>
                </span>
              </li>
            );
          })}
        </ol>
        {issues.length > 0 && (
          <ul className="space-y-0.5 text-xs text-destructive" data-testid="wf-step-issues">
            {issues.map(({ issue, n }) => (
              <li key={`${issue.order}-${issue.permission}`}>{issueText(issue, n)}</li>
            ))}
          </ul>
        )}
      </div>
    );
  };

  const visibleIds = useMemo(() => filtered.map((w) => w.id), [filtered]);
  const {
    selectedIds,
    bulkDeleting,
    allVisibleSelected,
    someVisibleSelected,
    toggleAllVisible,
    toggleOne,
    clearSelection,
    handleBulkDelete,
  } = useBulkSelection<number>({
    visibleIds,
    deleteOne: (id) => adminApi.deleteWorkflow(id),
    onAfter: async () => {
      await load();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [query, clearSelection]);

  // -------- dialog / form --------
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormData>(emptyForm);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  // Narrows the permission lists to what a role or role group grants; a step still stores permissions.
  const [roleFilter, setRoleFilter] = useState(ALL_ROLES);
  const [filterKind, setFilterKind] = useState<FilterKind>("group");
  const roleChoices = useMemo(() => {
    const roles = new Map<number, ApprovalPermissionRole>();
    const groups = new Map<number, string>();
    for (const { roles: granting } of permissions) {
      for (const role of granting) {
        roles.set(role.roleId, role);
        if (role.groupId !== null && role.groupLabelKey)
          groups.set(role.groupId, role.groupLabelKey);
      }
    }
    return { roles: [...roles.values()], groups: [...groups] };
  }, [permissions]);
  const activeKind: FilterKind = roleChoices.groups.length === 0 ? "role" : filterKind;
  const grantedByFilter = (item: ApprovalPermission) => {
    const [kind, id] = roleFilter.split(":");
    if (roleFilter === ALL_ROLES) return true;
    return item.roles.some((role) =>
      kind === "group" ? role.groupId === Number(id) : role.roleId === Number(id),
    );
  };

  // Which business action the form is for: a known one, "other" (codes typed by hand), or
  // none yet. Each business action has one workflow, so the ones in use are offered disabled.
  const [otherBusiness, setOtherBusiness] = useState(false);
  const business = useMemo(() => {
    if (otherBusiness) return OTHER_BUSINESS;
    if (!form.module && !form.action) return "";
    const known = BUSINESS_ACTIONS.find(
      (item) => item.module === form.module && item.action === form.action,
    );
    return known ? businessKeyOf(known.module, known.action) : OTHER_BUSINESS;
  }, [form.module, form.action, otherBusiness]);
  const editingWorkflow = useMemo(
    () => workflows.find((workflow) => workflow.id === editingId),
    [workflows, editingId],
  );
  const takenBusiness = useMemo(
    () =>
      new Set(
        workflows
          .filter((workflow) => workflow.id !== editingId)
          .map((workflow) => businessKeyOf(workflow.module, workflow.action)),
      ),
    [workflows, editingId],
  );
  // A name equal to a business action's label was filled in by the form, so it follows
  // the action; a name the administrator typed is kept.
  const isActionLabel = (name: string) =>
    BUSINESS_ACTIONS.some((item) => [tSource(item.labelKey), t(item.labelKey)].includes(name));
  const chooseBusiness = (value: string) => {
    const nameFor = (prevName: string, label: string) =>
      prevName.trim() && !isActionLabel(prevName) ? prevName : label;
    if (value === OTHER_BUSINESS) {
      setOtherBusiness(true);
      setForm((prev) => ({ ...prev, module: "", action: "", name: nameFor(prev.name, "") }));
      return;
    }
    const known = BUSINESS_ACTIONS.find(
      (item) => businessKeyOf(item.module, item.action) === value,
    );
    if (!known) return;
    setOtherBusiness(false);
    setForm((prev) => ({
      ...prev,
      module: known.module,
      action: known.action,
      // Named after the business action in the source language, unless the user named it.
      name: nameFor(prev.name, tSource(known.labelKey)),
    }));
  };

  const openCreate = () => {
    setEditingId(null);
    setOtherBusiness(false);
    setForm({ ...emptyForm, sortOrder: workflows.length });
    setFormError(null);
    setRoleFilter(ALL_ROLES);
    setDialogOpen(true);
  };
  const openEdit = (wf: WorkflowConfig) => {
    setEditingId(wf.id);
    setOtherBusiness(
      !BUSINESS_ACTIONS.some((item) => item.module === wf.module && item.action === wf.action),
    );
    setForm({
      module: wf.module,
      action: wf.action,
      name: wf.name,
      description: wf.description ?? "",
      isActive: wf.isActive,
      sortOrder: wf.sortOrder,
      steps: wf.steps.length > 0 ? wf.steps.map((s) => ({ ...s })) : [blankStep(1)],
    });
    setFormError(null);
    setRoleFilter(ALL_ROLES);
    setDialogOpen(true);
  };

  // A step still named after its previous permission takes the new permission's name.
  const changeStepPermission = (index: number, code: string) => {
    setForm((prev) => ({
      ...prev,
      steps: prev.steps.map((step, i) => {
        if (i !== index) return step;
        const followsPrevious =
          step.approverPermission !== "" && step.name === defaultStepName(step.approverPermission);
        return { ...step, approverPermission: code, name: followsPrevious ? "" : step.name };
      }),
    }));
  };

  // The permissions of the chosen action, each with how many people could be picked.
  const permissionOptions = (selected: string, taken: string[] = []) => {
    const prefix = PERMISSION_PREFIXES[businessKeyOf(form.module, form.action)] ?? "";
    const offered = permissions.filter(
      (item) =>
        item.code === selected ||
        (item.code.startsWith(prefix) && !taken.includes(item.code) && grantedByFilter(item)),
    );
    return (
      <>
        {offered.map((item) => (
          <SelectItem key={item.code} value={item.code}>
            {t(item.labelKey)}
          </SelectItem>
        ))}
        {selected && !labelKeyOf(selected) && (
          <SelectItem value={selected}>{t("workflow.permissionUnknown")}</SelectItem>
        )}
      </>
    );
  };

  // Who holds the permission today, so ADMIN sees what a change in Phân quyền does.
  const holdersOf = (code: string) => {
    const people = permissions.find((item) => item.code === code)?.people ?? [];
    if (people.length === 0) return null;
    return (
      <p className="mt-1.5 text-xs text-muted-foreground">
        <span className="font-medium text-foreground">{t("workflow.approversLabel")}: </span>
        {people.join(", ")}
      </p>
    );
  };

  const patchStep = (index: number, patch: Partial<WorkflowStep>) => {
    setForm((prev) => ({
      ...prev,
      steps: prev.steps.map((s, i) => (i === index ? { ...s, ...patch } : s)),
    }));
  };
  const stepLimitReached =
    form.steps.length >= MAX_APPROVAL_STEPS && !isTenderStageFlow(form.module, form.action);
  const addStep = () => {
    setForm((prev) => {
      if (prev.steps.length >= MAX_APPROVAL_STEPS && !isTenderStageFlow(prev.module, prev.action))
        return prev;
      return { ...prev, steps: [...prev.steps, blankStep(prev.steps.length + 1)] };
    });
  };
  const removeStep = (index: number) => {
    setForm((prev) => {
      if (prev.steps.length <= 1) return prev;
      return {
        ...prev,
        steps: prev.steps.filter((_, i) => i !== index).map((s, i) => ({ ...s, order: i + 1 })),
      };
    });
  };
  const moveStep = (index: number, direction: -1 | 1) => {
    setForm((prev) => {
      const next = [...prev.steps];
      const target = index + direction;
      if (target < 0 || target >= next.length) return prev;
      [next[index], next[target]] = [next[target], next[index]];
      return { ...prev, steps: next.map((s, i) => ({ ...s, order: i + 1 })) };
    });
  };

  const submit = async () => {
    setFormError(null);
    const module = form.module.trim().toLowerCase();
    const action = form.action.trim().toLowerCase();
    const name = form.name.trim();
    if (!business) {
      setFormError(t("workflow.businessRequired"));
      return;
    }
    if (!module || !action || !name) {
      setFormError(t("form.required"));
      return;
    }
    if (!IDENTIFIER_RE.test(module) || !IDENTIFIER_RE.test(action)) {
      setFormError(t("workflow.identifierInvalid"));
      return;
    }
    if (form.steps.length === 0) {
      setFormError(t("workflow.stepsRequired"));
      return;
    }
    if (form.steps.some((s) => !s.approverPermission)) {
      setFormError(t("workflow.stepPermissionRequired"));
      return;
    }
    const payload: UpsertWorkflowConfigRequest = {
      module,
      action,
      name,
      description: form.description.trim() || null,
      isActive: form.isActive,
      sortOrder: Number.isFinite(form.sortOrder) ? Math.max(0, form.sortOrder) : 0,
      steps: form.steps.map((s, i) => ({
        order: i + 1,
        // An unnamed step reads as its permission.
        name: s.name.trim() || defaultStepName(s.approverPermission),
        approverPermission: s.approverPermission,
        additionalApproverPermissions: takesCoApprovers(module, action)
          ? (s.additionalApproverPermissions ?? []).filter(Boolean)
          : [],
        slaHours: Number.isFinite(s.slaHours) ? Math.max(0, s.slaHours) : 0,
        requireAllApprovers: s.requireAllApprovers,
        conditionExpression: s.conditionExpression?.trim() || null,
      })),
    };
    setSaving(true);
    try {
      if (editingId != null) {
        await adminApi.updateWorkflow(editingId, payload);
        toast({ title: t("form.updated") });
      } else {
        await adminApi.createWorkflow(payload);
        toast({ title: t("form.created") });
      }
      setDialogOpen(false);
      await load();
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  const remove = async (wf: WorkflowConfig) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteWorkflow(wf.id);
      toast({ title: t("form.deleted") });
      await load();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    }
  };

  if (loading) {
    return (
      <AdminLayout>
        <div className="p-4 sm:p-6">
          <PageLoading />
        </div>
      </AdminLayout>
    );
  }
  if (error) {
    return (
      <AdminLayout>
        <div className="p-4 sm:p-6">
          <PageError message={error} onRetry={() => void load()} />
        </div>
      </AdminLayout>
    );
  }

  const statusPill = (w: WorkflowConfig) => (
    <span className={statusToneClass(w.isActive ? "success" : "muted")}>
      {w.isActive ? t("common.on") : t("common.off")}
    </span>
  );

  const rowActions = (w: WorkflowConfig) =>
    canManage && (
      <div className="flex flex-wrap justify-end gap-1 xl:flex-nowrap">
        <Button variant="ghost" size="sm" onClick={() => openEdit(w)}>
          <Pencil className="mr-1 h-3.5 w-3.5" /> {t("common.edit")}
        </Button>
        <Button
          variant="ghost"
          size="sm"
          onClick={() => remove(w)}
          className="text-destructive hover:text-destructive"
        >
          <Trash2 className="mr-1 h-3.5 w-3.5" /> {t("common.delete")}
        </Button>
      </div>
    );

  const selectBox = (w: WorkflowConfig) =>
    canManage && (
      <Checkbox
        checked={selectedIds.has(w.id)}
        onCheckedChange={(v) => toggleOne(w.id, v === true)}
        aria-label={`${t("common.selectItem")} · ${w.name}`}
      />
    );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("workflow.title")}
          count={workflows.length}
          description={t("workflow.subtitle")}
          actions={
            canManage && (
              <Button onClick={openCreate}>
                <Plus className="mr-1.5 h-4 w-4" /> {t("workflow.newWorkflow")}
              </Button>
            )
          }
        />

        {canManage && (
          <BulkActionBar
            selectedCount={selectedIds.size}
            bulkDeleting={bulkDeleting}
            onClear={clearSelection}
            onBulkDelete={() => void handleBulkDelete()}
          />
        )}

        <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
          <div className="flex flex-wrap items-center gap-2 border-b p-3">
            <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
              <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                id="wf-search"
                aria-label={t("common.search")}
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder={t("workflow.searchByNameOrPermission")}
                className="pl-9"
              />
            </div>
          </div>

          {filtered.length === 0 ? (
            <div className="p-3">
              {workflows.length === 0 ? (
                <PageEmpty
                  message={t("workflow.empty")}
                  action={
                    canManage && (
                      <Button size="sm" onClick={openCreate}>
                        <Plus className="mr-1.5 h-4 w-4" /> {t("workflow.newWorkflow")}
                      </Button>
                    )
                  }
                />
              ) : (
                <PageNoMatches onClear={() => setQuery("")} />
              )}
            </div>
          ) : (
            <>
              <ul className="divide-y xl:hidden">
                {filtered.map((w) => (
                  <li key={w.id} className="flex items-start gap-3 p-4">
                    {canManage && <div className="pt-0.5">{selectBox(w)}</div>}
                    <div className="min-w-0 flex-1 space-y-2">
                      <div className="flex flex-wrap items-center gap-2">
                        <p className="break-words font-medium">{w.name}</p>
                        {statusPill(w)}
                      </div>
                      {w.description && (
                        <p
                          className="line-clamp-2 break-words text-sm text-muted-foreground"
                          title={w.description}
                        >
                          {w.description}
                        </p>
                      )}
                      {renderChain(w)}
                      {rowActions(w)}
                    </div>
                  </li>
                ))}
              </ul>

              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full text-sm">
                  <thead className="border-b bg-muted/40 text-left text-muted-foreground">
                    <tr>
                      {canManage && (
                        <th className="w-10 px-4 py-2.5">
                          <Checkbox
                            checked={
                              allVisibleSelected
                                ? true
                                : someVisibleSelected
                                  ? "indeterminate"
                                  : false
                            }
                            onCheckedChange={(v) => toggleAllVisible(v === true)}
                            aria-label={t("common.selectAll")}
                          />
                        </th>
                      )}
                      <th className="w-[34%] px-4 py-2.5 font-medium">
                        {t("workflow.field.name")}
                      </th>
                      <th className="px-4 py-2.5 font-medium">{t("workflow.field.chain")}</th>
                      <th className="whitespace-nowrap px-4 py-2.5 font-medium">
                        {t("workflow.field.isActive")}
                      </th>
                      {canManage && (
                        <th className="w-52 px-4 py-2.5">
                          <span className="sr-only">{t("common.actions")}</span>
                        </th>
                      )}
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {filtered.map((w) => (
                      <tr key={w.id} className="align-top hover:bg-muted/40">
                        {canManage && <td className="px-4 py-3">{selectBox(w)}</td>}
                        <td className="px-4 py-3">
                          <p className="font-medium">{w.name}</p>
                          {w.description && (
                            <p
                              className="mt-0.5 line-clamp-1 max-w-prose text-xs text-muted-foreground"
                              title={w.description}
                            >
                              {w.description}
                            </p>
                          )}
                        </td>
                        <td className="px-4 py-3">{renderChain(w)}</td>
                        <td className="px-4 py-3">{statusPill(w)}</td>
                        {canManage && <td className="px-4 py-2">{rowActions(w)}</td>}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </section>
      </div>

      <Dialog
        open={dialogOpen}
        onOpenChange={(open) => {
          setDialogOpen(open);
          if (!open) {
            setEditingId(null);
            setFormError(null);
          }
        }}
      >
        <DialogContent className="w-[95vw] max-w-2xl max-h-[90vh] overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>
              {editingId != null ? t("workflow.editModalTitle") : t("workflow.createModalTitle")}
            </DialogTitle>
            <DialogDescription>{t("workflow.dialogIntroPermission")}</DialogDescription>
          </DialogHeader>

          <div className="space-y-5">
            {/* 1. What is approved */}
            <FieldScope className="space-y-1.5">
              <Label htmlFor="wf-business">{t("workflow.field.business")} *</Label>
              <Select value={business} onValueChange={chooseBusiness}>
                <SelectTrigger id="wf-business" data-testid="wf-business">
                  <SelectValue placeholder={t("workflow.businessPlaceholder")} />
                </SelectTrigger>
                <SelectContent>
                  {BUSINESS_ACTIONS.map((item) => {
                    const key = businessKeyOf(item.module, item.action);
                    const taken = takenBusiness.has(key);
                    return (
                      <SelectItem key={key} value={key} disabled={taken}>
                        {t(item.labelKey)}
                        {taken ? ` · ${t("workflow.business.taken")}` : ""}
                      </SelectItem>
                    );
                  })}
                  <SelectItem value={OTHER_BUSINESS}>{t("workflow.business.other")}</SelectItem>
                </SelectContent>
              </Select>
              {business === businessKeyOf("quotes", "approve") && (
                <p className="flex gap-2 rounded-md border bg-muted/40 p-2.5 text-xs text-foreground">
                  <Info className="mt-0.5 h-3.5 w-3.5 shrink-0 text-muted-foreground" aria-hidden />
                  {t("workflow.quoteRulePermission")}
                </p>
              )}
            </FieldScope>

            {business === OTHER_BUSINESS && (
              <div className="space-y-2 rounded-md border border-dashed p-3">
                <p className="text-xs font-medium">{t("workflow.technicalCodes")}</p>
                <div className="grid gap-3 sm:grid-cols-2">
                  <div className="space-y-1.5">
                    <Label htmlFor="wf-module" className="text-xs">
                      {t("workflow.field.module")} *
                    </Label>
                    <Input
                      id="wf-module"
                      value={form.module}
                      onChange={(e) => setForm({ ...form, module: e.target.value.toLowerCase() })}
                      placeholder="procurement.rfq"
                      className="h-9 font-mono"
                    />
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="wf-action" className="text-xs">
                      {t("workflow.field.action")} *
                    </Label>
                    <Input
                      id="wf-action"
                      value={form.action}
                      onChange={(e) => setForm({ ...form, action: e.target.value.toLowerCase() })}
                      placeholder="award"
                      className="h-9 font-mono"
                    />
                  </div>
                </div>
                <p className="text-xs text-muted-foreground">{t("workflow.identifierHint")}</p>
              </div>
            )}

            {/* 2. Name and note */}
            <div className="space-y-3">
              <div className="space-y-1.5">
                <Label htmlFor="wf-name">{t("workflow.field.name")} *</Label>
                <Input
                  id="wf-name"
                  value={form.name}
                  onChange={(e) => setForm({ ...form, name: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="wf-description">{t("workflow.field.descriptionOptional")}</Label>
                <Textarea
                  id="wf-description"
                  value={form.description}
                  onChange={(e) => setForm({ ...form, description: e.target.value })}
                  rows={2}
                />
              </div>
            </div>

            {/* 3. Who approves, in order */}
            <section className="space-y-2" aria-labelledby="wf-steps-title">
              <div className="flex items-center justify-between gap-2">
                <h4 id="wf-steps-title" className="text-sm font-semibold">
                  {t("workflow.stepsTitle")}
                </h4>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  onClick={addStep}
                  disabled={stepLimitReached}
                  aria-describedby={stepLimitReached ? "wf-steps-limit" : undefined}
                >
                  <Plus className="mr-1 h-3.5 w-3.5" /> {t("workflow.addStep")}
                </Button>
              </div>
              {stepLimitReached && (
                <p id="wf-steps-limit" className="text-xs text-muted-foreground">
                  {t("workflow.stepsLimit", { max: MAX_APPROVAL_STEPS })}
                </p>
              )}
              {roleChoices.roles.length > 0 && (
                <div className="space-y-2 rounded-lg border bg-muted/30 p-3">
                  <div className="flex items-start justify-between gap-2">
                    <div className="space-y-0.5">
                      <p className="text-sm font-medium">{t("workflow.roleFilter.label")}</p>
                      <p className="text-xs text-muted-foreground">
                        {t("workflow.roleFilter.hint")}
                      </p>
                    </div>
                    {roleFilter !== ALL_ROLES && (
                      <Button
                        type="button"
                        size="sm"
                        variant="ghost"
                        className="shrink-0"
                        onClick={() => setRoleFilter(ALL_ROLES)}
                      >
                        {t("workflow.roleFilter.clear")}
                      </Button>
                    )}
                  </div>
                  <Tabs
                    value={activeKind}
                    onValueChange={(kind) => {
                      setFilterKind(kind as FilterKind);
                      setRoleFilter(ALL_ROLES);
                    }}
                  >
                    <TabsList className="grid w-full grid-cols-2">
                      <TabsTrigger value="group" disabled={roleChoices.groups.length === 0}>
                        {t("workflow.roleFilter.groups")} ({roleChoices.groups.length})
                      </TabsTrigger>
                      <TabsTrigger value="role">
                        {t("workflow.roleFilter.roles")} ({roleChoices.roles.length})
                      </TabsTrigger>
                    </TabsList>
                    {(["group", "role"] as const).map((kind) => (
                      <TabsContent key={kind} value={kind} className="mt-2">
                        <div className="flex max-h-28 flex-wrap gap-1.5 overflow-y-auto">
                          {(kind === "group"
                            ? roleChoices.groups.map(([id, labelKey]) => ({
                                value: `group:${id}`,
                                label: t(labelKey),
                              }))
                            : roleChoices.roles.map((role) => ({
                                value: `role:${role.roleId}`,
                                label: role.labelKey ? t(role.labelKey) : role.name,
                              }))
                          ).map((choice) => {
                            const active = roleFilter === choice.value;
                            return (
                              <button
                                key={choice.value}
                                type="button"
                                aria-pressed={active}
                                onClick={() => setRoleFilter(active ? ALL_ROLES : choice.value)}
                                className={cn(
                                  "inline-flex items-center gap-1 rounded-full border px-3 py-1 text-xs transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:min-h-11",
                                  active
                                    ? "border-primary bg-primary/10 font-medium text-foreground"
                                    : "bg-background text-muted-foreground hover:text-foreground",
                                )}
                              >
                                {active && <Check className="h-3 w-3" aria-hidden="true" />}
                                {choice.label}
                              </button>
                            );
                          })}
                        </div>
                      </TabsContent>
                    ))}
                  </Tabs>
                </div>
              )}
              <ol className="space-y-2">
                {form.steps.map((step, idx) => (
                  <li
                    key={idx}
                    className="space-y-3 rounded-md border bg-card p-3"
                    data-testid={`wf-step-${idx}`}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="inline-flex items-center gap-2 text-sm font-semibold">
                        <span
                          className="inline-flex h-6 w-6 items-center justify-center rounded-full bg-muted text-xs tabular-nums"
                          aria-hidden
                        >
                          {groupNumber(idx + 1)}
                        </span>
                        {t("workflow.stepTitle", { n: idx + 1 })}
                      </span>
                      <div className="inline-flex shrink-0 items-center">
                        <Button
                          type="button"
                          size="icon"
                          variant="ghost"
                          onClick={() => moveStep(idx, -1)}
                          disabled={idx === 0}
                          aria-label={t("workflow.moveUp")}
                          className="h-8 w-8"
                        >
                          <ArrowUp className="h-3.5 w-3.5" />
                        </Button>
                        <Button
                          type="button"
                          size="icon"
                          variant="ghost"
                          onClick={() => moveStep(idx, 1)}
                          disabled={idx === form.steps.length - 1}
                          aria-label={t("workflow.moveDown")}
                          className="h-8 w-8"
                        >
                          <ArrowDown className="h-3.5 w-3.5" />
                        </Button>
                        <Button
                          type="button"
                          size="icon"
                          variant="ghost"
                          onClick={() => removeStep(idx)}
                          disabled={form.steps.length <= 1}
                          aria-label={t("common.delete")}
                          className="h-8 w-8 text-destructive hover:text-destructive"
                        >
                          <Trash2 className="h-3.5 w-3.5" />
                        </Button>
                      </div>
                    </div>
                    <FieldScope className="space-y-1">
                      <Label className="text-xs">{t("workflow.field.approverPermission")} *</Label>
                      <Select
                        value={step.approverPermission}
                        onValueChange={(v) => changeStepPermission(idx, v)}
                      >
                        <SelectTrigger>
                          <SelectValue placeholder={t("workflow.permissionPlaceholder")} />
                        </SelectTrigger>
                        <SelectContent>{permissionOptions(step.approverPermission)}</SelectContent>
                      </Select>
                      <p className="text-xs text-muted-foreground">
                        {t("workflow.approverPermissionHint")}
                      </p>
                      {holdersOf(step.approverPermission)}
                      {(() => {
                        // The saved step's problem, while its permission is unchanged in the form.
                        const issue = issueFor(editingWorkflow, step);
                        return issue ? (
                          <p role="alert" className="text-xs text-destructive">
                            {issueText(issue, idx + 1)}
                          </p>
                        ) : null;
                      })()}
                    </FieldScope>
                    {takesCoApprovers(form.module, form.action) && (
                      <FieldScope className="space-y-1.5">
                        <Label className="text-xs">{t("workflow.field.coPermissions")}</Label>
                        {(step.additionalApproverPermissions ?? []).map((code, coIdx) => {
                          const list = step.additionalApproverPermissions ?? [];
                          return (
                            <div key={coIdx} className="space-y-1">
                              <div className="flex items-center gap-1">
                                <Select
                                  value={code}
                                  onValueChange={(v) =>
                                    patchStep(idx, {
                                      additionalApproverPermissions: list.map((c, i) =>
                                        i === coIdx ? v : c,
                                      ),
                                    })
                                  }
                                >
                                  <SelectTrigger
                                    aria-label={t("workflow.field.coPermission", { n: coIdx + 1 })}
                                  >
                                    <SelectValue
                                      placeholder={t("workflow.permissionPlaceholder")}
                                    />
                                  </SelectTrigger>
                                  <SelectContent>
                                    {permissionOptions(code, stepPermissions(step))}
                                  </SelectContent>
                                </Select>
                                <Button
                                  type="button"
                                  size="icon"
                                  variant="ghost"
                                  onClick={() =>
                                    patchStep(idx, {
                                      additionalApproverPermissions: list.filter(
                                        (_, i) => i !== coIdx,
                                      ),
                                    })
                                  }
                                  aria-label={t("workflow.removeCoPermission")}
                                  className="h-8 w-8 shrink-0 text-destructive hover:text-destructive"
                                >
                                  <Trash2 className="h-3.5 w-3.5" />
                                </Button>
                              </div>
                              {holdersOf(code)}
                            </div>
                          );
                        })}
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          onClick={() =>
                            patchStep(idx, {
                              additionalApproverPermissions: [
                                ...(step.additionalApproverPermissions ?? []),
                                "",
                              ],
                            })
                          }
                        >
                          <Plus className="mr-1 h-3.5 w-3.5" />
                          {t("workflow.addCoPermission")}
                        </Button>
                        <p className="text-xs text-muted-foreground">
                          {t("workflow.coPermissionHint")}
                        </p>
                      </FieldScope>
                    )}
                    <div className="grid gap-3 sm:grid-cols-2">
                      <FieldScope className="space-y-1">
                        <Label className="text-xs">{t("workflow.field.stepNameOptional")}</Label>
                        <Input
                          value={step.name}
                          onChange={(e) => patchStep(idx, { name: e.target.value })}
                          placeholder={
                            step.approverPermission
                              ? defaultStepName(step.approverPermission)
                              : undefined
                          }
                          className="h-9"
                        />
                      </FieldScope>
                      <FieldScope className="space-y-1">
                        <Label className="text-xs">{t("workflow.field.deadlineHours")}</Label>
                        <Input
                          type="number"
                          min={0}
                          inputMode="numeric"
                          value={step.slaHours}
                          onChange={(e) =>
                            patchStep(idx, { slaHours: Number(e.target.value) || 0 })
                          }
                          className="h-9"
                        />
                        <p className="text-xs text-muted-foreground">
                          {t("workflow.deadlineHint")}
                        </p>
                      </FieldScope>
                      <FieldScope className="flex items-start gap-2 sm:col-span-2">
                        <FieldControl>
                          <Checkbox
                            checked={step.requireAllApprovers}
                            onCheckedChange={(v) =>
                              patchStep(idx, { requireAllApprovers: v === true })
                            }
                            className="mt-0.5"
                          />
                        </FieldControl>
                        <Label className="text-xs font-normal leading-snug">
                          {t("workflow.field.everyHolderMustApprove")}
                        </Label>
                      </FieldScope>
                    </div>
                  </li>
                ))}
              </ol>
            </section>

            {/* 4. In use */}
            <div className="flex items-start gap-3 rounded-md border p-3">
              <Switch
                id="wf-active"
                checked={form.isActive}
                onCheckedChange={(checked) => setForm({ ...form, isActive: checked })}
              />
              <div className="space-y-0.5">
                <Label htmlFor="wf-active" className="text-sm font-medium">
                  {t("workflow.field.activeNow")}
                </Label>
                <p className="text-xs text-muted-foreground">{t("workflow.activeHint")}</p>
              </div>
            </div>

            {formError && (
              <p role="alert" className="text-sm text-destructive">
                {formError}
              </p>
            )}
          </div>

          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button variant="outline" onClick={() => setDialogOpen(false)} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void submit()} disabled={saving}>
              {saving ? t("common.saving") : t("workflow.saveWorkflow")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default Workflows;
