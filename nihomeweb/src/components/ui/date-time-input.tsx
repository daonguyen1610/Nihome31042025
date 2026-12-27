import * as React from "react";
import { dateTimeLocalToIso } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";

/** A datetime-local input that names a time daylight saving skips in the company time zone. */
export const DateTimeInput = React.forwardRef<
  HTMLInputElement,
  React.InputHTMLAttributes<HTMLInputElement>
>(({ onChange, ...props }, ref) => {
  const { t } = useI18n();
  return (
    <input
      {...props}
      ref={ref}
      onChange={(event) => {
        const { target } = event;
        const skipped = Boolean(target.value) && dateTimeLocalToIso(target.value) === null;
        target.setCustomValidity(skipped ? t("common.validation.skippedTime") : "");
        if (skipped) target.reportValidity();
        onChange?.(event);
      }}
    />
  );
});
DateTimeInput.displayName = "DateTimeInput";
