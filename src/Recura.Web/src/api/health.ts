import { useQuery } from '@tanstack/react-query';
import { apiGet } from './client';

export interface HealthResponse {
  status: string;
  service: string;
  timestampUtc: string;
}

export function useHealthQuery() {
  return useQuery({
    queryKey: ['health'],
    queryFn: ({ signal }) => apiGet<HealthResponse>('/api/v1/health', signal),
    retry: false,
  });
}
