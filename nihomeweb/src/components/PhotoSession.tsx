import { useEffect, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { useI18n } from "@/lib/i18n";
import { isBlocked } from "@/lib/offline/queue";
import { changes, currentOwner, pending } from "@/lib/offline/store";
import { reviewAccess, stopSync, sync } from "@/lib/offline/sync";
import { usePhotos } from "@/lib/offline/usePhotos";
import { queryClient } from "@/lib/queryClient";
import { tokenUserId } from "@/lib/session";
import { PendingPhoto } from "@/pages/admin/construction/PunchPhotos";
import { store, useAppDispatch, useAppSelector } from "@/store";
import { logoutThunk } from "@/store/authSlice";

export function PhotoSummary({ capturing = false }: { capturing?: boolean }) {
  const { t } = useI18n();
  const { rows, other } = usePhotos();
  const [now, setNow] = useState(Date.now);
  const oldest = rows[0]?.created;
  useEffect(() => {
    if (!oldest) return;
    setNow(Date.now());
    const timer = window.setInterval(() => setNow(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, [oldest]);
  if (!other && !oldest) return null;
  const minutes = Math.max(0, Math.floor((now - (oldest ?? now)) / 60_000));
  const hours = Math.floor(minutes / 60);
  const days = Math.floor(hours / 24);
  const ageKey = days ? "offline.oldestDays" : hours ? "offline.oldestHours" : "offline.oldest";
  const summary = t(ageKey, { count: rows.length, minutes, hours, days });
  const blocked = rows.filter(isBlocked);
  const blockedLabel = t("offline.blockedPhotos", { count: blocked.length });
  const first = rows.find((photo) => !isBlocked(photo));

  return (
    <div className="mb-4 flex flex-wrap items-center gap-2 text-sm">
      {first && !capturing ? (
        <Link
          className="block font-medium underline"
          to={`/admin/construction/bch/qa-qc?tab=punchlist&projectId=${first.projectId}`}
        >
          {summary}
        </Link>
      ) : oldest ? (
        <p role="status">{summary}</p>
      ) : null}
      {blocked.length > 0 && (
        <Dialog>
          <DialogTrigger asChild>
            <Button size="sm" variant="outline" data-testid="blocked-photos">
              {blockedLabel}
            </Button>
          </DialogTrigger>
          <DialogContent aria-describedby={undefined}>
            <DialogTitle>{blockedLabel}</DialogTitle>
            <ul className="divide-y">
              {blocked.map((photo) => (
                <PendingPhoto key={photo.operationId} photo={photo} />
              ))}
            </ul>
          </DialogContent>
        </Dialog>
      )}
      {other && (
        <p role="status" data-testid="other-work">
          {t("offline.otherAccount")}
        </p>
      )}
    </div>
  );
}

export function PhotoSession() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const admin = pathname === "/admin" || pathname.startsWith("/admin/");
  const dispatch = useAppDispatch();
  const { user, accessToken } = useAppSelector((state) => state.auth);
  const userId = user?.userId;
  const owner = tokenUserId(accessToken ?? "");
  const [warning, setWarning] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!admin || !userId || !import.meta.env.PROD) return;
    const manifest = document.createElement("link");
    manifest.rel = "manifest";
    manifest.href = "/manifest.webmanifest";
    const theme = document.createElement("meta");
    theme.name = "theme-color";
    theme.content = "#D91E36";
    document.head.append(manifest, theme);
    void navigator.serviceWorker?.register("/sw.js").catch(() => undefined);
    return () => {
      manifest.remove();
      theme.remove();
    };
  }, [admin, userId]);

  useEffect(() => {
    if (!userId) return;
    const send = () => {
      if (document.hidden || !navigator.onLine) return;
      void reviewAccess(userId).catch(() => undefined);
      void sync(userId);
    };
    send();
    window.addEventListener("online", send);
    window.addEventListener("offline", stopSync);
    document.addEventListener("visibilitychange", send);
    return () => {
      stopSync();
      window.removeEventListener("online", send);
      window.removeEventListener("offline", stopSync);
      document.removeEventListener("visibilitychange", send);
    };
  }, [userId]);

  useEffect(() => {
    const check = () => {
      const tabOwner = tokenUserId(store.getState().auth.accessToken ?? "");
      if (tabOwner && tabOwner !== currentOwner()) window.location.reload();
    };
    changes.addEventListener("change", check);
    window.addEventListener("pageshow", check);
    return () => {
      changes.removeEventListener("change", check);
      window.removeEventListener("pageshow", check);
    };
  }, []);

  function signOut() {
    setWarning(false);
    stopSync();
    void dispatch(logoutThunk());
    if (!admin && pathname !== "/forbidden" && pathname !== "/my-profile") return;
    navigate(navigator.onLine ? "/login" : "/admin/construction/bch/qa-qc?tab=punchlist", {
      replace: true,
    });
  }

  async function trySending() {
    if (busy) return;
    setBusy(true);
    // Bound both storage reads as well as sync. Keep a known queue on a failed recheck.
    const timeout = () => new Promise<null>((resolve) => window.setTimeout(resolve, 2000, null));
    const read = () => Promise.race([pending(owner), timeout()]).catch(() => null);
    const cached = queryClient.getQueryData<Awaited<ReturnType<typeof pending>>>([
      "offline-punch",
      owner,
    ]);
    const queue = owner ? ((await read()) ?? cached) : null;
    let remaining = queue ? queue.rows.length > 0 : warning;
    if (remaining && userId && navigator.onLine) {
      await Promise.race([sync(userId), timeout()]).catch(() => undefined);
      const after = await read();
      if (after) remaining = after.rows.length > 0;
    }
    setBusy(false);
    if (remaining) setWarning(true);
    else signOut();
  }

  useEffect(() => {
    const request = () => void trySending();
    window.addEventListener("nicon:logout", request);
    return () => window.removeEventListener("nicon:logout", request);
  });

  return (
    <Dialog open={warning} onOpenChange={busy ? undefined : setWarning}>
      <DialogContent>
        <DialogTitle>{t("offline.logoutWarning")}</DialogTitle>
        <DialogDescription>{t("offline.keepHelp")}</DialogDescription>
        <div className="flex flex-wrap gap-2">
          <Button disabled={busy} onClick={() => void trySending()}>
            {t("offline.retry")}
          </Button>
          <Button variant="outline" disabled={busy} onClick={() => setWarning(false)}>
            {t("offline.stay")}
          </Button>
          <Button variant="outline" data-testid="keep-photos" disabled={busy} onClick={signOut}>
            {t("offline.keep")}
          </Button>
        </div>
      </DialogContent>
    </Dialog>
  );
}
