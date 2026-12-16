import { Check } from "lucide-react";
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
  ...props
}: QuoteProgressInput & { currentApproval?: QuoteCurrentApproval; contractNumber?: string }) {
  const { t } = useI18n();
  const progress = getQuoteProgress(props);
  // The internal approval follows the chain in Cấu hình → Luồng duyệt, so its owner is
  // the current step's role once sent, and "the workflow's approvers" before.
  const ownerOf = (step: string) =>
    step === "internal"
      ? (currentApproval?.role ?? t("quotes.progress.owner.internalChain"))
      : t(`quotes.progress.owner.${step}`);
  const currentIndex =
    progress.kind === "active"
      ? progress.index
      : progress.kind === "done"
        ? QUOTE_PROGRESS_STEPS.length
        : -1;
  const nextText =
    progress.kind === "active"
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
                : `quotes.progress.next.${progress.step}`,
            )
      : progress.kind === "done"
        ? contractNumber
          ? t("quotes.progress.doneWithContract", { number: contractNumber })
          : t("quotes.progress.done")
        : t("quotes.progress.stopped", { status: t(`quotes.status.${props.status}`) });

  return (
    <section
      aria-label={t("quotes.progress.title")}
      className="mb-4 rounded-xl border border-border/80 bg-card p-4 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]"
      data-testid="quote-progress"
    >
      {progress.kind === "active" && (
        <p className="mb-1 text-sm font-medium text-foreground sm:hidden">
          {t("quotes.progress.stepOf", {
            current: progress.index + 1,
            total: QUOTE_PROGRESS_STEPS.length,
            step: t(`quotes.progress.step.${progress.step}`),
            owner: ownerOf(progress.step),
          })}
        </p>
      )}
      {progress.kind !== "stopped" && (
        <ol className="hidden gap-2 overflow-x-auto pb-1 sm:flex">
          {QUOTE_PROGRESS_STEPS.map((step, index) => {
            const done = index < currentIndex;
            const current = index === currentIndex;
            return (
              <li
                key={step}
                aria-current={current ? "step" : undefined}
                className={cn(
                  "flex min-w-[8.5rem] flex-1 items-start gap-2 rounded-lg border px-2.5 py-2 text-xs transition-colors",
                  current
                    ? "border-primary/50 bg-primary/[0.06] shadow-[0_2px_8px_-3px_rgba(217,30,54,0.16)]"
                    : done
                      ? "border-emerald-200/80 bg-emerald-50/55"
                      : "border-border/70 bg-muted/20",
                )}
              >
                <span
                  className={cn(
                    "mt-0.5 flex h-5 w-5 shrink-0 items-center justify-center rounded-full border font-mono text-[11px] font-semibold",
                    current
                      ? "border-primary bg-primary text-primary-foreground"
                      : done
                        ? "border-emerald-600 bg-emerald-600 text-white"
                        : "border-border bg-card text-muted-foreground",
                  )}
                  aria-hidden
                >
                  {done ? <Check className="h-3 w-3" /> : index + 1}
                </span>
                <span className="min-w-0">
                  <span className="block font-medium text-foreground">
                    {t(`quotes.progress.step.${step}`)}
                  </span>
                  <span className="block text-muted-foreground">{ownerOf(step)}</span>
                </span>
              </li>
            );
          })}
        </ol>
      )}
      <p className={cn("text-sm text-foreground", progress.kind !== "stopped" && "mt-2.5")}>
        {nextText}
      </p>
    </section>
  );
}
