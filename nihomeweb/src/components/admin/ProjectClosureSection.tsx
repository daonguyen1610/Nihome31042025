import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { InfoTip } from "@/components/ui/info-tip";
import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { personOption, reachableWhen } from "@/lib/people";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { formatDate } from "@/lib/displaySettings";
import {
  adminApi,
  type ClosureApproverResponse,
  type ProjectClosureGate,
  type ProjectClosureResponse,
} from "@/services/adminApi";

type Dialogue = "submit" | "approve" | "return" | null;

const MIN_TEXT_LENGTH = 3;
const NO_ACCESS_STATUSES = [403, 404];

/**
 * Cổng 6 (handover, settlement, warranty) or cổng 7 (close the project) of a project (#529).
 * Gate 7 texts live under `projectClosure.close.*`; the rest are shared.
 */
export function ProjectClosureSection({
  projectId,
  gate = "HandoverSettlement",
  onChanged,
}: {
  projectId: number;
  gate?: ProjectClosureGate;
  onChanged?: () => void;
}) {
  const { t } = useI18n();
  const closing = gate === "ProjectClose";
  const text = (key: string, values?: Record<string, string>) =>
    t(closing ? `projectClosure.close.${key}` : `projectClosure.${key}`, values);
  const { toast } = useToast();
  const uiError = useUiError();
  const [state, setState] = useState<ProjectClosureResponse | null>(null);
  const [hidden, setHidden] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [dialogue, setDialogue] = useState<Dialogue>(null);
  const [approvers, setApprovers] = useState<ClosureApproverResponse[] | null>(null);
  const [approverId, setApproverId] = useState("");
  const [note, setNote] = useState("");
  const [lessons, setLessons] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  // Pickers hide people without a valid email only while the request email is on (FR-042).
  const emailRequired = useApprovalEmailSwitches()("project-closure.approval-requested");
  const reachable = useMemo(() => reachableWhen(emailRequired), [emailRequired]);

  const load = useCallback(async () => {
    try {
      setState((await adminApi.getProjectClosure(projectId, gate)).data);
      setLoadError(null);
    } catch (reason) {
      // A person without the project view right never sees this section; any other failure is shown.
      const status = (reason as { response?: { status?: number } }).response?.status;
      if (status !== undefined && NO_ACCESS_STATUSES.includes(status)) setHidden(true);
      else setLoadError(uiError(reason));
    }
  }, [projectId, gate, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const open = async (kind: Exclude<Dialogue, null>) => {
    setNote("");
    setLessons("");
    setApproverId("");
    setError(null);
    setDialogue(kind);
    if (kind !== "submit") return;
    setApprovers(null);
    try {
      setApprovers((await adminApi.listProjectClosureApprovers(projectId)).data);
    } catch (reason) {
      setApprovers([]);
      setError(uiError(reason));
    }
  };

  const confirm = async () => {
    if (!state || !dialogue) return;
    setSaving(true);
    setError(null);
    try {
      const { data } =
        dialogue === "submit"
          ? await adminApi.submitProjectClosure(projectId, {
              gate,
              approverUserId: Number(approverId),
              note: note.trim() || undefined,
              lessonsLearned: closing ? lessons.trim() : undefined,
            })
          : await adminApi.decideProjectClosure(projectId, state.pending!.id, {
              approve: dialogue === "approve",
              note: note.trim() || undefined,
              rowVersion: state.pending!.rowVersion,
            });
      setState(data);
      setDialogue(null);
      toast({
        title: dialogue === "approve" ? text("done.approve") : t(`projectClosure.done.${dialogue}`),
      });
      onChanged?.();
    } catch (reason) {
      setError(uiError(reason));
      void load();
    } finally {
      setSaving(false);
    }
  };

  if (hidden) return null;
  if (!state) {
    return loadError ? (
      <section className="p-5" data-testid="project-closure-error">
        <h2 className="text-sm font-semibold text-foreground">{text("title")}</h2>
        <p className="mt-2 text-sm text-destructive" role="alert">
          {loadError}
        </p>
        <Button className="mt-2" size="sm" variant="outline" onClick={() => void load()}>
          {t("common.retry")}
        </Button>
      </section>
    ) : null;
  }
  const { pending, missing } = state;
  // Design, permit, consulting and supply projects have no gate 6: say so instead of listing blockers.
  const notApplicable = missing.some((item) => item.code === "gateSixNotApplicable");
  // Projects closed before gate 7 existed have no gate row: they are closed, not waiting for a gate.
  const closedBeforeGate7 =
    closing && state.projectStatus === "Completed" && state.history.length === 0;
  // A reopened project keeps its old gate 7 approval in the history, but the gate is open again.
  const approvedOn =
    closing && state.projectStatus !== "Completed"
      ? undefined
      : state.history.find((item) => item.status === "Approved");
  const returned = state.history.filter((item) => item.status === "Rejected");
  const noEmail = (approvers ?? []).filter((item) => !reachable(item));
  const needsReason = dialogue === "return";
  const canConfirm =
    !saving &&
    (dialogue === "submit"
      ? approverId !== "" && (!closing || lessons.trim().length >= MIN_TEXT_LENGTH)
      : !needsReason || note.trim().length >= MIN_TEXT_LENGTH);

  // Hidden records read the same, so identical lines are counted instead of repeated.
  const missingRows = new Map<string, { text: string; linkUrl?: string | null; count: number }>();
  for (const item of missing) {
    const line = t(`projectClosure.missing.${item.code}`, {
      // The warranty item refers to a date, the others to a record code.
      ref:
        item.code === "warrantyNotOver" && item.reference
          ? formatDate(item.reference)
          : (item.reference ?? t("projectClosure.hiddenRef")),
    });
    const key = `${line}|${item.linkUrl ?? ""}`;
    const count = (missingRows.get(key)?.count ?? 0) + 1;
    missingRows.set(key, { text: line, linkUrl: item.linkUrl, count });
  }
  const missingList = (titleKey: string) => (
    <div data-testid="project-closure-missing">
      <p className="font-medium">{text(titleKey)}</p>
      <ul className="mt-1 list-disc space-y-1 pl-5">
        {[...missingRows].map(([key, row]) => (
          <li key={key}>
            {row.text}
            {row.count > 1 && <span className="tabular-nums"> (×{row.count})</span>}{" "}
            {row.linkUrl && (
              <Link
                className="font-medium text-primary underline underline-offset-4 hover:text-primary/80"
                to={row.linkUrl}
              >
                {t("projectClosure.open")}
              </Link>
            )}
          </li>
        ))}
      </ul>
    </div>
  );

  return (
    <section className="p-5" data-testid="project-closure">
      <h2 className="flex items-center gap-2 text-sm font-semibold text-foreground">
        {text("title")}
        <InfoTip>{text("intro")}</InfoTip>
      </h2>

      <div className="mt-3 space-y-3 text-sm">
        {approvedOn ? (
          <div data-testid="project-closure-approved">
            <p className="font-medium">{text("approved")}</p>
            <p className="text-muted-foreground">
              {t("projectClosure.approvedBy", {
                name: approvedOn.decidedByName ?? "",
                date: formatDate(approvedOn.decidedAt),
              })}
            </p>
            {!closing && state.warrantyEndsOn && (
              <p>
                {t("projectClosure.warrantyEndsOn", { date: formatDate(state.warrantyEndsOn) })}
              </p>
            )}
            {approvedOn.lessonsLearned && (
              <p className="whitespace-pre-wrap">
                {t("projectClosure.close.lessons")}: {approvedOn.lessonsLearned}
              </p>
            )}
          </div>
        ) : closedBeforeGate7 ? (
          <p data-testid="project-closure-closed-earlier">
            {t("projectClosure.close.closedEarlier")}
          </p>
        ) : pending ? (
          <div data-testid="project-closure-pending">
            <p className="font-medium">{text("waiting", { name: pending.approverName })}</p>
            <p className="text-muted-foreground">
              {t("projectClosure.submittedBy", {
                name: pending.submittedByName,
                date: formatDate(pending.submittedAt),
              })}
            </p>
            {pending.lessonsLearned && (
              <p className="whitespace-pre-wrap">
                {t("projectClosure.close.lessons")}: {pending.lessonsLearned}
              </p>
            )}
            {pending.submitNote && <p className="whitespace-pre-wrap">{pending.submitNote}</p>}
            {missing.length > 0 && (
              <div className="mt-2">{missingList("pendingMissing.title")}</div>
            )}
            {state.canDecide && (
              <div className="mt-2 flex flex-wrap gap-2">
                <Button
                  size="sm"
                  disabled={missing.length > 0}
                  onClick={() => void open("approve")}
                >
                  {text("approve")}
                </Button>
                <Button size="sm" variant="outline" onClick={() => void open("return")}>
                  {t("projectClosure.return")}
                </Button>
              </div>
            )}
          </div>
        ) : notApplicable ? (
          <p data-testid="project-closure-not-applicable">
            {t("projectClosure.missing.gateSixNotApplicable")}
          </p>
        ) : (
          <div>
            {missing.length > 0 ? missingList("missing.title") : <p>{text("ready")}</p>}
            {state.canSubmit && (
              <Button
                className="mt-2"
                size="sm"
                disabled={missing.length > 0}
                onClick={() => void open("submit")}
              >
                {text("submit")}
              </Button>
            )}
          </div>
        )}

        {returned.length > 0 && !approvedOn && (
          <div>
            <p className="text-xs text-muted-foreground">{t("projectClosure.returnedTitle")}</p>
            <ul className="space-y-1">
              {returned.map((item) => (
                <li key={item.id} className="text-muted-foreground">
                  {t("projectClosure.returnedBy", {
                    name: item.decidedByName ?? "",
                    date: formatDate(item.decidedAt),
                  })}
                  : {item.decisionNote}
                </li>
              ))}
            </ul>
          </div>
        )}
      </div>

      <Dialog open={dialogue !== null} onOpenChange={(next) => !next && setDialogue(null)}>
        <DialogContent className="max-w-lg">
          <DialogHeader>
            <DialogTitle>{dialogue ? text(`dialog.${dialogue}`) : ""}</DialogTitle>
          </DialogHeader>
          <div className="space-y-3">
            {dialogue === "submit" && (
              <div className="space-y-1.5">
                <Label htmlFor="closure-approver">{t("projectClosure.approver")} *</Label>
                {approvers && approvers.length === 0 ? (
                  <p className="text-sm text-warning-strong">{t("projectClosure.noApprover")}</p>
                ) : (
                  <SearchableSelect
                    id="closure-approver"
                    value={approverId}
                    onChange={setApproverId}
                    loading={approvers === null}
                    options={(approvers ?? [])
                      .filter(reachable)
                      .map((item) => personOption(item, t))}
                    placeholder={t("projectClosure.approver.choose")}
                    searchPlaceholder={t("common.search")}
                    emptyText={t("projectClosure.noApprover")}
                    data-testid="closure-approver"
                  />
                )}
                {noEmail.length > 0 && (
                  <p className="text-xs text-destructive" role="alert">
                    {t("contracts.review.noEmailHidden", {
                      names: noEmail.map((item) => item.name).join(", "),
                    })}
                  </p>
                )}
              </div>
            )}
            {dialogue === "submit" && closing && (
              <div className="space-y-1.5">
                <div className="flex items-center gap-2">
                  <Label htmlFor="closure-lessons">{t("projectClosure.close.lessons")} *</Label>
                  <InfoTip>{t("projectClosure.close.lessons.hint")}</InfoTip>
                </div>
                <Textarea
                  id="closure-lessons"
                  rows={4}
                  maxLength={4000}
                  value={lessons}
                  onChange={(event) => setLessons(event.target.value)}
                />
              </div>
            )}
            <div className="space-y-1.5">
              <Label htmlFor="closure-note">
                {needsReason ? `${t("projectClosure.reason")} *` : t("projectClosure.note")}
              </Label>
              <Textarea
                id="closure-note"
                rows={3}
                maxLength={2000}
                value={note}
                onChange={(event) => setNote(event.target.value)}
              />
            </div>
            {error && (
              <p className="text-sm text-destructive" role="alert">
                {error}
              </p>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialogue(null)} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void confirm()} disabled={!canConfirm}>
              {dialogue ? t(`projectClosure.confirm.${dialogue}`) : ""}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </section>
  );
}
