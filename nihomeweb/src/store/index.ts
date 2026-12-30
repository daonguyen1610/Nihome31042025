import { configureStore } from "@reduxjs/toolkit";
import { useDispatch, useSelector, type TypedUseSelectorHook } from "react-redux";
import authReducer, { endSession, tokensUpdated } from "./authSlice";
import notificationReducer from "./notificationSlice";
import { setSessionHandlers } from "@/lib/api";
import { loadTokens, tokenUserId } from "@/lib/session";
import { authApi } from "@/services/authApi";
import { forgetOtherProjects, forgetProjects, notifyTabs } from "@/lib/offline/store";

export const store = configureStore({
  reducer: {
    auth: authReducer,
    notifications: notificationReducer,
  },
});

// Includes forced sign-out, expired credentials and a different login in this tab.
let previousToken = store.getState().auth.accessToken;
let signedInUser: number | undefined;
store.subscribe(() => {
  const { accessToken: token, user } = store.getState().auth;
  if (signedInUser !== user?.userId) {
    signedInUser = user?.userId;
    if (signedInUser) void forgetOtherProjects(signedInUser).catch(() => undefined);
  }
  if (token === previousToken) return;
  const previous = tokenUserId(previousToken ?? "");
  previousToken = token;
  if (previous === tokenUserId(token ?? "")) return;
  if (previous) void forgetProjects(previous).catch(() => undefined);
  notifyTabs();
});

function syncSession() {
  const { user, accessToken } = store.getState().auth;
  const tokens = loadTokens();
  if (!tokens) {
    if (accessToken) store.dispatch(endSession());
    return null;
  }
  if (tokens.accessToken !== accessToken) {
    const previousUser = user?.userId ?? (accessToken && tokenUserId(accessToken));
    if (previousUser && tokenUserId(tokens.accessToken) !== previousUser) {
      window.location.reload();
      return null;
    }
    store.dispatch(tokensUpdated(tokens));
  }
  return tokens;
}

setSessionHandlers(syncSession, authApi.refresh);
document.addEventListener("visibilitychange", () => {
  if (!document.hidden) syncSession();
});

export type RootState = ReturnType<typeof store.getState>;
export type AppDispatch = typeof store.dispatch;

export const useAppDispatch: () => AppDispatch = useDispatch;
export const useAppSelector: TypedUseSelectorHook<RootState> = useSelector;
