import axios, { type InternalAxiosRequestConfig } from "axios";
import { getDisplaySettings } from "@/lib/displaySettings";
import { keepsStagedUploads, UPLOAD_SESSIONS_HEADER, type UploadOwner } from "@/lib/chunkedUpload";
import { discardStagedUploads, forgetStagedUploads, stageUploadForm } from "@/lib/uploadStaging";
import { uploadTracker } from "@/lib/uploadTracker";
import { loadTokens, renewSession, tokenUserId, type Tokens } from "@/lib/session";
import type { authApi } from "@/services/authApi";
import { createLogger, newCorrelationId } from "@/lib/logger";
import { randomId } from "@/lib/randomId";

const logger = createLogger("nihomeweb/src/lib/api.ts");

declare module "axios" {
  interface AxiosRequestConfig {
    photoOwner?: UploadOwner;
  }
}

const api = axios.create({
  baseURL: import.meta.env.VITE_API_URL || "/api",
  headers: { "Content-Type": "application/json" },
});

let readSession = loadTokens;
let refresh: typeof authApi.refresh;
export function setSessionHandlers(read: typeof loadTokens, renew: typeof authApi.refresh) {
  readSession = read;
  refresh = renew;
}

// Keep the refresh token out of Axios configs, headers and error reports.
const sentSessions = new WeakMap<InternalAxiosRequestConfig, Tokens>();

api.interceptors.request.use(async (config: TrackedConfig) => {
  if (!config.headers["X-Correlation-Id"]) {
    config.headers["X-Correlation-Id"] = newCorrelationId();
  }
  // The language the user reads the app in (the same value the screen renders with), so the
  // server names data (master-data options on records, for example) the same way everywhere.
  if (!config.headers["X-Nihome-Lang"]) {
    config.headers["X-Nihome-Lang"] = getDisplaySettings().language;
  }

  const isMultipart = typeof FormData !== "undefined" && config.data instanceof FormData;
  if (isMultipart) config.headers.setContentType(undefined);

  let tokens = readSession();
  const method = config.method?.toLowerCase();
  const isMutation =
    method === "post" || method === "put" || method === "patch" || method === "delete";
  if (isMutation && !isMultipart && !config.headers["Idempotency-Key"]) {
    config.headers["Idempotency-Key"] = newIdempotencyKey();
  }
  // A retry already carries the staged form, upload id, progress handler and signal.
  let expectedUser = config.photoOwner?.userId ?? config.retryUserId;
  if (config.photoOwner) {
    if (!tokens || tokenUserId(tokens.accessToken) !== expectedUser)
      throw new axios.CanceledError(undefined, config);
  }
  if (isMultipart && !config.retried) {
    // Queued photos have a private progress list. The shared tray outlives sign-out.
    if (!config.photoOwner) trackUpload(config);
    if (tokens) {
      expectedUser = tokenUserId(tokens.accessToken);
      await stageLargeFiles(config);
      // A long upload may have outlived the session that started it.
      tokens = readSession();
      if (!tokens) throw new axios.CanceledError(undefined, config);
    }
  }

  if (
    (config.retried && !tokens) ||
    (expectedUser && (!tokens || tokenUserId(tokens.accessToken) !== expectedUser))
  ) {
    throw new axios.CanceledError(undefined, config);
  }
  if (tokens) {
    config.headers.set("Authorization", `Bearer ${tokens.accessToken}`);
    if (!/(?:^|\/)auth\/(login|two-factor|refresh|logout|forgot)(?:[/?]|$)/i.test(config.url ?? ""))
      sentSessions.set(config, tokens);
  } else {
    config.headers.delete("Authorization");
  }
  const rowVersion =
    !isMultipart && config.data && typeof config.data === "object"
      ? (config.data as { rowVersion?: string }).rowVersion
      : undefined;
  if (rowVersion && !config.headers["If-Match"]) {
    config.headers["If-Match"] = `"${rowVersion}"`;
  }
  if (config.photoOwner) watchPhotoRequest(config);
  return config;
});

type TrackedConfig = InternalAxiosRequestConfig & {
  retried?: boolean;
  retryUserId?: number;
  uploadTrackerId?: number;
  /** Bytes already sent in resumable chunks before this request. */
  stagedBytes?: number;
  uploadResumeKeys?: string[];
  stopWatching?: () => void;
};

// A single chunk can take minutes on site. Only time out a stalled request.
function watchPhotoRequest(config: TrackedConfig) {
  const controller = new AbortController();
  const signal = config.signal as AbortSignal | undefined;
  const abort = () => controller.abort();
  if (signal?.aborted) abort();
  else signal?.addEventListener("abort", abort, { once: true });
  config.signal = controller.signal;
  const progress = config.onUploadProgress;
  let timer: number;
  const reset = () => {
    window.clearTimeout(timer);
    timer = window.setTimeout(abort, 90_000);
  };
  reset();
  config.onUploadProgress = (event) => {
    reset();
    progress?.(event);
  };
  config.stopWatching = () => {
    window.clearTimeout(timer);
    signal?.removeEventListener("abort", abort);
    config.signal = signal;
    config.onUploadProgress = progress;
  };
}

/**
 * Shows a file upload in the upload tray: its progress, and a cancel that
 * aborts the request. A caller's own progress callback and signal still work.
 */
function trackUpload(config: TrackedConfig) {
  const files = [...(config.data as FormData).values()].filter(
    (value): value is File => typeof File !== "undefined" && value instanceof File,
  );
  if (files.length === 0) return;
  const controller = new AbortController();
  const callerSignal = config.signal as AbortSignal | undefined;
  if (callerSignal?.aborted) controller.abort();
  else callerSignal?.addEventListener?.("abort", () => controller.abort(), { once: true });
  config.signal = controller.signal;
  const size = files.reduce((total, file) => total + file.size, 0);
  const id = uploadTracker.start({
    name: files.length === 1 ? files[0].name : `${files[0].name} +${files.length - 1}`,
    size,
    abort: () => controller.abort(),
  });
  const callerProgress = config.onUploadProgress;
  config.onUploadProgress = (event) => {
    // The request body also carries form fields and boundaries; scale to the files
    // still in it, after those already sent in chunks.
    const staged = config.stagedBytes ?? 0;
    const sent =
      staged + (event.total ? (event.loaded / event.total) * (size - staged) : event.loaded);
    uploadTracker.progress(id, Math.min(size, Math.round(sent)));
    callerProgress?.(event);
  };
  config.uploadTrackerId = id;
}

/**
 * Sends files above the chunk threshold in resumable chunks first (any module, any size
 * up to its Settings limit), then lets the request carry only their session ids. A
 * dropped connection resends one chunk, and after a reload the same file resumes.
 */
async function stageLargeFiles(config: TrackedConfig) {
  const id = config.uploadTrackerId;
  if (!id && !config.photoOwner) return;
  const target = new URL(api.getUri(config), window.location.href).pathname;
  const resumeKeys: string[] = [];
  config.uploadResumeKeys = resumeKeys;
  const signal = config.signal as AbortSignal;
  try {
    const staged = await stageUploadForm(
      api,
      config.data as FormData,
      target,
      signal,
      (sent) => id && uploadTracker.progress(id, sent),
      resumeKeys,
      config.photoOwner,
    );
    if (!staged) return;
    config.data = staged.form;
    config.stagedBytes = staged.stagedBytes;
    config.headers.set(UPLOAD_SESSIONS_HEADER, staged.header);
  } catch (error) {
    if (
      !signal.aborted &&
      axios.isAxiosError(error) &&
      (error.response?.data as { code?: string } | undefined)?.code === "UPLOAD_TOO_LARGE"
    ) {
      // Larger than every Settings limit: send it directly as before, so a module with
      // its own fixed limit (survey media, process files) still decides.
      if (config.photoOwner) forgetStagedUploads(resumeKeys);
      else discardStagedUploads(api, resumeKeys);
      config.uploadResumeKeys = undefined;
      if (id) uploadTracker.progress(id, 0);
      return;
    }
    if (signal.aborted && !config.photoOwner) discardStagedUploads(api, resumeKeys);
    if (id) uploadTracker.fail(id, error);
    throw error;
  }
}

api.interceptors.response.use(
  (response) => {
    const config = response.config as TrackedConfig;
    config.stopWatching?.();
    if (config.uploadTrackerId) uploadTracker.finish(config.uploadTrackerId);
    // The server closed the sessions with the successful request.
    if (config.uploadResumeKeys) forgetStagedUploads(config.uploadResumeKeys);
    // A slow profile save or poll must not repopulate another account's state.
    const sent = sentSessions.get(config);
    if (sent) {
      const current = readSession();
      if (
        !current ||
        (current.accessToken !== sent.accessToken &&
          tokenUserId(current.accessToken) !== tokenUserId(sent.accessToken))
      ) {
        throw new axios.CanceledError(undefined, config);
      }
    }
    return response;
  },
  async (error: unknown) => {
    const config = axios.isAxiosError(error)
      ? (error.config as TrackedConfig | undefined)
      : undefined;
    config?.stopWatching?.();
    const sent = config && sentSessions.get(config);
    if (config?.signal?.aborted && !axios.isCancel(error))
      error = new axios.CanceledError(undefined, config);
    if (
      sent &&
      !config.retried &&
      !axios.isCancel(error) &&
      axios.isAxiosError(error) &&
      error.response?.status === 401
    ) {
      try {
        await renewSession(sent, refresh);
        if (readSession() && !config.signal?.aborted) {
          config.retried = true;
          config.retryUserId = tokenUserId(sent.accessToken);
          return api.request(config);
        }
      } catch (failure) {
        error = failure;
      }
      if (config.signal?.aborted) error = new axios.CanceledError(undefined, config);
    }
    if (config?.uploadTrackerId) uploadTracker.fail(config.uploadTrackerId, error);
    // Cancelled: drop the staged bytes. A failure worth retrying keeps them, so sending
    // the same files again only repeats this request instead of the whole upload; after
    // a final refusal the server already dropped them.
    if (config?.uploadResumeKeys && axios.isCancel(error) && !config.photoOwner)
      discardStagedUploads(api, config.uploadResumeKeys);
    else if (
      config?.uploadResumeKeys &&
      !keepsStagedUploads(axios.isAxiosError(error) ? error.response?.status : undefined)
    )
      forgetStagedUploads(config.uploadResumeKeys);
    // A cancel from the upload tray is the user's choice, not a failure to log.
    if (axios.isAxiosError(error) && error.code !== "ERR_CANCELED") {
      const method = error.config?.method?.toUpperCase() ?? "UNKNOWN";
      const path = error.config?.url?.split("?", 1)[0] ?? "unknown";
      logger.error(
        `API ${method} ${path} failed with status ${error.response?.status ?? "NETWORK"}`,
        {
          apiName: `${method} ${path}`,
          correlationId: getApiCorrelationId(error),
          messageType: "api_error",
          error,
        },
      );
    }
    return Promise.reject(error);
  },
);

const readHeader = (headers: unknown, name: string): string | undefined => {
  if (!headers || typeof headers !== "object") return undefined;
  const getter = (headers as { get?: (headerName: string) => unknown }).get;
  const value =
    typeof getter === "function"
      ? getter.call(headers, name)
      : ((headers as Record<string, unknown>)[name] ??
        (headers as Record<string, unknown>)[name.toLowerCase()]);
  return typeof value === "string" && value.trim() ? value : undefined;
};

export const getApiCorrelationId = (error: unknown): string | undefined => {
  if (!axios.isAxiosError(error)) return undefined;
  return (
    readHeader(error.response?.headers, "X-Correlation-Id") ??
    readHeader(error.config?.headers, "X-Correlation-Id")
  );
};

/**
 * Build axios request config carrying an Idempotency-Key header so the backend
 * can short-circuit retries of the same logical mutation.
 */
export const withIdempotencyKey = (key?: string | null) =>
  key ? { headers: { "Idempotency-Key": key } } : {};

export const withIfMatch = (rowVersion?: string | null) =>
  rowVersion ? { headers: { "If-Match": `"${rowVersion}"` } } : {};

export const newIdempotencyKey = randomId;

export default api;
