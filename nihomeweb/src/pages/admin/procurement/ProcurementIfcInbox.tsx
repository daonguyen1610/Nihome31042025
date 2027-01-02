import { StatusPill } from "@/components/admin/StatusPill";
import { ControlCode } from "./components/ControlRecord";
import { extractDownloadError } from "@/lib/apiError";
import { useCallback, useEffect, useState } from "react";
import { adminApi, type ProcurementIfcPacket } from "@/services/adminApi";
import { useI18n } from "@/lib/i18n";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { ListPagination } from "@/components/admin/ListPagination";
import { formatDateTime } from "@/lib/displaySettings";
import { ListTabs } from "@/components/admin/ListLayout";
import { InfoTip } from "@/components/ui/info-tip";

export function ProcurementIfcInbox({
  projectId,
  initialStatus,
}: {
  projectId: number;
  initialStatus?: string;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [rows, setRows] = useState<ProcurementIfcPacket[]>([]);
  const [page, setPage] = useState(1);
  const [status, setStatus] = useState(
    initialStatus === "pending" || initialStatus === "received" ? initialStatus : "all",
  );
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [revision, setRevision] = useState(0);
  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void adminApi
      .listProcurementIfc(projectId, page, status === "all" ? undefined : status)
      .then(({ data }) => {
        if (active) {
          setRows(data.items);
          setTotal(data.total);
          setPage(data.page);
        }
      })
      .catch((cause) => {
        if (active) {
          setRows([]);
          setTotal(0);
          setError(uiError(cause));
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [projectId, page, revision, status, uiError]);
  const refresh = useCallback(() => setRevision((value) => value + 1), []);
  async function acknowledge(row: ProcurementIfcPacket) {
    setBusy(row.recipientId);
    setError(null);
    try {
      const { data } = await adminApi.acknowledgeProcurementIfc(
        projectId,
        row.recipientId,
        row.rowVersion,
      );
      if (status === "pending") refresh();
      else
        setRows((current) =>
          current.map((item) => (item.recipientId === data.recipientId ? data : item)),
        );
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(null);
    }
  }
  return (
    <section className="space-y-4" data-testid="procurement-ifc-inbox">
      <div className="erp-surface flex flex-wrap items-center justify-between gap-3 rounded-xl border bg-card p-4">
        <div>
          <h2 className="text-base font-semibold flex items-center gap-2">
            {t("procurement.ifc.title")}
            <InfoTip>{t("procurement.ifc.description")}</InfoTip>
          </h2>
        </div>
        <Button variant="outline" onClick={refresh} disabled={loading || busy != null}>
          {t("common.refresh")}
        </Button>
      </div>
      <ListTabs
        label={t("procurement.ifc.title")}
        tabs={[
          { value: "all", label: t("common.all") },
          { value: "pending", label: t("procurement.ifc.pending") },
          { value: "received", label: t("procurement.ifc.received") },
        ]}
        value={status}
        onChange={(value) => {
          setStatus(value);
          setPage(1);
        }}
      />
      {error && <PageError message={error} onRetry={refresh} />}
      {loading ? (
        <PageLoading />
      ) : error && !rows.length ? null : rows.length === 0 ? (
        <PageEmpty message={t("procurement.ifc.empty")} />
      ) : (
        <ul className="space-y-4">
          {rows.map((row) => (
            <li
              key={row.recipientId}
              className="erp-surface min-w-0 space-y-3 rounded-xl border bg-card p-4 [overflow-wrap:anywhere] sm:p-5"
              data-testid={`procurement-ifc-${row.recipientId}`}
            >
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2">
                    <ControlCode code={row.releaseNumber} />
                    <span className="font-mono text-xs text-muted-foreground">
                      {row.dossierCode}
                    </span>
                  </div>
                  <h3 className="mt-1.5 break-words text-base font-semibold text-foreground">
                    {row.title}
                  </h3>
                  <p className="mt-0.5 font-mono text-xs tabular-nums text-muted-foreground">
                    {row.releaseDate ? formatDateTime(row.releaseDate, lang) : "—"}
                  </p>
                </div>
                <StatusPill tone={row.acknowledgedAt ? "success" : "warning"}>
                  {row.acknowledgedAt
                    ? t("procurement.ifc.received")
                    : t("procurement.ifc.pending")}
                </StatusPill>
              </div>
              {row.acknowledgedAt ? (
                <p className="text-sm">
                  {t("procurement.ifc.receivedAt", {
                    date: formatDateTime(row.acknowledgedAt, lang),
                  })}
                </p>
              ) : (
                has(ADMIN_PERMS.procurementIfcAcknowledge) && (
                  <Button onClick={() => void acknowledge(row)} disabled={busy != null}>
                    {busy === row.recipientId
                      ? t("common.saving")
                      : t("procurement.ifc.acknowledge")}
                  </Button>
                )
              )}
              <ul className="divide-y border-y">
                {row.drawings.map((drawing) => (
                  <li
                    key={drawing.itemId}
                    className="flex flex-wrap items-center justify-between gap-2 py-3 text-sm"
                  >
                    <span className="min-w-0 break-words">
                      <span className="font-mono text-xs font-semibold text-info-strong">
                        {drawing.code}
                      </span>{" "}
                      · {drawing.title}
                    </span>
                    {drawing.hasFile && (
                      <AdminFilePreview
                        fileName={drawing.code}
                        fetchFile={async () => {
                          try {
                            return (
                              await adminApi.getProcurementIfcContent(
                                projectId,
                                row.recipientId,
                                drawing.itemId,
                              )
                            ).data;
                          } catch (cause) {
                            setError(
                              await extractDownloadError(cause, t("auth.err.unexpected"), t),
                            );
                            throw cause;
                          }
                        }}
                      />
                    )}
                  </li>
                ))}
              </ul>
            </li>
          ))}
        </ul>
      )}
      <ListPagination
        page={page}
        pageSize={20}
        total={total}
        onPageChange={setPage}
        disabled={loading || busy != null}
      />
    </section>
  );
}
