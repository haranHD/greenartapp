import { Platform } from 'react-native';

const origin = Platform.OS === 'web' && typeof window !== 'undefined'
  ? window.location.origin : 'https://greenartapp-mobile.vercel.app';

export const legalLinks = [
  { label: 'Terms of Service', icon: 'file-text' as const, url: process.env.EXPO_PUBLIC_TERMS_URL || origin + '/terms' },
  { label: 'Privacy Policy', icon: 'shield' as const, url: process.env.EXPO_PUBLIC_PRIVACY_URL || origin + '/privacy' },
];
