import { useQuery } from "@tanstack/react-query";
import { useNavigate } from "react-router-dom";

import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { financeApi, type FinanceDirection } from "@/services/admin/financeApi";

/** Where the chosen contract takes the money: its schedule, or the payment request form. */
const formFor: Record<FinanceDirection, (contractId: string) => string> = {
  Upstream: (id) =>
    `/admin/contracts/${id}?tab=schedule&returnTo=${encodeURIComponent("/admin/finance/cash-flow/vouchers")}`,
  Downstream: (id) => `/admin/finance-control?tab=payments&newRequestFor=${id}`,
};

export function VoucherEntryDialog({
  direction,
  onClose,
}: {
  direction: FinanceDirection;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const navigate = useNavigate();
  const query = useQuery({
    queryKey: ["voucher-contracts", direction],
    queryFn: async () => (await financeApi.voucherContracts(direction)).data,
    retry: false,
  });
  const title = t(`vouchers.entry.${direction}`);

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{t("vouchers.entry.choose")}</DialogDescription>
        </DialogHeader>
        {query.isLoading ? (
          <ListSkeleton rows={2} />
        ) : query.isError ? (
          <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
        ) : !query.data?.length ? (
          <PageEmpty message={t("vouchers.entry.none")} />
        ) : (
          <SearchableSelect
            ariaLabel={t("vouchers.field.contract")}
            placeholder={t("vouchers.entry.choose")}
            onChange={(id) => navigate(formFor[direction](id))}
            options={query.data.map((contract) => ({
              value: String(contract.contractId),
              label: `${contract.contractNumber} · ${contract.counterparty}`,
              hint: contract.projectCode ?? undefined,
            }))}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}
