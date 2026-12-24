import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { ManageApiTokens } from './ManageApiTokens';

function mockJson(body: unknown, status = 200): Response {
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
        <ManageApiTokens />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

describe('ManageApiTokens', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'jwt-token', refreshToken: 'jwt-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('creates a token, shows plaintext once, lists it, and revokes it', async () => {
    const tokens: Array<Record<string, unknown>> = [];
    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/auth/tokens' && (!init?.method || init.method === 'GET')) {
          return mockJson(tokens);
        }
        if (url === '/api/v1/auth/tokens' && init?.method === 'POST') {
          const created = {
            id: 'tok-1',
            name: 'Home Assistant',
            tokenPrefix: 'rec_12345678',
            scope: 'ReadOnly',
            expiresAt: null,
            lastUsedAt: null,
            createdAt: '2026-12-24T12:00:00Z',
          };
          tokens.push(created);
          return mockJson({ token: created, plaintextToken: 'rec_12345678_full_secret' }, 201);
        }
        if (url === '/api/v1/auth/tokens/tok-1' && init?.method === 'DELETE') {
          tokens.length = 0;
          return mockJson(null, 204);
        }
        return mockJson({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    fireEvent.change(await screen.findByLabelText('Token name'), {
      target: { value: 'Home Assistant' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }));

    const revealed = (await screen.findByLabelText('New API token')) as HTMLInputElement;
    expect(revealed.value).toBe('rec_12345678_full_secret');
    expect(await screen.findByText('Home Assistant')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Revoke Home Assistant' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm revoking Home Assistant' }));
    await waitFor(() => expect(screen.queryByText('Home Assistant')).not.toBeInTheDocument());
  });
});
