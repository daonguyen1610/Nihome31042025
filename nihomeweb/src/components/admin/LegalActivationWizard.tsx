import { useUiError } from "@/hooks/useUiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useMemo, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { AlertTriangle, Check, ChevronLeft, ChevronRight, Loader2 } from "lucide-react";
import { adminApi, type ContractResponse, type LegalActivationPreview } from "@/services/adminApi";
import { isConcurrencyConflict } from "@/lib/apiError";
import { localizedName } from "@/lib/category";
import { useI18n } from "@/lib/i18n";
import { personOption } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import {
  checklistChanges,
  LEGAL_REASON_LIMIT,
  matchTemplates,
  needsTemplate,
  permitLocked,
  suggestedTemplate,
  tickedByDefault,
} from "./legalChecklistDefaults";
import LegalChecklistMatchFields from "./LegalChecklistMatchFields";
import { LegalPermitCatalogueDetails } from "./LegalPermitCatalogue";

type PermitDraft = LegalActivationPreview["permitTypes"][number] & {
  userTick?: boolean;
  issuingAgency: string;
  assigneeUserId: number;
  approverUserId: number;
  plannedStart: string;
  plannedEnd: string;
  predecessors: string[];
};

type Props = {
  contract?: ContractResponse;
  operationalProjectId?: number;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onActivated: () => Promise<void>;
};

const datePart = (value?: string | null) => value?.slice(0, 10) ?? "";
const today = () => new Date().toISOString().slice(0, 10);
const plusDays = (date: string, days: number) => {
  const value = new Date(`${date}T00:00:00Z`);
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
};
const isoDate = (value: string) => `${value}T00:00:00.000Z`;

export default function LegalActivationWizard({
  contract,
  operationalProjectId,
  open,
  onOpenChange,
  onActivated,
}: Props) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const [preview, setPreview] = useState<LegalActivationPreview | null>(null);
  const [step, setStep] = useState(0);
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [permitErrors, setPermitErrors] = useState<Record<string, string>>({});
  const [concurrency, setConcurrency] = useState(false);
  const [contractRowVersion, setContractRowVersion] = useState(contract?.rowVersion ?? "");
  const [leadUserId, setLeadUserId] = useState(0);
  const [packageStart, setPackageStart] = useState("");
  const [packageEnd, setPackageEnd] = useState("");
  const [drafts, setDrafts] = useState<PermitDraft[]>([]);
  const [pickedId, setPickedId] = useState<number>();
  const [match, setMatch] = useState<{
    projectTypeCode?: string | null;
    scaleBandCode?: string | null;
  }>({});
  const [changeReason, setChangeReason] = useState("");
  const matches = preview
    ? matchTemplates(preview.templates, match.projectTypeCode, match.scaleBandCode)
    : [];
  const template = preview ? suggestedTemplate(preview, pickedId, matches) : undefined;
  // Recompute defaults after a conflict without turning them into user choices.
  const permits = useMemo(
    () =>
      drafts.map((draft) => ({
        ...draft,
        selected: tickedByDefault(draft, template, !!preview?.existingWorkPackageId),
      })),
    [drafts, template, preview?.existingWorkPackageId],
  );
  const requiredCodes = useMemo(
    () =>
      new Set(
        template?.items.filter((item) => item.isRequired).map((item) => item.permitTypeCode) ?? [],
      ),
    [template],
  );

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    setLoading(true);
    setError(null);
    setPermitErrors({});
    setConcurrency(false);
    setStep(0);
    setPreview(null);
    setMatch({});
    setChangeReason("");
    const request = contract
      ? adminApi.getContractLegalActivationPreview(contract.id)
      : adminApi.getProjectLegalSetupPreview(operationalProjectId!);
    void request
      .then(({ data }) => {
        if (cancelled) return;
        const start =
          datePart(data.existingPlannedStart) || datePart(contract?.startDate) || today();
        const end =
          datePart(data.existingPlannedEnd) || datePart(contract?.endDate) || plusDays(start, 180);
        const lead = data.existingLegalLeadUserId ?? 0;
        setPreview(data);
        setContractRowVersion(contract?.rowVersion ?? "");
        setPickedId(undefined);
        setLeadUserId(lead);
        setPackageStart(start);
        setPackageEnd(end);
        setDrafts(
          data.permitTypes.map((permit) => ({
            ...permit,
            issuingAgency: "",
            assigneeUserId: 0,
            approverUserId: 0,
            plannedStart: start,
            plannedEnd: end,
            predecessors: [],
          })),
        );
      })
      .catch((reason) => {
        if (!cancelled) setError(uiError(reason));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [contract, operationalProjectId, open, uiError]);

  const selected = useMemo(
    () =>
      permits.filter(
        (permit) => permit.selected && (!permit.alreadyExists || permit.requiresSetup),
      ),
    [permits],
  );
  const hasConfiguredPermit = permits.some(
    (permit) => permit.alreadyExists && !permit.requiresSetup,
  );
  const changes = checklistChanges(
    permits,
    new Set(selected.map((permit) => permit.code)),
    preview?.appliedTemplate ? undefined : template,
    !!preview?.existingWorkPackageId,
  );
  const needsReason = changes.added.length > 0 || changes.removed.length > 0;
  const changeTemplate = (id?: number) => {
    setPickedId(id);
    setDrafts((current) => current.map((permit) => ({ ...permit, userTick: undefined })));
  };
  const memberName = (id: number) =>
    preview?.projectMembers.find((member) => member.userId === id)?.name ??
    t("legalTemplates.formerMember");
  const updatePermit = (code: string, patch: Partial<PermitDraft>) => {
    setDrafts((current) =>
      current.map((permit) => (permit.code === code ? { ...permit, ...patch } : permit)),
    );
    setPermitErrors((current) => {
      if (!current[code]) return current;
      const next = { ...current };
      delete next[code];
      return next;
    });
  };

  const validateStep = () => {
    if (!preview?.eligible) return t("contracts.legal.error.ineligible");
    if (step === 0 && needsTemplate(preview, template))
      return t(preview.templates?.length ? "legalTemplates.pick" : "legalTemplates.noneAvailable");
    if (step === 0 && selected.length === 0 && !hasConfiguredPermit)
      return t("contracts.legal.error.permitRequired");
    if (step === 1) {
      if (!leadUserId) return t("contracts.legal.error.leadRequired");
      if (!packageStart || !packageEnd || packageEnd < packageStart)
        return t("contracts.legal.error.packageDates");
      const nextPermitErrors: Record<string, string> = {};
      for (const permit of selected) {
        if (
          !preview.projectMembers.some((member) => member.userId === permit.assigneeUserId) ||
          !preview.projectMembers.some((member) => member.userId === permit.approverUserId)
        )
          nextPermitErrors[permit.code] = t("contracts.legal.error.assignmentRequired");
        else if (permit.assigneeUserId === permit.approverUserId)
          nextPermitErrors[permit.code] = t("contracts.legal.error.selfApproval");
        if (
          !permit.plannedStart ||
          !permit.plannedEnd ||
          permit.plannedEnd < permit.plannedStart ||
          permit.plannedStart < packageStart ||
          permit.plannedEnd > packageEnd
        )
          nextPermitErrors[permit.code] = t("contracts.legal.error.taskDates");
      }
      setPermitErrors(nextPermitErrors);
      const firstPermitError = Object.values(nextPermitErrors)[0];
      if (firstPermitError) return firstPermitError;
    }
    if (step === 2 && needsReason && !changeReason.trim())
      return t("legalTemplates.changeReasonRequired");
    setPermitErrors({});
    return null;
  };

  const next = () => {
    const message = validateStep();
    if (message) {
      setError(message);
      return;
    }
    setError(null);
    setStep((current) => Math.min(2, current + 1));
  };

  const reloadPreserving = async () => {
    setLoading(true);
    try {
      const { data } = contract
        ? await adminApi.getContractLegalActivationPreview(contract.id)
        : await adminApi.getProjectLegalSetupPreview(operationalProjectId!);
      if (contract)
        setContractRowVersion((await adminApi.getContract(contract.id)).data.rowVersion);
      setPreview(data);
      setDrafts((current) =>
        data.permitTypes.map((type) => {
          const previous = current.find((item) => item.code === type.code);
          return {
            ...type,
            userTick: previous?.userTick,
            issuingAgency: previous?.issuingAgency ?? "",
            assigneeUserId: previous?.assigneeUserId ?? 0,
            approverUserId: previous?.approverUserId ?? 0,
            plannedStart: previous?.plannedStart ?? packageStart,
            plannedEnd: previous?.plannedEnd ?? packageEnd,
            predecessors: previous?.predecessors ?? [],
          };
        }),
      );
      setConcurrency(false);
      setError(null);
      setStep(0);
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setLoading(false);
    }
  };

  const submit = async () => {
    setError(null);
    setConcurrency(false);
    const message = validateStep();
    if (message) {
      setError(message);
      return;
    }
    setSaving(true);
    try {
      const request = {
        templateId: template?.id,
        templateRowVersion: template?.rowVersion,
        workPackageRowVersion: preview?.workPackageRowVersion ?? undefined,
        changeReason: needsReason ? changeReason.trim() : undefined,
        legalLeadUserId: leadUserId,
        plannedStart: isoDate(packageStart),
        plannedEnd: isoDate(packageEnd),
        permits: selected.map((permit) => ({
          permitTypeCode: permit.code,
          issuingAgency: permit.issuingAgency.trim() || null,
          assigneeUserId: permit.assigneeUserId,
          approverUserId: permit.approverUserId,
          plannedStart: isoDate(permit.plannedStart),
          plannedEnd: isoDate(permit.plannedEnd),
          predecessorPermitTypeCodes: permit.predecessors,
        })),
      };
      if (contract)
        await adminApi.activateContractWithLegal(contract.id, {
          ...request,
          rowVersion: contractRowVersion,
        });
      else await adminApi.setupProjectLegal(operationalProjectId!, request);
      await onActivated();
      onOpenChange(false);
    } catch (reason) {
      setConcurrency(isConcurrencyConflict(reason));
      setError(uiError(reason));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog
      open={open}
      onOpenChange={(value) => {
        if (!saving) onOpenChange(value);
      }}
    >
      <DialogContent className="flex max-h-[92dvh] w-[calc(100vw-1rem)] max-w-6xl flex-col overflow-hidden p-0 sm:w-full">
        <DialogHeader className="border-b px-4 py-4 sm:px-6">
          <DialogTitle>{t(contract ? "contracts.legal.attach" : "permits.setupLegal")}</DialogTitle>
          <DialogDescription>
            {preview ? `${preview.projectCode} — ${preview.projectName}. ` : null}
            {t("contracts.legal.hint")}
          </DialogDescription>
          <ol className="grid grid-cols-3 gap-2 pt-2 text-xs">
            {["permits", "assignment", "review"].map((key, index) => (
              <li
                key={key}
                aria-current={index === step ? "step" : undefined}
                className={cn(
                  "border-b-2 pb-1",
                  index === step
                    ? "border-primary font-semibold text-foreground"
                    : index < step
                      ? "border-foreground/40 text-foreground"
                      : "border-border text-muted-foreground",
                )}
              >
                {groupNumber(index + 1)}. {t(`contracts.legal.step.${key}`)}
              </li>
            ))}
          </ol>
        </DialogHeader>

        <div className="min-h-0 flex-1 overflow-y-auto overflow-x-hidden px-4 py-4 sm:px-6">
          {loading ? (
            <div className="flex min-h-56 items-center justify-center">
              <Loader2 className="h-6 w-6 animate-spin" />
            </div>
          ) : null}
          {error ? (
            <div
              role="alert"
              className="mb-4 flex items-start gap-2 rounded-md border border-destructive/30 bg-destructive/10 p-3 text-sm text-destructive"
            >
              <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
              <span>{error}</span>
            </div>
          ) : null}
          {concurrency ? (
            <div className="mb-4 space-y-2 text-sm font-medium text-warning-strong">
              {t("contracts.legal.error.concurrency")}
              <Button
                type="button"
                variant="outline"
                disabled={loading || saving}
                onClick={() => void reloadPreserving()}
              >
                {t("legalTemplates.reload")}
              </Button>
            </div>
          ) : null}

          {!loading && preview && !preview.projectMembers.some((member) => member.canLeadLegal) ? (
            <div
              role="status"
              className="mb-4 rounded-md bg-warning-soft p-3 text-sm text-warning-strong"
            >
              {t("permits.setup.noLead")}{" "}
              <Link
                className="font-medium underline underline-offset-4"
                to={`/admin/operational-projects/${preview.operationalProjectId}`}
              >
                {t("permits.setup.openTeam")}
              </Link>
            </div>
          ) : null}

          {!loading && preview && !preview.eligible ? (
            <p
              role="status"
              className="mb-4 rounded-md bg-warning-soft p-3 text-sm text-warning-strong"
            >
              {t("permits.setup.notEligible")}
            </p>
          ) : null}
          {!loading && preview?.alreadyActivated ? (
            <p
              role="status"
              className="mb-4 rounded-md bg-success-soft p-3 text-sm text-success-strong"
            >
              {t("contracts.legal.attachedAlready")}
            </p>
          ) : null}

          {!loading && preview && step === 0 ? (
            <div className="space-y-2">
              {!preview.appliedTemplate ? (
                <LegalChecklistMatchFields
                  options={preview}
                  value={match}
                  onChange={(value) => {
                    setMatch(value);
                    if (pickedId === undefined) changeTemplate();
                  }}
                />
              ) : null}
              <Label htmlFor="legal-template-select">{t("legalTemplates.title")}</Label>
              <select
                id="legal-template-select"
                className="min-h-11 w-full rounded-md border border-input bg-card p-2 text-base md:text-sm"
                value={template?.id ?? 0}
                disabled={!!preview.appliedTemplate}
                onChange={(event) => changeTemplate(Number(event.target.value))}
              >
                <option value={0}>{t("legalTemplates.notApplied")}</option>
                {(preview.appliedTemplate
                  ? [preview.appliedTemplate]
                  : (preview.templates ?? [])
                ).map((item) => {
                  const name = localizedName({ ...item, nameEn: item.name }, lang);
                  return (
                    <option key={item.id} value={item.id}>
                      {!preview.appliedTemplate && matches.some((match) => match.id === item.id)
                        ? t("legalTemplates.suggestedName", { name })
                        : name}
                    </option>
                  );
                })}
              </select>
              {template ? (
                <p className="whitespace-pre-wrap text-sm text-muted-foreground">
                  {lang === "vi"
                    ? template.scopeVi
                    : lang === "zh"
                      ? template.scopeZh
                      : lang === "ja"
                        ? template.scopeJa
                        : template.scope}
                </p>
              ) : needsTemplate(preview, template) ? (
                <p className="text-sm text-warning-strong">
                  {t(
                    preview.templates?.length
                      ? "legalTemplates.pick"
                      : "legalTemplates.noneAvailable",
                  )}
                </p>
              ) : null}
              {preview.templateAppliedAt ? (
                <p className="text-xs text-muted-foreground">
                  {t("legalTemplates.appliedAt", {
                    time: formatDateTime(preview.templateAppliedAt),
                  })}
                </p>
              ) : null}
              {permits.map((permit) => (
                <label
                  key={permit.code}
                  data-testid={`legal-permit-${permit.code}`}
                  className="flex min-h-11 items-start gap-3 rounded-lg border p-3"
                >
                  <Checkbox
                    aria-label={permit.name}
                    checked={permit.selected || (permit.alreadyExists && !permit.requiresSetup)}
                    disabled={permitLocked(permit, requiredCodes.has(permit.code))}
                    onCheckedChange={(checked) =>
                      updatePermit(permit.code, { userTick: checked === true })
                    }
                  />
                  <span className="min-w-0 flex-1">
                    <span className="block break-words font-medium">{permit.name}</span>
                    <span className="text-xs text-muted-foreground">
                      {t(
                        requiredCodes.has(permit.code)
                          ? "legalTemplates.required"
                          : "legalTemplates.optional",
                      )}
                    </span>
                    <LegalPermitCatalogueDetails item={permit} />
                    {permit.alreadyExists && !permit.requiresSetup ? (
                      <span className="block text-xs text-success-strong">
                        {t("contracts.legal.existing")}
                      </span>
                    ) : null}
                  </span>
                </label>
              ))}
            </div>
          ) : null}

          {!loading && preview && step === 1 ? (
            <div className="space-y-5">
              <div className="grid gap-3 rounded-lg border p-3 sm:grid-cols-3">
                <Field label={t("contracts.legal.lead")}>
                  <MemberSelect
                    ariaLabel={t("contracts.legal.lead")}
                    disabled={
                      !!preview.existingWorkPackageId && !preview.appliedTemplate && !!template
                    }
                    value={leadUserId}
                    members={preview.projectMembers.filter((member) => member.canLeadLegal)}
                    onChange={setLeadUserId}
                  />
                </Field>
                <Field label={t("contracts.legal.start")}>
                  <Input
                    type="date"
                    disabled={
                      !!preview.existingWorkPackageId && !preview.appliedTemplate && !!template
                    }
                    value={packageStart}
                    onChange={(event) => setPackageStart(event.target.value)}
                  />
                </Field>
                <Field label={t("contracts.legal.end")}>
                  <Input
                    type="date"
                    disabled={
                      !!preview.existingWorkPackageId && !preview.appliedTemplate && !!template
                    }
                    value={packageEnd}
                    onChange={(event) => setPackageEnd(event.target.value)}
                  />
                </Field>
              </div>
              <div className="space-y-3">
                {selected.map((permit) => (
                  <PermitCard
                    key={permit.code}
                    permit={permit}
                    all={permits.filter(
                      (item) => item.selected || (item.alreadyExists && !item.requiresSetup),
                    )}
                    preview={preview}
                    update={updatePermit}
                    error={permitErrors[permit.code]}
                  />
                ))}
              </div>
            </div>
          ) : null}

          {!loading && preview && step === 2 ? (
            <div className="space-y-3">
              {needsReason ? (
                <div className="space-y-3 rounded-lg border p-3">
                  {(["added", "removed"] as const).map((kind) =>
                    changes[kind].length ? (
                      <div key={kind} className="text-sm">
                        <p className="font-medium">{t(`legalTemplates.changes.${kind}`)}</p>
                        <ul className="list-disc space-y-1 pl-5">
                          {changes[kind].map((permit) => (
                            <li key={permit.code}>{permit.name}</li>
                          ))}
                        </ul>
                      </div>
                    ) : null,
                  )}
                  <Field label={t("legalTemplates.changeReason")}>
                    <Textarea
                      data-testid="legal-change-reason"
                      required
                      maxLength={LEGAL_REASON_LIMIT}
                      disabled={saving}
                      value={changeReason}
                      onChange={(event) => setChangeReason(event.target.value)}
                    />
                  </Field>
                </div>
              ) : null}
              <Summary label={t("contracts.legal.lead")} value={memberName(leadUserId)} />
              <Summary
                label={t("contracts.legal.period")}
                value={`${formatDate(packageStart, lang)} → ${formatDate(packageEnd, lang)}`}
              />
              {selected.map((permit) => (
                <div key={permit.code} className="rounded-lg border p-3 text-sm">
                  <p className="font-medium">{permit.name}</p>
                  {permit.issuingAgency ? (
                    <p className="mt-1 text-muted-foreground">{permit.issuingAgency}</p>
                  ) : null}
                  <p className="mt-1 text-muted-foreground">
                    {memberName(permit.assigneeUserId)} → {memberName(permit.approverUserId)} ·{" "}
                    {formatDate(permit.plannedStart, lang)} → {formatDate(permit.plannedEnd, lang)}
                  </p>
                  {permit.predecessors.length > 0 ? (
                    <p className="mt-1 text-muted-foreground">
                      {t("contracts.legal.predecessor")}:{" "}
                      {permit.predecessors
                        .map((code) => permits.find((item) => item.code === code)?.name)
                        .filter(Boolean)
                        .join(", ")}
                    </p>
                  ) : null}
                </div>
              ))}
            </div>
          ) : null}
        </div>

        <DialogFooter className="sticky bottom-0 flex-row justify-between gap-2 border-t bg-background px-4 py-3 sm:px-6">
          <Button
            variant="outline"
            disabled={loading || saving || step === 0}
            onClick={() => {
              setError(null);
              setStep((current) => current - 1);
            }}
          >
            <ChevronLeft className="mr-1 h-4 w-4" />
            {t("common.back")}
          </Button>
          {step < 2 ? (
            <Button disabled={loading || !preview || preview.alreadyActivated} onClick={next}>
              {t("common.next")}
              <ChevronRight className="ml-1 h-4 w-4" />
            </Button>
          ) : (
            <Button
              data-testid="legal-activation-confirm"
              className="h-auto min-w-0 whitespace-normal"
              disabled={saving}
              onClick={() => void submit()}
            >
              {saving ? (
                <Loader2 className="mr-2 h-4 w-4 animate-spin" />
              ) : (
                <Check className="mr-2 h-4 w-4" />
              )}
              {t("contracts.legal.attachConfirm")}
            </Button>
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

function Summary({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-lg border p-3">
      <p className="text-xs text-muted-foreground">{label}</p>
      <p className="mt-1 font-medium">{value}</p>
    </div>
  );
}
function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <FieldScope className="space-y-1">
      <Label>{label}</Label>
      {children}
    </FieldScope>
  );
}
function MemberSelect({
  ariaLabel,
  disabled,
  value,
  members,
  onChange,
}: {
  ariaLabel: string;
  disabled?: boolean;
  value: number;
  members: LegalActivationPreview["projectMembers"];
  onChange: (id: number) => void;
}) {
  const { t } = useI18n();
  return (
    <SearchableSelect
      disabled={disabled}
      value={value ? String(value) : ""}
      onChange={(next) => onChange(Number(next))}
      ariaLabel={ariaLabel}
      placeholder={ariaLabel}
      options={members
        .filter(
          (member, index) => members.findIndex((item) => item.userId === member.userId) === index,
        )
        .map((member) => personOption(member, t))}
    />
  );
}
function Predecessors({
  permit,
  all,
  update,
}: {
  permit: PermitDraft;
  all: PermitDraft[];
  update: (code: string, patch: Partial<PermitDraft>) => void;
}) {
  return (
    <div className="flex max-h-24 flex-col gap-1 overflow-y-auto">
      {all
        .filter((item) => item.code !== permit.code)
        .map((item) => (
          <label key={item.code} className="flex items-center gap-2 text-sm">
            <Checkbox
              checked={permit.predecessors.includes(item.code)}
              onCheckedChange={(checked) =>
                update(permit.code, {
                  predecessors: checked
                    ? [...permit.predecessors, item.code]
                    : permit.predecessors.filter((code) => code !== item.code),
                })
              }
            />
            {item.name}
          </label>
        ))}
    </div>
  );
}
function PermitCard({
  permit,
  all,
  preview,
  update,
  error,
}: {
  permit: PermitDraft;
  all: PermitDraft[];
  preview: LegalActivationPreview;
  update: (code: string, patch: Partial<PermitDraft>) => void;
  error?: string;
}) {
  const { t } = useI18n();
  return (
    <div
      className={cn(
        "space-y-3 rounded-lg border p-3",
        error && "border-destructive/40 bg-destructive/5",
      )}
    >
      <p className="font-medium">{permit.name}</p>
      {error ? (
        <p role="alert" className="text-xs text-destructive">
          {error}
        </p>
      ) : null}
      <div className="grid gap-3 md:grid-cols-3">
        <Field label={t("contracts.legal.agency")}>
          <Input
            aria-label={t("a11yUi.issuingAgency")}
            value={permit.issuingAgency}
            maxLength={200}
            onChange={(event) => update(permit.code, { issuingAgency: event.target.value })}
          />
        </Field>
        <Field label={t("contracts.legal.assignee")}>
          <MemberSelect
            ariaLabel={t("contracts.legal.assignee")}
            value={permit.assigneeUserId}
            members={preview.projectMembers}
            onChange={(id) =>
              update(permit.code, {
                assigneeUserId: id,
                // A person cannot approve their own permit: clear it so it is picked again.
                approverUserId: permit.approverUserId === id ? 0 : permit.approverUserId,
              })
            }
          />
        </Field>
        <Field label={t("contracts.legal.approver")}>
          <MemberSelect
            ariaLabel={t("contracts.legal.approver")}
            value={permit.approverUserId}
            members={preview.projectMembers.filter(
              (member) => member.userId !== permit.assigneeUserId,
            )}
            onChange={(id) => update(permit.code, { approverUserId: id })}
          />
        </Field>
        <Field label={t("contracts.legal.start")}>
          <Input
            type="date"
            value={permit.plannedStart}
            onChange={(event) => update(permit.code, { plannedStart: event.target.value })}
          />
        </Field>
        <Field label={t("contracts.legal.end")}>
          <Input
            type="date"
            value={permit.plannedEnd}
            onChange={(event) => update(permit.code, { plannedEnd: event.target.value })}
          />
        </Field>
        {all.length > 1 ? (
          <div className="space-y-1">
            <p className="text-sm font-medium">{t("contracts.legal.predecessor")}</p>
            <Predecessors permit={permit} all={all} update={update} />
          </div>
        ) : null}
      </div>
    </div>
  );
}
