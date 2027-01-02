import { useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { PageError, PageLoading } from "@/components/PageState";
import { formatDate, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";
import type { SiteDiaryReport } from "@/services/admin/types/siteDiaries";
import { ConstructionProjectFilter } from "./ConstructionProjectFilter";
import { DiaryPhotoImage } from "./SiteDiaryPhotos";

export function SiteDiaryReportPanel({
  projectId,
  period,
}: {
  projectId: number | null;
  period: "week" | "month";
}) {
  const { t, lang } = useI18n();
  const [anchor, setAnchor] = useState(todayIsoDate);
  const [report, setReport] = useState<SiteDiaryReport>();
  const [error, setError] = useState(false);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    setReport(undefined);
    setError(false);
    if (!projectId || !anchor) return;
    let active = true;
    void adminApi
      .getSiteDiaryReport(projectId, period, anchor)
      .then(({ data }) => {
        if (active) setReport(data);
      })
      .catch(() => {
        if (active) setError(true);
      });
    return () => {
      active = false;
    };
  }, [projectId, period, anchor, reload]);

  const percent = (value: number | null | undefined) =>
    value == null ? t("siteDiary.noProgress") : `${formatNumber(value, lang)}%`;

  return (
    <>
      <style>{`@media print {
        body:has([data-site-diary-report]) * { visibility: hidden; }
        body [data-site-diary-report], body [data-site-diary-report] * { visibility: visible; }
        [data-site-diary-report] { position: absolute; inset: 0 0 auto; padding: 1rem; background: white; color: black; }
      }`}</style>
      <div className="flex flex-wrap items-end gap-3 print:hidden">
        <ConstructionProjectFilter compact />
        <label className="grid gap-1 text-sm">
          {t("siteDiary.reportDate")}
          <Input type="date" value={anchor} onChange={(event) => setAnchor(event.target.value)} />
        </label>
        {report && (
          <Button type="button" variant="outline" onClick={() => window.print()}>
            {t("siteDiary.printReport")}
          </Button>
        )}
      </div>
      {!projectId ? (
        <p className="text-sm text-muted-foreground">{t("siteDiary.form.projectRequired")}</p>
      ) : error ? (
        <PageError
          message={t("siteDiary.reportError")}
          onRetry={() => setReload((value) => value + 1)}
        />
      ) : anchor && !report ? (
        <PageLoading />
      ) : (
        report && (
          <section data-site-diary-report className="space-y-4">
            <h3 className="text-lg font-semibold">
              {t(`siteDiary.period.${period}`)} · {formatDate(report.start, lang)} ·{" "}
              {formatDate(report.end, lang)}
            </h3>
            <dl className="flex flex-wrap gap-x-6 gap-y-1 rounded-md border border-border p-3 text-sm">
              {(["Confirmed", "Unconfirmed", "Missing"] as const).map((state) => (
                <div key={state}>
                  <dt className="text-muted-foreground">{t(`siteDiary.report.${state}`)}</dt>
                  <dd className="font-semibold">
                    {
                      report[
                        state === "Confirmed"
                          ? "confirmed"
                          : state === "Unconfirmed"
                            ? "unconfirmed"
                            : "missing"
                      ]
                    }
                  </dd>
                </div>
              ))}
              {report.progress && (
                <>
                  <div>
                    <dt>{t("siteDiary.planPercent")}</dt>
                    <dd>{percent(report.progress.planPercent)}</dd>
                  </div>
                  <div>
                    <dt>{t("siteDiary.actualPercent")}</dt>
                    <dd>{percent(report.progress.actualPercent)}</dd>
                  </div>
                </>
              )}
            </dl>
            <ul className="divide-y divide-border rounded-md border border-border">
              {report.days.map(({ date, status, diary }) => (
                <li key={date} className="space-y-2 p-3 text-sm">
                  <h4 className="font-semibold">
                    {formatDate(date, lang)} · {t(`siteDiary.report.${status}`)}
                  </h4>
                  {diary && (
                    <>
                      <dl className="grid gap-2 sm:grid-cols-2">
                        {(
                          [
                            ["siteDiary.field.workPerformed", diary.workPerformed],
                            ["siteDiary.crewTotal", diary.headcountTotal],
                            ["siteDiary.field.machines", diary.machinesSummary],
                            ["siteDiary.field.materials", diary.materialsReceived],
                            ["siteDiary.field.incidents", diary.incidents],
                          ] as const
                        )
                          .filter(([, value]) => value != null && value !== "")
                          .map(([label, value]) => (
                            <div key={label}>
                              <dt className="font-medium">{t(label)}</dt>
                              <dd className="whitespace-pre-wrap break-words">{value}</dd>
                            </div>
                          ))}
                      </dl>
                      <div className="grid gap-2 sm:grid-cols-2">
                        {diary.photos?.map((photo) => (
                          <DiaryPhotoImage key={photo.id} diaryId={diary.id} photo={photo} />
                        ))}
                      </div>
                    </>
                  )}
                </li>
              ))}
            </ul>
          </section>
        )
      )}
    </>
  );
}
