import { configureStore } from "@reduxjs/toolkit";
import { useDispatch, useSelector, type TypedUseSelectorHook } from "react-redux";
import authReducer, { endSession, tokensUpdated } from "./authSlice";
import notificationReducer from "./notificationSlice";
import { setSessionHandlers } from "@/lib/api";
import { loadTokens, tokenUserId } from "@/lib/session";
import { authApi } from "@/services/authApi";

export const store = configureStore({
  reducer: {
    auth: authReducer,
    notifications: notificationReducer,
  },
});

function syncSession() {
  const { user, accessToken, refreshToken } = store.getState().auth;
  const tokens = loadTokens();
  if (!tokens) {
    if (accessToken) store.dispatch(endSession());
    return null;
  }
  if (tokens.accessToken !== accessToken || tokens.refreshToken !== refreshToken) {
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
