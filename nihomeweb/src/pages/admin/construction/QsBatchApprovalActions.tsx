import { useState } from "react";
import { Send } from "lucide-react";
import { OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { ResourceApprovalDialog } from "@/components/admin/ResourceApprovalDialog";
import { PersonChip } from "@/components/admin/PersonChip";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { adminApi, type ConstructionQsBatchResponse } from "@/services/adminApi";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";
import { ConstructionReviewActions } from "./ConstructionReviewActions";

const noteActions = {
  withdraw: adminApi.withdrawConstructionQsBatch,
  takeOver: adminApi.takeOverConstructionQsBatch,
  dispatch: adminApi.recordQsOwnerDispatch,
};

export function QsBatchApprovalActions({
  projectId,
  row,
  canSubmit,
  delegated,
  onChanged,
}: {
  projectId: number;
  row: ConstructionQsBatchResponse;
  canSubmit: boolean;
  delegated?: boolean;
  onChanged: () => void;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const uiError = useUiError();
  const [candidates, setCandidates] = useState<QuoteApprovalChainStep[] | null>(null);
  const [approverIds, setApproverIds] = useState<Record<number, number>>({});
  const [action, setAction] = useState<keyof typeof noteActions>("dispatch");
  const [actionOpen, setActionOpen] = useState(false);
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const upstream = row.direction === "Upstream";
  const pm = row.status === "PendingQsPmApproval";
  const returned = row.status === "CmRejected";
  const resubmit = returned || row.needsResubmission;
  const returnReason = returned
    ? (row.approvalHistory?.findLast(
        (step) => step.state === "QsCmReturned" || step.state === "QsPmReturned",
      )?.reason ?? row.cmDecisionReason)
    : null;

  const run = async (action: () => Promise<unknown>, success?: string) => {
    setError(null);
    setBusy(true);
    try {
      await action();
      if (success) {
        onChanged();
        toast({ title: t(success) });
      }
      return true;
    } catch (cause) {
      setError(uiError(cause, t("construction.common.actionError")));
      return false;
    } finally {
      setBusy(false);
    }
  };

  const beginSubmit = () =>
    run(async () => {
      const { data } = await adminApi.getQsApprovalCandidates(projectId, row.id);
      setApproverIds({});
      setCandidates(data);
    });

  const submit = async () => {
    if (!candidates) return;
    const saved = await run(
      () =>
        adminApi.submitConstructionQsBatch(
          projectId,
          row.id,
          row.rowVersion,
          candidates.map((step) => approverIds[step.order]),
        ),
      "construction.common.submitted",
    );
    if (saved) setCandidates(null);
  };

  const confirmAction = async () => {
    if (!note.trim()) return;
    const saved = await run(
      () => noteActions[action](projectId, row.id, row.rowVersion, note.trim()),
      `construction.qs.approval.${action}Saved`,
    );
    if (saved) setActionOpen(false);
  };

  const actionButton = (key: keyof typeof noteActions, disabled = false) => (
    <Button
      size="sm"
      variant="outline"
      disabled={busy || disabled}
      onClick={() => {
        setError(null);
        setNote("");
        setAction(key);
        setActionOpen(true);
      }}
    >
      {t(`construction.qs.approval.${key}`)}
    </Button>
  );

  const onBehalfOf = useOnBehalfDecisions()("QsBatch", row.id);
  const canDecide =
    (!!row.canDecide || !!onBehalfOf) &&
    has(pm ? ADMIN_PERMS.constructionQsApprove : ADMIN_PERMS.constructionQsReview);
  const actionKey = `construction.qs.approval.${action}`;
  const useReason =
    row.useBlock === "QS_PM_APPROVAL_REQUIRED"
      ? upstream
        ? "construction.qs.approval.ownerBlocked"
        : "construction.qs.approval.paymentBlocked"
      : row.useBlock
        ? `construction.qs.error.${row.useBlock}`
        : null;

  return (
    <div className="space-y-2">
      {!row.archivedAt && (
        <>
          {row.needsResubmission && (
            <p className="text-sm text-warning-strong">
              {t("construction.qs.error.QS_RESUBMIT_REQUIRED")}
            </p>
          )}
          {returned && (
            <div className="rounded-md border border-warning/30 bg-warning-soft p-2 text-sm text-warning-strong">
              {returnReason && (
                <p className="max-w-[75ch] whitespace-pre-wrap [overflow-wrap:anywhere]">
                  <span className="font-medium">{t("construction.qaQc.returnReason")} </span>
                  {returnReason}
                </p>
              )}
              <p>{t("construction.qs.approval.returnedNext")}</p>
            </div>
          )}
          {row.currentApproverName && (
            <div className="flex flex-wrap items-center gap-2 text-sm">
              <span>{t("construction.qs.approval.waitingFor")}</span>
              <PersonChip name={row.currentApproverName} />
            </div>
          )}
          {useReason && !resubmit && <p className="text-sm text-warning-strong">{t(useReason)}</p>}
          {row.ownerDispatchRecorded && (
            <p className="text-sm text-muted-foreground">
              {t("construction.qs.approval.dispatchSaved")}
            </p>
          )}
          <div className="flex flex-wrap gap-2 empty:hidden">
            {canSubmit && (row.status === "Draft" || resubmit) && (
              <Button
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={() => void beginSubmit()}
                data-testid={`qs-submit-${row.id}`}
              >
                <Send className="mr-2 h-4 w-4" />
                {t(resubmit ? "construction.qs.approval.resubmit" : "construction.common.submit")}
              </Button>
            )}
            {row.canWithdraw && actionButton("withdraw")}
            {row.canTakeOver && actionButton("takeOver")}
            {upstream &&
              !resubmit &&
              !delegated &&
              has(ADMIN_PERMS.constructionQsOwnerDispatch) &&
              !row.ownerDispatchRecorded &&
              actionButton("dispatch", !!row.useBlock)}
          </div>
          {onBehalfOf && canDecide && <OnBehalfBadge name={onBehalfOf} />}
          <ConstructionReviewActions
            allowed={canDecide}
            status={row.status}
            pendingStatus={pm ? "PendingQsPmApproval" : "PendingCmReview"}
            approveLabelKey={
              pm ? "construction.qs.approval.approve" : "construction.qs.approval.check"
            }
            returnLabelKey="construction.qaQc.returnAction"
            decisionError={error}
            quiet
            onDecide={(approved, reason) =>
              run(
                () =>
                  adminApi.decideConstructionQsBatch(
                    projectId,
                    row.id,
                    approved,
                    reason,
                    row.rowVersion,
                    pm,
                  ),
                "construction.cm.decisionSaved",
              )
            }
          />
          {!candidates && !actionOpen && error && (
            <p className="text-sm text-destructive" role="alert">
              {error}
            </p>
          )}
        </>
      )}
      <ResourceApprovalDialog
        approvalCandidates={candidates}
        approverIds={approverIds}
        setApproverIds={setApproverIds}
        stepLabels={[t("construction.qs.approval.checker"), t("construction.qs.approval.approver")]}
        noApproverLabels={[
          t("construction.qs.error.QS_CM_CANDIDATE_REQUIRED"),
          t("construction.qs.error.QS_PM_CANDIDATE_REQUIRED"),
        ]}
        description={t("construction.qs.approval.pickHint")}
        onClose={() => {
          setCandidates(null);
          setError(null);
        }}
        lateNotice={null}
        lateReason={null}
        setLateReason={() => {}}
        submit={() => void submit()}
        busy={busy}
        formError={error}
      />
      <Dialog open={actionOpen} onOpenChange={(open) => !busy && setActionOpen(open)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t(actionKey)}</DialogTitle>
            <DialogDescription>{t(`${actionKey}Hint`)}</DialogDescription>
          </DialogHeader>
          <FieldScope className="space-y-2">
            <Label>
              {t(
                action === "dispatch"
                  ? "construction.qs.approval.dispatchNote"
                  : "construction.resource.reason",
              )}
            </Label>
            <Textarea
              required
              maxLength={2000}
              value={note}
              onChange={(event) => setNote(event.target.value)}
            />
          </FieldScope>
          {error && (
            <p className="text-sm text-destructive" role="alert">
              {error}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={() => setActionOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button disabled={busy || !note.trim()} onClick={() => void confirmAction()}>
              {t(actionKey)}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
