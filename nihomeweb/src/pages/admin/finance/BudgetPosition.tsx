import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";

import { PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { financeApi } from "@/services/admin/financeApi";

import { vnd } from "./cashFlowFormat";

const FIGURES = ["budget", "projected", "remaining"] as const;

/** The project budget of the items on one contract; it warns and never blocks (007 FR-072). */
export function BudgetPosition({ contractId }: { contractId: number }) {
  const { t } = useI18n();
  const uiError = useUiError();
  const query = useQuery({
    queryKey: ["budget-position", contractId],
    queryFn: async () => (await financeApi.budgetPosition(contractId)).data,
    retry: false,
  });
  const position = query.data;

  return (
    <section
      className="space-y-2 rounded-lg border p-3 text-sm"
      aria-label={t("budgetPosition.title")}
    >
      <h3 className="font-semibold">{t("budgetPosition.title")}</h3>
      {query.isError ? (
        <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
      ) : !position ? (
        <p className="text-muted-foreground">{t("budgetPosition.loading")}</p>
      ) : position.state !== "Ok" ? (
        <p className="text-muted-foreground">{t(`budgetPosition.state.${position.state}`)}</p>
      ) : (
        <>
          <p className="text-muted-foreground">{t("budgetPosition.projectWide")}</p>
          <ul className="divide-y">
            {position.rows.map((row) => (
              <li key={`${row.itemCode}-${row.unit}`} className="space-y-1 py-2">
                <p className="break-words font-medium">
                  {row.itemCode} · {row.description} ({row.unit}){" "}
                  {row.over && <Badge variant="destructive">{t("budgetPosition.over")}</Badge>}
                </p>
                <dl className="grid gap-x-3 sm:grid-cols-3">
                  {FIGURES.map((figure) => (
                    <div key={figure} className="flex justify-between gap-2 sm:block">
                      <dt className="text-xs text-muted-foreground">
                        {t(`budgetPosition.${figure}`)}
                      </dt>
                      <dd className="tabular-nums">
                        {row[figure] === null ? "—" : vnd(row[figure])}
                      </dd>
                    </div>
                  ))}
                </dl>
              </li>
            ))}
          </ul>
          <Link
            className="inline-flex items-center text-primary underline-offset-2 hover:underline pointer-coarse:min-h-11"
            to={`/admin/finance/project-profit?project=${position.projectId}&tab=cost`}
          >
            {t("budgetPosition.openReport")}
          </Link>
        </>
      )}
    </section>
  );
}
