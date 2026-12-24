import api from "@/lib/api";

// --- Types matching backend DTOs ---

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  refreshTokenExpiresAt: string;
  userId: number;
  phoneNumber: string;
  fullName: string;
  /** Canonical RBAC role code; falls back to the legacy enum for legacy users. */
  role: string;
  /** RBAC role id. Null only for legacy users not yet backfilled. */
  roleId?: number | null;
  isActive: boolean;
  otpRequired?: boolean;
  email?: string;
  avatarUrl?: string;
  recoveryCodes?: string[];
  recoveryCodesLeft?: number;
}

export interface TwoFactorChallenge {
  twoFactor: "verify" | "setup";
  challenge: string;
  secret?: string;
  qrCode?: string;
}

export interface OtpMessageResponse {
  message: string;
}

export interface ForgotStartResponse {
  message: string;
  phone?: string;
  email?: string;
  otpRequired: boolean;
}

// --- API calls ---

export const authApi = {
  login: (identifier: string, password: string) =>
    api.post<AuthResponse | TwoFactorChallenge>("/auth/login", {
      phoneNumber: identifier,
      password,
    }),

  twoFactor: (challenge: string, code: string) =>
    api.post<AuthResponse>("/auth/two-factor", { challenge, code }),

  forgotStart: (identifier: string) =>
    api.post<ForgotStartResponse>("/auth/forgot/start", { phoneNumber: identifier }),

  forgotVerifyOtp: (accountPhone: string, otpCode: string) =>
    api.post<OtpMessageResponse>("/auth/forgot/verify-otp", { phoneNumber: accountPhone, otpCode }),

  forgotComplete: (identifier: string, newPassword: string, otpCode: string) =>
    api.post<OtpMessageResponse>("/auth/forgot/complete", {
      phoneNumber: identifier,
      newPassword,
      otpCode,
    }),

  forgotResetDirect: (identifier: string, newPassword: string) =>
    api.post<OtpMessageResponse>("/auth/forgot/reset-direct", {
      phoneNumber: identifier,
      newPassword,
    }),

  forgotResendOtp: (accountPhone: string) =>
    api.post<OtpMessageResponse>("/auth/forgot/resend-otp", { phoneNumber: accountPhone }),

  // Bounded so a stalled request ends in a retryable error, not an endless spinner.
  // The server reads its own cookie; a token is sent only for a session from before it did.
  refresh: (refreshToken?: string) =>
    api.post<AuthResponse>("/auth/refresh", { refreshToken }, { timeout: 20_000 }),

  // Bounded like refresh: it holds the session lock that every tab renews under.
  logout: (refreshToken?: string) =>
    api.post<OtpMessageResponse>("/auth/logout", { refreshToken }, { timeout: 20_000 }),
};
