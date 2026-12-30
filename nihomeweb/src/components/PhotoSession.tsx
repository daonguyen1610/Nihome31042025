import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogTitle } from "@/components/ui/dialog";
import { useI18n } from "@/lib/i18n";
import { changes, currentOwner, pending } from "@/lib/offline/store";
import { reviewAccess, stopSync, sync } from "@/lib/offline/sync";
import { usePhotos } from "@/lib/offline/usePhotos";
import { tokenUserId } from "@/lib/session";
import { store, useAppDispatch, useAppSelector } from "@/store";
import { logoutThunk } from "@/store/authSlice";

export function PhotoSummary() {
  const { t } = useI18n();
  const { rows, other } = usePhotos();
  const [now, setNow] = useState(Date.now);
  const oldest = rows[0]?.created;
  useEffect(() => {
    if (!oldest) return;
    const timer = window.setInterval(() => setNow(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, [oldest]);
  if (!other && !oldest) return null;

  return (
    <div className="mb-4 space-y-1 text-sm" role="status">
      {oldest && (
        <Link
          className="block font-medium underline"
          to={`/admin/construction/bch/qa-qc?tab=punchlist&projectId=${rows[0].projectId}`}
        >
          {t("offline.oldest", {
            count: rows.length,
            minutes: Math.max(0, Math.floor((now - oldest) / 60_000)),
          })}
        </Link>
      )}
      {rows.some((row) => row.issue === "offline.accessLost") && (
        <p className="text-destructive">{t("offline.accessLost")}</p>
      )}
      {other && <p data-testid="other-work">{t("offline.otherAccount")}</p>}
    </div>
  );
}

export function PhotoSession() {
  const { t } = useI18n();
  const navigate = useNavigate();
  const dispatch = useAppDispatch();
  const { user, accessToken } = useAppSelector((state) => state.auth);
  const userId = user?.userId;
  const owner = tokenUserId(accessToken ?? "");
  const [warning, setWarning] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!userId) return;
    const send = () => {
      if (document.hidden || !navigator.onLine) return;
      void reviewAccess(userId).catch(() => undefined);
      void sync(userId);
    };
    send();
    window.addEventListener("online", send);
    document.addEventListener("visibilitychange", send);
    return () => {
      stopSync();
      window.removeEventListener("online", send);
      document.removeEventListener("visibilitychange", send);
    };
  }, [userId]);

  useEffect(() => {
    const check = () => {
      if (tokenUserId(store.getState().auth.accessToken ?? "") !== currentOwner())
        window.location.reload();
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
    navigate(navigator.onLine ? "/login" : "/admin/construction/bch/qa-qc?tab=punchlist", {
      replace: true,
    });
  }

  async function trySending() {
    if (busy) return;
    setBusy(true);
    try {
      if (owner && (await pending(owner)).rows.length) {
        // A stalled network must not trap a shared device in the signed-in account.
        if (userId)
          await Promise.race([sync(userId), new Promise((resolve) => setTimeout(resolve, 2000))]);
        if ((await pending(owner)).rows.length) {
          setWarning(true);
          return;
        }
      }
    } catch {
      if ("indexedDB" in window) {
        setWarning(true);
        return;
      }
    } finally {
      setBusy(false);
    }
    signOut();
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
