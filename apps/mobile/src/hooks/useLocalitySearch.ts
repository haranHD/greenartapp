import { deviceSuggestions } from '../services/deviceGeocoding';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { mobileApi, LocalityApiError } from '../services/api';
import { LocalitySearchController, LocalitySearchState } from '../services/localitySearchController';

export function useLocalitySearch(query: string) {
  const [state, setState] = useState<LocalitySearchState>({ query: '', suggestions: [], isLoading: false, error: null });
  const [retryRevision, setRetryRevision] = useState(0);
  const controller = useMemo(() => new LocalitySearchController(async (text, signal) => {
    try {
      return await mobileApi.searchLocalities(text, signal);
    } catch (error) {
      if (error instanceof LocalityApiError && error.code?.startsWith('geocoding_')) {
        const candidates = await deviceSuggestions(text, signal);
        if (candidates.length) return candidates;
      }
      throw error;
    }
  }, setState), []);
  useEffect(() => {
    controller.update(query);
    return () => controller.cancel();
  }, [query, retryRevision, controller]);
  const retry = useCallback(() => setRetryRevision(value => value + 1), []);
  // Never expose results from the previous query while React schedules the effect.
  const current = state.query === query ? state : { query, suggestions: [], isLoading: query.trim().length >= 2, error: null };
  return { ...current, retry };
}
