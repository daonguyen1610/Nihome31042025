import { useEffect, useRef, useState } from "react";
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
import api from "@/lib/api";
import { saveBlob } from "@/lib/boqWorkbook";
import { compressJpeg } from "@/lib/compressJpeg";
import { photoResumeKey } from "@/lib/chunkedUpload";
import { formatDateTime, getDisplaySettings } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  isBlocked,
  isPhoto,
  isSending,
  targetOf,
  type Photo,
  type Target,
} from "@/lib/offline/queue";
import { currentOwner, readFile, replace } from "@/lib/offline/store";
import { checkProject, permitted, saveOrUpload, sync } from "@/lib/offline/sync";
import { usePhotos } from "@/lib/offline/usePhotos";
import { randomId } from "@/lib/randomId";
import { discardStagedUploads } from "@/lib/uploadStaging";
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
  onUploaded,
  onCapturing,
}: {
  projectId: number;
  target?: Target;
  items?: Target[];
  timeZone?: string;
  onUploaded?: () => void;
  onCapturing?: (active: boolean) => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { userId } = usePhotos();
  const camera = useRef<HTMLInputElement>(null);
  const picker = useRef<HTMLInputElement>(null);
  const [chosen, setChosen] = useState<{ file: File; photo: Photo; video: boolean }>();
  const [busy, setBusy] = useState(false);
  const [sending, setSending] = useState(false);
  const [error, setError] = useState("");
  const [saved, setSaved] = useState("");
  const [selected, setSelected] = useState<Target>();
  const target =
    fixed ??
    items?.find((item) => item.id === selected?.id && item.reopenCount === selected.reopenCount);

  useEffect(() => () => onCapturing?.(false), [onCapturing]);

  useEffect(() => {
    if (!onCapturing || chosen) return;
    const inputs = [camera.current, picker.current];
    const cancel = () => onCapturing(false);
    inputs.forEach((input) => input.addEventListener("cancel", cancel));
    return () => inputs.forEach((input) => input.removeEventListener("cancel", cancel));
  }, [chosen, onCapturing]);

  function openPicker(input: HTMLInputElement) {
    onCapturing?.(true);
    input.click();
  }

  async function choose(input: HTMLInputElement) {
    const original = input.files?.[0];
    input.value = "";
    if (chosen || busy) return;
    if (!original || !userId) {
      onCapturing?.(false);
      return;
    }
    setSaved("");
    onCapturing?.(true);
    const video = Boolean(onUploaded && /\.(mp4|mov)$/i.test(original.name));
    setBusy(true);
    const valid = original.size > 0 && original.size <= evidenceLimit;
    if (!valid || (!video && !(await isPhoto(original).catch(() => false)))) {
      setError(t(onUploaded ? "punch.evidence.fileInvalid" : "offline.photosOnly"));
      onCapturing?.(false);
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
      } else {
        const result = await saveOrUpload(photo, file, () => setSending(true));
        if (result === "queued") {
          setChosen(undefined);
          onCapturing?.(false);
          void sync(userId);
          return;
        }
        if (result) return setError(t(result));
      }
      setChosen(undefined);
      onCapturing?.(false);
      setSaved("punch.evidence.uploadSaved");
      onUploaded?.();
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setSending(false);
      setBusy(false);
    }
  }

  return (
    <div className="space-y-2 text-sm" aria-busy={busy}>
      {items && !chosen && (
        <PunchChoice id="capture-punch" items={items} value={target} onChange={setSelected} />
      )}
      <p className="text-muted-foreground">
        {t(onUploaded ? "punch.evidence.fileHelp" : "offline.photosOnly")}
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
        accept={onUploaded ? ".jpg,.jpeg,.png,.mp4,.mov" : ".jpg,.jpeg,.png"}
        aria-label={t(onUploaded ? "punch.evidence.addFile" : "offline.choose")}
        onChange={(event) => void choose(event.target)}
      />
      <div className="flex flex-wrap gap-2">
        <Button
          type="button"
          variant="outline"
          disabled={busy || !!chosen}
          onClick={() => openPicker(camera.current)}
        >
          {t("punch.evidence.takePhoto")}
        </Button>
        <Button
          type="button"
          variant="outline"
          disabled={busy || !!chosen}
          onClick={() => openPicker(picker.current)}
        >
          {t(onUploaded ? "punch.evidence.addFile" : "offline.choose")}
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
            onClick={() => {
              setChosen(undefined);
              onCapturing?.(false);
            }}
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
      {sending && <p role="status">{t("offline.sending")}</p>}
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

export function PendingPhoto({ photo, items }: { photo: Photo; items?: Target[] }) {
  const { t, lang } = useI18n();
  const confirm = useConfirm();
  const [selected, setSelected] = useState<Target>();
  const [error, setError] = useState("");
  const uiError = useUiError();
  const [busy, setBusy] = useState(false);
  const target = items?.find(
    (item) => item.id === selected?.id && item.reopenCount === selected.reopenCount,
  );
  const [sending, setSending] = useState(() => isSending(photo, navigator.onLine, Date.now()));
  useEffect(() => {
    const update = () => setSending(isSending(photo, navigator.onLine, Date.now()));
    update();
    if (!photo.claim) return;
    const timer = window.setTimeout(update, Math.max(0, photo.retryAt - Date.now()));
    window.addEventListener("online", update);
    window.addEventListener("offline", update);
    return () => {
      window.clearTimeout(timer);
      window.removeEventListener("online", update);
      window.removeEventListener("offline", update);
    };
  }, [photo]);

  async function act(action: "attach" | "discard" | "export" | "retry" | "withdraw") {
    if (busy || photo.userId !== currentOwner()) return;
    setBusy(true);
    setError("");
    try {
      if (action === "export") {
        const file = await readFile(photo);
        if (!file) return setError(t("offline.unreadablePhoto"));
        return saveBlob(file, photo.name);
      }
      if (action === "discard") {
        const discard = await confirm(t("offline.confirmDiscard"), {
          confirmLabel: t("offline.discard"),
        });
        if (!discard) return;
        await replace(photo);
      } else if (action === "retry") {
        if (
          blocked &&
          (!(await permitted(photo.userId)) || !(await checkProject(photo.userId, photo.projectId)))
        )
          return setError(t("offline.retryDenied"));
        await replace(photo, {
          ...photo,
          claim: undefined,
          retryAt: photo.notBefore ?? 0,
          issue: undefined,
        });
      } else {
        await replace(photo, {
          ...photo,
          claim: undefined,
          target: action === "attach" ? target : null,
          operationId: randomId(),
          issue: undefined,
          attempts: 0,
          retryAt: 0,
        });
      }
      if (action !== "retry") discardStagedUploads(api, [photoResumeKey(photo)]);
      if (action === "retry" || action === "attach") void sync(photo.userId);
    } catch (cause) {
      setError(
        action === "export" ? t("offline.readFailed") : uiError(cause, t("offline.storageFull")),
      );
    } finally {
      setBusy(false);
    }
  }

  const blocked = isBlocked(photo);
  const canAttach = !blocked && photo.issue !== "offline.unreadablePhoto";
  const state = sending
    ? "offline.sending"
    : (photo.issue ?? (photo.target ? "offline.pending" : "offline.waitingForItem"));
  return (
    <li className="min-w-0 space-y-2 py-3 text-sm" data-testid="pending-photo">
      <p role="status" className="font-medium">
        {t(state)}
      </p>
      <p className="break-words">
        {!blocked && photo.target && (
          <>
            <ItemLabel item={photo.target} /> ·{" "}
          </>
        )}
        {!blocked && <>{photo.name} · </>}
        {formatDateTime(photo.created, lang, { timeZone: photo.timeZone })}
      </p>
      {!sending && (
        <>
          {items && (!photo.target || photo.issue) && canAttach && (
            <PunchChoice
              id={photo.operationId}
              items={items}
              value={target}
              onChange={setSelected}
            />
          )}
          <div className="flex flex-wrap gap-2">
            {target && canAttach && (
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
            <Button variant="outline" disabled={busy} onClick={() => void act("export")}>
              {t("offline.export")}
            </Button>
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
  projectId?: number;
  itemId?: number;
  items?: Target[];
}) {
  const { t } = useI18n();
  const { rows, received, projects } = usePhotos();
  const matches = (photo: Photo) =>
    projectId === undefined
      ? !projects.some((project) => project.projectId === photo.projectId)
      : photo.projectId === projectId && (!itemId || photo.target?.id === itemId);
  const photos = rows.filter((photo) => matches(photo) && !isBlocked(photo));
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
