import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import App from './App';
import i18n from './i18n';

describe('App', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders Recura heading and online status when health endpoint succeeds', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        json: async () => ({
          status: 'healthy',
          service: 'recura-api',
          timestampUtc: '2026-12-22T00:00:00Z',
        }),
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
    expect(await screen.findByText('Online')).toBeInTheDocument();
  });
});
