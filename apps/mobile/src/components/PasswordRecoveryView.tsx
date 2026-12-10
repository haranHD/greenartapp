import { useEffect, useRef, useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, StyleSheet, View } from 'react-native';
import { AppText as Text } from './AppText';
import { FormField } from './FormField';
import { ScreenButton } from './ScreenButton';
import { mobileApi } from '../services/api';
import { ScreenUI } from '../theme/screenUI';
import { Premium } from '../theme/premium';

type RecoveryAction = 'send' | 'verify' | 'reset';

export function PasswordRecoveryView({ initialEmail, onClose, onComplete }: {
  initialEmail: string;
  onClose: () => void;
  onComplete: () => void;
}) {
  const [step, setStep] = useState<'email' | 'code' | 'password'>('email');
  const [email, setEmail] = useState(initialEmail);
  const [code, setCode] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [error, setError] = useState('');
  const [pending, setPending] = useState<RecoveryAction | null>(null);
  const [expiry, setExpiry] = useState<number | null>(null);
  const [resend, setResend] = useState(0);
  const [now, setNow] = useState(Date.now);
  const request = useRef(false);
  const recoveryToken = useRef('');

  useEffect(() => {
    if (step !== 'code') return;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [step]);

  const busy = pending !== null;
  const secondsLeft = expiry === null ? null : Math.max(0, Math.ceil((expiry - now) / 1000));
  const expired = secondsLeft === 0;
  const cooldown = Math.max(0, Math.ceil((resend - now) / 1000));
  const run = async (action: RecoveryAction, perform: () => Promise<void>) => {
    if (request.current) return;
    request.current = true;
    setPending(action);
    setError('');
    try {
      await perform();
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Password recovery is unavailable. Try again.');
    } finally {
      request.current = false;
      setPending(null);
    }
  };

  const send = () => void run('send', async () => {
    const address = email.trim().toLowerCase();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(address)) throw new Error('Enter a valid email address.');
    const timing = await mobileApi.requestPasswordRecovery(address);
    const receivedAt = Date.now();
    setEmail(address);
    setNow(receivedAt);
    setExpiry(timing.expiresIn === undefined ? null : receivedAt + timing.expiresIn * 1000);
    setResend(receivedAt + (timing.resendAfter ?? 0) * 1000);
    setCode('');
    setStep('code');
  });

  const verify = () => {
    if (code.length !== 6) return;
    const submittedAt = Date.now();
    if (expiry !== null && expiry <= submittedAt) {
      setNow(submittedAt);
      return;
    }
    void run('verify', async () => {
      const result = await mobileApi.verifyPasswordRecovery(email, code);
      recoveryToken.current = result.recoveryToken;
      setCode('');
      setStep('password');
    });
  };

  const reset = () => void run('reset', async () => {
    if (newPassword.length < 8) throw new Error('Use at least eight characters.');
    if (newPassword !== confirm) throw new Error('The passwords do not match.');
    await mobileApi.resetPassword(email, recoveryToken.current, newPassword, confirm);
    recoveryToken.current = '';
    setNewPassword('');
    setConfirm('');
    onComplete();
  });

  return <KeyboardAvoidingView style={styles.container} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
    <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={styles.content}>
      <View style={styles.card}>
        <Text accessibilityRole="header" style={ScreenUI.heading}>Reset password</Text>
        {step === 'email' && <>
          <Text style={ScreenUI.subtitle}>Enter your registered email to request a verification code.</Text>
          <FormField label="Email address" value={email} onChangeText={setEmail} keyboardType="email-address"
            textContentType="emailAddress" autoCapitalize="none" maxLength={254} />
          <ScreenButton label="Send verification code" onPress={send} busy={pending === 'send'} />
        </>}
        {step === 'code' && <>
          {expired ? (
            <Text accessibilityLiveRegion="polite" style={ScreenUI.subtitle}>This code expired. Request a new code to continue.</Text>
          ) : (
            <>
              <Text style={ScreenUI.subtitle}>If you use a password for this account, check your inbox for the latest six-digit code.</Text>
              <FormField label="Verification code" value={code}
                onChangeText={value => setCode(value.replace(/\D/g, '').slice(0, 6))}
                inputMode="numeric" textContentType="oneTimeCode" editable={!busy} onSubmitEditing={verify} />
              {secondsLeft !== null && (
                <Text style={ScreenUI.subtitle}>{`Code expires in ${Math.floor(secondsLeft / 60)}:${String(secondsLeft % 60).padStart(2, '0')}`}</Text>
              )}
              <ScreenButton label="Verify code" onPress={verify} busy={pending === 'verify'} disabled={busy || code.length !== 6} />
            </>
          )}
          <ScreenButton label={cooldown ? `Resend in ${cooldown}s` : expired ? 'Send new code' : 'Resend code'}
            variant={expired ? 'primary' : 'text'} onPress={send} busy={pending === 'send'} disabled={busy || cooldown > 0} />
          <ScreenButton label="Change email" variant="text" onPress={() => { setStep('email'); setCode(''); setError(''); }} disabled={busy} />
        </>}
        {step === 'password' && <>
          <Text style={ScreenUI.subtitle}>Choose a new password of at least eight characters.</Text>
          <FormField label="New password" password value={newPassword} onChangeText={setNewPassword} maxLength={128} textContentType="newPassword" />
          <FormField label="Confirm password" password value={confirm} onChangeText={setConfirm} maxLength={128} textContentType="newPassword" />
          <ScreenButton label="Reset password" onPress={reset} busy={pending === 'reset'} />
        </>}
        {!!error && <Text accessibilityRole="alert" style={styles.error}>{error}</Text>}
        <ScreenButton label="Back to sign in" variant="secondary" onPress={onClose} disabled={busy} />
      </View>
    </ScrollView>
  </KeyboardAvoidingView>;
}

const styles = StyleSheet.create({
  container: { flex: 1, backgroundColor: Premium.background },
  content: { flexGrow: 1, justifyContent: 'center', padding: 20 },
  card: { ...ScreenUI.card, alignSelf: 'center', width: '100%', maxWidth: 460, gap: 14 },
  error: { color: '#991B1B', fontSize: 13, lineHeight: 19 },
});
