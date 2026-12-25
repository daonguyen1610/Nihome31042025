import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CalendarClock } from "lucide-react";
import { PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { myWorkApi } from "@/services/admin/myWorkApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

const SECTION = "weekly-summary-time";
const QUERY_KEY = ["settings", SECTION];

export default function WeeklySummaryTime() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.settingsManage);
  const client = useQueryClient();
  const [draft, setDraft] = useState<string | null>(null);
  const [invalid, setInvalid] = useState(false);
  const setting = useQuery({
    queryKey: QUERY_KEY,
    queryFn: async () => (await myWorkApi.weeklySummaryTime()).data,
    retry: false,
  });
  const save = useMutation({
    mutationFn: myWorkApi.setWeeklySummaryTime,
    onSuccess: ({ data }) => {
      client.setQueryData(QUERY_KEY, data);
      setDraft(null);
      toast({ title: t("meetings.settings.saved") });
    },
  });
  const time = draft ?? setting.data?.time ?? "";

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (save.isPending || !canManage) return;
    setInvalid(!time);
    if (time) save.mutate(time);
  }

  return (
    <SettingsSection
      sectionKey={SECTION}
      icon={CalendarClock}
      title={t("meetings.settings.title")}
      description={t("meetings.settings.hint")}
    >
      {setting.isError ? (
        <PageError message={uiError(setting.error)} onRetry={() => void setting.refetch()} />
      ) : !setting.data ? (
        <PageLoading />
      ) : (
        <form noValidate onSubmit={submit} className="space-y-4">
          <FieldScope className="space-y-1.5">
            <Label>{t("meetings.settings.label")}</Label>
            <Input
              type="time"
              required
              value={time}
              className="max-w-40"
              aria-describedby={settingsSectionDescriptionId(SECTION)}
              aria-invalid={invalid || save.isError}
              disabled={save.isPending || !canManage}
              onChange={(event) => {
                setDraft(event.target.value);
                setInvalid(false);
                save.reset();
              }}
            />
          </FieldScope>
          {(invalid || save.isError) && (
            <p role="alert" className="text-sm text-destructive">
              {invalid ? t("meetings.error.summaryTime") : uiError(save.error)}
            </p>
          )}
          <Button
            variant={time === setting.data.time ? "outline" : "default"}
            type="submit"
            disabled={save.isPending || !canManage}
          >
            {t(save.isPending ? "common.saving" : "common.save")}
          </Button>
        </form>
      )}
    </SettingsSection>
  );
}
