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
        clearTokens();
        return false;
      }

      const data = (await response.json()) as AuthResponse;
      setTokens({
        accessToken: data.accessToken,
        refreshToken: data.refreshToken,
      });
      return true;
    } catch {
      clearTokens();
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

export async function apiRequest<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
  const { method = 'GET', body, signal, skipAuth = false, skipAuthRefresh = false } = options;

  const execute = async (): Promise<Response> => {
    const headers: Record<string, string> = {
      Accept: 'application/json',
    };

    if (body !== undefined) {
      headers['Content-Type'] = 'application/json';
    }

    if (!skipAuth) {
      const tokens = getTokens();
      if (tokens) {
        headers.Authorization = `Bearer ${tokens.accessToken}`;
      }
    }

    return fetch(path, {
      method,
      headers,
      body: body !== undefined ? JSON.stringify(body) : undefined,
      signal,
    });
  };

  let response = await execute();

  if (response.status === 401 && !skipAuth && !skipAuthRefresh && getTokens()) {
    const refreshed = await refreshAccessToken();
    if (refreshed) {
      response = await execute();
    }
  }

  if (!response.ok) {
    throw await parseError(response);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export async function apiGet<T>(path: string, signal?: AbortSignal): Promise<T> {
  return apiRequest<T>(path, { signal });
}
