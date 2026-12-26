import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { Fragment, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useUrlChoice } from "@/hooks/useUrlChoice";
import { useSearchParams } from "react-router-dom";
import { Search, Plus, Pencil, Trash2, Loader2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { TRANSLATIONS_CHANGED_EVENT, useI18n } from "@/lib/i18n";
import { useConfirm } from "@/components/ui/confirmation";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import api from "@/lib/api";
import { extractApiError } from "@/lib/apiError";
import { toHostRelativeUrl } from "@/lib/url";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { ListPanel, PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { ListSkeleton, PageEmpty, PageError, PageNoMatches } from "@/components/PageState";
import { statusToneClass } from "@/pages/admin/construction/constructionStatus";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { Button } from "@/components/ui/button";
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
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { cn } from "@/lib/utils";
import { groupNumber } from "@/lib/numberFormat";

/* ─── Helpers ───────────────────────────────────── */

// Fields stored as JSON in the DB that need plain-text conversion for the editor.
const JSON_FIELDS = [
  "Content",
  "Sections",
  "Challenges",
  "Solutions",
  "Highlights",
  "IntroBlocks",
  "ItemsJson",
  "Requirements",
];

/** i18n key for the hint shown below the translation textarea so users know the expected format. */
function fieldHintKey(field: string): string | null {
  if (field === "Sections") return "adminTranslations.hint.sections";
  if (field === "Highlights") return "adminTranslations.hint.highlights";
  if (field === "IntroBlocks") return "adminTranslations.hint.introBlocks";
  if (field === "Content") return "adminTranslations.hint.content";
  return null;
}

/**
 * Convert a backend JSON blob to human-readable plain text for the editor.
 * Must be paired with plainTextToJson when saving.
 */
function jsonToPlainText(raw: string, field: string): string {
  if (!raw) return "";
  try {
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed)) return raw;

    // ContentItem[] — mixed strings and ContentBlock objects (activities/news/projects Content field)
    if (field === "Content") {
      // Repair: previous bug stored the whole ContentItem JSON as a single string element.
      // Detect pattern ["[{...},...text...]"] and unwrap it before converting.
      if (parsed.length === 1 && typeof parsed[0] === "string") {
        const inner = (parsed[0] as string).trim();
        if (inner.startsWith("[")) {
          try {
            const repaired = JSON.parse(inner);
            if (Array.isArray(repaired)) return jsonToPlainText(inner, field);
          } catch {
            /* not JSON, fall through to render as text */
          }
        }
      }

      return (parsed as Array<unknown>)
        .map((item) => {
          if (typeof item === "string") return item;
          const b = item as Record<string, unknown>;
          if (b.type === "text" && typeof b.value === "string") return b.value;
          if (b.type === "image" && typeof b.url === "string") {
            const url = toHostRelativeUrl(b.url);
            const caption = typeof b.caption === "string" ? ` | ${b.caption}` : "";
            return `[IMAGE: ${url}${caption}]`;
          }
          if (b.type === "youtube" && typeof b.url === "string") {
            return `[YOUTUBE: ${b.url}]`;
          }
          return "";
        })
        .filter(Boolean)
        .join("\n\n");
    }

    // string[] — Highlights (one per line), IntroBlocks (--- separator), Content/etc (blank-line-separated)
    if (parsed.every((v: unknown) => typeof v === "string")) {
      if (field === "Highlights") return (parsed as string[]).join("\n");
      if (field === "IntroBlocks") return (parsed as string[]).join("\n---\n");
      return (parsed as string[]).join("\n\n");
    }

    // object[] — Sections: ## Heading\nBullet1\nBullet2
    if (parsed.every((v: unknown) => typeof v === "object" && v !== null)) {
      return (parsed as Record<string, unknown>[])
        .map((s) => {
          const heading = typeof s.heading === "string" ? s.heading : "";
          const bodyArr = Array.isArray(s.body)
            ? (s.body as unknown[]).map(String)
            : typeof s.body === "string"
              ? [s.body]
              : [];
          return `## ${heading}\n${bodyArr.join("\n")}`;
        })
        .join("\n\n");
    }
  } catch {
    /* not JSON */
  }
  return raw;
}

/** Convert plain text back to JSON for storage. Must mirror jsonToPlainText exactly. */
function plainTextToJson(text: string, field: string): string {
  if (!text.trim()) return "";

  if (field === "Content") {
    // Mixed ContentItem[] — paragraphs + [IMAGE: url] / [IMAGE: url | caption] / [YOUTUBE: url]
    const parts = text.split(/\n\n+/).filter(Boolean);
    const items = parts
      .map((part) => {
        const t = part.trim();
        const imgMatch = t.match(/^\[IMAGE:\s*(.*?)(?:\s*\|\s*(.*?))?\]$/s);
        if (imgMatch) {
          const url = imgMatch[1].trim();
          const caption = imgMatch[2]?.trim();
          return caption ? { type: "image", url, caption } : { type: "image", url };
        }
        const ytMatch = t.match(/^\[YOUTUBE:\s*(.*?)\]$/s);
        if (ytMatch) return { type: "youtube", url: ytMatch[1].trim() };
        return t; // plain text paragraph stored as string
      })
      .filter(Boolean);
    return JSON.stringify(items);
  }

  if (field === "Sections") {
    // ## Heading\nBullet1\nBullet2\n\n## Next section...
    const sections = text
      .split(/\n\n+/)
      .filter(Boolean)
      .map((block) => {
        const lines = block.split("\n");
        const m = lines[0].match(/^##\s+(.*)/);
        const heading = m ? m[1].trim() : "";
        const body = (m ? lines.slice(1) : lines).map((l) => l.trim()).filter(Boolean);
        return { heading, body };
      });
    return JSON.stringify(sections);
  }

  if (field === "Highlights") {
    // One per line → string[]
    const items = text
      .split("\n")
      .map((l) => l.trim())
      .filter(Boolean);
    return JSON.stringify(items);
  }

  if (field === "IntroBlocks") {
    // Blocks separated by "---" on its own line → string[]; blank lines within blocks are preserved
    const items = text
      .split(/\n-{3,}\n/)
      .map((l) => l.trim())
      .filter(Boolean);
    return JSON.stringify(items);
  }

  // Challenges, Solutions, Requirements — blank-line separated → string[]
  const parts = text.split(/\n\n+/).filter(Boolean);
  return JSON.stringify(parts);
}

/* ─── Types ─────────────────────────────────────── */

interface TranslationPair {
  key: string;
  category?: string;
  vietnameseValue: string;
  translations: Record<string, string>;
  createdAt: string;
}

interface EntityTypeInfo {
  type: string;
  displayKey: string;
  fields: string[];
  fieldFormats: Record<string, "text" | "content" | "stringArray" | "sections" | "json">;
}

interface EntityItem {
  id: number;
  title: string;
  description?: string;
  hasTranslation: boolean;
  translationCount: number;
  expectedFields: number;
}

/* ─── Constants ──────────────────────────────────── */

const SUPPORTED_LANGS = ["en", "zh", "ja"] as const;
const LANG_LABELS: Record<string, string> = {
  vi: "🇻🇳 VI",
  en: "🇺🇸 English",
  zh: "🇨🇳 中文",
  ja: "🇯🇵 日本語",
};
const ALL_LANGS = ["vi", "en", "zh", "ja"] as const;
const PAGE_SIZE = 20;

const usesPlainTextEditor = (typeInfo: EntityTypeInfo, field: string) =>
  typeInfo.fieldFormats[field] !== "json" && JSON_FIELDS.includes(field);

const prettyJson = (value: string) => {
  if (!value.trim()) return "";
  try {
    return JSON.stringify(JSON.parse(value), null, 2);
  } catch {
    return value;
  }
};

const contentFieldKey = (field: string) => `translations.contentField.${field}`;

/* ─── Component ──────────────────────────────────── */

const TranslationsPage = () => {
  const uiError = useUiError();
  const { t } = useI18n();
  const confirmAction = useConfirm();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canViewInterface = has(ADMIN_PERMS.translations);
  const canViewContent = has(ADMIN_PERMS.entityTranslations);
  const canManageTranslations = has(ADMIN_PERMS.translationsManage);
  const canTranslateContent = has(ADMIN_PERMS.entityTranslationsManage);
  const tabs = useMemo(
    () => [
      ...(canViewInterface ? ["static" as const] : []),
      ...(canViewContent ? ["entity" as const] : []),
    ],
    [canViewInterface, canViewContent],
  );
  const [searchParams, setSearchParams] = useSearchParams();
  // The tab lives in the address, so Back and refresh return to the same list.
  const [tab, setTab] = useUrlChoice("tab", tabs);

  /* ── Static translations state ── */
  const [pairs, setPairs] = useState<TranslationPair[]>([]);
  const [categories, setCategories] = useState<string[]>([]);
  const [filterCat, setFilterCat] = useState("");
  const [searchInput, setSearchInput] = useState("");
  const [searchQ, setSearchQ] = useState("");
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const startPairsRequest = useRequestGuard();
  const [page, setPage] = useState(1);

  /* ── Static modal ── */
  const [modalOpen, setModalOpen] = useState(false);
  const [pairSaving, setPairSaving] = useState(false);
  const [pairError, setPairError] = useState<string | null>(null);
  const pairDialog = useRef<HTMLDivElement>(null);
  const [showPairErrors, setShowPairErrors] = useState(false);
  const [modalMode, setModalMode] = useState<"add" | "edit">("add");
  const [draft, setDraft] = useState({
    key: "",
    category: "",
    vi: "",
    en: "",
    zh: "",
    ja: "",
  });

  /* ── Entity translations state ── */
  const [entityTypes, setEntityTypes] = useState<EntityTypeInfo[]>([]);
  const [selectedType, setSelectedType] = useState(searchParams.get("type") ?? "");
  const [entityItems, setEntityItems] = useState<EntityItem[]>([]);
  const [entityLoading, setEntityLoading] = useState(false);
  const [entityError, setEntityError] = useState<string | null>(null);
  const [typesRevision, setTypesRevision] = useState(0);
  const [entitySearch, setEntitySearch] = useState("");
  const filteredEntityItems = useMemo(() => {
    const query = entitySearch.trim().toLowerCase();
    if (!query) return entityItems;
    return entityItems.filter((item) =>
      `${item.title} ${item.description ?? ""}`.toLowerCase().includes(query),
    );
  }, [entityItems, entitySearch]);

  /* ── Entity translate modal ── */
  const [entityModalOpen, setEntityModalOpen] = useState(false);
  const [entityModalItem, setEntityModalItem] = useState<EntityItem | null>(null);
  const [entityModalType, setEntityModalType] = useState<EntityTypeInfo | null>(null);
  const [entityOriginal, setEntityOriginal] = useState<Record<string, string>>({});
  const [entityTranslations, setEntityTranslations] = useState<
    Record<string, Record<string, string>>
  >({});
  const [entityModalLang, setEntityModalLang] = useState("en");
  const [entitySaving, setEntitySaving] = useState(false);
  const entityDialog = useRef<HTMLDivElement>(null);
  const [entitySaveError, setEntitySaveError] = useState<{
    message: string;
    field?: string;
  } | null>(null);

  useEffect(() => {
    if (entitySaveError?.field) {
      entityDialog.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
    }
  }, [entitySaveError]);

  /* ─── Fetch static translations ─── */
  // Search waits for a pause in typing instead of asking the server on every key.
  useEffect(() => {
    const timer = window.setTimeout(() => {
      setSearchQ(searchInput.trim());
      setPage(1);
    }, 300);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const fetchPairs = useCallback(async () => {
    // Only the newest request may change the list, so a slow older reply cannot overwrite it.
    const isCurrent = startPairsRequest();
    setLoading(true);
    setLoadError(null);
    try {
      const params: Record<string, string> = {};
      if (filterCat) params.category = filterCat;
      if (searchQ) params.search = searchQ;
      const { data } = await api.get<TranslationPair[]>("/translations/admin", { params });
      if (isCurrent()) setPairs(data);
    } catch (error) {
      if (isCurrent()) setLoadError(uiError(error));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [filterCat, searchQ, startPairsRequest, uiError]);

  const fetchCategories = useCallback(async () => {
    try {
      const { data } = await api.get<string[]>("/translations/categories");
      setCategories(data);
    } catch {
      /* ignore */
    }
  }, []);

  useEffect(() => {
    if (!canViewInterface) return;
    fetchPairs();
    fetchCategories();
  }, [canViewInterface, fetchPairs, fetchCategories]);

  /* ─── Fetch entity types ─── */
  useEffect(() => {
    if (tab !== "entity") return;
    setEntityError(null);
    api
      .get<EntityTypeInfo[]>("/translations/entity/types")
      .then(({ data }) => {
        setEntityTypes(data);
        if (data.length > 0 && !selectedType) setSelectedType(data[0].type);
      })
      .catch((error) => setEntityError(uiError(error)));
  }, [selectedType, tab, typesRevision, uiError]);

  /* ─── Fetch entities for selected type ─── */
  const fetchEntities = useCallback(async () => {
    if (!selectedType) return;
    setEntityLoading(true);
    setEntityError(null);
    try {
      const { data } = await api.get<{ items: EntityItem[] }>(
        `/translations/entity/${selectedType}`,
      );
      setEntityItems(data?.items ?? []);
    } catch (error) {
      setEntityItems([]);
      setEntityError(uiError(error));
    } finally {
      setEntityLoading(false);
    }
  }, [selectedType, uiError]);

  useEffect(() => {
    if (tab === "entity" && selectedType) fetchEntities();
  }, [tab, selectedType, fetchEntities]);

  /* ─── Static CRUD handlers ─── */
  const openAdd = () => {
    setDraft({ key: "", category: "", vi: "", en: "", zh: "", ja: "" });
    setShowPairErrors(false);
    setPairError(null);
    setModalMode("add");
    setModalOpen(true);
  };

  const openEdit = (p: TranslationPair) => {
    setDraft({
      key: p.key,
      category: p.category ?? "",
      vi: p.vietnameseValue,
      en: p.translations["en"] ?? "",
      zh: p.translations["zh"] ?? "",
      ja: p.translations["ja"] ?? "",
    });
    setShowPairErrors(false);
    setPairError(null);
    setModalMode("edit");
    setModalOpen(true);
  };

  const savePair = async () => {
    if (pairSaving) return;
    setPairError(null);
    if (!draft.key.trim() || !draft.vi.trim()) {
      setShowPairErrors(true);
      requestAnimationFrame(() =>
        pairDialog.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus(),
      );
      return;
    }
    setPairSaving(true);
    try {
      const translations: Record<string, string> = {};
      if (draft.en) translations.en = draft.en;
      if (draft.zh) translations.zh = draft.zh;
      if (draft.ja) translations.ja = draft.ja;
      await api.post("/translations/pair", {
        key: draft.key,
        vietnameseValue: draft.vi,
        translations,
        category: draft.category || null,
      });
      toast({ title: modalMode === "add" ? t("form.created") : t("form.updated") });
      setModalOpen(false);
      fetchPairs();
    } catch (error) {
      setPairError(uiError(error));
    } finally {
      setPairSaving(false);
    }
  };

  const deletePair = async (key: string) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await api.delete(`/translations/key/${encodeURIComponent(key)}`);
      toast({ title: t("form.deleted") });
      fetchPairs();
    } catch {
      toast({ title: t("auth.error"), variant: "destructive" });
    }
  };

  /* ─── Entity translate modal ─── */
  const openEntityTranslate = async (item: EntityItem) => {
    const typeInfo = entityTypes.find((et) => et.type === selectedType);
    if (!typeInfo) return;
    setEntitySaveError(null);
    setEntityModalItem(item);
    setEntityModalType(typeInfo);
    setEntityModalLang("en");
    try {
      const { data } = await api.get(`/translations/entity/${selectedType}/${item.id}`);

      // Keep raw original so we can extract media blocks for pre-population
      const rawOrig: Record<string, string> = { ...(data.original ?? {}) };

      // Convert JSON fields to plain text for display
      const orig: Record<string, string> = { ...rawOrig };
      for (const f of typeInfo.fields) {
        if (usesPlainTextEditor(typeInfo, f) && orig[f]) {
          orig[f] = jsonToPlainText(orig[f], f);
        } else if (typeInfo.fieldFormats[f] === "json" && orig[f]) {
          orig[f] = prettyJson(orig[f]);
        }
      }
      setEntityOriginal(orig);

      const trans: Record<string, Record<string, string>> = data.translations ?? {};
      for (const lang of Object.keys(trans)) {
        for (const f of typeInfo.fields) {
          if (usesPlainTextEditor(typeInfo, f) && trans[lang][f]) {
            trans[lang][f] = jsonToPlainText(trans[lang][f], f);
          } else if (typeInfo.fieldFormats[f] === "json" && trans[lang][f]) {
            trans[lang][f] = prettyJson(trans[lang][f]);
          }
        }
      }

      // Pre-populate empty Content translations with media blocks from original.
      // Images and videos are language-neutral — only text paragraphs need translation.
      if (rawOrig["Content"]) {
        try {
          const origItems = JSON.parse(rawOrig["Content"]) as Array<unknown>;
          const mediaText = origItems
            .filter(
              (it) =>
                typeof it === "object" &&
                it !== null &&
                ((it as Record<string, string>).type === "image" ||
                  (it as Record<string, string>).type === "youtube"),
            )
            .map((it) => {
              const b = it as Record<string, string>;
              if (b.type === "image") {
                const url = toHostRelativeUrl(b.url);
                const caption = b.caption ? ` | ${b.caption}` : "";
                return `[IMAGE: ${url}${caption}]`;
              }
              return `[YOUTUBE: ${b.url}]`;
            })
            .join("\n\n");

          if (mediaText) {
            for (const lang of SUPPORTED_LANGS) {
              if (!trans[lang]) trans[lang] = {};
              if (!trans[lang]["Content"]) {
                trans[lang]["Content"] = mediaText;
              }
            }
          }
        } catch {
          /* ignore parse errors */
        }
      }

      setEntityTranslations(trans);
    } catch {
      setEntityOriginal({});
      setEntityTranslations({});
    }
    setEntityModalOpen(true);
  };

  const saveEntityTranslations = async () => {
    if (!entityModalItem || !entityModalType || entitySaving) return;
    setEntitySaveError(null);
    const isAsBuiltCategory = entityModalType.type === "AsBuiltDocumentCategory";
    if (isAsBuiltCategory) {
      const name = entityTranslations[entityModalLang]?.Name ?? "";
      if (!name.trim()) {
        setEntitySaveError({ field: "Name", message: t("translations.nameRequired") });
        return;
      }
      if (name.trim().length > 200) {
        setEntitySaveError({ field: "Name", message: t("translations.nameTooLong") });
        return;
      }
    }
    setEntitySaving(true);
    try {
      const raw = entityTranslations[entityModalLang] ?? {};
      const fields: Record<string, string> = {};
      for (const [k, v] of Object.entries(raw)) {
        if (entityModalType.fieldFormats[k] === "json") {
          try {
            fields[k] = JSON.stringify(JSON.parse(v));
          } catch {
            setEntitySaveError({ field: k, message: t("translations.invalidJson") });
            return;
          }
        } else {
          fields[k] = usesPlainTextEditor(entityModalType, k) ? plainTextToJson(v, k) : v;
        }
      }
      await api.post(`/translations/entity/${entityModalType.type}/${entityModalItem.id}`, {
        languageCode: entityModalLang,
        translations: fields,
      });
      if (entityModalType.type === "RoleGroup") {
        window.dispatchEvent(new Event(TRANSLATIONS_CHANGED_EVENT));
      }
      toast({ title: t("form.updated") });
      setEntityModalOpen(false);
      fetchEntities();
    } catch (error) {
      setEntitySaveError({ message: uiError(error) });
    } finally {
      setEntitySaving(false);
    }
  };

  const resetEntityTranslations = async () => {
    if (!entityModalItem || !entityModalType || entitySaving) return;
    if (
      !(await confirmAction(t("translations.confirmReset"), {
        confirmLabel: t("translations.reset"),
      }))
    )
      return;
    setEntitySaving(true);
    try {
      await api.delete(`/translations/entity/${entityModalType.type}/${entityModalItem.id}`);
      if (entityModalType.type === "RoleGroup") {
        window.dispatchEvent(new Event(TRANSLATIONS_CHANGED_EVENT));
      }
      toast({ title: t("translations.resetSuccess") });
      setEntityModalOpen(false);
      fetchEntities();
    } catch {
      toast({ title: t("auth.error"), variant: "destructive" });
    } finally {
      setEntitySaving(false);
    }
  };

  const updateEntityField = (field: string, value: string) => {
    setEntityTranslations((prev) => ({
      ...prev,
      [entityModalLang]: { ...(prev[entityModalLang] ?? {}), [field]: value },
    }));
  };

  const handleExportStaticTranslations = () => {
    downloadCsv({
      filename: createCsvFilename("admin-translations"),
      columns: [
        { header: "Key", value: "key" },
        { header: "Category", value: (row) => row.category ?? "" },
        { header: "VI", value: "vietnameseValue" },
        { header: "EN", value: (row) => row.translations.en ?? "" },
        { header: "ZH", value: (row) => row.translations.zh ?? "" },
        { header: "JA", value: (row) => row.translations.ja ?? "" },
        { header: "Created at", value: "createdAt" },
      ],
      rows: pairs,
    });
  };

  /* ─── Pagination ─── */
  const paged = pairs.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE);
  const narrowed = searchInput.trim() !== "" || filterCat !== "";
  const clearStaticFilters = () => {
    setSearchInput("");
    setSearchQ("");
    setFilterCat("");
    setPage(1);
  };

  const rowActions = (p: TranslationPair) =>
    canManageTranslations && (
      <div className="flex justify-end gap-1">
        <Button
          size="icon"
          variant="ghost"
          onClick={() => openEdit(p)}
          aria-label={`${t("common.edit")} ${p.key}`}
        >
          <Pencil className="h-4 w-4" />
        </Button>
        <Button
          size="icon"
          variant="ghost"
          className="text-destructive hover:text-destructive"
          onClick={() => deletePair(p.key)}
          aria-label={`${t("common.delete")} ${p.key}`}
        >
          <Trash2 className="h-4 w-4" />
        </Button>
      </div>
    );

  const entityStatus = (item: EntityItem) =>
    item.translationCount === item.expectedFields ? (
      <span className={statusToneClass("success")}>
        {t("translations.translated")} ({groupNumber(item.translationCount)}/
        {groupNumber(item.expectedFields)})
      </span>
    ) : item.translationCount > 0 ? (
      <span className={statusToneClass("info")}>
        {t("translations.partiallyTranslated")} ({groupNumber(item.translationCount)}/
        {groupNumber(item.expectedFields)})
      </span>
    ) : (
      <span className={statusToneClass("warning")}>{t("translations.notTranslated")}</span>
    );

  /* ─── Render ─── */
  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("nav.translations")}
          count={tab === "static" && !loading && !loadError ? pairs.length : undefined}
          description={t("translations.subtitle")}
          actions={
            tab === "static" && (
              <>
                <AdminExportButton
                  onClick={handleExportStaticTranslations}
                  disabled={loading || pairs.length === 0}
                />
                {canManageTranslations && (
                  <Button onClick={openAdd}>
                    <Plus className="mr-1.5 h-4 w-4" /> {t("translations.addKey")}
                  </Button>
                )}
              </>
            )
          }
        />

        {tabs.length > 1 && (
          <PageTabs<"static" | "entity">
            label={t("nav.translations")}
            value={tab}
            onChange={setTab}
            tabs={tabs.map((value) => ({
              value,
              label: t(value === "static" ? "translations.tab.ui" : "translations.tab.entity"),
            }))}
          />
        )}

        {/* ════════ TAB 1: Static UI Translations ════════ */}
        {tab === "static" && (
          <ListPanel
            search={
              <div className="relative">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  aria-label={t("common.search")}
                  value={searchInput}
                  onChange={(e) => setSearchInput(e.target.value)}
                  placeholder={t("translations.searchPlaceholder")}
                  className="pl-9"
                />
              </div>
            }
            filterCount={filterCat ? 1 : 0}
            filtersOpen={filtersOpen}
            onFiltersOpenChange={setFiltersOpen}
            onClear={narrowed ? clearStaticFilters : undefined}
            filters={
              <div className="space-y-2">
                <Label htmlFor="translation-category" className="text-xs">
                  {t("translations.field.category")}
                </Label>
                <Select
                  value={filterCat || "__all__"}
                  onValueChange={(v) => {
                    setFilterCat(v === "__all__" ? "" : v);
                    setPage(1);
                  }}
                >
                  <SelectTrigger id="translation-category">
                    <SelectValue placeholder={t("translations.allCategories")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all__">{t("translations.allCategories")}</SelectItem>
                    {categories.map((c) => (
                      <SelectItem key={c} value={c}>
                        {c}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            }
            footer={
              !loading &&
              !loadError &&
              pairs.length > PAGE_SIZE && (
                <ListPagination
                  page={page}
                  pageSize={PAGE_SIZE}
                  total={pairs.length}
                  onPageChange={setPage}
                />
              )
            }
          >
            {loadError ? (
              <div className="p-3">
                <PageError message={loadError} onRetry={() => void fetchPairs()} />
              </div>
            ) : loading && pairs.length === 0 ? (
              <div className="p-3">
                <ListSkeleton />
              </div>
            ) : paged.length === 0 ? (
              <div className="p-3">
                {narrowed ? (
                  <PageNoMatches onClear={clearStaticFilters} />
                ) : (
                  <PageEmpty message={t("translations.empty")} />
                )}
              </div>
            ) : (
              <div aria-busy={loading} className={cn(loading && "opacity-60")}>
                {/* Below xl the four language columns do not fit, so each key is a row of
                    its own with the languages listed under it. */}
                <ul className="divide-y xl:hidden">
                  {paged.map((p) => (
                    <li key={p.key} className="space-y-2 p-4">
                      <div className="flex items-start justify-between gap-2">
                        <div className="min-w-0">
                          <code className="inline-block break-all rounded border border-indigo/50 bg-indigo/8 px-1.5 py-0.5 text-xs font-semibold text-indigo">
                            {p.key}
                          </code>
                          {p.category && (
                            <p className="mt-1 text-xs text-muted-foreground">{p.category}</p>
                          )}
                        </div>
                        {rowActions(p)}
                      </div>
                      <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
                        {ALL_LANGS.map((lang) => (
                          <Fragment key={lang}>
                            <dt className="text-muted-foreground">{LANG_LABELS[lang]}</dt>
                            <dd className="min-w-0 break-words">
                              {(lang === "vi" ? p.vietnameseValue : p.translations[lang]) || "—"}
                            </dd>
                          </Fragment>
                        ))}
                      </dl>
                    </li>
                  ))}
                </ul>

                <div
                  role="region"
                  tabIndex={0}
                  aria-label={t("nav.translations")}
                  className="hidden overflow-x-auto xl:block"
                >
                  <table className="w-full text-sm">
                    <thead className="border-b bg-workspace/90 text-left text-[11px] font-semibold text-muted-foreground">
                      <tr>
                        <th scope="col" className="px-4 py-2.5">
                          {t("translations.field.key")}
                        </th>
                        {ALL_LANGS.map((lang) => (
                          <th scope="col" key={lang} className="px-4 py-2.5">
                            {LANG_LABELS[lang]}
                          </th>
                        ))}
                        {canManageTranslations && (
                          <th scope="col" className="w-24 px-4 py-2.5">
                            <span className="sr-only">{t("common.actions")}</span>
                          </th>
                        )}
                      </tr>
                    </thead>
                    <tbody className="divide-y">
                      {paged.map((p) => (
                        <tr
                          key={p.key}
                          className="group align-top transition-colors hover:bg-muted/40"
                        >
                          <td className="px-4 py-3">
                            <code className="inline-block break-all rounded border border-indigo/50 bg-indigo/8 px-1.5 py-0.5 text-xs font-semibold text-indigo">
                              {p.key}
                            </code>
                            {p.category && (
                              <p className="mt-1 text-xs text-muted-foreground">{p.category}</p>
                            )}
                          </td>
                          {ALL_LANGS.map((lang) => {
                            const value = lang === "vi" ? p.vietnameseValue : p.translations[lang];
                            return (
                              <td
                                key={lang}
                                className={cn(
                                  "max-w-56 px-4 py-3",
                                  !value && "text-muted-foreground",
                                )}
                              >
                                <span className="line-clamp-2 break-words" title={value}>
                                  {value || "—"}
                                </span>
                              </td>
                            );
                          })}
                          {canManageTranslations && (
                            <td className="px-4 py-2">
                              <div className="row-actions-reveal">{rowActions(p)}</div>
                            </td>
                          )}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            )}
          </ListPanel>
        )}

        {/* ════════ TAB 2: Entity (Content) Translations ════════ */}
        {tab === "entity" && (
          <section className="erp-surface overflow-hidden rounded-xl">
            <div className="flex flex-wrap items-center gap-2 border-b bg-muted/20 p-3.5">
              <Label htmlFor="content-translation-type" className="text-sm">
                {t("translations.contentType")}
              </Label>
              <Select
                value={selectedType}
                onValueChange={(value) => {
                  setSelectedType(value);
                  setEntitySearch("");
                  setSearchParams(
                    (prev) => {
                      const params = new URLSearchParams(prev);
                      params.set("type", value);
                      return params;
                    },
                    { replace: true },
                  );
                }}
              >
                <SelectTrigger id="content-translation-type" className="w-full sm:w-60">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {entityTypes.map((et) => (
                    <SelectItem key={et.type} value={et.type}>
                      {t(et.displayKey)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
              <div className="relative min-w-0 flex-1 basis-56 sm:max-w-xs">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  value={entitySearch}
                  onChange={(event) => setEntitySearch(event.target.value)}
                  placeholder={t("common.search")}
                  className="pl-9"
                  aria-label={t("common.search")}
                />
              </div>
            </div>

            {entityError ? (
              <div className="p-3">
                <PageError
                  message={entityError}
                  onRetry={() =>
                    // Without a content type the list of types itself failed to load.
                    selectedType ? void fetchEntities() : setTypesRevision((n) => n + 1)
                  }
                />
              </div>
            ) : entityLoading ? (
              <div className="p-3">
                <ListSkeleton />
              </div>
            ) : filteredEntityItems.length === 0 ? (
              <div className="p-3">
                {entityItems.length === 0 ? (
                  <PageEmpty message={t("translations.entityEmpty")} />
                ) : (
                  <PageNoMatches onClear={() => setEntitySearch("")} />
                )}
              </div>
            ) : (
              <ul className="divide-y">
                {filteredEntityItems.map((item) => (
                  <li
                    key={item.id}
                    data-testid={`content-translation-item-${item.id}`}
                    className="flex flex-col gap-3 p-4 transition-colors hover:bg-muted/30 sm:flex-row sm:items-center sm:justify-between"
                  >
                    <div className="min-w-0 space-y-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <h3 className="font-medium text-foreground">{item.title}</h3>
                      </div>
                      {item.description && (
                        <p className="line-clamp-1 text-sm text-muted-foreground">
                          {item.description}
                        </p>
                      )}
                    </div>
                    <div className="flex shrink-0 flex-wrap items-center gap-3">
                      {entityStatus(item)}
                      <Button size="sm" variant="outline" onClick={() => openEntityTranslate(item)}>
                        {canTranslateContent ? (
                          <>
                            <Pencil className="mr-1.5 h-3.5 w-3.5" />
                            {t("translations.translate")}
                          </>
                        ) : (
                          t("common.view")
                        )}
                      </Button>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>
        )}
      </div>

      {/* ════════ Static Translation Modal ════════ */}
      <Dialog open={modalOpen} onOpenChange={(open) => !pairSaving && setModalOpen(open)}>
        <DialogContent
          ref={pairDialog}
          className="max-h-[calc(100dvh-2rem)] grid-rows-[auto_minmax(0,1fr)_auto] overflow-hidden sm:max-w-2xl"
        >
          <DialogHeader>
            <DialogTitle>
              {modalMode === "add"
                ? t("translations.addModalTitle")
                : t("translations.editModalTitle")}
            </DialogTitle>
          </DialogHeader>

          <div className="min-h-0 space-y-4 overflow-y-auto overscroll-contain pr-1">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label htmlFor="tk-key" className="text-xs">
                  {t("translations.field.key")} *
                </Label>
                <Input
                  required
                  aria-invalid={showPairErrors && !draft.key.trim()}
                  aria-describedby={
                    showPairErrors && !draft.key.trim() ? "tk-key-error" : undefined
                  }
                  id="tk-key"
                  value={draft.key}
                  onChange={(e) => setDraft({ ...draft, key: e.target.value })}
                  placeholder="e.g. home.hero.title"
                  className="h-9 font-mono"
                  disabled={modalMode === "edit"}
                />
                {showPairErrors && !draft.key.trim() && (
                  <p id="tk-key-error" role="alert" className="text-xs text-destructive">
                    {t("form.required")}
                  </p>
                )}
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="tk-cat" className="text-xs">
                  {t("translations.field.category")}
                </Label>
                <Input
                  id="tk-cat"
                  value={draft.category}
                  onChange={(e) => setDraft({ ...draft, category: e.target.value })}
                  list="cat-suggestions"
                  placeholder="e.g. home"
                  className="h-9"
                />
                <datalist id="cat-suggestions">
                  {categories.map((c) => (
                    <option key={c} value={c} />
                  ))}
                </datalist>
              </div>
            </div>

            <div className="space-y-3">
              {[
                { lang: "vi", label: "🇻🇳 Tiếng Việt *", key: "vi" as const },
                { lang: "en", label: "🇺🇸 English", key: "en" as const },
                { lang: "zh", label: "🇨🇳 中文", key: "zh" as const },
                { lang: "ja", label: "🇯🇵 日本語", key: "ja" as const },
              ].map((l) => (
                <div key={l.lang} className="space-y-1.5">
                  <Label htmlFor={`tk-${l.lang}`} className="text-xs">
                    {l.label}
                  </Label>
                  <Textarea
                    required={l.lang === "vi"}
                    aria-invalid={l.lang === "vi" && showPairErrors && !draft.vi.trim()}
                    aria-describedby={
                      l.lang === "vi" && showPairErrors && !draft.vi.trim()
                        ? "tk-vi-error"
                        : undefined
                    }
                    id={`tk-${l.lang}`}
                    value={draft[l.key]}
                    onChange={(e) => setDraft({ ...draft, [l.key]: e.target.value })}
                    rows={2}
                  />
                  {l.lang === "vi" && showPairErrors && !draft.vi.trim() && (
                    <p id="tk-vi-error" role="alert" className="text-xs text-destructive">
                      {t("form.required")}
                    </p>
                  )}
                </div>
              ))}
            </div>
          </div>
          <DialogFooter className="block">
            {pairError && (
              <p role="alert" className="mb-2 text-sm text-destructive">
                {pairError}
              </p>
            )}
            <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
              <Button variant="outline" disabled={pairSaving} onClick={() => setModalOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button onClick={savePair} disabled={pairSaving}>
                {t(pairSaving ? "common.saving" : "common.save")}
              </Button>
            </div>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* ════════ Entity Translation Modal ════════ */}
      <Dialog
        open={entityModalOpen}
        onOpenChange={(open) => !entitySaving && setEntityModalOpen(open)}
      >
        <DialogContent
          ref={entityDialog}
          className="max-h-[calc(100dvh-2rem)] grid-rows-[auto_minmax(0,1fr)_auto] overflow-hidden sm:max-w-4xl"
        >
          {entityModalItem && entityModalType && (
            <>
              <DialogHeader className="space-y-1">
                <DialogTitle className="break-words">
                  {t("translations.entityModalTitle").replace("{name}", entityModalItem.title)}
                </DialogTitle>
                <p className="text-xs text-muted-foreground">{t(entityModalType.displayKey)}</p>
              </DialogHeader>

              <div className="min-h-0 space-y-4 overflow-y-auto overscroll-contain pr-1">
                <div className="flex justify-end">
                  <div className="inline-flex max-w-full flex-wrap gap-1 rounded-md border bg-muted p-1">
                    {SUPPORTED_LANGS.map((lang) => (
                      <button
                        key={lang}
                        type="button"
                        aria-pressed={entityModalLang === lang}
                        onClick={() => {
                          setEntityModalLang(lang);
                          setEntitySaveError(null);
                        }}
                        className={cn(
                          "rounded-sm px-3 py-1.5 text-xs font-medium transition",
                          entityModalLang === lang
                            ? "bg-background text-foreground"
                            : "text-muted-foreground hover:text-foreground",
                        )}
                      >
                        {LANG_LABELS[lang]}
                      </button>
                    ))}
                  </div>
                </div>

                <div className="space-y-4">
                  {entityModalType.fields.map((field) => {
                    const rows =
                      entityModalType.fieldFormats[field] === "json"
                        ? 12
                        : [
                              "Content",
                              "Sections",
                              "Challenges",
                              "Solutions",
                              "Description",
                              "IntroBlocks",
                              "ItemsJson",
                            ].includes(field)
                          ? 8
                          : ["Highlights", "Requirements"].includes(field)
                            ? 5
                            : 3;
                    const hintKey = fieldHintKey(field);
                    const required =
                      canTranslateContent &&
                      entityModalType.type === "AsBuiltDocumentCategory" &&
                      field === "Name";
                    const fieldError =
                      entitySaveError?.field === field ? entitySaveError.message : null;
                    return (
                      <div
                        key={field}
                        className="grid gap-3 border-b pb-4 last:border-0 sm:grid-cols-2 sm:gap-4"
                      >
                        <FieldScope className="space-y-1.5">
                          <Label className="text-xs">
                            🇻🇳 {t(contentFieldKey(field))} ({t("translations.source")})
                          </Label>
                          <Textarea
                            value={entityOriginal[field] ?? ""}
                            readOnly
                            rows={rows}
                            className="resize-y bg-muted/50 font-mono"
                          />
                        </FieldScope>
                        <FieldScope className="space-y-1.5">
                          {/* The star is drawn, not typed, so the label's text stays the field's name. */}
                          <Label className={cn("text-xs", required && "after:content-['_*']")}>
                            {LANG_LABELS[entityModalLang]} {t(contentFieldKey(field))}
                          </Label>
                          <Textarea
                            required={required}
                            aria-invalid={Boolean(fieldError)}
                            aria-describedby={fieldError ? `entity-error-${field}` : undefined}
                            value={entityTranslations[entityModalLang]?.[field] ?? ""}
                            onChange={(e) => updateEntityField(field, e.target.value)}
                            readOnly={!canTranslateContent}
                            maxLength={
                              entityModalType.type === "AsBuiltDocumentCategory" ? 200 : undefined
                            }
                            rows={rows}
                            className="resize-y font-mono"
                          />
                          {fieldError && (
                            <p
                              id={`entity-error-${field}`}
                              role="alert"
                              className="text-xs text-destructive"
                            >
                              {fieldError}
                            </p>
                          )}
                          {hintKey && (
                            <p className="text-xs leading-relaxed text-muted-foreground">
                              {t(hintKey)}
                            </p>
                          )}
                        </FieldScope>
                      </div>
                    );
                  })}
                </div>
              </div>
              <DialogFooter className="block">
                {entitySaveError && !entitySaveError.field && (
                  <p role="alert" className="mb-2 text-sm text-destructive">
                    {entitySaveError.message}
                  </p>
                )}
                <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
                  <Button
                    variant="outline"
                    disabled={entitySaving}
                    onClick={() => setEntityModalOpen(false)}
                  >
                    {t("common.cancel")}
                  </Button>
                  {canTranslateContent && entityModalItem.hasTranslation && (
                    <Button
                      variant="destructive"
                      onClick={resetEntityTranslations}
                      disabled={entitySaving}
                    >
                      {t("translations.reset")}
                    </Button>
                  )}
                  {canTranslateContent && (
                    <Button onClick={saveEntityTranslations} disabled={entitySaving}>
                      {entitySaving && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
                      {t("common.save")}
                    </Button>
                  )}
                </div>
              </DialogFooter>
            </>
          )}
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default TranslationsPage;
