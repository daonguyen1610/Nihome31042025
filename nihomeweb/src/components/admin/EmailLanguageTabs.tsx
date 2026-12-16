import { useI18n } from "@/lib/i18n";
import { EMAIL_LANGUAGES } from "@/lib/emailLanguages";
import { Label } from "@/components/ui/label";
import { Tabs, TabsList, TabsTrigger } from "@/components/ui/tabs";

/** Tabs that pick the language of the text being edited, and a note when that language is not written yet. */
export function EmailLanguageTabs({
  id,
  language,
  onChange,
  untranslated,
  onCopyVietnamese,
}: {
  id: string;
  language: string;
  onChange: (language: string) => void;
  untranslated: boolean;
  /** Starts a translation from the Vietnamese text, which keeps the layout of the email. */
  onCopyVietnamese?: () => void;
}) {
  const { t } = useI18n();
  return (
    <div className="space-y-1.5">
      <p id={`${id}-language`} className="text-sm font-medium leading-none">
        {t("approvalQueue.language")}
      </p>
      <Tabs value={language} onValueChange={onChange}>
        <TabsList aria-labelledby={`${id}-language`}>
          {EMAIL_LANGUAGES.map((item) => (
            <TabsTrigger key={item.code} value={item.code} lang={item.code}>
              {item.label}
            </TabsTrigger>
          ))}
        </TabsList>
      </Tabs>
      {untranslated && (
        <p role="status" className="text-sm text-muted-foreground">
          {t("approvalQueue.untranslated")}
          {onCopyVietnamese && (
            <>
              {" "}
              <button
                type="button"
                className="font-medium text-primary underline underline-offset-4 hover:text-primary/80"
                onClick={onCopyVietnamese}
              >
                {t("approvalQueue.copyVietnamese")}
              </button>
            </>
          )}
        </p>
      )}
    </div>
  );
}
