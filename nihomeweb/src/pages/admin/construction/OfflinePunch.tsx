import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { isAxiosError } from "axios";
import { PhotoSummary } from "@/components/PhotoSession";
import { Button } from "@/components/ui/button";
import { useUiError } from "@/hooks/useUiError";
import { logout } from "@/lib/auth";
import { cn } from "@/lib/utils";
import { formatDateTime, getDisplaySettings } from "@/lib/displaySettings";
import { hasOfflineText, useI18n } from "@/lib/i18n";
import { denyAccess, prepare } from "@/lib/offline/store";
import { openItems, permitted } from "@/lib/offline/sync";
import { usePhotos } from "@/lib/offline/usePhotos";
import { meApi } from "@/services/meApi";
import { useAppDispatch } from "@/store";
import { refreshThunk } from "@/store/authSlice";
import { PhotoInput, PhotoQueue } from "./PunchPhotos";

function needsHomeScreen() {
  return (
    (/iPhone|iPod|iPad/.test(navigator.userAgent) ||
      (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1)) &&
    !(navigator as Navigator & { standalone?: boolean }).standalone &&
    !window.matchMedia("(display-mode: standalone)").matches
  );
}

export function ProjectPhotos({
  projectId,
  name,
  offline = false,
  onCapturing,
}: {
  projectId: number;
  name: string;
  offline?: boolean;
  onCapturing?: (active: boolean) => void;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { projects, userId, isError } = usePhotos();
  const project = projects.find((entry) => entry.projectId === projectId);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [active, setActive] = useState(false);
  const textReady = useMemo(
    () => t("offline.ready") !== "offline.ready" && hasOfflineText(lang),
    [lang, t],
  );
  const [update, setUpdate] = useState(false);

  useEffect(() => {
    if (!navigator.serviceWorker) return;
    const ready = async () => {
      const shell = await window.caches?.match("/index.html").catch(() => undefined);
      setActive(Boolean(shell && navigator.serviceWorker.controller));
    };
    navigator.serviceWorker.addEventListener("controllerchange", ready);
    void navigator.serviceWorker.ready.then((registration) => {
      setUpdate(Boolean(registration.waiting));
      void ready();
    });
    return () => navigator.serviceWorker.removeEventListener("controllerchange", ready);
  }, []);

  async function refresh() {
    if (busy || !userId) return;
    setBusy(true);
    setError("");
    try {
      void navigator.storage?.persist?.().catch(() => false);
      if (!(await permitted(userId))) {
        setError(t("offline.accessLost"));
        return;
      }
      const items = await openItems(projectId);
      const timeZone = getDisplaySettings().timeZoneId;
      await prepare({ projectId, userId, name, items, timeZone, refreshed: Date.now() });
    } catch (cause) {
      if (isAxiosError(cause) && [403, 404].includes(cause.response?.status))
        await denyAccess(userId, projectId).catch(() => undefined);
      setError(isAxiosError(cause) ? uiError(cause) : t("offline.storageFull"));
    } finally {
      setBusy(false);
    }
  }

  const install = needsHomeScreen();
  return (
    <section
      // Capture leads on touch devices; with a mouse the Punch list leads.
      className={cn(
        "mb-4 min-w-0 space-y-3 border-b pb-4 text-sm",
        !offline &&
          "[@media(pointer:fine)]:order-last [@media(pointer:fine)]:mb-0 [@media(pointer:fine)]:mt-4 [@media(pointer:fine)]:border-b-0 [@media(pointer:fine)]:border-t [@media(pointer:fine)]:pt-4",
      )}
    >
      {!offline && (
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="font-semibold">{t("offline.photos")}</h2>
          <Button
            variant="outline"
            data-testid="prepare-punch"
            disabled={busy}
            onClick={() => void refresh()}
          >
            {t(busy ? "common.loading" : project ? "offline.refresh" : "offline.prepare")}
          </Button>
        </div>
      )}
      {!offline && !install && !project && <p>{t("offline.install")}</p>}
      {install && <p>{t("offline.iphone")}</p>}
      {update && <p>{t("offline.updateReady")}</p>}
      {project && (
        <>
          <p role="status" data-testid="punch-prepared">
            {active && textReady && !install && !isError && t("offline.ready")}{" "}
            {t("offline.refreshed", {
              name,
              time: formatDateTime(project.refreshed, lang, { timeZone: project.timeZone }),
            })}
          </p>
          {!active && <p>{t("offline.noShell")}</p>}
          {!textReady && <p>{t("offline.storageFull")}</p>}
          <PhotoInput
            projectId={projectId}
            items={project.items}
            timeZone={project.timeZone}
            onCapturing={onCapturing}
          />
        </>
      )}
      {(isError || error) && (
        <p className="text-destructive" role="alert">
          {error || t("offline.storageFull")}
        </p>
      )}
      <PhotoQueue projectId={projectId} items={project?.items} />
    </section>
  );
}

export function OfflinePunch() {
  const { t } = useI18n();
  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  const [capturing, setCapturing] = useState(false);
  const [reconnected, setReconnected] = useState(false);
  const { projects, userId, isPending, isError } = usePhotos();
  const [params, setParams] = useSearchParams();
  const id = Number(params.get("projectId"));
  const project = projects.find((entry) => entry.projectId === id) ?? projects[0];

  useEffect(() => {
    let probing = false;
    let disposed = false;
    const retry = async () => {
      if (probing || document.hidden || !navigator.onLine) return;
      if (!userId) return navigate("/login", { replace: true });
      probing = true;
      try {
        await meApi.getMe();
        if (!disposed) setReconnected(true);
      } catch {
        // Keep the camera available until the server responds.
      } finally {
        probing = false;
      }
    };
    const timer = window.setInterval(retry, 60_000);
    window.addEventListener("online", retry);
    document.addEventListener("visibilitychange", retry);
    return () => {
      disposed = true;
      window.clearInterval(timer);
      window.removeEventListener("online", retry);
      document.removeEventListener("visibilitychange", retry);
    };
  }, [navigate, userId]);

  useEffect(() => {
    if (!reconnected || capturing) return;
    setReconnected(false);
    if (userId && navigator.onLine) void dispatch(refreshThunk());
  }, [capturing, dispatch, reconnected, userId]);

  return (
    <main className="admin-scope construction-touch min-h-screen space-y-4 bg-card p-4 text-sm">
      <h1 className="text-2xl font-semibold">{t("offline.photos")}</h1>
      {userId && <PhotoSummary capturing={capturing} />}
      {userId && project ? (
        <>
          {projects.length > 1 && (
            <div className="flex flex-wrap gap-2">
              {projects.map((entry) => (
                <Button
                  key={entry.projectId}
                  variant="outline"
                  className="h-auto whitespace-normal text-left"
                  aria-pressed={entry === project}
                  disabled={capturing}
                  onClick={() =>
                    setParams({ tab: "punchlist", projectId: String(entry.projectId) })
                  }
                >
                  {entry.name}
                </Button>
              ))}
            </div>
          )}
          <ProjectPhotos
            key={project.projectId}
            projectId={project.projectId}
            name={project.name}
            onCapturing={setCapturing}
            offline
          />
        </>
      ) : (
        <p role="status">
          {t(
            !userId
              ? "offline.signIn"
              : isPending
                ? "common.loading"
                : isError
                  ? "offline.storageFull"
                  : "offline.notPrepared",
          )}
        </p>
      )}
      {userId && <PhotoQueue />}
      <div className="flex flex-wrap gap-2">
        <Button variant="outline" onClick={() => location.reload()}>
          {t("common.retry")}
        </Button>
        {userId && (
          <Button variant="ghost" data-testid="offline-logout" onClick={logout}>
            {t("nav.logout")}
          </Button>
        )}
      </div>
    </main>
  );
}
