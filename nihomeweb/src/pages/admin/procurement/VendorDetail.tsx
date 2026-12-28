import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useState } from "react";
import {
  ArrowLeft,
  Building2,
  Clock,
  ExternalLink,
  FileText,
  FolderOpen,
  Pencil,
  Phone,
  Trash2,
  ShieldCheck,
  ShieldOff,
} from "lucide-react";
import { Link, useNavigate, useParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { PersonChip } from "@/components/admin/PersonChip";
import { StatusPill } from "@/components/admin/StatusPill";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { contractStatusTone } from "@/lib/contractStatus";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { useAppSelector } from "@/store";
import { extractApiError } from "@/lib/apiError";
import { isManagedDocumentPath, resolveSafeLinkUrl } from "@/lib/url";
import {
  adminApi,
  type DeletionImpactResponse,
  type UpdateVendorRequest,
  type VendorResponse,
} from "@/services/adminApi";
import VendorForm from "./VendorForm";
import { ReasonDialog } from "@/components/admin/ReasonDialog";
import { formatDateTime } from "@/lib/displaySettings";

export default function VendorDetail() {
  const uiError = useUiError();
  const { id } = useParams();
  const navigate = useNavigate();
  const { t } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const canManage = has(ADMIN_PERMS.vendorsManage);
  const canApprove = has(ADMIN_PERMS.vendorsApprove);
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [deciding, setDeciding] = useState(false);
  const [vendor, setVendor] = useState<VendorResponse | null>(null);
  // The creator of a supplier never approves it; the server refuses too.
  const isOwn = vendor?.createdByUserId === userId;
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [loadingImpact, setLoadingImpact] = useState(false);
  const [deleting, setDeleting] = useState(false);

  const load = useCallback(async () => {
    const vendorId = Number(id);
    if (!Number.isInteger(vendorId)) {
      setError(t("proc.vendors.notFound"));
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.getVendor(vendorId);
      setVendor(data);
    } catch (loadError) {
      setError(uiError(loadError) || t("common.error"));
    } finally {
      setLoading(false);
    }
  }, [id, t, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const update = async (request: UpdateVendorRequest) => {
    if (!vendor) return;
    const { data } = await adminApi.updateVendor(vendor.id, request);
    setVendor(data);
    setEditing(false);
    toast({ title: t("proc.vendors.updated") });
  };

  const decide = async (note: string) => {
    if (!vendor) return;
    const approve = !vendor.isApproved;
    try {
      const { data } = await adminApi.setVendorApproval(vendor.id, approve, {
        note,
        rowVersion: vendor.rowVersion,
      });
      setVendor(data);
      setDeciding(false);
      toast({ title: t(approve ? "proc.vendors.approved" : "proc.vendors.revoked") });
    } catch (decisionError) {
      toast({ title: uiError(decisionError) || t("common.error"), variant: "destructive" });
      return false;
    }
  };

  const openDelete = async () => {
    if (!vendor) return;
    setConfirmDelete(true);
    setDeleteImpact(null);
    setDeleteError(null);
    setLoadingImpact(true);
    try {
      setDeleteImpact((await adminApi.getVendorDeletionImpact(vendor.id)).data);
    } catch (impactError) {
      setDeleteError(uiError(impactError) || t("common.error"));
    } finally {
      setLoadingImpact(false);
    }
  };

  const deleteVendor = async (confirmation: string) => {
    if (!vendor) return;
    setDeleting(true);
    setDeleteError(null);
    try {
      return (
        await adminApi.deleteVendor(vendor.id, {
          planToken: deleteImpact!.planToken,
          confirmation,
          rowVersion: vendor.rowVersion,
        })
      ).data;
    } catch (deleteFailure) {
      setDeleteError(uiError(deleteFailure) || t("common.error"));
      throw deleteFailure;
    } finally {
      setDeleting(false);
    }
  };

  const deleteCompleted = () => {
    toast({ title: t("proc.vendors.deleted") });
    navigate("/admin/vendors");
  };

  const value = (label: string, content?: string | null, mono = false) => (
    <div>
      <dt className="text-xs font-medium text-muted-foreground">{label}</dt>
      <dd
        className={`mt-1 break-words text-[13px] font-medium text-foreground ${mono ? "font-mono" : ""}`}
      >
        {content || t("common.noData")}
      </dd>
    </div>
  );
  const capabilityUrl = vendor?.capabilityFileUrl
    ? resolveSafeLinkUrl(vendor.capabilityFileUrl)
    : undefined;
  const folderUrl = vendor?.driveFolder ? resolveSafeLinkUrl(vendor.driveFolder) : undefined;

  return (
    <AdminLayout>
      <div className="space-y-5">
        {loading ? (
          <PageLoading />
        ) : error || !vendor ? (
          <PageError message={error || t("proc.vendors.notFound")} onRetry={() => void load()} />
        ) : (
          <>
            <section className="overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-warning/50 bg-card p-5 erp-surface">
              <Button
                variant="ghost"
                size="sm"
                className="-ml-2 mb-2 gap-1.5 text-muted-foreground hover:text-foreground"
                onClick={() => navigate("/admin/vendors")}
              >
                <ArrowLeft className="h-4 w-4" />
                {t("proc.vendors.backToList")}
              </Button>
              <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2.5">
                    <h1 className="text-xl font-semibold tracking-tight sm:text-2xl text-foreground [overflow-wrap:anywhere]">
                      {vendor.companyName}
                    </h1>
                    <StatusPill tone={vendor.isActive ? "success" : "neutral"}>
                      {t(
                        vendor.isActive
                          ? "proc.vendors.status.active"
                          : "proc.vendors.status.inactive",
                      )}
                    </StatusPill>
                    <StatusPill tone={vendor.isApproved ? "success" : "warning"}>
                      {t(
                        vendor.isApproved ? "proc.vendors.isApproved" : "proc.vendors.notApproved",
                      )}
                    </StatusPill>
                  </div>
                  <div className="mt-1.5 flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                    <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono font-semibold text-warning-strong">
                      {vendor.vendorCode}
                    </span>
                    <span aria-hidden>·</span>
                    <span className="font-medium text-foreground/80">
                      {t(`proc.vendors.type.${vendor.vendorType}`)}
                    </span>
                  </div>
                </div>
                <div className="flex shrink-0 flex-wrap gap-2">
                  {canApprove && (vendor.isApproved || (vendor.isActive && !isOwn)) && (
                    <Button
                      variant={vendor.isApproved ? "outline" : "default"}
                      onClick={() => setDeciding(true)}
                      className="gap-2"
                    >
                      {vendor.isApproved ? (
                        <ShieldOff className="h-4 w-4" />
                      ) : (
                        <ShieldCheck className="h-4 w-4" />
                      )}
                      {t(vendor.isApproved ? "proc.vendors.revoke" : "proc.vendors.approve")}
                    </Button>
                  )}
                  {canManage && (
                    <>
                      <Button
                        variant={
                          canApprove && vendor.isActive && !vendor.isApproved && !isOwn
                            ? "outline"
                            : "default"
                        }
                        onClick={() => setEditing(true)}
                        className="gap-2"
                      >
                        <Pencil className="h-4 w-4" />
                        {t("common.edit")}
                      </Button>
                      <Button
                        variant="destructiveOutline"
                        onClick={() => void openDelete()}
                        className="gap-2"
                      >
                        <Trash2 className="h-4 w-4" />
                        {t("common.delete")}
                      </Button>
                    </>
                  )}
                </div>
              </div>
            </section>

            {!vendor.isActive && (
              <div className="rounded-xl border border-warning/40 bg-warning-soft px-4 py-3 text-sm text-warning-strong">
                {t("proc.vendors.inactiveWarning")}
              </div>
            )}

            {vendor.isActive && !vendor.isApproved && (
              <div className="rounded-xl border border-warning/40 bg-warning-soft px-4 py-3 text-sm text-warning-strong">
                {t(
                  !canApprove
                    ? "proc.vendors.unapprovedAsk"
                    : isOwn
                      ? "proc.vendors.unapprovedOwn"
                      : "proc.vendors.unapprovedWarning",
                )}
              </div>
            )}

            <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
              <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
                <div className="flex items-center gap-2.5 border-b border-border/80 bg-workspace/85 px-5 py-3">
                  <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-warning-soft text-warning-strong ring-1 ring-inset ring-warning/30">
                    <Building2 className="h-3.5 w-3.5" aria-hidden />
                  </span>
                  <h2 className="text-sm font-semibold">{t("proc.vendors.section.company")}</h2>
                </div>
                <dl className="grid gap-4 p-5 sm:grid-cols-2">
                  {value(t("proc.vendors.field.taxCode"), vendor.taxCode, true)}
                  {value(t("proc.vendors.field.tradeCategory"), vendor.tradeCategory)}
                  {value(t("proc.vendors.field.licenseNo"), vendor.licenseNo, true)}
                  {value(t("proc.vendors.field.address"), vendor.address)}
                </dl>
              </section>

              <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
                <div className="flex items-center gap-2.5 border-b border-border/80 bg-workspace/85 px-5 py-3">
                  <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-info-soft text-info-strong ring-1 ring-inset ring-info/30">
                    <Phone className="h-3.5 w-3.5" aria-hidden />
                  </span>
                  <h2 className="text-sm font-semibold">{t("proc.vendors.section.contact")}</h2>
                </div>
                <dl className="grid gap-4 p-5 sm:grid-cols-2">
                  <div className="sm:col-span-2">
                    <dt className="text-xs font-medium text-muted-foreground">
                      {t("proc.vendors.field.contactPerson")}
                    </dt>
                    <dd className="mt-1.5 text-[13px] font-medium text-foreground">
                      <PersonChip
                        name={vendor.contactPerson}
                        fallback={t("common.noData")}
                        size="xs"
                      />
                    </dd>
                  </div>
                  {value(t("proc.vendors.field.phone"), vendor.phone, true)}
                  {value(t("proc.vendors.field.email"), vendor.email)}
                </dl>
              </section>
            </div>

            <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
              <div className="flex items-center gap-2.5 border-b border-border/80 bg-workspace/85 px-5 py-3">
                <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-indigo/10 text-indigo ring-1 ring-inset ring-indigo/30">
                  <FolderOpen className="h-3.5 w-3.5" aria-hidden />
                </span>
                <h2 className="text-sm font-semibold">{t("proc.vendors.section.documents")}</h2>
              </div>
              <div className="p-5">
                {capabilityUrl || folderUrl ? (
                  <div className="flex flex-wrap gap-2">
                    {capabilityUrl && (
                      <AdminFilePreview
                        url={vendor.capabilityFileUrl}
                        showLabel
                        label={t("proc.vendors.openCapability")}
                        fetchFile={
                          isManagedDocumentPath(
                            vendor.capabilityFileUrl ?? "",
                            "/files/business-documents/vendors",
                          )
                            ? async () => (await adminApi.getVendorDocumentContent(vendor.id)).data
                            : undefined
                        }
                      />
                    )}
                    {folderUrl && (
                      <Button asChild variant="outline">
                        <Link to={folderUrl} target="_blank" rel="noopener noreferrer">
                          <ExternalLink className="mr-2 h-4 w-4" />
                          {t("proc.vendors.openFolder")}
                        </Link>
                      </Button>
                    )}
                  </div>
                ) : (
                  <PageEmpty message={t("proc.vendors.noDocuments")} />
                )}
              </div>
            </section>

            <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
              <div className="flex items-center gap-2.5 border-b border-border/80 bg-workspace/85 px-5 py-3">
                <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-success-soft text-success-strong ring-1 ring-inset ring-success/30">
                  <FileText className="h-3.5 w-3.5" aria-hidden />
                </span>
                <h2 className="text-sm font-semibold">{t("proc.vendors.section.related")}</h2>
              </div>
              <div className="min-w-0">
                <table className="w-full table-fixed text-sm [overflow-wrap:anywhere] [&_td]:px-2 [&_th]:px-2 sm:[&_td]:px-4 sm:[&_th]:px-4">
                  <thead className="border-b bg-workspace/60 text-left text-xs text-muted-foreground">
                    <tr>
                      <th className="px-4 py-2.5 font-medium">
                        {t("proc.vendors.related.contract")}
                      </th>
                      <th className="px-4 py-2.5 font-medium">
                        {t("proc.vendors.related.project")}
                      </th>
                      <th className="px-4 py-2.5 font-medium">{t("proc.vendors.field.status")}</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/80">
                    {vendor.contracts.map((contract) => (
                      <tr key={contract.id} className="transition-colors hover:bg-info-soft">
                        <td className="px-4 py-2.5">
                          <Link
                            className="font-mono text-xs font-semibold text-info-strong hover:underline"
                            to={`/admin/contracts/${contract.id}`}
                          >
                            {contract.contractNumber}
                          </Link>
                        </td>
                        <td className="px-4 py-2.5 text-[13px]">
                          {contract.operationalProjectId ? (
                            <Link
                              className="text-foreground hover:text-info-strong hover:underline"
                              to={`/admin/operational-projects/${contract.operationalProjectId}`}
                            >
                              <span className="font-mono text-xs text-muted-foreground">
                                {contract.operationalProjectCode}
                              </span>{" "}
                              · {contract.operationalProjectName}
                            </Link>
                          ) : (
                            t("common.noData")
                          )}
                        </td>
                        <td className="px-4 py-2.5">
                          <StatusPill tone={contractStatusTone[contract.status]}>
                            {t(`contracts.status.${contract.status}`)}
                          </StatusPill>
                        </td>
                      </tr>
                    ))}
                    {vendor.contracts.length === 0 && (
                      <tr>
                        <td colSpan={3} className="p-4">
                          <PageEmpty message={t("proc.vendors.related.empty")} />
                        </td>
                      </tr>
                    )}
                  </tbody>
                </table>
              </div>
              {vendor.ratings.length > 0 && (
                <div className="space-y-2 border-t px-5 py-3">
                  {vendor.ratings.map((rating) => (
                    <div
                      key={rating.id}
                      className="flex flex-wrap items-center justify-between gap-2 border-b py-2 text-sm last:border-b-0"
                    >
                      <span className="font-mono text-xs">
                        {rating.contractNumber} · {rating.operationalProjectCode}
                      </span>
                      <span className="font-medium">
                        {t(`procurement.status.${rating.status}`)} ·{" "}
                        <span className="font-mono text-warning-strong">
                          {rating.overallScore.toFixed(1)}
                        </span>
                      </span>
                    </div>
                  ))}
                </div>
              )}
            </section>

            <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
              <div className="flex items-center gap-2.5 border-b border-border/80 bg-workspace/85 px-5 py-3">
                <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-muted text-muted-foreground ring-1 ring-inset ring-border">
                  <Clock className="h-3.5 w-3.5" aria-hidden />
                </span>
                <h2 className="text-sm font-semibold">{t("proc.vendors.section.history")}</h2>
              </div>
              <dl className="grid gap-4 border-b border-border/80 bg-workspace/40 p-5 sm:grid-cols-2 lg:grid-cols-4">
                {value(t("proc.vendors.field.createdBy"), vendor.createdByName)}
                {value(t("proc.vendors.field.createdAt"), formatDateTime(vendor.createdAt), true)}
                {value(t("proc.vendors.field.updatedBy"), vendor.updatedByName)}
                {value(t("proc.vendors.field.updatedAt"), formatDateTime(vendor.updatedAt), true)}
              </dl>
              <div className="divide-y divide-border/80">
                {vendor.history.map((item) => (
                  <div key={item.id} className="px-5 py-3 text-sm">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <PersonChip
                        name={item.actorName}
                        fallback={t("common.noData")}
                        size="xs"
                        className="font-medium"
                      />
                      <time className="font-mono text-xs text-muted-foreground">
                        {formatDateTime(item.createdAt)}
                      </time>
                    </div>
                    <p className="mt-1 text-xs text-muted-foreground">
                      {t(`proc.vendors.history.action.${item.action}`)}
                    </p>
                  </div>
                ))}
                {vendor.history.length === 0 && (
                  <p className="px-5 py-4 text-sm text-muted-foreground">
                    {t("proc.vendors.history.empty")}
                  </p>
                )}
              </div>
            </section>

            <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
              <div className="flex items-center gap-2.5 border-b border-border/80 bg-workspace/85 px-5 py-3">
                <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-muted text-muted-foreground ring-1 ring-inset ring-border">
                  <ShieldCheck className="h-3.5 w-3.5" aria-hidden />
                </span>
                <h2 className="text-sm font-semibold">{t("proc.vendors.section.approval")}</h2>
              </div>
              <div className="divide-y divide-border/80">
                {(vendor.approvalEvents ?? []).map((item, index) => (
                  <div key={index} className="px-5 py-3 text-sm">
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <span className="font-medium">
                        {t(
                          item.approved
                            ? "proc.vendors.approval.approved"
                            : "proc.vendors.approval.revoked",
                        )}
                        {item.actorName && ` · ${item.actorName}`}
                      </span>
                      <time className="font-mono text-xs text-muted-foreground">
                        {formatDateTime(item.at)}
                      </time>
                    </div>
                    <p className="mt-1 whitespace-pre-line break-words text-xs text-muted-foreground">
                      {item.note}
                    </p>
                  </div>
                ))}
                {(vendor.approvalEvents ?? []).length === 0 && (
                  <p className="px-5 py-4 text-sm text-muted-foreground">
                    {t("proc.vendors.approval.empty")}
                  </p>
                )}
              </div>
            </section>
          </>
        )}
      </div>
      <Dialog open={editing} onOpenChange={setEditing}>
        <DialogContent className="max-h-[90vh] max-w-3xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("proc.vendors.editTitle")}</DialogTitle>
            <DialogDescription>{t("proc.vendors.formDescription")}</DialogDescription>
          </DialogHeader>
          {vendor && (
            <VendorForm
              vendor={vendor}
              onSubmit={(request) => update(request as UpdateVendorRequest)}
              onCancel={() => setEditing(false)}
            />
          )}
        </DialogContent>
      </Dialog>
      {vendor && (
        <ReasonDialog
          open={deciding}
          title={t(vendor.isApproved ? "proc.vendors.revoke" : "proc.vendors.approve")}
          confirmLabel={t(vendor.isApproved ? "proc.vendors.revoke" : "proc.vendors.approve")}
          label={t("proc.vendors.approval.note")}
          placeholder={t(
            vendor.isApproved
              ? "proc.vendors.approval.revokeExample"
              : "proc.vendors.approval.approveExample",
          )}
          minLength={3}
          maxLength={1000}
          onCancel={() => setDeciding(false)}
          onConfirm={decide}
        />
      )}
      <DeletionImpactDialog
        open={confirmDelete}
        impact={deleteImpact}
        loading={loadingImpact}
        deleting={deleting}
        error={deleteError}
        onOpenChange={(open) => {
          if (!deleting) setConfirmDelete(open);
        }}
        onConfirm={deleteVendor}
        onCompleted={deleteCompleted}
      />
    </AdminLayout>
  );
}
