import { useState } from "react";
import { isAxiosError } from "axios";
import { useToast } from "@/hooks/use-toast";
import { BOQ_EXCESS_CONFIRM_REQUIRED, LATE_REASON_REQUIRED } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import type { BoqExcessRow, ConfirmedBoqSplit } from "@/services/admin/types/procurement";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";

type SubmissionResponse = { status: string; waitingForVariation: boolean };

type Submission<T extends SubmissionResponse> = {
  lineCount: number;
  preview?: () => Promise<{ data: BoqExcessRow[] }>;
  candidates: () => Promise<{ data: QuoteApprovalChainStep[] }>;
  submit: (
    approvers?: number[],
    confirmedBoqSplit?: ConfirmedBoqSplit,
    lateReason?: string,
  ) => Promise<{ data: T }>;
  sentLessThanRequested: (response: T) => boolean;
};

type SubmissionStep<T extends SubmissionResponse> = {
  request: Submission<T>;
  rows: BoqExcessRow[];
} & (
  { kind: "confirm"; changed: boolean } | { kind: "approve"; candidates: QuoteApprovalChainStep[] }
);

export function useResourceSubmission<T extends SubmissionResponse>({
  editableStatuses,
  successKey,
  siteCheckNoApproverKey,
  onSuccess,
  onConflict,
  errorMessage,
}: {
  editableStatuses: readonly string[];
  successKey: string;
  siteCheckNoApproverKey?: string;
  onSuccess: (response: T) => void;
  onConflict: () => void | Promise<void>;
  errorMessage: (error: unknown) => string;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const [step, setStep] = useState<SubmissionStep<T> | null>(null);
  const [approverIds, setApproverIds] = useState<Record<number, number>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // Null until the server asks why the request is sent with less notice than required.
  const [lateNotice, setLateNotice] = useState<string | null>(null);
  const [lateReason, setLateReason] = useState<string | null>(null);

  const openApprovers = async (request: Submission<T>, rows: BoqExcessRow[]) => {
    const { data } = await request.candidates();
    setApproverIds({});
    setStep({ kind: "approve", request, rows, candidates: data });
  };

  const open = async (request: Submission<T>) => {
    setBusy(true);
    setError(null);
    setLateNotice(null);
    setLateReason(null);
    try {
      const rows = request.preview ? (await request.preview()).data : [];
      if (rows.length) {
        setStep({ kind: "confirm", request, rows, changed: false });
      } else {
        await openApprovers(request, rows);
      }
    } catch (cause) {
      toast({ title: t("common.error"), description: errorMessage(cause), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const submit = async (request: Submission<T>, rows: BoqExcessRow[], approvers?: number[]) => {
    const confirmed = rows.length
      ? rows.map(({ boqLineId, sent }) => ({ boqLineId, sent }))
      : undefined;
    try {
      const { data } = await request.submit(approvers, confirmed, lateReason?.trim());
      const waits = data.waitingForVariation && editableStatuses.includes(data.status);
      const title = waits
        ? "procurement.boqExcess.notSent"
        : confirmed && request.sentLessThanRequested(data)
          ? "procurement.boqExcess.splitSent"
          : successKey;
      toast({ title: t(title) });
      setStep(null);
      onSuccess(data);
    } catch (cause) {
      if (isAxiosError<{ code?: string; params?: { rows?: BoqExcessRow[] } }>(cause)) {
        const data = cause.response?.data;
        if (data?.code === LATE_REASON_REQUIRED) {
          setLateNotice(errorMessage(cause));
          setLateReason((old) => old ?? "");
          return;
        }
        const updatedRows = data?.params?.rows;
        if (data?.code === BOQ_EXCESS_CONFIRM_REQUIRED && Array.isArray(updatedRows)) {
          setStep({ kind: "confirm", request, rows: updatedRows, changed: true });
          return;
        }
        if (cause.response?.status === 409 && data?.code !== BOQ_EXCESS_CONFIRM_REQUIRED) {
          setStep(null);
          toast({
            title: t("common.error"),
            description: errorMessage(cause),
            variant: "destructive",
          });
          await onConflict();
          return;
        }
      }
      setError(errorMessage(cause));
    }
  };

  const advance = async () => {
    if (busy || !step) return;
    setBusy(true);
    setError(null);
    const { request, rows } = step;
    try {
      if (step.kind === "approve") {
        const picks = step.candidates.map(({ order }) => approverIds[order]);
        if (picks.some((id) => !id) || new Set(picks).size !== picks.length) return;
        await submit(request, rows, picks);
      } else if (
        rows.length > 0 &&
        rows.length === request.lineCount &&
        rows.every((row) => row.sent === 0)
      ) {
        await submit(request, rows);
      } else {
        await openApprovers(request, rows);
      }
    } catch (cause) {
      setError(errorMessage(cause));
    } finally {
      setBusy(false);
    }
  };

  return {
    open,
    busy,
    dialog: {
      confirmation: step?.kind === "confirm" ? step : null,
      approvalCandidates: step?.kind === "approve" ? step.candidates : null,
      siteCheckNoApproverKey,
      approverIds,
      setApproverIds,
      lateNotice,
      lateReason,
      setLateReason,
      onClose: () => setStep(null),
      submit: () => void advance(),
      busy,
      formError: error,
    },
  };
}
