import { useState } from 'react';
import { StyleSheet, View, type TextInputProps } from 'react-native';
import { AppText as Text, AppTextInput } from './AppText';
import { ScreenButton } from './ScreenButton';
import { ScreenUI } from '../theme/screenUI';
import { Premium } from '../theme/premium';

interface Props extends TextInputProps {
  label: string;
  password?: boolean;
  message?: string;
}

export function FormField({ label, password, message, style, ...props }: Props) {
  const [show, setShow] = useState(false);
  return <View style={styles.group}>
    <Text style={styles.label}>{label}</Text>
    <View style={styles.row}>
      <AppTextInput {...props} accessibilityLabel={label} secureTextEntry={password ? !show : props.secureTextEntry}
        style={[ScreenUI.input, styles.input, props.multiline && styles.multiline, style]} />
      {password && <ScreenButton label={show ? 'Hide' : 'Show'} accessibilityLabel={`${show ? 'Hide' : 'Show'} ${label.toLowerCase()}`}
        variant="text" onPress={() => setShow(value => !value)} />}
    </View>
    {message && <Text accessibilityRole="alert" style={styles.error}>{message}</Text>}
  </View>;
}

const styles = StyleSheet.create({
  group: { gap: 6 },
  label: { color: Premium.text, fontSize: 13, fontWeight: '600' },
  row: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  input: { flexGrow: 1, flexBasis: 0, minWidth: 0, paddingHorizontal: 14 },
  multiline: { minHeight: 96, textAlignVertical: 'top' },
  error: { color: '#991B1B', fontSize: 12 },
});
