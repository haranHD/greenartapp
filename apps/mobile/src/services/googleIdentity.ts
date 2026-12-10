import { Platform, TurboModuleRegistry } from 'react-native';
import Constants, { ExecutionEnvironment } from 'expo-constants';
import { randomUUID } from 'expo-crypto';

export const isExpoGoNative = Platform.OS !== 'web' && Constants.executionEnvironment === ExecutionEnvironment.StoreClient;

const obtainWebGoogleIdToken = (clientId: string): Promise<string> => {
    return new Promise((resolve, reject) => {
      if (typeof window === 'undefined') {
        reject(new Error('Google Sign-In is only available in a browser session.'));
        return;
      }

      const redirectUri = window.location.origin;
      const nonce = randomUUID();
      const state = randomUUID();
      const authUrl =
        `https://accounts.google.com/o/oauth2/v2/auth` +
        `?client_id=${encodeURIComponent(clientId)}` +
        `&redirect_uri=${encodeURIComponent(redirectUri)}` +
        `&response_type=id_token` +
        `&scope=${encodeURIComponent('openid email profile')}` +
        `&nonce=${encodeURIComponent(nonce)}` +
        `&state=${encodeURIComponent(state)}` +
        `&prompt=select_account`;

      const width = 500;
      const height = 620;
      const left = Math.max(0, Math.round((window.screenX || 0) + ((window.outerWidth || 1024) - width) / 2));
      const top = Math.max(0, Math.round((window.screenY || 0) + ((window.outerHeight || 768) - height) / 2));
      const popup = window.open(
        authUrl,
        'greenart_google_signin',
        `width=${width},height=${height},left=${left},top=${top},popup=yes`
      );

      if (!popup) {
        reject(new Error('Popup was blocked by the browser. Please allow popups and try again.'));
        return;
      }

      const startedAt = Date.now();
      const timer = window.setInterval(() => {
        try {
          if (popup.closed) {
            window.clearInterval(timer);
            reject(new Error('Google Sign-In was cancelled.'));
            return;
          }

          if (Date.now() - startedAt > 120_000) {
            window.clearInterval(timer);
            popup.close();
            reject(new Error('Google Sign-In timed out. Please try again.'));
            return;
          }

          const popupHref = popup.location?.href;
          if (!popupHref || new URL(popupHref).origin !== redirectUri) {
            return;
          }

          const hash = popup.location.hash || '';
          const search = popup.location.search || '';
          const params = new URLSearchParams(hash.startsWith('#') ? hash.slice(1) : search);
          const idToken = params.get('id_token');
          const oauthError = params.get('error');

          if (idToken && params.get('state') === state) {
            window.clearInterval(timer);
            popup.close();
            resolve(idToken);
          } else if (oauthError || idToken) {
            window.clearInterval(timer);
            popup.close();
            reject(new Error('Google sign-in could not be confirmed. Please try again.'));
          }
        } catch {
          // Cross-origin while user is on accounts.google.com; keep polling until redirected back.
        }
      }, 250);
    });
  };

export async function requestGoogleIdentity(interactiveOnly = false): Promise<string | null> {
  if (__DEV__ && !interactiveOnly && Platform.OS === 'web' &&
      typeof (window as any).googleIdToken === 'string' && (window as any).googleIdToken.trim()) {
    return (window as any).googleIdToken.trim();
  }
  const webClientId = process.env.EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID?.trim();
  if (!webClientId) throw new Error('Google sign-in is temporarily unavailable.');
  if (Platform.OS === 'web') return obtainWebGoogleIdToken(webClientId);
  if (isExpoGoNative) {
    throw new Error('Google sign-in requires the GreenArt Android or iOS build. You can sign in with email in Expo Go.');
  }
  if (!TurboModuleRegistry.get('RNGoogleSignin')) {
    throw new Error('This build is missing Google sign-in. Install an updated GreenArt build.');
  }
  try {
    const { GoogleSignin, statusCodes }: typeof import('@react-native-google-signin/google-signin') =
      require('@react-native-google-signin/google-signin');
    GoogleSignin.configure({ webClientId, offlineAccess: false });
    if (Platform.OS === 'android') await GoogleSignin.hasPlayServices({ showPlayServicesUpdateDialog: true });
    try {
      if (interactiveOnly) await GoogleSignin.signOut();
      const result = await GoogleSignin.signIn();
      return result.idToken ?? null;
    } catch (error) {
      if ((error as { code?: string })?.code === statusCodes.SIGN_IN_CANCELLED) return null;
      throw error;
    }
  } catch {
    throw new Error('Google sign-in is temporarily unavailable. Please try again.');
  }
}
