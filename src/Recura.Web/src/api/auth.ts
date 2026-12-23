import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type {
  AuthConfigResponse,
  AuthResponse,
  LoginRequest,
  RegisterRequest,
  UpdateProfileRequest,
  UserProfile,
} from './authTypes';
import { apiRequest } from './client';
import { clearTokens, getTokens, setTokens } from './tokenStorage';

export const AUTH_QUERY_KEYS = {
  config: ['auth', 'config'] as const,
  me: ['auth', 'me'] as const,
};

export function useAuthConfigQuery() {
  return useQuery({
    queryKey: AUTH_QUERY_KEYS.config,
    queryFn: ({ signal }) =>
      apiRequest<AuthConfigResponse>('/api/v1/auth/config', {
        signal,
        skipAuth: true,
        skipAuthRefresh: true,
      }),
    staleTime: 60_000,
    retry: false,
  });
}

export function useMeQuery(enabled: boolean) {
  return useQuery({
    queryKey: AUTH_QUERY_KEYS.me,
    queryFn: ({ signal }) => apiRequest<UserProfile>('/api/v1/auth/me', { signal }),
    enabled,
    staleTime: 60_000,
    retry: false,
  });
}

export function useLoginMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: LoginRequest) =>
      apiRequest<AuthResponse>('/api/v1/auth/login', {
        method: 'POST',
        body: payload,
        skipAuth: true,
        skipAuthRefresh: true,
      }),
    onSuccess: (data) => {
      setTokens({ accessToken: data.accessToken, refreshToken: data.refreshToken });
      queryClient.setQueryData(AUTH_QUERY_KEYS.me, data.user);
    },
  });
}

export function useRegisterMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: RegisterRequest) =>
      apiRequest<AuthResponse>('/api/v1/auth/register', {
        method: 'POST',
        body: payload,
        skipAuth: true,
        skipAuthRefresh: true,
      }),
    onSuccess: (data) => {
      setTokens({ accessToken: data.accessToken, refreshToken: data.refreshToken });
      queryClient.setQueryData(AUTH_QUERY_KEYS.me, data.user);
    },
  });
}

export function useUpdateProfileMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: UpdateProfileRequest) =>
      apiRequest<UserProfile>('/api/v1/auth/me', {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: (user) => {
      queryClient.setQueryData(AUTH_QUERY_KEYS.me, user);
      void queryClient.invalidateQueries({ queryKey: ['dashboard'] });
    },
  });
}

export function useLogoutMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async () => {
      const tokens = getTokens();
      if (!tokens) {
        return;
      }

      try {
        await apiRequest<void>('/api/v1/auth/logout', {
          method: 'POST',
          body: { refreshToken: tokens.refreshToken },
          skipAuth: true,
          skipAuthRefresh: true,
        });
      } finally {
        clearTokens();
      }
    },
    onSettled: () => {
      clearTokens();
      queryClient.removeQueries({ queryKey: AUTH_QUERY_KEYS.me });
      queryClient.removeQueries({ queryKey: ['dashboard'] });
      queryClient.removeQueries({ queryKey: ['subscriptions'] });
      queryClient.removeQueries({ queryKey: ['categories'] });
      queryClient.removeQueries({ queryKey: ['payment-methods'] });
    },
  });
}
