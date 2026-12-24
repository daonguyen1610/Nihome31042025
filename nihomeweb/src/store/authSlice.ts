import { createSlice, createAsyncThunk, type PayloadAction } from "@reduxjs/toolkit";
import { authApi, type AuthResponse } from "@/services/authApi";
import { queryClient } from "@/lib/queryClient";
import { isAxiosError } from "axios";
import { meApi } from "@/services/meApi";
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
  refreshToken: string | null;
  loading: boolean;
  error: string | null;
  // OTP flow state
  otpRequired: boolean;
  otpEmail: string | null;
  otpPhone: string | null;
  otpFlow: "forgot" | null;
}

// --- Helpers ---

const ACCESS_TOKEN_KEY = "nicon_access_token";
const REFRESH_TOKEN_KEY = "nicon_refresh_token";

function setCookie(name: string, value: string, days = 7) {
  const expires = new Date(Date.now() + days * 864e5).toUTCString();
  const secure = location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${name}=${encodeURIComponent(value)}; expires=${expires}; path=/; SameSite=Strict${secure}`;
}

function getCookie(name: string): string | null {
  const match = document.cookie.match(new RegExp(`(?:^|; )${name}=([^;]*)`));
  return match ? decodeURIComponent(match[1]) : null;
}

function deleteCookie(name: string) {
  const secure = location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${name}=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; SameSite=Strict${secure}`;
}

function persistTokens(accessToken: string, refreshToken: string) {
  setCookie(ACCESS_TOKEN_KEY, accessToken);
  setCookie(REFRESH_TOKEN_KEY, refreshToken);
}

function loadTokens(): { accessToken: string; refreshToken: string } | null {
  const accessToken = getCookie(ACCESS_TOKEN_KEY);
  const refreshToken = getCookie(REFRESH_TOKEN_KEY);
  if (accessToken && refreshToken) return { accessToken, refreshToken };
  return null;
}

function clearTokens() {
  deleteCookie(ACCESS_TOKEN_KEY);
  deleteCookie(REFRESH_TOKEN_KEY);
}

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
  const { accessToken, refreshToken } = auth;
  persistTokens(accessToken, refreshToken);
  dispatch(
    authSlice.actions.sessionEstablished({ user: userFromAuth(auth), accessToken, refreshToken }),
  );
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
  async (_, { getState, rejectWithValue }) => {
    const state = getState() as { auth: AuthState };
    const token = state.auth.refreshToken;
    if (!token) return rejectWithValue("No refresh token");
    try {
      // Reading the current user does not rotate a single-use refresh token.
      // Reload/navigation can safely interrupt this request without losing it.
      try {
        const { data } = await meApi.getMe();
        if (!data.isActive) {
          clearTokens();
          return rejectWithValue({ message: "", invalidSession: true });
        }
        return {
          ...data,
          userId: data.id,
          fullName: data.fullName ?? "",
          accessToken: state.auth.accessToken!,
          refreshToken: token,
          expiresAt: "",
        } satisfies AuthResponse;
      } catch (err) {
        if (!isAxiosError(err) || err.response?.status !== 401) throw err;
      }
      const { data } = await authApi.refresh(token);
      persistTokens(data.accessToken, data.refreshToken);
      return data;
    } catch (err) {
      // A network failure is retryable; it does not invalidate the session.
      const invalidSession =
        isAxiosError(err) && [401, 403, 404].includes(err.response?.status ?? 0);
      if (invalidSession) clearTokens();
      return rejectWithValue({ message: extractError(err), invalidSession });
    }
  },
  { condition: (_, { getState }) => !(getState() as { auth: AuthState }).auth.loading },
);

export const logoutThunk = createAsyncThunk("auth/logout", async (_, { getState }) => {
  const state = getState() as { auth: AuthState };
  const token = state.auth.refreshToken;
  if (token) {
    try {
      await authApi.logout(token);
    } catch {
      // ignore logout errors
    }
  }
  clearTokens();
  // Clear all cached queries to ensure fresh data on next login
  queryClient.clear();
});

// --- Initial state ---

const saved = loadTokens();

const initialState: AuthState = {
  user: null,
  accessToken: saved?.accessToken ?? null,
  refreshToken: saved?.refreshToken ?? null,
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
      state.refreshToken = null;
    },
    loginFailed(state, { payload }: PayloadAction<string>) {
      state.loading = false;
      state.error = payload;
    },
    sessionEstablished(
      state,
      { payload }: PayloadAction<{ user: AuthUser; accessToken: string; refreshToken: string }>,
    ) {
      state.loading = false;
      state.error = null;
      state.user = payload.user;
      state.accessToken = payload.accessToken;
      state.refreshToken = payload.refreshToken;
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
      state.loading = false;
      state.error = null;
      state.user = userFromAuth(payload);
      state.accessToken = payload.accessToken;
      state.refreshToken = payload.refreshToken;
    });
    builder.addCase(refreshThunk.rejected, (state, { payload }) => {
      state.loading = false;
      const failure = payload as { message: string; invalidSession: boolean } | undefined;
      state.error = failure?.message ?? null;
      if (failure?.invalidSession) {
        state.user = null;
        state.accessToken = null;
        state.refreshToken = null;
      }
    });

    // Logout
    builder.addCase(logoutThunk.fulfilled, (state) => {
      state.user = null;
      state.accessToken = null;
      state.refreshToken = null;
      state.otpRequired = false;
      state.otpEmail = null;
      state.otpPhone = null;
      state.otpFlow = null;
    });
  },
});

export const { clearError, clearOtpFlow, setUser } = authSlice.actions;
export default authSlice.reducer;
