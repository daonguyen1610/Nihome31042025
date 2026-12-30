import { useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useUiError } from "@/hooks/useUiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { compressJpeg } from "@/lib/compressJpeg";
import { photoResumeKey } from "@/lib/chunkedUpload";
import { formatDateTime, getDisplaySettings } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { isPhoto, targetOf, type Photo, type Target } from "@/lib/offline/queue";
import { currentOwner, readFile, replace, save } from "@/lib/offline/store";
import { checkProject, permitted, sync } from "@/lib/offline/sync";
import { usePhotos } from "@/lib/offline/usePhotos";
import { randomId } from "@/lib/randomId";
import { forgetStagedUploads } from "@/lib/uploadStaging";
import { constructionApi } from "@/services/admin/constructionApi";

const evidenceLimit = 100 * 1024 * 1024;

function ItemLabel({ item }: { item: Target }) {
  const { t } = useI18n();
  const cycle = item.reopenCount;
  return (
    <>
      {item.punchCode} · {item.title} ·{" "}
      {cycle ? t("punch.evidence.reopenCycle", { cycle }) : t("punch.evidence.firstCycle")}
    </>
  );
}

export function PhotoInput({
  projectId,
  target: fixed,
  items,
  timeZone = getDisplaySettings().timeZoneId,
  onVideo,
}: {
  projectId: number;
  target?: Target;
  items?: Target[];
  timeZone?: string;
  onVideo?: () => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { userId } = usePhotos();
  const camera = useRef<HTMLInputElement>(null);
  const picker = useRef<HTMLInputElement>(null);
  const [chosen, setChosen] = useState<{ file: File; photo: Photo; video: boolean }>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [saved, setSaved] = useState("");
  const [selected, setSelected] = useState<Target>();
  const target =
    fixed ??
    items?.find((item) => item.id === selected?.id && item.reopenCount === selected.reopenCount);

  async function choose(input: HTMLInputElement) {
    const original = input.files?.[0];
    input.value = "";
    if (!original || !userId) return;
    setSaved("");
    setChosen(undefined);
    const video = Boolean(onVideo && /\.(mp4|mov)$/i.test(original.name));
    setBusy(true);
    const valid = original.size > 0 && original.size <= evidenceLimit;
    if (!valid || (!video && !(await isPhoto(original).catch(() => false)))) {
      setError(t(onVideo ? "punch.evidence.fileInvalid" : "offline.photosOnly"));
      setBusy(false);
      return;
    }
    setError("");
    const created = Date.now();
    const file = video ? original : await compressJpeg(original);
    setChosen({
      file,
      video,
      photo: {
        userId,
        projectId,
        target: target ? targetOf(target) : null,
        operationId: randomId(),
        created,
        timeZone,
        name: file.name,
        type: file.type,
        modified: file.lastModified,
        attempts: 0,
        retryAt: 0,
      },
    });
    setBusy(false);
  }

  async function submit() {
    if (!chosen || busy || chosen.photo.userId !== currentOwner()) return;
    const { file, video, photo } = chosen;
    setBusy(true);
    setError("");
    try {
      if (video) {
        if (!navigator.onLine) return setError(t("offline.photosOnly"));
        await constructionApi.addPunchEvidence(photo.target.id, file, photo.target.reopenCount);
        setSaved("punch.evidence.uploadSaved");
        onVideo();
      } else {
        await save(photo, file);
        if (!photo.target) setSaved("offline.unassigned");
        void sync(userId);
      }
      setChosen(undefined);
    } catch (cause) {
      setError(video ? uiError(cause) : t("offline.storageFull"));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-2 text-sm" aria-busy={busy}>
      {items && !chosen && (
        <PunchChoice id="capture-punch" items={items} value={target} onChange={setSelected} />
      )}
      <p className="text-muted-foreground">
        {t(onVideo ? "punch.evidence.fileHelp" : "offline.photosOnly")}
      </p>
      <input
        hidden
        ref={camera}
        type="file"
        accept="image/*"
        capture="environment"
        aria-label={t("punch.evidence.takePhoto")}
        onChange={(event) => void choose(event.target)}
      />
      <input
        hidden
        ref={picker}
        type="file"
        accept={onVideo ? ".jpg,.jpeg,.png,.mp4,.mov" : ".jpg,.jpeg,.png"}
        aria-label={t(onVideo ? "punch.evidence.addFile" : "offline.choose")}
        onChange={(event) => void choose(event.target)}
      />
      <div className="flex flex-wrap gap-2">
        <Button
          type="button"
          variant="outline"
          disabled={busy}
          onClick={() => camera.current?.click()}
        >
          {t("punch.evidence.takePhoto")}
        </Button>
        <Button
          type="button"
          variant="outline"
          disabled={busy}
          onClick={() => picker.current?.click()}
        >
          {t(onVideo ? "punch.evidence.addFile" : "offline.choose")}
        </Button>
      </div>
      {chosen && (
        <div className="flex flex-wrap items-center gap-2">
          <span className="break-all">{chosen.file.name}</span>
          {chosen.photo.target ? <ItemLabel item={chosen.photo.target} /> : t("offline.unassigned")}
          <Button
            type="button"
            variant="outline"
            data-testid="save-photo"
            disabled={busy}
            onClick={() => void submit()}
          >
            {t(chosen.video ? "punch.evidence.upload" : "offline.save")}
          </Button>
          <Button
            type="button"
            variant="ghost"
            disabled={busy}
            onClick={() => setChosen(undefined)}
          >
            {t("common.cancel")}
          </Button>
        </div>
      )}
      {error && (
        <p role="alert" className="text-destructive">
          {error}
        </p>
      )}
      {saved && <p role="status">{t(saved)}</p>}
    </div>
  );
}

function PunchChoice({
  id,
  items,
  value,
  onChange,
}: {
  id: string;
  items: Target[];
  value?: Target;
  onChange: (item?: Target) => void;
}) {
  const { t } = useI18n();
  return (
    <div className="min-w-0 space-y-2">
      <Label htmlFor={id}>{t("offline.target")}</Label>
      <Select
        value={String(value?.id ?? "")}
        onValueChange={(next) => onChange(items.find((item) => String(item.id) === next))}
      >
        <SelectTrigger id={id} className="h-auto min-h-11 text-left [&>span]:line-clamp-none">
          <SelectValue placeholder={t("offline.unassigned")} />
        </SelectTrigger>
        <SelectContent className="max-w-[calc(100vw-2rem)]">
          <SelectItem value="none">{t("offline.unassigned")}</SelectItem>
          {items.map((item) => (
            <SelectItem key={item.id} value={String(item.id)} className="min-h-11">
              <ItemLabel item={item} />
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </div>
  );
}

function PendingPhoto({ photo, items }: { photo: Photo; items?: Target[] }) {
  const { t, lang } = useI18n();
  const confirm = useConfirm();
  const [selected, setSelected] = useState<Target>();
  const [error, setError] = useState("");
  const uiError = useUiError();
  const [busy, setBusy] = useState(false);
  const target = items?.find(
    (item) => item.id === selected?.id && item.reopenCount === selected.reopenCount,
  );

  async function act(action: "attach" | "discard" | "export" | "retry" | "withdraw") {
    if (busy || photo.userId !== currentOwner()) return;
    setBusy(true);
    setError("");
    try {
      if (action === "export") return saveBlob(await readFile(photo), photo.name);
      if (action === "discard") {
        const discard = await confirm(t("offline.confirmDiscard"), {
          confirmLabel: t("offline.discard"),
        });
        if (!discard) return;
        await replace(photo);
      } else if (action === "retry") {
        if (blocked) {
          if (!(await permitted(photo.userId))) return;
          if (!(await checkProject(photo.userId, photo.projectId))) return;
        }
        await replace(photo, { ...photo, retryAt: photo.notBefore ?? 0, issue: undefined });
      } else {
        await replace(photo, {
          ...photo,
          target: action === "attach" ? target : null,
          operationId: randomId(),
          issue: undefined,
          attempts: 0,
          retryAt: 0,
        });
      }
      if (action !== "retry") forgetStagedUploads([photoResumeKey(photo)]);
      if (action === "retry" || action === "attach") void sync(photo.userId);
    } catch (cause) {
      setError(uiError(cause, t("offline.storageFull")));
    } finally {
      setBusy(false);
    }
  }

  const blocked = photo.issue === "offline.accessLost" || photo.issue === "offline.signIn";
  const state = photo.claim ? "offline.sending" : (photo.issue ?? "offline.pending");
  return (
    <li className="min-w-0 space-y-2 py-3 text-sm" data-testid="pending-photo">
      <p role="status" className="font-medium">
        {t(state)}
      </p>
      {!blocked && (
        <p className="break-words">
          {photo.target ? <ItemLabel item={photo.target} /> : t("offline.unassigned")} ·{" "}
          {photo.name} · {formatDateTime(photo.created, lang, { timeZone: photo.timeZone })}
        </p>
      )}
      {!photo.claim && (
        <>
          {items && (!photo.target || photo.issue) && !blocked && (
            <PunchChoice
              id={photo.operationId}
              items={items}
              value={target}
              onChange={setSelected}
            />
          )}
          <div className="flex flex-wrap gap-2">
            {target && !blocked && (
              <Button variant="outline" disabled={busy} onClick={() => void act("attach")}>
                {t("offline.attach")}
              </Button>
            )}
            {photo.target && !photo.issue && (
              <Button variant="outline" disabled={busy} onClick={() => void act("withdraw")}>
                {t("offline.withdraw")}
              </Button>
            )}
            {(blocked || (photo.target && !photo.issue)) && (
              <Button variant="outline" disabled={busy} onClick={() => void act("retry")}>
                {t("offline.retry")}
              </Button>
            )}
            {!blocked && (
              <Button variant="outline" disabled={busy} onClick={() => void act("export")}>
                {t("offline.export")}
              </Button>
            )}
            <Button
              variant="ghost"
              className="text-destructive"
              disabled={busy}
              onClick={() => void act("discard")}
            >
              {t("offline.discard")}
            </Button>
          </div>
        </>
      )}
      {error && <p role="alert">{error}</p>}
    </li>
  );
}

export function PhotoQueue({
  projectId,
  itemId,
  items,
}: {
  projectId: number;
  itemId?: number;
  items?: Target[];
}) {
  const { t } = useI18n();
  const { rows, received } = usePhotos();
  const matches = (photo: Photo) =>
    photo.projectId === projectId && (!itemId || photo.target?.id === itemId);
  const photos = rows.filter(matches);
  return (
    <>
      {photos.length > 0 && (
        <ul className="divide-y">
          {photos.map((photo) => (
            <PendingPhoto key={photo.operationId} photo={photo} items={items} />
          ))}
        </ul>
      )}
      {received && matches(received) && (
        <p className="text-sm" role="status">
          {t("offline.received", { name: received.name })}
        </p>
      )}
    </>
  );
}
