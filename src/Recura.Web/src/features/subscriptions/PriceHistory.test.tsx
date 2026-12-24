import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import { PriceChangeBadge } from '../../components/PriceChangeBadge';
import i18n from '../../i18n';
import { SubscriptionPriceHistorySection } from './SubscriptionPriceHistorySection';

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

describe('PriceChangeBadge and SubscriptionPriceHistorySection', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'test-token', refreshToken: 'test-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('renders price hike and price drop badges and respects privacy mode', () => {
    const hike = {
      subscriptionId: 'sub-1',
      subscriptionName: 'Netflix',
      previousAmount: 40,
      currentAmount: 50,
      currency: 'PLN',
      percentChange: 25,
      changedOn: '2026-12-01',
    };
    const { rerender } = renderWithProviders(
      <PriceChangeBadge change={hike} privacyMode={false} />,
    );
    expect(screen.getByText('Up 25%')).toBeInTheDocument();

    rerender(
      <I18nextProvider i18n={i18n}>
        <PriceChangeBadge change={hike} privacyMode={true} />
      </I18nextProvider>,
    );
    expect(screen.getByText('Price up')).toBeInTheDocument();
  });

  it('renders lifetime spend, price chart and badge for a subscription', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        mockJson({
          subscriptionId: 'sub-1',
          subscriptionName: 'Netflix',
          baseCurrency: 'PLN',
          lifetimeSpendBase: 90,
          paymentCount: 2,
          skippedOtherBaseCurrencyCount: 0,
          points: [
            { billingDate: '2026-11-01', amountOriginal: 40, currencyOriginal: 'PLN' },
            { billingDate: '2026-12-01', amountOriginal: 50, currencyOriginal: 'PLN' },
          ],
          latestChange: {
            subscriptionId: 'sub-1',
            subscriptionName: 'Netflix',
            previousAmount: 40,
            currentAmount: 50,
            currency: 'PLN',
            percentChange: 25,
            changedOn: '2026-12-01',
          },
        }),
      ),
    );

    renderWithProviders(
      <SubscriptionPriceHistorySection subscriptionId="sub-1" privacyMode={false} />,
    );

    expect(await screen.findByText('Price history')).toBeInTheDocument();
    expect(screen.getByText('2 payments')).toBeInTheDocument();
    expect(screen.getByText('Up 25%')).toBeInTheDocument();
    expect(
      screen.getByRole('img', { name: 'Price history chart across 2 payments' }),
    ).toBeInTheDocument();
  });
});
