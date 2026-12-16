import { useEffect, useMemo, useState } from "react";
import { Mail, Phone, CheckCircle2, Clock, Trash2, Send, Search, UserPlus } from "lucide-react";
import { Link } from "react-router-dom";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { useContacts } from "@/hooks/useContentApi";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import {
  adminApi,
  type ContactMessageResponse,
  type OpportunityOwnerOption,
} from "@/services/adminApi";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { personOption } from "@/lib/people";
import { PageLoading, PageError } from "@/components/PageState";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { matchesSearch } from "@/lib/utils";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const AdminContacts = () => {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canCreateLead = has(ADMIN_PERMS.leadsManage);
  const [creatingLead, setCreatingLead] = useState(false);
  const [leadOwnerId, setLeadOwnerId] = useState("");
  const [leadOwners, setLeadOwners] = useState<OpportunityOwnerOption[]>([]);
  const { data: list, loading, error, refetch } = useContacts();
  const [active, setActive] = useState<ContactMessageResponse | null>(null);
  const [replyText, setReplyText] = useState("");
  const [sending, setSending] = useState(false);
  const [q, setQ] = useState("");
  const [statusFilter, setStatusFilter] = useState<"all" | "new" | "replied">("all");
  const [pendingDelete, setPendingDelete] = useState<ContactMessageResponse | null>(null);
  const [deleting, setDeleting] = useState(false);

  const safeList = useMemo(() => list ?? [], [list]);
  const newCount = useMemo(() => safeList.filter((c) => !c.isReplied).length, [safeList]);
  const filteredList = useMemo(() => {
    return safeList.filter((c) => {
      if (statusFilter === "new" && c.isReplied) return false;
      if (statusFilter === "replied" && !c.isReplied) return false;
      if (!q.trim()) return true;
      return (
        matchesSearch(c.name, q) ||
        matchesSearch(c.email, q) ||
        matchesSearch(c.subject, q) ||
        matchesSearch(c.phone, q) ||
        matchesSearch(c.message, q)
      );
    });
  }, [safeList, statusFilter, q]);

  const visibleIds = useMemo(() => filteredList.map((c) => c.id), [filteredList]);
  const {
    selectedIds,
    bulkDeleting,
    allVisibleSelected,
    someVisibleSelected,
    toggleAllVisible,
    toggleOne,
    clearSelection,
    handleBulkDelete,
  } = useBulkSelection<number>({
    visibleIds,
    deleteOne: (id) => adminApi.deleteContact(id),
    onAfter: async ({ success }) => {
      if (success > 0 && active && selectedIds.has(active.id)) setActive(null);
      refetch();
    },
  });
  useEffect(() => {
    clearSelection();
  }, [statusFilter, q, clearSelection]);

  useEffect(() => {
    setLeadOwnerId("");
  }, [active?.id]);

  useEffect(() => {
    if (!canCreateLead) return;
    void adminApi
      .listLeadOwnerOptions()
      .then(({ data }) => setLeadOwners(data))
      .catch((reason) =>
        toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" }),
      );
  }, [canCreateLead, t, toast, uiError]);

  if (loading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error)
    return (
      <AdminLayout>
        <PageError message={error} onRetry={refetch} />
      </AdminLayout>
    );
  if (!list) return null;

  const handleExport = () => {
    downloadCsv({
      filename: createCsvFilename("admin-contacts"),
      columns: [
        { header: "ID", value: "id" },
        { header: "Name", value: "name" },
        { header: "Email", value: "email" },
        { header: "Phone", value: (row) => row.phone ?? "" },
        { header: "Subject", value: "subject" },
        { header: t("contacts.content"), value: "message" },
        {
          header: t("common.status"),
          value: (row) => (row.isReplied ? t("contacts.replied") : t("contacts.new")),
        },
        { header: t("log.createdOn"), value: "createdAt" },
        { header: t("contacts.replyContent"), value: (row) => row.replyContent ?? "" },
        { header: "Replied at", value: (row) => row.repliedAt ?? "" },
      ],
      rows: list,
    });
  };

  const handleReply = async () => {
    if (!active || !replyText.trim()) return;
    setSending(true);
    try {
      const { data } = await adminApi.replyContact(active.id, replyText.trim());
      setActive(data);
      setReplyText("");
      refetch();
      toast({ title: t("contacts.reply"), description: t("contacts.replied") });
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    } finally {
      setSending(false);
    }
  };

  const handleCreateLead = async (contact: ContactMessageResponse) => {
    if (!leadOwnerId) {
      toast({ title: t("people.ownerRequired"), variant: "destructive" });
      return;
    }
    setCreatingLead(true);
    try {
      const { data } = await adminApi.createLeadFromContact(contact.id, Number(leadOwnerId));
      setActive({ ...contact, leadId: data.leadId });
      refetch();
      toast({
        title: t(data.created ? "contacts.lead.created" : "contacts.lead.exists"),
      });
    } catch (reason) {
      toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });
    } finally {
      setCreatingLead(false);
    }
  };

  const handleMarkReplied = async (id: number) => {
    try {
      const { data } = await adminApi.markContactReplied(id);
      setActive(data);
      refetch();
      toast({ title: t("contacts.markReplied") });
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    }
  };

  const handleDelete = async () => {
    if (!pendingDelete) return;
    setDeleting(true);
    try {
      await adminApi.deleteContact(pendingDelete.id);
      if (active?.id === pendingDelete.id) setActive(null);
      setPendingDelete(null);
      refetch();
      toast({ title: t("common.deleted") });
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    } finally {
      setDeleting(false);
    }
  };

  const formatDate = (iso: string) => {
    const d = new Date(iso);
    const now = new Date();
    const diffMs = now.getTime() - d.getTime();
    const diffH = Math.floor(diffMs / 3600000);
    if (diffH < 1) return t("contacts.justNow");
    if (diffH < 24) return `${diffH} ${t("contacts.hoursAgo")}`;
    const diffD = Math.floor(diffH / 24);
    if (diffD < 7) return `${diffD} ${t("contacts.daysAgo")}`;
    return formatDateInZone(d);
  };

  return (
    <AdminLayout>
      <div className="space-y-4">
        <header className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-2xl font-semibold">{t("contacts.title")}</h1>
            <p className="text-xs italic text-muted-foreground">
              {groupNumber(newCount)} {t("contacts.new")} · {groupNumber(list.length)}{" "}
              <span className="lowercase">{t("common.showing")}</span>
            </p>
          </div>
          <AdminExportButton onClick={handleExport} disabled={list.length === 0} />
        </header>

        <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
          {/* ---------- Inbox list ---------- */}
          <aside className="erp-surface flex flex-col overflow-hidden rounded-xl lg:col-span-5 lg:max-h-[calc(100vh-200px)] xl:col-span-4">
            <div className="shrink-0 space-y-3 border-b bg-card p-3.5">
              <div className="relative">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  value={q}
                  onChange={(e) => setQ(e.target.value)}
                  placeholder={t("contacts.searchPlaceholder")}
                  className="h-9 pl-9"
                  aria-label={t("common.search")}
                />
              </div>
              <div className="flex gap-1 rounded-lg bg-muted/70 p-1">
                {[
                  { id: "all" as const, label: t("common.all") },
                  { id: "new" as const, label: t("contacts.new") },
                  { id: "replied" as const, label: t("contacts.replied") },
                ].map((opt) => (
                  <button
                    key={opt.id}
                    type="button"
                    onClick={() => setStatusFilter(opt.id)}
                    className={cn(
                      "flex-1 rounded-md px-2 py-1 text-xs font-medium transition-colors",
                      opt.id === "new" && "capitalize",
                      statusFilter === opt.id
                        ? "bg-background text-foreground shadow-xs"
                        : "text-muted-foreground hover:text-foreground",
                    )}
                  >
                    {opt.label}
                  </button>
                ))}
              </div>
              <div className="flex items-center justify-between text-xs text-muted-foreground">
                <div className="flex items-center gap-2">
                  <Checkbox
                    checked={
                      allVisibleSelected ? true : someVisibleSelected ? "indeterminate" : false
                    }
                    onCheckedChange={(v) => toggleAllVisible(v === true)}
                    aria-label={t("common.selectAll")}
                  />
                  <span>
                    {t("contacts.inbox")} ({groupNumber(filteredList.length)}/
                    {groupNumber(list.length)})
                  </span>
                </div>
              </div>
              <BulkActionBar
                selectedCount={selectedIds.size}
                bulkDeleting={bulkDeleting}
                onClear={clearSelection}
                onBulkDelete={() => void handleBulkDelete()}
              />
            </div>
            <div className="flex-1 overflow-y-auto p-2">
              {filteredList.length === 0 ? (
                <div className="flex flex-col items-center gap-2 rounded-xl border border-dashed bg-blueprint-grid px-3 py-10 text-center text-sm text-muted-foreground">
                  <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                    <Mail className="h-5 w-5 text-primary/70" aria-hidden />
                  </div>
                  <p>{t("contacts.empty")}</p>
                </div>
              ) : (
                filteredList.map((c) => (
                  <div key={c.id} className="flex items-start gap-2">
                    <div className="pt-4 pl-1" onClick={(e) => e.stopPropagation()}>
                      <Checkbox
                        checked={selectedIds.has(c.id)}
                        onCheckedChange={(v) => toggleOne(c.id, v === true)}
                        aria-label={`${t("common.selectItem")} · ${c.name}`}
                      />
                    </div>
                    <button
                      type="button"
                      onClick={() => {
                        setActive(c);
                        setReplyText("");
                      }}
                      className={cn(
                        "flex flex-1 gap-3 rounded-lg p-3 text-left transition-colors hover:bg-muted/60",
                        active?.id === c.id &&
                          "bg-primary/8 shadow-[inset_2px_0_0_hsl(var(--primary))] hover:bg-primary/10",
                      )}
                    >
                      <div
                        className={cn(
                          "flex h-10 w-10 shrink-0 items-center justify-center rounded-full border text-sm font-semibold",
                          c.isReplied
                            ? "border-border bg-muted text-muted-foreground"
                            : "border-primary/20 bg-primary/10 text-primary",
                        )}
                      >
                        {c.name[0]}
                      </div>
                      <div className="min-w-0 flex-1">
                        <div className="flex items-center justify-between gap-2">
                          <p className="truncate text-sm font-semibold text-foreground">{c.name}</p>
                          {!c.isReplied && (
                            <span
                              className="h-2 w-2 shrink-0 rounded-full bg-info"
                              aria-label={t("contacts.new")}
                            />
                          )}
                        </div>
                        <p className="mt-0.5 truncate text-xs font-medium text-foreground/85">
                          {c.subject}
                        </p>
                        <p className="mt-1 flex items-center gap-1 font-mono text-[11px] tabular-nums text-muted-foreground">
                          <Clock className="h-3 w-3" /> {formatDate(c.createdAt)}
                        </p>
                      </div>
                    </button>
                  </div>
                ))
              )}
            </div>
          </aside>

          {/* ---------- Detail pane ---------- */}
          <section className="erp-surface rounded-xl p-6 lg:col-span-7 xl:col-span-8">
            {!active ? (
              <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed bg-blueprint-grid py-20 text-center text-sm text-muted-foreground">
                <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                  <Mail className="h-5 w-5 text-primary/70" aria-hidden />
                </div>
                <p>{t("contacts.selectOne")}</p>
              </div>
            ) : (
              <>
                <div className="mb-5 space-y-3 border-b border-border/80 pb-5">
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="flex min-w-0 items-center gap-3.5">
                      <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-base font-semibold text-primary">
                        {active.name[0]}
                      </div>
                      <div className="min-w-0">
                        <h2 className="truncate text-lg font-semibold text-foreground">
                          {active.subject}
                        </h2>
                        <p className="mt-0.5 text-sm font-medium text-muted-foreground">
                          {active.name}
                        </p>
                      </div>
                    </div>
                    <div className="flex items-center gap-2">
                      {active.isReplied ? (
                        <Badge
                          variant="outline"
                          className="gap-1.5 whitespace-nowrap border-success/40 bg-success-soft font-medium text-success-strong"
                        >
                          <CheckCircle2 className="h-3 w-3" /> {t("contacts.replied")}
                        </Badge>
                      ) : (
                        <Badge
                          variant="outline"
                          className="gap-1.5 whitespace-nowrap border-info/30 bg-info-soft font-medium capitalize text-info-strong"
                        >
                          <span className="h-1.5 w-1.5 rounded-full bg-info" />
                          {t("contacts.new")}
                        </Badge>
                      )}
                      <Button
                        variant="ghost"
                        size="icon"
                        onClick={() => setPendingDelete(active)}
                        title={t("common.delete")}
                        aria-label={t("common.delete")}
                        className="h-8 w-8 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                      >
                        <Trash2 className="h-4 w-4" />
                      </Button>
                    </div>
                  </div>
                  {/* Front / Lemni style metadata strip */}
                  <div className="flex flex-wrap items-center gap-2 font-mono text-xs text-muted-foreground">
                    <span className="inline-flex items-center gap-1.5 rounded-md border border-border/80 bg-slate-50/90 px-2 py-1">
                      <Mail className="h-3 w-3 text-slate-400" /> {active.email}
                    </span>
                    {active.phone && (
                      <span className="inline-flex items-center gap-1.5 rounded-md border border-border/80 bg-slate-50/90 px-2 py-1">
                        <Phone className="h-3 w-3 text-slate-400" /> {active.phone}
                      </span>
                    )}
                    <span className="inline-flex items-center gap-1.5 rounded-md border border-border/80 bg-slate-50/90 px-2 py-1 tabular-nums">
                      <Clock className="h-3 w-3 text-slate-400" /> {formatDate(active.createdAt)}
                    </span>
                  </div>
                </div>

                <div className="mb-5 overflow-hidden rounded-xl border border-border/80 bg-slate-50/45">
                  <div className="border-b border-border/70 bg-slate-50/90 px-4 py-2 text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                    {t("contacts.content")}
                  </div>
                  <p className="whitespace-pre-wrap px-4 py-3.5 text-sm leading-relaxed text-foreground">
                    {active.message}
                  </p>
                </div>

                {active.replyContent && (
                  <div className="mb-5 overflow-hidden rounded-xl border border-success/35 bg-success-soft/50">
                    <div className="border-b border-success/25 bg-success-soft px-4 py-2 text-[11px] font-semibold uppercase tracking-[0.04em] text-success-strong">
                      {t("contacts.replyContent")}
                    </div>
                    <p className="whitespace-pre-wrap px-4 py-3.5 text-sm leading-relaxed text-success-strong">
                      {active.replyContent}
                    </p>
                  </div>
                )}

                {(active.leadId || canCreateLead) && (
                  <div className="mb-4 flex flex-wrap items-center gap-2 rounded-md border bg-muted/30 p-3 text-sm">
                    <span className="font-medium">{t("contacts.lead.title")}</span>
                    {active.leadId ? (
                      <>
                        <span className="text-muted-foreground">{t("contacts.lead.linked")}</span>
                        <Button asChild variant="outline" size="sm">
                          <Link to={`/admin/leads/${active.leadId}`}>
                            {t("contacts.lead.open")}
                          </Link>
                        </Button>
                      </>
                    ) : (
                      <>
                        <span className="text-muted-foreground">{t("contacts.lead.help")}</span>
                        <div className="min-w-56">
                          <SearchableSelect
                            value={leadOwnerId}
                            onChange={setLeadOwnerId}
                            ariaLabel={t("leads.field.owner")}
                            placeholder={t("leads.field.owner")}
                            options={leadOwners.map((person) => personOption(person, t))}
                          />
                        </div>
                        <Button
                          size="sm"
                          onClick={() => void handleCreateLead(active)}
                          disabled={creatingLead}
                        >
                          <UserPlus className="mr-1.5 h-4 w-4" /> {t("contacts.lead.create")}
                        </Button>
                      </>
                    )}
                  </div>
                )}

                {!active.isReplied && (
                  <>
                    <Textarea
                      aria-label={t("contacts.replyContent")}
                      rows={4}
                      value={replyText}
                      onChange={(e) => setReplyText(e.target.value)}
                      placeholder={t("contacts.reply") + "..."}
                      className="resize-none"
                    />
                    <div className="mt-4 flex flex-wrap gap-2">
                      <Button onClick={handleReply} disabled={sending || !replyText.trim()}>
                        <Send className="mr-1.5 h-4 w-4" /> {sending ? "..." : t("contacts.reply")}
                      </Button>
                      <Button variant="outline" onClick={() => handleMarkReplied(active.id)}>
                        <CheckCircle2 className="mr-1.5 h-4 w-4" /> {t("contacts.markReplied")}
                      </Button>
                    </div>
                  </>
                )}
              </>
            )}
          </section>
        </div>
        <AlertDialog
          open={pendingDelete !== null}
          onOpenChange={(open) => {
            if (!open && !deleting) setPendingDelete(null);
          }}
        >
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>{t("common.delete")}</AlertDialogTitle>
              <AlertDialogDescription>
                {t("form.confirmDelete")}
                {pendingDelete ? ` · ${pendingDelete.subject}` : ""}
              </AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel disabled={deleting}>{t("common.cancel")}</AlertDialogCancel>
              <AlertDialogAction
                disabled={deleting}
                onClick={(event) => {
                  event.preventDefault();
                  void handleDelete();
                }}
                className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
              >
                {deleting ? t("common.loading") : t("common.delete")}
              </AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </div>
    </AdminLayout>
  );
};

export default AdminContacts;
