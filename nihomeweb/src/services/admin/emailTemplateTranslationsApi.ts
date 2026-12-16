import api from "@/lib/api";

export type EmailText = { subject: string; body: string };
/** ADMIN-written texts of one site email by language (en, zh, ja); a language left out sends the Vietnamese text. */
export type EmailTexts = Record<string, EmailText>;

export const emailTemplateTranslationsApi = {
  listSiteEmailTranslations: () =>
    api.get<Record<string, EmailTexts>>("/email-template-translations"),
  saveSiteEmailTranslations: (code: string, translations: EmailTexts) =>
    api.put<Record<string, EmailTexts>>(`/email-template-translations/${code}`, { translations }),
};
