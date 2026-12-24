import { useCallback, useEffect, useState } from "react";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi, type ContractReceiptResponse } from "@/services/adminApi";

/** Money received on a sale contract. The list is only asked for by someone allowed to read it. */
export function useContractReceipts(contractId: number, enabled: boolean) {
  const { has } = usePermissions();
  const uiError = useUiError();
  const allowed = enabled && (has(ADMIN_PERMS.financePayments) || has(ADMIN_PERMS.financeCashFlow));
  const [items, setItems] = useState<ContractReceiptResponse[]>([]);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(async () => {
    if (!allowed) return;
    setError(null);
    try {
      setItems((await adminApi.listContractReceipts(contractId)).data);
    } catch (err) {
      setError(uiError(err));
    }
  }, [allowed, contractId, uiError]);

  useEffect(() => {
    void reload();
  }, [reload]);

  return { items, error, reload };
}
