import { ArrowLeft, ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";
import { useI18n } from "@/lib/i18n";

export function ControlCode({ code }: { code: string }) {
  return (
    <span className="inline-block max-w-full break-words rounded-md border border-info/30 bg-info-soft px-2 py-0.5 font-mono text-xs font-medium text-info-strong">
      {code}
    </span>
  );
}

export function ControlBack({
  to,
  label,
  customer,
}: {
  to: string;
  label: string;
  customer: string | null | undefined;
}) {
  const { t } = useI18n();
  return (
    <nav
      aria-label={label}
      className="flex flex-wrap items-center gap-x-2 gap-y-1 text-sm text-muted-foreground"
    >
      <Link
        to={to}
        className="inline-flex min-h-9 items-center gap-1.5 rounded-md font-medium text-foreground hover:text-primary focus-visible:ring-2 focus-visible:ring-ring"
      >
        <ArrowLeft className="h-4 w-4" aria-hidden />
        {t("common.back")}
      </Link>
      {customer && (
        <>
          <ChevronRight aria-hidden className="h-4 w-4" />
          <span className="min-w-0 break-words">{customer}</span>
        </>
      )}
    </nav>
  );
}

export function ControlProject({ code, name }: { code: string; name: string }) {
  return (
    <div className="flex flex-wrap items-center gap-2 text-sm">
      <ControlCode code={code} />
      <span className="min-w-0 break-words text-muted-foreground">{name}</span>
    </div>
  );
}
