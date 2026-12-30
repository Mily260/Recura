import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import type { UserProfile } from '../../api/authTypes';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { ManageAdminPanel } from './ManageAdminPanel';

const ADMIN_USER: UserProfile = {
  id: 'admin-1',
  email: 'admin@example.com',
  baseCurrency: 'PLN',
  timezone: 'Europe/Warsaw',
  locale: 'en',
  notifyTimeLocal: '09:00:00',
  createdAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-01T10:00:00Z',
  isAdmin: true,
};

function mockJson(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as Response;
}

function renderPanel() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ManageAdminPanel user={ADMIN_USER} isActive={true} />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

describe('ManageAdminPanel', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'admin-jwt', refreshToken: 'admin-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('lists users, creates a user, revokes sessions with PAT option, triggers a worker, and purges failed logs', async () => {
    const users = [
      {
        id: 'admin-1',
        email: 'admin@example.com',
        isAdmin: true,
        isConfiguredAdmin: true,
        hasPassword: true,
        oidcProviders: [],
        baseCurrency: 'PLN',
        timezone: 'Europe/Warsaw',
        locale: 'en',
        createdAt: '2026-12-01T10:00:00Z',
        updatedAt: '2026-12-01T10:00:00Z',
        activeSubscriptionCount: 4,
        enabledNotificationChannelCount: 1,
        activeSessionCount: 1,
        activeApiTokenCount: 0,
      },
      {
        id: 'user-2',
        email: 'bob@example.com',
        isAdmin: false,
        isConfiguredAdmin: false,
        hasPassword: true,
        oidcProviders: ['Authentik'],
        baseCurrency: 'EUR',
        timezone: 'UTC',
        locale: 'en',
        createdAt: '2026-12-10T10:00:00Z',
        updatedAt: '2026-12-10T10:00:00Z',
        activeSubscriptionCount: 2,
        enabledNotificationChannelCount: 1,
        activeSessionCount: 2,
        activeApiTokenCount: 1,
      },
    ];

    const workers = [
      {
        name: 'exchange-rate-sync',
        isEnabled: true,
        intervalMinutes: 720,
        isRunning: false,
        lastRun: null,
        recentRuns: [],
      },
      {
        name: 'billing-cycle',
        isEnabled: true,
        intervalMinutes: 60,
        isRunning: false,
        lastRun: null,
        recentRuns: [],
      },
      {
        name: 'notification',
        isEnabled: true,
        intervalMinutes: 15,
        isRunning: false,
        lastRun: null,
        recentRuns: [],
      },
    ];

    let logs = [
      {
        id: 'log-1',
        userId: 'user-2',
        userEmail: 'bob@example.com',
        subscriptionId: 'sub-1',
        subscriptionName: 'Spotify',
        paymentMethodId: null,
        paymentMethodName: null,
        channelType: 'Webhook',
        notificationKind: 'Renewal',
        targetDate: '2026-12-30',
        sentAt: '2026-12-30T09:00:00Z',
        status: 'Failed',
        errorMessage: 'HTTP 502 Bad Gateway',
      },
    ];

    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        const method = init?.method ?? 'GET';

        if (url === '/api/v1/admin/users' && method === 'GET') {
          return mockJson({ users, emailInviteAvailable: false });
        }
        if (url === '/api/v1/admin/users' && method === 'POST') {
          const created = {
            id: 'user-3',
            email: 'carol@example.com',
            isAdmin: false,
            isConfiguredAdmin: false,
            hasPassword: true,
            oidcProviders: [],
            baseCurrency: 'PLN',
            timezone: 'UTC',
            locale: 'en',
            createdAt: '2026-12-30T10:00:00Z',
            updatedAt: '2026-12-30T10:00:00Z',
            activeSubscriptionCount: 0,
            enabledNotificationChannelCount: 0,
            activeSessionCount: 0,
            activeApiTokenCount: 0,
          };
          users.push(created);
          return mockJson({ user: created, inviteEmailSent: false }, 201);
        }
        if (url === '/api/v1/admin/users/user-2/revoke-sessions' && method === 'POST') {
          const body = JSON.parse(String(init?.body ?? '{}')) as { includeApiTokens?: boolean };
          return mockJson({
            revokedRefreshTokens: 2,
            revokedApiTokens: body.includeApiTokens ? 1 : 0,
          });
        }
        if (url === '/api/v1/admin/workers' && method === 'GET') {
          return mockJson({ workers });
        }
        if (url === '/api/v1/admin/workers/billing-cycle/run' && method === 'POST') {
          return mockJson({
            id: 'run-1',
            workerName: 'billing-cycle',
            triggerSource: 'Manual',
            status: 'Succeeded',
            startedAt: '2026-12-30T12:00:00Z',
            completedAt: '2026-12-30T12:00:01Z',
            durationMs: 42,
            summary: {
              paymentsRecorded: 3,
              trialsConverted: 1,
              subscriptionsSkippedForMissingRate: 0,
            },
            errorMessage: null,
            triggeredByEmail: 'admin@example.com',
          });
        }
        if (url.startsWith('/api/v1/admin/notifications/logs') && method === 'GET') {
          return mockJson({
            items: logs,
            totalCount: logs.length,
            failedCount: logs.length,
            page: 1,
            pageSize: 25,
          });
        }
        if (url.startsWith('/api/v1/admin/notifications/logs/failed') && method === 'DELETE') {
          const deletedCount = logs.length;
          logs = [];
          return mockJson({ deletedCount, olderThanDays: 30 });
        }
        if (url === '/api/v1/admin/oidc/providers' && method === 'GET') {
          return mockJson([]);
        }
        return mockJson({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderPanel();

    // 1. Users list loads and self-delete is disabled
    expect(await screen.findByText('bob@example.com')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Delete account admin@example.com' })).toBeDisabled();

    // 2. Create user with manual password fallback
    fireEvent.change(screen.getByLabelText('Email address'), {
      target: { value: 'carol@example.com' },
    });
    fireEvent.change(screen.getByLabelText('Initial password'), {
      target: { value: 'StrongPass123!' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Create user' }));
    expect(await screen.findByText('Created account for carol@example.com.')).toBeInTheDocument();

    // 3. Revoke sessions dialog with PAT checkbox
    fireEvent.click(screen.getByRole('button', { name: 'Revoke sessions for bob@example.com' }));
    fireEvent.click(screen.getByLabelText(/Also revoke Personal Access Tokens/i));
    fireEvent.click(screen.getByRole('button', { name: 'Revoke sessions' }));
    expect(
      await screen.findByText('Revoked 2 session(s) and 1 PAT(s) for bob@example.com.'),
    ).toBeInTheDocument();

    // 4. Switch to Workers sub-tab and trigger Billing cycle worker
    fireEvent.click(screen.getByRole('tab', { name: 'Background workers' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Run Billing cycle processor now' }));
    expect(await screen.findByText(/Payments recorded: 3/)).toBeInTheDocument();

    // 5. Switch to Notification logs sub-tab and purge failed logs
    fireEvent.click(screen.getByRole('tab', { name: 'Notification logs' }));
    expect(await screen.findByText('HTTP 502 Bad Gateway')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Purge failed > 30d' }));
    fireEvent.click(screen.getByRole('button', { name: 'Purge old failures' }));
    await waitFor(() =>
      expect(screen.getByText('Removed 1 failed log(s) older than 30 days.')).toBeInTheDocument(),
    );
  });
});
