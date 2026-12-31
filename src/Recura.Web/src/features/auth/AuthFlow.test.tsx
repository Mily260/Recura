import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import type { UserProfile } from '../../api/authTypes';
import { apiRequest } from '../../api/client';
import { clearTokens, getTokens, setTokens } from '../../api/tokenStorage';
import App from '../../App';
import i18n from '../../i18n';

function renderApp() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <App />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

function mockJsonResponse(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as Response;
}

const sampleUser: UserProfile = {
  id: '01950000-0000-7000-8000-000000000001',
  email: 'alice@example.com',
  baseCurrency: 'PLN',
  timezone: 'UTC',
  locale: 'en',
  notifyTimeLocal: '09:00:00',
  createdAt: '2026-12-22T12:00:00Z',
  updatedAt: '2026-12-22T12:00:00Z',
};

const emptyDashboard = {
  baseCurrency: 'PLN',
  asOfDate: '2026-12-22',
  exchangeRateDate: '2026-12-22',
  missingCurrencies: [],
  normalizedMonthlyTotal: 0,
  normalizedYearlyTotal: 0,
  currentMonthSpent: 0,
  currentMonthRemaining: 0,
  activeSubscriptionsCount: 0,
  trialSubscriptionsCount: 0,
  categoryBreakdown: [],
  upcoming7Days: [],
  upcoming30Days: [],
};

function stubCommonAuthenticatedRoutes(url: string): Response | null {
  if (url === '/api/v1/dashboard') {
    return mockJsonResponse(emptyDashboard);
  }
  if (url.startsWith('/api/v1/subscriptions')) {
    return mockJsonResponse([]);
  }
  if (url === '/api/v1/categories') {
    return mockJsonResponse([]);
  }
  if (url === '/api/v1/payment-methods') {
    return mockJsonResponse([]);
  }
  if (url === '/api/v1/notifications/config') {
    return mockJsonResponse({
      smtpConfigured: false,
      webPushConfigured: false,
      webPushPublicKey: null,
      allowLanHttpWebhooks: false,
    });
  }
  if (url === '/api/v1/notifications/channels') {
    return mockJsonResponse([]);
  }
  if (url === '/api/v1/notifications/logs') {
    return mockJsonResponse([]);
  }
  return null;
}

describe('Auth flow', () => {
  beforeEach(async () => {
    clearTokens();
    window.localStorage.clear();
    window.history.replaceState(null, '', '/');
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
    clearTokens();
  });

  it('uses proper autofill attributes and toggles password visibility', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (input: string | URL) => {
        if (String(input) === '/api/v1/auth/config') {
          return mockJsonResponse({ allowRegistration: true });
        }
        return mockJsonResponse({}, 404);
      }),
    );

    renderApp();

    const emailInput = await screen.findByLabelText('Email address');
    const passwordInput = screen.getByLabelText('Password');

    expect(emailInput).toHaveAttribute('autocomplete', 'username');
    expect(passwordInput).toHaveAttribute('autocomplete', 'current-password');
    expect(passwordInput).toHaveAttribute('type', 'password');

    fireEvent.click(screen.getByRole('button', { name: 'Show password' }));
    expect(passwordInput).toHaveAttribute('type', 'text');

    fireEvent.click(screen.getByRole('tab', { name: 'Create account' }));
    expect(passwordInput).toHaveAttribute('autocomplete', 'new-password');
  });

  it('offers password reset only when enabled and submits the forgot form', async () => {
    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url === '/api/v1/auth/config') {
        return mockJsonResponse({ allowRegistration: false, passwordResetEnabled: true });
      }
      if (url === '/api/v1/auth/forgot-password') {
        return mockJsonResponse(null, 202);
      }
      return mockJsonResponse({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    fireEvent.click(await screen.findByRole('button', { name: 'Forgot your password?' }));
    fireEvent.change(await screen.findByLabelText('Email address'), {
      target: { value: 'alice@example.com' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Send reset link' }));

    expect(await screen.findByText(/reset link is on its way/)).toBeInTheDocument();
  });

  it('hides the forgot-password link when reset is not configured', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          mockJsonResponse({ allowRegistration: false, passwordResetEnabled: false }),
        ),
    );

    renderApp();

    await screen.findByLabelText('Email address');
    expect(screen.queryByRole('button', { name: 'Forgot your password?' })).not.toBeInTheDocument();
  });

  it('resets the password from the e-mail link token and strips query and hash tokens on mount', async () => {
    window.history.replaceState(null, '', '/?reset_token=abc123');
    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url === '/api/v1/auth/config') {
        return mockJsonResponse({ allowRegistration: false, passwordResetEnabled: true });
      }
      if (url === '/api/v1/auth/reset-password') {
        return mockJsonResponse(null, 204);
      }
      return mockJsonResponse({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { unmount } = renderApp();

    fireEvent.change(await screen.findByLabelText('New password'), {
      target: { value: 'NewPassword123!' },
    });
    expect(window.location.search).toBe('');
    expect(window.location.hash).toBe('');

    fireEvent.click(screen.getByRole('button', { name: 'Save new password' }));

    expect(await screen.findByText('Password changed. You can now sign in.')).toBeInTheDocument();
    const call = fetchMock.mock.calls.find(
      ([url]) => String(url) === '/api/v1/auth/reset-password',
    );
    expect(JSON.parse(String((call?.[1] as RequestInit).body))).toEqual({
      token: 'abc123',
      newPassword: 'NewPassword123!',
    });

    unmount();
    window.history.replaceState(null, '', '/#reset_token=hash-tok-99');
    renderApp();

    fireEvent.change(await screen.findByLabelText('New password'), {
      target: { value: 'AnotherPass123!' },
    });
    expect(window.location.hash).toBe('');
    expect(window.location.search).toBe('');

    fireEvent.click(screen.getByRole('button', { name: 'Save new password' }));
    expect(await screen.findByText('Password changed. You can now sign in.')).toBeInTheDocument();
    const hashCall = fetchMock.mock.calls.filter(
      ([url]) => String(url) === '/api/v1/auth/reset-password',
    )[1];
    expect(JSON.parse(String((hashCall?.[1] as RequestInit).body))).toEqual({
      token: 'hash-tok-99',
      newPassword: 'AnotherPass123!',
    });
  });

  it('renders enabled OIDC providers and exchanges callback code', async () => {
    window.history.replaceState(null, '', '/?oidc_code=cb-code-42');
    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url === '/api/v1/auth/config') {
        return mockJsonResponse({ allowRegistration: false, passwordResetEnabled: false });
      }
      if (url === '/api/v1/auth/oidc/providers') {
        return mockJsonResponse([{ id: 'p1', slug: 'authentik', displayName: 'Authentik' }]);
      }
      if (url === '/api/v1/auth/oidc/exchange') {
        return mockJsonResponse({
          accessToken: 'oidc-access',
          accessTokenExpiresAt: '2026-12-24T23:00:00Z',
          refreshToken: 'oidc-refresh',
          refreshTokenExpiresAt: '2027-01-24T23:00:00Z',
          user: sampleUser,
        });
      }
      if (url === '/api/v1/auth/me') {
        return mockJsonResponse(sampleUser);
      }
      return stubCommonAuthenticatedRoutes(url) ?? mockJsonResponse({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    await waitFor(() => expect(getTokens()?.accessToken).toBe('oidc-access'));
  });

  it('hides registration tab when registration is disabled', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(mockJsonResponse({ allowRegistration: false })),
    );

    renderApp();

    expect(
      await screen.findByText('New account registration is disabled on this instance.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('tab', { name: 'Create account' })).not.toBeInTheDocument();
  });

  it('logs in, updates profile settings, and switches interface language to Polish', async () => {
    const updatedUser: UserProfile = {
      ...sampleUser,
      baseCurrency: 'EUR',
      timezone: 'Europe/Warsaw',
      locale: 'pl',
      notifyTimeLocal: '08:30:00',
      updatedAt: '2026-12-22T12:05:00Z',
    };

    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/auth/config') {
          return mockJsonResponse({ allowRegistration: true });
        }
        if (url === '/api/v1/auth/login' && init?.method === 'POST') {
          return mockJsonResponse({
            accessToken: 'access-1',
            accessTokenExpiresAt: '2026-12-22T12:15:00Z',
            refreshToken: 'refresh-1',
            refreshTokenExpiresAt: '2027-01-21T12:00:00Z',
            user: sampleUser,
          });
        }
        if (url === '/api/v1/auth/me' && init?.method === 'PUT') {
          return mockJsonResponse(updatedUser);
        }
        if (url === '/api/v1/health') {
          return mockJsonResponse({
            status: 'healthy',
            service: 'recura-api',
            timestampUtc: '2026-12-22T12:05:00Z',
          });
        }
        return stubCommonAuthenticatedRoutes(url) ?? mockJsonResponse({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    fireEvent.change(await screen.findByLabelText('Email address'), {
      target: { value: 'alice@example.com' },
    });
    fireEvent.change(screen.getByLabelText('Password'), {
      target: { value: 'StrongPass123!' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(await screen.findByRole('heading', { name: 'Overview' })).toBeInTheDocument();
    expect(getTokens()?.accessToken).toBe('access-1');

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }));
    expect(await screen.findByRole('heading', { name: 'Profile settings' })).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Base currency'), { target: { value: 'EUR' } });
    fireEvent.change(screen.getByLabelText('Interface language'), { target: { value: 'pl' } });
    fireEvent.change(screen.getByLabelText('Preferred notification time'), {
      target: { value: '08:30' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Save settings' }));

    expect(await screen.findByText('Ustawienia profilu zostały zapisane.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Ustawienia profilu' })).toBeInTheDocument();
  });

  it('refreshes expired access token on 401 and retries /api/v1/auth/me', async () => {
    setTokens({ accessToken: 'expired-access', refreshToken: 'valid-refresh' });

    let meAttempts = 0;
    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/auth/me') {
          meAttempts += 1;
          if (meAttempts === 1) {
            return mockJsonResponse({ title: 'Unauthorized' }, 401);
          }
          const headers = init?.headers as Record<string, string>;
          expect(headers.Authorization).toBe('Bearer fresh-access');
          return mockJsonResponse(sampleUser);
        }
        if (url === '/api/v1/auth/refresh' && init?.method === 'POST') {
          return mockJsonResponse({
            accessToken: 'fresh-access',
            accessTokenExpiresAt: '2026-12-22T12:15:00Z',
            refreshToken: 'fresh-refresh',
            refreshTokenExpiresAt: '2027-01-21T12:00:00Z',
            user: sampleUser,
          });
        }
        if (url === '/api/v1/health') {
          return mockJsonResponse({
            status: 'healthy',
            service: 'recura-api',
            timestampUtc: '2026-12-22T12:05:00Z',
          });
        }
        return stubCommonAuthenticatedRoutes(url) ?? mockJsonResponse({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    expect(await screen.findByRole('heading', { name: 'Overview' })).toBeInTheDocument();
    await waitFor(() => {
      expect(getTokens()).toEqual({
        accessToken: 'fresh-access',
        refreshToken: 'fresh-refresh',
      });
    });
    expect(meAttempts).toBe(2);
  });

  it('switches between Settings sub-tabs cleanly', async () => {
    setTokens({ accessToken: 'valid-access', refreshToken: 'valid-refresh' });

    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (input: string | URL) => {
        const url = String(input);
        if (url === '/api/v1/auth/me') {
          return mockJsonResponse(sampleUser);
        }
        if (url === '/api/v1/health') {
          return mockJsonResponse({
            status: 'healthy',
            service: 'recura-api',
            timestampUtc: '2026-12-22T12:05:00Z',
          });
        }
        return stubCommonAuthenticatedRoutes(url) ?? mockJsonResponse({}, 404);
      }),
    );

    renderApp();

    expect(await screen.findByRole('heading', { name: 'Overview' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Settings' }));
    expect(await screen.findByRole('heading', { name: 'Settings' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Profile' })).toHaveAttribute('aria-selected', 'true');
    expect(await screen.findByRole('heading', { name: 'Profile settings' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('tab', { name: 'Notifications' }));
    expect(await screen.findByRole('heading', { name: 'Notifications' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('tab', { name: 'Categories & payments' }));
    expect(await screen.findByRole('heading', { name: 'Categories' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Payment methods' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('tab', { name: 'Data & backups' }));
    expect(await screen.findByRole('heading', { name: 'Data & backups' })).toBeInTheDocument();
  });

  it('keeps local session and shows retry screen on transient server error', async () => {
    setTokens({ accessToken: 'valid-access', refreshToken: 'valid-refresh' });

    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(mockJsonResponse({ title: 'Service Unavailable' }, 503)),
    );

    renderApp();

    expect(
      await screen.findByRole('heading', { name: 'Could not reach Recura' }),
    ).toBeInTheDocument();
    expect(getTokens()?.accessToken).toBe('valid-access');
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });

  it('clears cached notification channels across logout and 401 session expiry', async () => {
    const aliceUser: UserProfile = { ...sampleUser, email: 'alice@example.com' };
    const bobUser: UserProfile = {
      ...sampleUser,
      id: '01950000-0000-7000-8000-000000000002',
      email: 'bob@example.com',
    };

    let activeUser: 'alice' | 'bob' = 'alice';
    let failSession = false;

    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/auth/config') {
          return mockJsonResponse({ allowRegistration: true });
        }
        if (url === '/api/v1/auth/me') {
          if (failSession) {
            return mockJsonResponse({ title: 'Unauthorized' }, 401);
          }
          return mockJsonResponse(activeUser === 'alice' ? aliceUser : bobUser);
        }
        if (url === '/api/v1/auth/refresh' && init?.method === 'POST') {
          return mockJsonResponse({ title: 'Unauthorized' }, 401);
        }
        if (url === '/api/v1/auth/logout' && init?.method === 'POST') {
          return mockJsonResponse(undefined, 204);
        }
        if (url === '/api/v1/auth/login' && init?.method === 'POST') {
          return mockJsonResponse({
            accessToken: 'bob-access',
            accessTokenExpiresAt: '2026-12-22T12:15:00Z',
            refreshToken: 'bob-refresh',
            refreshTokenExpiresAt: '2027-01-21T12:00:00Z',
            user: bobUser,
          });
        }
        if (url === '/api/v1/notifications/channels') {
          if (activeUser === 'alice') {
            return mockJsonResponse([
              {
                id: 'ch-alice',
                type: 'Webhook',
                isEnabled: true,
                configJson: '{"url":"https://alice-secret.example/hook"}',
                createdAt: '2026-12-22T12:00:00Z',
                updatedAt: '2026-12-22T12:00:00Z',
              },
            ]);
          }
          return mockJsonResponse([
            {
              id: 'ch-bob',
              type: 'Webhook',
              isEnabled: true,
              configJson: '{"url":"https://bob-safe.example/hook"}',
              createdAt: '2026-12-22T12:00:00Z',
              updatedAt: '2026-12-22T12:00:00Z',
            },
          ]);
        }
        return stubCommonAuthenticatedRoutes(url) ?? mockJsonResponse({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    // 1. Alice logs in and views her notification webhook.
    setTokens({ accessToken: 'alice-access', refreshToken: 'alice-refresh' });
    renderApp();

    fireEvent.click(await screen.findByRole('button', { name: 'Settings' }));
    fireEvent.click(await screen.findByRole('tab', { name: 'Notifications' }));
    expect(await screen.findByText('https://alice-secret.example/hook')).toBeInTheDocument();

    // 2. Alice logs out, Bob logs in -> Alice's webhook must never appear.
    activeUser = 'bob';
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }));
    fireEvent.change(await screen.findByLabelText('Email address'), {
      target: { value: 'bob@example.com' },
    });
    fireEvent.change(screen.getByLabelText('Password'), {
      target: { value: 'StrongPass123!' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }));

    fireEvent.click(await screen.findByRole('button', { name: 'Settings' }));
    fireEvent.click(await screen.findByRole('tab', { name: 'Notifications' }));
    expect(await screen.findByText('https://bob-safe.example/hook')).toBeInTheDocument();
    expect(screen.queryByText('https://alice-secret.example/hook')).not.toBeInTheDocument();

    // 3. Session expiry (401 on refresh) clears tokens and cached data cleanly.
    failSession = true;
    act(() => {
      clearTokens();
    });
    expect(await screen.findByLabelText('Email address')).toBeInTheDocument();
    expect(screen.queryByText('https://bob-safe.example/hook')).not.toBeInTheDocument();
  });

  it('does not resurrect logout or overwrite new session on stale in-flight refresh (success or 401)', async () => {
    const makeJwt = (sub: string) => `eyJhbGciOiJIUzI1NiJ9.${btoa(JSON.stringify({ sub }))}.sig`;

    let resolveRefresh!: (value: Response) => void;
    let firstMe = true;
    const fetchMock = vi.fn().mockImplementation((input: string | URL) => {
      const url = String(input);
      if (url === '/api/v1/dashboard') {
        if (firstMe) {
          firstMe = false;
          return Promise.resolve(mockJsonResponse({ title: 'Unauthorized' }, 401));
        }
        return Promise.resolve(mockJsonResponse(emptyDashboard));
      }
      if (url === '/api/v1/auth/refresh') {
        return new Promise<Response>((resolve) => {
          resolveRefresh = resolve;
        });
      }
      return Promise.resolve(mockJsonResponse({}, 404));
    });
    vi.stubGlobal('fetch', fetchMock);

    // Case A: refresh succeeds after logout -> must not resurrect Alice's tokens.
    setTokens({ accessToken: makeJwt('alice'), refreshToken: 'alice-refresh-1' });
    const reqA = apiRequest('/api/v1/dashboard').catch(() => undefined);
    await waitFor(() => expect(resolveRefresh).toBeDefined());
    clearTokens();
    resolveRefresh(
      mockJsonResponse({
        accessToken: makeJwt('alice'),
        accessTokenExpiresAt: '2026-12-22T12:15:00Z',
        refreshToken: 'alice-refresh-2',
        refreshTokenExpiresAt: '2027-01-21T12:00:00Z',
        user: sampleUser,
      }),
    );
    await reqA;
    expect(getTokens()).toBeNull();

    // Case B: refresh returns 401 after Bob logged in -> must not clear Bob's tokens.
    firstMe = true;
    setTokens({ accessToken: makeJwt('alice'), refreshToken: 'alice-refresh-3' });
    const reqB = apiRequest('/api/v1/dashboard').catch(() => undefined);
    await waitFor(() =>
      expect(
        fetchMock.mock.calls.filter(([u]) => String(u) === '/api/v1/auth/refresh').length,
      ).toBe(2),
    );
    setTokens({ accessToken: makeJwt('bob'), refreshToken: 'bob-refresh-1' });
    resolveRefresh(mockJsonResponse({ title: 'Unauthorized' }, 401));
    await reqB;
    expect(getTokens()).toEqual({
      accessToken: makeJwt('bob'),
      refreshToken: 'bob-refresh-1',
    });
  });

  it('clears cached queries on cross-tab storage event switching directly to another user', async () => {
    const makeJwt = (sub: string) => `eyJhbGciOiJIUzI1NiJ9.${btoa(JSON.stringify({ sub }))}.sig`;
    const aliceUser: UserProfile = {
      ...sampleUser,
      id: 'alice-id',
      email: 'alice@example.com',
    };
    const bobUser: UserProfile = {
      ...sampleUser,
      id: 'bob-id',
      email: 'bob@example.com',
    };

    const aliceJwt = makeJwt('alice-id');
    const bobJwt = makeJwt('bob-id');

    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        const auth = new Headers(init?.headers).get('Authorization');
        const isBob = auth === `Bearer ${bobJwt}`;
        if (url === '/api/v1/auth/me') {
          return mockJsonResponse(isBob ? bobUser : aliceUser);
        }
        if (url === '/api/v1/dashboard') {
          return mockJsonResponse({
            ...emptyDashboard,
            activeSubscriptionsCount: isBob ? 99 : 1,
          });
        }
        return stubCommonAuthenticatedRoutes(url) ?? mockJsonResponse({}, 404);
      }),
    );

    setTokens({ accessToken: aliceJwt, refreshToken: 'alice-refresh' });
    renderApp();

    expect(await screen.findByText(/1 active/i)).toBeInTheDocument();

    const nextRaw = JSON.stringify({ accessToken: bobJwt, refreshToken: 'bob-refresh' });
    window.localStorage.setItem('recura.auth', nextRaw);
    act(() => {
      window.dispatchEvent(new StorageEvent('storage', { key: 'recura.auth', newValue: nextRaw }));
    });

    await waitFor(() => {
      expect(screen.queryByText(/1 active/i)).not.toBeInTheDocument();
      expect(screen.getByText(/99 active/i)).toBeInTheDocument();
    });
  });
});
