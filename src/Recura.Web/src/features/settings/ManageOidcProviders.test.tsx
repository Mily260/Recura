import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { ManageOidcProviders } from './ManageOidcProviders';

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
        <ManageOidcProviders />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

describe('ManageOidcProviders', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'admin-jwt', refreshToken: 'admin-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('creates and deletes an OIDC provider', async () => {
    const providers: Array<Record<string, unknown>> = [];
    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/admin/oidc/providers' && (!init?.method || init.method === 'GET')) {
          return mockJson(providers);
        }
        if (url === '/api/v1/admin/oidc/providers' && init?.method === 'POST') {
          const created = {
            id: 'prov-1',
            slug: 'authentik',
            displayName: 'Authentik',
            issuer: 'https://auth.example.com/application/o/recura',
            clientId: 'recura-client',
            hasClientSecret: true,
            scopes: 'openid profile email',
            isEnabled: true,
            autoRegister: true,
            createdAt: '2026-12-24T12:00:00Z',
            updatedAt: '2026-12-24T12:00:00Z',
          };
          providers.push(created);
          return mockJson(created, 201);
        }
        if (url === '/api/v1/admin/oidc/providers/prov-1' && init?.method === 'DELETE') {
          providers.length = 0;
          return mockJson(null, 204);
        }
        return mockJson({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    fireEvent.change(await screen.findByLabelText('Display name'), {
      target: { value: 'Authentik' },
    });
    fireEvent.change(screen.getByLabelText('Slug'), {
      target: { value: 'authentik' },
    });
    fireEvent.change(screen.getByLabelText('Issuer URL'), {
      target: { value: 'https://auth.example.com/application/o/recura' },
    });
    fireEvent.change(screen.getByLabelText('Client ID'), {
      target: { value: 'recura-client' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Add provider' }));

    expect(await screen.findByText('Authentik')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Delete Authentik' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm deleting Authentik' }));
    await waitFor(() => expect(screen.queryByText('Authentik')).not.toBeInTheDocument());
  });
});
