import { useApprovalEmailSwitches } from "@/hooks/useApprovalEmailSwitches";
import { useCallback, useEffect, useState, useMemo } from "react";
import { Link } from "react-router-dom";
import { Loader2 } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { stepRoleLabel } from "@/lib/approvalStepLabel";
import { candidatesWithoutEmail, personOption, reachableWhen } from "@/lib/people";
import { formatDate } from "@/lib/displaySettings";
import { useUiError } from "@/hooks/useUiError";
import { useToast } from "@/hooks/use-toast";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { useConfirm } from "@/components/ui/confirmation";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { InlineWarning, PageError, PageLoading } from "@/components/PageState";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import {
  adminApi,
  ASSESSMENT_RISKS,
  ASSESSMENT_RISK_GROUPS,
  OPPORTUNITY_EXPECTED_CONTRACTS,
  type AssessmentRisk,
  type AssessmentRiskGroup,
  type MasterDataOption,
  type OpportunityAssessment,
  type OpportunityAssessmentChain,
  type OpportunityExpectedContract,
  type OpportunityResponse,
} from "@/services/adminApi";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

interface Props {
  opportunity: OpportunityResponse;
  currentUserId?: number;
  /** May edit and send the assessment (crm.opportunities.manage); the server also requires the owner or view.all. */
  canManage: boolean;
  /** Holds crm.opportunities.view.all: may prepare and send the assessment of an opportunity that is not theirs. */
  canSeeAll: boolean;
  lostReasons: MasterDataOption[];
  /** Called after a save or a decision, so the opportunity behind it reloads. */
  onChanged: () => void | Promise<void>;
}

interface Form {
  expectedContract: OpportunityExpectedContract | null;
  customerRequirements: string;
  risks: Record<AssessmentRiskGroup, { level: AssessmentRisk | null; note: string }>;
}

const formOf = (data: OpportunityAssessment): Form => ({
  expectedContract: data.expectedContract ?? null,
  customerRequirements: data.customerRequirements ?? "",
  risks: Object.fromEntries(
    ASSESSMENT_RISK_GROUPS.map((group) => [
      group,
      { level: data[group] ?? null, note: data[`${group}Note`] ?? "" },
    ]),
  ) as Form["risks"],
});

/** The assessment (PH-01) of Cổng 1: what is read, what the owner types, the chain and the decisions. */
export function OpportunityAssessmentPanel({
  opportunity,
  currentUserId,
  canManage,
  canSeeAll,
  lostReasons,
  onChanged,
}: Props) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const confirmAction = useConfirm();
  const onBehalfOf = useOnBehalfDecisions();
  const [data, setData] = useState<OpportunityAssessment | null>(null);
  const [form, setForm] = useState<Form | null>(null);
  const [dirty, setDirty] = useState(false);
  const [loadError, setLoadError] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [chain, setChain] = useState<OpportunityAssessmentChain | null>(null);
  const [approvers, setApprovers] = useState<(number | null)[]>([]);
  const emailRequired = useApprovalEmailSwitches()("opportunity.assessment-requested");
  const reachable = useMemo(() => reachableWhen(emailRequired), [emailRequired]);
  const { people: noEmail, everyoneMissingEmail } = candidatesWithoutEmail(
    chain?.steps ?? [],
    emailRequired,
  );
  const [dialog, setDialog] = useState<"return" | "stop" | null>(null);
  const [reason, setReason] = useState("");
  const [lostReason, setLostReason] = useState("");

  const load = useCallback(async () => {
    setLoadError("");
    try {
      const { data: loaded } = await adminApi.getOpportunityAssessment(opportunity.id);
      setData(loaded);
      setForm(formOf(loaded));
      setDirty(false);
    } catch (err) {
      setLoadError(uiError(err));
    }
  }, [opportunity.id, uiError]);

  useEffect(() => {
    void load();
  }, [load, opportunity.rowVersion]);

  if (loadError) return <PageError message={loadError} onRetry={() => void load()} />;
  if (!data || !form) return <PageLoading />;

  const beforeGate =
    data.opportunityStage === "Prospecting" || data.opportunityStage === "Qualification";
  const isOwner = currentUserId !== undefined && data.ownerUserId === currentUserId;
  const editable = canManage && (isOwner || canSeeAll) && beforeGate && data.status === "Draft";
  const current = data.steps.find((step) => step.state === "Current");
  const decideOnBehalfOf = onBehalfOf("OpportunityAssessment", data.opportunityId);
  const myTurn =
    data.status === "PendingApproval" &&
    (current?.approverUserId === currentUserId || decideOnBehalfOf !== null);
  const currentIndex = data.steps.findIndex((step) => step.state === "Current");
  const onLastStep = currentIndex === data.steps.length - 1;
  const approveLabel = t(
    onLastStep ? "opportunities.assessment.goAhead" : "opportunities.assessment.approve",
  );
  const highWithoutNote = ASSESSMENT_RISK_GROUPS.some(
    (group) => form.risks[group].level === "High" && !form.risks[group].note.trim(),
  );

  const edit = (next: Form) => {
    setForm(next);
    setDirty(true);
  };
  const setRisk = (
    group: AssessmentRiskGroup,
    patch: Partial<Form["risks"][AssessmentRiskGroup]>,
  ) => edit({ ...form, risks: { ...form.risks, [group]: { ...form.risks[group], ...patch } } });

  const run = async (
    action: () => Promise<{ data: OpportunityAssessment }>,
    done: string,
    after?: () => void,
  ) => {
    setBusy(true);
    setError("");
    try {
      const { data: updated } = await action();
      setData(updated);
      setForm(formOf(updated));
      setDirty(false);
      after?.();
      toast({ title: t(done) });
      await onChanged();
    } catch (err) {
      setError(uiError(err));
    } finally {
      setBusy(false);
    }
  };

  const save = () =>
    run(
      () =>
        adminApi.saveOpportunityAssessment(data.opportunityId, {
          rowVersion: data.rowVersion || undefined,
          expectedContract: form.expectedContract,
          customerRequirements: form.customerRequirements,
          ...Object.fromEntries(
            ASSESSMENT_RISK_GROUPS.flatMap((group) => [
              [group, form.risks[group].level],
              [`${group}Note`, form.risks[group].note],
            ]),
          ),
        }),
      "opportunities.assessment.saved",
    );

  const openSubmit = async () => {
    setError("");
    try {
      const { data: loaded } = await adminApi.getOpportunityAssessmentChain(data.opportunityId);
      // The sender picks every approver; nobody is filled in.
      setApprovers(loaded.steps.map(() => null));
      setChain(loaded);
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    }
  };

  const nextText =
    data.status === "Draft"
      ? t("opportunities.assessment.next.draftEditors")
      : data.status === "PendingApproval"
        ? t("opportunities.assessment.next.pending", {
            name: current?.approverName ?? "-",
            current: currentIndex + 1,
            total: data.steps.length,
          })
        : data.status === "Approved"
          ? t("opportunities.assessment.next.approved")
          : t("opportunities.assessment.next.stopped");

  const readOnlyLevel = (level?: AssessmentRisk | null) =>
    level ? t(`opportunities.assessment.risk.${level}`) : "-";

  return (
    <div className="space-y-4" data-testid="opportunity-assessment-panel">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="flex items-center gap-2 text-sm font-semibold">
          {t("opportunities.assessment.title")}
          <InfoTip>
            <p>{t("opportunities.assessment.intro")}</p>
            <p className="font-medium text-foreground">{nextText}</p>
          </InfoTip>
        </h3>
        <Badge variant="outline" data-testid="opportunity-assessment-status">
          {t(`opportunities.assessment.status.${data.status}`)}
        </Badge>
      </div>

      {data.status === "Draft" && data.returnReason && (
        <InlineWarning
          message={t("opportunities.assessment.returnedBecause", { reason: data.returnReason })}
        />
      )}

      <section className="rounded-xl border border-border p-4">
        <h4 className="text-sm font-medium">{t("opportunities.assessment.section.read")}</h4>
        <dl className="mt-3 grid grid-cols-1 gap-3 text-sm sm:grid-cols-2">
          <div>
            <dt className="text-xs text-muted-foreground">{t("opportunities.field.customer")}</dt>
            <dd>{data.customerName}</dd>
          </div>
          <div>
            <dt className="text-xs text-muted-foreground">
              {t("opportunities.assessment.field.contact")}
            </dt>
            <dd>
              {[data.contactName, data.contactPhone, data.contactEmail]
                .filter(Boolean)
                .join(" · ") || "-"}
            </dd>
          </div>
          <div>
            <dt className="text-xs text-muted-foreground">
              {t("opportunities.assessment.field.site")}
            </dt>
            <dd>{[data.projectCode, data.siteAddress].filter(Boolean).join(" · ") || "-"}</dd>
          </div>
          <div>
            <dt className="text-xs text-muted-foreground">
              {t("opportunities.assessment.field.area")}
            </dt>
            <dd>{data.siteAreaM2 ? `${groupNumber(data.siteAreaM2)} m²` : "-"}</dd>
          </div>
          <div className="sm:col-span-2">
            <dt className="text-xs text-muted-foreground">
              {t("opportunities.assessment.field.surveys")}
            </dt>
            <dd>
              {data.surveys.length === 0
                ? "-"
                : data.surveys.map((survey) => (
                    <span key={survey.id} className="mr-3 inline-flex items-center gap-1">
                      <Link
                        to={`/admin/surveys/${survey.id}`}
                        className="font-mono text-primary hover:underline"
                      >
                        {survey.code}
                      </Link>
                      <span className="text-xs text-muted-foreground">
                        {t(`opportunities.assessment.survey.${survey.status}`)}
                      </span>
                    </span>
                  ))}
            </dd>
          </div>
        </dl>
      </section>

      <section className="space-y-3 rounded-xl border border-border p-4">
        <h4 className="text-sm font-medium">{t("opportunities.assessment.section.inputs")}</h4>
        <FieldScope>
          <Label>{t("opportunities.assessment.field.expectedContract")}</Label>
          {editable ? (
            <Select
              value={form.expectedContract ?? ""}
              onValueChange={(value) =>
                edit({ ...form, expectedContract: value as OpportunityExpectedContract })
              }
            >
              <SelectTrigger>
                <SelectValue placeholder="-" />
              </SelectTrigger>
              <SelectContent>
                {OPPORTUNITY_EXPECTED_CONTRACTS.map((kind) => (
                  <SelectItem key={kind} value={kind}>
                    {t(`opportunities.assessment.expectedContract.${kind}`)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          ) : (
            <p className="text-sm">
              {data.expectedContract
                ? t(`opportunities.assessment.expectedContract.${data.expectedContract}`)
                : "-"}
            </p>
          )}
        </FieldScope>
        <FieldScope>
          <Label>{t("opportunities.assessment.field.requirements")}</Label>
          {editable ? (
            <Textarea
              rows={3}
              maxLength={4000}
              value={form.customerRequirements}
              onChange={(event) => edit({ ...form, customerRequirements: event.target.value })}
            />
          ) : (
            <p className="whitespace-pre-wrap text-sm">{data.customerRequirements || "-"}</p>
          )}
        </FieldScope>
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {ASSESSMENT_RISK_GROUPS.map((group) => (
            <div key={group} className="space-y-2 rounded-md border border-border p-3">
              <FieldScope>
                <Label>{t(`opportunities.assessment.risk.${group}`)}</Label>
                {editable ? (
                  <Select
                    value={form.risks[group].level ?? ""}
                    onValueChange={(value) => setRisk(group, { level: value as AssessmentRisk })}
                  >
                    <SelectTrigger>
                      <SelectValue placeholder="-" />
                    </SelectTrigger>
                    <SelectContent>
                      {ASSESSMENT_RISKS.map((level) => (
                        <SelectItem key={level} value={level}>
                          {t(`opportunities.assessment.risk.${level}`)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                ) : (
                  <p className="text-sm">{readOnlyLevel(data[group])}</p>
                )}
              </FieldScope>
              <FieldScope>
                <Label>{t("opportunities.assessment.field.riskNote")}</Label>
                {editable ? (
                  <Textarea
                    rows={2}
                    maxLength={1000}
                    value={form.risks[group].note}
                    onChange={(event) => setRisk(group, { note: event.target.value })}
                  />
                ) : (
                  <p className="whitespace-pre-wrap text-sm">{data[`${group}Note`] || "-"}</p>
                )}
              </FieldScope>
            </div>
          ))}
        </div>
        {editable && highWithoutNote && (
          <p role="alert" className="text-sm text-destructive">
            {t("opportunities.assessment.highNeedsNote")}
          </p>
        )}
      </section>

      {data.status === "Draft" && beforeGate && data.missing.length > 0 && (
        <InlineWarning
          message={t("opportunities.assessment.missing.title")}
          action={
            <ul className="w-full space-y-1" data-testid="opportunity-assessment-missing">
              {data.missing.map((item) => (
                <li key={item.code} className="flex flex-wrap items-center gap-2">
                  <span>{t(`opportunities.assessment.missing.${item.code}`)}</span>
                  {item.linkUrl && (
                    <Link to={item.linkUrl} className="font-medium underline">
                      {t("opportunities.assessment.missing.fix")}
                    </Link>
                  )}
                </li>
              ))}
            </ul>
          }
        />
      )}

      {data.steps.length > 0 && (
        <ol className="space-y-1 text-sm" data-testid="opportunity-assessment-steps">
          {data.steps.map((step, index) => (
            <li key={`${step.approverUserId}-${index}`} className="flex flex-wrap gap-x-2">
              <span className="font-medium">
                {groupNumber(index + 1)}. {stepRoleLabel(t, step, step.name)}
              </span>
              <span>{step.approverName}</span>
              <span className="text-muted-foreground">
                {step.state === "Approved"
                  ? t("opportunities.assessment.state.approved", {
                      date: formatDate(step.decidedAt, lang),
                    })
                  : step.state === "Current" && data.status === "PendingApproval"
                    ? t("opportunities.assessment.state.current")
                    : t("opportunities.assessment.state.waiting")}
              </span>
            </li>
          ))}
        </ol>
      )}
      <DelegatedDecisionHistory
        source="OpportunityAssessment"
        recordId={data.opportunityId}
        version={data.rowVersion}
      />

      <div className="flex flex-wrap gap-2">
        {editable && (
          <>
            <Button
              size="sm"
              variant="outline"
              disabled={busy || !dirty || highWithoutNote}
              onClick={() => void save()}
              data-testid="opportunity-assessment-save"
            >
              {busy && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("common.save")}
            </Button>
            <Button
              size="sm"
              disabled={busy || dirty || data.missing.length > 0 || !data.rowVersion}
              onClick={() => void openSubmit()}
              data-testid="opportunity-assessment-submit"
            >
              {t("opportunities.assessment.submit")}
            </Button>
            {dirty && (
              <span className="self-center text-xs text-muted-foreground">
                {t("opportunities.assessment.saveFirst")}
              </span>
            )}
          </>
        )}
        {myTurn && (
          <>
            <OnBehalfBadge name={decideOnBehalfOf} />
            <Button
              size="sm"
              disabled={busy}
              data-testid="opportunity-assessment-approve"
              onClick={async () => {
                const confirmed = await confirmAction(
                  t("opportunities.assessment.approveConfirm"),
                  {
                    destructive: false,
                    confirmLabel: approveLabel,
                  },
                );
                if (!confirmed) return;
                await run(
                  () =>
                    adminApi.decideOpportunityAssessment(data.opportunityId, "approve", {
                      rowVersion: data.rowVersion,
                    }),
                  "opportunities.assessment.decided",
                );
              }}
            >
              {approveLabel}
            </Button>
            <Button
              size="sm"
              variant="outline"
              disabled={busy}
              onClick={() => {
                setError("");
                setReason("");
                setDialog("return");
              }}
            >
              {t("opportunities.assessment.return")}
            </Button>
            {onLastStep && (
              <Button
                size="sm"
                variant="outline"
                className="text-destructive hover:text-destructive"
                disabled={busy}
                data-testid="opportunity-assessment-stop"
                onClick={() => {
                  setError("");
                  setReason("");
                  setLostReason("");
                  setDialog("stop");
                }}
              >
                {t("opportunities.assessment.stop")}
              </Button>
            )}
          </>
        )}
      </div>
      {error && !chain && !dialog && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}

      <Dialog open={chain !== null} onOpenChange={(open) => !open && !busy && setChain(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("opportunities.assessment.submit")}</DialogTitle>
            <DialogDescription>{t("opportunities.assessment.submitHint")}</DialogDescription>
          </DialogHeader>
          {chain && (
            <div className="space-y-4">
              {chain.steps.map((step, index) => {
                const role = stepRoleLabel(t, step, step.roleName);
                const n = new Set(chain.steps.slice(0, index + 1).map((s) => s.order)).size;
                const title = t("opportunities.assessment.stepTitle", { n, role });
                return (
                  <div key={`${step.order}-${index}`} className="space-y-1.5">
                    {step.everyoneApproves ? (
                      <>
                        <p className="text-sm font-medium">{title}</p>
                        <p className="text-sm text-muted-foreground">
                          {step.candidates.map((c) => c.name).join(", ") || "-"}
                        </p>
                      </>
                    ) : (
                      <>
                        <Label htmlFor={`opportunity-assessment-step-${index}`}>{title}</Label>
                        <SearchableSelect
                          id={`opportunity-assessment-step-${index}`}
                          ariaLabel={title}
                          value={approvers[index]?.toString() ?? null}
                          onChange={(value) =>
                            setApprovers((prev) =>
                              prev.map((id, other) => (other === index ? Number(value) : id)),
                            )
                          }
                          placeholder={t("opportunities.assessment.selectApprover")}
                          options={step.candidates
                            .filter(reachable)
                            .map((person) => personOption(person, t))}
                        />
                      </>
                    )}
                    {step.candidates.length === 0 && (
                      <p role="alert" className="text-sm text-destructive">
                        {t("opportunities.assessment.noCandidates", { role })}
                      </p>
                    )}
                  </div>
                );
              })}
              {noEmail.length > 0 && (
                <p role="alert" className="text-sm text-destructive">
                  {t(
                    everyoneMissingEmail
                      ? "contracts.review.noEmailBlocked"
                      : "contracts.review.noEmailHidden",
                    { names: noEmail.map((person) => person.name).join(", ") },
                  )}
                </p>
              )}
              {error && (
                <p role="alert" className="text-sm text-destructive">
                  {error}
                </p>
              )}
            </div>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setChain(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={busy || everyoneMissingEmail}
              onClick={() =>
                void run(
                  () =>
                    adminApi.submitOpportunityAssessment(data.opportunityId, {
                      approverUserIds: approvers.filter((id): id is number => id != null),
                      rowVersion: data.rowVersion,
                    }),
                  "opportunities.assessment.submitted",
                  () => setChain(null),
                )
              }
            >
              {busy && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("opportunities.assessment.submit")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={dialog !== null} onOpenChange={(open) => !open && !busy && setDialog(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(
                dialog === "stop"
                  ? "opportunities.assessment.stop"
                  : "opportunities.assessment.return",
              )}
            </DialogTitle>
            <DialogDescription>
              {t(
                dialog === "stop"
                  ? "opportunities.assessment.stopHint"
                  : "opportunities.assessment.returnHint",
              )}
            </DialogDescription>
          </DialogHeader>
          {dialog === "stop" && (
            <FieldScope>
              <Label>{t("opportunities.field.lostReason")}</Label>
              <Select value={lostReason} onValueChange={setLostReason}>
                <SelectTrigger>
                  <SelectValue placeholder="-" />
                </SelectTrigger>
                <SelectContent>
                  {lostReasons.map((option) => (
                    <SelectItem key={option.code} value={option.code}>
                      {option.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
          )}
          <FieldScope>
            <Label>
              {t(
                dialog === "stop"
                  ? "opportunities.field.lostNote"
                  : "opportunities.assessment.reason",
              )}
            </Label>
            <Textarea
              rows={3}
              maxLength={1000}
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />
          </FieldScope>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDialog(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              variant={dialog === "stop" ? "destructive" : "default"}
              disabled={busy || !reason.trim() || (dialog === "stop" && !lostReason)}
              onClick={() =>
                void run(
                  () =>
                    adminApi.decideOpportunityAssessment(
                      data.opportunityId,
                      dialog === "stop" ? "stop" : "return",
                      {
                        note: reason.trim(),
                        lostReasonCode: dialog === "stop" ? lostReason : undefined,
                        rowVersion: data.rowVersion,
                      },
                    ),
                  dialog === "stop"
                    ? "opportunities.assessment.stopped"
                    : "opportunities.assessment.returned",
                  () => setDialog(null),
                )
              }
            >
              {t(
                dialog === "stop"
                  ? "opportunities.assessment.stop"
                  : "opportunities.assessment.return",
              )}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
