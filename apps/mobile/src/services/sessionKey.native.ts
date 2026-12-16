import * as SecureStore from 'expo-secure-store';

const key = 'greenart_auth_refresh_token';
export const readSession = () => SecureStore.getItemAsync(key).catch(() => null);
export async function writeSession(refresh: string | null) {
  try {
    if (refresh) {
      await SecureStore.setItemAsync(key, refresh, { keychainAccessible: SecureStore.WHEN_UNLOCKED_THIS_DEVICE_ONLY });
    } else await SecureStore.deleteItemAsync(key);
  } catch {
    // Keep the current session in RAM only. Don't leave an earlier account's token.
    await SecureStore.deleteItemAsync(key).catch(() => {});
  }
}
