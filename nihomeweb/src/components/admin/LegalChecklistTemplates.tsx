import { useCallback, useEffect, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";
import { localizedName } from "@/lib/category";
import { formatDateTime } from "@/lib/displaySettings";
import { useAppSelector } from "@/store";
import { adminApi } from "@/services/adminApi";
import { groupNumber } from "@/lib/numberFormat";
import type {
  LegalChecklistOption,
  LegalChecklistOptions,
  LegalChecklistTemplate,
  SaveLegalChecklistTemplate,
} from "@/services/legalChecklistTypes";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { statusToneClass, type StatusTone } from "@/pages/admin/construction/constructionStatus";
import { useConfirm } from "@/components/ui/confirmation";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Label } from "@/components/ui/label";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import LegalChecklistMatchFields from "./LegalChecklistMatchFields";
import LegalPermitCatalogue from "./LegalPermitCatalogue";

const blank = (): SaveLegalChecklistTemplate => ({
  code: "",
  nameVi: "",
  scopeVi: "",
  projectTypeCode: null,
  scaleBandCode: null,
  priority: 0,
  items: [],
});
const CODE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9_-]{0,59}$/;
const STATUS_TONE: Record<LegalChecklistTemplate["status"], StatusTone> = {
  Draft: "muted",
  Published: "success",
  Retired: "muted",
};

export default function LegalChecklistTemplates() {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const confirmAction = useConfirm();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [rows, setRows] = useState<LegalChecklistTemplate[]>([]);
  const [options, setOptions] = useState<LegalChecklistOptions>({
    projectTypes: [],
    scaleBands: [],
    permitTypes: [],
  });
  const [draft, setDraft] = useState<SaveLegalChecklistTemplate | null>(null);
  const [editing, setEditing] = useState<LegalChecklistTemplate | null>(null);
  const [selected, setSelected] = useState<LegalChecklistTemplate | null>(null);
  const [approval, setApproval] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState("");
  const canManage = has("permit.templates.manage");
  const canPublish = has("permit.templates.publish");

  const load = useCallback(async () => {
    const [templates, availableOptions] = await Promise.all([
      adminApi.listLegalChecklistTemplates(),
      adminApi.getLegalChecklistOptions(lang),
    ]);
    setRows(templates.data);
    setOptions(availableOptions.data);
    setSelected((current) =>
      current ? (templates.data.find((item) => item.id === current.id) ?? current) : null,
    );
  }, [lang]);

  const firstLoad = useCallback(() => {
    setLoading(true);
    setLoadError("");
    void load()
      .catch((err) => setLoadError(uiError(err)))
      .finally(() => setLoading(false));
  }, [load, uiError]);

  useEffect(firstLoad, [firstLoad]);

  const close = () => {
    setDraft(null);
    setEditing(null);
    setSelected(null);
    setApproval("");
    setError("");
  };

  const run = async (action: () => Promise<unknown>) => {
    setBusy(true);
    setError("");
    try {
      await action();
      await load();
      close();
    } catch (err) {
      setError(uiError(err));
      // The usual cause is a newer version on the server; show it so the retry can work.
      await load().catch(() => undefined);
    } finally {
      setBusy(false);
    }
  };

  /** The first thing still to fix, as a translation key. */
  const draftError = (value: SaveLegalChecklistTemplate) => {
    if (!CODE_PATTERN.test(value.code)) return "legalTemplates.error.code";
    if (!value.items.some((item) => item.isRequired)) return "legalTemplates.error.required";
    if (!value.nameVi.trim() || !value.scopeVi.trim()) return "legalTemplates.error.source";
    if (value.scaleBandCode && !value.projectTypeCode) return "legalTemplates.pickTypeFirst";
    if (!Number.isInteger(value.priority) || value.priority < 0 || value.priority > 999)
      return "legalTemplates.priorityHint";
    if (
      (value.projectTypeCode &&
        !options.projectTypes.some((item) => item.code === value.projectTypeCode)) ||
      (value.scaleBandCode &&
        !options.scaleBands.some((item) => item.code === value.scaleBandCode)) ||
      value.items.some(
        (permit) => !options.permitTypes.some((item) => item.code === permit.permitTypeCode),
      )
    )
      return "legalTemplates.error.inactive";
    return null;
  };

  const save = () => {
    if (!draft) return;
    const invalid = draftError(draft);
    if (invalid) {
      setError(t(invalid));
      return;
    }
    void run(() => adminApi.saveLegalChecklistTemplate(editing?.id ?? null, draft));
  };

  const refresh = async () => {
    setBusy(true);
    try {
      await load();
    } catch (err) {
      setError(uiError(err));
    } finally {
      setBusy(false);
    }
  };

  const retire = async (row: LegalChecklistTemplate) => {
    const confirmed = await confirmAction(t("legalTemplates.retireAsk"), {
      confirmLabel: t("legalTemplates.retire"),
    });
    if (confirmed)
      await run(() =>
        adminApi.decideLegalChecklistTemplate(row.id, "retire", { rowVersion: row.rowVersion }),
      );
  };

  const titleOf = (row: LegalChecklistTemplate) =>
    localizedName({ ...row, nameEn: row.name }, lang);
  const scopeOf = (row: LegalChecklistTemplate) =>
    localizedName(
      { nameVi: row.scopeVi, nameEn: row.scope, nameZh: row.scopeZh, nameJa: row.scopeJa },
      lang,
    );
  const optionName = (list: LegalChecklistOption[], code: string) =>
    list.find((item) => item.code === code)?.name ?? t("legalTemplates.inactiveOption");
  const permitChoices = [
    ...options.permitTypes.map(({ code, name }) => ({ code, name, active: true })),
    ...(draft?.items ?? [])
      .filter((item) => !options.permitTypes.some((type) => type.code === item.permitTypeCode))
      .map(({ permitTypeCode }) => ({
        code: permitTypeCode,
        name: t("legalTemplates.inactiveOption"),
        active: false,
      })),
  ];
  const statusBadge = (row: LegalChecklistTemplate) => (
    <Badge variant="outline" className={statusToneClass(STATUS_TONE[row.status])}>
      {t(`legalTemplates.status.${row.status}`)}
    </Badge>
  );
  const ownDraft =
    selected != null &&
    (userId === selected.createdByUserId || userId === selected.updatedByUserId);
  // Someone else saved this draft while it was open here.
  const stale =
    draft != null &&
    selected?.status === "Draft" &&
    editing?.id === selected.id &&
    draft.rowVersion !== selected.rowVersion;

  return (
    <div className="space-y-3" data-testid="legal-templates">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="max-w-2xl text-sm text-muted-foreground">{t("legalTemplates.intro")}</p>
        {canManage ? (
          <Button
            variant="outline"
            disabled={busy || loading || !!loadError}
            onClick={() => {
              close();
              setDraft(blank());
            }}
          >
            {t("legalTemplates.create")}
          </Button>
        ) : null}
      </div>
      {error && !draft && !selected ? (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      ) : null}
      {loading ? (
        <ListSkeleton />
      ) : loadError ? (
        <PageError message={loadError} onRetry={firstLoad} />
      ) : rows.length === 0 ? (
        <PageEmpty message={t("legalTemplates.none")} />
      ) : (
        <ul className="divide-y overflow-hidden rounded-lg border bg-card">
          {rows.map((row) => (
            <li key={row.id}>
              <button
                type="button"
                className="flex w-full flex-wrap items-center justify-between gap-2 px-4 py-3 text-left hover:bg-muted/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                onClick={() => {
                  close();
                  setSelected(row);
                }}
              >
                <span className="min-w-0 flex-1 basis-60">
                  <span className="block break-words text-sm font-medium">{titleOf(row)}</span>
                  <span className="block text-xs text-muted-foreground">
                    {t("legalTemplates.version", { version: row.version })} ·{" "}
                    {t("legalTemplates.itemCount", { count: row.items.length })}
                  </span>
                </span>
                {statusBadge(row)}
              </button>
            </li>
          ))}
        </ul>
      )}

      {!loading && !loadError ? (
        <LegalPermitCatalogue
          items={options.permitTypes}
          canManage={canManage}
          onSaved={(saved) =>
            setOptions((current) => ({
              ...current,
              permitTypes: current.permitTypes.map((item) =>
                item.code === saved.code ? { ...saved, name: item.name } : item,
              ),
            }))
          }
        />
      ) : null}

      <Dialog
        open={selected !== null && draft === null}
        onOpenChange={(open) => (!open && !busy ? close() : undefined)}
      >
        <DialogContent className="flex max-h-[calc(100dvh-2rem)] max-w-2xl flex-col overflow-hidden">
          {selected ? (
            <>
              <DialogHeader className="shrink-0 break-words pr-6">
                <DialogTitle>{titleOf(selected)}</DialogTitle>
                <DialogDescription>
                  {t("legalTemplates.version", { version: selected.version })}
                </DialogDescription>
              </DialogHeader>
              <div className="min-h-0 space-y-4 overflow-y-auto overscroll-contain -mx-1 p-1">
                <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                  {statusBadge(selected)}
                  <span>
                    {t("legalTemplates.author")}: {selected.createdByName ?? "—"}
                  </span>
                  <span>
                    {t("legalTemplates.editor")}: {selected.updatedByName ?? "—"}
                  </span>
                </div>
                {selected.publishedByUserId ? (
                  <p className="text-xs text-muted-foreground">
                    {t("legalTemplates.reviewer")}: {selected.publishedByName ?? "—"} ·{" "}
                    {selected.publishedAt ? formatDateTime(selected.publishedAt) : ""} ·{" "}
                    {selected.approvalReference}
                  </p>
                ) : null}
                <dl className="grid gap-2 rounded-lg border p-3 text-sm sm:grid-cols-3">
                  <div>
                    <dt className="text-muted-foreground">{t("legalTemplates.projectType")}</dt>
                    <dd className="break-words">
                      {selected.projectTypeCode
                        ? optionName(options.projectTypes, selected.projectTypeCode)
                        : t("legalTemplates.anyProjectType")}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-muted-foreground">{t("legalTemplates.scaleBand")}</dt>
                    <dd className="break-words">
                      {selected.scaleBandCode
                        ? optionName(options.scaleBands, selected.scaleBandCode)
                        : t("legalTemplates.anyScaleBand")}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-muted-foreground">{t("legalTemplates.priority")}</dt>
                    <dd className="font-mono tabular-nums">
                      {groupNumber(selected.priority ?? 0)}
                    </dd>
                  </div>
                </dl>
                <ul className="divide-y border-y">
                  {selected.items.map((item) => (
                    <li
                      key={item.permitTypeCode}
                      className="flex justify-between gap-3 py-2 text-sm"
                    >
                      <span>{optionName(options.permitTypes, item.permitTypeCode)}</span>
                      <span className="shrink-0 text-muted-foreground">
                        {t(item.isRequired ? "legalTemplates.required" : "legalTemplates.optional")}
                      </span>
                    </li>
                  ))}
                </ul>
                <p className="whitespace-pre-wrap text-sm">{scopeOf(selected)}</p>
                {canPublish && selected.status === "Draft" ? (
                  <div className="space-y-1">
                    <Label htmlFor="legal-approval">{t("legalTemplates.approval")} *</Label>
                    <Textarea
                      id="legal-approval"
                      value={approval}
                      maxLength={1000}
                      disabled={ownDraft}
                      onChange={(event) => setApproval(event.target.value)}
                    />
                    <p className="text-xs text-muted-foreground">
                      {t(ownDraft ? "legalTemplates.ownHint" : "legalTemplates.reviewHint")}
                    </p>
                  </div>
                ) : null}
              </div>
              {error ? (
                <p role="alert" className="text-sm text-destructive">
                  {error}
                </p>
              ) : null}
              <DialogFooter className="shrink-0 gap-2">
                {canPublish && selected.status === "Published" ? (
                  <Button
                    variant="destructiveOutline"
                    disabled={busy}
                    onClick={() => void retire(selected)}
                  >
                    {t("legalTemplates.retire")}
                  </Button>
                ) : null}
                {canManage && selected.status !== "Draft" ? (
                  <Button
                    variant="outline"
                    disabled={busy}
                    onClick={() =>
                      void run(() =>
                        adminApi.decideLegalChecklistTemplate(selected.id, "versions", {
                          rowVersion: selected.rowVersion,
                        }),
                      )
                    }
                  >
                    {t("legalTemplates.newVersion")}
                  </Button>
                ) : null}
                {canManage && selected.status === "Draft" ? (
                  <Button
                    variant="outline"
                    disabled={busy}
                    onClick={() => {
                      setEditing(selected);
                      setDraft({ ...selected });
                    }}
                  >
                    {t("common.edit")}
                  </Button>
                ) : null}
                {canPublish && selected.status === "Draft" ? (
                  <Button
                    disabled={busy || !approval.trim() || ownDraft}
                    onClick={() =>
                      void run(() =>
                        adminApi.decideLegalChecklistTemplate(selected.id, "publish", {
                          rowVersion: selected.rowVersion,
                          approvalReference: approval,
                        }),
                      )
                    }
                  >
                    {t("legalTemplates.publish")}
                  </Button>
                ) : null}
              </DialogFooter>
            </>
          ) : null}
        </DialogContent>
      </Dialog>

      <Dialog open={draft !== null} onOpenChange={(open) => (!open && !busy ? close() : undefined)}>
        <DialogContent className="flex max-h-[calc(100dvh-2rem)] max-w-2xl flex-col overflow-hidden">
          {draft ? (
            <form
              className="flex min-h-0 flex-1 flex-col gap-4"
              noValidate
              onSubmit={(event) => {
                event.preventDefault();
                save();
              }}
            >
              <DialogHeader className="shrink-0 pr-6">
                <DialogTitle>
                  {t(editing ? "legalTemplates.editTitle" : "legalTemplates.create")}
                </DialogTitle>
                <DialogDescription>{t("legalTemplates.formHint")}</DialogDescription>
              </DialogHeader>
              <div className="min-h-0 space-y-5 overflow-y-auto overscroll-contain -mx-1 p-1">
                {stale && selected ? (
                  <div className="space-y-2 rounded-lg bg-warning-soft p-3 text-sm text-warning-strong">
                    <p className="font-medium">{t("legalTemplates.changed")}</p>
                    <p className="whitespace-pre-wrap">
                      {selected.nameVi} · {selected.scopeVi}
                    </p>
                  </div>
                ) : null}
                {!editing ? (
                  <div className="max-w-sm space-y-1">
                    <Label htmlFor="legal-code">{t("legalTemplates.code")} *</Label>
                    <Input
                      id="legal-code"
                      value={draft.code}
                      maxLength={60}
                      disabled={busy}
                      onChange={(event) => setDraft({ ...draft, code: event.target.value })}
                    />
                  </div>
                ) : null}
                <div className="space-y-1">
                  <Label htmlFor="legal-nameVi">{t("legalTemplates.nameLabel")} *</Label>
                  <Input
                    id="legal-nameVi"
                    value={draft.nameVi}
                    maxLength={200}
                    disabled={busy}
                    onChange={(event) => setDraft({ ...draft, nameVi: event.target.value })}
                  />
                </div>
                <LegalChecklistMatchFields
                  disabled={busy}
                  options={options}
                  value={draft}
                  onChange={(value) => setDraft({ ...draft, ...value })}
                />
                <div className="space-y-1">
                  <Label htmlFor="legal-template-priority">{t("legalTemplates.priority")}</Label>
                  <Input
                    id="legal-template-priority"
                    aria-describedby="legal-template-priority-hint"
                    type="number"
                    min={0}
                    max={999}
                    step={1}
                    value={Number.isNaN(draft.priority) ? "" : (draft.priority ?? 0)}
                    onChange={(event) =>
                      setDraft({
                        ...draft,
                        priority: event.target.value === "" ? NaN : Number(event.target.value),
                      })
                    }
                    disabled={busy}
                  />
                  <p id="legal-template-priority-hint" className="text-sm text-muted-foreground">
                    {t("legalTemplates.priorityHint")}
                  </p>
                </div>
                <div className="space-y-1">
                  <Label htmlFor="legal-scopeVi">{t("legalTemplates.scopeLabel")} *</Label>
                  <Textarea
                    id="legal-scopeVi"
                    value={draft.scopeVi}
                    maxLength={2000}
                    disabled={busy}
                    onChange={(event) => setDraft({ ...draft, scopeVi: event.target.value })}
                  />
                </div>
                <fieldset>
                  <legend className="mb-1 text-sm font-semibold">
                    {t("legalTemplates.permits")} *
                  </legend>
                  <div className="divide-y border-y">
                    {permitChoices.map((type) => {
                      const item = draft.items.find((entry) => entry.permitTypeCode === type.code);
                      return (
                        <div
                          key={type.code}
                          data-testid={`template-permit-${type.code}`}
                          className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-3 py-1"
                        >
                          <label className="flex min-h-11 items-center gap-3 text-sm">
                            <Checkbox
                              disabled={busy}
                              checked={!!item}
                              onCheckedChange={(checked) =>
                                setDraft({
                                  ...draft,
                                  items:
                                    checked === true
                                      ? [
                                          ...draft.items,
                                          { permitTypeCode: type.code, isRequired: false },
                                        ]
                                      : draft.items.filter(
                                          (entry) => entry.permitTypeCode !== type.code,
                                        ),
                                })
                              }
                            />
                            {type.name}
                          </label>
                          <label className="flex min-h-11 items-center gap-2 text-sm text-muted-foreground">
                            <Checkbox
                              disabled={busy || !item || !type.active}
                              checked={item?.isRequired ?? false}
                              onCheckedChange={(checked) =>
                                setDraft({
                                  ...draft,
                                  items: draft.items.map((entry) =>
                                    entry.permitTypeCode === type.code
                                      ? { ...entry, isRequired: checked === true }
                                      : entry,
                                  ),
                                })
                              }
                            />
                            {t("legalTemplates.required")}
                          </label>
                        </div>
                      );
                    })}
                  </div>
                </fieldset>
              </div>
              {error ? (
                <p role="alert" className="text-sm text-destructive">
                  {error}
                </p>
              ) : null}
              <DialogFooter className="shrink-0 gap-2">
                {stale && selected ? (
                  <Button
                    type="button"
                    variant="outline"
                    disabled={busy}
                    onClick={() => {
                      setDraft({ ...draft, rowVersion: selected.rowVersion });
                      setEditing(selected);
                      setError("");
                    }}
                  >
                    {t("legalTemplates.reviewLatest")}
                  </Button>
                ) : null}
                {editing ? (
                  <Button
                    type="button"
                    variant="outline"
                    data-testid="legal-template-refresh"
                    disabled={busy}
                    onClick={() => void refresh()}
                  >
                    {t("common.refresh")}
                  </Button>
                ) : null}
                <Button type="button" variant="outline" disabled={busy} onClick={close}>
                  {t("common.cancel")}
                </Button>
                <Button type="submit" disabled={busy}>
                  {t("common.save")}
                </Button>
              </DialogFooter>
            </form>
          ) : null}
        </DialogContent>
      </Dialog>
    </div>
  );
}
