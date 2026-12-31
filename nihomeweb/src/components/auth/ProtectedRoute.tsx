import { useEffect, useRef, type ReactNode, useState } from "react";
import { Navigate, Outlet, useLocation } from "react-router-dom";
import { PageError, PageLoading } from "@/components/PageState";
import { isAdminRole } from "@/lib/auth";
import { authApi } from "@/services/authApi";
import { canRestoreSession, loadTokens, restoreSession } from "@/lib/session";
import { refreshThunk, tokensUpdated } from "@/store/authSlice";
import { useAppDispatch, useAppSelector } from "@/store";
import { translateError, useI18n } from "@/lib/i18n";
import { useDisplaySettingsLoading } from "@/lib/displaySettings";
import { OfflinePunch } from "@/pages/admin/construction/OfflinePunch";

// Restoring the session is retried this many times before an error is shown.
const MAX_SESSION_CHECKS = 3;

type ProtectedRouteProps = {
  roles?: string[];
};

const normalizeRole = (role: string) => role.toUpperCase();

export function SessionRestore({ children }: { children: ReactNode }) {
  const dispatch = useAppDispatch();
  const { user, accessToken, error, loading } = useAppSelector((state) => state.auth);
  const { t } = useI18n();
  const sessionChecks = useRef(0);

  // A check is skipped while another auth request is in flight, so try again
  // once it settles instead of waiting forever on a check that never ran.
  useEffect(() => {
    if (user || !accessToken || loading || error) return;
    if (sessionChecks.current >= MAX_SESSION_CHECKS) return;
    sessionChecks.current += 1;
    void dispatch(refreshThunk());
  }, [accessToken, dispatch, error, loading, user]);

  // Safari may drop the access cookie while the server cookie still holds: try that once.
  const [restoring, setRestoring] = useState(canRestoreSession);
  useEffect(() => {
    if (!restoring) return;
    void restoreSession(authApi.refresh).then(() => {
      const tokens = loadTokens();
      if (tokens) dispatch(tokensUpdated(tokens));
      setRestoring(false);
    });
  }, [dispatch, restoring]);

  if (restoring) return <PageLoading />;

  if (accessToken && !user) {
    const retry = () => {
      sessionChecks.current = 0;
      void dispatch(refreshThunk());
    };
    if (error && !loading) return <PageError message={translateError(t, error)} onRetry={retry} />;
    if (!loading && sessionChecks.current >= MAX_SESSION_CHECKS)
      return <PageError message={t("auth.err.unexpected")} onRetry={retry} />;
    return <PageLoading />;
  }

  return children;
}

export default function ProtectedRoute({ roles }: ProtectedRouteProps) {
  const location = useLocation();
  const { user, accessToken, error, loading } = useAppSelector((state) => state.auth);
  const allowedRoles = roles?.map(normalizeRole);
  // Forms read the company time zone when they open, so wait for it.
  const loadingSettings = useDisplaySettingsLoading();
  // An unrelated render after reconnect must not close the camera or drop a selection.
  const [offlinePunch, setOfflinePunch] = useState(false);
  const showOffline =
    location.pathname === "/admin/construction/bch/qa-qc" &&
    new URLSearchParams(location.search).get("tab") === "punchlist" &&
    !user &&
    !loading &&
    (!navigator.onLine || (!!accessToken && (offlinePunch || error === "Network Error")));
  if (offlinePunch !== showOffline) setOfflinePunch(showOffline);
  if (showOffline) return <OfflinePunch />;
  if (user && allowedRoles && !allowedRoles.includes(normalizeRole(user.role))) {
    return <Navigate to={isAdminRole(user.role) ? "/admin" : "/profile"} replace />;
  }

  return (
    <SessionRestore>
      {user && accessToken ? (
        loadingSettings ? (
          <PageLoading />
        ) : (
          <Outlet />
        )
      ) : (
        <Navigate to="/login" replace state={{ from: location }} />
      )}
    </SessionRestore>
  );
}
