import { createSlice, createAsyncThunk, type PayloadAction } from "@reduxjs/toolkit";
import { authApi, type AuthResponse } from "@/services/authApi";
import {
  clearTokens,
  loadTokens,
  persistTokens,
  tokenUserId,
  withSessionLock,
  type Tokens,
} from "@/lib/session";
import { queryClient } from "@/lib/queryClient";
import { isAxiosError } from "axios";
import { meApi } from "@/services/meApi";
import { resetNotifications } from "./notificationSlice";
import type { AppDispatch } from "@/store";

// --- State types ---

export interface AuthUser {
  userId: number;
  phoneNumber: string;
  fullName: string;
  email?: string;
  /** Canonical RBAC role code (system or custom business code). */
  role: string;
  /** RBAC role id. Null only for legacy users not yet backfilled. */
  roleId?: number | null;
  isActive: boolean;
  avatarUrl?: string;
}

interface AuthState {
  user: AuthUser | null;
  accessToken: string | null;
  loading: boolean;
  error: string | null;
  // OTP flow state
  otpRequired: boolean;
  otpEmail: string | null;
  otpPhone: string | null;
  otpFlow: "forgot" | null;
}

// --- Helpers ---

function userFromAuth(r: AuthResponse): AuthUser {
  return {
    userId: r.userId,
    phoneNumber: r.phoneNumber,
    fullName: r.fullName,
    email: r.email,
    role: r.role,
    roleId: r.roleId,
    isActive: r.isActive,
    avatarUrl: r.avatarUrl,
  };
}

function extractError(err: unknown): string {
  if (isAxiosError(err)) {
    const data = err.response?.data;
    if (typeof data === "string") return data;
    if (data?.detail) return data.detail;
    if (data?.message) return data.message;
    if (data?.title) return data.title;
    if (data?.errors) {
      const msgs = Object.values(data.errors).flat();
      return msgs.join(". ");
    }
    return err.message;
  }
  return "An unexpected error occurred";
}

// --- Thunks ---

export const loginThunk =
  ({ identifier, password }: { identifier: string; password: string }) =>
  async (dispatch: AppDispatch) => {
    const { loginStarted, loginChallenged, loginFailed } = authSlice.actions;
    dispatch(loginStarted());
    try {
      const { data } = await authApi.login(identifier, password);
      if ("twoFactor" in data) {
        clearTokens();
        dispatch(loginChallenged());
        return data;
      }
      dispatch(signedIn(data));
    } catch (err) {
      dispatch(loginFailed(extractError(err)));
    }
  };

export const signedIn = (auth: AuthResponse) => (dispatch: AppDispatch) => {
  const { accessToken } = auth;
  persistTokens(auth);
  dispatch(authSlice.actions.sessionEstablished({ user: userFromAuth(auth), accessToken }));
};

export const forgotStartThunk = createAsyncThunk(
  "auth/forgotStart",
  async (identifier: string, { rejectWithValue }) => {
    try {
      const { data } = await authApi.forgotStart(identifier);
      return {
        data,
        accountPhone: data.phone ?? identifier,
        email: data.email as string | undefined,
      };
    } catch (err) {
      return rejectWithValue(extractError(err));
    }
  },
);

export const forgotVerifyOtpThunk = createAsyncThunk(
  "auth/forgotVerifyOtp",
  async (payload: { accountPhone: string; otpCode: string }, { rejectWithValue }) => {
    try {
      const { data } = await authApi.forgotVerifyOtp(payload.accountPhone, payload.otpCode);
      return data;
    } catch (err) {
      return rejectWithValue(extractError(err));
    }
  },
);

export const forgotCompleteThunk = createAsyncThunk(
  "auth/forgotComplete",
  async (
    payload: { identifier: string; newPassword: string; otpCode: string },
    { rejectWithValue },
  ) => {
    try {
      const { data } = await authApi.forgotComplete(
        payload.identifier,
        payload.newPassword,
        payload.otpCode,
      );
      return data;
    } catch (err) {
      return rejectWithValue(extractError(err));
    }
  },
);

export const forgotResetDirectThunk = createAsyncThunk(
  "auth/forgotResetDirect",
  async (payload: { identifier: string; newPassword: string }, { rejectWithValue }) => {
    try {
      const { data } = await authApi.forgotResetDirect(payload.identifier, payload.newPassword);
      return data;
    } catch (err) {
      return rejectWithValue(extractError(err));
    }
  },
);

export const resendForgotOtpThunk = createAsyncThunk(
  "auth/resendForgotOtp",
  async (accountPhone: string, { rejectWithValue }) => {
    try {
      const { data } = await authApi.forgotResendOtp(accountPhone);
      return data;
    } catch (err) {
      return rejectWithValue(extractError(err));
    }
  },
);

export const refreshThunk = createAsyncThunk(
  "auth/refresh",
  async (_, { rejectWithValue }) => {
    // The API interceptor renews on 401. A normal reload never spends a refresh token.
    try {
      const { data } = await meApi.getMe();
      const tokens = loadTokens();
      if (!tokens || !data.isActive) {
        if (tokens) clearTokens();
        return rejectWithValue(null);
      }
      return {
        ...tokens,
        user: { ...data, userId: data.id, fullName: data.fullName ?? "" },
      };
    } catch (err) {
      if (isAxiosError(err) && [401, 403, 404].includes(err.response?.status ?? 0)) {
        // The rejected profile request may already have retried with a rotated token.
        const current = loadTokens();
        if (current && err.config?.headers.get("Authorization") === `Bearer ${current.accessToken}`)
          clearTokens();
        return rejectWithValue(null);
      }
      if (isAxiosError(err) && (err.code === "ECONNABORTED" || err.code === "ETIMEDOUT"))
        return rejectWithValue("Network Error");
      return rejectWithValue(extractError(err));
    }
  },
  { condition: (_, { getState }) => !(getState() as { auth: AuthState }).auth.loading },
);

export const endSession = () => (dispatch: AppDispatch) => {
  queryClient.clear();
  dispatch(authSlice.actions.sessionEnded());
  dispatch(resetNotifications());
};

export const logoutThunk = createAsyncThunk("auth/logout", async (_, { dispatch, getState }) => {
  const { user, accessToken } = (getState() as { auth: AuthState }).auth;
  const tokens = loadTokens();
  dispatch(endSession());
  // Another tab signed in as someone else: the server cookie is theirs now.
  if (
    tokens &&
    user &&
    tokens.accessToken !== accessToken &&
    tokenUserId(tokens.accessToken) !== user.userId
  )
    return;

  clearTokens();
  try {
    await withSessionLock(async () => {
      // Someone signed in while this waited: the server cookie is theirs now.
      if (loadTokens()) return;
      await authApi.logout(tokens?.refreshToken);
    });
  } catch {
    // Local sign-out is final even when the server is unavailable.
  }
});

// --- Initial state ---

const saved = loadTokens();

const initialState: AuthState = {
  user: null,
  accessToken: saved?.accessToken ?? null,
  loading: false,
  error: null,
  otpRequired: false,
  otpEmail: null,
  otpPhone: null,
  otpFlow: null,
};

// --- Slice ---

const authSlice = createSlice({
  name: "auth",
  initialState,
  reducers: {
    clearError(state) {
      state.error = null;
    },
    clearOtpFlow(state) {
      state.otpRequired = false;
      state.otpEmail = null;
      state.otpPhone = null;
      state.otpFlow = null;
    },
    setUser(state, action: PayloadAction<AuthUser | null>) {
      if (!action.payload || action.payload.userId === state.user?.userId)
        state.user = action.payload;
    },
    loginStarted(state) {
      state.loading = true;
      state.error = null;
    },
    loginChallenged(state) {
      state.loading = false;
      state.user = null;
      state.accessToken = null;
    },
    loginFailed(state, { payload }: PayloadAction<string>) {
      state.loading = false;
      state.error = payload;
    },
    sessionEnded() {
      return { ...initialState, accessToken: null };
    },
    tokensUpdated(state, { payload }: PayloadAction<Tokens>) {
      state.accessToken = payload.accessToken;
    },
    sessionEstablished(state, { payload }: PayloadAction<{ user: AuthUser; accessToken: string }>) {
      state.loading = false;
      state.error = null;
      state.user = payload.user;
      state.accessToken = payload.accessToken;
    },
  },
  extraReducers: (builder) => {
    // Forgot start
    builder.addCase(forgotStartThunk.pending, (state) => {
      state.loading = true;
      state.error = null;
    });
    builder.addCase(forgotStartThunk.fulfilled, (state, { payload }) => {
      state.loading = false;
      if (payload.data.otpRequired) {
        state.otpRequired = true;
        state.otpEmail = payload.email ?? payload.accountPhone;
        state.otpPhone = payload.accountPhone;
        state.otpFlow = "forgot";
      }
    });
    builder.addCase(forgotStartThunk.rejected, (state, { payload }) => {
      state.loading = false;
      state.error = payload as string;
    });

    // Forgot verify OTP
    builder.addCase(forgotVerifyOtpThunk.pending, (state) => {
      state.loading = true;
      state.error = null;
    });
    builder.addCase(forgotVerifyOtpThunk.fulfilled, (state) => {
      state.loading = false;
    });
    builder.addCase(forgotVerifyOtpThunk.rejected, (state, { payload }) => {
      state.loading = false;
      state.error = payload as string;
    });

    // Forgot complete / reset direct
    builder.addCase(forgotCompleteThunk.pending, (state) => {
      state.loading = true;
      state.error = null;
    });
    builder.addCase(forgotCompleteThunk.fulfilled, (state) => {
      state.loading = false;
      state.otpRequired = false;
      state.otpEmail = null;
      state.otpPhone = null;
      state.otpFlow = null;
    });
    builder.addCase(forgotCompleteThunk.rejected, (state, { payload }) => {
      state.loading = false;
      state.error = payload as string;
    });
    builder.addCase(forgotResetDirectThunk.pending, (state) => {
      state.loading = true;
      state.error = null;
    });
    builder.addCase(forgotResetDirectThunk.fulfilled, (state) => {
      state.loading = false;
    });
    builder.addCase(forgotResetDirectThunk.rejected, (state, { payload }) => {
      state.loading = false;
      state.error = payload as string;
    });

    // Resend forgot OTP
    builder.addCase(resendForgotOtpThunk.rejected, (state, { payload }) => {
      state.error = payload as string;
    });

    // Refresh
    builder.addCase(refreshThunk.pending, (state) => {
      state.loading = true;
      state.error = null;
    });
    builder.addCase(refreshThunk.fulfilled, (state, { payload }) => {
      if (!state.loading) return;
      state.loading = false;
      state.error = null;
      state.user = payload.user;
      state.accessToken = payload.accessToken;
    });
    builder.addCase(refreshThunk.rejected, (state, { payload }) => {
      if (!state.loading) return;
      state.loading = false;
      state.error = payload as string | null;
      if (!payload) {
        state.user = null;
        state.accessToken = null;
      }
    });
  },
});

export const { clearError, clearOtpFlow, setUser, tokensUpdated } = authSlice.actions;
export default authSlice.reducer;
