export interface StoredTokens {
  accessToken: string;
  refreshToken: string;
}

const STORAGE_KEY = 'recura.auth';
const listeners = new Set<() => void>();

let cachedTokens: StoredTokens | null | undefined;

function readFromStorage(): StoredTokens | null {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      return null;
    }

    const parsed: unknown = JSON.parse(raw);
    if (
      typeof parsed === 'object' &&
      parsed !== null &&
      'accessToken' in parsed &&
      'refreshToken' in parsed &&
      typeof parsed.accessToken === 'string' &&
      typeof parsed.refreshToken === 'string' &&
      parsed.accessToken.length > 0 &&
      parsed.refreshToken.length > 0
    ) {
      return {
        accessToken: parsed.accessToken,
        refreshToken: parsed.refreshToken,
      };
    }

    return null;
  } catch {
    return null;
  }
}

function notify(): void {
  listeners.forEach((listener) => listener());
}

export function getTokens(): StoredTokens | null {
  if (cachedTokens === undefined) {
    cachedTokens = readFromStorage();
  }

  return cachedTokens;
}

export function setTokens(tokens: StoredTokens): void {
  cachedTokens = {
    accessToken: tokens.accessToken,
    refreshToken: tokens.refreshToken,
  };
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(cachedTokens));
  } catch {
    // Keep tokens in memory even if storage quota is unavailable.
  }
  notify();
}

export function clearTokens(): void {
  cachedTokens = null;
  try {
    window.localStorage.removeItem(STORAGE_KEY);
  } catch {
    // Ignore storage removal errors.
  }
  notify();
}

export function subscribeTokens(listener: () => void): () => void {
  listeners.add(listener);

  const handleStorage = (event: StorageEvent) => {
    if (event.key === STORAGE_KEY || event.key === null) {
      cachedTokens = readFromStorage();
      listener();
    }
  };

  window.addEventListener('storage', handleStorage);

  return () => {
    listeners.delete(listener);
    window.removeEventListener('storage', handleStorage);
  };
}
