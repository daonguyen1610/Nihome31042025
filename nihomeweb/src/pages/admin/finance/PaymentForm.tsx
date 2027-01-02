import { Plus, X } from "lucide-react";
import { InlineWarning } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect, type SearchableSelectOption } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { formatNumber } from "@/lib/displaySettings";
import { personOption } from "@/lib/people";
import type { PaymentReferencesResponse } from "@/services/admin/types/finance";
import { emptyAttachment, type PaymentDraft } from "./paymentDraft";

type Translate = (key: string, params?: Record<string, string | number>) => string;

export const IdChoice = ({
  id,
  label,
  value,
  onChange,
  available,
  options,
  placeholder,
  fallbackPlaceholder,
}: {
  id: string;
  label: string;
  value: number;
  onChange: (value: number) => void;
  available: boolean;
  options: Array<{
    id: number;
    label: string;
    hint?: string;
    department?: SearchableSelectOption["department"];
  }>;
  placeholder: string;
  fallbackPlaceholder: string;
}) => (
  <div className="space-y-2">
    <Label htmlFor={id}>{label}</Label>
    {available ? (
      <SearchableSelect
        id={id}
        ariaLabel={label}
        value={value ? String(value) : undefined}
        onChange={(next) => onChange(Number(next))}
        placeholder={placeholder}
        options={options.map((option) => ({ ...option, value: String(option.id) }))}
      />
    ) : (
      <Input
        id={id}
        type="number"
        grouping={false}
        min={1}
        value={value || ""}
        onChange={(event) => onChange(Number(event.target.value))}
        placeholder={fallbackPlaceholder}
      />
    )}
  </div>
);

export const PaymentForm = ({
  form,
  setForm,
  contracts,
  vendors,
  accountants,
  qsBatches,
  unavailableQsCode,
  sitePendingQs,
  t,
}: {
  form: PaymentDraft;
  setForm: React.Dispatch<React.SetStateAction<PaymentDraft>>;
  contracts: PaymentReferencesResponse["contracts"];
  vendors: PaymentReferencesResponse["vendors"];
  accountants: PaymentReferencesResponse["accountants"];
  qsBatches: PaymentReferencesResponse["qsBatches"];
  unavailableQsCode?: string | null;
  sitePendingQs?: PaymentReferencesResponse["pendingQs"];
  t: Translate;
}) => {
  const selectedContract = contracts.find((contract) => contract.id === form.contractId);
  const showNoQsWarning = selectedContract?.requiresQs && !form.constructionQsBatchId;
  const pending = sitePendingQs?.filter(
    (item) => !form.contractId || item.contractId === form.contractId,
  );
  const vendorOptions = selectedContract?.vendorId
    ? vendors.filter((vendor) => vendor.id === selectedContract.vendorId)
    : vendors;
  return (
    <div className="min-w-0 space-y-5">
      <div className="grid min-w-0 gap-4 sm:grid-cols-2">
        <IdChoice
          id="finance-contract"
          label={t("finance.field.payableContract")}
          value={form.contractId}
          available={true}
          options={contracts.map((contract) => ({
            id: contract.id,
            label: `${contract.contractNumber}${contract.vendorName ? ` · ${contract.vendorName}` : ""}`,
          }))}
          placeholder={t("finance.lookup.payableContract")}
          fallbackPlaceholder={t("finance.lookup.contractId")}
          onChange={(value) => {
            const contract = contracts.find((item) => item.id === value);
            setForm((current) => ({
              ...current,
              contractId: value,
              vendorId: contract?.vendorId ?? 0,
              contractPaymentMilestoneId: 0,
              constructionQsBatchId: 0,
            }));
          }}
        />
        <IdChoice
          id="finance-vendor"
          label={t("finance.field.vendor")}
          value={form.vendorId}
          available={true}
          options={vendorOptions.map((vendor) => ({
            id: vendor.id,
            label: `${vendor.vendorCode} · ${vendor.companyName}`,
          }))}
          placeholder={t("finance.lookup.vendor")}
          fallbackPlaceholder={t("finance.lookup.vendorId")}
          onChange={(value) => setForm((current) => ({ ...current, vendorId: value }))}
        />
        {selectedContract?.paymentMilestones.length ? (
          <div className="space-y-2">
            <Label htmlFor="finance-milestone">{t("finance.field.milestone")}</Label>
            <Select
              value={
                form.contractPaymentMilestoneId ? String(form.contractPaymentMilestoneId) : "none"
              }
              onValueChange={(value) =>
                setForm((current) => ({
                  ...current,
                  contractPaymentMilestoneId: value === "none" ? 0 : Number(value),
                }))
              }
            >
              <SelectTrigger id="finance-milestone">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="none">{t("finance.lookup.noMilestone")}</SelectItem>
                {selectedContract.paymentMilestones.map((item) => (
                  <SelectItem key={item.id} value={String(item.id)}>
                    {item.order}. {item.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        ) : null}
        <div className="space-y-2">
          <Label htmlFor="finance-downstream-qs">{t("finance.field.downstreamQs")}</Label>
          <Select
            value={form.constructionQsBatchId ? String(form.constructionQsBatchId) : "none"}
            onValueChange={(value) =>
              setForm((current) => ({
                ...current,
                constructionQsBatchId: value === "none" ? 0 : Number(value),
              }))
            }
          >
            <SelectTrigger
              id="finance-downstream-qs"
              aria-describedby={showNoQsWarning ? "finance-downstream-qs-warning" : undefined}
            >
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="none">{t("finance.lookup.noDownstreamQs")}</SelectItem>
              {form.constructionQsBatchId &&
                !qsBatches.some(
                  (item) =>
                    item.id === form.constructionQsBatchId && item.contractId === form.contractId,
                ) && (
                  <SelectItem value={String(form.constructionQsBatchId)} disabled>
                    {unavailableQsCode ?? `#${form.constructionQsBatchId}`} ·{" "}
                    {t("finance.lookup.qsUnavailable")}
                  </SelectItem>
                )}
              {qsBatches
                .filter((item) => item.contractId === form.contractId)
                .map((item) => (
                  <SelectItem key={item.id} value={String(item.id)}>
                    {item.code} · {formatNumber(item.certifiedAmount)}
                  </SelectItem>
                ))}
            </SelectContent>
          </Select>
          {showNoQsWarning && (
            <div id="finance-downstream-qs-warning">
              <InlineWarning
                message={t(sitePendingQs ? "finance.site.qsRequired" : "finance.qs.draftWarning")}
              />
              {!!pending?.length && (
                <ul className="mt-2 space-y-1 text-sm text-muted-foreground">
                  {pending.map((item) => (
                    <li key={item.id}>
                      {item.code} ? {t(`construction.qs.status.${item.status}`)}
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
          <p className="text-sm text-muted-foreground">{t("finance.lookup.qsApprovalHint")}</p>
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-invoice-number">{t("finance.field.invoiceNumber")}</Label>
          <Input
            id="finance-invoice-number"
            maxLength={120}
            value={form.supplierInvoiceNumber}
            onChange={(event) =>
              setForm((current) => ({ ...current, supplierInvoiceNumber: event.target.value }))
            }
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-invoice-date">{t("finance.field.invoiceDate")}</Label>
          <Input
            id="finance-invoice-date"
            type="date"
            value={form.invoiceDate}
            onChange={(event) =>
              setForm((current) => ({ ...current, invoiceDate: event.target.value }))
            }
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-invoice-amount">{t("finance.field.amount")}</Label>
          <Input
            id="finance-invoice-amount"
            type="number"
            min={0.01}
            step="any"
            value={form.invoiceAmount || ""}
            onChange={(event) =>
              setForm((current) => ({ ...current, invoiceAmount: Number(event.target.value) }))
            }
          />
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-currency">{t("finance.field.currency")}</Label>
          <p id="finance-currency" className="pt-2 text-sm font-medium">
            {form.currency}
          </p>
        </div>
        <div className="space-y-2">
          <Label htmlFor="finance-received">{t("finance.field.receivedAt")}</Label>
          <Input
            id="finance-received"
            type="datetime-local"
            value={form.receivedAt}
            onChange={(event) =>
              setForm((current) => ({ ...current, receivedAt: event.target.value }))
            }
          />
        </div>
        <IdChoice
          id="finance-accountant"
          label={t("finance.field.accountant")}
          value={form.assignedAccountantUserId}
          available={true}
          options={accountants.map((user) => ({
            id: user.id,
            ...personOption(user, t),
          }))}
          placeholder={t("finance.lookup.accountant")}
          fallbackPlaceholder={t("finance.lookup.userId")}
          onChange={(value) =>
            setForm((current) => ({ ...current, assignedAccountantUserId: value }))
          }
        />
      </div>
      {sitePendingQs === undefined && (
        <div className="space-y-3">
          <div className="flex items-center justify-between gap-3">
            <div>
              <span>{t("finance.field.attachments")}</span>
              <p className="text-xs text-muted-foreground">{t("finance.attachment.help")}</p>
            </div>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={form.attachments.length >= 20}
              onClick={() =>
                setForm((current) => ({
                  ...current,
                  attachments: [...current.attachments, emptyAttachment()],
                }))
              }
            >
              <Plus className="mr-2 h-4 w-4" />
              {t("finance.action.addAttachment")}
            </Button>
          </div>
          {form.attachments.map((attachment, index) => (
            <div className="grid gap-3 border-t pt-3 sm:grid-cols-[1fr_2fr_auto]" key={index}>
              <FieldScope className="space-y-2">
                <Label>{t("finance.field.fileName")}</Label>
                <Input
                  maxLength={260}
                  value={attachment.fileName}
                  onChange={(event) =>
                    setForm((current) => ({
                      ...current,
                      attachments: current.attachments.map((item, itemIndex) =>
                        itemIndex === index ? { ...item, fileName: event.target.value } : item,
                      ),
                    }))
                  }
                />
              </FieldScope>
              <FieldScope className="space-y-2">
                <Label>{t("finance.field.filePath")}</Label>
                <Input
                  maxLength={500}
                  value={attachment.filePath}
                  placeholder="/documents/invoice.pdf"
                  onChange={(event) =>
                    setForm((current) => ({
                      ...current,
                      attachments: current.attachments.map((item, itemIndex) =>
                        itemIndex === index ? { ...item, filePath: event.target.value } : item,
                      ),
                    }))
                  }
                />
              </FieldScope>
              <Button
                className="self-end"
                type="button"
                variant="ghost"
                size="icon"
                aria-label={t("finance.action.removeAttachment")}
                onClick={() =>
                  setForm((current) => ({
                    ...current,
                    attachments: current.attachments.filter((_, itemIndex) => itemIndex !== index),
                  }))
                }
              >
                <X className="h-4 w-4" />
              </Button>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};
