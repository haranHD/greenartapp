import { watchSellerPush } from '../services/sellerPush';
import { useEffect, useRef, useState } from 'react';
import { AppState } from 'react-native';
import { SellerStatus, SellerStatusDto } from '@greenart/shared-types';
import { mobileApi } from '../services/api';
import { authService } from '../services/auth';

export function useSellerReview(userId?: string) {
  const [result, setResult] = useState<{ owner: string; data?: SellerStatusDto; error?: string }>();
  const [submission, setSubmission] = useState(0);
  const request = useRef(0);
  const current = result?.owner === userId ? result : undefined;

  const pending = current?.data?.status === SellerStatus.PendingReview;
  useEffect(() => {
    const token = authService.getAccessToken();
    if (pending && token) return watchSellerPush(token, () => setSubmission(value => value + 1));
  }, [pending, userId, current?.data?.application?.version]);

  useEffect(() => {
    if (!userId) {
      setResult(undefined);
      return;
    }
    let timer: ReturnType<typeof setTimeout>;
    const refresh = async () => {
      clearTimeout(timer);
      const id = ++request.current;
      const token = authService.getAccessToken();
      if (!token || AppState.currentState === 'background') return;
      const valid = () => id === request.current && token === authService.getAccessToken();
      try {
        const data = await mobileApi.getMySellerStatus(token);
        if (!valid()) return;
        setResult({ owner: userId, data });
        if (data.status !== SellerStatus.PendingReview) return;
      } catch {
        if (!valid()) return;
        setResult(previous => ({
          owner: userId, data: previous?.owner === userId ? previous.data : undefined,
          error: 'Unable to refresh seller verification. Retrying shortly.',
        }));
      }
      timer = setTimeout(refresh, 30000);
    };
    void refresh();
    const subscription = AppState.addEventListener('change', state => {
      if (state === 'active') void refresh();
    });
    return () => {
      request.current++;
      clearTimeout(timer);
      subscription.remove();
    };
  }, [userId, submission]);

  return {
    sellerStatus: current?.data,
    loadingSellerStatus: !!userId && !current,
    refreshError: current?.error,
    submitted(data: SellerStatusDto) {
      if (userId && data.application?.userId === userId) {
        request.current++;
        setSubmission(value => value + 1);
        setResult({ owner: userId, data });
      }
    },
  };
}
