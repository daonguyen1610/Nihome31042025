import { useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { adminApi } from "@/services/adminApi";
import type { SiteDiaryPhoto, SiteDiaryResponse } from "@/services/admin/types/siteDiaries";
import type { ConstructionTaskResponse } from "@/services/admin/types/constructionTasks";

export function DiaryPhotoImage({ diaryId, photo }: { diaryId: number; photo: SiteDiaryPhoto }) {
  const { t } = useI18n();
  const [url, setUrl] = useState<string>();
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    let objectUrl: string | undefined;
    let cancelled = false;
    void adminApi
      .getSiteDiaryPhoto(diaryId, photo.id)
      .then(({ data }) => {
        if (cancelled) return;
        objectUrl = URL.createObjectURL(data);
        setUrl(objectUrl);
      })
      .catch(() => {
        if (!cancelled) setFailed(true);
      });
    return () => {
      cancelled = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [diaryId, photo.id]);

  return (
    <figure className="space-y-1 break-inside-avoid">
      {url && (
        <a href={url} target="_blank" rel="noopener noreferrer">
          <img
            src={url}
            alt={photo.caption || photo.fileName}
            className="max-h-52 max-w-full rounded-md object-contain"
          />
        </a>
      )}
      {failed && (
        <p role="status" className="text-sm text-destructive">
          {t("siteDiary.photoLoadError")}
        </p>
      )}
      <figcaption className="break-words text-sm">
        {photo.caption || photo.fileName}
        {photo.taskName && <span className="block text-muted-foreground">{photo.taskName}</span>}
      </figcaption>
    </figure>
  );
}

export function SiteDiaryPhotos({
  diary,
  editable,
}: {
  diary: SiteDiaryResponse;
  editable: boolean;
}) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [photos, setPhotos] = useState<SiteDiaryPhoto[]>();
  const [loadKey, setLoadKey] = useState(0);
  const [file, setFile] = useState<File>();
  const [retryKey, setRetryKey] = useState("");
  const [caption, setCaption] = useState("");
  const [taskId, setTaskId] = useState("");
  const [taskSearch, setTaskSearch] = useState("");
  const [tasks, setTasks] = useState<ConstructionTaskResponse[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const canFindTasks = editable && has(ADMIN_PERMS.constructionTasks);

  useEffect(() => {
    let active = true;
    void adminApi
      .getSiteDiary(diary.id)
      .then(({ data }) => {
        if (active) setPhotos(data.photos ?? []);
      })
      .catch(() => {
        if (active) setError("siteDiary.photoLoadError");
      });
    return () => {
      active = false;
    };
  }, [diary.id, loadKey]);

  useEffect(() => {
    if (!canFindTasks) return;
    let active = true;
    const timer = window.setTimeout(() => {
      void adminApi
        .listConstructionTasks({
          operationalProjectId: diary.operationalProjectId,
          search: taskSearch.trim(),
          pageSize: 50,
        })
        .then(({ data }) => {
          if (active) setTasks(data.items);
        })
        .catch(() => {
          if (active) setError("siteDiary.taskLoadError");
        });
    }, 250);
    return () => {
      active = false;
      window.clearTimeout(timer);
    };
  }, [canFindTasks, diary.operationalProjectId, taskSearch]);

  const upload = async () => {
    if (!file) return;
    setBusy(true);
    setError("");
    try {
      const form = new FormData();
      form.append("file", file);
      form.append("retryKey", retryKey);
      if (caption.trim()) form.append("caption", caption.trim());
      if (taskId) form.append("constructionTaskId", taskId);
      const { data } = await adminApi.uploadSiteDiaryPhoto(diary.id, form);
      setPhotos((current) => [...(current ?? []).filter((item) => item.id !== data.id), data]);
      setFile(undefined);
      setCaption("");
      setTaskId("");
    } catch {
      setError("siteDiary.photoUploadError");
    } finally {
      setBusy(false);
    }
  };

  const remove = async (id: number) => {
    setBusy(true);
    setError("");
    try {
      await adminApi.removeSiteDiaryPhoto(diary.id, id);
      setPhotos((current) => current?.filter((item) => item.id !== id));
    } catch {
      setError("siteDiary.photoRemoveError");
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="space-y-3 border-t border-border pt-4">
      <h3 className="text-sm font-semibold">{t("siteDiary.photos")}</h3>
      {photos?.length === 0 && (
        <p className="text-sm text-muted-foreground">{t("siteDiary.noPhotos")}</p>
      )}
      <div className="grid gap-3 sm:grid-cols-2">
        {photos?.map((photo) => (
          <div key={photo.id} className="space-y-2">
            <DiaryPhotoImage diaryId={diary.id} photo={photo} />
            {editable && (
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={() => void remove(photo.id)}
                aria-label={`${t("siteDiary.removePhoto")} ${photo.fileName}`}
              >
                {t("siteDiary.removePhoto")}
              </Button>
            )}
          </div>
        ))}
      </div>
      {editable && photos && (
        <div className="grid gap-2">
          <Input
            aria-label={t("siteDiary.selectPhoto")}
            type="file"
            accept=".jpg,.jpeg,.png"
            disabled={busy}
            onChange={(event) => {
              setFile(event.target.files?.[0]);
              setRetryKey(randomId());
              setError("");
              event.target.value = "";
            }}
          />
          {file && (
            <>
              <p className="break-words text-sm">{file.name}</p>
              <Input
                aria-label={t("siteDiary.caption")}
                placeholder={t("siteDiary.caption")}
                maxLength={500}
                value={caption}
                disabled={busy}
                onChange={(event) => setCaption(event.target.value)}
              />
              {canFindTasks && (
                <>
                  <Input
                    type="search"
                    aria-label={t("siteDiary.taskSearch")}
                    placeholder={t("siteDiary.taskSearch")}
                    disabled={busy}
                    value={taskSearch}
                    onChange={(event) => {
                      setTaskSearch(event.target.value);
                      setTaskId("");
                    }}
                  />
                  <select
                    aria-label={t("siteDiary.relatedTask")}
                    value={taskId}
                    disabled={busy}
                    className="min-h-10 rounded-md border border-input bg-background px-3 text-sm"
                    onChange={(event) => setTaskId(event.target.value)}
                  >
                    <option value="">{t("siteDiary.relatedTask")}</option>
                    {tasks.map((task) => (
                      <option key={task.id} value={task.id}>
                        {task.taskCode} · {task.name}
                      </option>
                    ))}
                  </select>
                </>
              )}
              <Button
                type="button"
                size="sm"
                className="justify-self-start"
                disabled={busy}
                onClick={() => void upload()}
              >
                {t("siteDiary.uploadPhoto")}
              </Button>
            </>
          )}
        </div>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {t(error)}
        </p>
      )}
      {!photos && error === "siteDiary.photoLoadError" && (
        <Button
          type="button"
          size="sm"
          variant="outline"
          onClick={() => {
            setError("");
            setLoadKey((key) => key + 1);
          }}
        >
          {t("common.retry")}
        </Button>
      )}
    </section>
  );
}
