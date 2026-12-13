import { useCallback, useEffect, useRef, useState } from "react";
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
  const [error, setError] = useState<string | null>(null);
  const latest = useRef(0);
  const reload = useCallback(async () => {
    if (!canView) return;
    const request = ++latest.current;
    try {
      const { data } = await paymentDemandApi.list(contractId);
      if (request !== latest.current) return;
      setItems(data);
      setError(null);
    } catch (cause) {
      if (request !== latest.current) return;
      setError(uiError(cause));
      toast({ variant: "destructive", title: uiError(cause) });
    }
  }, [canView, contractId, toast, uiError]);
  useEffect(() => {
    void reload();
  }, [reload]);
  return { items, error, reload };
}
