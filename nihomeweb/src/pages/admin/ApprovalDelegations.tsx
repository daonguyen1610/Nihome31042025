import { useCallback, useEffect, useState, type FormEvent } from "react";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { Link } from "react-router-dom";
import { ArrowLeft } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useConfirm } from "@/components/ui/confirmation";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { formatDate } from "@/lib/displaySettings";
import { extractApiError } from "@/lib/apiError";
import {
  approvalDelegationsApi,
  type ApprovalDelegation,
  type ApprovalDelegationList,
  type ApprovalDelegationStatus,
  type DelegationCandidate,
  type DelegationPerson,
} from "@/services/admin/approvalDelegationsApi";
import { InfoTip } from "@/components/ui/info-tip";
import { personOption } from "@/lib/people";
import { useAppSelector } from "@/store";

const STATUS_TONE: Record<ApprovalDelegationStatus, string> = {
  Active: STATUS_TONE_CLASSES.success,
  Upcoming: STATUS_TONE_CLASSES.info,
  Ended: STATUS_TONE_CLASSES.muted,
  Revoked: STATUS_TONE_CLASSES.muted,
};

const dateText = (value: string, lang: string) => formatDate(value, lang, { timeZone: "UTC" });

function CreateForm({ list, onCreated }: { list: ApprovalDelegationList; onCreated: () => void }) {
  const { t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const [delegators, setDelegators] = useState<DelegationPerson[]>([]);
  const [delegatorId, setDelegatorId] = useState<number | null>(null);
  const [candidates, setCandidates] = useState<DelegationCandidate[] | null>(null);
  const [delegateId, setDelegateId] = useState<number | null>(null);
  const [startDate, setStartDate] = useState(list.today);
  const [endDate, setEndDate] = useState(list.today);
  const [allSourcesChoice, setAllSources] = useState<boolean | null>(null);
  const [sources, setSources] = useState<string[]>([]);
  const [complaintSelected, setComplaintSelected] = useState(false);
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const approvalSources = list.sources.filter((source) => source !== "Complaint");
  const isSelfDelegation = delegatorId === null || delegatorId === currentUserId;
  const showComplaintGroup = isSelfDelegation
    ? has(ADMIN_PERMS.complaintsHandle)
    : delegators.some((person) => person.id === delegatorId && person.canHandleComplaints);
  const canSelectComplaint = showComplaintGroup && list.sources.includes("Complaint");
  const includesComplaint = canSelectComplaint && complaintSelected;
  const onlyHandlers =
    canSelectComplaint &&
    candidates?.some((person) => person.canHandleComplaints) &&
    !candidates.some((person) => person.canApprove);
  const allSources = allSourcesChoice ?? !onlyHandlers;
  const includesApprovals = allSources || sources.length > 0;
  const complaintOnly = includesComplaint && !includesApprovals;
  const eligibleCandidates = (candidates ?? []).filter(
    (person) =>
      (!includesApprovals || person.canApprove) &&
      (!includesComplaint || person.canHandleComplaints),
  );

  if (delegateId !== null && !eligibleCandidates.some((person) => person.id === delegateId)) {
    setDelegateId(null);
  }

  useEffect(() => {
    if (!canSelectComplaint) setComplaintSelected(false);
  }, [canSelectComplaint]);

  useEffect(() => {
    if (!list.canManageAll) return;
    approvalDelegationsApi
      .delegators()
      .then((response) => setDelegators(response.data))
      .catch(() => setDelegators([]));
  }, [list.canManageAll]);

  useEffect(() => {
    let ignore = false;
    setCandidates(null);
    setDelegateId(null);
    approvalDelegationsApi
      .candidates(delegatorId)
      .then((response) => {
        if (!ignore) setCandidates(response.data);
      })
      .catch((err) => {
        if (ignore) return;
        setCandidates([]);
        setError(extractApiError(err, t("delegation.loadError"), t));
      });
    return () => {
      ignore = true;
    };
  }, [delegatorId, t]);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!delegateId) {
      setError(t("delegation.validation.delegate"));
      return;
    }
    if (endDate < startDate) {
      setError(t("delegation.error.endBeforeStart"));
      return;
    }
    if (!reason.trim()) {
      setError(t("delegation.error.reasonRequired"));
      return;
    }
    if (!includesApprovals && !includesComplaint) {
      setError(t("delegation.validation.scopeRequired"));
      return;
    }
    const selectedSources = allSources ? (includesComplaint ? approvalSources : []) : sources;
    setBusy(true);
    setError(null);
    try {
      await approvalDelegationsApi.create({
        delegatorUserId: delegatorId,
        delegateUserId: delegateId,
        startDate,
        endDate,
        sources: includesComplaint ? [...selectedSources, "Complaint"] : selectedSources,
        reason: reason.trim(),
      });
      toast({ title: t("delegation.created") });
      setReason("");
      setDelegateId(null);
      onCreated();
    } catch (err) {
      setError(extractApiError(err, t("delegation.saveError"), t));
    } finally {
      setBusy(false);
    }
  };

  return (
    <form
      onSubmit={submit}
      className="space-y-4 rounded-lg border bg-card p-4"
      aria-labelledby="delegation-create-title"
    >
      <div>
        <h2 id="delegation-create-title" className="text-lg font-semibold flex items-center gap-2">
          {t("delegation.create.title")}
          {!complaintOnly && <InfoTip>{t("delegation.create.rightsHelp")}</InfoTip>}
        </h2>
      </div>
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        {list.canManageAll && (
          <div className="min-w-0 space-y-2 sm:col-span-2">
            <Label htmlFor="delegation-delegator">{t("delegation.field.delegator")}</Label>
            <SearchableSelect
              id="delegation-delegator"
              value={delegatorId ? String(delegatorId) : ""}
              onChange={(value) => {
                setDelegatorId(value ? Number(value) : null);
                setAllSources(null);
              }}
              options={delegators.map((person) => personOption(person, t))}
              placeholder={t("delegation.field.delegatorSelf")}
            />
            <p className="text-sm text-muted-foreground">{t("delegation.field.delegatorHelp")}</p>
          </div>
        )}
        <div className="min-w-0 space-y-2 sm:col-span-2">
          <Label htmlFor="delegation-delegate">
            {t("delegation.field.delegate")} <span aria-hidden="true">*</span>
          </Label>
          <SearchableSelect
            id="delegation-delegate"
            data-testid="delegation-delegate"
            value={delegateId ? String(delegateId) : ""}
            onChange={(value) => setDelegateId(value ? Number(value) : null)}
            options={eligibleCandidates.map((person) => personOption(person, t))}
            loading={candidates === null}
            emptyText={t("delegation.field.noEligibleRecipient")}
            placeholder={t(
              complaintOnly
                ? "delegation.field.complaintDelegatePick"
                : "delegation.field.delegatePick",
            )}
            aria-describedby="delegation-delegate-help"
            required
          />
          <p id="delegation-delegate-help" className="text-sm text-muted-foreground">
            {t(
              complaintOnly
                ? "delegation.field.complaintDelegateHelp"
                : "delegation.field.delegateRightsHelp",
            )}
          </p>
        </div>
        <div className="min-w-0 space-y-2">
          <Label htmlFor="delegation-start">
            {t("delegation.field.startDate")} <span aria-hidden="true">*</span>
          </Label>
          <Input
            id="delegation-start"
            type="date"
            min={list.today}
            value={startDate}
            required
            onChange={(event) => setStartDate(event.target.value)}
          />
        </div>
        <div className="min-w-0 space-y-2">
          <Label htmlFor="delegation-end">
            {t("delegation.field.endDate")} <span aria-hidden="true">*</span>
          </Label>
          <Input
            id="delegation-end"
            type="date"
            min={startDate}
            value={endDate}
            required
            onChange={(event) => setEndDate(event.target.value)}
          />
          <p className="text-sm text-muted-foreground">{t("delegation.field.datesHelp")}</p>
        </div>
      </div>
      <fieldset className="min-w-0 space-y-2">
        <legend className="text-sm font-medium">{t("delegation.field.scope")}</legend>
        <label className="flex items-center gap-2 text-sm">
          <Checkbox
            aria-label={t("delegation.field.scopeAll")}
            checked={allSources}
            onCheckedChange={(checked) => setAllSources(checked === true)}
          />
          {t("delegation.field.scopeAll")}
        </label>
        {!allSources && (
          <div className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">
            {approvalSources.map((source) => (
              <label key={source} className="flex items-center gap-2 text-sm">
                <Checkbox
                  aria-label={t(`myWork.approvals.source.${source}`)}
                  checked={sources.includes(source)}
                  onCheckedChange={(checked) =>
                    setSources((current) =>
                      checked === true
                        ? [...current, source]
                        : current.filter((item) => item !== source),
                    )
                  }
                />
                {t(`myWork.approvals.source.${source}`)}
              </label>
            ))}
          </div>
        )}
      </fieldset>
      {showComplaintGroup && (
        <fieldset className="min-w-0 space-y-2">
          <legend className="text-sm font-medium">{t("complaints.title")}</legend>
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              aria-label={t("myWork.approvals.source.Complaint")}
              aria-describedby="delegation-complaint-help"
              checked={includesComplaint}
              disabled={!canSelectComplaint}
              onCheckedChange={(checked) => setComplaintSelected(checked === true)}
            />
            {t("myWork.approvals.source.Complaint")}
          </label>
          <p id="delegation-complaint-help" className="text-sm text-muted-foreground">
            {t("delegation.field.complaintPermissionHint")}
          </p>
        </fieldset>
      )}
      <div className="space-y-2">
        <Label htmlFor="delegation-reason">
          {t("delegation.field.reason")} <span aria-hidden="true">*</span>
        </Label>
        <Textarea
          id="delegation-reason"
          value={reason}
          maxLength={500}
          required
          placeholder={t("delegation.field.reasonPlaceholder")}
          onChange={(event) => setReason(event.target.value)}
        />
      </div>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <Button type="submit" disabled={busy}>
        {t("delegation.create.submit")}
      </Button>
    </form>
  );
}

function DelegationRow({
  item,
  optionSources,
  onRevoke,
}: {
  item: ApprovalDelegation;
  optionSources: string[];
  onRevoke: (item: ApprovalDelegation) => void;
}) {
  const { t, lang } = useI18n();
  const complaintOnly = item.sources.length === 1 && item.sources[0] === "Complaint";
  const approvalSources = optionSources.filter((source) => source !== "Complaint");
  const allApprovalsAndComplaint =
    item.sources.includes("Complaint") &&
    approvalSources.length > 0 &&
    approvalSources.every((source) => item.sources.includes(source));
  return (
    <li className="space-y-1 py-3" data-testid={`delegation-${item.id}`}>
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-medium">
          {t(complaintOnly ? "delegation.row.complaintTitle" : "delegation.row.title", {
            delegator: item.delegatorName,
            delegate: item.delegateName,
          })}
        </span>
        <Badge variant="outline" className={STATUS_TONE[item.status]}>
          {t(`delegation.status.${item.status}`)}
        </Badge>
        {item.canRevoke && (
          <Button
            type="button"
            variant="ghost"
            size="sm"
            className="ml-auto text-destructive"
            onClick={() => onRevoke(item)}
          >
            {t("delegation.revoke")}
          </Button>
        )}
      </div>
      <p className="text-sm text-muted-foreground">
        {t("delegation.row.dates", {
          start: dateText(item.startDate, lang),
          end: dateText(item.endDate, lang),
        })}
        {" · "}
        {item.sources.length === 0
          ? t("delegation.field.scopeAll")
          : allApprovalsAndComplaint
            ? [t("delegation.field.scopeAll"), t("myWork.approvals.source.Complaint")].join(", ")
            : item.sources.map((source) => t(`myWork.approvals.source.${source}`)).join(", ")}
      </p>
      <p className="text-sm text-muted-foreground">
        {t("delegation.row.reason", { reason: item.reason })}
        {item.revokedByName && ` · ${t("delegation.row.revokedBy", { name: item.revokedByName })}`}
      </p>
      {item.uses.length > 0 && (
        <ul className="text-sm text-muted-foreground">
          {item.uses.map((use) => {
            const isComplaint = use.source === "Complaint";
            const recordLabel = use.recordCode ?? use.recordTitle;
            return (
              <li key={`${use.source}-${use.recordId}-${use.decidedAt}`}>
                {t(isComplaint ? "complaints.handledOnBehalf" : "delegation.decidedOnBehalf", {
                  delegate: item.delegateName,
                  delegator: item.delegatorName,
                })}
                {isComplaint ? " · " : ": "}
                {t(`delegation.action.${use.action}`)}
                {!isComplaint && ` ${t(`myWork.approvals.source.${use.source}`)}`}
                {(use.linkUrl || recordLabel) && (isComplaint ? " · " : " ")}
                {use.linkUrl ? (
                  <Link
                    to={use.linkUrl}
                    className="text-primary underline-offset-2 hover:underline"
                  >
                    {recordLabel ?? t("delegation.history.title")}
                  </Link>
                ) : (
                  recordLabel
                )}
                {use.recordCode && use.recordTitle ? ` · ${use.recordTitle}` : ""} ·{" "}
                {formatDate(use.decidedAt, lang)}
              </li>
            );
          })}
        </ul>
      )}
    </li>
  );
}

/** Ủy quyền duyệt: create, list and revoke time-limited approval delegations. */
export default function ApprovalDelegations() {
  const { t } = useI18n();
  const { toast } = useToast();
  const confirm = useConfirm();
  const [list, setList] = useState<ApprovalDelegationList | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    setError(null);
    approvalDelegationsApi
      .list()
      .then((response) => setList(response.data))
      .catch((err) => setError(extractApiError(err, t("delegation.loadError"), t)));
  }, [t]);
  useEffect(load, [load]);

  const revoke = async (item: ApprovalDelegation) => {
    const ok = await confirm(
      t("delegation.revokeConfirm", { delegate: item.delegateName, delegator: item.delegatorName }),
      { destructive: true, confirmLabel: t("delegation.revoke") },
    );
    if (!ok) return;
    try {
      await approvalDelegationsApi.revoke(item.id);
      toast({ title: t("delegation.revoked") });
      load();
    } catch (err) {
      toast({
        title: extractApiError(err, t("delegation.saveError"), t),
        variant: "destructive",
      });
    }
  };

  return (
    <AdminLayout>
      <div className="space-y-5">
        <Button asChild variant="ghost" size="sm" className="-ml-3 w-fit">
          <Link to="/admin/my-work">
            <ArrowLeft className="mr-2 h-4 w-4" aria-hidden="true" />
            {t("myWork.title")}
          </Link>
        </Button>
        <PageHeader
          title={t("delegation.title")}
          count={list?.items.length}
          description={t("delegation.intro")}
        />
        {error && !list ? (
          <PageError message={error} onRetry={load} />
        ) : !list ? (
          <PageLoading />
        ) : (
          <>
            <CreateForm list={list} onCreated={load} />
            <section className="rounded-lg border bg-card p-4" aria-labelledby="delegation-list">
              <h2 id="delegation-list" className="text-lg font-semibold">
                {list.canManageAll ? t("delegation.list.all") : t("delegation.list.mine")}
              </h2>
              {list.items.length === 0 ? (
                <PageEmpty message={t("delegation.list.empty")} />
              ) : (
                <ul className="divide-y">
                  {list.items.map((item) => (
                    <DelegationRow
                      key={item.id}
                      item={item}
                      optionSources={list.sources}
                      onRevoke={revoke}
                    />
                  ))}
                </ul>
              )}
              {list.hasMore && (
                <p className="mt-2 text-sm text-muted-foreground">
                  {t("delegation.list.hasMore", { count: list.items.length })}
                </p>
              )}
            </section>
          </>
        )}
      </div>
    </AdminLayout>
  );
}
