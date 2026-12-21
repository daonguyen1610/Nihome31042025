import { useContext, useId } from "react";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useI18n } from "@/lib/i18n";
import { ConstructionProjectFilterContext } from "./constructionProjectFilterContext";

export function ConstructionProjectFilter({
  compact,
  onChange,
}: {
  compact?: boolean;
  onChange?: () => void;
}) {
  const { t } = useI18n();
  const id = useId();
  const filter = useContext(ConstructionProjectFilterContext);
  if (!filter) return null;

  const label = t("construction.common.operationalProject");
  const all = t("siteDiary.filter.allProjects");
  return (
    <div className="min-w-0 space-y-1.5">
      {!compact && <Label htmlFor={id}>{label}</Label>}
      <SearchableSelect
        id={id}
        data-testid={filter.testId}
        ariaLabel={label}
        value={filter.projectId?.toString() ?? "all"}
        options={[
          { value: "all", label: all },
          ...filter.projects.map(({ id, code, name }) => ({
            value: String(id),
            label: code ? `${code} · ${name}` : name,
          })),
        ]}
        onChange={(value) => {
          filter.select(value);
          onChange?.();
        }}
        searchValue={filter.search}
        onSearchValueChange={filter.setSearch}
        shouldFilter={false}
        loading={filter.loading}
        loadingText={t("common.loading")}
        placeholder={all}
        searchPlaceholder={t("common.search")}
      />
    </div>
  );
}
