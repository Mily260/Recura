import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AUTH_QUERY_KEYS } from './auth';
import type { AuthResponse } from './authTypes';
import { apiRequest } from './client';
import { setTokens } from './tokenStorage';

export interface PublicOidcProvider {
  id: string;
  slug: string;
  displayName: string;
}

export interface AdminOidcProvider {
  id: string;
  slug: string;
  displayName: string;
  issuer: string;
  clientId: string;
  hasClientSecret: boolean;
  scopes: string;
  isEnabled: boolean;
  autoRegister: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface UpsertOidcProviderRequest {
  slug: string;
  displayName: string;
  issuer: string;
  clientId: string;
  clientSecret: string | null;
  clearClientSecret?: boolean;
  scopes: string;
  isEnabled: boolean;
  autoRegister: boolean;
}

export const OIDC_QUERY_KEYS = {
  publicProviders: ['auth', 'oidc', 'providers'] as const,
  adminProviders: ['admin', 'oidc', 'providers'] as const,
};

export function usePublicOidcProvidersQuery() {
  return useQuery({
    queryKey: OIDC_QUERY_KEYS.publicProviders,
    queryFn: ({ signal }) =>
      apiRequest<PublicOidcProvider[]>('/api/v1/auth/oidc/providers', {
        signal,
        skipAuth: true,
        skipAuthRefresh: true,
      }),
    staleTime: 60_000,
    retry: false,
  });
}

export function useOidcExchangeMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (code: string) =>
      apiRequest<AuthResponse>('/api/v1/auth/oidc/exchange', {
        method: 'POST',
        body: { code },
        skipAuth: true,
        skipAuthRefresh: true,
      }),
    onSuccess: (data) => {
      queryClient.clear();
      setTokens({ accessToken: data.accessToken, refreshToken: data.refreshToken });
      queryClient.setQueryData(AUTH_QUERY_KEYS.me, data.user);
    },
  });
}

export function useAdminOidcProvidersQuery(enabled: boolean) {
  return useQuery({
    queryKey: OIDC_QUERY_KEYS.adminProviders,
    queryFn: ({ signal }) =>
      apiRequest<AdminOidcProvider[]>('/api/v1/admin/oidc/providers', { signal }),
    enabled,
    retry: false,
  });
}

export function useCreateOidcProviderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: UpsertOidcProviderRequest) =>
      apiRequest<AdminOidcProvider>('/api/v1/admin/oidc/providers', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: OIDC_QUERY_KEYS.adminProviders });
      void queryClient.invalidateQueries({ queryKey: OIDC_QUERY_KEYS.publicProviders });
    },
  });
}

export function useUpdateOidcProviderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: UpsertOidcProviderRequest }) =>
      apiRequest<AdminOidcProvider>(`/api/v1/admin/oidc/providers/${id}`, {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: OIDC_QUERY_KEYS.adminProviders });
      void queryClient.invalidateQueries({ queryKey: OIDC_QUERY_KEYS.publicProviders });
    },
  });
}

export function useDeleteOidcProviderMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/admin/oidc/providers/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: OIDC_QUERY_KEYS.adminProviders });
      void queryClient.invalidateQueries({ queryKey: OIDC_QUERY_KEYS.publicProviders });
    },
  });
}
