import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { PersonChip } from "@/components/admin/PersonChip";
import { StatusPill } from "@/components/admin/StatusPill";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { useToast } from "@/hooks/use-toast";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { saveBlob } from "@/lib/boqWorkbook";
import { useI18n } from "@/lib/i18n";
import {
  constructionApi,
  type SitePreparationDocumentKind,
} from "@/services/admin/constructionApi";
import { adminApi, type OperationalProjectMemberResponse } from "@/services/adminApi";

type SiteFile = { fileName: string | null; canOpen: boolean; approved: boolean | null };

export function SitePreparationPanel({
  projectId,
  kind,
}: {
  projectId: number;
  kind: SitePreparationDocumentKind;
}) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const uiError = useUiError();
  const { toast } = useToast();
  const [params] = useSearchParams();
  const [result, setResult] = useState<{
    file: SiteFile;
    members: OperationalProjectMemberResponse[];
  }>();
  const [error, setError] = useState<string>();
  const [reload, setReload] = useState(0);
  const [opening, setOpening] = useState(false);
  const organization = kind === "site-organization";

  useEffect(() => {
    let current = true;
    void Promise.all([
      constructionApi.getSitePreparationDocument(projectId, kind),
      organization ? adminApi.getOperationalProjectTeam(projectId) : null,
    ])
      .then(([{ data: file }, team]) => {
        const now = Date.now();
        if (current) {
          setResult({
            file,
            members: (team?.data.members ?? []).filter(
              (member) =>
                member.isActive && member.isUserActive && Date.parse(member.startedAt) <= now,
            ),
          });
        }
      })
      .catch((cause: unknown) => {
        if (current) setError(uiError(cause, t("construction.common.projectsLoadError")));
      });
    return () => {
      current = false;
    };
  }, [kind, organization, projectId, reload, t, uiError]);

  async function openFile(fileName: string) {
    setOpening(true);
    try {
      const { data } = await constructionApi.openSitePreparationDocument(projectId, kind);
      saveBlob(data, fileName);
    } catch (cause) {
      toast({
        title: uiError(cause, t("construction.bch.preparation.openError")),
        variant: "destructive",
      });
    } finally {
      setOpening(false);
    }
  }

  const back = new URLSearchParams(params);
  back.delete("projectId");
  back.delete("browse");

  return (
    <div className="space-y-4">
      <Button variant="outline" asChild>
        <Link to={`?${back}`}>{t("siteDiary.filter.allProjects")}</Link>
      </Button>
      {error ? (
        <PageError
          message={error}
          onRetry={() => {
            setError(undefined);
            setReload((value) => value + 1);
          }}
        />
      ) : !result ? (
        <PageLoading />
      ) : (
        <>
          <section className="erp-surface space-y-3 p-4">
            <h2 className="font-semibold">
              {t(
                organization
                  ? "construction.bch.organization.chart"
                  : "construction.bch.safety.plan",
              )}
            </h2>
            {result.file.fileName ? (
              <div className="flex flex-wrap items-center gap-3">
                <span className="min-w-0 break-words">{result.file.fileName}</span>
                {!organization && (
                  <StatusPill tone={result.file.approved ? "success" : "warning"}>
                    {t(
                      result.file.approved
                        ? "construction.bch.safety.approved"
                        : "construction.bch.safety.pending",
                    )}
                  </StatusPill>
                )}
                {result.file.canOpen && (
                  <Button
                    variant="outline"
                    disabled={opening}
                    onClick={() => {
                      if (result.file.fileName) void openFile(result.file.fileName);
                    }}
                  >
                    {t("common.downloadFile")}
                  </Button>
                )}
              </div>
            ) : (
              <PageEmpty
                message={t(
                  organization
                    ? "construction.bch.organization.missingChart"
                    : "construction.bch.safety.missingPlan",
                )}
                action={
                  has(ADMIN_PERMS.constructionCmPreparation) && (
                    <Button variant="outline" asChild>
                      <Link to={`/admin/construction/cm/schedule?tab=plan&projectId=${projectId}`}>
                        {t("construction.bch.preparation.openCm")}
                      </Link>
                    </Button>
                  )
                }
              />
            )}
          </section>
          {organization && (
            <section className="erp-surface space-y-3 p-4">
              <h2 className="font-semibold">{t("construction.bch.organization.directory")}</h2>
              {result.members.length ? (
                <ul className="divide-y divide-border">
                  {result.members.map((member) => {
                    const phone = member.phoneNumber?.trim();
                    const dial = phone?.replace(/[\s().-]/g, "");
                    const roleNames = member.roles.map((role) =>
                      t(`designProjects.team.role.${role.roleCode}`),
                    );
                    return (
                      <li key={member.id} className="grid gap-2 py-3 text-sm sm:grid-cols-2">
                        <div className="min-w-0 space-y-1">
                          <PersonChip name={member.userName} />
                          <p className="break-words text-muted-foreground">
                            {[member.position, ...roleNames].filter(Boolean).join(" · ")}
                          </p>
                          {member.reportsToName && (
                            <p className="text-muted-foreground">
                              {t("designProjects.team.field.reportsTo")} {member.reportsToName}
                            </p>
                          )}
                        </div>
                        <div className="flex min-w-0 flex-wrap items-center gap-x-4">
                          <span className="break-all">{member.email}</span>
                          {phone &&
                            (dial && /^\+?[0-9]{3,15}$/.test(dial) ? (
                              <a
                                className="inline-flex min-h-11 items-center text-primary underline"
                                href={`tel:${dial}`}
                              >
                                {phone}
                              </a>
                            ) : (
                              <span>{phone}</span>
                            ))}
                        </div>
                      </li>
                    );
                  })}
                </ul>
              ) : (
                <PageEmpty
                  message={t("construction.bch.organization.missingDirectory")}
                  action={
                    <Button variant="outline" asChild>
                      <Link to={`/admin/operational-projects/${projectId}#project-team`}>
                        {t("designProjects.detail.tab.team")}
                      </Link>
                    </Button>
                  }
                />
              )}
            </section>
          )}
        </>
      )}
    </div>
  );
}
