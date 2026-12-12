import { ActivityIndicator, StyleSheet } from 'react-native';
import { AppText as Text } from './AppText';
import { PremiumPressable } from './PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import { Premium } from '../theme/premium';
import { ScreenUI } from '../theme/screenUI';

interface Props {
  label: string;
  onPress: () => void;
  variant?: 'primary' | 'secondary' | 'outline' | 'text' | 'compact' | 'icon' | 'destructive';
  accessibilityLabel?: string;
  busy?: boolean;
  disabled?: boolean;
}

export function ScreenButton({ label, onPress, variant = 'primary', busy, disabled, accessibilityLabel }: Props) {
  const { reduced } = useReducedMotion();
  const primary = variant === 'primary' || variant === 'destructive';
  return (
    <PremiumPressable
      onPress={onPress} reducedMotion={reduced}
      style={[primary ? styles.primary : styles.secondary, styles[variant]]}
      accessibilityLabel={accessibilityLabel ?? label} accessibilityState={{ busy }}
      disabled={disabled || busy}
    >
      {busy && <ActivityIndicator size="small" color={primary ? '#FFFFFF' : Premium.violet} />}
      <Text style={[primary ? ScreenUI.primaryText : ScreenUI.secondaryText, styles.label]}>{label}</Text>
    </PremiumPressable>
  );
}

const styles = StyleSheet.create({
  primary: { ...ScreenUI.primary, minHeight: 50, paddingVertical: 10 },
  secondary: { ...ScreenUI.secondary, minHeight: 48, paddingVertical: 10 },
  label: { flexShrink: 1 },
  compact: { minHeight: 48, minWidth: 48, paddingHorizontal: 12, paddingVertical: 6 },
  outline: { backgroundColor: 'transparent' },
  text: { backgroundColor: 'transparent', borderColor: 'transparent', minWidth: 48, paddingHorizontal: 8 },
  icon: { minHeight: 48, minWidth: 48, paddingHorizontal: 8 },
  destructive: { backgroundColor: '#9D2433', borderColor: '#9D2433' },
});
