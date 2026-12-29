import { ControlBack, ControlCode, ControlProject } from "./components/ControlRecord";
import { contractStatusClass } from "@/lib/contractStatus";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useState } from "react";
import { CheckCircle2, ExternalLink, History, TriangleAlert } from "lucide-react";
import { Link, useParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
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
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { HiddenProjectRecords } from "@/components/admin/HiddenProjectRecords";
import { useI18n } from "@/lib/i18n";
import { adminApi, type MaterialAlertResponse } from "@/services/adminApi";
import { useAppSelector } from "@/store";
import { formatDateTime, numberFormatter, DATE_TIME_2DIGIT } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";
import {
  alertSeverityClass as severityClass,
  alertStatusTone,
} from "./components/procurementValues";
import { StatusPill } from "@/components/admin/StatusPill";

const MaterialAlertDetailPage = () => {
  const uiError = useUiError();
  const { projectId: projectIdParam, alertId: alertIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const alertId = Number(alertIdParam);
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const currentUser = useAppSelector((state) => state.auth.user);
  const canManage = has(ADMIN_PERMS.procurementMaterialAlertsManage);
  const [alert, setAlert] = useState<MaterialAlertResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [note, setNote] = useState("");
  const [formError, setFormError] = useState<string | null>(null);

  const load = useCallback(async () => {
    if (
      !Number.isInteger(projectId) ||
      projectId < 1 ||
      !Number.isInteger(alertId) ||
      alertId < 1
    ) {
      setError(t("procurement.alerts.detail.invalidRoute"));
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      setAlert((await adminApi.getMaterialAlert(projectId, alertId)).data);
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setLoading(false);
    }
  }, [alertId, projectId, t, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 3 }), [lang]);
  const dateTime = (value?: string | null) =>
    value ? formatDateTime(value, lang, DATE_TIME_2DIGIT) : t("procurement.alerts.notAvailable");

  const acknowledge = async () => {
    if (!alert) return;
    const normalized = note.trim();
    if (normalized.length < 3 || normalized.length > 2000) {
      setFormError(t("procurement.alerts.acknowledge.validation"));
      return;
    }
    setBusy(true);
    setFormError(null);
    try {
      const response = await adminApi.acknowledgeMaterialAlert(
        projectId,
        alert.id,
        normalized,
        alert.rowVersion,
      );
      setAlert(response.data);
      setDialogOpen(false);
      setNote("");
      toast({ title: t("procurement.alerts.acknowledge.success") });
    } catch (reason) {
      const message = uiError(reason);
      setFormError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  if (loading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error || !alert)
    return (
      <AdminLayout>
        <div>
          <PageError
            message={error ?? t("procurement.alerts.detail.notFound")}
            onRetry={() => void load()}
          />
        </div>
      </AdminLayout>
    );

  const canAcknowledge =
    canManage &&
    alert.status === "Open" &&
    (currentUser?.userId === alert.assignedToUserId ||
      currentUser?.userId === alert.projectManagerUserId);
  const sourceHref =
    alert.sourceEntityType === "WarehouseIssue"
      ? `/admin/procurement-control/projects/${projectId}/warehouse/issue/${alert.sourceEntityId}`
      : alert.sourceEntityType === "MaterialRequest"
        ? `/admin/procurement-control/projects/${projectId}/material-requests/${alert.sourceEntityId}`
        : null;
  const metrics =
    alert.type === "OverBoq"
      ? ([
          ["procurement.alerts.boqAllowance", alert.boqAllowance],
          ["procurement.alerts.received", alert.receivedQuantity],
          ["procurement.alerts.issued", alert.issuedQuantity],
          ["procurement.alerts.onHand", alert.onHandQuantity],
        ] as const)
      : ([
          ["procurement.alerts.required", alert.requiredQuantity],
          ["procurement.alerts.received", alert.receivedQuantity],
          ["procurement.alerts.issued", alert.issuedQuantity],
          ["procurement.alerts.onHand", alert.onHandQuantity],
        ] as const);

  return (
    <AdminLayout>
      <div className="min-w-0 space-y-5">
        <ControlBack
          to={`/admin/procurement-control?projectId=${projectId}&tab=alerts`}
          label={t("procurement.alerts.detail.context")}
          customer={alert.customerName}
        />
        <header className="erp-surface flex flex-col gap-4 rounded-xl border bg-card p-4 sm:p-5 lg:flex-row lg:items-center lg:justify-between">
          <div className="min-w-0 space-y-2">
            <div className="flex flex-wrap items-center gap-2">
              <TriangleAlert
                className={
                  alert.severity === "Critical"
                    ? "h-5 w-5 text-danger-strong"
                    : "h-5 w-5 text-warning-strong"
                }
                aria-hidden="true"
              />
              <h1 className="min-w-0 break-words text-xl font-semibold tracking-tight sm:text-2xl">
                <ControlCode code={alert.code} /> {alert.itemCode}
              </h1>
              <Badge variant="outline" className={severityClass[alert.severity]}>
                {t(`procurement.alerts.severity.${alert.severity}`)}
              </Badge>
              <StatusPill tone={alertStatusTone[alert.status]}>
                {t(`procurement.alerts.status.${alert.status}`)}
              </StatusPill>
            </div>
            <ControlProject
              code={alert.operationalProjectCode}
              name={alert.operationalProjectName}
            />
            <p className="max-w-3xl break-words text-sm text-muted-foreground">
              {alert.description}
            </p>
          </div>
          {canAcknowledge && (
            <Button
              onClick={() => {
                setFormError(null);
                setDialogOpen(true);
              }}
            >
              <CheckCircle2 className="mr-2 h-4 w-4" />
              {t("procurement.alerts.acknowledge.action")}
            </Button>
          )}
        </header>

        <section
          aria-labelledby="alert-risk-heading"
          className="erp-surface rounded-xl border bg-card p-4 sm:p-5"
        >
          <div className="flex flex-col gap-4 lg:flex-row lg:items-end lg:justify-between">
            <div>
              <p className="text-sm font-medium text-muted-foreground">
                {t(`procurement.alerts.type.${alert.type}`)}
              </p>
              <h2
                id="alert-risk-heading"
                className="mt-1 text-2xl font-semibold tracking-tight tabular-nums"
              >
                {t("procurement.alerts.detail.variance", {
                  value: number.format(alert.varianceQuantity),
                  unit: alert.unit,
                })}
              </h2>
              <p className="mt-1 text-sm text-muted-foreground">
                {t(`procurement.alerts.detail.explanation.${alert.type}`)}
              </p>
            </div>
            {sourceHref && (
              <Button asChild variant="outline">
                <Link to={sourceHref}>
                  {t("procurement.alerts.openSource")}
                  <ExternalLink className="ml-2 h-4 w-4" />
                </Link>
              </Button>
            )}
          </div>
          <dl className="mt-5 grid grid-cols-2 gap-x-5 gap-y-4 border-t pt-4 sm:grid-cols-4">
            {metrics.map(([label, value]) => (
              <Metric
                key={label}
                label={t(label)}
                value={`${number.format(value)} ${alert.unit}`}
              />
            ))}
          </dl>
        </section>

        <div className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_minmax(320px,0.7fr)]">
          <section
            aria-labelledby="alert-accountability-heading"
            className="erp-surface min-w-0 space-y-4 rounded-xl border bg-card p-4 sm:p-5"
          >
            <div>
              <h2
                id="alert-accountability-heading"
                className="text-lg font-semibold flex items-center gap-2"
              >
                {t("procurement.alerts.accountability")}
                <InfoTip>{t("procurement.alerts.accountabilityHint")}</InfoTip>
              </h2>
            </div>
            <dl className="grid grid-cols-1 gap-4 border-y py-4 sm:grid-cols-2">
              <Datum
                label={t("procurement.alerts.assignee")}
                value={alert.assignedToUserName ?? t("procurement.alerts.unknownAssignee")}
              />
              <Datum
                label={t("procurement.alerts.detectedAt")}
                value={dateTime(alert.detectedAt)}
              />
              <Datum
                label={t("procurement.alerts.lastEvaluated")}
                value={dateTime(alert.lastEvaluatedAt)}
              />
              <Datum
                label={t("procurement.alerts.resolvedAt")}
                value={dateTime(alert.resolvedAt)}
              />
              {alert.acknowledgedAt && (
                <Datum
                  label={t("procurement.alerts.acknowledgedBy")}
                  value={`${alert.acknowledgedByName ?? t("procurement.alerts.unknownAssignee")} · ${dateTime(alert.acknowledgedAt)}`}
                />
              )}
              {alert.acknowledgementNote && (
                <div className="sm:col-span-2">
                  <Datum
                    label={t("procurement.alerts.acknowledge.note")}
                    value={alert.acknowledgementNote}
                  />
                </div>
              )}
            </dl>

            {has(ADMIN_PERMS.contracts) ? (
              <>
                <div>
                  <h2 className="text-base font-semibold flex items-center gap-2">
                    {t("procurement.alerts.contracts")}
                    <InfoTip>{t("procurement.alerts.contractsHint")}</InfoTip>
                  </h2>
                </div>
                {alert.contracts.length === 0 ? (
                  <p className="text-sm text-muted-foreground">
                    {t("procurement.alerts.noContracts")}
                  </p>
                ) : (
                  <div className="divide-y border-y">
                    {alert.contracts.map((contract) => (
                      <div
                        key={contract.id}
                        className="flex flex-col gap-1 py-3 sm:flex-row sm:items-center sm:justify-between"
                      >
                        <div>
                          <p className="font-medium">{contract.contractNumber}</p>
                          <p className="text-sm text-muted-foreground">
                            {contract.vendorName ?? t("procurement.alerts.customerContract")}
                          </p>
                        </div>
                        <div className="flex flex-wrap gap-2">
                          <Badge variant="outline">
                            {t(`contracts.direction.${contract.direction}`)}
                          </Badge>
                          <Badge variant="outline" className={contractStatusClass[contract.status]}>
                            {t(`contracts.status.${contract.status}`)}
                          </Badge>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </>
            ) : (
              <HiddenProjectRecords kind="contracts" />
            )}
          </section>

          <section
            aria-labelledby="alert-history-heading"
            className="erp-surface min-w-0 space-y-4 rounded-xl border bg-card p-4 sm:p-5"
          >
            <div>
              <h2
                id="alert-history-heading"
                className="flex items-center gap-2 text-lg font-semibold"
              >
                <History className="h-5 w-5 text-info-strong" />
                {t("procurement.alerts.history")}
                <InfoTip>{t("procurement.alerts.historyHint")}</InfoTip>
              </h2>
            </div>
            <ol className="pl-1">
              {alert.events.length === 0 ? (
                <li className="py-4 text-sm text-muted-foreground">
                  {t("procurement.alerts.noHistory")}
                </li>
              ) : (
                alert.events.map((event) => (
                  <li
                    key={event.id}
                    className="relative border-l pl-4 pb-4 last:border-transparent last:pb-0"
                  >
                    <span
                      aria-hidden
                      className="absolute -left-1 top-1.5 h-2 w-2 rounded-full bg-info ring-4 ring-card"
                    />
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <p className="font-medium">{t(`procurement.alerts.event.${event.type}`)}</p>
                      <time className="text-xs text-muted-foreground">
                        {dateTime(event.changedAt)}
                      </time>
                    </div>
                    <p className="mt-1 text-sm text-muted-foreground">
                      {event.changedByName ?? "—"}
                    </p>
                    {event.reason && (
                      <p className="mt-2 whitespace-pre-wrap text-sm">{event.reason}</p>
                    )}
                  </li>
                ))
              )}
            </ol>
          </section>
        </div>
      </div>

      <Dialog
        open={dialogOpen}
        onOpenChange={(open) => {
          if (!busy) setDialogOpen(open);
        }}
      >
        <DialogContent className="max-h-[90vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("procurement.alerts.acknowledge.title")}</DialogTitle>
            <DialogDescription>{t("procurement.alerts.acknowledge.description")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="alert-acknowledgement-note">
              {t("procurement.alerts.acknowledge.note")}
            </Label>
            <Textarea
              id="alert-acknowledgement-note"
              value={note}
              onChange={(event) => setNote(event.target.value)}
              maxLength={2000}
              rows={5}
              aria-invalid={!!formError}
              aria-describedby={formError ? "alert-note-hint alert-note-error" : "alert-note-hint"}
            />
            <div
              id="alert-note-hint"
              className="flex justify-between gap-3 text-xs text-muted-foreground"
            >
              <span>{t("procurement.alerts.acknowledge.noteHint")}</span>
              <span>{groupNumber(note.length)}/2000</span>
            </div>
            {formError && (
              <p id="alert-note-error" className="text-sm text-destructive" role="alert">
                {formError}
              </p>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialogOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void acknowledge()} disabled={busy}>
              {t("procurement.alerts.acknowledge.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

const Metric = ({ label, value }: { label: string; value: string }) => (
  <div>
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className="mt-1 text-lg font-semibold tabular-nums">{value}</dd>
  </div>
);
const Datum = ({ label, value }: { label: string; value: string }) => (
  <div className="min-w-0">
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className="mt-1 break-words font-medium">{value}</dd>
  </div>
);

export default MaterialAlertDetailPage;
