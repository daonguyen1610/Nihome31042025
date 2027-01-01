import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  DesignProjectCreateFields,
  type DesignCreateFieldsValue,
} from "@/components/admin/DesignProjectCreateFields";
import { collectLookupPages } from "@/lib/pagination";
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
import { useToast } from "@/hooks/use-toast";
import { useDesignProjectContracts } from "@/hooks/useDesignProjectContracts";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type OperationalProjectListItemResponse,
  type OpportunityResponse,
  type OpportunityDesignPreview,
  type ContractResponse,
} from "@/services/adminApi";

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
  const navigate = useNavigate();
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canCreateProject = has(ADMIN_PERMS.operationalProjectsManage);
  const [opportunity, setOpportunity] = useState<OpportunityResponse | null>(null);
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [projectId, setProjectId] = useState<number | null>(null);
  const [preview, setPreview] = useState<OpportunityDesignPreview | null>(null);
  const [contractId, setContractId] = useState<number | null>(null);
  const [contractLookup, setContractLookup] = useState<ContractResponse[]>([]);
  const [people, setPeople] = useState<{ value: string; label: string }[]>([]);
  const [fields, setFields] = useState<DesignCreateFieldsValue>({ directMembers: [] });
  const canViewContracts = has(ADMIN_PERMS.contracts);
  const contracts = useDesignProjectContracts(
    contractLookup,
    open && canViewContracts ? projectId : null,
  );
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
        setFields({ directMembers: [] });
        setPreview(null);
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
        setProjectId(data.operationalProjectId ?? null);
        const [peopleResult, contractResult] = await Promise.all([
          adminApi.getPeopleDirectory().catch(() => null),
          canViewContracts
            ? collectLookupPages((page) =>
                adminApi.listContracts({ page, pageSize: 100, direction: "Upstream" }),
              ).catch(() => null)
            : null,
        ]);
        if (cancelled) return;
        setPeople(
          (peopleResult?.data.items ?? []).map((person) => ({
            value: String(person.id),
            label: person.fullName ?? person.email ?? String(person.id),
          })),
        );
        setContractLookup(contractResult?.data.items ?? []);
      } catch (reason) {
        if (!cancelled) setError(uiError(reason));
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open, opportunityId, uiError, canViewContracts]);

  useEffect(() => {
    setPreview(null);
    setContractId(null);
    if (!open || projectId === null) return;
    let cancelled = false;
    void adminApi
      .previewOpportunityDesign(opportunityId, projectId)
      .then(({ data }) => {
        if (!cancelled) {
          setPreview(data);
          setContractId(data.suggestedContract?.id ?? null);
        }
      })
      .catch((reason: unknown) => {
        if (!cancelled) setFormError(uiError(reason));
      });
    return () => {
      cancelled = true;
    };
  }, [open, opportunityId, projectId, uiError]);

  const contractOptions = contracts
    .filter(
      (contract) =>
        contract.direction === "Upstream" &&
        contract.customerId === opportunity?.customerId &&
        (!contract.operationalProjectId || contract.operationalProjectId === projectId) &&
        !contract.designProjectId,
    )
    .map((contract) => ({ value: String(contract.id), label: contract.contractNumber }));
  const suggested = preview?.suggestedContract;
  if (suggested && !contractOptions.some((option) => option.value === String(suggested.id))) {
    contractOptions.unshift({ value: String(suggested.id), label: suggested.contractNumber });
  }

  const submit = async () => {
    if (!opportunity || saving) return;
    if (!projectId) {
      setFormError(t("opportunities.designProject.chooseProject"));
      return;
    }
    if (
      (fields.note?.length ?? 0) > NOTE_MAX ||
      fields.directMembers.some((member) => !member.roleCode)
    ) {
      setFormError(t("designProjects.create.pickRole"));
      return;
    }
    if (fields.startDate && fields.deadline && fields.deadline < fields.startDate) {
      setFormError(t("designProjects.form.deadlineBeforeStart"));
      return;
    }
    setSaving(true);
    setFormError(null);
    try {
      // The server refuses assignments from someone who does not manage the project team.
      const noTeam = { projectManagerUserId: null, designLeadUserId: null, directMembers: [] };
      const { data } = await adminApi.startOpportunityDesign(opportunity.id, {
        ...fields,
        ...(preview?.canAssignTeam ? {} : noTeam),
        operationalProjectId: projectId,
        contractId,
        note: fields.note?.trim() || null,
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
              <FieldScope className="space-y-2">
                <Label>{t("designProjects.create.projectName")}</Label>
                <SearchableSelect
                  value={projectId ? String(projectId) : null}
                  onChange={(value) => setProjectId(value ? Number(value) : null)}
                  options={projects.map((project) => ({
                    value: String(project.id),
                    label: `${project.code} · ${project.name}`,
                  }))}
                  disabled={!!opportunity.operationalProjectId}
                  ariaLabel={t("designProjects.create.projectName")}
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
              {preview?.state === "create" && (
                <div className="grid gap-3 md:grid-cols-2">
                  <FieldScope className="md:col-span-2">
                    <Label>{t("designProjects.field.contract")}</Label>
                    <SearchableSelect
                      value={contractId ? String(contractId) : ""}
                      onChange={(id) => setContractId(id ? Number(id) : null)}
                      options={[
                        { value: "", label: t("designProjects.form.contractNone") },
                        ...contractOptions,
                      ]}
                      placeholder={t("designProjects.form.contractNone")}
                    />
                  </FieldScope>
                  <DesignProjectCreateFields
                    value={fields}
                    onChange={(patch) => setFields((current) => ({ ...current, ...patch }))}
                    people={preview.canAssignTeam ? people : []}
                  />
                  {!preview.canAssignTeam && (
                    <p role="status" className="text-sm text-muted-foreground md:col-span-2">
                      {t("designProjects.create.teamLater")}
                    </p>
                  )}
                </div>
              )}
              {preview?.state === "hidden" && (
                <p role="status">{t("designProjects.create.hidden")}</p>
              )}
              {preview?.designProject && (
                <Button
                  type="button"
                  onClick={() => {
                    onOpenChange(false);
                    navigate("/admin/design-projects/" + preview.designProject!.id);
                  }}
                >
                  {t("opportunities.action.openDesignProject")} ·{" "}
                  {preview.designProject.projectCode}
                </Button>
              )}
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
          {(!preview || preview.state === "create") && (
            <Button
              data-testid="opportunity-design-submit"
              disabled={
                saving ||
                !opportunity ||
                opportunity.stage === "Lost" ||
                preview?.state !== "create"
              }
              onClick={() => void submit()}
            >
              {t("opportunities.action.createDesignProject")}
            </Button>
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
