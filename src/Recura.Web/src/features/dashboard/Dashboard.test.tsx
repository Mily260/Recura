import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import type { UserProfile } from '../../api/authTypes';
import type {
  CatalogService,
  Category,
  DashboardResponse,
  PaymentMethod,
  Subscription,
  SubscriptionRequest,
} from '../../api/coreTypes';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import App from '../../App';
import i18n from '../../i18n';

function renderApp() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <App />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

function mockJsonResponse(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
  } as Response;
}

const sampleUser: UserProfile = {
  id: '01950000-0000-7000-8000-000000000001',
  email: 'alice@example.com',
  baseCurrency: 'PLN',
  timezone: 'Europe/Warsaw',
  locale: 'en',
  notifyTimeLocal: '09:00:00',
  createdAt: '2026-12-22T12:00:00Z',
  updatedAt: '2026-12-22T12:00:00Z',
};

const sampleCategories: Category[] = [
  {
    id: 'cat-streaming',
    name: 'Streaming',
    colorHex: '#00D2FF',
    icon: 'tv',
    updatedAt: '2026-12-22T12:00:00Z',
  },
  {
    id: 'cat-cloud',
    name: 'Software & Cloud',
    colorHex: '#6366F1',
    icon: 'cloud',
    updatedAt: '2026-12-22T12:00:00Z',
  },
];

const samplePaymentMethods: PaymentMethod[] = [
  {
    id: 'pm-card',
    name: 'Revolut virtual',
    type: 'Card',
    expiryMonth: 9,
    expiryYear: 2028,
    updatedAt: '2026-12-22T12:00:00Z',
  },
];

const sampleSubscriptions: Subscription[] = [
  {
    id: 'sub-netflix',
    name: 'Netflix',
    notes: 'Standard',
    icon: 'netflix.svg',
    catalogSlug: 'netflix',
    categoryId: 'cat-streaming',
    categoryName: 'Streaming',
    categoryColorHex: '#00D2FF',
    paymentMethodId: 'pm-card',
    paymentMethodName: 'Revolut virtual',
    status: 'Active',
    amount: 49.0,
    currency: 'PLN',
    intervalUnit: 'Month',
    intervalCount: 1,
    billingAnchorDate: '2026-12-25',
    nextBillingDate: '2026-12-25',
    trialEndDate: null,
    notifyDaysBefore: 3,
    cancelUrl: 'https://www.netflix.com/cancelplan',
    createdAt: '2026-12-01T12:00:00Z',
    updatedAt: '2026-12-01T12:00:00Z',
  },
  {
    id: 'sub-hetzner',
    name: 'Hetzner Cloud',
    notes: 'VPS trial',
    icon: 'hetzner.svg',
    catalogSlug: 'hetzner',
    categoryId: 'cat-cloud',
    categoryName: 'Software & Cloud',
    categoryColorHex: '#6366F1',
    paymentMethodId: null,
    paymentMethodName: null,
    status: 'Trial',
    amount: 4.51,
    currency: 'EUR',
    intervalUnit: 'Month',
    intervalCount: 1,
    billingAnchorDate: '2026-12-22',
    nextBillingDate: '2027-01-22',
    trialEndDate: '2027-01-05',
    notifyDaysBefore: 2,
    cancelUrl: null,
    createdAt: '2026-12-22T12:00:00Z',
    updatedAt: '2026-12-22T12:00:00Z',
  },
];

const sampleDashboard: DashboardResponse = {
  baseCurrency: 'PLN',
  asOfDate: '2026-12-22',
  exchangeRateDate: '2026-12-22',
  missingCurrencies: ['CHF'],
  normalizedMonthlyTotal: 49.0,
  normalizedYearlyTotal: 588.0,
  currentMonthSpent: 0.0,
  currentMonthRemaining: 49.0,
  activeSubscriptionsCount: 1,
  trialSubscriptionsCount: 1,
  categoryBreakdown: [
    {
      categoryId: 'cat-streaming',
      categoryName: 'Streaming',
      colorHex: '#00D2FF',
      monthlyAmount: 49.0,
      yearlyAmount: 588.0,
      percentage: 100,
      subscriptionCount: 1,
    },
  ],
  upcoming7Days: [
    {
      subscriptionId: 'sub-netflix',
      name: 'Netflix',
      icon: 'netflix.svg',
      status: 'Active',
      dueDate: '2026-12-25',
      daysUntilDue: 3,
      amountOriginal: 49.0,
      currencyOriginal: 'PLN',
      amountBase: 49.0,
      isTrialEnding: false,
    },
  ],
  upcoming30Days: [
    {
      subscriptionId: 'sub-netflix',
      name: 'Netflix',
      icon: 'netflix.svg',
      status: 'Active',
      dueDate: '2026-12-25',
      daysUntilDue: 3,
      amountOriginal: 49.0,
      currencyOriginal: 'PLN',
      amountBase: 49.0,
      isTrialEnding: false,
    },
    {
      subscriptionId: 'sub-hetzner',
      name: 'Hetzner Cloud',
      icon: 'hetzner.svg',
      status: 'Trial',
      dueDate: '2027-01-05',
      daysUntilDue: 14,
      amountOriginal: 4.51,
      currencyOriginal: 'EUR',
      amountBase: 19.39,
      isTrialEnding: true,
    },
  ],
};

const sampleCatalog: CatalogService[] = [
  {
    slug: 'spotify',
    name: 'Spotify',
    aliases: ['Spotify Music'],
    category: 'Streaming',
    icon: 'spotify.svg',
    websiteUrl: 'https://www.spotify.com',
    cancelUrl: 'https://www.spotify.com/account/subscription/',
    defaultCurrency: 'PLN',
    plans: [
      { name: 'Individual', price: 23.99, intervalUnit: 'Month', intervalCount: 1 },
      { name: 'Duo', price: 30.99, intervalUnit: 'Month', intervalCount: 1 },
    ],
  },
  {
    slug: 'notion',
    name: 'Notion',
    aliases: [],
    category: 'Software & Cloud',
    icon: 'notion.svg',
    websiteUrl: 'https://www.notion.so',
    cancelUrl: 'https://www.notion.so/my-account',
    defaultCurrency: 'USD',
    plans: [{ name: 'Plus', price: 10, intervalUnit: 'Month', intervalCount: 1 }],
  },
];

describe('Dashboard & Subscriptions', () => {
  beforeEach(async () => {
    clearTokens();
    window.localStorage.clear();
    window.history.replaceState(null, '', '/');
    setTokens({ accessToken: 'valid-access', refreshToken: 'valid-refresh' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('renders KPIs, category chart, upcoming 7d/30d switcher, subscriptions, and privacy mode', async () => {
    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url === '/api/v1/auth/me') {
        return mockJsonResponse(sampleUser);
      }
      if (url === '/api/v1/dashboard') {
        return mockJsonResponse(sampleDashboard);
      }
      if (url === '/api/v1/categories') {
        return mockJsonResponse(sampleCategories);
      }
      if (url === '/api/v1/payment-methods') {
        return mockJsonResponse(samplePaymentMethods);
      }
      if (url.startsWith('/api/v1/subscriptions')) {
        const parsed = new URL(url, 'http://localhost');
        const status = parsed.searchParams.get('status');
        const filtered = status
          ? sampleSubscriptions.filter((s) => s.status === status)
          : sampleSubscriptions;
        return mockJsonResponse(filtered);
      }
      return mockJsonResponse({}, 404);
    });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    expect(await screen.findByRole('heading', { name: 'Overview' })).toBeInTheDocument();
    expect(await screen.findByText('Estimated monthly cost')).toBeInTheDocument();
    expect(screen.getByText('Estimated yearly cost')).toBeInTheDocument();
    expect(screen.getByText(/Spent this month/)).toBeInTheDocument();
    expect(screen.getByText(/Remaining this month/)).toBeInTheDocument();
    expect(screen.getByText(/Missing exchange rates for: CHF/)).toBeInTheDocument();

    const categoryList = screen.getByRole('list', {
      name: 'Monthly spending share by category',
    });
    expect(categoryList).toBeInTheDocument();

    const upcomingSection = screen.getByRole('region', { name: 'Upcoming payments' });
    expect(within(upcomingSection).getByText('Netflix')).toBeInTheDocument();
    expect(within(upcomingSection).queryByText('Hetzner Cloud')).not.toBeInTheDocument();

    fireEvent.click(within(upcomingSection).getByRole('button', { name: '30 days' }));
    expect(within(upcomingSection).getByText('Hetzner Cloud')).toBeInTheDocument();
    expect(within(upcomingSection).getByText('Trial ending')).toBeInTheDocument();

    const privacyButton = screen.getByRole('button', { name: 'Hide amounts' });
    expect(privacyButton).toHaveAttribute('aria-pressed', 'false');
    fireEvent.click(privacyButton);
    expect(screen.getByRole('button', { name: 'Show amounts' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    expect(window.localStorage.getItem('recura.privacyMode')).toBe('true');
    expect(screen.getAllByText('Amount hidden').length).toBeGreaterThan(0);
    // True privacy mode: real currency amounts must not remain in the DOM while masked.
    expect(screen.queryByText(/49\.00/)).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Subscriptions' }));
    expect(await screen.findByRole('heading', { name: 'Subscriptions' })).toBeInTheDocument();

    const subsSection = screen.getByRole('region', { name: 'Subscriptions' });
    expect(await within(subsSection).findByText('Netflix')).toBeInTheDocument();
    fireEvent.click(within(subsSection).getByRole('button', { name: 'Trial' }));
    expect(await within(subsSection).findByText('Hetzner Cloud')).toBeInTheDocument();
    await waitFor(() => {
      expect(within(subsSection).queryByText('Netflix')).not.toBeInTheDocument();
    });
  });

  it('opens Add subscription modal, searches catalog, prefills plan, and submits new subscription', async () => {
    let submittedPayload: SubscriptionRequest | null = null;

    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/auth/me') {
          return mockJsonResponse(sampleUser);
        }
        if (url === '/api/v1/dashboard') {
          return mockJsonResponse(sampleDashboard);
        }
        if (url === '/api/v1/categories') {
          return mockJsonResponse(sampleCategories);
        }
        if (url === '/api/v1/payment-methods') {
          return mockJsonResponse(samplePaymentMethods);
        }
        if (url === '/api/v1/subscriptions' && init?.method === 'POST') {
          submittedPayload = JSON.parse(String(init.body)) as SubscriptionRequest;
          return mockJsonResponse(
            {
              ...sampleSubscriptions[0],
              id: 'sub-spotify',
              name: submittedPayload.name,
              amount: submittedPayload.amount,
              currency: submittedPayload.currency,
              catalogSlug: submittedPayload.catalogSlug ?? null,
              icon: submittedPayload.icon ?? null,
              categoryId: submittedPayload.categoryId ?? null,
            },
            201,
          );
        }
        if (url.startsWith('/api/v1/subscriptions')) {
          return mockJsonResponse(sampleSubscriptions);
        }
        if (url.startsWith('/api/v1/catalog')) {
          const parsed = new URL(url, 'http://localhost');
          const q = (parsed.searchParams.get('q') ?? '').toLowerCase();
          const filtered = q
            ? sampleCatalog.filter((service) => service.name.toLowerCase().includes(q))
            : sampleCatalog;
          return mockJsonResponse(filtered);
        }
        return mockJsonResponse({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    const addButton = await screen.findByRole('button', { name: 'Add subscription' });
    fireEvent.click(addButton);

    await waitFor(() => {
      expect(document.querySelector('dialog')).not.toBeNull();
    });
    const dialog = document.querySelector('dialog');
    expect(dialog).not.toBeNull();
    expect(dialog).not.toHaveAttribute('role');
    expect(dialog).not.toHaveAttribute('aria-modal');

    const catalogSearch = await screen.findByLabelText('Search service catalog');
    fireEvent.change(catalogSearch, { target: { value: 'spot' } });

    const spotifyButton = await screen.findByRole('button', { name: /Spotify/ });
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: /Notion/ })).not.toBeInTheDocument();
    });
    fireEvent.click(spotifyButton);

    expect(screen.getByText('Choose a plan for Spotify')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Individual/ }));

    expect(screen.getByLabelText('Service name')).toHaveValue('Spotify');
    expect(screen.getByLabelText('Amount')).toHaveValue(23.99);
    expect(screen.getByLabelText('Currency')).toHaveValue('PLN');
    expect(screen.getByLabelText('Category')).toHaveValue('cat-streaming');
    expect(screen.getByLabelText('Cancellation URL')).toHaveValue(
      'https://www.spotify.com/account/subscription/',
    );

    fireEvent.click(screen.getByRole('button', { name: 'Save subscription' }));

    await waitFor(() => {
      expect(submittedPayload).not.toBeNull();
    });
    expect(submittedPayload).toMatchObject({
      name: 'Spotify',
      amount: 23.99,
      currency: 'PLN',
      intervalUnit: 'Month',
      intervalCount: 1,
      categoryId: 'cat-streaming',
      catalogSlug: 'spotify',
      icon: 'spotify.svg',
      status: 'Active',
    });
  });

  it('starts dashboard and price-changes in parallel with auth/me and defers categories/payment-methods', async () => {
    let resolveMe!: (value: Response) => void;
    const mePromise = new Promise<Response>((resolve) => {
      resolveMe = resolve;
    });
    const requestedUrls: string[] = [];

    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      requestedUrls.push(url);
      if (url === '/api/v1/auth/me') {
        return mePromise;
      }
      if (url === '/api/v1/dashboard') {
        return mockJsonResponse(sampleDashboard);
      }
      if (url === '/api/v1/price-changes') {
        return mockJsonResponse([]);
      }
      return mockJsonResponse([], 200);
    });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();

    // Even before /auth/me resolves, dashboard and price-changes are already in flight.
    await waitFor(() => {
      expect(requestedUrls).toContain('/api/v1/auth/me');
      expect(requestedUrls).toContain('/api/v1/dashboard');
      expect(requestedUrls).toContain('/api/v1/price-changes');
    });

    resolveMe(mockJsonResponse(sampleUser));
    expect(await screen.findByRole('heading', { name: 'Overview' })).toBeInTheDocument();

    expect(requestedUrls).not.toContain('/api/v1/categories');
    expect(requestedUrls).not.toContain('/api/v1/payment-methods');
  });

  it('optimistically updates review and delete on Subscriptions and rolls back on 500', async () => {
    let resolveReview!: (value: Response) => void;
    const reviewPromise = new Promise<Response>((resolve) => {
      resolveReview = resolve;
    });
    let resolveDelete!: (value: Response) => void;
    const deletePromise = new Promise<Response>((resolve) => {
      resolveDelete = resolve;
    });

    const fetchMock = vi
      .fn()
      .mockImplementation(async (input: string | URL, init?: RequestInit) => {
        const url = String(input);
        if (url === '/api/v1/auth/me') {
          return mockJsonResponse(sampleUser);
        }
        if (url === '/api/v1/dashboard') {
          return mockJsonResponse(sampleDashboard);
        }
        if (url === '/api/v1/price-changes') {
          return mockJsonResponse([]);
        }
        if (url === '/api/v1/categories') {
          return mockJsonResponse(sampleCategories);
        }
        if (url === '/api/v1/subscriptions/sub-netflix/review' && init?.method === 'POST') {
          return reviewPromise;
        }
        if (url === '/api/v1/subscriptions/sub-netflix' && init?.method === 'DELETE') {
          return deletePromise;
        }
        if (url.startsWith('/api/v1/subscriptions')) {
          return mockJsonResponse(sampleSubscriptions);
        }
        return mockJsonResponse({}, 404);
      });
    vi.stubGlobal('fetch', fetchMock);

    renderApp();
    fireEvent.click(await screen.findByRole('button', { name: 'Subscriptions' }));
    const subsSection = await screen.findByRole('region', { name: 'Subscriptions' });
    expect(await within(subsSection).findByText('Netflix')).toBeInTheDocument();

    // Optimistic review toggle -> rollback on 500
    const reviewButtons = within(subsSection).getAllByRole('button', { name: 'Flag for review' });
    fireEvent.click(reviewButtons[0]);
    expect(await within(subsSection).findByText('Under review')).toBeInTheDocument();

    resolveReview(mockJsonResponse({ title: 'Boom' }, 500));
    await waitFor(() => {
      expect(within(subsSection).queryByText('Under review')).not.toBeInTheDocument();
    });

    // Optimistic delete -> rollback on 500 with row alert
    fireEvent.click(within(subsSection).getAllByRole('button', { name: 'Delete Netflix' })[0]);
    fireEvent.click(
      within(subsSection).getAllByRole('button', { name: 'Confirm deleting Netflix' })[0],
    );
    await waitFor(() => {
      expect(within(subsSection).queryByText('Netflix')).not.toBeInTheDocument();
    });

    resolveDelete(mockJsonResponse({ title: 'Boom' }, 500));
    expect(await within(subsSection).findByText('Netflix')).toBeInTheDocument();
    expect(await within(subsSection).findByRole('alert')).toBeInTheDocument();
  });
});
