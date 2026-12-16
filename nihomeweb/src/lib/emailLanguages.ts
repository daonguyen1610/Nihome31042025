import type { EmailText } from "@/services/admin/emailTemplateTranslationsApi";

/** Vietnamese is the source text; the other languages are written by ADMIN and fall back to it when empty. */
export const EMAIL_LANGUAGES = [
  { code: "vi", label: "Tiếng Việt" },
  { code: "en", label: "English" },
  { code: "zh", label: "中文" },
  { code: "ja", label: "日本語" },
] as const;
export const TRANSLATED_EMAIL_LANGUAGES = EMAIL_LANGUAGES.filter((item) => item.code !== "vi");
export const EMPTY_EMAIL_TEXT: EmailText = { subject: "", body: "" };
