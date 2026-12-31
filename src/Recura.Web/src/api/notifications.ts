import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiRequest } from './client';

export type NotificationChannelType = 'Email' | 'WebPush' | 'Webhook';
export type NotificationKind =
  | 'Renewal'
  | 'TrialEnding'
  | 'CardExpiring'
  | 'UsageAudit'
  | 'MonthlySummary'
  | 'YearlySummary'
  | 'BudgetExceeded'
  | 'ContractNotice';
export type NotificationDeliveryStatus = 'Pending' | 'Sent' | 'Failed';

export interface NotificationSummaryPreferences {
  monthlySummaryEnabled: boolean;
  yearlySummaryEnabled: boolean;
}

export interface NotificationConfigResponse {
  smtpConfigured: boolean;
  webPushConfigured: boolean;
  webPushPublicKey: string | null;
  allowLanHttpWebhooks: boolean;
}

export interface NotificationChannel {
  id: string;
  type: NotificationChannelType;
  isEnabled: boolean;
  configJson: string;
  createdAt: string;
  updatedAt: string;
}

export interface UpsertNotificationChannelRequest {
  type: NotificationChannelType;
  isEnabled: boolean;
  configJson?: string;
}

export interface UpdateNotificationChannelRequest {
  isEnabled: boolean;
  configJson?: string;
}

export interface NotificationTestResponse {
  success: boolean;
  errorMessage: string | null;
}

export interface NotificationLog {
  id: string;
  subscriptionId: string | null;
  paymentMethodId: string | null;
  channelType: NotificationChannelType;
  targetDate: string;
  notificationKind: NotificationKind;
  sentAt: string;
  status: NotificationDeliveryStatus;
  errorMessage: string | null;
}

export const NOTIFICATION_QUERY_KEYS = {
  config: ['notifications', 'config'] as const,
  channels: ['notifications', 'channels'] as const,
  logs: ['notifications', 'logs'] as const,
  summaryPreferences: ['notifications', 'summary-preferences'] as const,
};

export function useNotificationConfigQuery(enabled = true) {
  return useQuery({
    queryKey: NOTIFICATION_QUERY_KEYS.config,
    queryFn: ({ signal }) =>
      apiRequest<NotificationConfigResponse>('/api/v1/notifications/config', { signal }),
    enabled,
    staleTime: 60_000,
  });
}

export function useNotificationChannelsQuery(enabled = true) {
  return useQuery({
    queryKey: NOTIFICATION_QUERY_KEYS.channels,
    queryFn: ({ signal }) =>
      apiRequest<NotificationChannel[]>('/api/v1/notifications/channels', { signal }),
    enabled,
  });
}

export function useNotificationLogsQuery(enabled = true) {
  return useQuery({
    queryKey: NOTIFICATION_QUERY_KEYS.logs,
    queryFn: ({ signal }) =>
      apiRequest<NotificationLog[]>('/api/v1/notifications/logs', { signal }),
    enabled,
  });
}

export function useUpsertNotificationChannelMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: UpsertNotificationChannelRequest) =>
      apiRequest<NotificationChannel>('/api/v1/notifications/channels', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: NOTIFICATION_QUERY_KEYS.channels });
    },
  });
}

export function useUpdateNotificationChannelMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, payload }: { id: string; payload: UpdateNotificationChannelRequest }) =>
      apiRequest<NotificationChannel>(`/api/v1/notifications/channels/${id}`, {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: NOTIFICATION_QUERY_KEYS.channels });
    },
  });
}

export function useDeleteNotificationChannelMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<void>(`/api/v1/notifications/channels/${id}`, {
        method: 'DELETE',
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: NOTIFICATION_QUERY_KEYS.channels });
    },
  });
}

export function useTestNotificationChannelMutation() {
  return useMutation({
    mutationFn: (id: string) =>
      apiRequest<NotificationTestResponse>(`/api/v1/notifications/channels/${id}/test`, {
        method: 'POST',
      }),
  });
}

export function useNotificationSummaryPreferencesQuery(enabled = true) {
  return useQuery({
    queryKey: NOTIFICATION_QUERY_KEYS.summaryPreferences,
    queryFn: ({ signal }) =>
      apiRequest<NotificationSummaryPreferences>('/api/v1/notifications/summary-preferences', {
        signal,
      }),
    enabled,
  });
}

export function useUpdateNotificationSummaryPreferencesMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: NotificationSummaryPreferences) =>
      apiRequest<NotificationSummaryPreferences>('/api/v1/notifications/summary-preferences', {
        method: 'PUT',
        body: payload,
      }),
    onSuccess: (data) => {
      queryClient.setQueryData(NOTIFICATION_QUERY_KEYS.summaryPreferences, data);
    },
  });
}
