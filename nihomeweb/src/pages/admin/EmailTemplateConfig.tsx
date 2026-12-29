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

type TabType =
  | "cmPreparation"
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
  cmPreparation: ["cm-preparation."],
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
      { tab: "cmPreparation", nameKey: "myWork.approvals.source.CmPreparationChange" },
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
    setSaveError(null);
  };
  const activeTemplate = ALL_TEMPLATES.find((item) => item.tab === activeTab)!;
  const [subject, setSubject] = useState("");
  const [body, setBody] = useState("");
  const [notificationEmail, setNotificationEmail] = useState("");
  const [otpSubject, setOtpSubject] = useState("");
  const [otpBody, setOtpBody] = useState("");
  const [quoteSubject, setQuoteSubject] = useState("");
  const [quoteBody, setQuoteBody] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);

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

  const subjectLimit = activeTab === "quote" ? 200 : 255;
  const quoteBodyLimit = 8000;
  const activeBody = activeTab === "application" ? body : activeTab === "otp" ? otpBody : quoteBody;
  const activeSubject =
    activeTab === "application" ? subject : activeTab === "otp" ? otpSubject : quoteSubject;
  const handleSave = async () => {
    if (saving) return;
    setSaveError(null);
    const normalizedQuoteBody = quoteBody.toLowerCase();
    if (
      !quoteSubject.trim() ||
      !quoteBody.trim() ||
      !normalizedQuoteBody.includes("{{quotelines}}") ||
      !normalizedQuoteBody.includes("{{grandtotal}}")
    ) {
      setSaveError(t("emailTemplate.quote.required"));
      return;
    }
    if (!quoteBody.trimStart().startsWith("<")) {
      setSaveError(t("emailTemplate.quote.htmlRequired"));
      return;
    }
    const quoteTemplateText = `${quoteSubject}\n${quoteBody}`;
    const matchedTokens = [...quoteTemplateText.matchAll(/\{\{(\w+)\}\}/g)];
    const unknownToken = matchedTokens.some(
      (match) => !QUOTE_TOKENS.some((name) => name.toLowerCase() === match[1].toLowerCase()),
    );
    const unmatchedBraces = quoteTemplateText.replace(/\{\{\w+\}\}/g, "");
    if (unknownToken || unmatchedBraces.includes("{{") || unmatchedBraces.includes("}}")) {
      setSaveError(t("emailTemplate.quote.invalidToken"));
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
      });
      toast({ title: t("form.saved"), description: t("a11yUi.templatesUpdated") });
    } catch (error) {
      setSaveError(uiError(error));
    } finally {
      setSaving(false);
    }
  };

  const handleReset = async () => {
    setSaveError(null);
    await loadTemplates();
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
                className={cn(
                  "flex flex-wrap items-center gap-2",
                  usesCustomEditor(activeTab) && "hidden",
                )}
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
                className={cn(
                  "flex flex-wrap items-center gap-2",
                  !usesCustomEditor(activeTab) && "hidden",
                )}
              />
            </>
          }
        />

        <div className="lg:grid lg:grid-cols-[17.5rem_minmax(0,1fr)] lg:items-start lg:gap-7">
          {/* Phones: one picker naming the template being edited. */}
          <button
            type="button"
            data-testid="email-template-picker"
            aria-expanded={pickerOpen}
            aria-controls="email-template-list"
            onClick={() => setPickerOpen((open) => !open)}
            className="erp-surface mb-4 flex w-full items-center justify-between gap-3 rounded-xl px-4 py-3 text-left lg:hidden"
          >
            <span className="min-w-0">
              <span className="block text-[11px] font-semibold text-muted-foreground">
                {t("emailTemplate.picker.editing")}
              </span>
              <span className="block font-semibold text-foreground">
                {t(activeTemplate.nameKey)}
              </span>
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
              "erp-surface mb-5 space-y-4 rounded-xl p-3 lg:sticky lg:top-20 lg:mb-0 lg:block",
              pickerOpen ? "block" : "hidden",
            )}
          >
            {TEMPLATE_GROUPS.map((group) => (
              <div key={group.labelKey} className="space-y-1">
                <h2 className="px-3 text-[11px] font-semibold text-muted-foreground">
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
                            "w-full rounded-lg px-3 py-2 text-left text-sm transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
                            active
                              ? "bg-primary/10 font-semibold text-primary shadow-[inset_2px_0_0_hsl(var(--primary))]"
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
            <div className="erp-surface rounded-xl border-l-[3px] border-l-primary/70 px-4 py-3">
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
            {!usesCustomEditor(activeTab) && (
              <>
                <div className="space-y-1 text-sm text-muted-foreground">
                  <p>{t("emailTemplate.editor.subjectLimit", { limit: subjectLimit })}</p>
                  {activeTab === "quote" && (
                    <p>{t("emailTemplate.editor.quoteLimits", { limit: quoteBodyLimit })}</p>
                  )}
                  {saveError && (
                    <p role="alert" className="text-destructive">
                      {saveError}
                    </p>
                  )}
                </div>
                <EmailTemplateEditor
                  key={activeTab}
                  id="email"
                  subject={activeSubject}
                  body={activeBody}
                  onSubjectChange={
                    activeTab === "application"
                      ? setSubject
                      : activeTab === "otp"
                        ? setOtpSubject
                        : setQuoteSubject
                  }
                  onBodyChange={
                    activeTab === "application"
                      ? setBody
                      : activeTab === "otp"
                        ? setOtpBody
                        : setQuoteBody
                  }
                  subjectMaxLength={subjectLimit}
                  bodyMaxLength={activeTab === "quote" ? quoteBodyLimit : undefined}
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
              </>
            )}
          </section>
        </div>
      </div>
    </AdminLayout>
  );
};

export default EmailTemplateConfig;
