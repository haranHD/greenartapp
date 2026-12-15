import type { LocationObject } from 'expo-location';
import { failureMessages } from './apiErrors';

export type Rules = { preferred: number; maximum: number; seconds: number; tolerance: number };
export type Preview = { lines: string[]; mismatch: boolean; distance: number; address?: string };
export type Shot = { uri: string; width: number; height: number; fix: ReturnType<typeof metadata> };

export async function permissions(camera: () => Promise<{ granted: boolean }>, location: () => Promise<{ granted: boolean }>) {
  if (!(await camera()).granted) throw Error('Allow camera access in Settings to take photos.');
  if (!(await location()).granted) throw Error('Allow foreground location in Settings to tag this photo.');
}

export function usable(point: LocationObject, rules: Rules, now: number) {
  const { accuracy } = point.coords;
  return accuracy != null && accuracy > 0 && accuracy <= rules.maximum &&
    now >= point.timestamp && now - point.timestamp <= rules.seconds * 1000;
}

export function metadata(id: string, point: LocationObject, now: Date) {
  const { latitude, longitude, accuracy } = point.coords;
  return { id, latitude, longitude, accuracy, mocked: point.mocked ?? null,
    capturedAt: now.toISOString(), offsetMinutes: -now.getTimezoneOffset(), readingAt: new Date(point.timestamp).toISOString() };
}

export function matchLabel(p: Preview) {
  return (p.mismatch ? 'Location mismatch' : 'Location matches') + ' · ' + Math.round(p.distance) + ' m from property';
}

export function gpsRequest<T>(url: string, token: string, data?: FormData | Shot['fix'], progress?: (n: number) => void) {
  return new Promise<T>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open(data ? 'POST' : 'GET', url);
    xhr.timeout = 60000;
    xhr.setRequestHeader('Authorization', 'Bearer ' + token);
    xhr.responseType = 'json';
    xhr.onerror = () => reject(Error(failureMessages.offline));
    xhr.ontimeout = () => reject(Error(failureMessages.timeout));
    xhr.onload = () => xhr.status >= 200 && xhr.status < 300 && xhr.response
      ? resolve(xhr.response) : reject(Error(xhr.response?.error || (xhr.status === 401 ? failureMessages.session : 'GPS request failed. Retry or reopen the draft.')));
    if (data instanceof FormData) {
      xhr.upload.onprogress = e => { if (e.total) progress?.(Math.round(100 * e.loaded / e.total)); };
      xhr.send(data);
    } else {
      xhr.setRequestHeader('Content-Type', 'application/json');
      xhr.send(data ? JSON.stringify(data) : null);
    }
  });
}
