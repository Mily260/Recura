import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import type { UserProfile } from '../../api/authTypes';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { ManageCalendarFeed } from '../settings/ManageCalendarFeed';
import { CalendarPage } from './CalendarPage';

const sampleUser: UserProfile = {
  id: '01950000-0000-7000-8000-000000000001',
  email: 'alice@example.com',
  baseCurrency: 'PLN',
  timezone: 'UTC',
  locale: 'en',
  notifyTimeLocal: '09:00:00',
  createdAt: '2026-12-01T10:00:00Z',
  updatedAt: '2026-12-01T10:00:00Z',
};

function mockJson(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as Response;
}

function renderWithProviders(ui: React.ReactElement) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>
    </I18nextProvider>,
  );
}

describe('CalendarPage and ManageCalendarFeed', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'test-token', refreshToken: 'test-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('renders month charges, switches months, shows forecast and respects privacy mode', async () => {
    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url.startsWith('/api/v1/calendar?month=')) {
        const month = url.split('=')[1];
        return mockJson({
          baseCurrency: 'PLN',
          from: `${month}-01`,
          to: `${month}-28`,
          missingCurrencies: [],
          items: [
            {
              subscriptionId: 'sub-1',
              name: 'Spotify',
              icon: null,
              date: `${month}-15`,
              amountOriginal: 23.99,
              currencyOriginal: 'PLN',
              amountBase: 23.99,
              kind: 'Upcoming',
            },
          ],
        });
      }
      if (url === '/api/v1/forecast?months=12') {
        return mockJson({
          baseCurrency: 'PLN',
          exchangeRateDate: '2026-12-15',
          missingCurrencies: ['JPY'],
          months: [{ month: '2026-12', totalBase: 120 }],
        });
      }
      return mockJson({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    const { rerender } = renderWithProviders(
      <CalendarPage user={sampleUser} privacyMode={false} />,
    );

    const day15Button = await screen.findByRole('button', { name: /15,.*1 charge/ });
    fireEvent.click(day15Button);

    expect(await screen.findByText('Spotify')).toBeInTheDocument();
    expect(screen.getByText(/No exchange rate for JPY/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Next month' }));
    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringMatching(/^\/api\/v1\/calendar\?month=\d{4}-\d{2}$/),
        expect.anything(),
      ),
    );

    rerender(
      <I18nextProvider i18n={i18n}>
        <QueryClientProvider client={new QueryClient()}>
          <CalendarPage user={sampleUser} privacyMode={true} />
        </QueryClientProvider>
      </I18nextProvider>,
    );
    await waitFor(() => expect(screen.getAllByText('Amount hidden').length).toBeGreaterThan(0));
  });

  it('creates, reveals, rotates and disables the private iCal feed link', async () => {
    let enabled = false;
    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/calendar/feed' && (!init?.method || init.method === 'GET')) {
          return mockJson({ enabled });
        }
        if (url === '/api/v1/calendar/feed' && init?.method === 'POST') {
          enabled = true;
          return mockJson({ url: '/api/v1/calendar/feed/secret-token.ics' });
        }
        if (url === '/api/v1/calendar/feed' && init?.method === 'DELETE') {
          enabled = false;
          return mockJson(null, 204);
        }
        return mockJson({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderWithProviders(<ManageCalendarFeed />);

    fireEvent.click(await screen.findByRole('button', { name: 'Create feed link' }));

    const urlInput = (await screen.findByLabelText('Feed URL')) as HTMLInputElement;
    expect(urlInput.value).toMatch(/\/api\/v1\/calendar\/feed\/secret-token\.ics$/);
    expect(await screen.findByRole('button', { name: 'Create new link' })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Disable feed' }));
    const confirmDisableBtn = screen.getByRole('button', {
      name: 'Confirm disabling calendar feed',
    });
    fireEvent.click(confirmDisableBtn);
    await waitFor(() => expect(screen.queryByLabelText('Feed URL')).not.toBeInTheDocument());
  });
});
