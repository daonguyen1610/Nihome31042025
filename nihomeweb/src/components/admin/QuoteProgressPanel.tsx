import { quoteStatusLabelKey } from "@/lib/crmStatusStyles";
import type { ReactNode } from "react";
import { WorkflowStep } from "@/components/admin/WorkflowStep";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  getQuoteProgress,
  QUOTE_PROGRESS_STEPS,
  type QuoteProgressInput,
} from "@/lib/quoteProgress";

/** Who decides the internal approval now: the current step of the quote's approval chain. */
export interface QuoteCurrentApproval {
  name: string;
  role: string;
  current: number;
  total: number;
  /** False when that person can no longer approve, so Sales takes the quote back. */
  available: boolean;
}

/** Shows which step of the quote flow the quotation is at, who acts next and what to press. */
export function QuoteProgressPanel({
  currentApproval,
  contractNumber,
  archived,
  fileQuote,
  hasProject,
  children,
  ...props
}: QuoteProgressInput & {
  /** An archived quote is read only, so there is nothing to press until it is restored. */
  archived?: boolean;
  fileQuote?: boolean;
  hasProject?: boolean;
  currentApproval?: QuoteCurrentApproval;
  contractNumber?: string;
  /** Who is asked to approve, shown under the next action. */
  children?: ReactNode;
}) {
  const { t } = useI18n();
  const steps = fileQuote
    ? QUOTE_PROGRESS_STEPS.filter(
        (step) => step === "output" || step === "internal" || (step === "finance" && hasProject),
      )
    : QUOTE_PROGRESS_STEPS;
  const progress =
    fileQuote && props.status === "Approved" && (!hasProject || props.financeApproved)
      ? { kind: "done" as const }
      : getQuoteProgress({ ...props, priceSourceReady: fileQuote || props.priceSourceReady });
  // The internal approval follows the chain in Cấu hình → Luồng duyệt, so its owner is
  // the current step's role once sent, and "the workflow's approvers" before.
  const ownerOf = (step: string) =>
    step === "internal"
      ? (currentApproval?.role ?? t("quotes.progress.owner.internalChain"))
      : t(`quotes.progress.owner.${step}`);
  const currentIndex =
    progress.kind === "active"
      ? steps.indexOf(progress.step)
      : progress.kind === "done"
        ? steps.length
        : -1;
  const nextText = archived
    ? t("recordArchive.error.readOnly")
    : progress.kind === "active"
      ? progress.step === "internal" && currentApproval?.available === false
        ? t("quotes.progress.next.internalBlocked", { name: currentApproval.name })
        : progress.step === "internal"
          ? t("quotes.progress.next.internalStep", {
              name: currentApproval?.name ?? "—",
              role: ownerOf("internal"),
              current: currentApproval?.current ?? 1,
              total: currentApproval?.total ?? 1,
            })
          : t(
              progress.ready
                ? `quotes.progress.next.${progress.step}Ready`
                : fileQuote && progress.step === "output"
                  ? "quotes.progress.next.fileOutput"
                  : `quotes.progress.next.${progress.step}`,
            )
      : progress.kind === "done"
        ? contractNumber
          ? t(fileQuote ? "quotes.progress.fileContract" : "quotes.progress.doneWithContract", {
              number: contractNumber,
            })
          : t(
              !fileQuote
                ? "quotes.progress.done"
                : hasProject
                  ? "quotes.progress.fileApproved"
                  : "quotes.progress.fileApprovedNoProject",
            )
        : t("quotes.progress.stopped", { status: t(quoteStatusLabelKey(props.status)) });

  const hasList = progress.kind !== "stopped";

  return (
    <section
      aria-label={t("quotes.progress.title")}
      className="erp-surface mb-4 rounded-xl border border-border/80 bg-card p-4 md:p-5"
      data-testid="quote-progress"
    >
      <div
        className={cn(hasList && "lg:grid lg:grid-cols-[minmax(0,18rem)_minmax(0,1fr)] lg:gap-6")}
      >
        <div className={cn("min-w-0", hasList && "lg:border-l lg:border-border/80 lg:pl-6")}>
          {progress.kind === "active" && (
            <p className="mb-1 text-sm font-medium text-foreground sm:hidden">
              {t("quotes.progress.stepOf", {
                current: currentIndex + 1,
                total: steps.length,
                step: t(`quotes.progress.step.${progress.step}`),
                owner: ownerOf(progress.step),
              })}
            </p>
          )}
          <p className="text-sm text-foreground">{nextText}</p>
          {children}
        </div>
        {hasList && (
          <ol className="hidden space-y-2 sm:mt-4 sm:block sm:border-t sm:border-border/80 sm:pt-4 lg:order-first lg:mt-0 lg:border-t-0 lg:pt-0">
            {steps.map((step, index) => (
              <WorkflowStep
                key={step}
                state={index < currentIndex ? "done" : index === currentIndex ? "current" : "next"}
                marker={index + 1}
              >
                {t(`quotes.progress.step.${step}`)}
                <span className="text-xs font-normal text-muted-foreground">
                  {" "}
                  · {ownerOf(step)}
                </span>
              </WorkflowStep>
            ))}
          </ol>
        )}
      </div>
    </section>
  );
}
