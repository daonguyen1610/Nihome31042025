import { StatusPill } from "@/components/admin/StatusPill";
import { useEffect, useState } from "react";
import { PageError, PageLoading } from "@/components/PageState";
import { PersonChip } from "@/components/admin/PersonChip";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope } from "@/components/ui/field-scope";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { adminApi, type PermitExemptionResponse } from "@/services/adminApi";
import { formatDate } from "./permitDisplay";

const TEXT_LIMIT = 1000;

export default function PermitExemptionSection({
  permitId,
  canManage,
  saving,
  onSavingChange,
  onChanged,
}: {
  permitId: number;
  canManage: boolean;
  saving: boolean;
  onSavingChange: (saving: boolean) => void;
  onChanged: () => Promise<void>;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const confirm = useConfirm();
  const [response, setResponse] = useState<PermitExemptionResponse | null>(null);
  const [loadError, setLoadError] = useState("");
  const [attempt, setAttempt] = useState(0);
  const [reason, setReason] = useState("");
  const [note, setNote] = useState("");

  useEffect(() => {
    let active = true;
    setLoadError("");
    void adminApi.getPermitExemption(permitId).then(
      ({ data }) => active && setResponse(data),
      (cause) => active && setLoadError(uiError(cause)),
    );
    return () => {
      active = false;
    };
  }, [permitId, attempt, uiError]);

  const removalNotice = canManage && response?.gatesStart;
  if (response && !response.exemption && !response.canRequest)
    return removalNotice ? (
      <p className="py-4 text-sm text-muted-foreground">{t("permits.removal.gatesStart")}</p>
    ) : null;

  const exemption = response?.exemption;
  const pending = exemption?.status === "Pending";
  const approved = exemption?.status === "Approved";
  const withdrawn = exemption?.status === "Revoked" && !exemption.decidedAt;
  const canDecide = pending && response?.canApprove;
  const canWithdraw = pending && response?.canRevoke;
  const canRevoke = approved && response?.canRevoke;

  const runAction = async (
    action: () => Promise<{ data: PermitExemptionResponse }>,
    toastKey: string,
  ) => {
    if (saving) return;
    onSavingChange(true);
    let saved = false;
    try {
      const { data } = await action();
      saved = true;
      setResponse(data);
      setReason("");
      setNote("");
      toast({ title: t(toastKey) });
      await onChanged();
    } catch (cause) {
      toast({
        title: t(saved ? "permits.exemption.refreshError" : "common.error"),
        description: uiError(cause),
        variant: "destructive",
      });
    } finally {
      onSavingChange(false);
    }
  };

  const decide = async (approve: boolean) => {
    if (!exemption || (!approve && !note.trim())) return;
    if (
      approve &&
      !(await confirm(t("permits.exemption.confirm.approve"), {
        destructive: false,
        confirmLabel: t("common.approve"),
      }))
    )
      return;
    await runAction(
      () => adminApi.decidePermitExemption(permitId, exemption.id, approve, note.trim()),
      approve ? "permits.exemption.status.Approved" : "permits.exemption.status.Rejected",
    );
  };

  const revoke = async () => {
    if (!exemption || (approved && !note.trim())) return;
    const actionLabel = approved
      ? "permits.exemption.action.revoke"
      : "permits.exemption.action.withdraw";
    if (
      !(await confirm(
        t(approved ? "permits.exemption.confirm.revoke" : "permits.exemption.confirm.withdraw"),
        {
          confirmLabel: t(actionLabel),
        },
      ))
    )
      return;
    await runAction(
      () => adminApi.revokePermitExemption(permitId, exemption.id, approved ? note.trim() : ""),
      approved ? "permits.exemption.status.Revoked" : "permits.exemption.status.Withdrawn",
    );
  };

  const personAndDate = (name: string | null, date: string | null) => (
    <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
      {name && (
        <PersonChip
          name={name}
          size="xs"
          className="max-w-full [&>span:last-child]:whitespace-normal [&>span:last-child]:[overflow-wrap:anywhere]"
        />
      )}
      {date && (
        <time dateTime={date} className="text-xs text-muted-foreground">
          {formatDate(date, lang)}
        </time>
      )}
    </div>
  );

  return (
    <section className="min-w-0 space-y-3 py-4" aria-label={t("permits.exemption.title")}>
      <h3 className="text-sm font-semibold text-foreground">{t("permits.exemption.title")}</h3>
      {loadError ? (
        <PageError message={loadError} onRetry={() => setAttempt((n) => n + 1)} />
      ) : !response ? (
        <PageLoading />
      ) : (
        <>
          <p className="text-sm text-muted-foreground">
            {t(removalNotice ? "permits.removal.gatesStart" : "permits.exemption.help")}
          </p>
          {exemption && (
            <div className="space-y-2 text-sm">
              <StatusPill tone={pending ? "warning" : approved ? "success" : "muted"}>
                {t(`permits.exemption.status.${withdrawn ? "Withdrawn" : exemption.status}`)}
              </StatusPill>
              {exemption.status === "Superseded" && <p>{t("permits.exemption.supersededHelp")}</p>}
              <dl className="space-y-2 whitespace-pre-wrap [overflow-wrap:anywhere]">
                <div>
                  <dt className="text-xs text-muted-foreground">
                    {t("permits.exemption.field.reason")}
                  </dt>
                  <dd>{exemption.reason}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">
                    {t("permits.exemption.field.requestedBy")}
                  </dt>
                  <dd>{personAndDate(exemption.requestedByName, exemption.requestedAt)}</dd>
                </div>
                {(exemption.decidedByName || exemption.decidedAt || exemption.decisionNote) && (
                  <div>
                    <dt className="text-xs text-muted-foreground">
                      {t("permits.exemption.field.decidedBy")}
                    </dt>
                    <dd>
                      {personAndDate(exemption.decidedByName, exemption.decidedAt)}
                      {exemption.decisionNote && <p>{exemption.decisionNote}</p>}
                    </dd>
                  </div>
                )}
                {(exemption.revokedByName || exemption.revokedAt || exemption.revokeNote) && (
                  <div>
                    <dt className="text-xs text-muted-foreground">
                      {t("permits.exemption.field.closedBy")}
                    </dt>
                    <dd>
                      {personAndDate(exemption.revokedByName, exemption.revokedAt)}
                      {exemption.revokeNote && <p>{exemption.revokeNote}</p>}
                    </dd>
                  </div>
                )}
              </dl>
              {pending && !canDecide && (
                <p className="text-muted-foreground">{t("permits.exemption.waiting")}</p>
              )}
            </div>
          )}
          {response.canRequest && (
            <form
              className="space-y-2"
              onSubmit={(event) => {
                event.preventDefault();
                if (!reason.trim()) return;
                void runAction(
                  () => adminApi.requestPermitExemption(permitId, reason.trim()),
                  "permits.exemption.status.Pending",
                );
              }}
            >
              <FieldScope className="space-y-1">
                <Label>{t("permits.exemption.field.requestReason")} *</Label>
                <Textarea
                  required
                  maxLength={TEXT_LIMIT}
                  value={reason}
                  disabled={saving}
                  onChange={(event) => setReason(event.target.value)}
                />
              </FieldScope>
              <Button type="submit" variant="outline" disabled={saving || !reason.trim()}>
                {t("permits.exemption.action.request")}
              </Button>
            </form>
          )}
          {(canDecide || canRevoke) && (
            <FieldScope className="space-y-1">
              <Label>
                {t(
                  canRevoke
                    ? "permits.exemption.field.revokeNote"
                    : "permits.exemption.field.decisionNote",
                )}
              </Label>
              <Textarea
                required={canRevoke}
                maxLength={TEXT_LIMIT}
                value={note}
                disabled={saving}
                onChange={(event) => setNote(event.target.value)}
              />
            </FieldScope>
          )}
          {(canDecide || canWithdraw || canRevoke) && (
            <div className="flex flex-wrap gap-2">
              {canDecide && (
                <>
                  <Button variant="outline" disabled={saving} onClick={() => void decide(true)}>
                    {t("common.approve")}
                  </Button>
                  <Button
                    variant="destructiveOutline"
                    disabled={saving || !note.trim()}
                    onClick={() => void decide(false)}
                  >
                    {t("common.reject")}
                  </Button>
                </>
              )}
              {canWithdraw && (
                <Button variant="outline" disabled={saving} onClick={() => void revoke()}>
                  {t("permits.exemption.action.withdraw")}
                </Button>
              )}
              {canRevoke && (
                <Button
                  variant="destructiveOutline"
                  disabled={saving || !note.trim()}
                  onClick={() => void revoke()}
                >
                  {t("permits.exemption.action.revoke")}
                </Button>
              )}
            </div>
          )}
        </>
      )}
    </section>
  );
}
