import { FieldControl } from "@/components/ui/field-scope";
import { useEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  Eye,
  EyeOff,
  FolderOpen,
  Key,
  Lock,
  Mail,
  Phone,
  Save,
  Shield,
  Trash2,
  Upload,
  User as UserIcon,
} from "lucide-react";
import { isAxiosError } from "axios";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import AdminLayout from "@/components/layout/AdminLayout";
import Layout from "@/components/layout/Layout";
import { PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { StatusPill } from "@/components/admin/StatusPill";
import { PageEmpty } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { cn } from "@/lib/utils";
import { useAppDispatch, useAppSelector } from "@/store";
import { setUser } from "@/store/authSlice";
import { meApi, type UserDocumentResponse } from "@/services/meApi";
import { newIdempotencyKey } from "@/lib/api";
import { groupNumber } from "@/lib/numberFormat";

interface FormData {
  fullName: string;
  email: string;
  phoneNumber: string;
}

type ProfileTab = "profile" | "documents" | "security";

const DOCUMENT_TYPES = [
  { value: "CCCD", labelKey: "profile.docType.cccd", fallback: "CCCD" },
  { value: "PASSPORT", labelKey: "profile.docType.passport", fallback: "Hộ chiếu" },
  { value: "OTHER", labelKey: "profile.docType.other", fallback: "Giấy tờ khác" },
];

const formatBytes = (n: number): string => {
  if (n < 1024) return `${groupNumber(n)} B`;
  if (n < 1024 * 1024) return `${groupNumber((n / 1024).toFixed(1))} KB`;
  return `${groupNumber((n / 1024 / 1024).toFixed(2))} MB`;
};

const extractError = (err: unknown, fallback: string): string => {
  if (isAxiosError(err)) {
    const data = err.response?.data as { detail?: string; message?: string } | undefined;
    if (data?.detail) return data.detail;
    if (data?.message) return data.message;
  }
  return fallback;
};

const getInitials = (name?: string | null) => {
  const parts = (name ?? "").trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return "U";
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
};

const MyProfile = () => {
  const { t } = useI18n();
  const { toast } = useToast();
  const dispatch = useAppDispatch();
  const authUser = useAppSelector((s) => s.auth.user);
  const { permissions } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();

  const rawTab = searchParams.get("tab");
  const activeTab: ProfileTab =
    rawTab === "security" || rawTab === "documents" ? rawTab : "profile";

  const setActiveTab = (next: ProfileTab) => {
    setSearchParams(
      (current) => {
        const params = new URLSearchParams(current);
        if (next === "profile") params.delete("tab");
        else params.set("tab", next);
        return params;
      },
      { replace: true },
    );
  };

  const [data, setData] = useState<FormData>({ fullName: "", email: "", phoneNumber: "" });
  const [savingProfile, setSavingProfile] = useState(false);

  useEffect(() => {
    if (authUser) {
      setData({
        fullName: authUser.fullName ?? "",
        email: authUser.email ?? "",
        phoneNumber: authUser.phoneNumber ?? "",
      });
    }
  }, [authUser]);

  const update = <K extends keyof FormData>(key: K, value: FormData[K]) =>
    setData((d) => ({ ...d, [key]: value }));

  const handleSubmitProfile = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!data.fullName.trim()) {
      toast({
        title: t("form.required") || "Vui lòng nhập họ và tên",
        variant: "destructive",
      });
      return;
    }
    if (!data.email.trim()) {
      toast({
        title: t("profile.emailRequired") || "Vui lòng nhập email",
        variant: "destructive",
      });
      return;
    }
    setSavingProfile(true);
    try {
      const res = await meApi.updateMe(
        {
          fullName: data.fullName.trim(),
          email: data.email.trim(),
        },
        newIdempotencyKey(),
      );
      if (authUser) {
        dispatch(
          setUser({
            ...authUser,
            fullName: res.data.fullName ?? "",
            email: res.data.email,
          }),
        );
      }
      toast({ title: t("profile.updated") || "Đã cập nhật hồ sơ" });
    } catch (err) {
      toast({
        title: extractError(err, t("profile.updateFailed") || "Cập nhật thất bại"),
        variant: "destructive",
      });
    } finally {
      setSavingProfile(false);
    }
  };

  if (!authUser) return null;

  const isAdminShell = permissions.size > 0;
  const initials = getInitials(authUser.fullName);

  const content = (
    <div className="space-y-5">
      <PageHeader
        title={t("profile.myProfile") || "Hồ sơ của tôi"}
        description={t("profile.manageInfo") || "Quản lý thông tin tài khoản của bạn"}
      />

      {/* Profile Identity Hero */}
      <section className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_12px_-4px_rgba(15,23,42,0.08)]">
        <div className="h-20 bg-gradient-to-r from-[#0F172A] via-[#1B3156] to-[#2563EB] relative">
          <div
            className="absolute inset-0 opacity-20"
            style={{
              backgroundImage: "radial-gradient(rgba(255,255,255,0.6) 1px, transparent 1px)",
              backgroundSize: "18px 18px",
            }}
            aria-hidden
          />
        </div>
        <div className="px-5 pb-5 pt-3 sm:px-6">
          <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
            <div className="flex min-w-0 items-start gap-4">
              <div className="relative z-10 -mt-10 flex h-16 w-16 shrink-0 items-center justify-center rounded-2xl bg-gradient-to-br from-[#2563EB] to-[#4F46E5] text-lg font-bold text-white shadow-md ring-4 ring-card">
                {initials}
              </div>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <h2 className="truncate text-lg font-bold tracking-tight text-foreground">
                    {authUser.fullName || authUser.email}
                  </h2>
                  <StatusPill tone={authUser.isActive ? "success" : "neutral"}>
                    {authUser.isActive
                      ? t("profile.active") || "Đang hoạt động"
                      : t("profile.inactive") || "Tạm khoá"}
                  </StatusPill>
                </div>
                <div className="mt-1 flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground">
                  {authUser.email && (
                    <span className="inline-flex items-center gap-1.5">
                      <Mail className="h-3.5 w-3.5 text-blue-500" aria-hidden />
                      <span className="truncate">{authUser.email}</span>
                    </span>
                  )}
                  {authUser.phoneNumber && (
                    <span className="inline-flex items-center gap-1.5 font-mono">
                      <Phone className="h-3.5 w-3.5 text-emerald-500" aria-hidden />
                      <span>{authUser.phoneNumber}</span>
                    </span>
                  )}
                </div>
              </div>
            </div>
            <div className="flex shrink-0 flex-wrap items-center gap-2">
              <Badge
                variant="outline"
                className="rounded-md px-2 border-indigo-200 bg-indigo-50 font-mono text-[11px] font-semibold text-indigo-700"
              >
                <Shield className="h-3 w-3" aria-hidden />
                {authUser.role}
              </Badge>
            </div>
          </div>
        </div>
      </section>

      <PageTabs
        label={t("profile.myProfile") || "Hồ sơ của tôi"}
        value={activeTab}
        onChange={setActiveTab}
        tabs={[
          {
            value: "profile",
            label: t("profile.personalInfo") || "Thông tin cá nhân",
          },
          {
            value: "documents",
            label: t("profile.myDocuments") || "Tài liệu của tôi",
          },
          {
            value: "security",
            label: t("profile.security") || "Bảo mật tài khoản",
          },
        ]}
      />

      <div className="grid grid-cols-1 items-start gap-5 xl:grid-cols-[minmax(0,1fr)_320px]">
        <div className="min-w-0">
          {activeTab === "profile" && (
            <form
              onSubmit={handleSubmitProfile}
              className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_12px_-4px_rgba(15,23,42,0.07)]"
            >
              <SectionHeader
                icon={<UserIcon className="h-4 w-4" />}
                iconBg="bg-blue-50 text-blue-600 ring-blue-100"
                title={t("profile.personalInfo") || "Thông tin cá nhân"}
                subtitle={t("profile.personalInfoHint") || "Cập nhật thông tin liên hệ của bạn"}
              />
              <div className="p-5 sm:p-6">
                <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                  <div className="space-y-1.5 md:col-span-2">
                    <Label htmlFor="profile-full-name" className="text-xs font-semibold">
                      {t("profile.fullName") || "Họ và tên"} *
                    </Label>
                    <FieldControl>
                      <Input
                        id="profile-full-name"
                        value={data.fullName}
                        onChange={(e) => update("fullName", e.target.value)}
                        required
                      />
                    </FieldControl>
                  </div>
                  <div className="space-y-1.5">
                    <Label htmlFor="profile-email" className="text-xs font-semibold">
                      {t("profile.email") || "Email"} *
                    </Label>
                    <FieldControl>
                      <Input
                        id="profile-email"
                        type="email"
                        value={data.email}
                        onChange={(e) => update("email", e.target.value)}
                        required
                      />
                    </FieldControl>
                  </div>
                  <div className="space-y-1.5">
                    <Label
                      htmlFor="profile-phone"
                      className="flex items-center gap-1.5 text-xs font-semibold"
                    >
                      <span>{t("profile.phone") || "Số điện thoại"}</span>
                      <Lock className="h-3 w-3 text-muted-foreground" aria-hidden />
                    </Label>
                    <FieldControl>
                      <Input
                        id="profile-phone"
                        type="tel"
                        className="bg-slate-50 font-mono text-slate-600"
                        value={data.phoneNumber}
                        disabled
                      />
                    </FieldControl>
                  </div>
                </div>
                <p className="mt-3 text-xs text-muted-foreground">
                  {t("profile.phoneLocked") ||
                    "Số điện thoại được sử dụng để đăng nhập và không thể thay đổi."}
                </p>
                <div className="mt-5 flex justify-end border-t border-border/80 pt-4">
                  <Button type="submit" disabled={savingProfile}>
                    <Save className="h-4 w-4" />
                    {savingProfile
                      ? t("form.saving") || "Đang lưu..."
                      : t("form.update") || "Cập nhật"}
                  </Button>
                </div>
              </div>
            </form>
          )}

          {activeTab === "documents" && <DocumentsCard />}

          {activeTab === "security" && <ChangePasswordCard />}
        </div>

        {/* Account summary rail */}
        <aside className="space-y-4">
          <section className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_12px_-4px_rgba(15,23,42,0.07)]">
            <SectionHeader
              icon={<Shield className="h-4 w-4" />}
              iconBg="bg-indigo-50 text-indigo-600 ring-indigo-100"
              title={t("profile.account") || "Tài khoản"}
              subtitle={t("profile.accountHint") || "Quyền và trạng thái"}
            />
            <dl className="divide-y divide-border/75 px-5 py-2 text-[13px]">
              <div className="flex items-center justify-between gap-3 py-3">
                <dt className="text-muted-foreground">{t("profile.role") || "Vai trò"}</dt>
                <dd className="font-mono text-xs font-semibold text-foreground">{authUser.role}</dd>
              </div>
              <div className="flex items-center justify-between gap-3 py-3">
                <dt className="text-muted-foreground">{t("profile.status") || "Trạng thái"}</dt>
                <dd>
                  <StatusPill tone={authUser.isActive ? "success" : "neutral"}>
                    {authUser.isActive
                      ? t("profile.active") || "Đang hoạt động"
                      : t("profile.inactive") || "Tạm khoá"}
                  </StatusPill>
                </dd>
              </div>
              {authUser.phoneNumber && (
                <div className="flex items-center justify-between gap-3 py-3">
                  <dt className="text-muted-foreground">{t("profile.phone") || "Số điện thoại"}</dt>
                  <dd className="font-mono text-xs font-medium text-foreground">
                    {authUser.phoneNumber}
                  </dd>
                </div>
              )}
              {authUser.email && (
                <div className="flex items-center justify-between gap-3 py-3">
                  <dt className="shrink-0 text-muted-foreground">
                    {t("profile.email") || "Email"}
                  </dt>
                  <dd
                    className="truncate text-xs font-medium text-foreground"
                    title={authUser.email}
                  >
                    {authUser.email}
                  </dd>
                </div>
              )}
            </dl>
          </section>
        </aside>
      </div>
    </div>
  );

  if (isAdminShell) {
    return <AdminLayout>{content}</AdminLayout>;
  }

  return (
    <Layout>
      <div className="admin-scope min-h-[calc(100dvh-5rem)] bg-workspace">
        <div className="container-custom pb-16 pt-28">{content}</div>
      </div>
    </Layout>
  );
};

const SectionHeader = ({
  icon,
  iconBg,
  title,
  subtitle,
}: {
  icon: React.ReactNode;
  iconBg: string;
  title: string;
  subtitle?: string;
}) => (
  <div className="flex items-center gap-3 border-b border-border/80 bg-slate-50/80 px-5 py-3.5 sm:px-6">
    <div
      className={cn(
        "flex h-9 w-9 shrink-0 items-center justify-center rounded-lg ring-1 ring-inset",
        iconBg,
      )}
    >
      {icon}
    </div>
    <div className="min-w-0">
      <h3 className="text-sm font-semibold leading-tight text-foreground">{title}</h3>
      {subtitle && <p className="mt-0.5 text-xs text-muted-foreground">{subtitle}</p>}
    </div>
  </div>
);

const DocumentsCard = () => {
  const { t } = useI18n();
  const { toast } = useToast();
  const [docs, setDocs] = useState<UserDocumentResponse[]>([]);
  const [loading, setLoading] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [dragOver, setDragOver] = useState(false);
  const [docType, setDocType] = useState<string>("CCCD");
  const inputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    let active = true;
    setLoading(true);
    meApi
      .listDocuments()
      .then((r) => {
        if (active) setDocs(r.data);
      })
      .catch(() => {
        /* noop */
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);

  const uploadFiles = async (files: FileList | File[]) => {
    const list = Array.from(files);
    if (list.length === 0) return;
    setUploading(true);
    let okCount = 0;
    for (const f of list) {
      try {
        const res = await meApi.uploadDocument(f, docType);
        setDocs((prev) => [res.data, ...prev]);
        okCount++;
      } catch (err) {
        toast({
          title: extractError(err, t("profile.uploadFailed") || "Tải lên thất bại"),
          variant: "destructive",
        });
      }
    }
    setUploading(false);
    if (okCount > 0) {
      toast({
        title: `${t("profile.uploaded") || "Đã tải lên"} ${groupNumber(okCount)} ${
          t("profile.fileSuffix") || "tệp"
        }`,
      });
    }
  };

  const handleSelect = (e: React.ChangeEvent<HTMLInputElement>) => {
    if (e.target.files) {
      void uploadFiles(e.target.files);
      e.target.value = "";
    }
  };

  const handleDrop = (e: React.DragEvent) => {
    e.preventDefault();
    setDragOver(false);
    if (e.dataTransfer.files) void uploadFiles(e.dataTransfer.files);
  };

  const handleDelete = async (id: number) => {
    try {
      await meApi.deleteDocument(id);
      setDocs((prev) => prev.filter((d) => d.id !== id));
      toast({ title: t("profile.deleted") || "Đã xoá" });
    } catch (err) {
      toast({
        title: extractError(err, t("profile.deleteFailed") || "Xoá thất bại"),
        variant: "destructive",
      });
    }
  };

  return (
    <section className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_12px_-4px_rgba(15,23,42,0.07)]">
      <SectionHeader
        icon={<FolderOpen className="h-4 w-4" />}
        iconBg="bg-violet-50 text-violet-600 ring-violet-100"
        title={t("profile.myDocuments") || "Tài liệu của tôi"}
        subtitle={
          t("profile.myDocumentsHint") || "Tải lên các tài liệu cá nhân (CCCD, hộ chiếu, giấy tờ)"
        }
      />
      <div className="space-y-5 p-5 sm:p-6">
        <div className="flex flex-wrap items-center gap-3">
          <span className="text-xs font-semibold text-muted-foreground">
            {t("profile.docType") || "Loại tài liệu"}
          </span>
          <div className="flex flex-wrap gap-2">
            {DOCUMENT_TYPES.map((type) => {
              const selected = docType === type.value;
              return (
                <button
                  key={type.value}
                  type="button"
                  onClick={() => setDocType(type.value)}
                  className={cn(
                    "rounded-lg border px-3 py-1.5 text-xs font-semibold transition-all pointer-coarse:min-h-11",
                    selected
                      ? "border-blue-600 bg-blue-600 text-white shadow-xs"
                      : "border-border bg-card text-foreground/80 hover:border-blue-300 hover:bg-blue-50/50 hover:text-blue-700",
                  )}
                >
                  {t(type.labelKey) || type.fallback}
                </button>
              );
            })}
          </div>
        </div>

        <div
          role="button"
          tabIndex={0}
          onKeyDown={(e) => {
            if (e.key === "Enter" || e.key === " ") {
              e.preventDefault();
              inputRef.current?.click();
            }
          }}
          onDragOver={(e) => {
            e.preventDefault();
            setDragOver(true);
          }}
          onDragLeave={() => setDragOver(false)}
          onDrop={handleDrop}
          onClick={() => inputRef.current?.click()}
          className={cn(
            "cursor-pointer rounded-xl border-2 border-dashed p-8 text-center transition-all focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
            dragOver
              ? "border-blue-500 bg-blue-50/80"
              : "border-blue-200/90 bg-blue-50/35 hover:border-blue-400 hover:bg-blue-50/70",
          )}
        >
          <input
            ref={inputRef}
            type="file"
            accept="image/jpeg,image/png,image/gif,image/webp"
            multiple
            className="hidden"
            onChange={handleSelect}
          />
          <div className="mx-auto mb-3 flex h-12 w-12 items-center justify-center rounded-xl bg-gradient-to-br from-[#2563EB] to-[#4F46E5] text-white shadow-md">
            <Upload className="h-5 w-5" />
          </div>
          <p className="text-sm font-semibold text-foreground">
            {uploading
              ? t("profile.uploading") || "Đang tải lên..."
              : t("profile.dragDrop") || "Nhấn hoặc kéo thả ảnh vào đây"}
          </p>
          <p className="mt-1 text-xs text-muted-foreground">
            {t("profile.formatsHint") || "Hỗ trợ: JPEG, PNG, GIF, WebP (tối đa 10MB)"}
          </p>
        </div>

        <div>
          {loading ? (
            <p className="py-6 text-center text-sm text-muted-foreground">
              {t("common.loading") || "Đang tải..."}
            </p>
          ) : docs.length === 0 ? (
            <PageEmpty message={t("profile.noDocuments") || "Bạn chưa tải lên tài liệu nào"} />
          ) : (
            <ul className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              {docs.map((doc) => (
                <li
                  key={doc.id}
                  className="flex items-center gap-3 rounded-xl border border-border/80 bg-card p-3 shadow-xs transition-colors hover:border-blue-200 hover:bg-blue-50/20"
                >
                  <AdminFilePreview
                    url={doc.fileUrl}
                    fileName={doc.originalName}
                    contentType={doc.contentType}
                    fetchFile={async () => (await meApi.getDocumentContent(doc.id)).data}
                  />
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-[13px] font-semibold" title={doc.originalName}>
                      {doc.originalName}
                    </p>
                    <p className="font-mono text-[11px] text-muted-foreground">
                      {(t(`profile.docType.${doc.documentType.toLowerCase()}`) ||
                        doc.documentType) +
                        " · " +
                        formatBytes(doc.size)}
                    </p>
                  </div>
                  <Button
                    type="button"
                    variant="ghost"
                    size="icon"
                    onClick={() => handleDelete(doc.id)}
                    className="h-8 w-8 pointer-coarse:h-11 pointer-coarse:w-11 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                    aria-label={t("common.delete") || "Xoá"}
                  >
                    <Trash2 className="h-4 w-4" />
                  </Button>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </section>
  );
};

const ChangePasswordCard = () => {
  const { t } = useI18n();
  const { toast } = useToast();
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [showCurrent, setShowCurrent] = useState(false);
  const [showNew, setShowNew] = useState(false);
  const [showConfirm, setShowConfirm] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (newPassword.length < 6) {
      toast({
        title: t("profile.passwordTooShort") || "Mật khẩu mới phải có ít nhất 6 ký tự",
        variant: "destructive",
      });
      return;
    }
    if (newPassword !== confirmPassword) {
      toast({
        title: t("profile.passwordMismatch") || "Mật khẩu xác nhận không khớp",
        variant: "destructive",
      });
      return;
    }
    setSubmitting(true);
    try {
      await meApi.changePassword({ currentPassword, newPassword });
      toast({ title: t("profile.passwordChanged") || "Đổi mật khẩu thành công" });
      setCurrentPassword("");
      setNewPassword("");
      setConfirmPassword("");
    } catch (err) {
      toast({
        title: extractError(err, t("profile.passwordChangeFailed") || "Đổi mật khẩu thất bại"),
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <form
      onSubmit={submit}
      className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_12px_-4px_rgba(15,23,42,0.07)]"
    >
      <SectionHeader
        icon={<Shield className="h-4 w-4" />}
        iconBg="bg-amber-50 text-amber-600 ring-amber-100"
        title={t("profile.security") || "Bảo mật tài khoản"}
        subtitle={t("profile.securityHint") || "Thay đổi mật khẩu để bảo vệ tài khoản"}
      />
      <div className="space-y-4 p-5 sm:p-6">
        <PasswordField
          id="profile-current-password"
          label={t("profile.currentPassword") || "Mật khẩu hiện tại"}
          placeholder={t("profile.currentPasswordPlaceholder") || "Nhập mật khẩu hiện tại"}
          icon={<Lock className="h-3.5 w-3.5 text-amber-600" />}
          value={currentPassword}
          onChange={setCurrentPassword}
          show={showCurrent}
          toggleShow={() => setShowCurrent((v) => !v)}
        />
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <PasswordField
            id="profile-new-password"
            label={t("profile.newPassword") || "Mật khẩu mới"}
            placeholder={t("profile.newPasswordPlaceholder") || "Tối thiểu 6 ký tự"}
            icon={<Key className="h-3.5 w-3.5 text-blue-600" />}
            value={newPassword}
            onChange={setNewPassword}
            show={showNew}
            toggleShow={() => setShowNew((v) => !v)}
          />
          <PasswordField
            id="profile-confirm-password"
            label={t("profile.confirmPassword") || "Xác nhận mật khẩu"}
            placeholder={t("profile.confirmPasswordPlaceholder") || "Nhập lại mật khẩu mới"}
            icon={<Shield className="h-3.5 w-3.5 text-emerald-600" />}
            value={confirmPassword}
            onChange={setConfirmPassword}
            show={showConfirm}
            toggleShow={() => setShowConfirm((v) => !v)}
          />
        </div>
        <div className="flex justify-end border-t border-border/80 pt-4">
          <Button type="submit" disabled={submitting}>
            <Key className="h-4 w-4" />
            {submitting
              ? t("form.saving") || "Đang lưu..."
              : t("profile.changePassword") || "Đổi mật khẩu"}
          </Button>
        </div>
      </div>
    </form>
  );
};

const PasswordField = ({
  id,
  label,
  placeholder,
  icon,
  value,
  onChange,
  show,
  toggleShow,
}: {
  id: string;
  label: string;
  placeholder: string;
  icon: React.ReactNode;
  value: string;
  onChange: (v: string) => void;
  show: boolean;
  toggleShow: () => void;
}) => (
  <div className="space-y-1.5">
    <Label htmlFor={id} className="flex items-center gap-1.5 text-xs font-semibold">
      {icon}
      <span>{label}</span>
    </Label>
    <div className="relative">
      <Input
        id={id}
        type={show ? "text" : "password"}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        placeholder={placeholder}
        className="pr-10"
        required
      />
      <button
        type="button"
        onClick={toggleShow}
        aria-label={label}
        className="absolute right-1.5 top-1/2 flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-accent hover:text-foreground"
      >
        {show ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
      </button>
    </div>
  </div>
);

export default MyProfile;
