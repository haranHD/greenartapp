import type { ReactNode } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, StyleSheet, View } from 'react-native';
import { useResponsiveLayout } from '../theme/screenUI';
import { Premium } from '../theme/premium';

export function AuthFormLayout({ children }: { children: ReactNode }) {
  const { height, horizontalPadding } = useResponsiveLayout();
  const short = height < 700;
  return (
    <KeyboardAvoidingView style={styles.container} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <ScrollView
        keyboardShouldPersistTaps="handled"
        keyboardDismissMode={Platform.OS === 'ios' ? 'interactive' : 'on-drag'}
        contentContainerStyle={[styles.content, {
          paddingHorizontal: horizontalPadding,
          paddingVertical: short ? 12 : 24,
        }]}
      >
        <View style={[styles.frame, !short && styles.centered]}>{children}</View>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, backgroundColor: Premium.background },
  content: { flexGrow: 1, alignItems: 'center' },
  frame: { width: '100%', maxWidth: 460, flexShrink: 0, gap: 16 },
  centered: { marginVertical: 'auto' },
});
