import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSearchParams } from "react-router-dom";
import { Plus } from "lucide-react";

import { PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import AdminLayout from "@/components/layout/AdminLayout";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { loansApi } from "@/services/admin/financeApi";

import { LoanDetailDialog } from "./LoanDetailDialog";
import { loanBody, useLoanFields } from "./loanFields";
import { LoanForm } from "./LoanForm";
import { vnd } from "./cashFlowFormat";

function CreateDialog({
  onClose,
  onCreated,
}: {
  onClose: () => void;
  onCreated: (id: number) => void;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const fields = useLoanFields(false);
  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{t("loans.create")}</DialogTitle>
          <DialogDescription>{t("loans.createNote")}</DialogDescription>
        </DialogHeader>
        <LoanForm
          fields={fields}
          submitLabel={t("loans.save")}
          onCancel={onClose}
          onSubmit={async (values) => {
            const created = await loansApi.create(loanBody(values));
            toast({ title: t("loans.saved") });
            onCreated(created.data.loan.id);
          }}
        />
      </DialogContent>
    </Dialog>
  );
}

const Loans = () => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [params, setParams] = useSearchParams();
  const [creating, setCreating] = useState(false);
  const openId = Number(params.get("loan")) || null;
  const open = (id: number | null) => setParams(id ? { loan: String(id) } : {});

  const query = useQuery({
    queryKey: ["loans"],
    queryFn: async () => (await loansApi.list()).data,
  });
  const loans = query.data?.items ?? [];
  const money = (value: number, currency: string) =>
    `${formatNumber(value, lang, { maximumFractionDigits: 2 })} ${currency}`;

  return (
    <div className="space-y-4">
      <PageHeader
        title={t("loans.title")}
        description={t("loans.description")}
        actions={
          has(ADMIN_PERMS.financeLoansManage) && (
            <Button onClick={() => setCreating(true)}>
              <Plus className="mr-1 h-4 w-4" />
              {t("loans.create")}
            </Button>
          )
        }
      />

      {query.isError ? (
        <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
      ) : query.isLoading ? (
        <ListSkeleton rows={5} />
      ) : loans.length === 0 ? (
        <PageEmpty message={t("loans.empty")} />
      ) : (
        <>
          <dl className="grid gap-3 rounded-xl border bg-card p-3 sm:grid-cols-3">
            {(["outstanding", "dueSoon", "overdue"] as const).map((name) => (
              <div key={name}>
                <dt className="text-sm text-muted-foreground">{t(`loans.total.${name}`)}</dt>
                <dd
                  className={`text-lg font-semibold ${
                    name === "overdue" && query.data!.overdueVnd > 0 ? "text-destructive" : ""
                  }`}
                >
                  {vnd(query.data![`${name}Vnd`])}
                </dd>
              </div>
            ))}
          </dl>
          <ul className="divide-y overflow-hidden rounded-xl border bg-card">
            {loans.map((loan) => (
              <li key={loan.id}>
                <button
                  type="button"
                  className="flex w-full flex-col gap-2 p-3 text-left hover:bg-muted/50 sm:flex-row sm:items-start sm:justify-between"
                  onClick={() => open(loan.id)}
                >
                  <span className="min-w-0">
                    <span className="block break-words font-medium text-primary">
                      {loan.number} · {loan.lender}
                    </span>
                    <span className="block text-sm text-muted-foreground">
                      {t("loans.nextDue")}:{" "}
                      {loan.nextDueOn
                        ? `${formatDate(loan.nextDueOn, lang)} · ${money(loan.nextDueAmount, loan.currency)}`
                        : "—"}
                    </span>
                    <span className="mt-1 flex flex-wrap gap-1.5">
                      <Badge variant="outline">{t(`loans.status.${loan.status}`)}</Badge>
                      {loan.overdue > 0 && (
                        <Badge variant="destructive">
                          {t("loans.overdue")}: {money(loan.overdue, loan.currency)}
                        </Badge>
                      )}
                      {loan.overLimit && (
                        <Badge variant="destructive">{t("loans.overLimit")}</Badge>
                      )}
                    </span>
                  </span>
                  <span className="shrink-0 sm:text-right">
                    <span className="block text-sm text-muted-foreground">
                      {t("loans.outstanding")}
                    </span>
                    <span className="block font-medium">
                      {money(loan.outstanding, loan.currency)}
                    </span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </>
      )}
      {creating && (
        <CreateDialog
          onClose={() => setCreating(false)}
          onCreated={(id) => {
            setCreating(false);
            void query.refetch();
            open(id);
          }}
        />
      )}
      {openId && (
        <LoanDetailDialog
          key={openId}
          loanId={openId}
          onClose={() => open(null)}
          onChanged={() => void query.refetch()}
        />
      )}
    </div>
  );
};

const LoansPage = () => (
  <AdminLayout>
    <Loans />
  </AdminLayout>
);

export default LoansPage;
