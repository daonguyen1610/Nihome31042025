import { focusFormField } from "@/lib/formFocus";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useEffect, useMemo, useState } from "react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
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
import { useI18n } from "@/lib/i18n";
import type { CreateUserRequest, UpdateUserRequest, UserDetailResponse } from "@/services/adminApi";
import type { RoleGroupResponse, RoleResponse } from "@/services/rbacApi";

type UserFormModalProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Full RBAC role catalog (system + custom). Inactive roles are filtered by the parent. */
  roles: RoleResponse[];
  /** Departments a department head (Trưởng bộ phận) can lead. */
  departments: RoleGroupResponse[];
  user: UserDetailResponse | null;
  submitting: boolean;
  onSubmit: (payload: CreateUserRequest | UpdateUserRequest) => Promise<void>;
};

type FormState = {
  fullName: string;
  phoneNumber: string;
  email: string;
  password: string;
  /** Selected RBAC role code (e.g. "ADMIN", "PROJECT_MANAGER"). */
  role: string;
  /** The department a department head leads; empty for other roles. */
  departmentId: string;
  isActive: boolean;
};

const PUBLIC_ROLE_CODE = "USER";

const emptyForm: FormState = {
  fullName: "",
  phoneNumber: "",
  email: "",
  password: "",
  role: "",
  departmentId: "",
  isActive: true,
};

export default function UserFormModal({
  open,
  onOpenChange,
  roles,
  departments,
  user,
  submitting,
  onSubmit,
}: UserFormModalProps) {
  const { t, lang } = useI18n();
  const [form, setForm] = useState<FormState>(emptyForm);
  const [error, setError] = useState<{ field: keyof FormState; message: string } | null>(null);
  const isEdit = Boolean(user);

  const defaultRole = useMemo(
    () => roles.find((item) => item.code === PUBLIC_ROLE_CODE)?.code ?? roles[0]?.code ?? "",
    [roles],
  );

  // RoleResponse exposes both a backend-supplied display name and an optional
  // i18n key. Prefer the translation if a key is present and resolves; otherwise
  // fall back to the seed-time name so custom roles without translations still
  // render usefully.
  const renderRoleLabel = (role: RoleResponse): string => {
    if (role.labelKey) {
      const translated = t(role.labelKey);
      if (translated && translated !== role.labelKey) return translated;
    }
    return role.name;
  };

  useEffect(() => {
    if (!open) return;

    setError(null);
    setForm(
      user
        ? {
            fullName: user.fullName ?? "",
            phoneNumber: user.phoneNumber,
            email: user.email ?? "",
            password: "",
            role: user.role,
            departmentId: user.departmentId ? String(user.departmentId) : "",
            isActive: user.isActive,
          }
        : {
            ...emptyForm,
            role: defaultRole,
          },
    );
  }, [defaultRole, open, user]);

  const updateField = <K extends keyof FormState>(key: K, value: FormState[K]) => {
    if (error?.field === key) setError(null);
    setForm((prev) => ({ ...prev, [key]: value }));
  };

  const headsDepartment = roles.some((role) => role.code === form.role && role.grantsByDepartment);
  const departmentId = headsDepartment && form.departmentId ? Number(form.departmentId) : null;

  const submit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (submitting || roles.length === 0) return;
    const invalid = (field: keyof FormState, key: string) => {
      setError({ field, message: t(key) });
      focusFormField(`user-${field}`);
    };
    if (form.fullName.trim().length < 2)
      return invalid("fullName", "adminUsers.validation.fullName");
    if (!isEdit && form.phoneNumber.trim().length < 8)
      return invalid("phoneNumber", "adminUsers.validation.phone");
    const email = form.email.trim();
    if (!email) return invalid("email", "adminUsers.validation.email");
    if (!isEdit && form.password.length < 6)
      return invalid("password", "adminUsers.validation.password");
    if (!form.role) return invalid("role", "adminUsers.validation.role");
    if (headsDepartment && !departmentId)
      return invalid("departmentId", "adminUsers.validation.department");
    setError(null);

    if (isEdit) {
      await onSubmit({
        fullName: form.fullName.trim(),
        email,
        role: form.role,
        departmentId,
        isActive: form.isActive,
      });
      return;
    }

    await onSubmit({
      fullName: form.fullName.trim(),
      phoneNumber: form.phoneNumber.trim(),
      email,
      password: form.password,
      role: form.role,
      departmentId,
    });
  };

  const fieldError = (field: keyof FormState) =>
    error?.field === field
      ? { "aria-invalid": true as const, "aria-describedby": `user-${field}-error` }
      : {};
  const message = (field: keyof FormState) =>
    error?.field === field ? (
      <AdminFieldError id={`user-${field}-error`} message={error.message} />
    ) : null;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex flex-col overflow-hidden sm:max-w-xl">
        <DialogHeader className="shrink-0 pr-8 text-left">
          <DialogTitle>{isEdit ? t("adminUsers.editUser") : t("adminUsers.addUser")}</DialogTitle>
        </DialogHeader>

        <form onSubmit={submit} className="flex min-h-0 flex-col gap-4">
          <div className="-mx-1 min-h-0 min-w-0 space-y-4 overflow-y-auto overflow-x-hidden overscroll-contain p-1 [overflow-wrap:anywhere]">
            <div className="space-y-1.5" data-form-field="user-fullName">
              <Label className="text-xs" htmlFor="user-full-name">
                {t("adminUsers.fullName")} *
              </Label>
              <Input
                id="user-full-name"
                {...fieldError("fullName")}
                value={form.fullName}
                onChange={(event) => updateField("fullName", event.target.value)}
                autoComplete="name"
                required
              />
              {message("fullName")}
            </div>

            <div className="space-y-1.5" data-form-field="user-phoneNumber">
              <Label className="text-xs" htmlFor="user-phone">
                {t("adminUsers.phoneNumber")} {!isEdit && "*"}
              </Label>
              <Input
                id="user-phone"
                {...fieldError("phoneNumber")}
                value={form.phoneNumber}
                onChange={(event) => updateField("phoneNumber", event.target.value)}
                autoComplete="tel"
                disabled={isEdit}
                required
              />
              {message("phoneNumber")}
            </div>

            <div className="space-y-1.5" data-form-field="user-email">
              <Label className="text-xs" htmlFor="user-email">
                {t("adminUsers.email")} *
              </Label>
              <Input
                id="user-email"
                {...fieldError("email")}
                type="email"
                value={form.email}
                onChange={(event) => updateField("email", event.target.value)}
                autoComplete="email"
                required
              />
              {message("email")}
            </div>

            {!isEdit && (
              <div className="space-y-1.5" data-form-field="user-password">
                <Label className="text-xs" htmlFor="user-password">
                  {t("adminUsers.password")} *
                </Label>
                <Input
                  id="user-password"
                  {...fieldError("password")}
                  type="password"
                  value={form.password}
                  onChange={(event) => updateField("password", event.target.value)}
                  autoComplete="new-password"
                  required
                />
                {message("password")}
              </div>
            )}

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              <div className="space-y-1.5" data-form-field="user-role">
                <Label className="text-xs" htmlFor="user-role">
                  {t("adminUsers.role")} *
                </Label>
                <Select value={form.role} onValueChange={(v) => updateField("role", v)}>
                  <SelectTrigger id="user-role" aria-required="true" {...fieldError("role")}>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {roles.map((role) => (
                      <SelectItem key={role.code} value={role.code}>
                        {renderRoleLabel(role)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                {message("role")}
              </div>

              {headsDepartment && (
                <div className="space-y-1.5" data-form-field="user-departmentId">
                  <Label className="text-xs" htmlFor="user-department">
                    {t("adminUsers.department")} *
                  </Label>
                  <Select
                    value={form.departmentId}
                    onValueChange={(v) => updateField("departmentId", v)}
                  >
                    <SelectTrigger
                      id="user-department"
                      aria-required="true"
                      {...fieldError("departmentId")}
                    >
                      <SelectValue placeholder={t("adminUsers.departmentPlaceholder")} />
                    </SelectTrigger>
                    <SelectContent>
                      {departments.map((group) => (
                        <SelectItem key={group.id} value={String(group.id)}>
                          {group.names?.[lang] || t(group.labelKey)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                  {message("departmentId")}
                  <p className="text-xs text-muted-foreground">
                    {t("adminUsers.departmentHeadHelp")}
                  </p>
                </div>
              )}

              {isEdit && (
                <div className="mt-6 flex items-center justify-between gap-3 rounded-md border px-4 py-3">
                  <span className="text-sm font-medium">{t("adminUsers.active")}</span>
                  <Switch
                    checked={form.isActive}
                    onCheckedChange={(checked) => updateField("isActive", checked)}
                    aria-label={t("adminUsers.active")}
                  />
                </div>
              )}
            </div>
          </div>
          <AdminFormFooter>
            <Button
              type="button"
              variant="outline"
              onClick={() => onOpenChange(false)}
              disabled={submitting}
            >
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={submitting || roles.length === 0}>
              {submitting ? t("common.loading") : isEdit ? t("form.update") : t("form.create")}
            </Button>
          </AdminFormFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
