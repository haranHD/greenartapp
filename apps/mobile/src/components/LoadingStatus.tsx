import { ActivityIndicator, StyleSheet, View } from 'react-native';
import { AppText as Text } from './AppText';
import { Premium } from '../theme/premium';

export function LoadingStatus({ label = 'Loading…' }: { label?: string }) {
  return <View style={styles.row} accessibilityLiveRegion="polite" accessibilityState={{ busy: true }}>
    <ActivityIndicator size="small" color={Premium.violet} />
    <Text style={styles.text}>{label}</Text>
  </View>;
}

const styles = StyleSheet.create({
  row: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 10 },
  text: { color: Premium.secondary, fontSize: 13 },
});
