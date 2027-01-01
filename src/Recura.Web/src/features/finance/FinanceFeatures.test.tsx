import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import type { UserProfile } from '../../api/authTypes';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { DashboardPage } from '../dashboard/DashboardPage';
import { ManageTaxonomies } from '../settings/ManageTaxonomies';
import { SubscriptionPriceHistorySection } from '../subscriptions/SubscriptionPriceHistorySection';
import { SubscriptionSharesSection } from '../subscriptions/SubscriptionSharesSection';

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

const TEST_USER: UserProfile = {
  id: 'u-1',
  email: 'owner@example.com',
  baseCurrency: 'PLN',
  timezone: 'UTC',
  locale: 'en',
  notifyTimeLocal: '09:00',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  isAdmin: false,
};

describe('Section 1 Finance features (Splits, Budgets, Contracts, Payment Overrides)', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'test-token', refreshToken: 'test-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('renders Dashboard share toggle, monthly budgets, contract deadlines, and marks settlement paid', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/api/v1/dashboard')) {
        return mockJson({
          baseCurrency: 'PLN',
          asOfDate: '2026-06-10',
          exchangeRateDate: '2026-06-10',
          missingCurrencies: [],
          normalizedMonthlyTotal: 100,
          normalizedYearlyTotal: 1200,
          ownerNormalizedMonthlyTotal: 50,
          ownerNormalizedYearlyTotal: 600,
          hasSharedSubscriptions: true,
          pendingSettlementsTotal: 50,
          pendingSettlementsCount: 1,
          currentMonthSpent: 40,
          currentMonthRemaining: 60,
          activeSubscriptionsCount: 1,
          trialSubscriptionsCount: 0,
          categoryBreakdown: [],
          upcoming7Days: [],
          upcoming30Days: [],
          budgetSummary: {
            baseCurrency: 'PLN',
            overallMonthlyLimit: 80,
            overallMonthlySpend: 50,
            overallUtilizationPercent: 62.5,
            isOverallWarning: false,
            isOverallExceeded: false,
            categories: [
              {
                categoryId: 'cat-1',
                categoryName: 'Streaming',
                colorHex: '#10B981',
                monthlyLimit: 40,
                currentMonthlySpend: 50,
                utilizationPercent: 125,
                isWarning: false,
                isExceeded: true,
              },
            ],
          },
          upcomingContractDeadlines: [
            {
              subscriptionId: 'sub-1',
              name: 'Gym Pass',
              icon: null,
              contractEndDate: '2026-07-15',
              cancellationDeadline: '2026-07-01',
              daysUntilDeadline: 21,
              noticePeriodDays: 14,
              autoRenewMonths: 12,
            },
          ],
        });
      }
      if (url.endsWith('/api/v1/price-changes')) {
        return mockJson([]);
      }
      if (url.includes('/api/v1/settlements?unpaidOnly=true')) {
        return mockJson({
          baseCurrency: 'PLN',
          pendingTotalBase: 50,
          pendingCount: 1,
          items: [
            {
              id: 'set-1',
              paymentRecordId: 'pay-1',
              subscriptionId: 'sub-1',
              subscriptionName: 'Netflix Family',
              billingDate: '2026-06-01',
              participantName: 'Anna',
              amountOriginal: 50,
              currencyOriginal: 'PLN',
              amountBase: 50,
              currencyBase: 'PLN',
              isPaid: false,
              paidAt: null,
            },
          ],
        });
      }
      if (url.endsWith('/api/v1/settlements/set-1') && init?.method === 'PATCH') {
        return mockJson({
          id: 'set-1',
          paymentRecordId: 'pay-1',
          subscriptionId: 'sub-1',
          subscriptionName: 'Netflix Family',
          billingDate: '2026-06-01',
          participantName: 'Anna',
          amountOriginal: 50,
          currencyOriginal: 'PLN',
          amountBase: 50,
          currencyBase: 'PLN',
          isPaid: true,
          paidAt: '2026-06-10T12:00:00Z',
        });
      }
      return mockJson({});
    });
    vi.stubGlobal('fetch', fetchMock);

    renderWithProviders(
      <DashboardPage
        user={TEST_USER}
        privacyMode={false}
        onAddSubscription={vi.fn()}
        onAddManual={vi.fn()}
        onNavigateSubscriptions={vi.fn()}
      />,
    );

    expect(await screen.findByText('Monthly budgets')).toBeInTheDocument();
    expect(screen.getByText('Upcoming contract cancellation deadlines')).toBeInTheDocument();
    expect(screen.getByText(/Gym Pass/)).toBeInTheDocument();
    expect(screen.getByText('Pending reimbursements')).toBeInTheDocument();

    // Defaults to "Your share" toggle pressed
    const ownerBtn = screen.getByRole('button', { name: 'Your share' });
    const fullBtn = screen.getByRole('button', { name: 'Full cost' });
    expect(ownerBtn).toHaveAttribute('aria-pressed', 'true');
    fireEvent.click(fullBtn);
    expect(fullBtn).toHaveAttribute('aria-pressed', 'true');

    // 1-click mark paid on Anna's pending settlement
    const paidBtn = await screen.findByRole('button', { name: 'Paid' });
    fireEvent.click(paidBtn);

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/settlements/set-1'),
        expect.objectContaining({ method: 'PATCH' }),
      );
    });
  });

  it('saves overall and per-category monthly budgets in ManageTaxonomies', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/api/v1/categories')) {
        return mockJson([
          {
            id: 'cat-1',
            name: 'Streaming',
            colorHex: '#10B981',
            icon: null,
            updatedAt: '2026-06-01T00:00:00Z',
            monthlyBudgetLimit: 100,
          },
        ]);
      }
      if (url.endsWith('/api/v1/payment-methods')) {
        return mockJson([]);
      }
      if (url.endsWith('/api/v1/budgets') && (!init?.method || init.method === 'GET')) {
        return mockJson({
          baseCurrency: 'PLN',
          overallMonthlyLimit: 300,
          overallMonthlySpend: 120,
          overallUtilizationPercent: 40,
          isOverallWarning: false,
          isOverallExceeded: false,
          categories: [
            {
              categoryId: 'cat-1',
              categoryName: 'Streaming',
              colorHex: '#10B981',
              monthlyLimit: 100,
              currentMonthlySpend: 60,
              utilizationPercent: 60,
              isWarning: false,
              isExceeded: false,
            },
          ],
        });
      }
      if (url.endsWith('/api/v1/budgets') && init?.method === 'PUT') {
        return mockJson({
          baseCurrency: 'PLN',
          overallMonthlyLimit: 250,
          overallMonthlySpend: 120,
          overallUtilizationPercent: 48,
          isOverallWarning: false,
          isOverallExceeded: false,
          categories: [],
        });
      }
      return mockJson({});
    });
    vi.stubGlobal('fetch', fetchMock);

    renderWithProviders(<ManageTaxonomies />);

    const overallInput = await screen.findByLabelText(/Overall monthly limit/i);
    await waitFor(() => expect(overallInput).toHaveValue(300));
    fireEvent.change(overallInput, { target: { value: '250' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save budgets' }));

    expect(await screen.findByText('Monthly budgets saved.')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining('/api/v1/budgets'),
      expect.objectContaining({ method: 'PUT' }),
    );
  });

  it('adds participant in SubscriptionSharesSection and saves split', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/api/v1/subscriptions/sub-1/shares') && init?.method === 'PUT') {
        return mockJson({
          subscriptionId: 'sub-1',
          fullAmountOriginal: 80,
          ownerAmountOriginal: 40,
          currency: 'PLN',
          shares: [
            {
              id: 'sh-1',
              participantName: 'Kasia',
              participantEmail: null,
              linkedUserId: null,
              splitType: 'Equal',
              splitValue: 0,
              isActive: true,
              calculatedAmountOriginal: 40,
            },
          ],
        });
      }
      return mockJson({
        subscriptionId: 'sub-1',
        fullAmountOriginal: 80,
        ownerAmountOriginal: 80,
        currency: 'PLN',
        shares: [],
      });
    });
    vi.stubGlobal('fetch', fetchMock);

    renderWithProviders(
      <SubscriptionSharesSection
        subscriptionId="sub-1"
        fullAmount={80}
        currency="PLN"
        privacyMode={false}
      />,
    );

    await screen.findByText(/Not shared yet/i);
    fireEvent.click(screen.getByRole('button', { name: 'Add person' }));
    fireEvent.change(screen.getByPlaceholderText('e.g. Anna'), { target: { value: 'Kasia' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));

    expect(await screen.findByText('Cost split saved.')).toBeInTheDocument();
  });

  it('adds manual payment and overrides/refunds an existing payment record', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.includes('/price-history')) {
        return mockJson({
          subscriptionId: 'sub-1',
          subscriptionName: 'Netflix',
          baseCurrency: 'PLN',
          lifetimeSpendBase: 80,
          paymentCount: 1,
          skippedOtherBaseCurrencyCount: 0,
          points: [{ billingDate: '2026-06-01', amountOriginal: 80, currencyOriginal: 'PLN' }],
          latestChange: null,
        });
      }
      if (url.includes('/api/v1/payment-records?subscriptionId=')) {
        return mockJson([
          {
            id: 'pay-1',
            subscriptionId: 'sub-1',
            subscriptionName: 'Netflix',
            billingDate: '2026-06-01',
            amountOriginal: 80,
            currencyOriginal: 'PLN',
            exchangeRateUsed: 1,
            amountBase: 80,
            currencyBase: 'PLN',
            createdAt: '2026-06-01T00:00:00Z',
            isManualOverride: false,
            isManualEntry: true,
            isRefunded: false,
            refundedAmountBase: null,
            netAmountBase: 80,
            notes: null,
            settlements: [],
          },
        ]);
      }
      if (url.endsWith('/api/v1/payment-records') && init?.method === 'POST') {
        return mockJson({ id: 'pay-2' }, 201);
      }
      if (url.endsWith('/api/v1/payment-records/pay-1') && init?.method === 'PUT') {
        return mockJson({ id: 'pay-1', isManualOverride: true, isRefunded: true });
      }
      return mockJson({});
    });
    vi.stubGlobal('fetch', fetchMock);

    renderWithProviders(
      <SubscriptionPriceHistorySection
        subscriptionId="sub-1"
        subscriptionCurrency="PLN"
        baseCurrency="PLN"
        defaultAmount={80}
        privacyMode={false}
      />,
    );

    // Add historical payment
    fireEvent.click(await screen.findByRole('button', { name: 'Add payment' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/payment-records'),
        expect.objectContaining({ method: 'POST' }),
      );
    });

    // Edit existing payment record & mark refunded
    const editBtn = await screen.findByRole('button', { name: /Edit payment on/i });
    fireEvent.click(editBtn);
    fireEvent.click(screen.getByLabelText('Refunded'));
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/payment-records/pay-1'),
        expect.objectContaining({ method: 'PUT' }),
      );
    });
  });

  it('optimistically hides settlement on mark paid and rolls back when server returns 500', async () => {
    let rejectOrResolvePatch!: (value: Response) => void;
    const patchPromise = new Promise<Response>((resolve) => {
      rejectOrResolvePatch = resolve;
    });

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input);
      if (url.endsWith('/api/v1/dashboard')) {
        return mockJson({
          baseCurrency: 'PLN',
          asOfDate: '2026-06-10',
          exchangeRateDate: '2026-06-10',
          missingCurrencies: [],
          normalizedMonthlyTotal: 100,
          normalizedYearlyTotal: 1200,
          ownerNormalizedMonthlyTotal: 50,
          ownerNormalizedYearlyTotal: 600,
          hasSharedSubscriptions: true,
          pendingSettlementsTotal: 50,
          pendingSettlementsCount: 1,
          currentMonthSpent: 40,
          currentMonthRemaining: 60,
          activeSubscriptionsCount: 1,
          trialSubscriptionsCount: 0,
          categoryBreakdown: [],
          upcoming7Days: [],
          upcoming30Days: [],
        });
      }
      if (url.endsWith('/api/v1/price-changes')) {
        return mockJson([]);
      }
      if (url.includes('/api/v1/settlements?unpaidOnly=true')) {
        return mockJson({
          baseCurrency: 'PLN',
          pendingTotalBase: 50,
          pendingCount: 1,
          items: [
            {
              id: 'set-1',
              paymentRecordId: 'pay-1',
              subscriptionId: 'sub-1',
              subscriptionName: 'Netflix Family',
              billingDate: '2026-06-01',
              participantName: 'Anna',
              amountOriginal: 50,
              currencyOriginal: 'PLN',
              amountBase: 50,
              currencyBase: 'PLN',
              isPaid: false,
              paidAt: null,
            },
          ],
        });
      }
      if (url.endsWith('/api/v1/settlements/set-1') && init?.method === 'PATCH') {
        return patchPromise;
      }
      return mockJson({});
    });
    vi.stubGlobal('fetch', fetchMock);

    renderWithProviders(
      <DashboardPage
        user={TEST_USER}
        privacyMode={false}
        onAddSubscription={vi.fn()}
        onAddManual={vi.fn()}
        onNavigateSubscriptions={vi.fn()}
      />,
    );

    const paidBtn = await screen.findByRole('button', { name: 'Paid' });
    fireEvent.click(paidBtn);

    // Immediately hidden before PATCH resolves.
    await waitFor(() => {
      expect(screen.queryByText('Pending reimbursements')).not.toBeInTheDocument();
    });

    // Server failure rolls back both dashboard count and settlement item.
    rejectOrResolvePatch(mockJson({ title: 'Server error' }, 500));

    expect(await screen.findByText('Pending reimbursements')).toBeInTheDocument();
    expect(await screen.findByText('Anna')).toBeInTheDocument();
  });
});
