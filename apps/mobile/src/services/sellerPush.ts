import { AppState, Platform } from 'react-native';
import Constants from 'expo-constants';
import { mobileApi } from './api';

let registered: string | undefined;

export async function disconnectSellerPush(access: string) {
  const token = registered;
  registered = undefined;
  if (token) await mobileApi.setSellerPush(access, token, false).catch(() => {});
}

export function watchSellerPush(access: string, refresh: () => void) {
  const projectId = Constants.easConfig?.projectId ?? Constants.expoConfig?.extra?.eas?.projectId;
  if (!projectId || Platform.OS === 'web' || Constants.appOwnership === 'expo') return;
  const notifications: typeof import('expo-notifications') = require('expo-notifications');
  let stopped = false;
  let busy = false;
  let retry: ReturnType<typeof setTimeout>;
  const register = async () => {
    if (busy || stopped || AppState.currentState === 'background') return;
    busy = true;
    clearTimeout(retry);
    try {
      if (Platform.OS === 'android') {
        await notifications.setNotificationChannelAsync('seller-review', {
          name: 'Seller verification', importance: notifications.AndroidImportance.HIGH,
          sound: 'default',
        });
      }
      let permission = await notifications.getPermissionsAsync();
      if (!permission.granted && permission.canAskAgain && !stopped) {
        permission = await notifications.requestPermissionsAsync();
      }
      if (!permission.granted || stopped) return;
      const { data } = await notifications.getExpoPushTokenAsync({ projectId });
      if (stopped) return;
      registered = data;
      await mobileApi.setSellerPush(access, data, true);
    } catch {
      if (!stopped) retry = setTimeout(register, 60000);
    } finally {
      busy = false;
    }
  };
  void register();
  const rotated = notifications.addPushTokenListener(() => void register());
  const received = notifications.addNotificationReceivedListener(event => {
    if (event.request.content.data?.type === 'seller-review') refresh();
  });
  const opened = notifications.addNotificationResponseReceivedListener(({ notification }) => {
    if (notification.request.content.data?.type === "seller-review") refresh();
  });
  const active = AppState.addEventListener('change', state => {
    if (state === 'active') void register();
  });
  return () => {
    stopped = true;
    clearTimeout(retry);
    rotated.remove();
    received.remove();
    opened.remove();
    active.remove();
  };
}
