import type { AuthResponse, ProblemDetailsResponse } from './authTypes';
import { clearTokens, getTokens, setTokens } from './tokenStorage';

export class ApiError extends Error {
  readonly status: number;
  readonly detail?: string;
  readonly errors?: Record<string, string[]>;

  constructor(status: number, message: string, problem?: ProblemDetailsResponse) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.detail = problem?.detail;
    this.errors = problem?.errors;
  }
}

export function isUnauthorizedError(error: unknown): boolean {
  return error instanceof ApiError && (error.status === 401 || error.status === 403);
}

export interface ApiRequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  signal?: AbortSignal;
  skipAuth?: boolean;
  skipAuthRefresh?: boolean;
}

let refreshPromise: Promise<boolean> | null = null;

async function refreshAccessToken(): Promise<boolean> {
  if (refreshPromise) {
    return refreshPromise;
  }

  const tokens = getTokens();
  if (!tokens) {
    return false;
  }

  refreshPromise = (async () => {
    try {
      const response = await fetch('/api/v1/auth/refresh', {
        method: 'POST',
        headers: {
          Accept: 'application/json',
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({ refreshToken: tokens.refreshToken }),
      });

      if (!response.ok) {
        // Only clear local session when the server explicitly rejects the refresh token.
        if (response.status === 400 || response.status === 401 || response.status === 403) {
          clearTokens();
        }
        return false;
      }

      const data = (await response.json()) as AuthResponse;
      setTokens({
        accessToken: data.accessToken,
        refreshToken: data.refreshToken,
      });
      return true;
    } catch {
      // Preserve tokens on transient network errors so the user can retry.
      return false;
    } finally {
      refreshPromise = null;
    }
  })();

  return refreshPromise;
}

async function parseError(response: Response): Promise<ApiError> {
  try {
    const problem = (await response.json()) as ProblemDetailsResponse;
    const message =
      problem.detail ?? problem.title ?? `API request failed with status ${response.status}`;
    return new ApiError(response.status, message, problem);
  } catch {
    return new ApiError(response.status, `API request failed with status ${response.status}`);
  }
}

async function fetchWithAuth(
  path: string,
  buildInit: () => {
    method?: string;
    headers?: Record<string, string>;
    body?: BodyInit;
    signal?: AbortSignal;
  },
  skipAuth: boolean,
  skipAuthRefresh: boolean,
): Promise<Response> {
  const execute = async (): Promise<Response> => {
    const init = buildInit();
    const headers: Record<string, string> = { ...init.headers };

    if (!skipAuth) {
      const tokens = getTokens();
      if (tokens) {
        headers.Authorization = `Bearer ${tokens.accessToken}`;
      }
    }

    return fetch(path, { ...init, headers });
  };

  let response = await execute();

  if (response.status === 401 && !skipAuth && !skipAuthRefresh && getTokens()) {
    const refreshed = await refreshAccessToken();
    if (refreshed) {
      response = await execute();
    }
  }

  return response;
}

function parseDownloadFilename(headerValue: string | null, fallback: string): string {
  if (!headerValue) {
    return fallback;
  }

  const utf8Match = /filename\*\s*=\s*UTF-8''([^;\s]+)/i.exec(headerValue);
  const quotedMatch = /filename\s*=\s*"([^"]+)"/i.exec(headerValue);
  const plainMatch = /filename\s*=\s*([^;\s]+)/i.exec(headerValue);
  let raw = utf8Match?.[1] ?? quotedMatch?.[1] ?? plainMatch?.[1];

  if (!raw) {
    return fallback;
  }

  if (utf8Match?.[1]) {
    try {
      raw = decodeURIComponent(raw);
    } catch {
      return fallback;
    }
  }

  const sanitized = raw.replace(/[/\\]/g, '_').trim();
  return sanitized.length > 0 ? sanitized : fallback;
}

export async function apiRequest<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const { method = 'GET', body, signal, skipAuth = false, skipAuthRefresh = false } = options;

  const response = await fetchWithAuth(
    path,
    () => {
      const headers: Record<string, string> = {
        Accept: 'application/json',
      };

      if (body !== undefined) {
        headers['Content-Type'] = 'application/json';
      }

      return {
        method,
        headers,
        body: body !== undefined ? JSON.stringify(body) : undefined,
        signal,
      };
    },
    skipAuth,
    skipAuthRefresh,
  );

  if (!response.ok) {
    throw await parseError(response);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export async function apiDownloadFile(path: string, fallbackFilename: string): Promise<void> {
  const response = await fetchWithAuth(path, () => ({ method: 'GET' }), false, false);

  if (!response.ok) {
    throw await parseError(response);
  }

  const blob = await response.blob();
  const filename = parseDownloadFilename(
    response.headers?.get('Content-Disposition') ?? null,
    fallbackFilename,
  );
  const objectUrl = URL.createObjectURL(blob);

  try {
    const link = document.createElement('a');
    link.href = objectUrl;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    link.remove();
  } finally {
    URL.revokeObjectURL(objectUrl);
  }
}

export async function apiGet<T>(path: string, signal?: AbortSignal): Promise<T> {
  return apiRequest<T>(path, { signal });
}
