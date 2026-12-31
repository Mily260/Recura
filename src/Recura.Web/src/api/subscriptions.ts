import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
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

export function useDashboardQuery() {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.dashboard,
    queryFn: ({ signal }) => apiRequest<DashboardResponse>('/api/v1/dashboard', { signal }),
  });
}

export function useSubscriptionsQuery(filters: SubscriptionFilters) {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.subscriptionsFiltered(filters),
    queryFn: ({ signal }) => apiRequest<Subscription[]>(buildSubscriptionsUrl(filters), { signal }),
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

export function useDeleteSubscriptionMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/subscriptions/${id}`, {
        method: 'DELETE',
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

export function useSetSubscriptionReviewMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, isUnderReview }: { id: string; isUnderReview: boolean }) =>
      apiRequest<Subscription>(`/api/v1/subscriptions/${id}/review`, {
        method: 'POST',
        body: { isUnderReview },
      }),
    onSuccess: () => {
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
    onSuccess: () => {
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

export function useCategoriesQuery() {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.categories,
    queryFn: ({ signal }) => apiRequest<Category[]>('/api/v1/categories', { signal }),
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
    },
  });
}

export function useUpdateCategoryMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: CategoryRequest }) =>
      apiRequest<Category>(`/api/v1/categories/${id}`, {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.categories });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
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
    },
  });
}

export function usePaymentMethodsQuery() {
  return useQuery({
    queryKey: CORE_QUERY_KEYS.paymentMethods,
    queryFn: ({ signal }) => apiRequest<PaymentMethod[]>('/api/v1/payment-methods', { signal }),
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

export function useUpdatePaymentMethodMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: PaymentMethodRequest }) =>
      apiRequest<PaymentMethod>(`/api/v1/payment-methods/${id}`, {
        method: 'PUT',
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
