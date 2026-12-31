import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import type { UserProfile } from '../../api/authTypes';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { AnalyticsPage } from './AnalyticsPage';

const TEST_USER: UserProfile = {
  id: 'user-1',
  email: 'user@example.com',
  baseCurrency: 'PLN',
  timezone: 'UTC',
  locale: 'en',
  notifyTimeLocal: '09:00:00',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  isAdmin: false,
};

function mockJson(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as Response;
}

describe('AnalyticsPage', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'jwt', refreshToken: 'refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('renders yearly Recura Wrapped, switches to monthly, and sends report now', async () => {
    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        const method = init?.method ?? 'GET';

        if (url.startsWith('/api/v1/analytics/wrapped/yearly') && method === 'GET') {
          return mockJson({
            year: 2026,
            baseCurrency: 'PLN',
            exchangeRateDate: '2026-12-30',
            missingCurrencies: [],
            totalSpent: 1200,
            previousYearSpent: 1000,
            deltaPercent: 20,
            averageMonthlySpend: 100,
            heaviestPastMonth: '2026-11',
            heaviestPastMonthAmount: 300,
            paymentCount: 12,
            activeSubscriptionCount: 3,
            monthlySpendSeries: Array.from({ length: 12 }, (_, idx) => ({
              month: `2026-${String(idx + 1).padStart(2, '0')}`,
              amount: idx === 10 ? 300 : 100,
              chargeCount: 1,
              isHeaviest: idx === 10,
            })),
            categoryBreakdown: [
              {
                categoryId: 'cat-1',
                categoryName: 'Streaming',
                colorHex: '#047857',
                amount: 1200,
                percentage: 100,
                paymentCount: 12,
              },
            ],
            topPriceIncreases: [
              {
                subscriptionId: 'sub-1',
                subscriptionName: 'Netflix',
                previousAmount: 40,
                currentAmount: 60,
                currency: 'PLN',
                percentChange: 50,
                changedOn: '2026-06-01',
              },
            ],
            cancelledSavingsInYear: 300,
            cancelledAnnualizedSavings: 600,
            cancelledServices: [
              {
                subscriptionId: 'sub-2',
                name: 'Old Cloud',
                savedAmountInPeriod: 300,
                annualizedSavings: 600,
                cancelledOn: '2026-06-15',
              },
            ],
            upcomingYear: 2027,
            heaviestUpcomingMonth: '2027-11',
            heaviestUpcomingMonthAmount: 400,
            upcomingYearHeatmap: Array.from({ length: 12 }, (_, idx) => ({
              month: `2027-${String(idx + 1).padStart(2, '0')}`,
              amount: idx === 10 ? 400 : 80,
              chargeCount: 2,
              isHeaviest: idx === 10,
            })),
            underReviewCount: 1,
            underReviewYearlyPotential: 240,
          });
        }

        if (url.startsWith('/api/v1/analytics/wrapped/monthly') && method === 'GET') {
          return mockJson({
            year: 2026,
            month: 12,
            baseCurrency: 'PLN',
            exchangeRateDate: '2026-12-30',
            missingCurrencies: [],
            totalSpent: 150,
            projectedRemaining: 0,
            previousMonthSpent: 150,
            deltaPercent: 0,
            paymentCount: 2,
            activeSubscriptionCount: 3,
            categoryBreakdown: [],
            priceIncreases: [],
            cancelledSavingsThisMonth: 50,
            cancelledServices: [],
            underReviewCount: 0,
            underReviewMonthlyPotential: 0,
          });
        }

        if (url === '/api/v1/analytics/wrapped/send' && method === 'POST') {
          return mockJson({ sentCount: 1, failedCount: 0 });
        }

        return mockJson({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    const onNavigateUnderReview = vi.fn();
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <I18nextProvider i18n={i18n}>
        <QueryClientProvider client={queryClient}>
          <AnalyticsPage
            user={TEST_USER}
            privacyMode={false}
            onNavigateUnderReview={onNavigateUnderReview}
          />
        </QueryClientProvider>
      </I18nextProvider>,
    );

    expect(await screen.findByText('Netflix')).toBeInTheDocument();
    expect(screen.getByText('Old Cloud')).toBeInTheDocument();
    expect(screen.getByText('Heaviest months ahead (2027)')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Review flagged services' }));
    expect(onNavigateUnderReview).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByRole('button', { name: 'Send report now' }));
    expect(
      await screen.findByText('Summary delivered to 1 channel(s) (0 failed).'),
    ).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Monthly' }));
    expect(
      await screen.findByText('No price increases detected in this period.'),
    ).toBeInTheDocument();
  });

  it('masks all percentages and money values when privacyMode is enabled', async () => {
    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url.startsWith('/api/v1/analytics/wrapped/yearly')) {
        return mockJson({
          year: 2026,
          baseCurrency: 'PLN',
          exchangeRateDate: '2026-12-30',
          missingCurrencies: [],
          totalSpent: 1200,
          previousYearSpent: 1000,
          deltaPercent: 20,
          averageMonthlySpend: 100,
          heaviestPastMonth: '2026-11',
          heaviestPastMonthAmount: 300,
          paymentCount: 12,
          activeSubscriptionCount: 3,
          monthlySpendSeries: [],
          categoryBreakdown: [
            {
              categoryId: 'cat-1',
              categoryName: 'Streaming',
              colorHex: '#047857',
              amount: 1200,
              percentage: 73.5,
              paymentCount: 12,
            },
          ],
          topPriceIncreases: [
            {
              subscriptionId: 'sub-1',
              subscriptionName: 'Netflix',
              previousAmount: 40,
              currentAmount: 60,
              currency: 'PLN',
              percentChange: 42.3,
              changedOn: '2026-06-01',
            },
          ],
          cancelledSavingsInYear: 300,
          cancelledAnnualizedSavings: 600,
          cancelledServices: [],
          upcomingYear: 2027,
          heaviestUpcomingMonth: null,
          heaviestUpcomingMonthAmount: 0,
          upcomingYearHeatmap: [],
          underReviewCount: 0,
          underReviewYearlyPotential: 0,
        });
      }
      return mockJson({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <I18nextProvider i18n={i18n}>
        <QueryClientProvider client={queryClient}>
          <AnalyticsPage user={TEST_USER} privacyMode={true} onNavigateUnderReview={vi.fn()} />
        </QueryClientProvider>
      </I18nextProvider>,
    );

    expect(await screen.findByText('Netflix')).toBeInTheDocument();
    expect(screen.queryByText(/42\.3%/)).not.toBeInTheDocument();
    expect(screen.queryByText(/73\.5%/)).not.toBeInTheDocument();
    expect(screen.getAllByText('••%').length).toBeGreaterThanOrEqual(3);
  });
});
