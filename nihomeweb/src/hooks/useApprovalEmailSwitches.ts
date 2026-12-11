import { useCallback } from "react";
import { useQuery } from "@tanstack/react-query";
import { approvalEmailsApi } from "@/services/admin/approvalEmailsApi";

/**
 * Tells whether an approval email is sent. Pickers hide people without an email only when the flow's request email
 * is on: a switched-off email never blocks a step (decision 11/12/2026). Until the answer arrives, every email counts as on.
 */
export function useApprovalEmailSwitches(): (code: string) => boolean {
  const { data } = useQuery({
    queryKey: ["approval-emails", "enabled"],
    queryFn: async () => (await approvalEmailsApi.listEnabledApprovalEmails()).data,
    staleTime: 60_000,
  });
  return useCallback((code: string) => !data || data.includes(code), [data]);
}
