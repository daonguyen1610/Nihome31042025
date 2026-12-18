import { useEffect, useMemo, useState } from "react";
import { FilePlus2, Search } from "lucide-react";
import { PageEmpty, PageNoMatches } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { InfoTip } from "@/components/ui/info-tip";
import { Input } from "@/components/ui/input";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { matchesAllTerms } from "@/lib/searchMatch";
import { adminApi, type QaQcTemplateResponse } from "@/services/adminApi";
import { QaQcTemplateFormDialog } from "./QaQcTemplateFormDialog";
import { QaQcTemplateList } from "./QaQcTemplateList";
import { parseQaQcTemplateSchema } from "./qaQcChecklist";
import { groupQaQcTemplates } from "./qaQcTemplateGroups";
import {
  blankQaQcTemplateSeed,
  type QaQcTemplateSeed,
  type QaQcTemplateValues,
} from "./qaQcTemplateSeed";

export function QaQcTemplatesSection({
  projectId,
  onChanged,
}: {
  projectId: number;
  onChanged?: () => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.constructionQaQcTemplateManage);
  const [templates, setTemplates] = useState<QaQcTemplateResponse[]>([]);
  const [seed, setSeed] = useState<QaQcTemplateSeed | null>(null);
  const [acting, setActing] = useState(false);
  const [search, setSearch] = useState("");

  useEffect(() => {
    let active = true;
    void adminApi
      .listQaQcTemplates(projectId)
      .then(({ data }) => {
        if (active) setTemplates(data ?? []);
      })
      .catch(() => {
        /* non-fatal */
      });
    return () => {
      active = false;
    };
  }, [projectId]);

  const groups = useMemo(() => groupQaQcTemplates(templates), [templates]);
  const shown = useMemo(
    () => groups.filter((group) => matchesAllTerms(`${group.code} ${group.name}`, search)),
    [groups, search],
  );

  const fail = (cause: unknown) =>
    toast({ variant: "destructive", title: uiError(cause, t("construction.common.actionError")) });

  const openNewVersion = (template: QaQcTemplateResponse) => {
    try {
      setSeed({
        versionOf: { code: template.code },
        code: template.code,
        nameVi: template.nameVi,
        items: parseQaQcTemplateSchema(template.schemaJson),
      });
    } catch {
      toast({ variant: "destructive", title: t("construction.qaQc.invalidSchemaJson") });
    }
  };

  const save = async ({ code, nameVi, schemaJson }: QaQcTemplateValues) => {
    setActing(true);
    try {
      const { data } = await adminApi.createQaQcTemplate(projectId, {
        code,
        nameVi,
        // Vietnamese is the source language; other languages are managed in
        // Content translations, so start every language field from the source.
        name: nameVi,
        nameZh: nameVi,
        nameJa: nameVi,
        schemaJson,
      });
      setTemplates((current) => [...current, data]);
      toast({
        title: t(
          seed?.versionOf
            ? "construction.qaQc.versionCreated"
            : "construction.qaQc.templateCreated",
        ),
      });
      setSeed(null);
      onChanged?.();
    } catch (cause) {
      fail(cause);
    } finally {
      setActing(false);
    }
  };

  const publish = async (template: QaQcTemplateResponse) => {
    try {
      const { data } = await adminApi.publishQaQcTemplate(
        projectId,
        template.id,
        template.rowVersion,
      );
      setTemplates((current) => current.map((row) => (row.id === data.id ? data : row)));
      toast({ title: t("construction.qaQc.templatePublished") });
      onChanged?.();
    } catch (cause) {
      fail(cause);
    }
  };

  const removed = (template: QaQcTemplateResponse) => {
    setTemplates((current) => current.filter((row) => row.id !== template.id));
    onChanged?.();
  };

  const createButton = (variant: "default" | "outline") =>
    canManage && (
      <Button variant={variant} onClick={() => setSeed(blankQaQcTemplateSeed())}>
        <FilePlus2 className="mr-2 h-4 w-4" aria-hidden />
        {t("construction.qaQc.newTemplate")}
      </Button>
    );

  return (
    <section className="space-y-3">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h3 className="flex items-center gap-1.5 font-semibold">
            {t("construction.qaQc.templates")}
            <InfoTip>{t("construction.qaQc.templatesInfo")}</InfoTip>
          </h3>
          {templates.length > 0 && (
            <p className="text-xs text-muted-foreground">
              {t("construction.qaQc.templateCount", {
                templates: groups.length,
                versions: templates.length,
              })}
            </p>
          )}
        </div>
        {createButton("outline")}
      </div>
      {templates.length === 0 ? (
        <PageEmpty message={t("construction.qaQc.noTemplates")} action={createButton("outline")} />
      ) : (
        <>
          <div className="relative max-w-md">
            <Search
              className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
              aria-hidden
            />
            <Input
              type="search"
              className="pl-9"
              value={search}
              placeholder={t("construction.qaQc.searchTemplates")}
              aria-label={t("construction.qaQc.searchTemplates")}
              onChange={(event) => setSearch(event.target.value)}
            />
          </div>
          {shown.length === 0 ? (
            <PageNoMatches onClear={() => setSearch("")} />
          ) : (
            <QaQcTemplateList
              projectId={projectId}
              groups={shown}
              canManage={canManage}
              onNewVersion={openNewVersion}
              onPublish={(template) => void publish(template)}
              onDeleted={removed}
            />
          )}
        </>
      )}
      <QaQcTemplateFormDialog
        seed={seed}
        acting={acting}
        canEditJson={canManage}
        onClose={() => setSeed(null)}
        onSubmit={save}
      />
    </section>
  );
}
