import { Platform, StyleSheet, useWindowDimensions } from 'react-native';
import type { ImageStyle, TextStyle, ViewStyle } from 'react-native';
import { Typography } from './typography';
import { Premium as P } from './premium';

/** Shared presentation primitives for the remaining customer screens. */
export const ScreenUI = {
  canvas: { flex: 1, backgroundColor: P.background },
  content: { width: '100%', maxWidth: 960, alignSelf: 'center', padding: 18, gap: 16 },
  card: { backgroundColor: P.surface, padding: 18, borderRadius: 16, borderWidth: 1, borderColor: P.border, shadowColor: P.violet, shadowOffset: { width: 0, height: 3 }, shadowOpacity: .04, shadowRadius: 10, elevation: 1 },
  heading: { ...Typography.page, color: P.text, letterSpacing: -.5 },
  subtitle: { color: P.secondary, fontSize: 13, lineHeight: 21 },
  eyebrow: { color: '#82601B', fontSize: 10, lineHeight: 16, letterSpacing: .8, fontWeight: '700' },
  section: { color: P.violet, fontSize: 12, lineHeight: 19, fontWeight: '700', letterSpacing: .4 },
  input: { ...(Platform.OS === 'web' ? { outlineColor: P.highlight, outlineOffset: 2 } : {}), minHeight: 48, borderWidth: 1, borderColor: P.border, borderRadius: 11, backgroundColor: '#FDFCFE', paddingHorizontal: 13, paddingVertical: 12, color: P.text, fontSize: 14 },
  chip: { minHeight: 44, borderWidth: 1, borderColor: P.border, borderRadius: 11, backgroundColor: P.lavender, paddingHorizontal: 13, paddingVertical: 10, justifyContent: 'center' },
  chipActive: { backgroundColor: P.violet, borderColor: P.gold },
  chipText: { color: P.secondary, fontSize: 12, lineHeight: 19, fontWeight: '600' },
  chipTextActive: { color: '#FFFFFF', fontWeight: '600' },
  primary: { minHeight: 50, borderRadius: 12, paddingHorizontal: 16, paddingVertical: 12, backgroundColor: P.violet, borderWidth: 1, borderColor: '#806032', flexDirection: 'row', gap: 8, alignItems: 'center', justifyContent: 'center', shadowOpacity: 0, elevation: 0 },
  primaryText: { ...Typography.button, color: '#FFFFFF', textAlign: 'center' },
  secondary: { minHeight: 48, borderRadius: 12, paddingHorizontal: 14, paddingVertical: 12, backgroundColor: P.surface, borderWidth: 1, borderColor: '#DDD0E8', flexDirection: 'row', gap: 8, alignItems: 'center', justifyContent: 'center' },
  secondaryText: { ...Typography.button, color: P.violet, textAlign: 'center' },
} as const;

/** Hook for responsive screen metrics and fluid spacing across phone, foldable & tablet. */
export function useResponsiveLayout() {
  const { width, height, fontScale } = useWindowDimensions();
  const isCompact = width < 370;
  const isMedium = width >= 370 && width < 768;
  const isTablet = width >= 768;
  const isWide = width >= 1024;
  const isStacked = width / fontScale < 380;

  const horizontalPadding = isCompact ? 14 : isTablet ? 24 : 18;
  const cardPadding = isCompact ? 14 : isTablet ? 22 : 18;
  const contentGap = isCompact ? 12 : isTablet ? 20 : 16;

  return {
    width,
    height,
    fontScale,
    isCompact,
    isMedium,
    isTablet,
    isWide,
    isStacked,
    horizontalPadding,
    cardPadding,
    contentGap,
  };
}

type ScreenStyle = ViewStyle | TextStyle | ImageStyle;

/** Compose existing layout-specific styles with the common presentation primitives. */
export function withScreenStyles<T extends Record<string, ScreenStyle>>(base: T, overrides: Partial<Record<keyof T, ScreenStyle>>): T {
  return StyleSheet.create(Object.fromEntries(Object.entries(base).map(([key, value]) => [key, { ...value, ...overrides[key as keyof T] }]))) as T;
}
