import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useState } from "react";
import { Save, RotateCcw, ChevronDown } from "lucide-react";
import { PageHeader } from "@/components/admin/ListLayout";
import { PageLoading } from "@/components/PageState";
import AdminLayout from "@/components/layout/AdminLayout";
import ApprovalEmailTemplateConfig from "@/components/admin/ApprovalEmailTemplateConfig";
import ContractReminderTemplateConfig from "@/components/admin/ContractReminderTemplateConfig";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { adminApi } from "@/services/adminApi";
import { useSearchParams } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import EmailTemplateEditor from "@/components/admin/EmailTemplateEditor";
import { EmailLanguageTabs } from "@/components/admin/EmailLanguageTabs";
import { useSiteEmailTranslations } from "@/hooks/useSiteEmailTranslations";
import { SiteEmailTemplateCodes } from "@/lib/siteEmailTemplateCodes";
import { EMAIL_LANGUAGES } from "@/lib/emailLanguages";

type TabType =
  | "cmSchedule"
  | "application"
  | "otp"
  | "quote"
  | "projectSchedule"
  | "quoteApproval"
  | "quoteDecision"
  | "contract"
  | "approval"
  | "approvalQueue";

const startsWithAny =
  (prefixes: string[]) =>
  (code: string): boolean =>
    prefixes.some((prefix) => code.startsWith(prefix));

/** Entries whose templates live in the shared approval email queue, with the codes each shows. */
const FLOW_CODES: Partial<Record<TabType, string[]>> = {
  quoteApproval: ["quote.approval-requested"],
  quoteDecision: ["quote.approved", "quote.rejected"],
  projectSchedule: ["project-schedule."],
  cmSchedule: ["cm-schedule."],
  approval: ["input-price-offer.", "work-package-boq.", "finance-review."],
};
const FLOW_FILTERS = Object.fromEntries(
  Object.entries(FLOW_CODES).map(([tab, prefixes]) => [tab, startsWithAny(prefixes)]),
) as Partial<Record<TabType, (code: string) => boolean>>;
const inSomeFlow = startsWithAny(Object.values(FLOW_CODES).flat());
// The approval flow entry keeps every other code of the shared queue.
FLOW_FILTERS.approvalQueue = (code) => !inSomeFlow(code);

const usesCustomEditor = (tab: TabType) => tab === "contract" || tab in FLOW_FILTERS;
const FLOW_TABS = Object.entries(FLOW_FILTERS) as [TabType, (code: string) => boolean][];

/**
 * Templates grouped by the business area that sends them. Each keeps its
 * existing name (the accessible name) and gains one line on when it is sent.
 */
const TEMPLATE_GROUPS: { labelKey: string; tabs: { tab: TabType; nameKey: string }[] }[] = [
  {
    labelKey: "emailTemplate.group.accounts",
    tabs: [
      { tab: "application", nameKey: "a11yUi.applicationTab" },
      { tab: "otp", nameKey: "a11yUi.otpTab" },
    ],
  },
  {
    labelKey: "emailTemplate.group.sales",
    tabs: [
      { tab: "quote", nameKey: "emailTemplate.quote.tab" },
      { tab: "quoteApproval", nameKey: "quotes.approval.templateTab" },
      { tab: "quoteDecision", nameKey: "quotes.approval.decisionTemplateTab" },
    ],
  },
  {
    labelKey: "emailTemplate.group.contracts",
    tabs: [{ tab: "contract", nameKey: "contractReminder.templates" }],
  },
  {
    labelKey: "emailTemplate.group.projects",
    tabs: [
      { tab: "projectSchedule", nameKey: "emailTemplate.schedule.tab" },
      { tab: "cmSchedule", nameKey: "cmSchedule.emailTemplate" },
    ],
  },
  {
    labelKey: "emailTemplate.group.workPackages",
    tabs: [{ tab: "approval", nameKey: "approvalEmail.tab" }],
  },
  {
    labelKey: "emailTemplate.group.approvals",
    tabs: [{ tab: "approvalQueue", nameKey: "approvalQueue.tab" }],
  },
];
const ALL_TEMPLATES = TEMPLATE_GROUPS.flatMap((group) => group.tabs);
const isTab = (value: string | null): value is TabType =>
  ALL_TEMPLATES.some((item) => item.tab === value);

const APPLICATION_TOKENS = [
  { token: "{{siteName}}", desc: "a11yUi.siteName" },
  { token: "{{positionTitle}}", desc: "a11yUi.positionTitle" },
  { token: "{{department}}", desc: "a11yUi.department" },
  { token: "{{candidateName}}", desc: "a11yUi.candidateName" },
  { token: "{{email}}", desc: "a11yUi.email" },
  { token: "{{phone}}", desc: "a11yUi.phone" },
  { token: "{{experienceYears}}", desc: "a11yUi.experienceYears" },
  { token: "{{coverLetter}}", desc: "a11yUi.coverLetter" },
  { token: "{{appliedAt}}", desc: "a11yUi.appliedAt" },
];

const OTP_TOKENS = [
  { token: "{{siteName}}", desc: "a11yUi.siteName" },
  { token: "{{otpCode}}", desc: "a11yUi.otpCode" },
  { token: "{{otpExpireMinutes}}", desc: "a11yUi.otpExpireMinutes" },
];

const QUOTE_TOKENS = [
  "customerName",
  "quoteCode",
  "opportunityName",
  "quoteLines",
  "discountPercent",
  "vatPercent",
  "grandTotal",
  "currency",
  "validUntil",
];
const EmailTemplateConfig = () => {
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const [actionsContainer, setActionsContainer] = useState<HTMLDivElement | null>(null);

  // The chosen template lives in the URL, so a reload or shared link reopens it.
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedTab = searchParams.get("tab");
  const activeTab: TabType = isTab(requestedTab) ? requestedTab : "application";
  const [pickerOpen, setPickerOpen] = useState(false);
  const setActiveTab = (tab: TabType) => {
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.set("tab", tab);
        return next;
      },
      { replace: true },
    );
    setPickerOpen(false);
  };
  const activeTemplate = ALL_TEMPLATES.find((item) => item.tab === activeTab)!;
  const [subject, setSubject] = useState("");
  const [body, setBody] = useState("");
  const [notificationEmail, setNotificationEmail] = useState("");
  const [otpSubject, setOtpSubject] = useState("");
  const [otpBody, setOtpBody] = useState("");
  const [quoteSubject, setQuoteSubject] = useState("");
  const [quoteBody, setQuoteBody] = useState("");
  const [defaultEmailLanguage, setDefaultEmailLanguage] = useState("vi");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  // The OTP and quote emails also have English, Chinese and Japanese texts; the others stay Vietnamese.
  const siteTranslations = useSiteEmailTranslations();
  const [language, setLanguage] = useState("vi");
  useEffect(() => setLanguage("vi"), [activeTab]);
  const translatableCode =
    activeTab === "otp"
      ? SiteEmailTemplateCodes.otp
      : activeTab === "quote"
        ? SiteEmailTemplateCodes.quote
        : null;
  const foreign = translatableCode !== null && language !== "vi";

  const loadTemplates = useCallback(async () => {
    setLoading(true);
    try {
      const res = await adminApi.getEmailTemplates();
      setSubject(res.data.newApplicationEmailSubjectTemplate ?? "");
      setBody(res.data.newApplicationEmailBodyTemplate ?? "");
      setNotificationEmail(res.data.notificationEmail ?? "");
      setOtpSubject(res.data.otpEmailSubjectTemplate ?? "");
      setOtpBody(res.data.otpEmailBodyTemplate ?? "");
      setQuoteSubject(res.data.quoteEmailSubjectTemplate ?? "");
      setQuoteBody(res.data.quoteEmailBodyTemplate ?? "");
      setDefaultEmailLanguage(res.data.defaultEmailLanguage ?? "vi");
    } catch {
      toast({
        title: t("common.error"),
        description: t("emailTemplate.editor.loadFailed"),
        variant: "destructive",
      });
    } finally {
      setLoading(false);
    }
  }, [t, toast]);

  useEffect(() => {
    loadTemplates();
  }, [loadTemplates]);

  const activeBody = activeTab === "application" ? body : activeTab === "otp" ? otpBody : quoteBody;
  const activeSubject =
    activeTab === "application" ? subject : activeTab === "otp" ? otpSubject : quoteSubject;
  const viewText =
    foreign && translatableCode
      ? siteTranslations.textOf(translatableCode, language)
      : { subject: activeSubject, body: activeBody };
  const changeText = (part: { subject?: string; body?: string }) => {
    if (foreign && translatableCode) siteTranslations.change(translatableCode, language, part);
    else if (part.subject !== undefined)
      (activeTab === "application"
        ? setSubject
        : activeTab === "otp"
          ? setOtpSubject
          : setQuoteSubject)(part.subject);
    else if (part.body !== undefined)
      (activeTab === "application" ? setBody : activeTab === "otp" ? setOtpBody : setQuoteBody)(
        part.body,
      );
  };

  const handleSave = async () => {
    const normalizedQuoteBody = quoteBody.toLowerCase();
    if (
      !quoteSubject.trim() ||
      !quoteBody.trim() ||
      !normalizedQuoteBody.includes("{{quotelines}}") ||
      !normalizedQuoteBody.includes("{{grandtotal}}")
    ) {
      toast({
        title: t("common.error"),
        description: t("emailTemplate.quote.required"),
        variant: "destructive",
      });
      return;
    }
    if (!quoteBody.trimStart().startsWith("<")) {
      toast({
        title: t("common.error"),
        description: t("emailTemplate.quote.htmlRequired"),
        variant: "destructive",
      });
      return;
    }
    const quoteTemplateText = `${quoteSubject}\n${quoteBody}`;
    const matchedTokens = [...quoteTemplateText.matchAll(/\{\{(\w+)\}\}/g)];
    const unknownToken = matchedTokens.some(
      (match) => !QUOTE_TOKENS.some((name) => name.toLowerCase() === match[1].toLowerCase()),
    );
    const unmatchedBraces = quoteTemplateText.replace(/\{\{\w+\}\}/g, "");
    if (unknownToken || unmatchedBraces.includes("{{") || unmatchedBraces.includes("}}")) {
      toast({
        title: t("common.error"),
        description: t("emailTemplate.quote.invalidToken"),
        variant: "destructive",
      });
      return;
    }
    setSaving(true);
    try {
      await adminApi.updateEmailTemplates({
        newApplicationEmailSubjectTemplate: subject || null,
        newApplicationEmailBodyTemplate: body || null,
        notificationEmail: notificationEmail || null,
        otpEmailSubjectTemplate: otpSubject || null,
        otpEmailBodyTemplate: otpBody || null,
        quoteEmailSubjectTemplate: quoteSubject,
        quoteEmailBodyTemplate: quoteBody,
        defaultEmailLanguage,
      });
      await siteTranslations.save([SiteEmailTemplateCodes.otp, SiteEmailTemplateCodes.quote]);
      toast({ title: t("form.saved"), description: t("a11yUi.templatesUpdated") });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };

  const handleReset = async () => {
    await Promise.all([loadTemplates(), siteTranslations.reload()]);
    toast({ title: t("a11yUi.restored"), description: t("a11yUi.templatesReloaded") });
  };

  const currentTokens =
    activeTab === "application"
      ? APPLICATION_TOKENS.map((item) => ({ ...item, desc: t(item.desc) }))
      : activeTab === "otp"
        ? OTP_TOKENS.map((item) => ({ ...item, desc: t(item.desc) }))
        : QUOTE_TOKENS.map((name) => ({
            token: `{{${name}}}`,
            desc: t(`emailTemplate.quote.token.${name}`),
          }));

  if (loading) {
    return (
      <AdminLayout>
        <div className="space-y-5">
          <PageHeader title={t("a11yUi.emailTitle")} description={t("emailTemplate.intro")} />
          <PageLoading />
        </div>
      </AdminLayout>
    );
  }

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("a11yUi.emailTitle")}
          description={t("emailTemplate.intro")}
          actions={
            <>
              <div
                className={cn("flex items-center gap-2", usesCustomEditor(activeTab) && "hidden")}
              >
                <Button type="button" variant="outline" onClick={handleReset} disabled={saving}>
                  <RotateCcw className="mr-1.5 h-4 w-4" /> {t("emailTemplate.editor.reset")}
                </Button>
                <Button type="button" onClick={handleSave} disabled={saving}>
                  <Save className="mr-1.5 h-4 w-4" />{" "}
                  {saving ? t("common.saving") : t("common.save")}
                </Button>
              </div>
              <div
                ref={setActionsContainer}
                className={cn("flex items-center gap-2", !usesCustomEditor(activeTab) && "hidden")}
              />
            </>
          }
        />

        <div className="lg:grid lg:grid-cols-[17rem_minmax(0,1fr)] lg:items-start lg:gap-8">
          {/* Phones: one picker naming the template being edited. */}
          <button
            type="button"
            data-testid="email-template-picker"
            aria-expanded={pickerOpen}
            aria-controls="email-template-list"
            onClick={() => setPickerOpen((open) => !open)}
            className="mb-4 flex w-full items-center justify-between gap-3 rounded-md border bg-card px-4 py-3 text-left lg:hidden"
          >
            <span className="min-w-0">
              <span className="block text-xs text-muted-foreground">
                {t("emailTemplate.picker.editing")}
              </span>
              <span className="block font-medium text-foreground">{t(activeTemplate.nameKey)}</span>
            </span>
            <ChevronDown
              className={cn(
                "h-4 w-4 shrink-0 text-muted-foreground transition-transform",
                pickerOpen && "rotate-180",
              )}
              aria-hidden
            />
          </button>
          <nav
            id="email-template-list"
            aria-label={t("emailTemplate.picker.listLabel")}
            className={cn(
              "mb-5 space-y-4 rounded-md border bg-card p-3 lg:sticky lg:top-20 lg:mb-0 lg:block",
              pickerOpen ? "block" : "hidden",
            )}
          >
            {TEMPLATE_GROUPS.map((group) => (
              <div key={group.labelKey} className="space-y-1">
                <h2 className="px-3 text-xs font-medium text-muted-foreground">
                  {t(group.labelKey)}
                </h2>
                <ul className="space-y-0.5">
                  {group.tabs.map(({ tab, nameKey }) => {
                    const active = activeTab === tab;
                    return (
                      <li key={tab}>
                        <button
                          type="button"
                          onClick={() => setActiveTab(tab)}
                          aria-current={active ? "true" : undefined}
                          aria-describedby={`email-template-when-${tab}`}
                          className={cn(
                            "w-full rounded-md px-3 py-2 text-left text-sm transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
                            active
                              ? "bg-muted font-medium text-foreground"
                              : "text-foreground/80 hover:bg-muted/60 hover:text-foreground",
                          )}
                        >
                          {t(nameKey)}
                        </button>
                        <p id={`email-template-when-${tab}`} className="sr-only">
                          {t(`emailTemplate.when.${tab}`)}
                        </p>
                      </li>
                    );
                  })}
                </ul>
              </div>
            ))}
          </nav>

          <section aria-labelledby="email-template-current" className="min-w-0 space-y-4">
            <div>
              {/* On phones the picker above already names the template. */}
              <h2 id="email-template-current" className="hidden text-lg font-semibold lg:block">
                {t(activeTemplate.nameKey)}
              </h2>
              <p className="text-sm text-muted-foreground">
                {t(`emailTemplate.when.${activeTab}`)}
              </p>
            </div>
            <div hidden={activeTab !== "contract"}>
              <ContractReminderTemplateConfig
                active={activeTab === "contract"}
                actionsContainer={actionsContainer}
              />
            </div>
            {FLOW_TABS.map(([tab, show]) => (
              <div key={tab} hidden={activeTab !== tab}>
                <ApprovalEmailTemplateConfig
                  id={tab}
                  active={activeTab === tab}
                  show={show}
                  actionsContainer={actionsContainer}
                />
              </div>
            ))}
            {translatableCode && (
              <div className="max-w-xl space-y-1.5">
                <Label htmlFor="default-email-language">{t("emailTemplate.defaultLanguage")}</Label>
                <select
                  id="default-email-language"
                  className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                  value={defaultEmailLanguage}
                  onChange={(event) => setDefaultEmailLanguage(event.target.value)}
                >
                  {EMAIL_LANGUAGES.map((item) => (
                    <option key={item.code} value={item.code} lang={item.code}>
                      {item.label}
                    </option>
                  ))}
                </select>
                <p className="text-xs text-muted-foreground">
                  {t("emailTemplate.defaultLanguage.hint")}
                </p>
              </div>
            )}
            {translatableCode && (
              <EmailLanguageTabs
                id="email"
                language={language}
                onChange={setLanguage}
                untranslated={foreign && !viewText.subject && !viewText.body}
                onCopyVietnamese={() =>
                  siteTranslations.change(translatableCode, language, {
                    subject: activeSubject,
                    body: activeBody,
                  })
                }
              />
            )}
            {siteTranslations.error && translatableCode && (
              <p role="alert" className="text-sm text-destructive">
                {siteTranslations.error}
              </p>
            )}
            {!usesCustomEditor(activeTab) && (
              <EmailTemplateEditor
                key={`${activeTab}-${language}`}
                id="email"
                subject={viewText.subject}
                body={viewText.body}
                onSubjectChange={(value) => changeText({ subject: value })}
                onBodyChange={(value) => changeText({ body: value })}
                subjectMaxLength={activeTab === "quote" ? 200 : 255}
                bodyMaxLength={activeTab === "quote" ? 8000 : undefined}
                hint={activeTab === "quote" ? t("emailTemplate.quote.hint") : undefined}
                tokens={currentTokens}
                beforeSubject={
                  activeTab === "application" ? (
                    <div className="space-y-1.5">
                      <Label className="text-xs" htmlFor="notification-email">
                        {t("a11yUi.notificationEmail")}
                      </Label>
                      <Input
                        id="notification-email"
                        type="email"
                        value={notificationEmail}
                        onChange={(event) => setNotificationEmail(event.target.value)}
                        placeholder="hr@nihome.vn"
                      />
                      <p className="text-xs text-muted-foreground">
                        {t("a11yUi.notificationEmailHelp")}
                      </p>
                    </div>
                  ) : undefined
                }
              />
            )}
          </section>
        </div>
      </div>
    </AdminLayout>
  );
};

export default EmailTemplateConfig;
