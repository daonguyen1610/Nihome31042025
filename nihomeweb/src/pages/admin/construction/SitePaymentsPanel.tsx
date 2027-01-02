import { useEffect, useState } from "react";
import { Plus } from "lucide-react";
import { RecordName, RegisterPanel, RegisterTable } from "@/components/admin/RegisterTable";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatMoney } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { sitePaymentApi } from "@/services/admin/financeApi";
import type {
  PaymentReferencesResponse,
  PaymentRequestResponse,
} from "@/services/admin/types/finance";
import { useAppSelector } from "@/store";
import { PaymentAttachmentLink } from "../finance/PaymentAttachmentLink";
import { PaymentForm } from "../finance/PaymentForm";
import { editPaymentDraft, emptyPayment, paymentDraftPayload } from "../finance/paymentDraft";

export function SitePaymentsPanel({ projectId }: { projectId: number }) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canRequest = has(ADMIN_PERMS.financePaymentsRequest);
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [rows, setRows] = useState<PaymentRequestResponse[] | null>(null);
  const [listError, setListError] = useState("");
  const [listRetry, setListRetry] = useState(0);
  const [references, setReferences] = useState<PaymentReferencesResponse | null>(null);
  const [referenceError, setReferenceError] = useState("");
  const [referenceRetry, setReferenceRetry] = useState(0);
  const [selected, setSelected] = useState<PaymentRequestResponse | null>(null);
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState(emptyPayment);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [file, setFile] = useState<{ value: File; retryKey: string } | null>(null);
  const [fileInputVersion, setFileInputVersion] = useState(0);

  useEffect(() => {
    let active = true;
    void sitePaymentApi
      .list(projectId)
      .then(({ data }) => {
        if (active) setRows(data);
      })
      .catch((cause: unknown) => {
        if (active) setListError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [projectId, listRetry, uiError]);

  useEffect(() => {
    if (!editing || !canRequest) return;
    let active = true;
    void sitePaymentApi
      .references(projectId)
      .then(({ data }) => {
        if (active) setReferences(data);
      })
      .catch((cause: unknown) => {
        if (active) setReferenceError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [canRequest, editing, projectId, referenceRetry, uiError]);

  const canEdit =
    canRequest &&
    userId != null &&
    selected !== null &&
    selected.createdByUserId === userId &&
    selected.status === "Draft";
  const contract = references?.contracts.find((item) => item.id === form.contractId);
  const qsReady =
    !contract?.requiresQs ||
    Boolean(
      references?.qsBatches.some(
        (item) => item.id === form.constructionQsBatchId && item.contractId === form.contractId,
      ),
    );
  const canSubmit =
    selected !== null &&
    selected.attachments.some((item) => item.projectDocumentId) &&
    (!selected.requiresQs || Boolean(selected.constructionQsBatchId));
  const statusLabel = (status: string) => t(`finance.status.${status}`);

  const openRecord = (record: PaymentRequestResponse) => {
    setSelected(record);
    setError("");
    setFile(null);
    setFileInputVersion((version) => version + 1);
  };

  const openEditor = (record: PaymentRequestResponse | null) => {
    setSelected(record);
    setForm(record ? { ...editPaymentDraft(record), attachments: [] } : emptyPayment());
    setError("");
    setReferences(null);
    setReferenceError("");
    setEditing(true);
  };

  async function mutate(operation: () => Promise<{ data: PaymentRequestResponse }>) {
    setError("");
    setBusy(true);
    try {
      const { data } = await operation();
      setRows((current) =>
        current?.some((item) => item.id === data.id)
          ? current.map((item) => (item.id === data.id ? data : item))
          : [data, ...(current ?? [])],
      );
      openRecord(data);
      setEditing(false);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  function saveDraft() {
    const payload = paymentDraftPayload(form);
    if (!payload || !qsReady || form.assignedAccountantUserId === userId) {
      setError(t("finance.validation.payment"));
      return;
    }

    void mutate(() =>
      selected
        ? sitePaymentApi.update(projectId, selected.id, {
            ...payload,
            rowVersion: selected.rowVersion,
          })
        : sitePaymentApi.create(projectId, payload),
    );
  }

  function closeDialog() {
    if (busy) return;
    setSelected(null);
    setEditing(false);
    setError("");
    setFile(null);
  }

  if (listError) {
    return (
      <PageError
        message={listError}
        onRetry={() => {
          setListError("");
          setListRetry((value) => value + 1);
        }}
      />
    );
  }
  if (!rows) return <PageLoading />;

  return (
    <>
      <RegisterPanel
        actions={
          canRequest && (
            <Button onClick={() => openEditor(null)}>
              <Plus className="mr-2 h-4 w-4" />
              {t("finance.payments.create")}
            </Button>
          )
        }
      >
        <RegisterTable
          label={t("finance.site.title")}
          rows={rows}
          selectedId={selected?.id}
          onOpen={openRecord}
          emptyMessage={t("finance.payments.empty")}
          columns={[
            {
              header: t("finance.site.title"),
              cell: (row) => <RecordName title={row.code} meta={[row.vendorName]} />,
            },
            { header: t("finance.field.contract"), cell: (row) => row.contractNumber },
            {
              header: t("finance.field.downstreamQs"),
              cell: (row) => row.constructionQsCode ?? t("finance.qs.noBatch"),
            },
            {
              header: t("finance.field.amount"),
              cell: (row) => formatMoney(row.invoiceAmount, row.currency),
            },
            {
              header: t("finance.field.accountant"),
              cell: (row) => row.assignedAccountantName ?? String(row.assignedAccountantUserId),
            },
            {
              header: t("finance.field.status"),
              cell: (row) => (
                <>
                  <Badge variant="secondary">{statusLabel(row.status)}</Badge>
                  {row.status === "Rejected" && row.decisionReason && (
                    <p className="mt-1 text-sm text-muted-foreground">{row.decisionReason}</p>
                  )}
                </>
              ),
            },
          ]}
        />
      </RegisterPanel>
      <Dialog open={editing || selected !== null} onOpenChange={(open) => !open && closeDialog()}>
        <DialogContent className="max-w-3xl">
          <DialogHeader>
            <DialogTitle>
              {editing
                ? t(selected ? "finance.dialog.payment.editTitle" : "finance.dialog.payment.title")
                : selected?.code}
            </DialogTitle>
            <DialogDescription>
              {editing ? t("finance.dialog.payment.payableDescription") : selected?.contractNumber}
            </DialogDescription>
          </DialogHeader>
          {error && <InlineWarning message={error} />}
          {editing ? (
            referenceError ? (
              <PageError
                message={referenceError}
                onRetry={() => {
                  setReferenceError("");
                  setReferenceRetry((value) => value + 1);
                }}
              />
            ) : !references ? (
              <PageLoading />
            ) : !references.contracts.length ||
              !references.accountants.some((item) => item.id !== userId) ? (
              <PageEmpty message={t("finance.payments.referencesEmpty")} />
            ) : (
              <PaymentForm
                form={form}
                setForm={setForm}
                contracts={references.contracts}
                vendors={references.vendors}
                accountants={references.accountants.filter((item) => item.id !== userId)}
                qsBatches={references.qsBatches}
                unavailableQsCode={selected?.constructionQsCode}
                sitePendingQs={references.pendingQs ?? []}
                t={t}
              />
            )
          ) : (
            selected && (
              <div className="space-y-4">
                <dl className="grid grid-cols-2 gap-3 text-sm sm:grid-cols-3">
                  {[
                    [t("finance.field.vendor"), selected.vendorName],
                    [t("finance.field.invoiceNumber"), selected.supplierInvoiceNumber],
                    [t("finance.field.invoiceDate"), formatDate(selected.invoiceDate)],
                    [
                      t("finance.field.amount"),
                      formatMoney(selected.invoiceAmount, selected.currency),
                    ],
                    [
                      t("finance.field.downstreamQs"),
                      selected.constructionQsCode ?? t("finance.qs.noBatch"),
                    ],
                    [
                      t("finance.field.accountant"),
                      selected.assignedAccountantName ?? String(selected.assignedAccountantUserId),
                    ],
                    [t("finance.field.status"), statusLabel(selected.status)],
                  ].map(([label, value]) => (
                    <div key={label} className="min-w-0 break-words">
                      <dt className="text-muted-foreground">{label}</dt>
                      <dd>{value}</dd>
                    </div>
                  ))}
                </dl>
                {selected.status === "Rejected" && (
                  <div className="space-y-1">
                    <InlineWarning message={t("finance.site.awaitingRevision")} />
                    {selected.decisionReason && (
                      <p className="text-sm">{selected.decisionReason}</p>
                    )}
                  </div>
                )}
                <div className="space-y-2 border-t pt-3">
                  <h3 className="text-sm font-medium">{t("finance.field.attachments")}</h3>
                  {selected.attachments.length > 0 && (
                    <ul className="space-y-2">
                      {selected.attachments.map((attachment) => (
                        <li key={attachment.id} className="flex min-w-0 items-center gap-2">
                          <PaymentAttachmentLink paymentId={selected.id} attachment={attachment} />
                          {canEdit && attachment.projectDocumentId && (
                            <Button
                              variant="ghost"
                              size="sm"
                              disabled={busy}
                              onClick={() =>
                                void mutate(() =>
                                  sitePaymentApi.remove(
                                    projectId,
                                    selected.id,
                                    attachment.id,
                                    selected.rowVersion,
                                  ),
                                )
                              }
                            >
                              {t("finance.action.removeAttachment")}
                            </Button>
                          )}
                        </li>
                      ))}
                    </ul>
                  )}
                  {canEdit && (
                    <>
                      <p className="text-sm text-muted-foreground">
                        {t("finance.site.attachmentHelp")}
                      </p>
                      <div className="flex items-end gap-2">
                        <div className="min-w-0 flex-1 space-y-2">
                          <Label htmlFor="site-payment-file">
                            {t("finance.field.attachments")}
                          </Label>
                          <Input
                            key={fileInputVersion}
                            id="site-payment-file"
                            type="file"
                            disabled={busy}
                            onChange={(event) => {
                              const value = event.target.files?.[0];
                              setFile(value ? { value, retryKey: randomId() } : null);
                              setError("");
                            }}
                          />
                        </div>
                        <Button
                          variant="outline"
                          disabled={busy || !file}
                          onClick={() => {
                            if (file) {
                              void mutate(() =>
                                sitePaymentApi.upload(
                                  projectId,
                                  selected.id,
                                  file.value,
                                  file.retryKey,
                                  selected.rowVersion,
                                ),
                              );
                            }
                          }}
                        >
                          {t("finance.site.upload")}
                        </Button>
                      </div>
                    </>
                  )}
                </div>
                {!!selected.revisions?.length && (
                  <details className="space-y-2 border-t pt-3 text-sm">
                    <summary className="cursor-pointer font-medium">
                      {t("finance.field.priorRevisions")}
                    </summary>
                    {selected.revisions.map((revision) => (
                      <div key={revision.revisionNumber} className="space-y-1">
                        <p>
                          {t("finance.field.revision")} {revision.revisionNumber} ·{" "}
                          {statusLabel(revision.status)}
                        </p>
                        <p>{revision.revisionReason}</p>
                        {revision.attachments.map((attachment) => (
                          <PaymentAttachmentLink
                            key={attachment.id}
                            paymentId={selected.id}
                            attachment={attachment}
                            revisionNumber={revision.revisionNumber}
                          />
                        ))}
                      </div>
                    ))}
                  </details>
                )}
              </div>
            )
          )}
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={closeDialog}>
              {t("common.close")}
            </Button>
            {editing ? (
              <Button
                disabled={
                  busy ||
                  !canRequest ||
                  !contract ||
                  !qsReady ||
                  !references?.accountants.some(
                    (item) => item.id === form.assignedAccountantUserId && item.id !== userId,
                  )
                }
                onClick={saveDraft}
              >
                {t("finance.action.save")}
              </Button>
            ) : (
              canEdit &&
              selected && (
                <>
                  <Button variant="outline" disabled={busy} onClick={() => openEditor(selected)}>
                    {t("finance.action.edit")}
                  </Button>
                  <Button
                    disabled={busy || !canSubmit}
                    onClick={() =>
                      void mutate(() =>
                        sitePaymentApi.submit(projectId, selected.id, selected.rowVersion),
                      )
                    }
                  >
                    {t("finance.action.submit")}
                  </Button>
                </>
              )
            )}
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
