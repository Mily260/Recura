import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiRequest } from './client';

export type CalendarItemKind = 'Paid' | 'Upcoming' | 'TrialEnd';

export interface CalendarItem {
  subscriptionId: string;
  name: string;
  icon: string | null;
  date: string;
  amountOriginal: number;
  currencyOriginal: string;
  amountBase: number | null;
  kind: CalendarItemKind;
}

export interface CalendarResponse {
  baseCurrency: string;
  from: string;
  to: string;
  missingCurrencies: string[];
  items: CalendarItem[];
}

export interface ForecastMonth {
  month: string;
  totalBase: number;
}

export interface ForecastResponse {
  baseCurrency: string;
  exchangeRateDate: string | null;
  missingCurrencies: string[];
  months: ForecastMonth[];
}

export const CALENDAR_QUERY_KEYS = {
  month: (month: string) => ['calendar', 'month', month] as const,
  forecast: (months: number) => ['calendar', 'forecast', months] as const,
  feed: ['calendar', 'feed'] as const,
};

export function useCalendarQuery(month: string) {
  return useQuery({
    queryKey: CALENDAR_QUERY_KEYS.month(month),
    queryFn: ({ signal }) =>
      apiRequest<CalendarResponse>(`/api/v1/calendar?month=${month}`, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useForecastQuery(months = 12) {
  return useQuery({
    queryKey: CALENDAR_QUERY_KEYS.forecast(months),
    queryFn: ({ signal }) =>
      apiRequest<ForecastResponse>(`/api/v1/forecast?months=${months}`, { signal }),
  });
}

export function useCalendarFeedStatusQuery(enabled = true) {
  return useQuery({
    queryKey: CALENDAR_QUERY_KEYS.feed,
    queryFn: ({ signal }) => apiRequest<{ enabled: boolean }>('/api/v1/calendar/feed', { signal }),
    enabled,
  });
}

export function useCreateCalendarFeedMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => apiRequest<{ url: string }>('/api/v1/calendar/feed', { method: 'POST' }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: CALENDAR_QUERY_KEYS.feed }),
  });
}

export function useDeleteCalendarFeedMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => apiRequest<void>('/api/v1/calendar/feed', { method: 'DELETE' }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: CALENDAR_QUERY_KEYS.feed }),
  });
}
