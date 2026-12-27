import { getUiError } from "@/lib/apiError";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useMemo, useState } from "react";
import { useParams } from "react-router-dom";
import { Save } from "lucide-react";
import { RouteFormDialog } from "@/components/admin/RouteFormDialog";
import { useFormDialog } from "@/hooks/useFormDialog";
import { useI18n } from "@/lib/i18n";
import { todayIsoDate } from "@/lib/displaySettings";
import { useToast } from "@/hooks/use-toast";
import { adminApi, slugify } from "@/services/adminApi";
import type { UpsertActivityRequest } from "@/services/adminApi";
import { useActivity, useActivityCategories } from "@/hooks/useContentApi";
import { localizedName } from "@/lib/category";
import { PageLoading, PageError } from "@/components/PageState";
import GalleryEditor from "@/components/admin/GalleryEditor";
import FeaturedImageUploader from "@/components/admin/FeaturedImageUploader";
import ContentBlockEditor from "@/components/admin/ContentBlockEditor";
import type { ContentItem } from "@/services/contentApi";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { InfoTip } from "@/components/ui/info-tip";

interface FormData {
  id: number;
  slug: string;
  date: string;
  imageUrl: string;
  gallery: string[];
  category: string;
  categoryId: number | null;
  title: string;
  excerpt: string;
  content: ContentItem[];
  author: string;
}

const toInputDate = (value: string) => {
  if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return value;

  const match = value.match(/^(\d{1,2})\.(\d{1,2})\.(\d{4})$/);
  if (!match) return todayIsoDate();

  const day = match[1].padStart(2, "0");
  const month = match[2].padStart(2, "0");
  const year = match[3];
  return `${year}-${month}-${day}`;
};

const toApiDate = (value: string) => {
  const parts = value.split("-");
  if (parts.length !== 3) return value;
  const [year, month, day] = parts;
  return `${day}.${month}.${year}`;
};

const empty: Omit<FormData, "date"> = {
  id: 0,
  slug: "",
  imageUrl: "",
  gallery: [],
  category: "",
  categoryId: null,
  title: "",
  excerpt: "",
  content: [],
  author: "",
};

const ActivityForm = ({ mode }: { mode: "create" | "edit" }) => {
  const { slug } = useParams();
  const { close, saved } = useFormDialog("/admin/activities");
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const {
    data: existing,
    loading,
    error,
    refetch,
  } = useActivity(mode === "edit" ? (slug ?? "") : "");
  const { data: categories } = useActivityCategories(true);
  const [data, setData] = useState<FormData>(() => ({ ...empty, date: todayIsoDate() }));
  const [initialized, setInitialized] = useState(false);
  const [invalidName, setInvalidName] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [uploadingImage, setUploadingImage] = useState(false);
  const [pendingImageFile, setPendingImageFile] = useState<File | null>(null);
  const [pendingImagePreview, setPendingImagePreview] = useState<string | null>(null);

  // Sync fetched data into form state once
  if (mode === "edit" && existing && !initialized) {
    setData({
      id: existing.id,
      slug: existing.slug,
      date: toInputDate(existing.date),
      imageUrl: existing.imageUrl,
      gallery: existing.gallery ?? [],
      category: existing.category,
      categoryId: existing.categoryId ?? null,
      title: existing.title,
      excerpt: existing.excerpt,
      content: existing.content ?? [],
      author: existing.author ?? "",
    });
    setInitialized(true);
  }

  const update = <K extends keyof FormData>(key: K, value: FormData[K]) =>
    setData((d) => ({ ...d, [key]: value }));

  const categoryOptions = useMemo(() => {
    return (categories ?? [])
      .map((item) => ({ id: item.id, name: item.name, label: localizedName(item, lang) }))
      .sort((a, b) => a.label.localeCompare(b.label, lang));
  }, [categories, lang]);
  useEffect(() => {
    if (!pendingImageFile) {
      setPendingImagePreview(null);
      return;
    }

    const objectUrl = URL.createObjectURL(pendingImageFile);
    setPendingImagePreview(objectUrl);

    return () => {
      URL.revokeObjectURL(objectUrl);
    };
  }, [pendingImageFile]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting || uploadingImage) return;
    setSaveError(null);
    if (!data.title.trim()) {
      setInvalidName(true);
      return;
    }
    let imageUrl = data.imageUrl || "/placeholder.svg";

    setSubmitting(true);
    try {
      if (pendingImageFile) {
        setUploadingImage(true);
        const folder = `activities/${data.slug || slugify(data.title)}`;
        const upload = await adminApi.uploadImage(
          pendingImageFile,
          mode === "edit" ? data.imageUrl : undefined,
          folder,
        );
        imageUrl = upload.data.imageUrl;
      }

      const payload: UpsertActivityRequest = {
        slug: data.slug || slugify(data.title),
        date: toApiDate(data.date),
        imageUrl,
        gallery: data.gallery.length ? data.gallery : undefined,
        category: data.category,
        categoryId: data.categoryId,
        author: data.author || undefined,
        title: data.title,
        excerpt: data.excerpt,
        content: data.content,
      };

      if (mode === "create") {
        await adminApi.createActivity(payload);
      } else {
        await adminApi.updateActivity(data.id, payload);
      }
      toast({
        title: mode === "create" ? t("form.created") : t("form.updated"),
        description: data.title,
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
      <RouteFormDialog title={t("activities.editTitle")} onClose={close}>
        <PageLoading />
      </RouteFormDialog>
    );
  if (mode === "edit" && error)
    return (
      <RouteFormDialog title={t("activities.editTitle")} onClose={close}>
        <PageError message={error} onRetry={refetch} />
      </RouteFormDialog>
    );

  return (
    <RouteFormDialog
      title={mode === "create" ? t("activities.addTitle") : t("activities.editTitle")}
      subtitle={mode === "edit" && data.slug}
      onClose={close}
    >
      <form onSubmit={handleSubmit} className="min-w-0 space-y-4 [overflow-wrap:anywhere]">
        <div className="grid min-w-0 grid-cols-1 items-start gap-4 lg:grid-cols-3 [&>div]:min-w-0">
          <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card lg:col-span-2">
            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">{t("form.basicInfo")}</h2>
              <div className="space-y-4">
                <Field htmlFor="activity-name" label={t("activities.field.title") + " *"}>
                  <Input
                    id="activity-name"
                    aria-invalid={invalidName || undefined}
                    aria-describedby={invalidName ? "activity-name-error" : undefined}
                    value={data.title}
                    onChange={(e) => {
                      setInvalidName(false);
                      update("title", e.target.value);
                    }}
                    required
                  />
                  <AdminFieldError
                    id="activity-name-error"
                    message={invalidName ? t("form.required") : null}
                  />
                </Field>
                <Field label={t("activities.field.excerpt")}>
                  <Textarea
                    className="min-h-20"
                    value={data.excerpt}
                    onChange={(e) => update("excerpt", e.target.value)}
                  />
                </Field>
                <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                  <Field label={t("activities.field.category")}>
                    <Select
                      value={data.categoryId != null ? String(data.categoryId) : undefined}
                      onValueChange={(v) => {
                        const found = categoryOptions.find((opt) => String(opt.id) === v);
                        setData((d) => ({
                          ...d,
                          categoryId: found?.id ?? null,
                          category: found?.name ?? "",
                        }));
                      }}
                    >
                      <SelectTrigger>
                        <SelectValue placeholder={t("form.selectCategory")} />
                      </SelectTrigger>
                      <SelectContent>
                        {categoryOptions.map((opt) => (
                          <SelectItem key={opt.id} value={String(opt.id)}>
                            {opt.label}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </Field>
                  <Field label={t("activities.field.author")}>
                    <Input
                      value={data.author ?? ""}
                      onChange={(e) => update("author", e.target.value)}
                    />
                  </Field>
                  <Field label={t("activities.field.date")}>
                    <Input
                      type="date"
                      value={data.date}
                      onChange={(e) => update("date", e.target.value)}
                    />
                  </Field>
                </div>
              </div>
            </div>

            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">{t("form.content")}</h2>
              <Field label={t("activities.field.content")}>
                <ContentBlockEditor
                  value={data.content}
                  onChange={(items) => update("content", items)}
                  folder={`activities/${data.slug || slugify(data.title)}`}
                />
              </Field>
            </div>
          </div>

          <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
            <div className="p-5">
              <h2 className="mb-3 text-sm font-semibold text-foreground">{t("form.media")}</h2>
              <Field label={t("activities.field.image") + " *"}>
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
                <InfoTip>{t("media.gallery.descPost")}</InfoTip>
              </h2>
              <GalleryEditor
                items={data.gallery}
                onChange={(items) => update("gallery", items)}
                folder={`activities/${data.slug || slugify(data.title)}`}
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
  children,
  htmlFor,
}: {
  label: string;
  children: React.ReactNode;
  htmlFor?: string;
}) => (
  <FieldScope className="space-y-1.5">
    <Label htmlFor={htmlFor} className="text-xs">
      {label}
    </Label>
    {children}
  </FieldScope>
);

export default ActivityForm;
