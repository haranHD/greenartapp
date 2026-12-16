import React, { useEffect, useState } from 'react';
import * as Apple from 'expo-apple-authentication';
import { mobileApi } from './api';

export function AppleButton({ onPress }: { onPress: () => void }) {
  const [available, setAvailable] = useState(false);
  useEffect(() => { void Apple.isAvailableAsync().then(setAvailable).catch(() => {}); }, []);
  return available ? <Apple.AppleAuthenticationButton
    buttonStyle={Apple.AppleAuthenticationButtonStyle.BLACK}
    buttonType={Apple.AppleAuthenticationButtonType.CONTINUE}
    cornerRadius={12} style={{ height: 50, width: '100%' }} onPress={onPress} /> : null;
}

export async function appleToken() {
  const nonce = await mobileApi.appleChallenge();
  try {
    const credential = await Apple.signInAsync({ nonce, requestedScopes: [Apple.AppleAuthenticationScope.EMAIL] });
    if (!credential.identityToken) throw new Error('Apple could not confirm your identity.');
    return credential.identityToken;
  } catch (error: any) {
    if (error.code === 'ERR_REQUEST_CANCELED') return null;
    throw error;
  }
}
