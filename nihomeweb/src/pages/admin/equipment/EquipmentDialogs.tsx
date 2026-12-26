import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useState, type FormEvent, type ReactNode } from "react";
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
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  EQUIPMENT_KINDS,
  type EquipmentDetail,
  type EquipmentFields,
  type EquipmentKind,
  type EquipmentPerson,
  type EquipmentProjectOption,
  type EquipmentRequestKind,
  type EquipmentTransfer,
} from "@/services/equipmentApi";

const selectClass =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:h-11";

/** The warehouse is a place with no project, so it gets a value of its own in the pickers. */
const COMPANY = "company";

export interface DialogState {
  busy: boolean;
  error: string | null;
  onClose: () => void;
}

function DialogShell({
  title,
  description,
  error,
  busy,
  submitLabel,
  canSubmit = true,
  destructive,
  closeLabel,
  onClose,
  onSubmit,
  children,
}: DialogState & {
  title: string;
  description?: string;
  submitLabel: string;
  canSubmit?: boolean;
  destructive?: boolean;
  closeLabel?: string;
  onSubmit: () => void;
  children?: ReactNode;
}) {
  const { t } = useI18n();
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!busy && canSubmit) onSubmit();
  };
  return (
    // A failed save keeps the dialog and what was typed; it closes only when the server confirms.
    <Dialog open onOpenChange={(open) => (open || busy ? null : onClose())}>
      <DialogContent className="flex flex-col overflow-hidden">
        <form onSubmit={submit} className="flex min-h-0 flex-col gap-4">
          {/* A question with no fields has nothing between header and footer, so one divider is enough. */}
          <DialogHeader
            className={
              children ? "shrink-0 pr-8 text-left" : "shrink-0 border-b-0 pb-0 pr-8 text-left"
            }
          >
            <DialogTitle>{title}</DialogTitle>
            <DialogDescription className={description ? undefined : "sr-only"}>
              {description ?? title}
            </DialogDescription>
          </DialogHeader>
          <div className="-mx-1 min-h-0 min-w-0 space-y-4 overflow-y-auto overflow-x-hidden overscroll-contain p-1 [overflow-wrap:anywhere]">
            {children}
            {error ? (
              <p role="alert" className="text-sm text-danger-strong">
                {error}
              </p>
            ) : null}
          </div>
          <AdminFormFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={busy}>
              {closeLabel ?? t("common.cancel")}
            </Button>
            <Button
              type="submit"
              variant={destructive ? "destructive" : "default"}
              disabled={busy || !canSubmit}
            >
              {submitLabel}
            </Button>
          </AdminFormFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function Field({
  id,
  label,
  required,
  hint,
  children,
}: {
  id: string;
  label: string;
  required?: boolean;
  hint?: string;
  children: ReactNode;
}) {
  return (
    <div className="space-y-1">
      <Label htmlFor={id}>
        {label}
        {required ? " *" : ""}
      </Label>
      {children}
      {hint ? <p className="text-xs text-muted-foreground">{hint}</p> : null}
    </div>
  );
}

const personOption = (person: EquipmentPerson, t: (key: string) => string) => ({
  value: String(person.userId),
  label: person.name,
  hint: person.roleLabelKey ? t(person.roleLabelKey) : (person.roleName ?? undefined),
});

/** Register a machine, or edit its history card. The place changes only through a transfer, so editing never shows it. */
export function EquipmentFormDialog({
  detail,
  places,
  holders,
  onSubmit,
  ...state
}: DialogState & {
  detail: EquipmentDetail | null;
  places: EquipmentProjectOption[];
  holders: EquipmentPerson[];
  onSubmit: (fields: EquipmentFields, projectId: number | null) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [code, setCode] = useState(detail?.item.code ?? "");
  const [name, setName] = useState(detail?.item.name ?? "");
  const [kind, setKind] = useState<EquipmentKind>(detail?.item.kind ?? "Machinery");
  const [serial, setSerial] = useState(detail?.item.serialNumber ?? "");
  const [purchasedOn, setPurchasedOn] = useState(detail?.purchasedOn ?? "");
  const [condition, setCondition] = useState(detail?.condition ?? "");
  // Nobody is preselected: the person who registers the machine picks who holds it.
  const [holder, setHolder] = useState(detail ? String(detail.item.holderUserId) : "");
  const [place, setPlace] = useState(COMPANY);
  const [cycle, setCycle] = useState(detail?.serviceCycleMonths?.toString() ?? "");
  const [nextDue, setNextDue] = useState(detail?.item.nextServiceDueOn ?? "");
  const scheduleComplete = (cycle === "") === (nextDue === "");
  const placeOptions = [
    { value: COMPANY, label: t("equipment.place.company") },
    ...places.map((x) => ({ value: String(x.id), label: `${x.code} · ${x.name}` })),
  ];
  return (
    <DialogShell
      {...state}
      title={detail ? t("equipment.form.editTitle") : t("equipment.form.createTitle")}
      submitLabel={detail ? t("common.save") : t("equipment.form.create")}
      canSubmit={Boolean(code.trim() && name.trim() && holder && scheduleComplete)}
      onSubmit={() =>
        void onSubmit(
          {
            code,
            name,
            kind,
            serialNumber: serial.trim() || null,
            purchasedOn: purchasedOn || null,
            condition: condition.trim() || null,
            holderUserId: Number(holder),
            serviceCycleMonths: cycle === "" ? null : Number(cycle),
            nextServiceDueOn: nextDue || null,
          },
          place === COMPANY ? null : Number(place),
        )
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <Field
          id="equipment-code"
          label={t("equipment.field.code")}
          required
          hint={t("equipment.form.codeHint")}
        >
          <Input
            id="equipment-code"
            value={code}
            maxLength={30}
            onChange={(event) => setCode(event.target.value)}
          />
        </Field>
        <Field id="equipment-kind" label={t("equipment.field.kind")} required>
          <select
            id="equipment-kind"
            className={selectClass}
            value={kind}
            onChange={(event) => setKind(event.target.value as EquipmentKind)}
          >
            {EQUIPMENT_KINDS.map((value) => (
              <option key={value} value={value}>
                {t(`equipment.kind.${value}`)}
              </option>
            ))}
          </select>
        </Field>
      </div>
      <Field id="equipment-name" label={t("equipment.field.name")} required>
        <Input
          id="equipment-name"
          value={name}
          maxLength={200}
          onChange={(event) => setName(event.target.value)}
        />
      </Field>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field id="equipment-serial" label={t("equipment.field.serial")}>
          <Input
            id="equipment-serial"
            value={serial}
            maxLength={100}
            onChange={(event) => setSerial(event.target.value)}
          />
        </Field>
        <Field id="equipment-purchased" label={t("equipment.field.purchasedOn")}>
          <Input
            id="equipment-purchased"
            type="date"
            max={todayIsoDate()}
            value={purchasedOn}
            onChange={(event) => setPurchasedOn(event.target.value)}
          />
        </Field>
      </div>
      {detail ? null : (
        <Field id="equipment-place" label={t("equipment.field.place")} required>
          <SearchableSelect
            id="equipment-place"
            value={place}
            onChange={setPlace}
            options={placeOptions}
            ariaLabel={t("equipment.field.place")}
          />
        </Field>
      )}
      <Field id="equipment-holder" label={t("equipment.field.holder")} required>
        <SearchableSelect
          id="equipment-holder"
          value={holder}
          onChange={setHolder}
          options={holders.map((person) => personOption(person, t))}
          placeholder={t("equipment.pickPerson")}
          ariaLabel={t("equipment.field.holder")}
        />
      </Field>
      <Field id="equipment-condition" label={t("equipment.field.condition")}>
        <Textarea
          id="equipment-condition"
          rows={2}
          maxLength={500}
          value={condition}
          onChange={(event) => setCondition(event.target.value)}
        />
      </Field>
      <div className="grid gap-3 sm:grid-cols-2">
        <Field
          id="equipment-cycle"
          label={t("equipment.field.cycle")}
          hint={t("equipment.form.cycleHint")}
        >
          <Input
            id="equipment-cycle"
            type="number"
            min={1}
            max={120}
            value={cycle}
            onChange={(event) => setCycle(event.target.value)}
          />
        </Field>
        <Field id="equipment-next-due" label={t("equipment.field.nextDue")}>
          <Input
            id="equipment-next-due"
            type="date"
            value={nextDue}
            onChange={(event) => setNextDue(event.target.value)}
          />
        </Field>
      </div>
      {scheduleComplete ? null : (
        <p role="alert" className="text-sm text-warning-strong">
          {t("equipment.form.scheduleIncomplete")}
        </p>
      )}
    </DialogShell>
  );
}

/** BB-09: where the machine goes and who confirms the receipt. The place changes only when that person confirms. */
export function TransferDialog({
  detail,
  places,
  confirmers,
  onSubmit,
  ...state
}: DialogState & {
  detail: EquipmentDetail;
  places: EquipmentProjectOption[];
  /** Null while the list is loading, so "nobody can confirm" is never shown before it is known. */
  confirmers: EquipmentPerson[] | null;
  onSubmit: (body: {
    toProjectId: number | null;
    confirmerUserId: number;
    note: string | null;
  }) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const currentProjectId = detail.item.place.projectId;
  const [to, setTo] = useState("");
  const [confirmer, setConfirmer] = useState("");
  const [note, setNote] = useState("");
  const placeOptions = [
    ...(currentProjectId === null ? [] : [{ value: COMPANY, label: t("equipment.place.company") }]),
    ...places
      .filter((x) => x.id !== currentProjectId)
      .map((x) => ({ value: String(x.id), label: `${x.code} · ${x.name}` })),
  ];
  return (
    <DialogShell
      {...state}
      title={t("equipment.transfer.title", { code: detail.item.code })}
      description={t("equipment.transfer.description")}
      submitLabel={t("equipment.transfer.submit")}
      canSubmit={to !== "" && confirmer !== ""}
      onSubmit={() =>
        void onSubmit({
          toProjectId: to === COMPANY ? null : Number(to),
          confirmerUserId: Number(confirmer),
          note: note.trim() || null,
        })
      }
    >
      <Field id="equipment-transfer-to" label={t("equipment.transfer.to")} required>
        <SearchableSelect
          id="equipment-transfer-to"
          value={to}
          onChange={setTo}
          options={placeOptions}
          placeholder={t("equipment.transfer.pickPlace")}
          ariaLabel={t("equipment.transfer.to")}
        />
      </Field>
      <Field
        id="equipment-transfer-confirmer"
        label={t("equipment.transfer.confirmer")}
        required
        hint={t("equipment.transfer.confirmerHint")}
      >
        <SearchableSelect
          id="equipment-transfer-confirmer"
          value={confirmer}
          onChange={setConfirmer}
          options={(confirmers ?? []).map((person) => personOption(person, t))}
          loading={confirmers === null}
          placeholder={t("equipment.pickPerson")}
          emptyText={t("equipment.transfer.noConfirmer")}
          ariaLabel={t("equipment.transfer.confirmer")}
        />
      </Field>
      {confirmers?.length === 0 ? (
        <p role="alert" className="text-sm text-warning-strong">
          {t("equipment.transfer.noConfirmer")}
        </p>
      ) : null}
      <Field id="equipment-transfer-note" label={t("equipment.transfer.note")}>
        <Textarea
          id="equipment-transfer-note"
          rows={2}
          maxLength={500}
          value={note}
          onChange={(event) => setNote(event.target.value)}
        />
      </Field>
    </DialogShell>
  );
}

/** The receiver writes the condition of the machine as it arrived; only then does the place change. */
export function ConfirmTransferDialog({
  detail,
  transfer,
  onSubmit,
  ...state
}: DialogState & {
  detail: EquipmentDetail;
  transfer: EquipmentTransfer;
  onSubmit: (condition: string) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [condition, setCondition] = useState("");
  return (
    <DialogShell
      {...state}
      title={t("equipment.confirm.title", { code: detail.item.code })}
      description={t("equipment.confirm.description", {
        place: transfer.to.projectCode ?? t("equipment.place.company"),
      })}
      submitLabel={t("equipment.confirm.submit")}
      canSubmit={condition.trim() !== ""}
      onSubmit={() => void onSubmit(condition)}
    >
      <Field id="equipment-confirm-condition" label={t("equipment.confirm.condition")} required>
        <Textarea
          id="equipment-confirm-condition"
          rows={3}
          maxLength={500}
          value={condition}
          placeholder={t("equipment.confirm.conditionExample")}
          onChange={(event) => setCondition(event.target.value)}
        />
      </Field>
    </DialogShell>
  );
}

/** PH-13: report a fault, or ask for a surveying instrument to be calibrated. */
export function RequestDialog({
  detail,
  onSubmit,
  ...state
}: DialogState & {
  detail: EquipmentDetail;
  onSubmit: (body: { kind: EquipmentRequestKind; description: string }) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const surveying = detail.item.kind === "Surveying";
  const [kind, setKind] = useState<EquipmentRequestKind>("Repair");
  const [description, setDescription] = useState("");
  return (
    <DialogShell
      {...state}
      title={t("equipment.request.title", { code: detail.item.code })}
      submitLabel={t("equipment.request.submit")}
      canSubmit={description.trim() !== ""}
      onSubmit={() => void onSubmit({ kind, description })}
    >
      {surveying ? (
        <Field id="equipment-request-kind" label={t("equipment.request.kind")} required>
          <select
            id="equipment-request-kind"
            className={selectClass}
            value={kind}
            onChange={(event) => setKind(event.target.value as EquipmentRequestKind)}
          >
            <option value="Repair">{t("equipment.requestKind.Repair")}</option>
            <option value="Calibration">{t("equipment.requestKind.Calibration")}</option>
          </select>
        </Field>
      ) : null}
      <Field
        id="equipment-request-description"
        label={t("equipment.request.description")}
        required
        hint={t("equipment.request.descriptionHint")}
      >
        <Textarea
          id="equipment-request-description"
          rows={3}
          maxLength={1000}
          value={description}
          onChange={(event) => setDescription(event.target.value)}
        />
      </Field>
    </DialogShell>
  );
}

/** The person who raised the request confirms the work is done and writes the condition afterwards. */
export function CompleteRequestDialog({
  onSubmit,
  ...state
}: DialogState & { onSubmit: (condition: string) => Promise<boolean> }) {
  const { t } = useI18n();
  const [condition, setCondition] = useState("");
  return (
    <DialogShell
      {...state}
      title={t("equipment.complete.title")}
      description={t("equipment.complete.description")}
      submitLabel={t("equipment.complete.submit")}
      canSubmit={condition.trim() !== ""}
      onSubmit={() => void onSubmit(condition)}
    >
      <Field id="equipment-complete-condition" label={t("equipment.complete.condition")} required>
        <Textarea
          id="equipment-complete-condition"
          rows={3}
          maxLength={500}
          value={condition}
          placeholder={t("equipment.confirm.conditionExample")}
          onChange={(event) => setCondition(event.target.value)}
        />
      </Field>
    </DialogShell>
  );
}

/** Write down a finished maintenance or calibration; the next due day follows from the cycle. */
export function ServiceLogDialog({
  detail,
  onSubmit,
  ...state
}: DialogState & {
  detail: EquipmentDetail;
  onSubmit: (body: { doneOn: string; note: string | null }) => Promise<boolean>;
}) {
  const { t } = useI18n();
  const [doneOn, setDoneOn] = useState(todayIsoDate());
  const [note, setNote] = useState("");
  return (
    <DialogShell
      {...state}
      title={t(`equipment.serviceLog.title.${detail.item.serviceKind}`, { code: detail.item.code })}
      description={
        detail.serviceCycleMonths
          ? t("equipment.serviceLog.cycleHint", { months: detail.serviceCycleMonths })
          : t("equipment.serviceLog.noCycle")
      }
      submitLabel={t("equipment.serviceLog.submit")}
      canSubmit={doneOn !== ""}
      onSubmit={() => void onSubmit({ doneOn, note: note.trim() || null })}
    >
      <Field id="equipment-service-done" label={t("equipment.serviceLog.doneOn")} required>
        <Input
          id="equipment-service-done"
          type="date"
          max={todayIsoDate()}
          value={doneOn}
          onChange={(event) => setDoneOn(event.target.value)}
        />
      </Field>
      <Field id="equipment-service-note" label={t("equipment.serviceLog.note")}>
        <Textarea
          id="equipment-service-note"
          rows={2}
          maxLength={500}
          value={note}
          onChange={(event) => setNote(event.target.value)}
        />
      </Field>
    </DialogShell>
  );
}

/** A cancelled paper cannot be reopened, so one tap asks before it cancels. */
export function CancelPaperDialog({
  detail,
  paper,
  onSubmit,
  ...state
}: DialogState & {
  detail: EquipmentDetail;
  paper: "cancelTransfer" | "cancelRequest";
  onSubmit: () => Promise<boolean>;
}) {
  const { t } = useI18n();
  return (
    <DialogShell
      {...state}
      title={t(`equipment.${paper}.title`, { code: detail.item.code })}
      description={t(`equipment.${paper}.description`)}
      submitLabel={t(`equipment.action.${paper}`)}
      // "Hủy" would read as cancelling the paper, so the way out says "close".
      closeLabel={t("common.close")}
      destructive
      onSubmit={() => void onSubmit()}
    />
  );
}

/** Stopping use keeps the machine and its history, so this asks once and says so. */
export function RetireDialog({
  detail,
  onSubmit,
  ...state
}: DialogState & { detail: EquipmentDetail; onSubmit: () => Promise<boolean> }) {
  const { t } = useI18n();
  return (
    <DialogShell
      {...state}
      title={t("equipment.retire.title", { code: detail.item.code })}
      description={t("equipment.retire.description")}
      submitLabel={t("equipment.retire.submit")}
      onSubmit={() => void onSubmit()}
    />
  );
}
