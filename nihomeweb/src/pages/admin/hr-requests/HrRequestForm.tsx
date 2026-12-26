import { focusFormField } from "@/lib/formFocus";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useEffect, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { personOption } from "@/lib/people";
import { useAppSelector } from "@/store";
import {
  HR_RECRUIT_REASONS,
  HR_WORKING_TIMES,
  hrRequestsApi,
  type HrRequestDetail,
  type HrRequestInput,
  type HrRequestType,
} from "@/services/admin/hrRequestsApi";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";
import { adminApi } from "@/services/adminApi";

import { LeaveCalendar } from "./LeaveCalendar";
import { isCalendarDate } from "./leaveCalendarDates";

type Colleague = Awaited<ReturnType<typeof adminApi.getPeopleDirectory>>["data"]["items"][number];

const emptyFields = {
  reason: "",
  leaveFrom: "",
  leaveTo: "",
  lastWorkingDate: "",
  handoverUserId: "",
  position: "",
  quantity: "1",
  recruitReason: "",
  workingTime: "",
  neededBy: "",
  requirements: "",
};

const fieldsOf = (request: HrRequestDetail | null) =>
  request
    ? {
        reason: request.reason,
        leaveFrom: request.leaveFrom ?? "",
        leaveTo: request.leaveTo ?? "",
        lastWorkingDate: request.lastWorkingDate ?? "",
        handoverUserId: request.handoverUserId ? String(request.handoverUserId) : "",
        position: request.position ?? "",
        quantity: String(request.quantity ?? 1),
        recruitReason: request.recruitReason ?? "",
        workingTime: request.workingTime ?? "",
        neededBy: request.neededBy ?? "",
        requirements: request.requirements ?? "",
      }
    : emptyFields;

/** A new request, or a returned one being sent again. Sending always picks the approvers anew. */
export function HrRequestForm({
  types,
  returned,
  onClose,
  onSaved,
}: {
  types: HrRequestType[];
  returned: HrRequestDetail | null;
  onClose: () => void;
  onSaved: (saved: HrRequestDetail) => void;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const [type, setType] = useState<HrRequestType>(returned?.type ?? types[0]);
  const [fields, setFields] = useState(() => fieldsOf(returned));
  const [calendarMonth, setCalendarMonth] = useState(() => returned?.leaveFrom ?? todayIsoDate());
  const [chain, setChain] = useState<QuoteApprovalChainStep[] | null>(null);
  const [picks, setPicks] = useState<Record<number, number>>({});
  const [colleagues, setColleagues] = useState<Colleague[]>([]);
  const [invalidField, setInvalidField] = useState<"handover" | number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [needsDelegation, setNeedsDelegation] = useState(false);
  const [busy, setBusy] = useState(false);
  const today = todayIsoDate();

  const set = (name: keyof typeof emptyFields, value: string) => {
    setFields((current) => ({ ...current, [name]: value }));
    if ((name === "leaveFrom" || name === "leaveTo") && isCalendarDate(value)) {
      setCalendarMonth(value);
    }
  };

  const pickLeaveDay = (day: string) =>
    setFields((current) =>
      current.leaveFrom && !current.leaveTo && day >= current.leaveFrom
        ? { ...current, leaveTo: day }
        : { ...current, leaveFrom: day, leaveTo: "" },
    );

  useEffect(() => {
    let ignore = false;
    setChain(null);
    setPicks({});
    hrRequestsApi
      .chain(type)
      .then((response) => {
        if (!ignore) setChain(response.data);
      })
      .catch((err) => {
        if (ignore) return;
        setChain([]);
        setError(extractApiError(err, t("hrRequests.loadError"), t));
      });
    return () => {
      ignore = true;
    };
  }, [type, t]);

  useEffect(() => {
    adminApi
      .getPeopleDirectory()
      .then((response) => setColleagues(response.data.items))
      .catch((err) => setError(extractApiError(err, t("hrRequests.loadError"), t)));
  }, [t]);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (busy || !chain?.length) return;
    setError(null);
    setNeedsDelegation(false);
    if (type === "Leave" && !fields.handoverUserId) {
      setInvalidField("handover");
      focusFormField("hr-handover");
      return;
    }
    const missing = chain.find((step) => !picks[step.order]);
    if (missing) {
      // Without a candidate there is no control to focus, so say which step is stuck by the buttons.
      if (!missing.candidates.length)
        setError(`${missing.name}: ${t("hrRequests.form.noApprover")}`);
      setInvalidField(missing.order);
      focusFormField(`hr-approver-${missing.order}`);
      return;
    }
    const body: HrRequestInput = {
      type,
      reason: fields.reason,
      approverUserIds: chain.map((step) => picks[step.order]),
      ...(type === "Leave" && {
        leaveFrom: fields.leaveFrom || null,
        leaveTo: fields.leaveTo || null,
        handoverUserId: Number(fields.handoverUserId),
      }),
      ...(type === "Resignation" && { lastWorkingDate: fields.lastWorkingDate || null }),
      ...(type === "Recruitment" && {
        position: fields.position,
        quantity: Number(fields.quantity),
        recruitReason: fields.recruitReason || null,
        workingTime: fields.workingTime || null,
        neededBy: fields.neededBy || null,
        requirements: fields.requirements,
      }),
    };
    setInvalidField(null);
    setBusy(true);
    try {
      const response = returned
        ? await hrRequestsApi.resubmit(returned.id, { ...body, rowVersion: returned.rowVersion })
        : await hrRequestsApi.create(body);
      toast({ title: t("hrRequests.toast.sent", { code: response.data.code }) });
      onSaved(response.data);
    } catch (err) {
      const code = (err as { response?: { data?: { code?: string } } }).response?.data?.code;
      setNeedsDelegation(code === "HR_LEAVE_DELEGATION_REQUIRED");
      setError(extractApiError(err, t("hrRequests.saveError"), t));
    } finally {
      setBusy(false);
    }
  };

  const textField = (
    name: keyof typeof emptyFields,
    label: string,
    props: React.ComponentProps<typeof Input>,
  ) => (
    <div className="min-w-0 space-y-2">
      <Label htmlFor={`hr-${name}`}>{label} *</Label>
      <Input
        id={`hr-${name}`}
        value={fields[name]}
        onChange={(event) => set(name, event.target.value)}
        required
        {...props}
      />
    </div>
  );

  const choice = (
    name: "recruitReason" | "workingTime",
    label: string,
    values: readonly string[],
  ) => (
    <div className="min-w-0 space-y-2">
      <Label htmlFor={`hr-${name}`}>{label} *</Label>
      <SearchableSelect
        id={`hr-${name}`}
        value={fields[name]}
        onChange={(value) => set(name, value)}
        options={values.map((value) => ({ value, label: t(`hrRequests.${name}.${value}`) }))}
        placeholder={t("hrRequests.form.choose")}
        required
      />
    </div>
  );

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && onClose()}>
      <DialogContent className="flex flex-col overflow-hidden sm:max-w-2xl">
        <DialogHeader className="shrink-0 pr-8 text-left">
          <DialogTitle>
            {returned ? t("hrRequests.form.resubmitTitle") : t("hrRequests.create")}
          </DialogTitle>
          <DialogDescription>{t("hrRequests.form.hint")}</DialogDescription>
        </DialogHeader>
        <form className="flex min-h-0 flex-col gap-4" onSubmit={submit}>
          <div className="-mx-1 min-h-0 min-w-0 space-y-4 overflow-y-auto overflow-x-hidden overscroll-contain p-1 [overflow-wrap:anywhere]">
            {!returned && (
              <div className="space-y-2">
                <Label htmlFor="hr-type">{t("hrRequests.field.type")} *</Label>
                <SearchableSelect
                  id="hr-type"
                  value={type}
                  onChange={(value) => value && setType(value as HrRequestType)}
                  options={types.map((value) => ({ value, label: t(`hrRequests.type.${value}`) }))}
                />
              </div>
            )}
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              {type === "Leave" && (
                <>
                  {textField("leaveFrom", t("hrRequests.field.leaveFrom"), {
                    type: "date",
                    min: today,
                  })}
                  {textField("leaveTo", t("hrRequests.field.leaveTo"), {
                    type: "date",
                    min: fields.leaveFrom || today,
                  })}
                  <div className="min-w-0 sm:col-span-2">
                    <LeaveCalendar
                      month={calendarMonth}
                      onMonthChange={setCalendarMonth}
                      picker={{
                        from: fields.leaveFrom,
                        to: fields.leaveTo,
                        onSelect: pickLeaveDay,
                      }}
                    />
                  </div>
                  <div className="min-w-0 space-y-2 sm:col-span-2" data-form-field="hr-handover">
                    <Label htmlFor="hr-handover">{t("hrRequests.field.cover")} *</Label>
                    <SearchableSelect
                      id="hr-handover"
                      value={fields.handoverUserId}
                      onChange={(value) => {
                        if (invalidField === "handover") setInvalidField(null);
                        set("handoverUserId", value);
                      }}
                      aria-invalid={invalidField === "handover" || undefined}
                      aria-describedby={
                        invalidField === "handover" ? "hr-handover-error" : undefined
                      }
                      options={colleagues
                        .filter((person) => person.isActive && person.id !== currentUserId)
                        .map((person) => personOption(person, t))}
                      placeholder={t("hrRequests.form.choose")}
                      required
                    />
                    {invalidField === "handover" && (
                      <AdminFieldError
                        id="hr-handover-error"
                        message={t("hrRequests.error.handoverRequired")}
                      />
                    )}
                  </div>
                </>
              )}
              {type === "Resignation" &&
                textField("lastWorkingDate", t("hrRequests.field.lastWorkingDate"), {
                  type: "date",
                  min: today,
                })}
              {type === "Recruitment" && (
                <>
                  {textField("position", t("hrRequests.field.position"), { maxLength: 200 })}
                  {textField("quantity", t("hrRequests.field.quantity"), {
                    type: "number",
                    min: 1,
                    max: 999,
                  })}
                  {choice("recruitReason", t("hrRequests.field.recruitReason"), HR_RECRUIT_REASONS)}
                  {choice("workingTime", t("hrRequests.field.workingTime"), HR_WORKING_TIMES)}
                  {textField("neededBy", t("hrRequests.field.neededBy"), {
                    type: "date",
                    min: today,
                  })}
                  <div className="min-w-0 space-y-2 sm:col-span-2">
                    <Label htmlFor="hr-requirements">{t("hrRequests.field.requirements")} *</Label>
                    <Textarea
                      id="hr-requirements"
                      value={fields.requirements}
                      onChange={(event) => set("requirements", event.target.value)}
                      maxLength={4000}
                      required
                    />
                  </div>
                </>
              )}
            </div>
            <div className="space-y-2">
              <Label htmlFor="hr-reason">{t("hrRequests.field.reason")} *</Label>
              <Textarea
                id="hr-reason"
                value={fields.reason}
                onChange={(event) => set("reason", event.target.value)}
                maxLength={2000}
                required
              />
            </div>
            {chain?.map((step) => (
              <div
                className="space-y-2"
                key={step.order}
                data-form-field={`hr-approver-${step.order}`}
              >
                <Label htmlFor={`hr-approver-${step.order}`}>{step.name} *</Label>
                {step.candidates.length ? (
                  <SearchableSelect
                    id={`hr-approver-${step.order}`}
                    value={String(picks[step.order] ?? "")}
                    onChange={(value) => {
                      if (invalidField === step.order) setInvalidField(null);
                      setPicks((current) => ({ ...current, [step.order]: Number(value) }));
                    }}
                    aria-invalid={invalidField === step.order || undefined}
                    aria-describedby={
                      invalidField === step.order ? `hr-approver-${step.order}-error` : undefined
                    }
                    options={step.candidates.map((person) => personOption(person, t))}
                    placeholder={t("hrRequests.form.chooseApprover")}
                    required
                  />
                ) : (
                  <p className="text-sm text-destructive">{t("hrRequests.form.noApprover")}</p>
                )}
                {invalidField === step.order && step.candidates.length > 0 && (
                  <AdminFieldError
                    id={`hr-approver-${step.order}-error`}
                    message={t("hrRequests.form.pickApprovers")}
                  />
                )}
              </div>
            ))}
          </div>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
          {needsDelegation && (
            <Link className="text-sm text-primary underline" to="/admin/approval-delegations">
              {t("hrRequests.form.createDelegation")}
            </Link>
          )}
          <AdminFormFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy || !chain?.length}>
              {t("hrRequests.form.send")}
            </Button>
          </AdminFormFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
