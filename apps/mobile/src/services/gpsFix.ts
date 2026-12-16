export interface DeviceLocationResult {
  latitude: number;
  longitude: number;
  accuracy?: number;
  timestamp: number;
}

interface Reading {
  coords: { latitude: number; longitude: number; accuracy: number | null };
  timestamp: number;
}

type Watch = (
  onReading: (position: Reading) => void,
  onError: (denied?: boolean) => void,
) => Promise<{ remove(): void }>;

export type FixResult =
  | { success: true; status: 'granted'; location: DeviceLocationResult }
  | { success: false; status: 'denied' | 'unavailable'; errorMessage: string };

export function collectGpsFix(watch: Watch, signal?: AbortSignal): Promise<FixResult> {
  return new Promise(resolve => {
    const started = Date.now();
    let subscription: Awaited<ReturnType<Watch>> | undefined;
    let best: DeviceLocationResult | undefined;
    let settled = false;
    let timer = setTimeout(() => finish(), 15000);
    const cancel = () => finish(false, true);

    function finish(denied = false, cancelled = false) {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      signal?.removeEventListener('abort', cancel);
      subscription?.remove();
      if (!denied && !cancelled && best && Date.now() - best.timestamp <= 10000) {
        resolve({ success: true, status: 'granted', location: best });
      } else {
        resolve({
          success: false, status: denied ? 'denied' : 'unavailable',
          errorMessage: denied ? 'Allow location access or place the pin manually.'
            : 'No fresh location found. Try again outdoors or place the pin manually.',
        });
      }
    }

    function sample({ coords, timestamp }: Reading) {
      const { latitude, longitude, accuracy } = coords;
      const now = Date.now();
      if (settled || !Number.isFinite(timestamp) || timestamp < started - 1000 ||
          timestamp < now - 5000 || timestamp > now + 1000 ||
          !Number.isFinite(latitude) || Math.abs(latitude) > 90 ||
          !Number.isFinite(longitude) || Math.abs(longitude) > 180) return;
      const metres = accuracy != null && Number.isFinite(accuracy) && accuracy > 0 ? accuracy : undefined;
      if (!best) {
        // Give a coarse first fix four seconds to improve without extending the total deadline.
        clearTimeout(timer);
        timer = setTimeout(() => finish(), Math.min(4000, Math.max(0, started + 15000 - now)));
      } else if ((metres ?? Infinity) > (best.accuracy ?? Infinity) ||
                 (metres === best.accuracy && timestamp <= best.timestamp)) return;
      best = { latitude, longitude, accuracy: metres, timestamp };
      if (metres !== undefined && metres <= 5) finish();
    }

    if (signal?.aborted) return cancel();
    signal?.addEventListener('abort', cancel, { once: true });
    // Native callbacks may arrive before Expo returns the subscription.
    watch(sample, finish).then(handle => {
      if (settled) handle.remove();
      else subscription = handle;
    }, () => finish());
  });
}
