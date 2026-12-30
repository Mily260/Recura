import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import { apiRequest } from './client';

export interface WhatIfSelectedItem {
  subscriptionId: string;
  name: string;
  monthlyAmountBase: number;
  yearlyAmountBase: number;
  missingRate: boolean;
}

export interface WhatIfResponse {
  baseCurrency: string;
  asOfDate: string;
  exchangeRateDate: string | null;
  missingCurrencies: string[];
  currentMonthlyTotal: number;
  currentYearlyTotal: number;
  savingsMonthly: number;
  savingsYearly: number;
  savingsPercent: number;
  projectedMonthlyTotal: number;
  projectedYearlyTotal: number;
  selectedActiveCount: number;
  selectedItems: WhatIfSelectedItem[];
}

export interface WrappedCategoryItem {
  categoryId: string | null;
  categoryName: string;
  colorHex: string;
  amount: number;
  percentage: number;
  paymentCount: number;
}

export interface WrappedPriceIncreaseItem {
  subscriptionId: string;
  subscriptionName: string;
  previousAmount: number;
  currentAmount: number;
  currency: string;
  percentChange: number;
  changedOn: string;
}

export interface WrappedCancelledServiceItem {
  subscriptionId: string;
  name: string;
  savedAmountInPeriod: number;
  annualizedSavings: number;
  cancelledOn: string;
}

export interface WrappedMonthLoadItem {
  month: string;
  amount: number;
  chargeCount: number;
  isHeaviest: boolean;
}

export interface MonthlyWrappedResponse {
  year: number;
  month: number;
  baseCurrency: string;
  exchangeRateDate: string | null;
  missingCurrencies: string[];
  totalSpent: number;
  projectedRemaining: number;
  previousMonthSpent: number;
  deltaPercent: number | null;
  paymentCount: number;
  activeSubscriptionCount: number;
  categoryBreakdown: WrappedCategoryItem[];
  priceIncreases: WrappedPriceIncreaseItem[];
  cancelledSavingsThisMonth: number;
  cancelledServices: WrappedCancelledServiceItem[];
  underReviewCount: number;
  underReviewMonthlyPotential: number;
}

export interface YearlyWrappedResponse {
  year: number;
  baseCurrency: string;
  exchangeRateDate: string | null;
  missingCurrencies: string[];
  totalSpent: number;
  previousYearSpent: number;
  deltaPercent: number | null;
  averageMonthlySpend: number;
  heaviestPastMonth: string | null;
  heaviestPastMonthAmount: number;
  paymentCount: number;
  activeSubscriptionCount: number;
  monthlySpendSeries: WrappedMonthLoadItem[];
  categoryBreakdown: WrappedCategoryItem[];
  topPriceIncreases: WrappedPriceIncreaseItem[];
  cancelledSavingsInYear: number;
  cancelledAnnualizedSavings: number;
  cancelledServices: WrappedCancelledServiceItem[];
  upcomingYear: number;
  heaviestUpcomingMonth: string | null;
  heaviestUpcomingMonthAmount: number;
  upcomingYearHeatmap: WrappedMonthLoadItem[];
  underReviewCount: number;
  underReviewYearlyPotential: number;
}

export type WrappedPeriodKind = 'Monthly' | 'Yearly';

export interface SendWrappedRequest {
  kind: WrappedPeriodKind;
  year: number;
  month?: number | null;
}

export interface SendWrappedResponse {
  sentCount: number;
  failedCount: number;
}

export const ANALYTICS_QUERY_KEYS = {
  root: ['analytics'] as const,
  whatIf: (subscriptionIds: string[]) => ['analytics', 'what-if', subscriptionIds] as const,
  monthlyWrapped: (year: number, month: number) =>
    ['analytics', 'wrapped', 'monthly', year, month] as const,
  yearlyWrapped: (year: number) => ['analytics', 'wrapped', 'yearly', year] as const,
};

export function useWhatIfQuery(subscriptionIds: string[], enabled: boolean) {
  const sortedIds = [...subscriptionIds].sort();
  return useQuery({
    queryKey: ANALYTICS_QUERY_KEYS.whatIf(sortedIds),
    queryFn: ({ signal }) =>
      apiRequest<WhatIfResponse>('/api/v1/analytics/what-if', {
        method: 'POST',
        body: { subscriptionIds: sortedIds },
        signal,
      }),
    enabled,
    placeholderData: keepPreviousData,
  });
}

export function useMonthlyWrappedQuery(year: number, month: number, enabled: boolean) {
  return useQuery({
    queryKey: ANALYTICS_QUERY_KEYS.monthlyWrapped(year, month),
    queryFn: ({ signal }) =>
      apiRequest<MonthlyWrappedResponse>(
        `/api/v1/analytics/wrapped/monthly?year=${year}&month=${month}`,
        { signal },
      ),
    enabled,
    placeholderData: keepPreviousData,
  });
}

export function useYearlyWrappedQuery(year: number, enabled: boolean) {
  return useQuery({
    queryKey: ANALYTICS_QUERY_KEYS.yearlyWrapped(year),
    queryFn: ({ signal }) =>
      apiRequest<YearlyWrappedResponse>(`/api/v1/analytics/wrapped/yearly?year=${year}`, {
        signal,
      }),
    enabled,
    placeholderData: keepPreviousData,
  });
}

export function useSendWrappedMutation() {
  return useMutation({
    mutationFn: (payload: SendWrappedRequest) =>
      apiRequest<SendWrappedResponse>('/api/v1/analytics/wrapped/send', {
        method: 'POST',
        body: payload,
      }),
  });
}
