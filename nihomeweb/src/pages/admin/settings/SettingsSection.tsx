import type { ReactNode } from "react";
import type { LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
import { settingsSectionDescriptionId, settingsSectionId } from "./settingsSectionIds";

type SettingsSectionProps = {
  sectionKey: string;
  icon: LucideIcon;
  title: string;
  description?: string;
  children: ReactNode;
  className?: string;
};

/**
 * One ruled section of the general settings sheet. Sections share a single
 * frame, so the divider lives here and the first section drops it.
 */
const SettingsSection = ({
  sectionKey,
  icon: Icon,
  title,
  description,
  children,
  className,
}: SettingsSectionProps) => {
  const titleId = `${settingsSectionId(sectionKey)}-title`;
  const descriptionId = settingsSectionDescriptionId(sectionKey);

  return (
    <section
      id={settingsSectionId(sectionKey)}
      aria-labelledby={titleId}
      className={cn(
        "scroll-mt-24 border-t px-4 py-6 transition-colors first:border-t-0 data-[arrived=true]:bg-muted/60 sm:px-6 lg:grid lg:grid-cols-[minmax(0,22rem)_minmax(0,1fr)] lg:items-start lg:gap-10",
        className,
      )}
    >
      <header className="flex items-start gap-3.5">
        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-danger-soft text-brand ring-1 ring-inset ring-danger/30">
          <Icon className="h-4 w-4" aria-hidden="true" />
        </span>
        <div className="min-w-0">
          <h2 id={titleId} className="text-base font-semibold tracking-tight text-foreground">
            {title}
          </h2>
          {description ? (
            <p id={descriptionId} className="mt-1 max-w-2xl text-sm text-muted-foreground">
              {description}
            </p>
          ) : null}
        </div>
      </header>
      <div className="mt-5 min-w-0 lg:mt-0">{children}</div>
    </section>
  );
};

export default SettingsSection;
