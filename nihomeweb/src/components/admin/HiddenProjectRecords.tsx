import { useI18n } from "@/lib/i18n";

export function HiddenProjectRecords({ kind }: { kind: "opportunities" | "quotes" | "contracts" }) {
  const { t } = useI18n();
  return (
    <p className="max-w-[75ch] text-sm text-muted-foreground">
      {t("operationalProjects.related.hidden", {
        records: t(`operationalProjects.related.${kind}`),
      })}
    </p>
  );
}
