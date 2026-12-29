import { useEffect, useState } from "react";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { localizedName } from "@/lib/category";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type QaQcTemplateResponse,
  type RequiredQaQcTemplateAction,
  type RequiredQaQcTemplateResponse,
} from "@/services/adminApi";
import { ConstructionStatusBadge } from "./constructionUi";

function rowState(row: RequiredQaQcTemplateResponse) {
  if (row.notApplicableApprovedAt) return { key: "notApplicable", tone: "neutral" } as const;
  if (row.notApplicableRequestedAt) return { key: "pendingExemption", tone: "warning" } as const;
  if (!row.approvedAt) return { key: "pending", tone: "info" } as const;
  return row.hasApprovedDossier
    ? ({ key: "covered", tone: "success" } as const)
    : ({ key: "missing", tone: "warning" } as const);
}

/** The templates a Project needs an approved dossier of before handover (005 FR-024). */
export function RequiredTemplatesPanel({
  projectId,
  templates,
  dossiersVersion,
}: {
  projectId: number;
  /** Published latest versions, the only ones that can be added. */
  templates: QaQcTemplateResponse[];
  /** Changes when dossiers reload, so the covered state follows an approval. */
  dossiersVersion: unknown;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canPlan = has(ADMIN_PERMS.constructionQaQcPlan);
  const canApprove = has(ADMIN_PERMS.constructionQaQcPlanApprove);
  const [rows, setRows] = useState<RequiredQaQcTemplateResponse[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [adding, setAdding] = useState(false);
  const [picked, setPicked] = useState<number[]>([]);
  const [exempting, setExempting] = useState<RequiredQaQcTemplateResponse | null>(null);
  const [reason, setReason] = useState("");
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    let active = true;
    setError(null);
    adminApi
      .listRequiredQaQcTemplates(projectId)
      .then(({ data }) => active && setRows(data))
      .catch(
        (cause) =>
          active && setError(uiError(cause, t("construction.requiredTemplates.loadError"))),
      );
    return () => {
      active = false;
    };
  }, [projectId, reload, dossiersVersion, t, uiError]);

  const run = async (request: () => Promise<unknown>, onDone?: () => void) => {
    setSaving(true);
    try {
      await request();
      onDone?.();
      toast({ title: t("construction.requiredTemplates.saved") });
    } catch (cause) {
      toast({
        title: uiError(cause, t("construction.requiredTemplates.saveError")),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
      // A refused action usually means the row moved on, so the list is read again either way.
      setReload((value) => value + 1);
    }
  };

  const change = (
    row: RequiredQaQcTemplateResponse,
    action: RequiredQaQcTemplateAction,
    note?: string,
    onDone?: () => void,
  ) =>
    run(
      () =>
        adminApi.changeRequiredQaQcTemplate(projectId, row.id, action, {
          rowVersion: row.rowVersion,
          reason: note,
        }),
      onDone,
    );

  if (error) return <p className="text-sm text-destructive">{error}</p>;
  if (!rows) return null;

  // The server blocks these, a row still waiting for its exemption approval included.
  const missing = rows.filter(
    (row) => row.approvedAt && !row.notApplicableApprovedAt && !row.hasApprovedDossier,
  ).length;
  const listed = new Set(rows.map((row) => row.code));
  const available = templates.filter((template) => !listed.has(template.code));

  return (
    <section
      className="mb-4 space-y-3 rounded-lg border bg-card p-4"
      data-testid="required-templates"
    >
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <h3 className="text-sm font-semibold">{t("construction.requiredTemplates.title")}</h3>
          <p className="text-sm text-muted-foreground">
            {t("construction.requiredTemplates.hint")}
          </p>
        </div>
        {canPlan && (
          <Button
            variant="outline"
            size="sm"
            disabled={available.length === 0}
            onClick={() => {
              setPicked([]);
              setAdding(true);
            }}
          >
            <Plus className="mr-2 h-4 w-4" />
            {t("construction.requiredTemplates.add")}
          </Button>
        )}
      </div>
      {!rows.some((row) => row.approvedAt) ? (
        <p className="text-sm text-warning-strong">{t("construction.requiredTemplates.noList")}</p>
      ) : (
        missing > 0 && (
          <p className="text-sm text-warning-strong" role="alert">
            {t("construction.requiredTemplates.missingWarning", { count: missing })}
          </p>
        )
      )}
      {rows.length > 0 && (
        <ul className="divide-y">
          {rows.map((row) => {
            const state = rowState(row);
            return (
              <li
                key={row.id}
                className="flex flex-col gap-2 py-2 sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="min-w-0 flex-1">
                  <p className="text-sm font-medium">
                    {row.code} v{row.version} · {localizedName(row, lang)}
                  </p>
                  <p className="text-xs text-muted-foreground">
                    {t("construction.requiredTemplates.selectedBy", {
                      name: row.selectedByName ?? "",
                    })}
                    {row.approvedByName &&
                      ` · ${t("construction.requiredTemplates.approvedBy", { name: row.approvedByName })}`}
                  </p>
                  {row.notApplicableReason && (
                    <p className="whitespace-pre-wrap text-xs text-muted-foreground">
                      {t("construction.requiredTemplates.reasonBy", {
                        name: row.notApplicableRequestedByName ?? "",
                        reason: row.notApplicableReason,
                      })}
                      {row.notApplicableApprovedByName &&
                        ` · ${t("construction.requiredTemplates.approvedBy", { name: row.notApplicableApprovedByName })}`}
                    </p>
                  )}
                </div>
                <div className="flex flex-wrap items-center gap-2">
                  <ConstructionStatusBadge tone={state.tone}>
                    {t(`construction.requiredTemplates.state.${state.key}`)}
                  </ConstructionStatusBadge>
                  {canApprove && (state.key === "pending" || state.key === "pendingExemption") && (
                    <Button size="sm" disabled={saving} onClick={() => change(row, "approve")}>
                      {t(
                        state.key === "pending"
                          ? "construction.requiredTemplates.approve"
                          : "construction.requiredTemplates.approveExemption",
                      )}
                    </Button>
                  )}
                  {canApprove && row.notApplicableRequestedAt && (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={saving}
                      onClick={() => change(row, "require")}
                    >
                      {t("construction.requiredTemplates.requireAgain")}
                    </Button>
                  )}
                  {canPlan && row.approvedAt && !row.notApplicableRequestedAt && (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={saving}
                      onClick={() => {
                        setReason("");
                        setExempting(row);
                      }}
                    >
                      {t("construction.requiredTemplates.markNotApplicable")}
                    </Button>
                  )}
                  {canPlan && !row.approvedAt && (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={saving}
                      onClick={() => change(row, "remove")}
                    >
                      {t("construction.requiredTemplates.remove")}
                    </Button>
                  )}
                </div>
              </li>
            );
          })}
        </ul>
      )}

      <Dialog open={adding} onOpenChange={setAdding}>
        <DialogContent className="max-h-[85vh] overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("construction.requiredTemplates.add")}</DialogTitle>
            <DialogDescription>{t("construction.requiredTemplates.hint")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            {available.map((template) => (
              <div key={template.id} className="flex items-start gap-2">
                <Checkbox
                  id={`required-template-${template.id}`}
                  checked={picked.includes(template.id)}
                  onCheckedChange={(checked) =>
                    setPicked((current) =>
                      checked
                        ? [...current, template.id]
                        : current.filter((id) => id !== template.id),
                    )
                  }
                />
                <Label htmlFor={`required-template-${template.id}`}>
                  {template.code} · {localizedName(template, lang)}
                </Label>
              </div>
            ))}
          </div>
          <DialogFooter>
            <Button variant="outline" disabled={saving} onClick={() => setAdding(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={saving || picked.length === 0}
              onClick={() =>
                run(
                  () => adminApi.addRequiredQaQcTemplates(projectId, picked),
                  () => setAdding(false),
                )
              }
            >
              {t("construction.requiredTemplates.add")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={exempting !== null} onOpenChange={(open) => !open && setExempting(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("construction.requiredTemplates.markNotApplicable")}</DialogTitle>
            <DialogDescription>
              {exempting && `${exempting.code} · ${localizedName(exempting, lang)}`}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-1">
            <Label htmlFor="required-template-reason">
              {t("construction.requiredTemplates.reason")}
            </Label>
            <Textarea
              id="required-template-reason"
              value={reason}
              maxLength={2000}
              onChange={(event) => setReason(event.target.value)}
            />
          </div>
          <DialogFooter>
            <Button variant="outline" disabled={saving} onClick={() => setExempting(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={saving || reason.trim().length < 3}
              onClick={() =>
                exempting && change(exempting, "not-applicable", reason, () => setExempting(null))
              }
            >
              {t("construction.requiredTemplates.sendForApproval")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </section>
  );
}
