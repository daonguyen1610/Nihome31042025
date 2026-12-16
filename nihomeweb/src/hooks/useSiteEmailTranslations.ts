import { useCallback, useEffect, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { EMPTY_EMAIL_TEXT, TRANSLATED_EMAIL_LANGUAGES } from "@/lib/emailLanguages";
import { adminApi } from "@/services/adminApi";
import type { EmailText, EmailTexts } from "@/services/admin/emailTemplateTranslationsApi";

/**
 * The English, Chinese and Japanese texts of the site emails (OTP, quote and contract reminders), loaded once and saved with the
 * page's own save button. `texts[code][language]` is what ADMIN typed; an empty pair means "send Vietnamese".
 */
export function useSiteEmailTranslations() {
  const uiError = useUiError();
  const [texts, setTexts] = useState<Record<string, EmailTexts>>({});
  const [error, setError] = useState("");

  const reload = useCallback(async () => {
    try {
      setTexts((await adminApi.listSiteEmailTranslations()).data);
      setError("");
    } catch (reason) {
      setError(uiError(reason));
    }
  }, [uiError]);

  useEffect(() => {
    void reload();
  }, [reload]);

  const textOf = (code: string, language: string): EmailText =>
    texts[code]?.[language] ?? EMPTY_EMAIL_TEXT;

  const change = (code: string, language: string, part: Partial<EmailText>) =>
    setTexts((all) => ({
      ...all,
      [code]: {
        ...all[code],
        [language]: { ...(all[code]?.[language] ?? EMPTY_EMAIL_TEXT), ...part },
      },
    }));

  /** Saves every language of the given emails; the server refuses a text that breaks the rules of the Vietnamese one. */
  const save = async (codes: string[]) => {
    for (const code of codes) {
      const response = await adminApi.saveSiteEmailTranslations(
        code,
        Object.fromEntries(
          TRANSLATED_EMAIL_LANGUAGES.map((item) => [item.code, textOf(code, item.code)]),
        ),
      );
      setTexts(response.data);
    }
  };

  return { texts, error, reload, textOf, change, save };
}
