import { AppText as Text } from './AppText';
import React from 'react';
import { View, TouchableOpacity, StyleSheet, useWindowDimensions } from 'react-native';
import Feather from '@expo/vector-icons/Feather';
import { Premium } from '../theme/premium';

export interface AppHeaderProps {
  isHealthy: boolean;
  healthStatus?: string;
  onPressProfile?: () => void;
  user?: { fullName?: string; email?: string } | null;
}

export const AppHeader: React.FC<AppHeaderProps> = ({ isHealthy, healthStatus, onPressProfile }) => {
  const { width, fontScale } = useWindowDimensions();
  const compact = width / fontScale < 380;
  const status = isHealthy ? 'Service online' : healthStatus === 'Degraded' ? 'Limited service' : healthStatus ? 'Service unavailable' : 'Connecting';

  return (
    <View style={[styles.header, compact && { paddingHorizontal: 14 }]}>
      <View style={styles.inner}>
        <View style={styles.brandRow}>
          <View accessibilityElementsHidden importantForAccessibility="no-hide-descendants" aria-hidden style={styles.brandMark}>
            <Text allowFontScaling={false} style={styles.brandInitial}>L</Text>
          </View>
          <View style={styles.brandTextCol}>
            <Text style={styles.brandTitle}>Landzo</Text>
            <Text style={styles.brandSubtitle}>Property Insights</Text>
          </View>
        </View>

        <View style={styles.controls}>
          <View accessibilityLabel={status} style={styles.status}>
            <View style={[styles.dot, { backgroundColor: isHealthy ? '#34805A' : '#94733A' }]} />
            {!compact && <Text style={styles.statusText}>{status}</Text>}
          </View>
          {onPressProfile && (
            <TouchableOpacity
              accessibilityRole="button"
              accessibilityLabel="Open your profile"
              onPress={onPressProfile}
              accessibilityHint="View your account and settings"
              style={styles.account}
            >
              <Feather accessible={false} name="user" size={18} color={Premium.violet} />
            </TouchableOpacity>
          )}
        </View>
      </View>
    </View>
  );
};

const styles = StyleSheet.create({
  header: {
    backgroundColor: '#FFFFFF',
    minHeight: 56,
    borderBottomWidth: 1,
    borderBottomColor: Premium.border,
    paddingHorizontal: 16,
    paddingVertical: 8,
    justifyContent: 'center',
  },
  inner: {
    width: '100%',
    maxWidth: 1080,
    alignSelf: 'center',
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: 10,
  },
  brandRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 10,
    flexShrink: 1,
  },
  brandMark: {
    width: 34,
    height: 34,
    borderRadius: 10,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: Premium.violet,
    flexShrink: 0,
  },
  brandInitial: {
    color: '#C9A34E',
    fontSize: 20,
    lineHeight: 24,
    fontWeight: '800',
  },
  brandTextCol: {
    justifyContent: 'center',
    flexShrink: 1,
  },
  brandTitle: {
    fontSize: 18,
    lineHeight: 21,
    fontWeight: '800',
    color: Premium.violet,
    letterSpacing: -0.2,
  },
  brandSubtitle: {
    fontSize: 10,
    lineHeight: 13,
    fontWeight: '600',
    color: '#82601B',
    textTransform: 'uppercase',
    letterSpacing: 0.5,
  },
  controls: {
    flexShrink: 0,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 10,
  },
  status: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 6,
  },
  dot: {
    width: 6,
    height: 6,
    borderRadius: 3,
  },
  statusText: {
    fontSize: 11,
    color: Premium.secondary,
  },
  account: {
    width: 36,
    height: 36,
    backgroundColor: Premium.lavender,
    borderRadius: 10,
    alignItems: 'center',
    justifyContent: 'center',
  },
});
