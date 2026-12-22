import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import { clearTokens } from './api/tokenStorage';
import App from './App';
import i18n from './i18n';

describe('App', () => {
  beforeEach(async () => {
    clearTokens();
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('renders Recura sign-in screen when unauthenticated', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        status: 200,
        json: async () => ({ allowRegistration: true }),
      }),
    );

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <I18nextProvider i18n={i18n}>
        <QueryClientProvider client={queryClient}>
          <App />
        </QueryClientProvider>
      </I18nextProvider>,
    );

    expect(screen.getByRole('heading', { name: 'Recura' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Sign in to Recura' })).toBeInTheDocument();
  });
});
