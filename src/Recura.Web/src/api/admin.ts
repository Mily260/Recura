import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiRequest } from './client';
import type { NotificationChannelType } from './notifications';

export type WorkerName = 'exchange-rate-sync' | 'billing-cycle' | 'notification';
export type WorkerTriggerSource = 'Scheduled' | 'Manual';
export type WorkerRunStatus = 'Running' | 'Succeeded' | 'Failed';
export type NotificationKind = 'Renewal' | 'TrialEnding' | 'CardExpiring';
export type NotificationDeliveryStatus = 'Pending' | 'Sent' | 'Failed';

export interface AdminUserSummary {
  id: string;
  email: string;
  isAdmin: boolean;
  isConfiguredAdmin: boolean;
  hasPassword: boolean;
  oidcProviders: string[];
  baseCurrency: string;
  timezone: string;
  locale: string;
  createdAt: string;
  updatedAt: string;
  activeSubscriptionCount: number;
  enabledNotificationChannelCount: number;
  activeSessionCount: number;
  activeApiTokenCount: number;
}

export interface AdminUsersListResponse {
  users: AdminUserSummary[];
  emailInviteAvailable: boolean;
}

export interface AdminCreateUserRequest {
  email: string;
  password: string | null;
  sendInviteEmail: boolean;
  isAdmin: boolean;
  baseCurrency: string;
  locale: string;
  timezone: string;
}

export interface AdminCreateUserResponse {
  user: AdminUserSummary;
  inviteEmailSent: boolean;
}

export interface AdminRevokeSessionsResponse {
  revokedRefreshTokens: number;
  revokedApiTokens: number;
}

export interface AdminWorkerRun {
  id: string;
  workerName: WorkerName;
  triggerSource: WorkerTriggerSource;
  status: WorkerRunStatus;
  startedAt: string;
  completedAt: string | null;
  durationMs: number | null;
  summary: Record<string, number> | null;
  errorMessage: string | null;
  triggeredByEmail: string | null;
}

export interface AdminWorkerStatus {
  name: WorkerName;
  isEnabled: boolean;
  intervalMinutes: number;
  isRunning: boolean;
  lastRun: AdminWorkerRun | null;
  recentRuns: AdminWorkerRun[];
}

export interface AdminWorkersResponse {
  workers: AdminWorkerStatus[];
}

export interface AdminNotificationLogItem {
  id: string;
  userId: string;
  userEmail: string;
  subscriptionId: string | null;
  subscriptionName: string | null;
  paymentMethodId: string | null;
  paymentMethodName: string | null;
  channelType: NotificationChannelType;
  notificationKind: NotificationKind;
  targetDate: string;
  sentAt: string;
  status: NotificationDeliveryStatus;
  errorMessage: string | null;
}

export interface AdminNotificationLogsResponse {
  items: AdminNotificationLogItem[];
  totalCount: number;
  failedCount: number;
  page: number;
  pageSize: number;
}

export interface AdminNotificationLogsQueryParams {
  status: 'Failed' | 'All' | 'Sent' | 'Pending';
  channel: '' | NotificationChannelType;
  search: string;
  page: number;
  pageSize: number;
}

export interface AdminPurgeNotificationLogsResponse {
  deletedCount: number;
  olderThanDays: number;
}

export const ADMIN_QUERY_KEYS = {
  users: ['admin', 'users'] as const,
  workers: ['admin', 'workers'] as const,
  notificationLogsRoot: ['admin', 'notifications', 'logs'] as const,
  notificationLogs: (params: AdminNotificationLogsQueryParams) =>
    ['admin', 'notifications', 'logs', params] as const,
};

export function useAdminUsersQuery(enabled: boolean) {
  return useQuery({
    queryKey: ADMIN_QUERY_KEYS.users,
    queryFn: ({ signal }) => apiRequest<AdminUsersListResponse>('/api/v1/admin/users', { signal }),
    enabled,
    retry: false,
  });
}

export function useAdminCreateUserMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (payload: AdminCreateUserRequest) =>
      apiRequest<AdminCreateUserResponse>('/api/v1/admin/users', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.users });
    },
  });
}

export function useAdminUpdateUserRoleMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, isAdmin }: { id: string; isAdmin: boolean }) =>
      apiRequest<AdminUserSummary>(`/api/v1/admin/users/${id}/role`, {
        method: 'PATCH',
        body: { isAdmin },
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.users });
    },
  });
}

export function useAdminRevokeUserSessionsMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, includeApiTokens }: { id: string; includeApiTokens: boolean }) =>
      apiRequest<AdminRevokeSessionsResponse>(`/api/v1/admin/users/${id}/revoke-sessions`, {
        method: 'POST',
        body: { includeApiTokens },
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.users });
    },
  });
}

export function useAdminSendPasswordResetMutation() {
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/admin/users/${id}/send-password-reset`, {
        method: 'POST',
      }),
  });
}

export function useAdminDeleteUserMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/admin/users/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.users });
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.notificationLogsRoot });
    },
  });
}

export function useAdminWorkersQuery(enabled: boolean) {
  return useQuery({
    queryKey: ADMIN_QUERY_KEYS.workers,
    queryFn: ({ signal }) => apiRequest<AdminWorkersResponse>('/api/v1/admin/workers', { signal }),
    enabled,
    retry: false,
  });
}

export function useAdminTriggerWorkerMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (workerName: WorkerName) =>
      apiRequest<AdminWorkerRun>(`/api/v1/admin/workers/${workerName}/run`, {
        method: 'POST',
      }),
    onSuccess: (_data, workerName) => {
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.workers });
      if (workerName === 'notification') {
        void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.notificationLogsRoot });
      }
    },
  });
}

export function useAdminNotificationLogsQuery(
  params: AdminNotificationLogsQueryParams,
  enabled: boolean,
) {
  return useQuery({
    queryKey: ADMIN_QUERY_KEYS.notificationLogs(params),
    queryFn: ({ signal }) => {
      const searchParams = new URLSearchParams();
      searchParams.set('status', params.status);
      if (params.channel) {
        searchParams.set('channel', params.channel);
      }
      if (params.search.trim()) {
        searchParams.set('search', params.search.trim());
      }
      searchParams.set('page', String(params.page));
      searchParams.set('pageSize', String(params.pageSize));
      return apiRequest<AdminNotificationLogsResponse>(
        `/api/v1/admin/notifications/logs?${searchParams.toString()}`,
        { signal },
      );
    },
    enabled,
    retry: false,
  });
}

export function useAdminPurgeFailedNotificationLogsMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (olderThanDays: number) =>
      apiRequest<AdminPurgeNotificationLogsResponse>(
        `/api/v1/admin/notifications/logs/failed?olderThanDays=${olderThanDays}`,
        { method: 'DELETE' },
      ),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ADMIN_QUERY_KEYS.notificationLogsRoot });
    },
  });
}
