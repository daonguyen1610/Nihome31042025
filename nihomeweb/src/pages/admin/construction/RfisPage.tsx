import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Download, Plus } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useToast } from "@/hooks/use-toast";
import { extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { rowAction } from "@/lib/utils";
import { useAppSelector } from "@/store";
import { rfisApi, type Rfi, type RfiDraft, type RfiResponders } from "@/services/rfisApi";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";

const STATUS_TONE: Record<Rfi["status"], string> = {
  Open: "border-info/40 text-info-strong",
  Answered: "border-warning/40 text-warning-strong",
  Closed: "border-success/40 text-success-strong",
};

/** Yêu cầu cung cấp thông tin (RFI, NICON PH-08): the TC-M16 register of a project. */
export function RfisPage() {
  const { t } = useI18n();
  return (
    <ConstructionWorkspaceShell
      title={t("rfis.title")}
      description={t("rfis.description")}
      testId="rfis-page"
      touchFriendly
    >
      {({ projectId, browse }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList key={projectId} register="rfis" projectId={projectId} />
        ) : (
          <RfisPanel key={projectId} projectId={projectId} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}

function RfisPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const userId = useAppSelector((s) => s.auth.user?.userId ?? null);
  const [params] = useSearchParams();
  const [items, setItems] = useState<Rfi[]>([]);
  const [responders, setResponders] = useState<RfiResponders>({ members: [], designHead: null });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<number | null>(Number(params.get("rfiId")) || null);
  const [creating, setCreating] = useState(false);
  const [reply, setReply] = useState("");
  const [busy, setBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const canCreate = has(ADMIN_PERMS.rfisCreate);

  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("rfiId");
  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [list, people] = await Promise.all([
        rfisApi.list(projectId, { page, recordId }),
        rfisApi.responders(projectId),
      ]);
      readTotal(list.headers["x-total-count"]);
      setItems(list.data);
      setResponders(people.data);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setLoading(false);
    }
  }, [page, recordId, readTotal, projectId, uiError]);
  useEffect(() => {
    void load();
  }, [load]);

  async function run(action: () => Promise<{ data: Rfi }>, message: string) {
    setBusy(true);
    setActionError(null);
    try {
      const { data } = await action();
      setItems((rows) =>
        rows.some((x) => x.id === data.id)
          ? rows.map((x) => (x.id === data.id ? data : x))
          : [data, ...rows],
      );
      setSelectedId(data.id);
      setReply("");
      toast({ title: message });
      return true;
    } catch (cause) {
      setActionError(uiError(cause));
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function exportRegister() {
    setBusy(true);
    setActionError(null);
    try {
      const response = await rfisApi.exportRegister(projectId);
      const disposition = String(response.headers["content-disposition"] ?? "");
      const name = /filename="?([^";]+)"?/.exec(disposition)?.[1] ?? "TC-CB-M16_RFI.xlsx";
      saveBlob(response.data, name);
      toast({ title: t("rfis.exported") });
    } catch (cause) {
      setActionError(await extractDownloadError(cause, t("common.error"), t));
    } finally {
      setBusy(false);
    }
  }

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => void load()} />;

  const selected = items.find((x) => x.id === selectedId) ?? null;
  // A queued RFI is held by the design head, who assigns it rather than answering it.
  const isResponder =
    !selected?.awaitingAssignment &&
    (selected?.assignedToUserId === userId || responders.designHead?.userId === userId);
  const responderLabel = (item: Rfi) =>
    item.awaitingAssignment
      ? t("rfis.awaitingHead", { name: item.assignedToName })
      : item.assignedToName;
  const statusLabel = (item: Rfi) =>
    item.awaitingAssignment ? t("rfis.status.AwaitingAssignment") : t(`rfis.status.${item.status}`);
  return (
    <div className="space-y-4" data-testid="rfis">
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      <div className="flex flex-col gap-3 rounded-xl border border-border/80 border-l-[3px] border-l-info bg-card p-4 sm:flex-row sm:items-center sm:justify-between erp-surface">
        <div className="space-y-1">
          <p className="text-sm text-foreground/85">{t("rfis.flow")}</p>
          {responders.designHead?.userId === userId ? (
            <Link
              className="inline-flex text-xs font-medium text-info-strong underline-offset-4 hover:underline"
              to="/admin/construction/rfis/queue"
            >
              {t("rfis.queue.link")}
            </Link>
          ) : null}
        </div>
        {canCreate ? (
          <div className="flex flex-wrap gap-2 shrink-0">
            <Button variant="outline" onClick={() => void exportRegister()} disabled={busy}>
              <Download className="mr-2 h-4 w-4" />
              {t("rfis.export")}
            </Button>
            <Button onClick={() => setCreating(true)} disabled={busy}>
              <Plus className="mr-2 h-4 w-4" />
              {t("rfis.new")}
            </Button>
          </div>
        ) : null}
      </div>
      {actionError ? (
        <p role="alert" className="text-sm text-danger-strong">
          {actionError}
        </p>
      ) : null}
      {items.length === 0 ? (
        <PageEmpty message={t("rfis.empty")} />
      ) : (
        <div className="overflow-x-auto rounded-xl border border-border/80 bg-card erp-surface">
          <table className="w-full text-sm">
            <thead className="border-b border-border/80 bg-workspace/90 text-left text-xs font-medium text-muted-foreground">
              <tr>
                <th className="px-4 py-3 font-medium">{t("rfis.code")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.field.issuingUnit")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.field.workItem")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.field.assignedTo")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.issuedOn")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.field.requiredBy")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.answeredOn")}</th>
                <th className="px-4 py-3 font-medium">{t("rfis.statusLabel")}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-border/70">
              {items.map((item) => (
                <tr
                  key={item.id}
                  className={`cursor-pointer transition-colors hover:bg-workspace/70 ${item.id === selectedId ? "bg-info-soft" : ""}`}
                  {...rowAction(() => setSelectedId(item.id))}
                >
                  <td className="whitespace-nowrap px-4 py-3">
                    <span className="inline-flex rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-medium text-foreground">
                      {item.code}
                    </span>
                  </td>
                  <td className="px-4 py-3">
                    <span className="font-medium text-foreground">{item.issuingUnit}</span>
                    {item.issuerReference ? (
                      <span className="block font-mono text-xs text-muted-foreground">
                        {item.issuerReference}
                      </span>
                    ) : null}
                  </td>
                  <td className="px-4 py-3">
                    <span className="block font-medium text-foreground">{item.workItem}</span>
                    <span className="block text-xs text-muted-foreground">{item.subject}</span>
                  </td>
                  <td className="px-4 py-3 text-muted-foreground">{responderLabel(item)}</td>
                  <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                    {formatDate(item.createdAt, lang)}
                  </td>
                  <td
                    className={`whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums ${item.overdue ? "font-semibold text-danger-strong" : "text-foreground"}`}
                  >
                    {formatDate(item.requiredBy, lang, { timeZone: "UTC" })}
                    {item.overdue ? (
                      <span className="block font-sans text-xs">{t("rfis.overdue")}</span>
                    ) : null}
                  </td>
                  <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                    {item.answeredAt ? formatDate(item.answeredAt, lang) : "—"}
                  </td>
                  <td className="px-4 py-3">
                    <Badge variant="outline" className={STATUS_TONE[item.status]}>
                      {statusLabel(item)}
                    </Badge>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {selected ? (
        <section
          className="space-y-4 rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card p-5 erp-surface"
          data-testid="rfi-detail"
        >
          <div className="flex flex-wrap items-start justify-between gap-2">
            <div>
              <h2 className="flex flex-wrap items-center gap-2 text-base font-semibold">
                <span className="rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-medium text-foreground">
                  {selected.code}
                </span>
                <span>{selected.subject}</span>
              </h2>
              <p className="mt-1 text-sm text-muted-foreground">
                {t("rfis.detailMeta", {
                  requester: selected.requestedByName,
                  responder: responderLabel(selected),
                })}
              </p>
            </div>
            <Badge variant="outline" className={STATUS_TONE[selected.status]}>
              {statusLabel(selected)}
            </Badge>
          </div>
          <ol className="space-y-2">
            {selected.entries.map((entry) => (
              <li
                key={entry.id}
                className={`rounded-md border p-3 text-sm ${entry.kind === "Answer" ? "border-success/30 bg-success-soft" : ""}`}
              >
                <p className="mb-1 text-xs text-muted-foreground">
                  {t(`rfis.entry.${entry.kind}`)} · {entry.userName} ·{" "}
                  {formatDateTime(entry.createdAt, lang)}
                </p>
                <p className="whitespace-pre-wrap">{entry.text}</p>
              </li>
            ))}
          </ol>
          {(selected.status === "Open" && isResponder) ||
          (selected.status === "Answered" && canCreate) ? (
            <div className="space-y-2">
              <Label htmlFor="rfi-reply">
                {selected.status === "Open" ? t("rfis.answer") : t("rfis.followUp")}
              </Label>
              <Textarea
                id="rfi-reply"
                value={reply}
                maxLength={4000}
                onChange={(e) => setReply(e.target.value)}
              />
              <div className="flex flex-wrap gap-2">
                {selected.status === "Open" ? (
                  <Button
                    disabled={busy || !reply.trim()}
                    onClick={() =>
                      void run(
                        () => rfisApi.answer(projectId, selected.id, reply, selected.rowVersion),
                        t("rfis.answered"),
                      )
                    }
                  >
                    {t("rfis.sendAnswer")}
                  </Button>
                ) : (
                  <>
                    <Button
                      disabled={busy}
                      onClick={() =>
                        void run(
                          () => rfisApi.close(projectId, selected.id, selected.rowVersion),
                          t("rfis.closed"),
                        )
                      }
                    >
                      {t("rfis.close")}
                    </Button>
                    <Button
                      variant="outline"
                      disabled={busy || !reply.trim()}
                      onClick={() =>
                        void run(
                          () =>
                            rfisApi.followUp(projectId, selected.id, reply, selected.rowVersion),
                          t("rfis.followedUp"),
                        )
                      }
                    >
                      {t("rfis.sendFollowUp")}
                    </Button>
                  </>
                )}
              </div>
            </div>
          ) : null}
        </section>
      ) : null}

      {creating ? (
        <RfiForm
          responders={{
            members: responders.members.filter((x) => x.userId !== userId),
            designHead: responders.designHead,
          }}
          busy={busy}
          error={actionError}
          onClose={() => setCreating(false)}
          onSave={async (draft) => {
            if (
              await run(
                () => rfisApi.create(projectId, draft),
                t(draft.routeToDesignHead ? "rfis.savedQueued" : "rfis.saved"),
              )
            )
              setCreating(false);
          }}
        />
      ) : null}
    </div>
  );
}

function RfiForm({
  responders,
  busy,
  error,
  onClose,
  onSave,
}: {
  responders: RfiResponders;
  busy: boolean;
  error: string | null;
  onClose: () => void;
  onSave: (draft: RfiDraft) => void;
}) {
  const { t } = useI18n();
  const [draft, setDraft] = useState<RfiDraft>({
    issuingUnit: "NICON",
    issuerReference: "",
    workItem: "",
    subject: "",
    question: "",
    requiredBy: todayIsoDate(),
    // No preselected responder: the requester names who answers.
    assignedToUserId: 0,
    routeToDesignHead: false,
  });
  const [localError, setLocalError] = useState<string | null>(null);
  const set = (patch: Partial<RfiDraft>) => setDraft((x) => ({ ...x, ...patch }));

  function submit(event: FormEvent) {
    event.preventDefault();
    if (
      !draft.issuingUnit.trim() ||
      !draft.workItem.trim() ||
      !draft.subject.trim() ||
      !draft.question.trim() ||
      !draft.requiredBy ||
      (!draft.assignedToUserId && !draft.routeToDesignHead)
    ) {
      setLocalError(t("rfis.validation.required"));
      return;
    }
    setLocalError(null);
    onSave({ ...draft, requiredBy: `${draft.requiredBy}T00:00:00Z` });
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{t("rfis.new")}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-3">
          {localError || error ? (
            <p role="alert" className="text-sm text-danger-strong">
              {localError ?? error}
            </p>
          ) : null}
          <div className="grid gap-3 sm:grid-cols-2">
            <div className="space-y-1.5">
              <Label htmlFor="rfi-issuing-unit">{t("rfis.field.issuingUnit")}</Label>
              <Input
                id="rfi-issuing-unit"
                value={draft.issuingUnit}
                maxLength={200}
                onChange={(e) => set({ issuingUnit: e.target.value })}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rfi-issuer-reference">{t("rfis.field.issuerReference")}</Label>
              <Input
                id="rfi-issuer-reference"
                value={draft.issuerReference}
                maxLength={100}
                onChange={(e) => set({ issuerReference: e.target.value })}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rfi-work-item">{t("rfis.field.workItem")}</Label>
              <Input
                id="rfi-work-item"
                value={draft.workItem}
                maxLength={300}
                onChange={(e) => set({ workItem: e.target.value })}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rfi-subject">{t("rfis.field.subject")}</Label>
              <Input
                id="rfi-subject"
                value={draft.subject}
                maxLength={300}
                onChange={(e) => set({ subject: e.target.value })}
              />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rfi-assigned-to">{t("rfis.field.assignedTo")}</Label>
              <Select
                value={
                  draft.routeToDesignHead
                    ? "design-head"
                    : draft.assignedToUserId
                      ? String(draft.assignedToUserId)
                      : undefined
                }
                onValueChange={(value) =>
                  value === "design-head"
                    ? set({ routeToDesignHead: true, assignedToUserId: 0 })
                    : set({ routeToDesignHead: false, assignedToUserId: Number(value) })
                }
              >
                <SelectTrigger id="rfi-assigned-to">
                  <SelectValue placeholder={t("rfis.choose")} />
                </SelectTrigger>
                <SelectContent>
                  {responders.designHead ? (
                    <SelectItem value="design-head">
                      {t("rfis.toDesignHead", { name: responders.designHead.name })}
                    </SelectItem>
                  ) : null}
                  {responders.members.map((person) => (
                    <SelectItem key={person.userId} value={String(person.userId)}>
                      {person.position ? `${person.name} · ${person.position}` : person.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="rfi-required-by">{t("rfis.field.requiredBy")}</Label>
              <Input
                id="rfi-required-by"
                type="date"
                min={todayIsoDate()}
                value={draft.requiredBy}
                onChange={(e) => set({ requiredBy: e.target.value })}
              />
            </div>
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="rfi-question">{t("rfis.field.question")}</Label>
            <Textarea
              id="rfi-question"
              value={draft.question}
              maxLength={4000}
              onChange={(e) => set({ question: e.target.value })}
            />
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={busy}>
              {t("common.save")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
