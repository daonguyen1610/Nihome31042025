import { focusFormField } from "@/lib/formFocus";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useUiError } from "@/hooks/useUiError";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { getUiError } from "@/lib/apiError";
import { useId, useState, type FormEvent, type ReactNode } from "react";
import { personOption } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useI18n } from "@/lib/i18n";
import { extractApiError } from "@/lib/apiError";
import { calculateRfqCommercialPreview } from "@/lib/rfqCommercial";
import type {
  RfqBatchAwardDraft,
  RfqBidDraft,
  RfqDetail,
  RfqDraft,
  RfqFewQuotesReason,
  RfqFile,
  RfqReferences,
} from "@/services/rfqApi";
import { isUsableVendor, unusableVendorKey } from "@/services/rfqApi";
import {
  dateTimeLocalToIso,
  formatNumber,
  numberFormatter,
  toDateTimeLocalValue,
  todayIsoDate,
} from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

export const rfqSelectClass =
  "h-11 w-full min-w-0 rounded-md border border-input bg-background px-3 text-sm";
export function RfqField({
  label,
  children,
  required,
  formField,
}: {
  label: string;
  children: ReactNode;
  required?: boolean;
  formField?: string;
}) {
  return (
    <label className="grid min-w-0 gap-1.5 text-sm font-medium" data-form-field={formField}>
      <span>
        {label}
        {required && <span aria-hidden="true" className="before:content-['_*']" />}
      </span>
      {children}
    </label>
  );
}
const invalidQuantity = (quantity: number, maximum: number) =>
  !Number.isFinite(quantity) || quantity <= 0 || quantity > maximum;
const invalidWeight = (weight: number) => weight < 0 || weight > 100;
const invalidPrice = (price: number) =>
  !Number.isFinite(price) || price < 0 || price > 999999999999.9999;

export function RfqInviteWarning({ count, required }: { count: number; required: number }) {
  const { t } = useI18n();
  if (count >= required) return null;
  return (
    <p
      role="status"
      className="border-l-4 border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong"
      data-testid="rfq-few-invited-warning"
    >
      {t("rfq.issue.fewUsableInvited", { count, required })}
    </p>
  );
}

export function RfqDraftForm({
  detail,
  references,
  busy,
  defaultTenderId = 0,
  onSave,
}: {
  detail: RfqDetail | null;
  references: RfqReferences;
  busy: boolean;
  /** Tender scope for a new RFQ (M-03). */
  defaultTenderId?: number;
  onSave: (draft: RfqDraft) => void;
}) {
  const { t } = useI18n();
  const [title, setTitle] = useState(detail?.header.title ?? "");
  const [revisionId, setRevisionId] = useState(detail?.header.sourceBoqRevisionId ?? 0);
  const scopedTenderId = detail ? 0 : defaultTenderId;
  const [selectedTenderId, setTenderId] = useState(detail?.header.sourceTenderId ?? 0);
  const tenderId = scopedTenderId || selectedTenderId;
  const tenderUnavailable =
    scopedTenderId > 0 && !references.tenders?.some((x) => x.id === scopedTenderId);
  // The linked tender stays selectable even after it left preparation.
  const tenderOptions = [
    ...(references.tenders ?? []),
    ...(detail?.header.sourceTenderId &&
    !references.tenders?.some((x) => x.id === detail.header.sourceTenderId)
      ? [
          {
            id: detail.header.sourceTenderId,
            code: detail.header.sourceTenderCode ?? "",
            name: "",
          },
        ]
      : []),
  ];
  const [ownerId, setOwnerId] = useState(detail?.header.ownerUserId ?? 0);
  const [dueAt, setDueAt] = useState(() => toDateTimeLocalValue(detail?.header.dueAt));
  const [note, setNote] = useState(detail?.note ?? "");
  const [vendors, setVendors] = useState(detail?.vendors.map((x) => x.id) ?? []);
  const [weights, setWeights] = useState({
    priceWeight: detail?.scoring?.priceWeight ?? 50,
    leadTimeWeight: detail?.scoring?.leadTimeWeight ?? 20,
    vendorRatingWeight: detail?.scoring?.vendorRatingWeight ?? 20,
    commercialWeight: detail?.scoring?.commercialWeight ?? 10,
  });
  const [quantities, setQuantities] = useState<Record<number, string>>(
    Object.fromEntries(detail?.lines.map((x) => [x.projectBoqLineId, String(x.quantity)]) ?? []),
  );
  const [error, setError] = useState("");
  const fieldErrorId = useId();
  const revision = references.revisions.find((x) => x.id === revisionId);
  // Invited suppliers who have since stopped: listed so they can be unticked, never ticked again.
  const stoppedVendors = detail?.vendors.filter((x) => !isUsableVendor(x)) ?? [];
  const availableVendors = references.vendors.filter(
    (v) => !stoppedVendors.some((x) => x.id === v.id),
  );
  const selectedStopped = stoppedVendors.filter((v) => vendors.includes(v.id)).length;
  const activeCount = vendors.length - selectedStopped;
  function submit(event: FormEvent) {
    event.preventDefault();
    if (busy || tenderUnavailable || selectedStopped) return;
    const lines = Object.entries(quantities)
      .filter(([, value]) => value !== "")
      .map(([id, quantity]) => ({ projectBoqLineId: Number(id), quantity: Number(quantity) }));
    if (
      !title.trim() ||
      !revision ||
      !ownerId ||
      !vendors.length ||
      !lines.length ||
      lines.length > 500 ||
      vendors.length > 100
    ) {
      setError("rfq.validation.scope");
      return;
    }
    const dueAtIso = dateTimeLocalToIso(dueAt, detail?.header.dueAt);
    if (!dueAtIso || Date.parse(dueAtIso) <= Date.now()) {
      setError("rfq.validation.due");
      focusFormField("rfq-due");
      return;
    }
    const firstInvalidLine = lines.find((line) =>
      invalidQuantity(
        line.quantity,
        revision.lines.find((item) => item.id === line.projectBoqLineId)?.quantity ?? 0,
      ),
    );
    if (firstInvalidLine) {
      setError("rfq.validation.quantity");
      focusFormField(`rfq-quantity-${firstInvalidLine.projectBoqLineId}`);
      return;
    }
    const firstInvalidWeight = Object.entries(weights).find(([, value]) => invalidWeight(value));
    if (
      firstInvalidWeight ||
      Object.values(weights).reduce((sum, value) => sum + value, 0) !== 100
    ) {
      setError("rfq.validation.weights");
      focusFormField(`rfq-weight-${firstInvalidWeight?.[0] ?? "priceWeight"}`);
      return;
    }
    setError("");
    onSave({
      title: title.trim(),
      sourceBoqRevisionId: revisionId,
      ownerUserId: ownerId,
      dueAt: dueAtIso,
      note: note.trim(),
      vendorIds: vendors,
      lines,
      ...weights,
      rowVersion: detail?.header.rowVersion,
      sourceTenderId: tenderId || null,
    });
  }
  return (
    <form onSubmit={submit} className="space-y-5">
      {tenderUnavailable && <AdminFieldError message={t("rfq.tender.unavailable")} />}
      <fieldset
        disabled={busy || tenderUnavailable}
        className="min-w-0 space-y-5 [overflow-wrap:anywhere]"
      >
        <RfqField label={t("rfq.field.title")} required>
          <Input
            required
            maxLength={200}
            value={title}
            onChange={(e) => setTitle(e.target.value)}
          />
        </RfqField>
        <div className="grid gap-4 sm:grid-cols-2">
          <RfqField label={t("rfq.field.boq")} required>
            <select
              required
              className={rfqSelectClass}
              value={revisionId || ""}
              onChange={(e) => {
                setRevisionId(Number(e.target.value));
                setQuantities({});
              }}
            >
              <option value="">{t("rfq.choose")}</option>
              {references.revisions
                .filter((x) => !x.tender || tenderId)
                .map((x) => (
                  <option key={x.id} value={x.id}>
                    BOQ #{x.revision} · {x.currency}
                    {x.tender ? ` ${t("rfq.boq.tenderSuffix")}` : ""}
                  </option>
                ))}
            </select>
          </RfqField>
          <RfqField label={t("rfq.tender.source")}>
            <select
              className={rfqSelectClass}
              value={tenderId || ""}
              disabled={scopedTenderId > 0}
              onChange={(e) => {
                const next = Number(e.target.value);
                setTenderId(next);
                if (!next && revision?.tender) {
                  setRevisionId(0);
                  setQuantities({});
                }
              }}
            >
              <option value="">{t("rfq.tender.none")}</option>
              {tenderOptions.map((x) => (
                <option key={x.id} value={x.id}>
                  {x.name ? `${x.code} · ${x.name}` : x.code}
                </option>
              ))}
            </select>
          </RfqField>
          <RfqField label={t("rfq.field.owner")} required>
            <SearchableSelect
              required
              ariaLabel={t("rfq.field.owner")}
              value={ownerId ? String(ownerId) : ""}
              onChange={(value) => setOwnerId(Number(value))}
              placeholder={t("rfq.choose")}
              options={references.owners.map((person) => personOption(person, t))}
            />
          </RfqField>
          <div className="min-w-0 space-y-1.5">
            <RfqField label={t("rfq.field.due")} formField="rfq-due" required>
              <Input
                required
                type="datetime-local"
                value={dueAt}
                aria-invalid={error === "rfq.validation.due" || undefined}
                aria-describedby={error === "rfq.validation.due" ? fieldErrorId : undefined}
                onChange={(e) => {
                  setDueAt(e.target.value);
                  if (error === "rfq.validation.due") setError("");
                }}
              />
            </RfqField>
            {error === "rfq.validation.due" && (
              <AdminFieldError id={fieldErrorId} message={t(error)} />
            )}
          </div>
        </div>
        <p className="text-sm text-muted-foreground">{t("rfq.scopeHelp")}</p>
        <div className="space-y-3 rounded-lg border p-3 sm:max-h-64 sm:overflow-auto">
          {revision?.lines.map((line) => {
            const quantity = quantities[line.id] ?? "";
            const invalid =
              error === "rfq.validation.quantity" &&
              quantity !== "" &&
              invalidQuantity(Number(quantity), line.quantity);
            const errorId = `${fieldErrorId}-quantity-${line.id}`;
            return (
              <div key={line.id} className="grid items-center gap-2 sm:grid-cols-[1fr_140px]">
                <RfqField
                  formField={`rfq-quantity-${line.id}`}
                  label={`${line.itemCode} · ${line.description} (${line.unit}, ≤ ${formatNumber(line.quantity, null, { maximumFractionDigits: 6 })})`}
                >
                  <Input
                    aria-label={`${t("rfq.field.quantity")} ${line.itemCode}`}
                    aria-invalid={invalid || undefined}
                    aria-describedby={invalid ? errorId : undefined}
                    type="number"
                    step="0.000001"
                    min="0.000001"
                    max={line.quantity}
                    value={quantity}
                    onChange={(e) => setQuantities({ ...quantities, [line.id]: e.target.value })}
                  />
                </RfqField>
                {invalid && (
                  <div className="sm:col-span-2">
                    <AdminFieldError id={errorId} message={t(error)} />
                  </div>
                )}
              </div>
            );
          })}
        </div>
        <fieldset className="min-w-0 space-y-2">
          <legend className="mb-2 text-sm font-medium">
            {t("rfq.field.vendors")} <span aria-hidden="true" className="before:content-['*']" />
          </legend>
          <p role="status" className="text-sm font-medium tabular-nums">
            {t("rfq.draft.usableInvited", { count: activeCount })}
          </p>
          {detail && (
            <RfqInviteWarning count={activeCount} required={detail.minimumQuotedVendors} />
          )}
          {selectedStopped > 0 && (
            <p id="stopped-vendor-hint" className="text-sm text-warning-strong">
              {t("rfq.validation.unusableVendor")}
            </p>
          )}
          <div className="grid gap-2 rounded-lg border p-3 sm:max-h-48 sm:grid-cols-2 sm:overflow-auto">
            {[...stoppedVendors, ...availableVendors].map((v) => (
              <label
                key={v.id}
                className="flex min-h-11 min-w-0 items-center gap-2 text-sm sm:min-h-8"
              >
                <input
                  type="checkbox"
                  className="h-4 w-4 shrink-0"
                  aria-describedby={
                    !isUsableVendor(v) && vendors.includes(v.id) ? "stopped-vendor-hint" : undefined
                  }
                  checked={vendors.includes(v.id)}
                  disabled={!isUsableVendor(v) && !vendors.includes(v.id)}
                  onChange={(e) =>
                    setVendors(
                      e.target.checked ? [...vendors, v.id] : vendors.filter((id) => id !== v.id),
                    )
                  }
                />
                <span className="min-w-0 [overflow-wrap:anywhere]">{v.name}</span>
                {!isUsableVendor(v) && (
                  <span className="shrink-0 text-sm font-medium text-warning-strong">
                    {t(unusableVendorKey(v))}
                  </span>
                )}
              </label>
            ))}
          </div>
        </fieldset>
        <fieldset className="space-y-2">
          <legend className="text-sm font-medium">{t("rfq.scoring.weights")}</legend>
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
            {(
              ["priceWeight", "leadTimeWeight", "vendorRatingWeight", "commercialWeight"] as const
            ).map((key) => (
              <RfqField key={key} label={t(`rfq.scoring.${key}`)} formField={`rfq-weight-${key}`}>
                <Input
                  type="number"
                  min="0"
                  max="100"
                  step="0.01"
                  aria-invalid={error === "rfq.validation.weights" || undefined}
                  aria-describedby={
                    error === "rfq.validation.weights" ? `${fieldErrorId}-weights` : undefined
                  }
                  value={weights[key]}
                  onChange={(event) =>
                    setWeights((current) => ({ ...current, [key]: Number(event.target.value) }))
                  }
                />
              </RfqField>
            ))}
          </div>
          {error === "rfq.validation.weights" && (
            <AdminFieldError id={`${fieldErrorId}-weights`} message={t(error)} />
          )}
        </fieldset>
        <RfqField label={t("rfq.field.note")}>
          <Textarea maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />
        </RfqField>
        <AdminFormFooter sticky>
          {error === "rfq.validation.scope" && <AdminFieldError message={t(error)} />}
          <Button type="submit" disabled={busy || selectedStopped > 0}>
            {t("rfq.save")}
          </Button>
        </AdminFormFooter>
      </fieldset>
    </form>
  );
}

export function RfqBidForm({
  detail,
  references,
  busy,
  onSave,
  onUpload,
}: {
  detail: RfqDetail;
  references: RfqReferences;
  busy: boolean;
  onSave: (draft: RfqBidDraft) => void;
  onUpload: (files: File[]) => Promise<File[]>;
}) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const [vendorId, setVendorId] = useState(0);
  const [leadTimeDays, setLeadTimeDays] = useState("0");
  const [paymentTerms, setPaymentTerms] = useState("");
  const [validUntil, setValidUntil] = useState("");
  const [note, setNote] = useState("");
  const [prices, setPrices] = useState<Record<number, string>>({});
  const [documentIds, setDocumentIds] = useState<number[]>([]);
  // Bids are priced in the RFQ's own currency, which the API stores on the
  // bid; the system currency may have changed since the RFQ was issued.
  const currency = detail.currency;
  const [freightAmount, setFreightAmount] = useState("0");
  const [discountPercent, setDiscountPercent] = useState("0");
  const [discountAmount, setDiscountAmount] = useState("0");
  const [vatPercent, setVatPercent] = useState("0");
  const [error, setError] = useState("");
  const fieldErrorId = useId();
  const discountConflict = Number(discountPercent) > 0 && Number(discountAmount) > 0;
  const invalidDiscount = error === "rfq.validation.commercial" && discountConflict;
  const number = numberFormatter({ maximumFractionDigits: 4 });
  const preview = calculateRfqCommercialPreview(
    Object.fromEntries(detail.lines.map((line) => [line.id, line.quantity])),
    prices,
    freightAmount,
    discountPercent,
    discountAmount,
    vatPercent,
  );
  function submit(event: FormEvent) {
    event.preventDefault();
    if (busy) return;
    const lines = Object.entries(prices)
      .filter(([, value]) => value !== "")
      .map(([id, value]) => ({ rfqLineId: Number(id), unitPrice: Number(value) }));
    if (
      !vendorId ||
      !lines.length ||
      !paymentTerms.trim() ||
      !Number.isInteger(Number(leadTimeDays)) ||
      documentIds.length > 20
    ) {
      setError("rfq.validation.bid");
      return;
    }
    if (
      validUntil < toDateTimeLocalValue(detail.header.dueAt).slice(0, 10) ||
      validUntil < todayIsoDate()
    ) {
      setError("rfq.validation.validity");
      focusFormField("rfq-bid-validity");
      return;
    }
    const firstInvalidLine = lines.find((line) => invalidPrice(line.unitPrice));
    if (firstInvalidLine) {
      setError("rfq.validation.price");
      focusFormField(`rfq-bid-price-${firstInvalidLine.rfqLineId}`);
      return;
    }
    if (discountConflict) {
      setError("rfq.validation.commercial");
      focusFormField("rfq-bid-discount-percent");
      return;
    }
    setError("");
    onSave({
      vendorId,
      leadTimeDays: Number(leadTimeDays),
      paymentTerms: paymentTerms.trim(),
      validUntil: `${validUntil}T23:59:59Z`,
      note: note.trim(),
      lines,
      documentIds,
      currency,
      exchangeRateToVnd: 1,
      freightAmount: Number(freightAmount),
      discountPercent: Number(discountPercent),
      discountAmount: Number(discountAmount),
      vatPercent: Number(vatPercent),
      rowVersion: detail.header.rowVersion,
    });
  }
  return (
    <form onSubmit={submit} className="space-y-5">
      <fieldset disabled={busy} className="min-w-0 space-y-5 [overflow-wrap:anywhere]">
        <p className="text-sm text-muted-foreground">{t("rfq.bidHelp")}</p>
        <RfqField label={t("rfq.field.vendor")} required>
          <select
            required
            value={vendorId || ""}
            onChange={(e) => setVendorId(Number(e.target.value))}
            className={rfqSelectClass}
          >
            <option value="">{t("rfq.choose")}</option>
            {detail.vendors.filter(isUsableVendor).map((v) => (
              <option key={v.id} value={v.id}>
                {v.name}
              </option>
            ))}
          </select>
        </RfqField>
        <div className="space-y-3 rounded-lg border p-3 sm:max-h-64 sm:overflow-auto">
          {detail.lines.map((line) => {
            const price = prices[line.id] ?? "";
            const invalid =
              error === "rfq.validation.price" && price !== "" && invalidPrice(Number(price));
            const errorId = `${fieldErrorId}-price-${line.id}`;
            return (
              <div key={line.id} className="space-y-1.5">
                <RfqField
                  formField={`rfq-bid-price-${line.id}`}
                  label={`${line.itemCode} · ${line.description} · ${t("rfq.field.unitPrice")} (${currency})`}
                >
                  <Input
                    type="number"
                    min="0"
                    max="999999999999.9999"
                    step="0.0001"
                    aria-invalid={invalid || undefined}
                    aria-describedby={invalid ? errorId : undefined}
                    value={price}
                    onChange={(e) => setPrices({ ...prices, [line.id]: e.target.value })}
                  />
                </RfqField>
                {invalid && <AdminFieldError id={errorId} message={t(error)} />}
              </div>
            );
          })}
        </div>
        <div className="grid gap-4 sm:grid-cols-2">
          <RfqField label={t("rfq.field.leadTime")} required>
            <Input
              required
              type="number"
              min="0"
              max="3650"
              step="1"
              value={leadTimeDays}
              onChange={(e) => setLeadTimeDays(e.target.value)}
            />
          </RfqField>
          <div className="min-w-0 space-y-1.5">
            <RfqField label={t("rfq.field.validity")} formField="rfq-bid-validity" required>
              <Input
                required
                type="date"
                value={validUntil}
                aria-invalid={error === "rfq.validation.validity" || undefined}
                aria-describedby={error === "rfq.validation.validity" ? fieldErrorId : undefined}
                onChange={(e) => {
                  setValidUntil(e.target.value);
                  if (error === "rfq.validation.validity") setError("");
                }}
              />
            </RfqField>
            {error === "rfq.validation.validity" && (
              <AdminFieldError id={fieldErrorId} message={t(error)} />
            )}
          </div>
        </div>
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-2">
          <RfqField label={t("rfq.field.currency")}>
            <p className="pt-2 text-sm font-medium">{currency}</p>
          </RfqField>
          <RfqField label={t("rfq.field.freight")}>
            <Input
              type="number"
              min="0"
              step="0.0001"
              value={freightAmount}
              onChange={(e) => setFreightAmount(e.target.value)}
            />
          </RfqField>
          <RfqField label={t("rfq.field.discountPercent")} formField="rfq-bid-discount-percent">
            <Input
              type="number"
              min="0"
              max="100"
              step="0.01"
              disabled={!discountConflict && Number(discountAmount) > 0}
              aria-invalid={invalidDiscount || undefined}
              aria-describedby={invalidDiscount ? `${fieldErrorId}-discount` : undefined}
              value={discountPercent}
              onChange={(e) => {
                setDiscountPercent(e.target.value);
                if (Number(e.target.value) > 0) setDiscountAmount("0");
              }}
            />
          </RfqField>
          <RfqField label={t("rfq.field.discountAmount")}>
            <Input
              type="number"
              min="0"
              step="0.0001"
              disabled={!discountConflict && Number(discountPercent) > 0}
              aria-invalid={invalidDiscount || undefined}
              aria-describedby={invalidDiscount ? `${fieldErrorId}-discount` : undefined}
              value={discountAmount}
              onChange={(e) => {
                setDiscountAmount(e.target.value);
                if (Number(e.target.value) > 0) setDiscountPercent("0");
              }}
            />
          </RfqField>
          <RfqField label={t("rfq.field.vatPercent")}>
            <Input
              type="number"
              min="0"
              max="100"
              step="0.01"
              value={vatPercent}
              onChange={(e) => setVatPercent(e.target.value)}
            />
          </RfqField>
        </div>
        {invalidDiscount && <AdminFieldError id={`${fieldErrorId}-discount`} message={t(error)} />}
        <CommercialPreview preview={preview} currency={currency} number={number.format} t={t} />
        <RfqField label={t("rfq.field.paymentTerms")} required>
          <Textarea
            required
            maxLength={1000}
            value={paymentTerms}
            onChange={(e) => setPaymentTerms(e.target.value)}
          />
        </RfqField>
        <RfqField label={t("rfq.field.note")}>
          <Textarea maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />
        </RfqField>
        <RfqDocumentPicker
          id="rfq-form-files"
          uploadHint={t("rfq.bid.linePricesHelp")}
          legend={t("rfq.documents")}
          documents={references.documents}
          selected={documentIds}
          onSelect={setDocumentIds}
          busy={busy}
          onUpload={onUpload}
        />
        <AdminFormFooter sticky>
          {error === "rfq.validation.bid" && <AdminFieldError message={t(error)} />}
          <Button type="submit" disabled={busy}>
            {t("rfq.submitBid")}
          </Button>
        </AdminFormFooter>
      </fieldset>
    </form>
  );
}

function RfqDocumentPicker({
  id,
  legend,
  documents,
  selected,
  onSelect,
  busy,
  onUpload,
  uploadHint,
}: {
  id: string;
  legend: string;
  documents: RfqFile[];
  selected: number[];
  onSelect: (ids: number[]) => void;
  busy: boolean;
  /** Left out for users who may pick documents but not upload them. */
  onUpload?: (files: File[]) => Promise<File[]>;
  uploadHint?: string;
}) {
  const uiError = useUiError();
  const { t } = useI18n();
  const uploadLimitMb = useUploadLimit("rfqs");
  const [uploadFiles, setUploadFiles] = useState<File[]>([]);
  const [uploadError, setUploadError] = useState("");
  return (
    <fieldset>
      <legend className="mb-2 text-sm font-medium">{legend}</legend>
      {documents.map((file) => (
        <label key={file.id} className="flex items-center gap-2 py-1 text-sm">
          <input
            type="checkbox"
            checked={selected.includes(file.id)}
            onChange={(e) =>
              onSelect(
                e.target.checked
                  ? [...selected, file.id]
                  : selected.filter((item) => item !== file.id),
              )
            }
          />
          {file.name}
        </label>
      ))}
      {onUpload && (
        <>
          <div className="grid min-w-0 gap-1.5">
            <Label htmlFor={id}>{t("rfq.upload")}</Label>
            <MultiFilePicker
              id={id}
              maxSizeMb={uploadLimitMb}
              hint={t("rfq.upload.formats")}
              files={uploadFiles}
              disabled={busy}
              onChange={(files) => {
                const added = files.filter((file) => !uploadFiles.includes(file));
                setUploadFiles(files);
                setUploadError("");
                if (added.length === 0) return;
                void onUpload(added).then(
                  (failed) =>
                    setUploadFiles((current) =>
                      current.filter((file) => !added.includes(file) || failed.includes(file)),
                    ),
                  (error) => setUploadError(uiError(error)),
                );
              }}
              testId={id}
            />
            {uploadError && (
              <p role="alert" className="text-sm text-destructive">
                {uploadError}
              </p>
            )}
            {uploadFiles.length > 0 && !busy && (
              <Button
                type="button"
                variant="outline"
                onClick={() => {
                  setUploadError("");
                  void onUpload(uploadFiles).then(setUploadFiles, (error) =>
                    setUploadError(uiError(error)),
                  );
                }}
              >
                {t("common.retry")}
              </Button>
            )}
          </div>
          <p className="mt-2 text-xs text-muted-foreground">{uploadHint ?? t("rfq.uploadHelp")}</p>
        </>
      )}
    </fieldset>
  );
}

function CommercialPreview({
  preview,
  currency,
  number,
  t,
}: {
  preview: ReturnType<typeof calculateRfqCommercialPreview>;
  currency: string;
  number: (value: number) => string;
  t: (key: string) => string;
}) {
  return (
    <section className="border-y py-4" aria-label={t("rfq.commercial.preview")}>
      <h3 className="font-semibold">{t("rfq.commercial.preview")}</h3>
      <dl className="mt-3 grid gap-2 text-sm sm:grid-cols-2 lg:grid-cols-3">
        <div>
          <dt className="text-muted-foreground">{t("rfq.commercial.subtotal")}</dt>
          <dd className="font-medium">
            {number(preview.subtotal)} {currency}
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("rfq.field.freight")}</dt>
          <dd className="font-medium">
            {number(preview.freight)} {currency}
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("rfq.commercial.discount")}</dt>
          <dd className="font-medium">
            -{number(preview.discount)} {currency}
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("rfq.commercial.vat")}</dt>
          <dd className="font-medium">
            {number(preview.vat)} {currency}
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("rfq.commercial.totalOriginal")}</dt>
          <dd className="font-semibold">
            {number(preview.totalOriginal)} {currency}
          </dd>
        </div>
      </dl>
    </section>
  );
}

/** Current bids of suppliers the server still accepts: approved and active. */
function usableBids(detail: RfqDetail) {
  return detail.bids.filter(
    (bid) =>
      bid.isCurrent &&
      !bid.withdrawnAt &&
      detail.vendors.some((vendor) => vendor.id === bid.vendorId && isUsableVendor(vendor)),
  );
}

export function RfqEvaluationForm({
  detail,
  busy,
  onSave,
}: {
  detail: RfqDetail;
  busy: boolean;
  onSave: (bidId: number, score: number, note: string) => void;
}) {
  const { t } = useI18n();
  const candidates = usableBids(detail);
  const [bidId, setBidId] = useState(candidates[0]?.id ?? 0);
  const selected = candidates.find((bid) => bid.id === bidId);
  const [score, setScore] = useState(String(selected?.commercialScore ?? 50));
  const [note, setNote] = useState(selected?.evaluationNote ?? "");
  const [invalidField, setInvalidField] = useState<"bid" | "score" | "note" | null>(null);
  const errorId = useId();
  const fieldError = (field: typeof invalidField) =>
    invalidField === field ? { "aria-invalid": true as const, "aria-describedby": errorId } : {};
  const message = (field: typeof invalidField) =>
    invalidField === field ? (
      <AdminFieldError id={errorId} message={t("rfq.validation.evaluation")} />
    ) : null;
  const commercialScore = Number(score) || 0;
  const projected =
    selected &&
    selected.priceScore !== null &&
    selected.leadTimeScore !== null &&
    selected.vendorRatingScore !== null
      ? (selected.priceScore * detail.scoring.priceWeight +
          selected.leadTimeScore * detail.scoring.leadTimeWeight +
          selected.vendorRatingScore * detail.scoring.vendorRatingWeight +
          commercialScore * detail.scoring.commercialWeight) /
        100
      : null;
  return (
    <form
      noValidate
      className="space-y-4"
      onSubmit={(event) => {
        event.preventDefault();
        if (busy) return;
        const value = Number(score);
        const invalid = !bidId
          ? "bid"
          : value < 0 || value > 100
            ? "score"
            : note.trim().length < 3
              ? "note"
              : null;
        setInvalidField(invalid);
        if (invalid) {
          focusFormField(`rfq-evaluation-${invalid}`);
          return;
        }
        onSave(bidId, value, note.trim());
      }}
    >
      <RfqField label={t("rfq.field.bid")} formField="rfq-evaluation-bid">
        <select
          {...fieldError("bid")}
          className={rfqSelectClass}
          value={bidId}
          onChange={(event) => {
            const next = candidates.find((bid) => bid.id === Number(event.target.value));
            setBidId(Number(event.target.value));
            setScore(String(next?.commercialScore ?? 50));
            setNote(next?.evaluationNote ?? "");
          }}
        >
          {candidates.map((bid) => (
            <option key={bid.id} value={bid.id}>
              {detail.vendors.find((vendor) => vendor.id === bid.vendorId)?.name} · #{bid.revision}
            </option>
          ))}
        </select>
      </RfqField>
      {message("bid")}
      {selected && (
        <section className="border-y py-4 text-sm" aria-label={t("rfq.scoring.breakdown")}>
          <h3 className="font-semibold">{t("rfq.scoring.breakdown")}</h3>
          <dl className="mt-3 grid gap-2 sm:grid-cols-2">
            <div>
              <dt className="text-muted-foreground">
                {t("rfq.scoring.priceWeight")} · {detail.scoring.priceWeight}%
              </dt>
              <dd>{selected.priceScore ?? "—"}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">
                {t("rfq.scoring.leadTimeWeight")} · {detail.scoring.leadTimeWeight}%
              </dt>
              <dd>{selected.leadTimeScore ?? "—"}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">
                {t("rfq.scoring.vendorRatingWeight")} · {detail.scoring.vendorRatingWeight}%
              </dt>
              <dd>{selected.vendorRatingScore ?? "—"}</dd>
            </div>
            <div>
              <dt className="text-muted-foreground">
                {t("rfq.scoring.commercialWeight")} · {detail.scoring.commercialWeight}%
              </dt>
              <dd>{groupNumber(commercialScore)}</dd>
            </div>
          </dl>
          <p className="mt-3 border-t pt-3 font-semibold">
            {t("rfq.scoring.projectedTotal")}: {projected === null ? "—" : projected.toFixed(2)}
          </p>
        </section>
      )}
      <RfqField label={t("rfq.scoring.commercialScore")} formField="rfq-evaluation-score">
        <Input
          {...fieldError("score")}
          type="number"
          min="0"
          max="100"
          step="0.01"
          value={score}
          onChange={(event) => setScore(event.target.value)}
        />
      </RfqField>
      {message("score")}
      <RfqField label={t("rfq.scoring.note")} formField="rfq-evaluation-note">
        <Textarea
          {...fieldError("note")}
          minLength={3}
          maxLength={2000}
          value={note}
          onChange={(event) => setNote(event.target.value)}
        />
      </RfqField>
      {message("note")}
      <AdminFormFooter sticky>
        <Button type="submit" disabled={busy}>
          {t("rfq.scoring.save")}
        </Button>
      </AdminFormFooter>
    </form>
  );
}

type AwardRow = {
  key: number;
  rfqLineId: number;
  bidId: number;
  quantity: string;
  materialRequestLineId: number;
  contractType: "Supply" | "Subcontract";
};

export function RfqBatchAwardForm({
  detail,
  references,
  busy,
  onSave,
  onUpload,
}: {
  detail: RfqDetail;
  references: RfqReferences;
  busy: boolean;
  onSave: (draft: RfqBatchAwardDraft) => void;
  onUpload?: (files: File[]) => Promise<File[]>;
}) {
  const { t } = useI18n();
  const [nextKey, setNextKey] = useState(detail.lines.length + 1);
  const initialRows = detail.lines.map((line, index) => {
    const bid = usableBids(detail).find(
      (item) =>
        (detail.scoring.commercialWeight === 0 || item.weightedScore !== null) &&
        item.lines.some((value) => value.rfqLineId === line.id),
    );
    const request = detail.materialRequests.find(
      (item) => item.projectBoqLineId === line.projectBoqLineId && item.remainingQuantity > 0,
    );
    const vendor = detail.vendors.find((item) => item.id === bid?.vendorId);
    return {
      key: index + 1,
      rfqLineId: line.id,
      bidId: bid?.id ?? 0,
      quantity: String(line.quantity),
      materialRequestLineId: request?.lineId ?? 0,
      contractType:
        vendor?.type === "SubContractor" ? ("Subcontract" as const) : ("Supply" as const),
    };
  });
  const [rows, setRows] = useState<AwardRow[]>(initialRows);
  const [reason, setReason] = useState("");
  const [overrideReason, setOverrideReason] = useState("");
  const [fewReasonType, setFewReasonType] = useState<RfqFewQuotesReason | "">("");
  const [fewExplanation, setFewExplanation] = useState("");
  const [fewDocumentIds, setFewDocumentIds] = useState<number[]>([]);
  const [error, setError] = useState("");
  const update = (key: number, value: Partial<AwardRow>) =>
    setRows((current) => current.map((row) => (row.key === key ? { ...row, ...value } : row)));
  const add = (lineId: number) => {
    setRows((current) => [
      ...current,
      {
        key: nextKey,
        rfqLineId: lineId,
        bidId: 0,
        quantity: "",
        materialRequestLineId: 0,
        contractType: "Supply",
      },
    ]);
    setNextKey((value) => value + 1);
  };
  const minimumQuotes = detail.minimumQuotedVendors;
  const invitedCount = detail.header.invitedCount;
  const needsFewQuotes = detail.quotedVendorCount < minimumQuotes;
  const canUseInsufficientResponses = invitedCount >= minimumQuotes;
  const insufficientResponsesHintId = useId();
  const needsOverride = rows.some((row) => {
    const selected = detail.bids
      .find((bid) => bid.id === row.bidId)
      ?.lines.find((line) => line.rfqLineId === row.rfqLineId)?.weightedScore;
    const best = Math.max(
      ...detail.bids.map(
        (bid) => bid.lines.find((line) => line.rfqLineId === row.rfqLineId)?.weightedScore ?? -1,
      ),
    );
    return selected !== null && selected !== undefined && selected < best;
  });
  return (
    <form
      className="space-y-5"
      onSubmit={(event) => {
        event.preventDefault();
        if (busy) return;
        const invalidCoverage = detail.lines.some(
          (line) =>
            rows
              .filter((row) => row.rfqLineId === line.id)
              .reduce((sum, row) => sum + Number(row.quantity || 0), 0) !== line.quantity,
        );
        if (reason.trim().length < 3) {
          setError(t("rfq.validation.reasonRequired"));
          return;
        }
        if (invalidCoverage) {
          setError(t("rfq.validation.coverage"));
          return;
        }
        if (
          rows.some(
            (row) =>
              !row.bidId ||
              (row.contractType === "Supply" && !row.materialRequestLineId) ||
              Number(row.quantity) <= 0,
          )
        ) {
          setError(t("rfq.validation.allocation"));
          return;
        }
        if (needsOverride && overrideReason.trim().length < 3) {
          setError(t("rfq.validation.overrideReason"));
          return;
        }
        if (
          needsFewQuotes &&
          fewReasonType === "InsufficientResponses" &&
          !canUseInsufficientResponses
        ) {
          setError(
            t("rfq.error.fewQuotesReasonNotAllowed", {
              count: invitedCount,
              required: minimumQuotes,
            }),
          );
          return;
        }
        if (
          needsFewQuotes &&
          (!fewReasonType || fewExplanation.trim().length < 3 || fewDocumentIds.length === 0)
        ) {
          setError(t("rfq.validation.fewQuotes"));
          return;
        }
        onSave({
          reason: reason.trim(),
          overrideReason: overrideReason.trim() || undefined,
          ...(needsFewQuotes && fewReasonType
            ? {
                fewQuotesReasonType: fewReasonType,
                fewQuotesExplanation: fewExplanation.trim(),
                fewQuotesDocumentIds: fewDocumentIds,
              }
            : {}),
          rowVersion: detail.header.rowVersion,
          lines: rows.map((row) => ({
            bidId: row.bidId,
            rfqLineId: row.rfqLineId,
            contractType: row.contractType,
            quantity: Number(row.quantity),
            materialRequestAllocations:
              row.contractType === "Supply"
                ? [
                    {
                      materialRequestLineId: row.materialRequestLineId,
                      quantity: Number(row.quantity),
                    },
                  ]
                : [],
          })),
        });
      }}
    >
      {detail.scoring.commercialWeight > 0 &&
        usableBids(detail).some((bid) => bid.weightedScore === null) && (
          <p className="text-sm text-warning-strong">{t("rfq.selection.scoreFirst")}</p>
        )}
      {detail.lines.map((line) => (
        <section key={line.id} className="space-y-3 border-y py-4">
          <div className="flex items-center justify-between gap-3">
            <h3 className="font-medium">
              {line.itemCode} · {line.description} ({groupNumber(line.quantity)} {line.unit})
            </h3>
            <Button type="button" variant="outline" size="sm" onClick={() => add(line.id)}>
              {t("rfq.award.addSplit")}
            </Button>
          </div>
          {rows
            .filter((row) => row.rfqLineId === line.id)
            .map((row) => {
              const bid = detail.bids.find((item) => item.id === row.bidId);
              const vendor = detail.vendors.find((item) => item.id === bid?.vendorId);
              const bids = usableBids(detail).filter(
                (item) =>
                  (detail.scoring.commercialWeight === 0 || item.weightedScore !== null) &&
                  item.lines.some((value) => value.rfqLineId === line.id),
              );
              const requests = detail.materialRequests.filter(
                (item) =>
                  item.projectBoqLineId === line.projectBoqLineId && item.remainingQuantity > 0,
              );
              return (
                <div
                  key={row.key}
                  className="grid gap-3 rounded-md border p-3 lg:grid-cols-[1.4fr_120px_1fr_150px_auto]"
                >
                  <RfqField label={t("rfq.field.vendor")}>
                    <select
                      className={rfqSelectClass}
                      value={row.bidId || ""}
                      onChange={(event) => {
                        const selectedBid = bids.find(
                          (item) => item.id === Number(event.target.value),
                        );
                        const selectedVendor = detail.vendors.find(
                          (item) => item.id === selectedBid?.vendorId,
                        );
                        update(row.key, {
                          bidId: Number(event.target.value),
                          contractType:
                            selectedVendor?.type === "SubContractor" ? "Subcontract" : "Supply",
                        });
                      }}
                    >
                      <option value="">{t("rfq.choose")}</option>
                      {bids.map((item) => (
                        <option key={item.id} value={item.id}>
                          {detail.vendors.find((v) => v.id === item.vendorId)?.name} · #
                          {item.revision}
                        </option>
                      ))}
                    </select>
                  </RfqField>
                  <RfqField label={t("rfq.field.quantity")}>
                    <Input
                      type="number"
                      min="0.000001"
                      step="0.000001"
                      value={row.quantity}
                      onChange={(event) => update(row.key, { quantity: event.target.value })}
                    />
                  </RfqField>
                  <RfqField label={t("rfq.award.materialRequest")}>
                    <select
                      disabled={row.contractType === "Subcontract"}
                      className={rfqSelectClass}
                      value={
                        row.contractType === "Subcontract" ? "" : row.materialRequestLineId || ""
                      }
                      onChange={(event) =>
                        update(row.key, { materialRequestLineId: Number(event.target.value) })
                      }
                    >
                      <option value="">
                        {row.contractType === "Subcontract"
                          ? t("rfq.award.notApplicable")
                          : t("rfq.choose")}
                      </option>
                      {requests.map((item) => (
                        <option key={item.lineId} value={item.lineId}>
                          {item.materialRequestCode} · {t("rfq.award.requestedShort")}:{" "}
                          {groupNumber(item.requestedQuantity)} · {t("rfq.award.allocatedShort")}:{" "}
                          {groupNumber(item.alreadyAllocatedQuantity)} ·{" "}
                          {t("rfq.award.remainingShort")}: {groupNumber(item.remainingQuantity)}
                        </option>
                      ))}
                    </select>
                  </RfqField>
                  <RfqField label={t("rfq.field.contractType")}>
                    <select
                      className={rfqSelectClass}
                      value={row.contractType}
                      onChange={(event) => {
                        const contractType = event.target.value as AwardRow["contractType"];
                        update(row.key, {
                          contractType,
                          materialRequestLineId:
                            contractType === "Subcontract" ? 0 : row.materialRequestLineId,
                        });
                      }}
                    >
                      <option value="Supply">{t("rfq.supply")}</option>
                      <option value="Subcontract">{t("rfq.subcontract")}</option>
                    </select>
                  </RfqField>
                  <Button
                    type="button"
                    variant="outline"
                    disabled={rows.filter((item) => item.rfqLineId === line.id).length === 1}
                    onClick={() =>
                      setRows((current) => current.filter((item) => item.key !== row.key))
                    }
                  >
                    {t("common.delete")}
                  </Button>
                  {vendor && (
                    <p className="text-xs text-muted-foreground lg:col-span-5">
                      {vendor.name} · {bid?.currency} · {t("rfq.scoring.total")}:{" "}
                      {bid?.lines.find((value) => value.rfqLineId === row.rfqLineId)
                        ?.weightedScore ?? "—"}
                    </p>
                  )}
                </div>
              );
            })}
          {(() => {
            const allocated = rows
              .filter((row) => row.rfqLineId === line.id)
              .reduce((sum, row) => sum + Number(row.quantity || 0), 0);
            return (
              <p
                className={
                  allocated === line.quantity
                    ? "text-sm text-success-strong"
                    : "text-sm text-warning-strong"
                }
              >
                {t("rfq.award.lineSummary", {
                  allocated,
                  total: line.quantity,
                  remaining: line.quantity - allocated,
                })}
              </p>
            );
          })()}
        </section>
      ))}
      <RfqField label={t("rfq.field.reason")}>
        <Textarea
          minLength={3}
          maxLength={2000}
          value={reason}
          onChange={(event) => setReason(event.target.value)}
        />
      </RfqField>
      {needsOverride && (
        <section className="border-l-4 border-warning/40 bg-warning-soft p-3">
          <p className="mb-2 text-sm font-medium text-warning-strong">
            {t("rfq.award.overrideWarning")}
          </p>
          <RfqField label={t("rfq.award.overrideReason")}>
            <Textarea
              minLength={3}
              maxLength={2000}
              value={overrideReason}
              onChange={(event) => setOverrideReason(event.target.value)}
            />
          </RfqField>
        </section>
      )}
      {needsFewQuotes && (
        <section
          className="space-y-3 border-l-4 border-warning/40 bg-warning-soft p-3"
          data-testid="rfq-few-quotes"
        >
          <p className="text-sm font-medium text-warning-strong">
            {t("rfq.fewQuotes.guide", {
              count: detail.quotedVendorCount,
              required: minimumQuotes,
            })}
          </p>
          <RfqField label={t("rfq.fewQuotes.type")}>
            <select
              className={rfqSelectClass}
              value={fewReasonType}
              aria-describedby={
                canUseInsufficientResponses ? undefined : insufficientResponsesHintId
              }
              onChange={(event) => setFewReasonType(event.target.value as RfqFewQuotesReason | "")}
            >
              <option value="">{t("rfq.choose")}</option>
              <option value="ExclusiveSupplier">{t("rfq.fewQuotes.type.ExclusiveSupplier")}</option>
              <option value="Other">{t("rfq.fewQuotes.type.Other")}</option>
              <option value="InsufficientResponses" disabled={!canUseInsufficientResponses}>
                {t("rfq.fewQuotes.type.InsufficientResponses")}
              </option>
            </select>
          </RfqField>
          {!canUseInsufficientResponses && (
            <p id={insufficientResponsesHintId} className="text-sm text-muted-foreground">
              {t("rfq.fewQuotes.insufficientResponsesHint", {
                count: invitedCount,
                required: minimumQuotes,
              })}
            </p>
          )}
          <RfqField label={t("rfq.fewQuotes.explanation")}>
            <Textarea
              minLength={3}
              maxLength={2000}
              value={fewExplanation}
              onChange={(event) => setFewExplanation(event.target.value)}
            />
          </RfqField>
          <p className="text-xs text-muted-foreground">
            {references.documents.length > 0
              ? t("rfq.fewQuotes.documentsGuide")
              : t(onUpload ? "rfq.fewQuotes.noDocuments" : "rfq.fewQuotes.noDocumentsNoUpload")}
          </p>
          <RfqDocumentPicker
            id="rfq-award-files"
            legend={t("rfq.fewQuotes.documents")}
            documents={references.documents}
            selected={fewDocumentIds}
            onSelect={setFewDocumentIds}
            busy={busy}
            onUpload={onUpload}
          />
        </section>
      )}
      {detail.tenderBoq && (
        <p role="alert" className="text-sm text-destructive">
          {t("rfq.award.tenderBoqBlocked")}
        </p>
      )}
      <AdminFormFooter sticky>
        <AdminFieldError message={error} />
        <Button type="submit" disabled={busy || detail.tenderBoq}>
          {t("rfq.selection.pickApprovers")}
        </Button>
      </AdminFormFooter>
    </form>
  );
}
