import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
  type QueryKey,
} from '@tanstack/react-query';
import { apiRequest } from './client';
import type {
  CatalogService,
  Category,
  CategoryRequest,
  DashboardResponse,
  PaymentMethod,
  PaymentMethodRequest,
  Subscription,
  SubscriptionFilters,
  SubscriptionRequest,
} from './coreTypes';

export const CORE_QUERY_KEYS = {
  dashboard: ['dashboard'] as const,
  subscriptions: ['subscriptions'] as const,
  subscriptionsFiltered: (filters: SubscriptionFilters) => ['subscriptions', filters] as const,
  catalog: (q: string) => ['catalog', q] as const,
  categories: ['categories'] as const,
  paymentMethods: ['payment-methods'] as const,
};

function buildSubscriptionsUrl(filters: SubscriptionFilters): string {
  const params = new URLSearchParams();
  if (filters.status) {
    params.set('status', filters.status);
  }
  if (filters.categoryId) {
    params.set('categoryId', filters.categoryId);
  }
  if (filters.underReview !== undefined) {
    params.set('underReview', String(filters.underReview));
  }
  const trimmedQuery = filters.q?.trim();
  if (trimmedQuery) {
    params.set('q', trimmedQuery);
  }
  const qs = params.toString();
  return qs ? `/api/v1/subscriptions?${qs}` : '/api/v1/subscriptions';
}

function buildCatalogUrl(q: string): string {
  const trimmed = q.trim();
  if (!trimmed) {
    return '/api/v1/catalog';
  }
  const params = new URLSearchParams({ q: trimmed });
  return `/api/v1/catalog?${params.toString()}`;
}

export function useDashboardQuery(enabled = true) {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.dashboard,
    queryFn: ({ signal }) => apiRequest<DashboardResponse>('/api/v1/dashboard', { signal }),
    enabled,
  });
}

export function useSubscriptionsQuery(filters: SubscriptionFilters, enabled = true) {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.subscriptionsFiltered(filters),
    queryFn: ({ signal }) => apiRequest<Subscription[]>(buildSubscriptionsUrl(filters), { signal }),
    enabled,
    placeholderData: keepPreviousData,
  });
}

export function useCreateSubscriptionMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: SubscriptionRequest) =>
      apiRequest<Subscription>('/api/v1/subscriptions', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['price-history'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
    },
  });
}

export function useUpdateSubscriptionMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: SubscriptionRequest }) =>
      apiRequest<Subscription>(`/api/v1/subscriptions/${id}`, {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['price-history'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
    },
  });
}

interface SubscriptionOptimisticContext {
  previousSubscriptions: Array<[QueryKey, Subscription[] | undefined]>;
  previousDashboard: DashboardResponse | undefined;
}

function getSubscriptionFiltersFromKey(queryKey: QueryKey): SubscriptionFilters | undefined {
  if (queryKey.length > 1 && typeof queryKey[1] === 'object' && queryKey[1] !== null) {
    return queryKey[1] as SubscriptionFilters;
  }
  return undefined;
}

function restoreSubscriptionSnapshots(
  queryClient: QueryClient,
  context: SubscriptionOptimisticContext | undefined,
): void {
  if (!context) {
    return;
  }
  for (const [queryKey, data] of context.previousSubscriptions) {
    queryClient.setQueryData<Subscription[] | undefined>(queryKey, data);
  }
  if (context.previousDashboard !== undefined) {
    queryClient.setQueryData<DashboardResponse>(
      CORE_QUERY_KEYS.dashboard,
      context.previousDashboard,
    );
  }
}

async function patchSubscriptionReviewOptimistically(
  queryClient: QueryClient,
  id: string,
  isUnderReview: boolean,
): Promise<SubscriptionOptimisticContext> {
  await queryClient.cancelQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
  await queryClient.cancelQueries({ queryKey: CORE_QUERY_KEYS.dashboard });

  const previousSubscriptions = queryClient.getQueriesData<Subscription[]>({
    queryKey: CORE_QUERY_KEYS.subscriptions,
  });
  const previousDashboard = queryClient.getQueryData<DashboardResponse>(CORE_QUERY_KEYS.dashboard);

  let matched: Subscription | undefined;
  for (const [queryKey, rows] of previousSubscriptions) {
    if (!rows) {
      continue;
    }
    if (!matched) {
      matched = rows.find((sub) => sub.id === id);
    }
    const filters = getSubscriptionFiltersFromKey(queryKey);
    const updated = rows
      .map((sub) => (sub.id === id && sub.status !== 'Cancelled' ? { ...sub, isUnderReview } : sub))
      .filter((sub) => !(filters?.underReview === true && !sub.isUnderReview));
    queryClient.setQueryData<Subscription[]>(queryKey, updated);
  }

  if (
    previousDashboard &&
    matched &&
    (matched.status === 'Active' || matched.status === 'Trial') &&
    Boolean(matched.isUnderReview) !== isUnderReview
  ) {
    const delta = isUnderReview ? 1 : -1;
    queryClient.setQueryData<DashboardResponse>(CORE_QUERY_KEYS.dashboard, {
      ...previousDashboard,
      underReviewCount: Math.max(0, (previousDashboard.underReviewCount ?? 0) + delta),
    });
  }

  return { previousSubscriptions, previousDashboard };
}

export function useDeleteSubscriptionMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/subscriptions/${id}`, {
        method: 'DELETE',
      }),
    onMutate: async (id): Promise<SubscriptionOptimisticContext> => {
      await queryClient.cancelQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      await queryClient.cancelQueries({ queryKey: CORE_QUERY_KEYS.dashboard });

      const previousSubscriptions = queryClient.getQueriesData<Subscription[]>({
        queryKey: CORE_QUERY_KEYS.subscriptions,
      });
      const previousDashboard = queryClient.getQueryData<DashboardResponse>(
        CORE_QUERY_KEYS.dashboard,
      );

      let removed: Subscription | undefined;
      for (const [queryKey, rows] of previousSubscriptions) {
        if (!rows) {
          continue;
        }
        if (!removed) {
          removed = rows.find((sub) => sub.id === id);
        }
        queryClient.setQueryData<Subscription[]>(
          queryKey,
          rows.filter((sub) => sub.id !== id),
        );
      }

      if (previousDashboard && removed) {
        const isActive = removed.status === 'Active';
        const isTrial = removed.status === 'Trial';
        const wasCountedReview = (isActive || isTrial) && Boolean(removed.isUnderReview);
        queryClient.setQueryData<DashboardResponse>(CORE_QUERY_KEYS.dashboard, {
          ...previousDashboard,
          activeSubscriptionsCount: Math.max(
            0,
            previousDashboard.activeSubscriptionsCount - (isActive ? 1 : 0),
          ),
          trialSubscriptionsCount: Math.max(
            0,
            previousDashboard.trialSubscriptionsCount - (isTrial ? 1 : 0),
          ),
          underReviewCount: wasCountedReview
            ? Math.max(0, (previousDashboard.underReviewCount ?? 0) - 1)
            : previousDashboard.underReviewCount,
        });
      }

      return { previousSubscriptions, previousDashboard };
    },
    onError: (_error, _id, context) => {
      restoreSubscriptionSnapshots(queryClient, context);
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['price-history'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
    },
  });
}

export function useSetSubscriptionReviewMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, isUnderReview }: { id: string; isUnderReview: boolean }) =>
      apiRequest<Subscription>(`/api/v1/subscriptions/${id}/review`, {
        method: 'POST',
        body: { isUnderReview },
      }),
    onMutate: ({ id, isUnderReview }) =>
      patchSubscriptionReviewOptimistically(queryClient, id, isUnderReview),
    onError: (_error, _variables, context) => {
      restoreSubscriptionSnapshots(queryClient, context);
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useConfirmSubscriptionAuditMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<Subscription>(`/api/v1/subscriptions/${id}/audit-confirm`, {
        method: 'POST',
      }),
    onMutate: (id) => patchSubscriptionReviewOptimistically(queryClient, id, false),
    onError: (_error, _id, context) => {
      restoreSubscriptionSnapshots(queryClient, context);
    },
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useBulkReviewSubscriptionsMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({
      subscriptionIds,
      isUnderReview,
    }: {
      subscriptionIds: string[];
      isUnderReview: boolean;
    }) =>
      apiRequest<{ affectedCount: number }>('/api/v1/subscriptions/bulk-review', {
        method: 'POST',
        body: { subscriptionIds, isUnderReview },
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useBulkCancelSubscriptionsMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (subscriptionIds: string[]) =>
      apiRequest<{ affectedCount: number }>('/api/v1/subscriptions/bulk-cancel', {
        method: 'POST',
        body: { subscriptionIds },
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
    },
  });
}

export function useCatalogQuery(q: string, enabled: boolean) {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.catalog(q),
    queryFn: ({ signal }) => apiRequest<CatalogService[]>(buildCatalogUrl(q), { signal }),
    enabled,
    staleTime: 60_000,
    placeholderData: keepPreviousData,
  });
}

export function useCategoriesQuery(enabled = true) {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.categories,
    queryFn: ({ signal }) => apiRequest<Category[]>('/api/v1/categories', { signal }),
    enabled,
  });
}

export function useCreateCategoryMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: CategoryRequest) =>
      apiRequest<Category>('/api/v1/categories', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.categories });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function useDeleteCategoryMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/categories/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.categories });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
    },
  });
}

export function usePaymentMethodsQuery(enabled = true) {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.paymentMethods,
    queryFn: ({ signal }) => apiRequest<PaymentMethod[]>('/api/v1/payment-methods', { signal }),
    enabled,
  });
}

export function useCreatePaymentMethodMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: PaymentMethodRequest) =>
      apiRequest<PaymentMethod>('/api/v1/payment-methods', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.paymentMethods });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
    },
  });
}

export function useDeletePaymentMethodMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/payment-methods/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.paymentMethods });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
    },
  });
}
