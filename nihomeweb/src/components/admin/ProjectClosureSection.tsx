import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { InfoTip } from "@/components/ui/info-tip";
import { personOption } from "@/lib/people";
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
  type ProjectClosureResponse,
} from "@/services/adminApi";

type Dialogue = "submit" | "approve" | "return" | null;

/** Cổng 6 of a project: handover and settlement, with the warranty deadline it sets (#529). */
export function ProjectClosureSection({ projectId }: { projectId: number }) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [state, setState] = useState<ProjectClosureResponse | null>(null);
  const [hidden, setHidden] = useState(false);
  const [dialogue, setDialogue] = useState<Dialogue>(null);
  const [approvers, setApprovers] = useState<ClosureApproverResponse[] | null>(null);
  const [approverId, setApproverId] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const load = useCallback(async () => {
    try {
      setState((await adminApi.getProjectClosure(projectId)).data);
    } catch {
      // A person without the project view right never sees this section.
      setHidden(true);
    }
  }, [projectId]);

  useEffect(() => {
    void load();
  }, [load]);

  const open = async (kind: Exclude<Dialogue, null>) => {
    setNote("");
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
              approverUserId: Number(approverId),
              note: note.trim() || undefined,
            })
          : await adminApi.decideProjectClosure(projectId, state.pending!.id, {
              approve: dialogue === "approve",
              note: note.trim() || undefined,
              rowVersion: state.pending!.rowVersion,
            });
      setState(data);
      setDialogue(null);
      toast({ title: t(`projectClosure.done.${dialogue}`) });
    } catch (reason) {
      setError(uiError(reason));
      void load();
    } finally {
      setSaving(false);
    }
  };

  if (hidden || !state) return null;
  const { pending, missing } = state;
  const approvedOn = state.history.find((item) => item.status === "Approved");
  const returned = state.history.filter((item) => item.status === "Rejected");
  const needsReason = dialogue === "return";
  const canConfirm =
    !saving &&
    (dialogue === "submit" ? approverId !== "" : !needsReason || note.trim().length >= 3);

  return (
    <section className="rounded-lg border bg-card p-4" data-testid="project-closure">
      <h2 className="flex items-center gap-2 font-medium">
        {t("projectClosure.title")}
        <InfoTip>{t("projectClosure.intro")}</InfoTip>
      </h2>

      <div className="mt-3 space-y-3 text-sm">
        {approvedOn ? (
          <div data-testid="project-closure-approved">
            <p className="font-medium">{t("projectClosure.approved")}</p>
            <p className="text-muted-foreground">
              {t("projectClosure.approvedBy", {
                name: approvedOn.decidedByName ?? "",
                date: formatDate(approvedOn.decidedAt),
              })}
            </p>
            {state.warrantyEndsOn && (
              <p>
                {t("projectClosure.warrantyEndsOn", { date: formatDate(state.warrantyEndsOn) })}
              </p>
            )}
          </div>
        ) : pending ? (
          <div data-testid="project-closure-pending">
            <p className="font-medium">
              {t("projectClosure.waiting", { name: pending.approverName })}
            </p>
            <p className="text-muted-foreground">
              {t("projectClosure.submittedBy", {
                name: pending.submittedByName,
                date: formatDate(pending.submittedAt),
              })}
            </p>
            {pending.submitNote && <p className="whitespace-pre-wrap">{pending.submitNote}</p>}
            {state.canDecide && (
              <div className="mt-2 flex flex-wrap gap-2">
                <Button size="sm" onClick={() => void open("approve")}>
                  {t("projectClosure.approve")}
                </Button>
                <Button size="sm" variant="outline" onClick={() => void open("return")}>
                  {t("projectClosure.return")}
                </Button>
              </div>
            )}
          </div>
        ) : (
          <div>
            {missing.length > 0 ? (
              <div data-testid="project-closure-missing">
                <p className="font-medium">{t("projectClosure.missing.title")}</p>
                <ul className="mt-1 list-disc space-y-1 pl-5">
                  {missing.map((item) => (
                    <li key={`${item.code}-${item.reference ?? ""}`}>
                      {t(`projectClosure.missing.${item.code}`, { ref: item.reference ?? "" })}{" "}
                      {item.linkUrl && (
                        <Link
                          className="font-medium text-primary underline underline-offset-4 hover:text-primary/80"
                          to={item.linkUrl}
                        >
                          {t("projectClosure.open")}
                        </Link>
                      )}
                    </li>
                  ))}
                </ul>
              </div>
            ) : (
              <p>{t("projectClosure.ready")}</p>
            )}
            {state.canSubmit && (
              <Button
                className="mt-2"
                size="sm"
                disabled={missing.length > 0}
                onClick={() => void open("submit")}
              >
                {t("projectClosure.submit")}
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
            <DialogTitle>{dialogue ? t(`projectClosure.dialog.${dialogue}`) : ""}</DialogTitle>
          </DialogHeader>
          <div className="space-y-3">
            {dialogue === "submit" && (
              <div className="space-y-1.5">
                <Label htmlFor="closure-approver">{t("projectClosure.approver")} *</Label>
                {approvers && approvers.length === 0 ? (
                  <p className="text-sm text-warning-strong dark:text-amber-400">
                    {t("projectClosure.noApprover")}
                  </p>
                ) : (
                  <SearchableSelect
                    id="closure-approver"
                    value={approverId}
                    onChange={setApproverId}
                    loading={approvers === null}
                    options={(approvers ?? []).map((item) => personOption(item, t))}
                    placeholder={t("projectClosure.approver.choose")}
                    searchPlaceholder={t("common.search")}
                    emptyText={t("projectClosure.noApprover")}
                    data-testid="closure-approver"
                  />
                )}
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
