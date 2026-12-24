import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Edit, Plus, RefreshCw, Search, ShieldOff, Trash2, UserRound } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageError, PageNoMatches, ListSkeleton } from "@/components/PageState";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { StatusPill } from "@/components/admin/StatusPill";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Switch } from "@/components/ui/switch";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { useI18n, translateError } from "@/lib/i18n";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useNavigate } from "react-router-dom";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useAppDispatch, useAppSelector } from "@/store";
import { logoutThunk } from "@/store/authSlice";
import { codedErrorMessage, extractApiError } from "@/lib/apiError";
import {
  adminApi,
  type CreateUserRequest,
  type DeletionImpactResponse,
  type UpdateUserRequest,
  type UserDetailResponse,
  type UserListItemResponse,
} from "@/services/adminApi";
import { rbacApi, type RoleResponse, type RoleGroupResponse } from "@/services/rbacApi";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { newIdempotencyKey } from "@/lib/api";
import UserFormModal from "./UserFormModal";

const PAGE_SIZE = 20;

const ROLE_STYLES: Record<string, string> = {
  SUPER_ADMIN: "border-border bg-muted text-foreground",
  ADMIN: "border-border bg-muted text-foreground",
  USER: "border-border bg-muted text-foreground",
};

const getErrorMessage = (
  error: unknown,
  t: (key: string, params?: Record<string, string | number>) => string,
) => {
  if (
    typeof error === "object" &&
    error !== null &&
    "response" in error &&
    typeof error.response === "object" &&
    error.response !== null &&
    "data" in error.response &&
    typeof error.response.data === "object" &&
    error.response.data !== null
  ) {
    const data = error.response.data as {
      detail?: unknown;
      message?: unknown;
      code?: unknown;
      errors?: Record<string, unknown>;
    };
    if (data.code === "PEOPLE_DEPARTMENT_FILTER_INVALID" || data.errors?.departmentId)
      return t("people.invalidDepartment");
    const coded = codedErrorMessage(data, t);
    if (coded) return coded;
    if (typeof data.detail === "string") return data.detail;
    if (typeof data.message === "string") return data.message;
  }

  return translateError(t, getUiError(error, t, t("common.error")));
};

export default function UserList() {
  const { t } = useI18n();
  const { toast } = useToast();
  const confirm = useConfirm();
  const { has } = usePermissions();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  const [items, setItems] = useState<UserListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  // Full RBAC catalog (system + custom). Inactive roles are filtered out below
  // before being handed to the form so the dropdown only shows assignable roles.
  const [allRoles, setAllRoles] = useState<RoleResponse[]>([]);
  const [departments, setDepartments] = useState<RoleGroupResponse[]>([]);
  const [searchText, setSearchText] = useState("");
  const [search, setSearch] = useState("");
  const [role, setRole] = useState("");
  const [department, setDepartment] = useState("all");
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [editingUser, setEditingUser] = useState<UserDetailResponse | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [busyUserId, setBusyUserId] = useState<number | null>(null);
  const [resettingUserId, setResettingUserId] = useState<number | null>(null);
  const [reloadCount, setReloadCount] = useState(0);
  const [pendingDelete, setPendingDelete] = useState<UserListItemResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [loadingImpact, setLoadingImpact] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [filtersOpen, setFiltersOpen] = useState(false);

  const roles = useMemo(() => allRoles.filter((item) => item.isActive), [allRoles]);
  const filterRoles = useMemo(
    () =>
      allRoles.filter(
        (item) =>
          item.isActive &&
          (department === "all" ||
            String(
              departments.some((group) => group.id === item.roleGroupId) ? item.roleGroupId : 0,
            ) === department),
      ),
    [allRoles, department, departments],
  );

  // Build a code -> display label map for the user-list role chip. Prefer the
  // backend-supplied translation key (if it resolves) over the raw name, so
  // localized labels still work for the seeded system roles.
  const roleLabelMap = useMemo(() => {
    const map = new Map<string, string>();
    for (const role of allRoles) {
      const translated = role.labelKey ? t(role.labelKey) : undefined;
      map.set(role.code, translated && translated !== role.labelKey ? translated : role.name);
    }
    return map;
  }, [allRoles, t]);

  const startRequest = useRequestGuard();
  const loadData = useCallback(async () => {
    // Search runs as the person types, so only the newest reply may change the list.
    const isCurrent = startRequest();
    setLoading(true);
    setError(null);
    try {
      const [usersRes, rolesRes, groupsRes] = await Promise.all([
        adminApi.getUsers({
          skip: (page - 1) * PAGE_SIZE,
          take: PAGE_SIZE,
          search: search || undefined,
          role: role || undefined,
          departmentId: department === "all" ? undefined : Number(department),
        }),
        rbacApi.listRoles(),
        rbacApi.listRoleGroups(),
      ]);
      if (!isCurrent()) return;
      setItems(usersRes.data.items);
      setTotal(usersRes.data.total);
      setAllRoles(rolesRes.data);
      setDepartments(groupsRes.data);
    } catch (err) {
      if (isCurrent()) setError(getErrorMessage(err, t) ?? t("common.error"));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [page, role, search, department, t, startRequest]);

  useEffect(() => {
    void loadData();
  }, [loadData, reloadCount]);

  const openCreate = () => {
    setEditingUser(null);
    setModalOpen(true);
  };

  const openEdit = async (user: UserListItemResponse) => {
    setBusyUserId(user.id);
    try {
      const { data } = await adminApi.getUser(user.id);
      setEditingUser(data);
      setModalOpen(true);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(err, t),
        variant: "destructive",
      });
    } finally {
      setBusyUserId(null);
    }
  };

  const submitUser = async (payload: CreateUserRequest | UpdateUserRequest) => {
    setSubmitting(true);
    try {
      const idempotencyKey = newIdempotencyKey();
      if (editingUser) {
        await adminApi.updateUser(editingUser.id, payload as UpdateUserRequest, idempotencyKey);
        toast({ title: t("form.updated") });
      } else {
        await adminApi.createUser(payload as CreateUserRequest, idempotencyKey);
        toast({ title: t("form.created") });
      }
      setModalOpen(false);
      setEditingUser(null);
      await loadData();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(err, t),
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  };

  const toggleActive = async (user: UserListItemResponse) => {
    setBusyUserId(user.id);
    try {
      await adminApi.toggleUserActive(user.id);
      toast({ title: t("form.updated") });
      await loadData();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(err, t),
        variant: "destructive",
      });
    } finally {
      setBusyUserId(null);
    }
  };

  const canResetTwoFactor = (user: UserListItemResponse) =>
    has(ADMIN_PERMS.usersManage) &&
    currentUserId != null &&
    currentUserId !== user.id &&
    user.twoFactorEnabled;

  const resetTwoFactor = async (user: UserListItemResponse) => {
    if (!canResetTwoFactor(user) || resettingUserId !== null) return;
    const name = user.fullName ?? user.phoneNumber;
    if (
      !(await confirm(t("adminUsers.twoFactor.resetConfirm", { name }), {
        confirmLabel: t("adminUsers.twoFactor.reset"),
      }))
    )
      return;

    setResettingUserId(user.id);
    try {
      await adminApi.resetUserTwoFactor(user.id);
      setItems((current) =>
        current.map((item) => (item.id === user.id ? { ...item, twoFactorEnabled: false } : item)),
      );
      toast({ title: t("adminUsers.twoFactor.resetDone") });
      setReloadCount((count) => count + 1);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(err, t),
        variant: "destructive",
      });
    } finally {
      setResettingUserId(null);
    }
  };

  const setTwoFactor = async (user: UserListItemResponse, required: boolean) => {
    const name = user.fullName ?? user.phoneNumber;
    if (
      !required &&
      !(await confirm(t("adminUsers.twoFactor.offConfirm", { name }), {
        confirmLabel: t("adminUsers.twoFactor.turnOff"),
      }))
    )
      return;
    // Turning it on for yourself ends this session at the next request, so say so first.
    if (
      required &&
      currentUserId === user.id &&
      !(await confirm(t("adminUsers.twoFactor.onSelfConfirm"), {
        confirmLabel: t("adminUsers.twoFactor.turnOn"),
        destructive: false,
      }))
    )
      return;
    setResettingUserId(user.id);
    try {
      await adminApi.setUserTwoFactor(user.id, required);
      toast({ title: t("adminUsers.twoFactor.saved") });
      // The server now refuses this session, so go to sign-in instead of showing load errors.
      if (required && currentUserId === user.id) {
        await dispatch(logoutThunk());
        navigate("/login", { replace: true });
        return;
      }
      setReloadCount((count) => count + 1);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(err, t),
        variant: "destructive",
      });
    } finally {
      setResettingUserId(null);
    }
  };

  const askDelete = async (user: UserListItemResponse) => {
    setPendingDelete(user);
    setDeleteImpact(null);
    setDeleteError(null);
    setLoadingImpact(true);
    try {
      setDeleteImpact((await adminApi.getUserDeletionImpact(user.id)).data);
    } catch (err) {
      setDeleteError(getErrorMessage(err, t) ?? t("common.error"));
    } finally {
      setLoadingImpact(false);
    }
  };
  const confirmDelete = async (confirmation: string) => {
    if (!pendingDelete || !deleteImpact) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      const response = await adminApi.hardDeleteUser(pendingDelete.id, {
        planToken: deleteImpact.planToken,
        confirmation,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(getErrorMessage(err, t) ?? t("common.error"));
      throw err;
    } finally {
      setDeleting(false);
    }
  };
  const deleteCompleted = async () => {
    toast({ title: t("form.deleted") });
    setPendingDelete(null);
    await loadData();
  };
  // Search waits for a pause in typing, so there is no separate search button.
  useEffect(() => {
    const next = searchText.trim();
    if (next === search) return;
    const timer = window.setTimeout(() => {
      setSearch(next);
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchText, search]);

  const filterCount = (department !== "all" ? 1 : 0) + (role ? 1 : 0);
  const narrowed = searchText.trim() !== "" || filterCount > 0;
  const clearFilters = () => {
    setSearchText("");
    setSearch("");
    setDepartment("all");
    setRole("");
    setPage(1);
  };

  const avatarPalette = [
    "bg-info-soft text-info-strong ring-info/30",
    "bg-success-soft text-success-strong ring-success/30",
    "bg-indigo/10 text-indigo ring-indigo/30",
    "bg-warning-soft text-warning-strong ring-warning/30",
    "bg-info-soft text-info-strong ring-info/30",
    "bg-danger-soft text-danger-strong ring-danger/30",
    "bg-indigo/10 text-indigo ring-indigo/30",
  ];

  const userInitials = (fullName?: string | null) => {
    const parts = (fullName ?? "").trim().split(/\s+/).filter(Boolean);
    if (parts.length === 0) return null;
    if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
    return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
  };

  const avatar = (user: UserListItemResponse) => {
    const key = user.fullName || String(user.id);
    let hash = 0;
    for (let i = 0; i < key.length; i += 1) hash = (hash * 31 + key.charCodeAt(i)) >>> 0;
    const tone = avatarPalette[hash % avatarPalette.length];
    const initials = userInitials(user.fullName);
    return (
      <div
        className={cn(
          "flex h-9 w-9 shrink-0 items-center justify-center rounded-full text-xs font-semibold ring-1 ring-inset",
          tone,
        )}
      >
        {user.avatarUrl ? (
          <img
            loading="lazy"
            decoding="async"
            src={user.avatarUrl}
            alt=""
            className="h-full w-full rounded-full object-cover"
          />
        ) : (
          (initials ?? <UserRound className="h-4 w-4" />)
        )}
      </div>
    );
  };

  const roleCell = (user: UserListItemResponse) => (
    <>
      <Badge
        variant="outline"
        className={cn("font-medium", ROLE_STYLES[user.role] ?? ROLE_STYLES.USER)}
      >
        {roleLabelMap.get(user.role) ?? user.role}
      </Badge>
      <p className="mt-1 text-xs text-muted-foreground">
        {user.departmentLabelKey ? t(user.departmentLabelKey) : t("people.departmentUnassigned")}
      </p>
    </>
  );

  const statusCell = (user: UserListItemResponse) => (
    <div className="space-y-1">
      <label className="flex items-center gap-2">
        <Switch
          checked={user.isActive}
          onCheckedChange={() => toggleActive(user)}
          disabled={busyUserId === user.id || resettingUserId === user.id}
          aria-label={`${t("adminUsers.active")} · ${user.fullName ?? user.phoneNumber}`}
        />
        <span className="text-sm text-muted-foreground">
          {user.isActive ? t("adminUsers.active") : t("adminUsers.inactive")}
        </span>
      </label>
      <label className="flex items-center gap-2">
        <Switch
          checked={user.twoFactorRequired}
          onCheckedChange={(required) => void setTwoFactor(user, required)}
          disabled={!has(ADMIN_PERMS.usersManage) || resettingUserId !== null}
          aria-label={`${t("adminUsers.twoFactor.column")} · ${user.fullName ?? user.phoneNumber}`}
        />
        <span className="text-sm text-muted-foreground">{t("adminUsers.twoFactor.column")}</span>
      </label>
      {user.twoFactorEnabled && (
        <StatusPill tone="success" className="max-w-full whitespace-normal">
          {t("adminUsers.twoFactor.setUp")}
        </StatusPill>
      )}
      {canResetTwoFactor(user) && (
        <div>
          <Button
            type="button"
            variant="ghost"
            size="sm"
            onClick={() => void resetTwoFactor(user)}
            title={t("adminUsers.twoFactor.lostPhone")}
            disabled={busyUserId === user.id || resettingUserId !== null}
            className="-ml-2.5 h-auto min-h-8 whitespace-normal text-left"
            aria-label={`${t("adminUsers.twoFactor.reset")} · ${user.fullName ?? user.phoneNumber}`}
          >
            {resettingUserId === user.id ? (
              <RefreshCw aria-hidden="true" className="animate-spin" />
            ) : (
              <ShieldOff aria-hidden="true" />
            )}
            {t("adminUsers.twoFactor.reset")}
          </Button>
        </div>
      )}
    </div>
  );

  const rowActions = (user: UserListItemResponse) => {
    const disabled = busyUserId === user.id || resettingUserId === user.id;
    const name = user.fullName ?? user.phoneNumber;
    return (
      <div className="flex items-center justify-end gap-1">
        <Button
          type="button"
          variant="ghost"
          size="icon"
          onClick={() => {
            if (!disabled) void openEdit(user);
          }}
          aria-disabled={disabled}
          title={t("common.edit")}
          aria-label={`${t("common.edit")} · ${name}`}
        >
          {busyUserId === user.id ? (
            <RefreshCw className="h-4 w-4 animate-spin" />
          ) : (
            <Edit className="h-4 w-4" />
          )}
        </Button>
        <Button
          type="button"
          variant="ghost"
          size="icon"
          onClick={() => void askDelete(user)}
          disabled={disabled}
          title={t("common.delete")}
          aria-label={`${t("common.delete")} · ${name}`}
          className="text-destructive hover:text-destructive"
        >
          <Trash2 className="h-4 w-4" />
        </Button>
      </div>
    );
  };

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("adminUsers.title")}
          count={loading && items.length === 0 ? undefined : total}
          description={t("adminUsers.intro")}
          actions={
            <Button onClick={openCreate}>
              <Plus className="mr-1.5 h-4 w-4" /> {t("adminUsers.addUser")}
            </Button>
          }
        />

        <ListPanel
          search={
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                aria-label={t("common.search")}
                value={searchText}
                onChange={(event) => setSearchText(event.target.value)}
                placeholder={t("adminUsers.searchPlaceholder")}
                className="pl-9"
              />
            </div>
          }
          filterCount={filterCount}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={narrowed ? clearFilters : undefined}
          filters={
            <>
              <div className="space-y-2">
                <Label className="text-xs" htmlFor="user-department">
                  {t("people.departmentFilter")}
                </Label>
                <Select
                  value={department}
                  onValueChange={(value) => {
                    setDepartment(value);
                    setRole("");
                    setPage(1);
                  }}
                >
                  <SelectTrigger id="user-department">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="all">{t("people.allDepartments")}</SelectItem>
                    <SelectItem value="0">{t("people.departmentUnassigned")}</SelectItem>
                    {departments.map((item) => (
                      <SelectItem key={item.id} value={String(item.id)}>
                        {t(item.labelKey)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="space-y-2">
                <Label className="text-xs" htmlFor="user-role">
                  {t("adminUsers.role")}
                </Label>
                <Select
                  value={role || "__all"}
                  onValueChange={(v) => {
                    setPage(1);
                    setRole(v === "__all" ? "" : v);
                  }}
                >
                  <SelectTrigger id="user-role">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all">{t("adminUsers.allRoles")}</SelectItem>
                    {filterRoles.map((item) => (
                      <SelectItem key={item.code} value={item.code}>
                        {roleLabelMap.get(item.code) ?? item.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </>
          }
          footer={
            !error &&
            total > PAGE_SIZE && (
              <ListPagination
                page={page}
                pageSize={PAGE_SIZE}
                total={total}
                onPageChange={setPage}
                disabled={loading}
              />
            )
          }
        >
          {error ? (
            <div className="p-3">
              <PageError message={error} onRetry={loadData} />
            </div>
          ) : loading && items.length === 0 ? (
            <div className="p-3">
              <ListSkeleton />
            </div>
          ) : items.length === 0 ? (
            <div className="p-3">
              {narrowed ? (
                <PageNoMatches onClear={clearFilters} />
              ) : (
                <PageEmpty message={t("adminUsers.empty")} />
              )}
            </div>
          ) : (
            <div aria-busy={loading} className={cn(loading && "opacity-60")}>
              {/* Below xl the role and status columns squeeze the name, so each person is a row
                  of their own. */}
              <ul className="divide-y xl:hidden">
                {items.map((user) => (
                  <li key={user.id} className="flex items-start gap-3 p-4">
                    {avatar(user)}
                    <div className="min-w-0 flex-1 space-y-2">
                      <div>
                        <p className="font-medium">{user.fullName ?? t("adminUsers.unnamed")}</p>
                        <p className="text-sm text-muted-foreground [overflow-wrap:anywhere]">
                          {[user.phoneNumber, user.email].filter(Boolean).join(" · ")}
                        </p>
                      </div>
                      <div>{roleCell(user)}</div>
                      {statusCell(user)}
                    </div>
                    {rowActions(user)}
                  </li>
                ))}
              </ul>

              <div className="hidden overflow-x-auto xl:block">
                <table className="w-full text-sm">
                  <thead className="border-b bg-workspace/65 text-left text-xs text-muted-foreground">
                    <tr>
                      <th className="px-3.5 py-2.5 font-medium">{t("adminUsers.user")}</th>
                      <th className="px-3.5 py-2.5 font-medium">{t("adminUsers.role")}</th>
                      <th className="px-3.5 py-2.5 font-medium">{t("common.status")}</th>
                      <th className="w-24 px-3.5 py-2.5">
                        <span className="sr-only">{t("common.actions")}</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/80">
                    {items.map((user) => (
                      <tr key={user.id} className="transition-colors hover:bg-workspace/50">
                        <td className="px-3.5 py-2.5">
                          <div className="flex items-center gap-2.5">
                            {avatar(user)}
                            <div className="min-w-0">
                              <p className="text-[13px] font-medium">
                                {user.fullName ?? t("adminUsers.unnamed")}
                              </p>
                              <p className="font-mono text-[11px] text-muted-foreground [overflow-wrap:anywhere]">
                                {[user.phoneNumber, user.email].filter(Boolean).join(" · ")}
                              </p>
                            </div>
                          </div>
                        </td>
                        <td className="px-3.5 py-2.5">{roleCell(user)}</td>
                        <td className="whitespace-nowrap px-3.5 py-2.5">{statusCell(user)}</td>
                        <td className="px-3.5 py-2.5">
                          <div className="row-actions-reveal">{rowActions(user)}</div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </ListPanel>
      </div>

      <DeletionImpactDialog
        open={pendingDelete !== null}
        impact={deleteImpact}
        loading={loadingImpact}
        deleting={deleting}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleting) setPendingDelete(null);
        }}
        onConfirm={confirmDelete}
        onCompleted={deleteCompleted}
      />
      <UserFormModal
        open={modalOpen}
        onOpenChange={setModalOpen}
        roles={roles}
        departments={departments}
        user={editingUser}
        submitting={submitting}
        onSubmit={submitUser}
      />
    </AdminLayout>
  );
}
