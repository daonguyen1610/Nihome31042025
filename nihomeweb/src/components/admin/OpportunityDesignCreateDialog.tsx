import { useEffect, useState } from "react";
import { FieldScope } from "@/components/ui/field-scope";
import { OperationalProjectQuickCreate } from "@/components/admin/OperationalProjectQuickCreate";
import { PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type OperationalProjectListItemResponse,
  type OpportunityResponse,
} from "@/services/adminApi";

const NAME_MAX = 300;
const NOTE_MAX = 4000;

/**
 * Starts the design dossier of an opportunity in a dialog over the page the user is on.
 * The Project can be created here too, so nobody leaves the opportunity to make one.
 */
export function OpportunityDesignCreateDialog({
  opportunityId,
  open,
  onOpenChange,
  onDone,
}: {
  opportunityId: number;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Called after the dossier is created or found, so the caller reloads what it shows. */
  onDone: () => void;
}) {
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canCreateProject = has(ADMIN_PERMS.operationalProjectsManage);
  const [opportunity, setOpportunity] = useState<OpportunityResponse | null>(null);
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [projectId, setProjectId] = useState<number | null>(null);
  const [name, setName] = useState("");
  const [note, setNote] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    (async () => {
      try {
        setLoading(true);
        setError(null);
        setFormError(null);
        setNote("");
        const { data } = await adminApi.getOpportunity(opportunityId);
        const items: OperationalProjectListItemResponse[] = [];
        let page = 1;
        let total = 0;
        do {
          const result = await adminApi.listOperationalProjects({
            customerId: data.customerId,
            page,
            pageSize: 100,
          });
          items.push(...result.data.items);
          total = result.data.total;
          page += 1;
          if (result.data.items.length === 0) break;
        } while (items.length < total);
        if (cancelled) return;
        setOpportunity(data);
        setProjects(items);
        setName(data.name);
        setProjectId(data.operationalProjectId ?? null);
      } catch (reason) {
        if (!cancelled) setError(uiError(reason));
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open, opportunityId, uiError]);

  const submit = async () => {
    if (!opportunity || saving) return;
    const trimmedName = name.trim();
    if (!trimmedName || trimmedName.length > NAME_MAX) {
      setFormError(t("opportunities.designProject.nameRule"));
      return;
    }
    if (!projectId) {
      setFormError(t("opportunities.designProject.projectRule"));
      return;
    }
    if (note.length > NOTE_MAX) {
      setFormError(t("opportunities.designProject.noteRule"));
      return;
    }
    setSaving(true);
    setFormError(null);
    try {
      if (opportunity.operationalProjectId !== projectId) {
        const updated = await adminApi.updateOpportunity(opportunity.id, {
          rowVersion: opportunity.rowVersion,
          name: opportunity.name,
          customerId: opportunity.customerId,
          operationalProjectId: projectId,
          ownerUserId: opportunity.ownerUserId,
          estimatedValue: opportunity.estimatedValue,
          winProbability: opportunity.winProbability,
          expectedCloseDate: opportunity.expectedCloseDate,
          note: opportunity.note,
        });
        setOpportunity(updated.data);
      }
      const { data } = await adminApi.startOpportunityDesign(opportunity.id, {
        name: trimmedName,
        note: note.trim() || null,
      });
      toast({
        title: t(
          data.created
            ? "opportunities.designProject.created"
            : "opportunities.designProject.alreadyExists",
        ),
      });
      onOpenChange(false);
      onDone();
    } catch (reason) {
      setFormError(uiError(reason));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent
        className="max-h-[90dvh] overflow-y-auto sm:max-w-xl"
        data-testid="opportunity-design-form"
      >
        <DialogHeader>
          <DialogTitle>{t("opportunities.action.createDesignProject")}</DialogTitle>
          <DialogDescription>{t("opportunities.designProject.formHint")}</DialogDescription>
        </DialogHeader>
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} />
        ) : (
          opportunity && (
            <div className="space-y-4">
              {opportunity.stage === "Lost" && (
                <p role="alert" className="text-sm text-destructive">
                  {t("opportunities.designProject.lost")}
                </p>
              )}
              {opportunity.designProjectId && (
                <p role="status" className="text-sm text-muted-foreground">
                  {t("opportunities.designProject.alreadyExists")}
                </p>
              )}
              <FieldScope>
                <Label>{t("opportunities.field.customer")}</Label>
                <Input
                  value={opportunity.customerName ?? String(opportunity.customerId)}
                  disabled
                />
              </FieldScope>
              <div>
                <Label htmlFor="design-project-name">{t("designProjects.field.name")}</Label>
                <Input
                  id="design-project-name"
                  value={name}
                  maxLength={NAME_MAX}
                  onChange={(event) => setName(event.target.value)}
                />
              </div>
              <FieldScope className="space-y-2">
                <Label>{t("opportunities.field.operationalProject")}</Label>
                <SearchableSelect
                  value={projectId ? String(projectId) : null}
                  onChange={(value) => setProjectId(Number(value))}
                  options={projects.map((project) => ({
                    value: String(project.id),
                    label: `${project.code} · ${project.name}`,
                  }))}
                  disabled={!!opportunity.operationalProjectId}
                  ariaLabel={t("opportunities.field.operationalProject")}
                  placeholder={t("opportunities.project.select")}
                />
                {!opportunity.operationalProjectId && canCreateProject && (
                  <OperationalProjectQuickCreate
                    customerId={opportunity.customerId}
                    suggestedName={opportunity.name}
                    onCreated={(project) => {
                      setProjects((current) => [
                        ...current,
                        { ...project, opportunityCount: 0, quoteCount: 0 },
                      ]);
                      setProjectId(project.id);
                    }}
                  />
                )}
              </FieldScope>
              <div>
                <Label htmlFor="design-project-note">{t("designProjects.field.note")}</Label>
                <Textarea
                  id="design-project-note"
                  rows={3}
                  maxLength={NOTE_MAX}
                  value={note}
                  onChange={(event) => setNote(event.target.value)}
                />
              </div>
              {formError && (
                <p role="alert" className="text-sm text-destructive">
                  {formError}
                </p>
              )}
            </div>
          )
        )}
        <DialogFooter className="gap-2">
          <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
            {t("common.cancel")}
          </Button>
          <Button
            data-testid="opportunity-design-submit"
            disabled={
              saving ||
              !opportunity ||
              opportunity.stage === "Lost" ||
              !!opportunity.designProjectId
            }
            onClick={() => void submit()}
          >
            {t("opportunities.action.createDesignProject")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
