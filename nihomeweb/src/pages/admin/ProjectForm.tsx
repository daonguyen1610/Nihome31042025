import { getUiError } from "@/lib/apiError";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { FieldScope, FieldControl } from "@/components/ui/field-scope";
import { useEffect, useId, useMemo, useState } from "react";
import { useParams } from "react-router-dom";
import { Save, Plus, Trash2 } from "lucide-react";
import { RouteFormDialog } from "@/components/admin/RouteFormDialog";
import { useFormDialog } from "@/hooks/useFormDialog";
import { useI18n } from "@/lib/i18n";
import { todayIsoDate } from "@/lib/displaySettings";
import { useToast } from "@/hooks/use-toast";
import { adminApi, slugify } from "@/services/adminApi";
import type { UpsertProjectRequest } from "@/services/adminApi";
import { useProject, useProjectCategories } from "@/hooks/useContentApi";
import { localizedName } from "@/lib/category";
import { PageLoading, PageError } from "@/components/PageState";
import GalleryEditor from "@/components/admin/GalleryEditor";
import FeaturedImageUploader from "@/components/admin/FeaturedImageUploader";
import ContentBlockEditor from "@/components/admin/ContentBlockEditor";
import type { ContentItem } from "@/services/contentApi";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { InfoTip } from "@/components/ui/info-tip";

interface FormData {
  id: number;
  slug: string;
  imageUrl: string;
  gallery: string[];
  name: string;
  client: string;
  location: string;
  scale: string;
  scope: string;
  status: string;
  year: string;
  category: string;
  categoryId: number | null;
  description: string;
  challenges: string[];
  solutions: string[];
  highlights: { label: string; value: string }[];
  content: ContentItem[];
}

const empty: FormData = {
  id: 0,
  slug: "",
  imageUrl: "",
  gallery: [],
  name: "",
  client: "",
  location: "",
  scale: "",
  scope: "",
  status: "ongoing",
  year: "",
  category: "",
  categoryId: null,
  description: "",
  challenges: [],
  solutions: [],
  highlights: [],
  content: [],
};

const ProjectForm = ({ mode }: { mode: "create" | "edit" }) => {
  const { slug } = useParams();
  const { close, saved } = useFormDialog("/admin/projects");
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const {
    data: existing,
    loading,
    error,
    refetch,
  } = useProject(mode === "edit" ? (slug ?? "") : "");
  const { data: categories } = useProjectCategories(true);
  const [data, setData] = useState<FormData>(empty);
  const contentTitleId = useId();
  const [initialized, setInitialized] = useState(false);
  const [invalidName, setInvalidName] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uploadingImage, setUploadingImage] = useState(false);
  const [pendingImageFile, setPendingImageFile] = useState<File | null>(null);
  const [pendingImagePreview, setPendingImagePreview] = useState<string | null>(null);

  const categoryOptions = useMemo(() => {
    return (categories ?? [])
      .map((item) => ({ id: item.id, name: item.name, label: localizedName(item, lang) }))
      .sort((a, b) => a.label.localeCompare(b.label, lang));
  }, [categories, lang]);
  if (mode === "edit" && existing && !initialized) {
    setData({
      id: existing.id,
      slug: existing.slug,
      imageUrl: existing.imageUrl,
      gallery: existing.gallery ?? [],
      name: existing.name,
      client: existing.client,
      location: existing.location,
      scale: existing.scale,
      scope: existing.scope,
      status: existing.status,
      year: existing.year ?? "",
      category: existing.category ?? "",
      categoryId: existing.categoryId ?? null,
      description: existing.description ?? "",
      challenges: existing.challenges ?? [],
      solutions: existing.solutions ?? [],
      highlights: existing.highlights ?? [],
      content: existing.content ?? [],
    });
    setInitialized(true);
  }

  const update = <K extends keyof FormData>(key: K, value: FormData[K]) =>
    setData((d) => ({ ...d, [key]: value }));

  useEffect(() => {
    if (!pendingImageFile) {
      setPendingImagePreview(null);
      return;
    }
    const objectUrl = URL.createObjectURL(pendingImageFile);
    setPendingImagePreview(objectUrl);
    return () => URL.revokeObjectURL(objectUrl);
  }, [pendingImageFile]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting || uploadingImage) return;
    setSaveError(null);
    if (!data.name.trim()) {
      setInvalidName(true);
      return;
    }
    let imageUrl = data.imageUrl || "/placeholder.svg";

    setSubmitting(true);
    try {
      if (pendingImageFile) {
        setUploadingImage(true);
        const folder = `projects/${data.slug || slugify(data.name)}`;
        const upload = await adminApi.uploadImage(
          pendingImageFile,
          mode === "edit" ? data.imageUrl : undefined,
          folder,
        );
        imageUrl = upload.data.imageUrl;
      }

      const payload: UpsertProjectRequest = {
        slug: data.slug || slugify(data.name),
        imageUrl,
        gallery: data.gallery.length ? data.gallery : undefined,
        name: data.name,
        client: data.client,
        location: data.location,
        scale: data.scale,
        scope: data.scope,
        status: data.status,
        year: data.year || undefined,
        category: data.category || undefined,
        categoryId: data.categoryId,
        description: data.description || undefined,
        challenges: data.challenges.length ? data.challenges : undefined,
        solutions: data.solutions.length ? data.solutions : undefined,
        highlights: data.highlights.length
          ? data.highlights.filter((item) => item.label.trim() || item.value.trim())
          : undefined,
        content: data.content.length ? data.content : undefined,
      };
      if (mode === "create") {
        await adminApi.createProject(payload);
      } else {
        await adminApi.updateProject(data.id, payload);
      }
      toast({
        title: mode === "create" ? t("form.created") : t("form.updated"),
        description: data.name,
      });
      saved();
    } catch (error) {
      setSaveError(getUiError(error, t, t("common.error")));
    } finally {
      setUploadingImage(false);
      setSubmitting(false);
    }
  };

  if (mode === "edit" && loading)
    return (
      <RouteFormDialog title={t("proj.editTitle")} onClose={close}>
        <PageLoading />
      </RouteFormDialog>
    );
  if (mode === "edit" && error)
    return (
      <RouteFormDialog title={t("proj.editTitle")} onClose={close}>
        <PageError message={error} onRetry={refetch} />
      </RouteFormDialog>
    );

  return (
    <RouteFormDialog
      title={mode === "create" ? t("proj.addTitle") : t("proj.editTitle")}
      subtitle={mode === "edit" && data.slug}
      onClose={close}
    >
      <form onSubmit={handleSubmit} className="min-w-0 space-y-4 [overflow-wrap:anywhere]">
        <div className="grid min-w-0 grid-cols-1 items-start gap-4 lg:grid-cols-3 [&>div]:min-w-0">
          <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card lg:col-span-2">
            {/* ── Thông tin cơ bản ── */}
            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">{t("form.basicInfo")}</h2>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <Field
                  htmlFor="project-name"
                  label={t("proj.field.name") + " *"}
                  className="md:col-span-2"
                >
                  <FieldControl>
                    <input
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      id="project-name"
                      aria-invalid={invalidName || undefined}
                      aria-describedby={invalidName ? "project-name-error" : undefined}
                      value={data.name}
                      onChange={(e) => {
                        setInvalidName(false);
                        update("name", e.target.value);
                      }}
                      placeholder={t("proj.placeholder.name")}
                      required
                    />
                  </FieldControl>
                  <AdminFieldError
                    id="project-name-error"
                    message={invalidName ? t("form.required") : null}
                  />
                </Field>
                <Field label={t("proj.field.client")}>
                  <FieldControl>
                    <input
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.client}
                      onChange={(e) => update("client", e.target.value)}
                      placeholder={t("proj.placeholder.client")}
                    />
                  </FieldControl>
                </Field>
                <Field label={t("proj.field.location")}>
                  <FieldControl>
                    <input
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.location}
                      onChange={(e) => update("location", e.target.value)}
                      placeholder={t("proj.placeholder.location")}
                    />
                  </FieldControl>
                </Field>
                <Field label={t("proj.scale")}>
                  <FieldControl>
                    <input
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.scale}
                      onChange={(e) => update("scale", e.target.value)}
                      placeholder="15,000 m²"
                    />
                  </FieldControl>
                </Field>
                <Field label={t("proj.field.year")}>
                  <FieldControl>
                    <input
                      type="number"
                      min="1990"
                      max="2100"
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.year ?? ""}
                      onChange={(e) => update("year", e.target.value)}
                      placeholder={todayIsoDate().slice(0, 4)}
                    />
                  </FieldControl>
                </Field>
                <Field label={t("proj.field.category")}>
                  <FieldControl>
                    <select
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.categoryId != null ? String(data.categoryId) : ""}
                      onChange={(e) => {
                        const v = e.target.value;
                        const found = categoryOptions.find((opt) => String(opt.id) === v);
                        setData((d) => ({
                          ...d,
                          categoryId: found?.id ?? null,
                          category: found?.name ?? "",
                        }));
                      }}
                    >
                      <option value="">{t("a11yUi.chooseCategory")}</option>
                      {categoryOptions.map((opt) => (
                        <option key={opt.id} value={opt.id}>
                          {opt.label}
                        </option>
                      ))}
                    </select>
                  </FieldControl>
                </Field>
                <Field label={t("proj.field.status")}>
                  <FieldControl>
                    <select
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.status}
                      onChange={(e) => update("status", e.target.value)}
                    >
                      <option value="ongoing">{t("proj.ongoing")}</option>
                      <option value="completed">{t("proj.completed")}</option>
                    </select>
                  </FieldControl>
                </Field>
                <Field label={t("proj.field.scope")} className="md:col-span-2">
                  <FieldControl>
                    <input
                      className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
                      value={data.scope}
                      onChange={(e) => update("scope", e.target.value)}
                      placeholder={t("proj.placeholder.scope")}
                    />
                  </FieldControl>
                </Field>
              </div>
            </div>

            {/* ── Mô tả ── */}
            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">{t("form.content")}</h2>
              <Field label={t("proj.field.description")}>
                <FieldControl>
                  <textarea
                    className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50 min-h-24"
                    value={data.description ?? ""}
                    onChange={(e) => update("description", e.target.value)}
                    placeholder={t("proj.placeholder.description")}
                  />
                </FieldControl>
              </Field>
              {/* Not a Field: it would give every block's input the same id. */}
              <div role="group" aria-labelledby={contentTitleId} className="mt-4 space-y-1.5">
                <h3 id={contentTitleId} className="text-xs font-medium">
                  {t("adminNews.field.content")}
                </h3>
                <ContentBlockEditor
                  value={data.content}
                  onChange={(items) => update("content", items)}
                  folder={`projects/${data.slug || slugify(data.name)}`}
                />
              </div>
            </div>

            {/* ── Thách thức & Giải pháp ── */}
            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">
                {t("proj.field.challenges")} & {t("proj.field.solutions")}
              </h2>
              <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
                <ListEditor
                  label={t("proj.field.challenges")}
                  items={data.challenges}
                  onChange={(items) => update("challenges", items)}
                  placeholder={t("proj.placeholder.challenge")}
                />
                <ListEditor
                  label={t("proj.field.solutions")}
                  items={data.solutions}
                  onChange={(items) => update("solutions", items)}
                  placeholder={t("proj.placeholder.solution")}
                />
              </div>
            </div>

            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">
                {t("projDetail.highlights")}
              </h2>
              <HighlightsEditor
                items={data.highlights}
                onChange={(items) => update("highlights", items)}
              />
            </div>
          </div>

          {/* ── Sidebar ── */}
          <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">{t("form.media")}</h2>
              <Field label={t("proj.field.image") + " *"}>
                <FeaturedImageUploader
                  imageUrl={data.imageUrl}
                  pendingPreview={pendingImagePreview}
                  pendingFileName={pendingImageFile?.name}
                  onUrlChange={(url) => update("imageUrl", url)}
                  onFileSelected={(file) => {
                    setPendingImageFile(file);
                    toast({ title: t("form.updated"), description: file.name });
                  }}
                  onClearPending={() => setPendingImageFile(null)}
                  disabled={uploadingImage}
                />
              </Field>
            </div>

            <div className="p-5">
              <h2 className="mb-3 flex flex-wrap items-center gap-2 text-sm font-semibold text-foreground">
                {t("media.gallery.title")}
                <InfoTip>{t("media.gallery.descProject")}</InfoTip>
              </h2>
              <GalleryEditor
                items={data.gallery}
                onChange={(items) => update("gallery", items)}
                folder={`projects/${data.slug || slugify(data.name)}`}
              />
            </div>
          </div>
        </div>
        <AdminFormFooter sticky>
          <AdminFieldError message={saveError} />
          <Button type="submit" disabled={submitting || uploadingImage}>
            <Save className="mr-1.5 h-4 w-4" />
            {mode === "create" ? t("form.create") : t("form.update")}
          </Button>
        </AdminFormFooter>
      </form>
    </RouteFormDialog>
  );
};

const Field = ({
  label,
  htmlFor,
  children,
  className,
}: {
  label: string;
  htmlFor?: string;
  children: React.ReactNode;
  className?: string;
}) => (
  <FieldScope className={["space-y-1.5", className].filter(Boolean).join(" ")}>
    <Label htmlFor={htmlFor} className="text-xs">
      {label}
    </Label>
    {children}
  </FieldScope>
);

const ListEditor = ({
  label,
  items,
  onChange,
  placeholder,
}: {
  label: string;
  items: string[];
  onChange: (items: string[]) => void;
  placeholder?: string;
}) => {
  const { t } = useI18n();
  const addItem = () => onChange([...items, ""]);
  const updateItem = (i: number, val: string) => {
    const next = [...items];
    next[i] = val;
    onChange(next);
  };
  const removeItem = (i: number) => onChange(items.filter((_, idx) => idx !== i));

  return (
    <div>
      <span className="mb-2 block text-xs font-medium text-muted-foreground">{label}</span>
      <div className="space-y-2">
        {items.map((item, i) => (
          <div key={i} className="flex gap-2">
            <input
              className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50 flex-1"
              aria-label={`${label} ${i + 1}`}
              value={item}
              onChange={(e) => updateItem(i, e.target.value)}
              placeholder={placeholder}
            />
            <Button
              aria-label={t("common.delete")}
              type="button"
              onClick={() => removeItem(i)}
              variant="outline"
              size="icon"
              className="text-destructive hover:bg-destructive/10 hover:text-destructive"
            >
              <Trash2 className="h-3.5 w-3.5" />
            </Button>
          </div>
        ))}
        <Button
          type="button"
          onClick={addItem}
          variant="outline"
          className="w-full border-dashed text-muted-foreground"
        >
          <Plus className="h-3.5 w-3.5" />
          {placeholder ? `+ ${placeholder}` : t("a11yUi.addItem")}
        </Button>
      </div>
    </div>
  );
};

const HighlightsEditor = ({
  items,
  onChange,
}: {
  items: { label: string; value: string }[];
  onChange: (items: { label: string; value: string }[]) => void;
}) => {
  const { t } = useI18n();
  const addItem = () => onChange([...items, { label: "", value: "" }]);
  const updateItem = (index: number, key: "label" | "value", value: string) => {
    const next = [...items];
    next[index] = { ...next[index], [key]: value };
    onChange(next);
  };
  const removeItem = (index: number) => onChange(items.filter((_, idx) => idx !== index));

  return (
    <div className="space-y-2">
      {items.map((item, index) => (
        <div
          key={index}
          className="grid grid-cols-1 md:grid-cols-[1fr_1fr_auto] gap-2 items-center"
        >
          <input
            className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
            aria-label={`${t("a11yUi.highlightLabel")} ${index + 1}`}
            value={item.label}
            onChange={(e) => updateItem(index, "label", e.target.value)}
            placeholder={t("a11yUi.highlightLabelHint")}
          />
          <input
            className="flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm ring-offset-background placeholder:text-muted-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-50"
            aria-label={`${t("a11yUi.highlightValue")} ${index + 1}`}
            value={item.value}
            onChange={(e) => updateItem(index, "value", e.target.value)}
            placeholder={t("a11yUi.highlightValueHint")}
          />
          <Button
            aria-label={t("common.delete")}
            type="button"
            onClick={() => removeItem(index)}
            variant="outline"
            size="icon"
            className="text-destructive hover:bg-destructive/10 hover:text-destructive"
          >
            <Trash2 className="h-3.5 w-3.5" />
          </Button>
        </div>
      ))}
      <Button
        type="button"
        onClick={addItem}
        variant="outline"
        className="w-full border-dashed text-muted-foreground"
      >
        <Plus className="h-3.5 w-3.5" />
        {t("a11yUi.addHighlight")}
      </Button>
    </div>
  );
};

export default ProjectForm;
