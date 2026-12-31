import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiRequest } from './client';

export type ApiTokenScope = 'ReadOnly' | 'ReadWrite';

export interface ApiTokenItem {
  id: string;
  name: string;
  tokenPrefix: string;
  scope: ApiTokenScope;
  expiresAt: string | null;
  lastUsedAt: string | null;
  createdAt: string;
}

export interface CreateApiTokenRequest {
  name: string;
  scope: ApiTokenScope;
  expiresInDays?: number | null;
}

export interface CreateApiTokenResponse {
  token: ApiTokenItem;
  plaintextToken: string;
}

export const API_TOKEN_QUERY_KEYS = {
  all: ['auth', 'tokens'] as const,
};

export function useApiTokensQuery(enabled = true) {
  return useQuery({
    queryKey: API_TOKEN_QUERY_KEYS.all,
    queryFn: ({ signal }) => apiRequest<ApiTokenItem[]>('/api/v1/auth/tokens', { signal }),
    enabled,
    retry: false,
  });
}

export function useCreateApiTokenMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: CreateApiTokenRequest) =>
      apiRequest<CreateApiTokenResponse>('/api/v1/auth/tokens', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: API_TOKEN_QUERY_KEYS.all }),
  });
}

export function useRevokeApiTokenMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/auth/tokens/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: API_TOKEN_QUERY_KEYS.all }),
  });
}
