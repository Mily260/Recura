import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import i18n from '../../i18n';
import { ManageNotifications } from './ManageNotifications';

function mockJsonResponse(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as Response;
}

function renderComponent() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ManageNotifications />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

describe('ManageNotifications', () => {
  beforeEach(async () => {
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders channels and logs, adds webhook, and triggers test send', async () => {
    const channels = [
      {
        id: 'ch-email',
        type: 'Email',
        isEnabled: true,
        configJson: '{"email":null}',
        createdAt: '2026-12-22T12:00:00Z',
        updatedAt: '2026-12-22T12:00:00Z',
      },
    ];

    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/notifications/config') {
          return mockJsonResponse({
            smtpConfigured: true,
            webPushConfigured: false,
            webPushPublicKey: null,
            allowLanHttpWebhooks: true,
          });
        }
        if (url === '/api/v1/notifications/channels' && (!init?.method || init.method === 'GET')) {
          return mockJsonResponse(channels);
        }
        if (url === '/api/v1/notifications/channels' && init?.method === 'POST') {
          const body = JSON.parse(String(init.body)) as { type: string; configJson: string };
          const created = {
            id: 'ch-webhook',
            type: body.type,
            isEnabled: true,
            configJson: body.configJson,
            createdAt: '2026-12-22T12:05:00Z',
            updatedAt: '2026-12-22T12:05:00Z',
          };
          channels.push(created);
          return mockJsonResponse(created, 201);
        }
        if (url === '/api/v1/notifications/channels/ch-email/test' && init?.method === 'POST') {
          return mockJsonResponse({ success: true, errorMessage: null });
        }
        if (url === '/api/v1/notifications/logs') {
          return mockJsonResponse([
            {
              id: 'log-1',
              subscriptionId: 'sub-1',
              paymentMethodId: null,
              channelType: 'Email',
              targetDate: '2026-12-25',
              notificationKind: 'Renewal',
              sentAt: '2026-12-22T09:00:00Z',
              status: 'Sent',
              errorMessage: null,
            },
          ]);
        }
        return mockJsonResponse({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    expect(
      await screen.findByText('Mail server (SMTP) is configured and ready.'),
    ).toBeInTheDocument();
    expect(await screen.findByText('Dec 25, 2026')).toBeInTheDocument();
    expect(
      screen.getByText(/plain HTTP is allowed for private LAN addresses only/i),
    ).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Preset'), {
      target: { value: 'Ntfy' },
    });
    fireEvent.change(screen.getByLabelText('Webhook URL'), {
      target: { value: 'https://ntfy.example.com/recura' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Add webhook' }));

    expect(await screen.findByText('https://ntfy.example.com/recura')).toBeInTheDocument();

    const testButtons = screen.getAllByRole('button', { name: 'Send test' });
    fireEvent.click(testButtons[0]);

    expect(await screen.findByText('Test notification sent.')).toBeInTheDocument();
  });
});
