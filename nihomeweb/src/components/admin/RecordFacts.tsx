import { useId, type ReactNode } from "react";

export function RecordFacts({
  title,
  groups,
}: {
  title: string;
  groups: { title: string; facts: { label: string; value: ReactNode }[] }[];
}) {
  const heading = useId();
  return (
    <aside
      aria-labelledby={heading}
      className="erp-surface min-w-0 rounded-xl border border-border/80 bg-card p-4 sm:p-5"
    >
      <h2 id={heading} className="text-lg font-semibold leading-7">
        {title}
      </h2>
      <div className="mt-3 grid gap-x-5 gap-y-4 sm:grid-cols-2 xl:grid-cols-1">
        {groups.map((group) => (
          <div key={group.title} className="min-w-0 space-y-2 border-t border-border pt-3">
            <h3 className="text-sm font-semibold">{group.title}</h3>
            <dl className="space-y-2 text-sm">
              {group.facts.map(({ label, value }) => (
                <div key={label} className="grid grid-cols-[minmax(0,2fr)_minmax(0,3fr)] gap-3">
                  <dt className="break-words text-muted-foreground">{label}</dt>
                  <dd className="break-words font-medium">{value ?? "—"}</dd>
                </div>
              ))}
            </dl>
          </div>
        ))}
      </div>
    </aside>
  );
}
