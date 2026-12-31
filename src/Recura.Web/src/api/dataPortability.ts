import { useMutation, useQueryClient } from '@tanstack/react-query';
import { AUTH_QUERY_KEYS } from './auth';
import { apiDownloadFile, apiRequest } from './client';
import { CORE_QUERY_KEYS } from './subscriptions';

export type ImportMode = 'Merge' | 'Replace';

export interface ImportDataRequest {
  mode: ImportMode;
  data: unknown;
}

export interface ImportDataResponse {
  mode: ImportMode;
  categoriesImported: number;
  paymentMethodsImported: number;
  subscriptionsImported: number;
  paymentRecordsImported: number;
  paymentRecordsSkipped: number;
}

export function downloadJsonBackup(): Promise<void> {
  return apiDownloadFile('/api/v1/data/export/json', 'recura-backup.json');
}

export function downloadSubscriptionsCsv(): Promise<void> {
  return apiDownloadFile(
    '/api/v1/data/export/csv?dataset=subscriptions',
    'recura-subscriptions.csv',
  );
}

export function downloadPaymentsCsv(): Promise<void> {
  return apiDownloadFile('/api/v1/data/export/csv?dataset=payments', 'recura-payments.csv');
}

export function useImportDataMutation() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: (payload: ImportDataRequest) =>
      apiRequest<ImportDataResponse>('/api/v1/data/import', {
        method: 'POST',
        body: payload,
      }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: AUTH_QUERY_KEYS.me });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.dashboard });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.subscriptions });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.categories });
      void queryClient.invalidateQueries({ queryKey: CORE_QUERY_KEYS.paymentMethods });
      void queryClient.invalidateQueries({ queryKey: ['calendar'] });
      void queryClient.invalidateQueries({ queryKey: ['price-history'] });
      void queryClient.invalidateQueries({ queryKey: ['analytics'] });
      void queryClient.invalidateQueries({ queryKey: ['budgets'] });
      void queryClient.invalidateQueries({ queryKey: ['settlements'] });
      void queryClient.invalidateQueries({ queryKey: ['payment-records'] });
    },
  });
}
