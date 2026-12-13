import { useCallback, useEffect, useState } from "react";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { paymentDemandApi, type PaymentDemand } from "@/services/admin/paymentDemandApi";

export function usePaymentDemands(contractId: number) {
  const { has } = usePermissions();
  const uiError = useUiError();
  const { toast } = useToast();
  const canView = has(ADMIN_PERMS.paymentDemandsView);
  const [items, setItems] = useState<PaymentDemand[]>([]);
  const reload = useCallback(async () => {
    if (!canView) return;
    try {
      setItems((await paymentDemandApi.list(contractId)).data);
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    }
  }, [canView, contractId, toast, uiError]);
  useEffect(() => {
    void reload();
  }, [reload]);
  return { items, reload };
}
