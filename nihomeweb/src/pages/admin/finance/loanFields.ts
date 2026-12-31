import { useQuery } from "@tanstack/react-query";

import { useI18n } from "@/lib/i18n";
import { loansApi } from "@/services/admin/financeApi";

import type { LoanField, LoanValues } from "./LoanForm";

const METHODS = ["PerDrawdown", "CreditLine"];
const CURRENCIES = ["VND", "USD"];

/** The loan contract fields, shared by the create and edit forms. */
export function useLoanFields(withReason: boolean): LoanField[] {
  const { t } = useI18n();
  const people = useQuery({
    queryKey: ["loan-people"],
    queryFn: async () => (await loansApi.people()).data,
  });
  const fields: LoanField[] = [
    { name: "number", required: true, maxLength: 100 },
    { name: "lender", required: true, maxLength: 200 },
    { name: "signedOn", type: "date", required: true },
    { name: "expiresOn", type: "date", required: true },
    {
      name: "method",
      type: "select",
      required: true,
      options: METHODS.map((value) => ({ value, label: t(`loans.method.${value}`) })),
    },
    {
      name: "currency",
      type: "select",
      required: true,
      options: CURRENCIES.map((value) => ({ value, label: value })),
    },
    { name: "amount", type: "money", required: true },
    {
      name: "followerUserId",
      type: "select",
      options: (people.data ?? []).map((person) => ({
        value: String(person.id),
        label: person.name,
      })),
    },
    { name: "purpose", type: "textarea", required: true, maxLength: 500 },
    { name: "interestTerms", type: "textarea", maxLength: 1000 },
    { name: "collateral", type: "textarea", maxLength: 1000 },
    { name: "note", type: "textarea", maxLength: 2000 },
  ];
  return withReason ? [...fields, { name: "reason", type: "textarea", maxLength: 500 }] : fields;
}

export const loanBody = (values: LoanValues) => ({
  ...values,
  followerUserId: values.followerUserId ? Number(values.followerUserId) : null,
});
