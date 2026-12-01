import { useUiError } from "@/hooks/useUiError";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { getUiError } from "@/lib/apiError";
import { useEffect, useMemo, useRef, useState } from "react";
import { useMutation, useQueries, useQuery, useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { useParams } from "react-router-dom";
import {
  ChevronDown,
  FolderTree,
  GitCompareArrows,
  ListChecks,
  Pencil,
  Plus,
  Search,
  ShieldCheck,
  Trash2,
  Users,
  Download,
} from "lucide-react";
import RoleGroupPermissionsDialog from "./RoleGroupPermissionsDialog";
import RoleGroupEditorDialog from "./RoleGroupEditorDialog";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import AdminLayout from "@/components/layout/AdminLayout";
import { Can } from "@/components/auth/Can";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { saveBlob } from "@/lib/boqWorkbook";
import { extractDownloadError } from "@/lib/apiError";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { TRANSLATIONS_CHANGED_EVENT, useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import type { DeletionImpactResponse } from "@/services/adminApi";
import {
  rbacApi,
  type PermissionResponse,
  type RoleGroupResponse,
  type RolePermissionsResponse,
  type RoleResponse,
} from "@/services/rbacApi";

const PERM_MANAGE = "rbac.roles.manage";
// Mirror of backend CreateRoleRequest regex.
const ROLE_CODE_RE = /^[A-Z][A-Z0-9_]{1,49}$/;

type DirtyMap = Record<number, Set<string>>;

// useQueries returns a new result array on each render. Only combine its
// data, so structural sharing keeps the draft-sync dependency stable.
function combineRolePermissionData(
  results: readonly { data: RolePermissionsResponse | undefined }[],
) {
  return results.map((result) => result.data);
}

function setsEqual(a: Set<string>, b: Set<string>) {
  if (a.size !== b.size) return false;
  for (const v of a) if (!b.has(v)) return false;
  return true;
}

export default function RoleList() {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const queryClient = useQueryClient();
  const { has } = usePermissions();
  const canManage = has(PERM_MANAGE);

  const rolesQuery = useQuery({
    queryKey: ["rbac", "roles"],
    queryFn: async () => (await rbacApi.listRoles()).data,
  });
  const permsQuery = useQuery({
    queryKey: ["rbac", "permissions"],
    queryFn: async () => (await rbacApi.listPermissions()).data,
  });
  const groupsQuery = useQuery({
    queryKey: ["rbac", "roleGroups"],
    queryFn: async () => (await rbacApi.listRoleGroups()).data,
  });

  // DEPT_HEAD keeps one permission set per department; the matrix shows the chosen department's set.
  const [deptHeadGroupId, setDeptHeadGroupId] = useState<number | null>(null);
  const hasDepartmentRole = rolesQuery.data?.some((r) => r.grantsByDepartment) ?? false;
  const deptGroupId = deptHeadGroupId ?? groupsQuery.data?.[0]?.id ?? null;
  const scopeOf = (roleId: number) =>
    rolesQuery.data?.find((r) => r.id === roleId)?.grantsByDepartment ? deptGroupId : null;
  const allRoles = rolesQuery.data ?? [];
  const rolePermissionData = useQueries({
    queries: allRoles.map((role) => {
      const scope = role.grantsByDepartment ? deptGroupId : null;
      return {
        queryKey: ["rbac", "rolePermissions", role.id, scope],
        queryFn: async () => (await rbacApi.getRolePermissions(role.id, scope)).data,
        enabled: !role.grantsByDepartment || scope !== null,
      };
    }),
    combine: combineRolePermissionData,
  });

  const serverMap = useMemo<DirtyMap>(() => {
    const out: DirtyMap = {};
    rolePermissionData.forEach((data) => {
      if (data) out[data.role.id] = new Set(data.permissions);
    });
    return out;
  }, [rolePermissionData]);

  const [draft, setDraft] = useState<DirtyMap>({});
  // Tracks the server snapshot we last reconciled against, so we can tell
  // whether a draft is "untouched" (still equal to that snapshot) and is
  // safe to overwrite when a fresh server payload arrives without clobbering
  // pending edits.
  const lastSyncedRef = useRef<DirtyMap>({});
  useEffect(() => {
    // Capture the previous snapshot BEFORE setDraft, because setDraft's
    // updater runs asynchronously while the ref update below is immediate.
    // Without this, the updater would see the just-written value and think
    // the draft is "still in sync" with the new server data, clobbering
    // pending edits.
    const prevSynced = lastSyncedRef.current;
    setDraft((prev) => {
      const next: DirtyMap = { ...prev };
      for (const idStr of Object.keys(serverMap)) {
        const id = Number(idStr);
        const serverSet: Set<string> = serverMap[id]!;
        const currentDraft = next[id];
        const prevServer = prevSynced[id];
        if (!currentDraft) {
          next[id] = new Set<string>(serverSet);
        } else if (prevServer && setsEqual(currentDraft, prevServer)) {
          next[id] = new Set<string>(serverSet);
        }
      }
      for (const idStr of Object.keys(next)) {
        if (!(idStr in serverMap)) delete next[Number(idStr)];
      }
      return next;
    });
    const snapshot: DirtyMap = {};
    for (const idStr of Object.keys(serverMap)) {
      const id = Number(idStr);
      snapshot[id] = new Set<string>(serverMap[id]!);
    }
    lastSyncedRef.current = snapshot;
  }, [serverMap]);

  const isDirty = (roleId: number) => {
    const a = draft[roleId];
    const b = serverMap[roleId];
    if (!a || !b) return false;
    return !setsEqual(a, b);
  };

  const togglePerm = (roleId: number, code: string) => {
    setDraft((prev) => {
      const next: DirtyMap = { ...prev };
      const set = new Set<string>(next[roleId] ?? []);
      if (set.has(code)) set.delete(code);
      else set.add(code);
      next[roleId] = set;
      return next;
    });
  };

  const resetRole = (roleId: number) => {
    setDraft((prev) => ({ ...prev, [roleId]: new Set(serverMap[roleId] ?? []) }));
  };

  const invalidateAll = async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ["rbac", "roles"] }),
      queryClient.invalidateQueries({ queryKey: ["rbac", "rolePermissions"] }),
      queryClient.invalidateQueries({ queryKey: ["rbac", "roleGroups"] }),
      queryClient.invalidateQueries({ queryKey: ["me", "permissions"] }),
    ]);
  };

  const reportError = (err: unknown, defaultKey: string) => {
    let message: string = t(defaultKey);
    if (isAxiosError(err)) {
      const data = err.response?.data as
        { detail?: string; message?: string; error?: string } | undefined;
      message = data?.detail ?? data?.message ?? data?.error ?? err.message;
    } else if (err instanceof Error) {
      message = err.message;
    }
    toast({ title: t(defaultKey), description: message, variant: "destructive" });
  };

  const savePermsMutation = useMutation({
    mutationFn: async ({ roleId, permissions }: { roleId: number; permissions: string[] }) => {
      await rbacApi.updateRolePermissions(roleId, { permissions }, scopeOf(roleId));
    },
    onSuccess: async () => {
      await invalidateAll();
      toast({ title: t("adminRbac.toast.saved") });
    },
    onError: (err) => reportError(err, "adminRbac.toast.saveFailed"),
  });

  const [exporting, setExporting] = useState(false);
  const exportMatrix = async () => {
    setExporting(true);
    try {
      const response = await rbacApi.exportPermissionMatrix();
      const disposition = String(response.headers["content-disposition"] ?? "");
      const name = /filename="?([^";]+)"?/.exec(disposition)?.[1] ?? "Ma-tran-quyen.xlsx";
      saveBlob(response.data, name);
    } catch (err) {
      toast({
        title: t("adminRbac.exportMatrixFailed"),
        description: await extractDownloadError(err, t("common.error"), t),
        variant: "destructive",
      });
    } finally {
      setExporting(false);
    }
  };

  const deleteMutation = useMutation({
    mutationFn: async (roleId: number) => {
      await rbacApi.deleteRole(roleId);
    },
    onSuccess: async () => {
      await invalidateAll();
      toast({ title: t("adminRbac.toast.deleted") });
    },
    onError: (err) => reportError(err, "adminRbac.toast.deleteFailed"),
  });

  const [createOpen, setCreateOpen] = useState(false);
  const [createCode, setCreateCode] = useState("");
  const [createName, setCreateName] = useState("");
  const [createGroupId, setCreateGroupId] = useState<string>("");
  const [importGroupBaseline, setImportGroupBaseline] = useState(true);
  const codeValid = ROLE_CODE_RE.test(createCode.trim());
  const nameValid = createName.trim().length >= 2;
  const createMutation = useMutation({
    mutationFn: async () =>
      (
        await rbacApi.createRole({
          code: createCode.trim(),
          name: createName.trim(),
          roleGroupId: createGroupId ? Number(createGroupId) : null,
          importGroupBaseline: Boolean(createGroupId) && importGroupBaseline,
        })
      ).data,
    onSuccess: async (created) => {
      setCreateOpen(false);
      setCreateCode("");
      setCreateName("");
      setCreateGroupId("");
      setImportGroupBaseline(true);
      await invalidateAll();
      setSelectedRoleId(created.id);
      toast({ title: t("adminRbac.toast.created") });
    },
    onError: (err) => reportError(err, "adminRbac.toast.createFailed"),
  });

  const setGroupMutation = useMutation({
    mutationFn: async ({ roleId, roleGroupId }: { roleId: number; roleGroupId: number | null }) =>
      rbacApi.setRoleGroup(roleId, roleGroupId),
    onSuccess: async () => {
      await invalidateAll();
      toast({ title: t("adminRbac.toast.groupSaved") });
    },
    onError: (err) => reportError(err, "adminRbac.toast.groupSaveFailed"),
  });

  const [editTarget, setEditTarget] = useState<RoleResponse | null>(null);
  const [editName, setEditName] = useState("");
  const [editActive, setEditActive] = useState(true);
  const openEditRole = (role: RoleResponse) => {
    setEditTarget(role);
    setEditName(role.labelKey ? t(role.labelKey) : role.name);
    setEditActive(role.isActive);
  };
  const updateRoleMutation = useMutation({
    mutationFn: async () => {
      if (!editTarget) return;
      const displayedName = editTarget.labelKey ? t(editTarget.labelKey) : editTarget.name;
      const nameChanged = editName.trim() !== displayedName;
      await rbacApi.updateRole(editTarget.id, {
        name: nameChanged ? editName.trim() : undefined,
        // A custom name replaces the translated default across role/user screens.
        labelKey: nameChanged ? "" : undefined,
        isActive: editActive,
      });
    },
    onSuccess: async () => {
      setEditTarget(null);
      await invalidateAll();
      toast({ title: t("adminRbac.toast.roleUpdated") });
    },
    onError: (err) => reportError(err, "adminRbac.toast.roleUpdateFailed"),
  });

  const [deleteTarget, setDeleteTarget] = useState<RoleResponse | null>(null);

  const loading = rolesQuery.isLoading || permsQuery.isLoading || groupsQuery.isLoading;
  const error = rolesQuery.error ?? permsQuery.error ?? groupsQuery.error;

  // The matrix is long enough that people lose track of which column they are
  // ticking, and most of it is irrelevant to any one question.
  const [permSearch, setPermSearch] = useState("");
  const [moduleFilter, setModuleFilter] = useState<string>("");
  const [roleSearch, setRoleSearch] = useState("");
  const [viewMode, setViewMode] = useState<"editor" | "groups" | "matrix">("editor");
  const [selectedRoleId, setSelectedRoleId] = useState<number | null>(null);
  const [hiddenRoleIds, setHiddenRoleIds] = useState<Set<number>>(new Set());

  // Memoised so the fallback does not hand out a fresh array on every render —
  // anything depending on it would then recompute forever.
  const roles: RoleResponse[] = useMemo(() => rolesQuery.data ?? [], [rolesQuery.data]);
  const roleGroups: RoleGroupResponse[] = useMemo(() => groupsQuery.data ?? [], [groupsQuery.data]);

  // RoleService links notifications to /admin/roles/{id}. Open that role in the
  // focused editor; otherwise start with the first editable business role.
  const { id: routeRoleId } = useParams();
  useEffect(() => {
    const parsed = Number(routeRoleId);
    const linkedRole =
      Number.isInteger(parsed) && parsed > 0 ? roles.find((role) => role.id === parsed) : undefined;
    if (linkedRole) {
      setSelectedRoleId(linkedRole.id);
      return;
    }
    if (roles.length > 0 && !roles.some((role) => role.id === selectedRoleId)) {
      setSelectedRoleId((roles.find((role) => !role.isSystem) ?? roles[0]).id);
    }
  }, [routeRoleId, roles, selectedRoleId]);
  const allPerms: PermissionResponse[] = useMemo(
    () => (permsQuery.data ?? []).slice().sort((a, b) => a.code.localeCompare(b.code)),
    [permsQuery.data],
  );

  // Permission codes are dotted paths — "construction.punch.view" — so the first
  // segment is the module and makes a natural way to cut the list down.
  const modules = useMemo(
    () => Array.from(new Set(allPerms.map((p) => p.code.split(".")[0]))).sort(),
    [allPerms],
  );

  const perms = useMemo(() => {
    const term = permSearch.trim().toLowerCase();
    return allPerms.filter((p) => {
      if (moduleFilter && !p.code.startsWith(`${moduleFilter}.`)) return false;
      if (!term) return true;
      // Match the code and the translated label, since people search by either.
      return (
        p.code.toLowerCase().includes(term) ||
        t(`rbac.perm.${p.code}.label`).toLowerCase().includes(term) ||
        t(`rbac.perm.${p.code}.description`).toLowerCase().includes(term)
      );
    });
  }, [allPerms, permSearch, moduleFilter, t]);

  const visibleRoles = useMemo(
    () => roles.filter((r) => !hiddenRoleIds.has(r.id)),
    [roles, hiddenRoleIds],
  );

  const filteredRoles = useMemo(() => {
    const term = roleSearch.trim().toLowerCase();
    if (!term) return roles;
    return roles.filter(
      (role) =>
        role.code.toLowerCase().includes(term) ||
        role.name.toLowerCase().includes(term) ||
        (role.labelKey ? t(role.labelKey).toLowerCase().includes(term) : false),
    );
  }, [roleSearch, roles, t]);

  const rolesByGroup = useMemo(() => {
    const sections = roleGroups.map((group) => ({
      key: String(group.id),
      label: t(group.labelKey),
      roles: filteredRoles.filter((role) => role.roleGroupId === group.id),
    }));
    const ungrouped = filteredRoles.filter((role) => !role.roleGroupId);
    if (ungrouped.length > 0) {
      sections.push({ key: "ungrouped", label: t("adminRbac.groups.ungrouped"), roles: ungrouped });
    }
    return sections.filter((section) => section.roles.length > 0);
  }, [filteredRoles, roleGroups, t]);

  const selectedRole = roles.find((role) => role.id === selectedRoleId) ?? null;
  const selectedSet = selectedRole
    ? (draft[selectedRole.id] ?? serverMap[selectedRole.id] ?? new Set<string>())
    : new Set<string>();
  const groupedPerms = useMemo(() => {
    const groups = new Map<string, PermissionResponse[]>();
    for (const permission of perms) {
      const module = permission.code.split(".")[0];
      const group = groups.get(module) ?? [];
      group.push(permission);
      groups.set(module, group);
    }
    return Array.from(groups.entries());
  }, [perms]);

  const [selectedGroupId, setSelectedGroupId] = useState<number | null>(null);
  const selectedGroup =
    roleGroups.find((group) => group.id === selectedGroupId) ?? roleGroups[0] ?? null;
  const selectedGroupRoles = selectedGroup
    ? roles.filter((role) => role.roleGroupId === selectedGroup.id)
    : [];
  useEffect(() => {
    if (selectedGroup && selectedGroup.id !== selectedGroupId) setSelectedGroupId(selectedGroup.id);
  }, [selectedGroup, selectedGroupId]);
  const groupName = (group: RoleGroupResponse) => group.names?.[lang] || t(group.labelKey);
  const [groupEditorOpen, setGroupEditorOpen] = useState(false);
  const [editingGroup, setEditingGroup] = useState<RoleGroupResponse | null>(null);
  const [groupDeleteTarget, setGroupDeleteTarget] = useState<RoleGroupResponse | null>(null);
  const [groupDeleteImpact, setGroupDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [groupDeleteLoading, setGroupDeleteLoading] = useState(false);
  const [groupDeleting, setGroupDeleting] = useState(false);
  const [groupDeleteError, setGroupDeleteError] = useState<string | null>(null);
  const openGroupDelete = async (group: RoleGroupResponse) => {
    setGroupDeleteTarget(group);
    setGroupDeleteImpact(null);
    setGroupDeleteError(null);
    setGroupDeleteLoading(true);
    try {
      setGroupDeleteImpact((await rbacApi.getRoleGroupDeletionImpact(group.id)).data);
    } catch (error) {
      setGroupDeleteError(uiError(error));
    } finally {
      setGroupDeleteLoading(false);
    }
  };
  const toggleRoleVisible = (id: number) =>
    setHiddenRoleIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  return (
    <AdminLayout>
      <div className="space-y-4">
        <header className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-2xl font-semibold">{t("adminRbac.title")}</h1>
            <p className="text-xs italic text-muted-foreground">{t("adminRbac.description")}</p>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              variant="outline"
              onClick={() => void exportMatrix()}
              disabled={exporting}
              data-testid="rbac-export-matrix"
            >
              <Download className="mr-1.5 h-4 w-4" />
              {t("adminRbac.exportMatrix")}
            </Button>
            <Can permission={PERM_MANAGE}>
              <Button onClick={() => setCreateOpen(true)} data-testid="rbac-create-role">
                <Plus className="mr-1.5 h-4 w-4" />
                {t("adminRbac.createRole")}
              </Button>
            </Can>
          </div>
        </header>

        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError
            message={uiError(error)}
            onRetry={() => {
              void rolesQuery.refetch();
              void permsQuery.refetch();
              void groupsQuery.refetch();
            }}
          />
        ) : (
          <>
            {hasDepartmentRole ? (
              <div className="flex flex-col gap-1.5 sm:flex-row sm:items-center sm:gap-3">
                <Label htmlFor="rbac-dept-head-group">{t("adminRbac.deptHeadDepartment")}</Label>
                <select
                  id="rbac-dept-head-group"
                  className="h-10 rounded-md border border-input bg-background px-3 text-sm sm:w-64"
                  value={deptGroupId ?? ""}
                  onChange={(e) => setDeptHeadGroupId(Number(e.target.value))}
                  data-testid="rbac-dept-head-group"
                >
                  {(groupsQuery.data ?? []).map((group) => (
                    <option key={group.id} value={group.id}>
                      {t(group.labelKey)}
                    </option>
                  ))}
                </select>
                <p className="text-xs text-muted-foreground">
                  {t("adminRbac.deptHeadDepartmentHelp")}
                </p>
              </div>
            ) : null}
            <div className="flex w-full flex-col gap-2 rounded-xl border bg-card p-1 sm:w-fit sm:flex-row">
              <button
                type="button"
                className={cn(
                  "flex min-h-10 items-center justify-center gap-2 rounded-lg px-4 text-sm font-medium transition-colors",
                  viewMode === "groups"
                    ? "bg-primary text-primary-foreground shadow-sm"
                    : "text-muted-foreground hover:bg-muted",
                )}
                aria-pressed={viewMode === "groups"}
                onClick={() => setViewMode("groups")}
                data-testid="rbac-view-groups"
              >
                <FolderTree className="h-4 w-4" />
                {t("adminRbac.view.groups")}
              </button>
              <button
                type="button"
                className={cn(
                  "flex min-h-10 items-center justify-center gap-2 rounded-lg px-4 text-sm font-medium transition-colors",
                  viewMode === "editor"
                    ? "bg-primary text-primary-foreground shadow-sm"
                    : "text-muted-foreground hover:bg-muted",
                )}
                aria-pressed={viewMode === "editor"}
                onClick={() => setViewMode("editor")}
                data-testid="rbac-view-editor"
              >
                <ListChecks className="h-4 w-4" />
                {t("adminRbac.view.editor")}
              </button>
              <button
                type="button"
                className={cn(
                  "flex min-h-10 items-center justify-center gap-2 rounded-lg px-4 text-sm font-medium transition-colors",
                  viewMode === "matrix"
                    ? "bg-primary text-primary-foreground shadow-sm"
                    : "text-muted-foreground hover:bg-muted",
                )}
                aria-pressed={viewMode === "matrix"}
                onClick={() => setViewMode("matrix")}
                data-testid="rbac-view-matrix"
              >
                <GitCompareArrows className="h-4 w-4" />
                {t("adminRbac.view.matrix")}
              </button>
            </div>

            {viewMode === "editor" && (
              <div
                className="grid min-w-0 gap-4 lg:grid-cols-[300px_minmax(0,1fr)]"
                data-testid="rbac-role-editor"
              >
                <aside className="overflow-hidden rounded-xl border bg-card lg:sticky lg:top-4 lg:max-h-[calc(100vh-8rem)]">
                  <div className="border-b p-3">
                    <div className="mb-2 flex items-center justify-between gap-2">
                      <h2 className="text-sm font-semibold">{t("adminRbac.rolesTitle")}</h2>
                      <Badge variant="secondary">{roles.length}</Badge>
                    </div>
                    <Label className="sr-only" htmlFor="rbac-role-search">
                      {t("adminRbac.roleSearch")}
                    </Label>
                    <div className="relative">
                      <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                      <Input
                        id="rbac-role-search"
                        value={roleSearch}
                        onChange={(event) => setRoleSearch(event.target.value)}
                        placeholder={t("adminRbac.roleSearchPlaceholder")}
                        className="pl-9"
                      />
                    </div>
                  </div>
                  <div className="max-h-[360px] space-y-1 overflow-y-auto p-2 lg:max-h-[calc(100vh-13rem)]">
                    {filteredRoles.length === 0 ? (
                      <p className="p-4 text-center text-sm text-muted-foreground">
                        {t("adminRbac.noRoles")}
                      </p>
                    ) : (
                      rolesByGroup.map((section) => (
                        <section key={section.key} className="space-y-1">
                          <div className="flex items-center justify-between px-2 pb-1 pt-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                            <span>{section.label}</span>
                            <span>{section.roles.length}</span>
                          </div>
                          {section.roles.map((role) => {
                            const roleSet = draft[role.id] ?? serverMap[role.id];
                            const selected = role.id === selectedRoleId;
                            return (
                              <button
                                key={role.id}
                                type="button"
                                className={cn(
                                  "w-full rounded-lg border px-3 py-3 text-left transition-colors",
                                  selected
                                    ? "border-primary/40 bg-primary/10 shadow-sm"
                                    : "border-transparent hover:border-border hover:bg-muted/60",
                                )}
                                onClick={() => setSelectedRoleId(role.id)}
                                aria-current={selected ? "true" : undefined}
                                data-testid={`rbac-role-${role.code}`}
                                data-role-id={role.id}
                              >
                                <span className="flex items-start justify-between gap-2">
                                  <span className="min-w-0">
                                    <span className="block truncate text-sm font-semibold">
                                      {role.labelKey ? t(role.labelKey) : role.name}
                                    </span>
                                    <span className="mt-0.5 block text-xs text-muted-foreground">
                                      {role.code}
                                    </span>
                                  </span>
                                  {isDirty(role.id) && (
                                    <span className="mt-1.5 h-2 w-2 shrink-0 rounded-full bg-warning" />
                                  )}
                                </span>
                                <span className="mt-2 flex items-center gap-3 text-xs text-muted-foreground">
                                  <span className="flex items-center gap-1">
                                    <Users className="h-3.5 w-3.5" />
                                    {role.userCount}
                                  </span>
                                  <span>
                                    {roleSet?.size ?? 0}/{allPerms.length}{" "}
                                    {t("adminRbac.permissionsShort")}
                                  </span>
                                  {role.isSystem && <span>{t("adminRbac.systemRoleBadge")}</span>}
                                </span>
                              </button>
                            );
                          })}
                        </section>
                      ))
                    )}
                  </div>
                </aside>

                {selectedRole && (
                  <section className="min-w-0 space-y-4">
                    <div className="rounded-xl border bg-card p-4 shadow-sm sm:p-5">
                      <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
                        <div className="min-w-0">
                          <div className="flex flex-wrap items-center gap-2">
                            <span className="rounded-lg bg-primary/10 p-2 text-primary">
                              <ShieldCheck className="h-5 w-5" />
                            </span>
                            <div>
                              <h2 className="text-lg font-semibold">
                                {selectedRole.labelKey
                                  ? t(selectedRole.labelKey)
                                  : selectedRole.name}
                              </h2>
                              <p className="text-xs text-muted-foreground">{selectedRole.code}</p>
                            </div>
                            {selectedRole.isSystem && (
                              <Badge variant="secondary">{t("adminRbac.systemRoleBadge")}</Badge>
                            )}
                            {isDirty(selectedRole.id) && (
                              <Badge className="bg-warning-soft text-warning-strong hover:bg-warning-soft">
                                {t("adminRbac.unsaved")}
                              </Badge>
                            )}
                          </div>
                          <p className="mt-3 max-w-2xl text-sm text-muted-foreground">
                            {selectedRole.isSystem
                              ? t("adminRbac.readOnlyHelp")
                              : t("adminRbac.editorHelp")}
                          </p>
                          <div className="mt-3 flex flex-wrap gap-2 text-xs text-muted-foreground">
                            <span className="rounded-full bg-muted px-2.5 py-1">
                              {selectedRole.userCount} {t("adminRbac.usersAbbrev")}
                            </span>
                            <span className="rounded-full bg-muted px-2.5 py-1">
                              {selectedSet.size}/{allPerms.length} {t("adminRbac.permissionsShort")}
                            </span>
                          </div>
                          {!selectedRole.isSystem && (
                            <div className="mt-4 max-w-sm space-y-1.5">
                              <Label className="text-xs" htmlFor="rbac-role-group">
                                {t("adminRbac.groups.roleGroup")}
                              </Label>
                              <select
                                id="rbac-role-group"
                                className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                                value={selectedRole.roleGroupId ?? ""}
                                disabled={!canManage || setGroupMutation.isPending}
                                onChange={(event) =>
                                  setGroupMutation.mutate({
                                    roleId: selectedRole.id,
                                    roleGroupId: event.target.value
                                      ? Number(event.target.value)
                                      : null,
                                  })
                                }
                                data-testid="rbac-role-group"
                              >
                                <option value="">{t("adminRbac.groups.ungrouped")}</option>
                                {roleGroups.map((group) => (
                                  <option key={group.id} value={group.id}>
                                    {t(group.labelKey)}
                                  </option>
                                ))}
                              </select>
                            </div>
                          )}
                        </div>
                        {!selectedRole.isSystem && (
                          <Can permission={PERM_MANAGE}>
                            <div className="flex w-full flex-wrap gap-2 sm:w-auto sm:justify-end">
                              <Button
                                variant="outline"
                                onClick={() => openEditRole(selectedRole)}
                                data-testid={`rbac-edit-${selectedRole.code}`}
                              >
                                <Pencil className="mr-1.5 h-4 w-4" />
                                {t("common.edit")}
                              </Button>
                              <Button
                                variant="outline"
                                disabled={!isDirty(selectedRole.id)}
                                onClick={() => resetRole(selectedRole.id)}
                              >
                                {t("adminRbac.reset")}
                              </Button>
                              <Button
                                disabled={!isDirty(selectedRole.id) || savePermsMutation.isPending}
                                onClick={() =>
                                  savePermsMutation.mutate({
                                    roleId: selectedRole.id,
                                    permissions: Array.from(selectedSet),
                                  })
                                }
                                data-testid={`rbac-save-${selectedRole.code}`}
                              >
                                {t("adminRbac.save")}
                              </Button>
                              <Button
                                size="icon"
                                variant="ghost"
                                className="text-destructive hover:text-destructive"
                                onClick={() => setDeleteTarget(selectedRole)}
                                data-testid={`rbac-delete-${selectedRole.code}`}
                                title={t("adminRbac.deleteRole")}
                                aria-label={t("adminRbac.deleteRole")}
                              >
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            </div>
                          </Can>
                        )}
                      </div>
                    </div>

                    <div className="grid gap-3 rounded-xl border bg-card p-3 sm:grid-cols-[minmax(0,2fr)_minmax(180px,1fr)]">
                      <div className="space-y-1.5">
                        <Label className="text-xs" htmlFor="rbac-search">
                          {t("adminRbac.filter.search")}
                        </Label>
                        <div className="relative">
                          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                          <Input
                            id="rbac-search"
                            className="pl-9"
                            value={permSearch}
                            onChange={(event) => setPermSearch(event.target.value)}
                            placeholder={t("adminRbac.filter.searchPlaceholder")}
                          />
                        </div>
                      </div>
                      <div className="space-y-1.5">
                        <Label className="text-xs" htmlFor="rbac-module">
                          {t("adminRbac.filter.module")}
                        </Label>
                        <select
                          id="rbac-module"
                          className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                          value={moduleFilter}
                          onChange={(event) => setModuleFilter(event.target.value)}
                        >
                          <option value="">{t("adminRbac.filter.allModules")}</option>
                          {modules.map((module) => (
                            <option key={module} value={module}>
                              {t(`adminRbac.module.${module}`)}
                            </option>
                          ))}
                        </select>
                      </div>
                      <p className="text-xs text-muted-foreground sm:col-span-2">
                        {t("adminRbac.filter.showing")
                          .replace("{shown}", String(perms.length))
                          .replace("{total}", String(allPerms.length))}
                      </p>
                    </div>

                    <div className="space-y-3">
                      {groupedPerms.length === 0 ? (
                        <div className="rounded-xl border border-dashed bg-card p-10 text-center text-sm text-muted-foreground">
                          {t("adminRbac.noPermissions")}
                        </div>
                      ) : (
                        groupedPerms.map(([module, modulePermissions]) => {
                          const granted = modulePermissions.filter((permission) =>
                            selectedSet.has(permission.code),
                          ).length;
                          const filterActive = Boolean(permSearch.trim() || moduleFilter);
                          return (
                            <details
                              key={`${module}-${filterActive}`}
                              className="group overflow-hidden rounded-xl border bg-card"
                              open={filterActive || undefined}
                            >
                              <summary className="flex min-h-14 cursor-pointer list-none items-center justify-between gap-3 px-4 py-3 hover:bg-muted/40 [&::-webkit-details-marker]:hidden">
                                <span>
                                  <span className="block text-sm font-semibold">
                                    {t(`adminRbac.module.${module}`)}
                                  </span>
                                  <span className="block text-xs text-muted-foreground">
                                    {granted}/{modulePermissions.length}{" "}
                                    {t("adminRbac.permissionsGranted")}
                                  </span>
                                </span>
                                <ChevronDown className="h-4 w-4 shrink-0 text-muted-foreground transition-transform group-open:rotate-180" />
                              </summary>
                              <div className="grid gap-px border-t bg-border sm:grid-cols-2">
                                {modulePermissions.map((permission, index) => {
                                  const inputId = `rbac-${selectedRole.id}-${permission.id}`;
                                  const disabled = selectedRole.isSystem || !canManage;
                                  // Same description key as the role-group dialog; descriptionKey names the label.
                                  const descriptionKey = `rbac.perm.${permission.code}.description`;
                                  const translatedDescription = t(descriptionKey);
                                  return (
                                    <label
                                      key={permission.id}
                                      htmlFor={inputId}
                                      className={cn(
                                        "flex min-w-0 items-start gap-3 bg-background p-4 transition-colors",
                                        disabled
                                          ? "cursor-default"
                                          : "cursor-pointer hover:bg-muted/50",
                                      )}
                                    >
                                      <span
                                        className="mt-0.5 w-6 shrink-0 text-right font-mono text-xs tabular-nums text-muted-foreground"
                                        aria-hidden="true"
                                      >
                                        {index + 1}.
                                      </span>
                                      <Checkbox
                                        id={inputId}
                                        className="mt-0.5"
                                        checked={selectedSet.has(permission.code)}
                                        disabled={disabled}
                                        onCheckedChange={() =>
                                          togglePerm(selectedRole.id, permission.code)
                                        }
                                        aria-label={`${selectedRole.code} ${permission.code}`}
                                      />
                                      <span className="min-w-0">
                                        <span className="block text-sm font-medium leading-tight">
                                          {t(`rbac.perm.${permission.code}.label`)}
                                        </span>
                                        {translatedDescription !== descriptionKey && (
                                          <span className="mt-1 block text-xs leading-relaxed text-muted-foreground">
                                            {translatedDescription}
                                          </span>
                                        )}
                                        <span className="mt-1.5 block break-all font-mono text-xs text-muted-foreground">
                                          {permission.code}
                                        </span>
                                      </span>
                                    </label>
                                  );
                                })}
                              </div>
                            </details>
                          );
                        })
                      )}
                    </div>
                  </section>
                )}
              </div>
            )}

            {viewMode === "groups" && (
              <div
                className="grid min-w-0 gap-4 lg:grid-cols-[300px_minmax(0,1fr)]"
                data-testid="rbac-groups-editor"
              >
                <aside className="overflow-hidden rounded-xl border bg-card lg:sticky lg:top-4 lg:self-start">
                  <div className="border-b p-4">
                    <div className="flex items-center justify-between gap-2">
                      <h2 className="font-semibold">{t("adminRbac.groups.title")}</h2>
                      {canManage && (
                        <Button
                          type="button"
                          variant="outline"
                          size="sm"
                          onClick={() => {
                            setEditingGroup(null);
                            setGroupEditorOpen(true);
                          }}
                          data-testid="role-group-create"
                        >
                          <Plus className="mr-1 h-4 w-4" />
                          {t("adminRbac.groups.create")}
                        </Button>
                      )}
                    </div>
                    <p className="mt-1 text-xs text-muted-foreground">
                      {t("adminRbac.groups.help")}
                    </p>
                  </div>
                  <div className="space-y-1 p-2">
                    {roleGroups.map((group) => (
                      <button
                        key={group.id}
                        type="button"
                        className={cn(
                          "w-full rounded-lg border px-3 py-3 text-left transition-colors",
                          selectedGroup?.id === group.id
                            ? "border-primary/40 bg-primary/10 shadow-sm"
                            : "border-transparent hover:border-border hover:bg-muted/60",
                        )}
                        onClick={() => setSelectedGroupId(group.id)}
                        data-testid={`rbac-group-${group.code}`}
                      >
                        <span className="block text-sm font-semibold">{groupName(group)}</span>
                        <span className="mt-1 block text-xs text-muted-foreground">
                          {group.roleCount} {t("adminRbac.groups.roles")} ·{" "}
                          {group.baselinePermissions.length} {t("adminRbac.permissionsShort")}
                        </span>
                      </button>
                    ))}
                  </div>
                </aside>

                {selectedGroup && (
                  <section className="min-w-0 space-y-4">
                    <div className="rounded-xl border bg-card p-4 shadow-sm sm:p-5">
                      <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
                        <div>
                          <div className="flex items-center gap-3">
                            <span className="rounded-lg bg-primary/10 p-2 text-primary">
                              <FolderTree className="h-5 w-5" />
                            </span>
                            <div>
                              <h2 className="text-lg font-semibold">{groupName(selectedGroup)}</h2>
                              <p className="text-xs text-muted-foreground">{selectedGroup.code}</p>
                            </div>
                          </div>
                          <p className="mt-3 max-w-2xl text-sm text-muted-foreground">
                            {t("adminRbac.groups.baselineHelp")}
                          </p>
                        </div>
                        <div className="flex flex-wrap gap-2">
                          {canManage && (
                            <>
                              <Button
                                type="button"
                                variant="outline"
                                size="sm"
                                onClick={() => {
                                  setEditingGroup(selectedGroup);
                                  setGroupEditorOpen(true);
                                }}
                                data-testid="role-group-edit"
                              >
                                <Pencil className="mr-1.5 h-4 w-4" />
                                {t("adminRbac.groups.edit")}
                              </Button>
                              <Button
                                type="button"
                                variant="outline"
                                size="sm"
                                onClick={() => void openGroupDelete(selectedGroup)}
                                data-testid="role-group-delete"
                              >
                                <Trash2 className="mr-1.5 h-4 w-4" />
                                {t("adminRbac.groups.delete")}
                              </Button>
                            </>
                          )}
                          <RoleGroupPermissionsDialog
                            key={selectedGroup.id}
                            group={selectedGroup}
                            permissions={allPerms}
                            canManage={canManage}
                            onSaved={invalidateAll}
                          />
                        </div>
                      </div>
                    </div>

                    <div className="rounded-xl border bg-card p-4" data-testid="rbac-group-members">
                      <div className="mb-3 flex items-center justify-between gap-3">
                        <div>
                          <h3 className="text-sm font-semibold">
                            {t("adminRbac.groups.membersTitle")}
                          </h3>
                          <p className="mt-0.5 text-xs text-muted-foreground">
                            {t("adminRbac.groups.membersHelp")}
                          </p>
                        </div>
                        <Badge variant="secondary">{selectedGroupRoles.length}</Badge>
                      </div>
                      {selectedGroupRoles.length === 0 ? (
                        <p className="rounded-lg border border-dashed p-4 text-center text-sm text-muted-foreground">
                          {t("adminRbac.groups.noMembers")}
                        </p>
                      ) : (
                        <div className="grid gap-2 sm:grid-cols-2 xl:grid-cols-3">
                          {selectedGroupRoles.map((role) => (
                            <button
                              key={role.id}
                              type="button"
                              className="rounded-lg border p-3 text-left transition-colors hover:border-primary/40 hover:bg-primary/5"
                              onClick={() => {
                                setSelectedRoleId(role.id);
                                setViewMode("editor");
                              }}
                              data-testid={`rbac-group-member-${role.code}`}
                            >
                              <span className="block truncate text-sm font-semibold">
                                {role.labelKey ? t(role.labelKey) : role.name}
                              </span>
                              <span className="mt-1 block text-xs text-muted-foreground">
                                {role.code} · {role.permissionCount}{" "}
                                {t("adminRbac.permissionsShort")}
                              </span>
                            </button>
                          ))}
                        </div>
                      )}
                    </div>
                  </section>
                )}
              </div>
            )}

            {viewMode === "matrix" && (
              <>
                {/* Desktop matrix view (lg+). Rendered first in DOM order so
                that generic text locators (e.g. Playwright's
                getByText('dashboard.view').first()) resolve to the visible
                table cell on desktop viewports, not the hidden mobile card. */}
                <section className="grid gap-3 rounded-lg border bg-card p-3 sm:grid-cols-2 lg:grid-cols-[2fr_1fr]">
                  <div className="min-w-0 space-y-1">
                    <Label className="text-xs" htmlFor="rbac-search">
                      {t("adminRbac.filter.search")}
                    </Label>
                    <Input
                      id="rbac-search"
                      className="h-9"
                      value={permSearch}
                      onChange={(e) => setPermSearch(e.target.value)}
                      placeholder={t("adminRbac.filter.searchPlaceholder")}
                    />
                  </div>
                  <div className="min-w-0 space-y-1">
                    <Label className="text-xs" htmlFor="rbac-module">
                      {t("adminRbac.filter.module")}
                    </Label>
                    <select
                      id="rbac-module"
                      className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
                      value={moduleFilter}
                      onChange={(e) => setModuleFilter(e.target.value)}
                    >
                      <option value="">{t("adminRbac.filter.allModules")}</option>
                      {modules.map((m) => (
                        <option key={m} value={m}>
                          {t(`adminRbac.module.${m}`)}
                        </option>
                      ))}
                    </select>
                  </div>
                  <FieldScope className="space-y-1 sm:col-span-2 lg:col-span-2">
                    <Label className="text-xs">{t("adminRbac.filter.roles")}</Label>
                    <div className="flex flex-wrap gap-x-4 gap-y-1.5">
                      {roles.map((role) => (
                        <label key={role.id} className="flex items-center gap-1.5 text-xs">
                          <FieldControl>
                            <input
                              type="checkbox"
                              className="h-3.5 w-3.5"
                              checked={!hiddenRoleIds.has(role.id)}
                              onChange={() => toggleRoleVisible(role.id)}
                            />
                          </FieldControl>
                          <span>{role.labelKey ? t(role.labelKey) : role.name}</span>
                        </label>
                      ))}
                    </div>
                  </FieldScope>
                  <p className="text-xs text-muted-foreground sm:col-span-2 lg:col-span-2">
                    {t("adminRbac.filter.showing")
                      .replace("{shown}", String(perms.length))
                      .replace("{total}", String(allPerms.length))}
                  </p>
                </section>

                {/* The container scrolls itself, which is what lets the header row
                stick: a page-level scroll would carry it away. */}
                <div className="hidden max-h-[calc(100vh-22rem)] overflow-auto rounded-lg border lg:block">
                  <table className="w-full text-sm">
                    <thead className="bg-muted/50 text-xs uppercase tracking-wide text-muted-foreground">
                      <tr>
                        <th className="sticky left-0 top-0 z-30 min-w-[260px] bg-muted px-4 py-3 text-left font-medium">
                          {t("adminRbac.permissionColumn")}
                        </th>
                        {visibleRoles.map((role) => (
                          <th
                            key={role.id}
                            className="sticky top-0 z-20 min-w-[160px] bg-muted px-3 py-3 text-center font-medium"
                            data-testid={`rbac-col-${role.code}`}
                            data-role-id={role.id}
                          >
                            <div className="flex items-center justify-center gap-1.5 normal-case">
                              <ShieldCheck className="h-4 w-4 text-muted-foreground" />
                              <span>{role.labelKey ? t(role.labelKey) : role.name}</span>
                            </div>
                            <div className="mt-0.5 text-xs font-normal normal-case text-muted-foreground">
                              {role.code} · {role.userCount} {t("adminRbac.usersAbbrev")}
                            </div>
                            {role.isSystem ? (
                              <Badge
                                variant="outline"
                                className="mt-1 border-border bg-muted text-muted-foreground normal-case"
                              >
                                {t("adminRbac.systemRoleBadge")}
                              </Badge>
                            ) : (
                              <div className="mt-1 flex items-center justify-center gap-1 normal-case">
                                <Can permission={PERM_MANAGE}>
                                  <Button
                                    size="sm"
                                    variant="outline"
                                    disabled={!isDirty(role.id) || savePermsMutation.isPending}
                                    onClick={() =>
                                      savePermsMutation.mutate({
                                        roleId: role.id,
                                        permissions: Array.from(draft[role.id] ?? []),
                                      })
                                    }
                                    data-testid={`rbac-save-${role.code}`}
                                  >
                                    {t("adminRbac.save")}
                                  </Button>
                                  <Button
                                    size="sm"
                                    variant="ghost"
                                    disabled={!isDirty(role.id)}
                                    onClick={() => resetRole(role.id)}
                                  >
                                    {t("adminRbac.reset")}
                                  </Button>
                                  <Button
                                    size="sm"
                                    variant="ghost"
                                    className="text-destructive hover:text-destructive"
                                    onClick={() => setDeleteTarget(role)}
                                    data-testid={`rbac-delete-${role.code}`}
                                    title={t("adminRbac.deleteRole")}
                                  >
                                    <Trash2 className="h-4 w-4" />
                                  </Button>
                                </Can>
                              </div>
                            )}
                          </th>
                        ))}
                      </tr>
                    </thead>
                    <tbody className="divide-y">
                      {perms.map((perm) => (
                        <tr key={perm.id} className="hover:bg-muted/40 transition">
                          <td className="sticky left-0 z-10 bg-background px-4 py-3 font-medium">
                            <div>{t(`rbac.perm.${perm.code}.label`)}</div>
                            <div className="text-xs font-normal text-muted-foreground">
                              {perm.code}
                            </div>
                          </td>
                          {visibleRoles.map((role) => {
                            const set = draft[role.id] ?? serverMap[role.id];
                            const checked = set?.has(perm.code) ?? false;
                            const disabled = role.isSystem || !canManage;
                            return (
                              <td key={role.id} className="px-3 py-3 text-center">
                                <input
                                  type="checkbox"
                                  className="h-4 w-4 cursor-pointer disabled:cursor-not-allowed"
                                  checked={checked}
                                  disabled={disabled}
                                  onChange={() => togglePerm(role.id, perm.code)}
                                  aria-label={`${role.code} ${perm.code}`}
                                />
                              </td>
                            );
                          })}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                {/* Mobile / tablet card view (<lg). The matrix is fundamentally
                2D so we transpose it: one card per role, each with the full
                permission checklist collapsed by default. Shares the same
                draft state as the desktop matrix so edits made in either
                view sync. */}
                <div className="space-y-3 lg:hidden">
                  {roles.map((role) => {
                    const set = draft[role.id] ?? serverMap[role.id];
                    const dirty = isDirty(role.id);
                    const grantedCount = set?.size ?? 0;
                    return (
                      <article
                        key={role.id}
                        className="rounded-lg border bg-card shadow-sm"
                        data-testid={`rbac-card-${role.code}`}
                        data-role-id={role.id}
                      >
                        <header className="flex flex-wrap items-start justify-between gap-2 border-b p-3">
                          <div className="min-w-0">
                            <div className="flex items-center gap-2">
                              <ShieldCheck className="h-4 w-4 shrink-0 text-muted-foreground" />
                              <h3 className="truncate text-sm font-semibold">
                                {role.labelKey ? t(role.labelKey) : role.name}
                              </h3>
                            </div>
                            <p className="mt-0.5 text-xs text-muted-foreground">
                              {role.code} · {role.userCount} {t("adminRbac.usersAbbrev")}
                            </p>
                          </div>
                          {role.isSystem ? (
                            <Badge
                              variant="outline"
                              className="border-border bg-muted text-muted-foreground"
                            >
                              {t("adminRbac.systemRoleBadge")}
                            </Badge>
                          ) : (
                            <Can permission={PERM_MANAGE}>
                              <div className="flex flex-wrap items-center gap-1">
                                <Button
                                  size="sm"
                                  variant="outline"
                                  disabled={!dirty || savePermsMutation.isPending}
                                  onClick={() =>
                                    savePermsMutation.mutate({
                                      roleId: role.id,
                                      permissions: Array.from(draft[role.id] ?? []),
                                    })
                                  }
                                >
                                  {t("adminRbac.save")}
                                </Button>
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  disabled={!dirty}
                                  onClick={() => resetRole(role.id)}
                                >
                                  {t("adminRbac.reset")}
                                </Button>
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  className="text-destructive hover:text-destructive"
                                  onClick={() => setDeleteTarget(role)}
                                  title={t("adminRbac.deleteRole")}
                                  aria-label={t("adminRbac.deleteRole")}
                                >
                                  <Trash2 className="h-4 w-4" />
                                </Button>
                              </div>
                            </Can>
                          )}
                        </header>

                        {/* Collapsed by default on mobile to keep the list scannable.
                        Native <details> gives us open/close for free. The summary
                        exposes the granted-count so users can compare roles without
                        expanding each card. */}
                        <details className="group">
                          <summary className="flex cursor-pointer list-none items-center justify-between gap-2 px-3 py-2 text-sm font-medium hover:bg-muted/40 [&::-webkit-details-marker]:hidden">
                            <span className="text-muted-foreground">
                              {t("adminRbac.permissionColumn")}
                              <span className="ml-2 text-xs">
                                ({grantedCount}/{perms.length})
                              </span>
                            </span>
                            <ChevronDown className="h-4 w-4 shrink-0 text-muted-foreground transition-transform group-open:rotate-180" />
                          </summary>
                          <ul className="divide-y border-t">
                            {perms.map((perm) => {
                              const checked = set?.has(perm.code) ?? false;
                              const disabled = role.isSystem || !canManage;
                              const inputId = `rbac-m-${role.id}-${perm.id}`;
                              return (
                                <li key={perm.id} className="flex items-start gap-3 px-3 py-2">
                                  <input
                                    id={inputId}
                                    type="checkbox"
                                    className="mt-0.5 h-4 w-4 cursor-pointer disabled:cursor-not-allowed"
                                    checked={checked}
                                    disabled={disabled}
                                    onChange={() => togglePerm(role.id, perm.code)}
                                  />
                                  <label
                                    htmlFor={inputId}
                                    className="min-w-0 flex-1 cursor-pointer"
                                  >
                                    <span className="block text-sm font-medium leading-tight">
                                      {t(`rbac.perm.${perm.code}.label`)}
                                    </span>
                                    <span className="block break-all text-xs text-muted-foreground">
                                      {perm.code}
                                    </span>
                                  </label>
                                </li>
                              );
                            })}
                          </ul>
                        </details>
                      </article>
                    );
                  })}
                </div>
              </>
            )}
          </>
        )}
      </div>

      <RoleGroupEditorDialog
        open={groupEditorOpen}
        group={editingGroup}
        onOpenChange={setGroupEditorOpen}
        onSaved={async (saved) => {
          await invalidateAll();
          setSelectedGroupId(saved.id);
        }}
      />
      <DeletionImpactDialog
        open={groupDeleteTarget != null}
        impact={groupDeleteImpact}
        loading={groupDeleteLoading}
        deleting={groupDeleting}
        error={groupDeleteError}
        onOpenChange={(open) => {
          if (!open) setGroupDeleteTarget(null);
        }}
        onConfirm={async (confirmation) => {
          if (!groupDeleteTarget || !groupDeleteImpact) return null;
          setGroupDeleting(true);
          setGroupDeleteError(null);
          try {
            await rbacApi.deleteRoleGroup(groupDeleteTarget.id, {
              confirmation,
              planToken: groupDeleteImpact.planToken,
            });
            return null;
          } catch (error) {
            setGroupDeleteError(
              isAxiosError(error)
                ? (error.response?.data?.message ?? t("adminRbac.groups.deleteFailed"))
                : t("adminRbac.groups.deleteFailed"),
            );
            throw error;
          } finally {
            setGroupDeleting(false);
          }
        }}
        onCompleted={async () => {
          setGroupDeleteTarget(null);
          setSelectedGroupId(null);
          await invalidateAll();
          window.dispatchEvent(new Event(TRANSLATIONS_CHANGED_EVENT));
          toast({ title: t("adminRbac.groups.deleted") });
        }}
      />

      <Dialog open={createOpen} onOpenChange={setCreateOpen}>
        <DialogContent className="w-[95vw] max-w-md max-h-[90vh] overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("adminRbac.createRole")}</DialogTitle>
          </DialogHeader>
          <div className="space-y-4 py-2">
            <div className="space-y-1.5">
              <Label htmlFor="rbac-code">{t("adminRbac.codeLabel")}</Label>
              <Input
                id="rbac-code"
                value={createCode}
                onChange={(e) => setCreateCode(e.target.value.toUpperCase())}
                placeholder="MARKETING"
                aria-invalid={createCode.length > 0 && !codeValid}
                data-testid="rbac-create-code"
              />
              <p
                className={
                  createCode.length > 0 && !codeValid
                    ? "text-xs text-destructive"
                    : "text-xs text-muted-foreground"
                }
              >
                {t("adminRbac.codeHint")}
              </p>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rbac-name">{t("adminRbac.nameLabel")}</Label>
              <Input
                id="rbac-name"
                value={createName}
                onChange={(e) => setCreateName(e.target.value)}
                placeholder={t("adminRbac.namePlaceholder")}
                data-testid="rbac-create-name"
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rbac-create-group">{t("adminRbac.groups.roleGroup")}</Label>
              <select
                id="rbac-create-group"
                className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                value={createGroupId}
                onChange={(event) => setCreateGroupId(event.target.value)}
                data-testid="rbac-create-group"
              >
                <option value="">{t("adminRbac.groups.ungrouped")}</option>
                {roleGroups.map((group) => (
                  <option key={group.id} value={group.id}>
                    {t(group.labelKey)}
                  </option>
                ))}
              </select>
            </div>
            {createGroupId && (
              <label className="flex items-start gap-3 rounded-lg border bg-muted/30 p-3">
                <Checkbox
                  className="mt-0.5"
                  checked={importGroupBaseline}
                  onCheckedChange={(checked) => setImportGroupBaseline(checked === true)}
                  data-testid="rbac-import-baseline"
                />
                <span>
                  <span className="block text-sm font-medium">
                    {t("adminRbac.groups.importBaseline")}
                  </span>
                  <span className="mt-1 block text-xs text-muted-foreground">
                    {t("adminRbac.groups.importBaselineHelp").replace(
                      "{count}",
                      String(
                        roleGroups.find((group) => String(group.id) === createGroupId)
                          ?.baselinePermissions.length ?? 0,
                      ),
                    )}
                  </span>
                </span>
              </label>
            )}
          </div>
          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button
              variant="ghost"
              onClick={() => setCreateOpen(false)}
              data-testid="rbac-create-cancel"
            >
              {t("adminRbac.cancel")}
            </Button>
            <Button
              onClick={() => createMutation.mutate()}
              disabled={createMutation.isPending || !codeValid || !nameValid}
              data-testid="rbac-create-submit"
            >
              {createMutation.isPending ? t("adminRbac.creating") : t("adminRbac.create")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={editTarget !== null}
        onOpenChange={(open) => {
          if (!open) setEditTarget(null);
        }}
      >
        <DialogContent className="w-[95vw] max-w-md sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("adminRbac.editRole")}</DialogTitle>
          </DialogHeader>
          <div className="space-y-4 py-2">
            <div className="space-y-1.5">
              <Label htmlFor="rbac-edit-code">{t("adminRbac.codeLabel")}</Label>
              <Input id="rbac-edit-code" value={editTarget?.code ?? ""} disabled />
              <p className="text-xs text-muted-foreground">{t("adminRbac.editCodeHelp")}</p>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rbac-edit-name">{t("adminRbac.nameLabel")}</Label>
              <Input
                id="rbac-edit-name"
                value={editName}
                maxLength={100}
                onChange={(event) => setEditName(event.target.value)}
                data-testid="rbac-edit-name"
              />
            </div>
            <label className="flex items-center gap-3 rounded-lg border p-3">
              <Checkbox
                checked={editActive}
                onCheckedChange={(checked) => setEditActive(checked === true)}
              />
              <span>
                <span className="block text-sm font-medium">{t("adminRbac.activeRole")}</span>
                <span className="block text-xs text-muted-foreground">
                  {t("adminRbac.activeRoleHelp")}
                </span>
              </span>
            </label>
          </div>
          <DialogFooter>
            <Button variant="ghost" onClick={() => setEditTarget(null)}>
              {t("adminRbac.cancel")}
            </Button>
            <Button
              onClick={() => updateRoleMutation.mutate()}
              disabled={updateRoleMutation.isPending || editName.trim().length < 2}
              data-testid="rbac-edit-submit"
            >
              {t("adminRbac.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={deleteTarget !== null}
        onOpenChange={(open) => {
          if (!open) setDeleteTarget(null);
        }}
      >
        <AlertDialogContent className="w-[95vw] max-w-md sm:w-full">
          <AlertDialogHeader>
            <AlertDialogTitle>{t("adminRbac.deleteRole")}</AlertDialogTitle>
            <AlertDialogDescription>
              {deleteTarget
                ? t("adminRbac.confirmDelete").replace("{code}", deleteTarget.code)
                : ""}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <AlertDialogCancel>{t("adminRbac.cancel")}</AlertDialogCancel>
            <AlertDialogAction
              className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
              onClick={() => {
                if (deleteTarget) {
                  const id = deleteTarget.id;
                  setDeleteTarget(null);
                  deleteMutation.mutate(id);
                }
              }}
              data-testid="rbac-delete-confirm"
            >
              {t("adminRbac.deleteRole")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </AdminLayout>
  );
}
