import { Platform } from 'react-native';

function marker(key: string) {
  const { File, Paths } = require('expo-file-system') as typeof import('expo-file-system');
  return new File(Paths.document, key);
}

export function sellerDismissal(userId: string, noticeId: string) {
  const key = 'greenart_seller_' + encodeURIComponent(JSON.stringify([userId, noticeId]));
  return {
    isDismissed() {
      try {
        return Platform.OS === 'web' ? window.localStorage.getItem(key) === '1' : marker(key).exists;
      } catch {
        return false;
      }
    },
    dismiss() {
      try {
        if (Platform.OS === 'web') window.localStorage.setItem(key, '1');
        else marker(key).create({ overwrite: true });
      } catch {
        console.warn('Could not save seller notice dismissal on this device.');
      }
    },
  };
}
