import { AppleButton, appleToken } from '../services/apple';
import { legalLinks } from '../services/legalLinks';
import { verifyBeforeLogin } from '../services/apiErrors';
import { isExpoGoNative, requestGoogleIdentity } from '../services/googleIdentity';
import { finishGoogleWebSignIn } from '../services/googleWebSignIn';
import { AuthFormLayout } from '../components/AuthFormLayout';
import { PasswordRecoveryView } from '../components/PasswordRecoveryView';
import { ScreenButton } from '../components/ScreenButton';
import { PremiumTabNavigation } from '../components/PremiumTabNavigation';
import { AppText as Text, AppTextInput as TextInput } from '../components/AppText';
import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  View,
  TouchableOpacity,
  ActivityIndicator,
  KeyboardAvoidingView,
  Linking,
  ScrollView,
  StyleSheet,
  Platform,
  Modal,
  type TextInput as NativeTextInput,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Colors } from '../theme/colors';
import { ScreenUI, useResponsiveLayout } from '../theme/screenUI';
import { authService } from '../services/auth';
import { mobileApi } from '../services/api';

interface AuthGatewayScreenProps {
  onSuccess: () => void;
}

type AuthMode = 'login' | 'register';
type RegisterStep = 'details' | 'otp' | 'password';

// Persistent Module-Level Wizard State (Guarantees multi-step wizard never resets on parent re-renders)
let persistentAuthMode: AuthMode = 'login';
let persistentRegisterStep: RegisterStep = 'details';
let persistentFullName = '';
let persistentEmail = '';
let persistentPhone = '';
let persistentOtpCode = '';
let persistentTempToken = '';

export const AuthGatewayScreen: React.FC<AuthGatewayScreenProps> = ({
  onSuccess,
}) => {
  const { cardPadding, isStacked } = useResponsiveLayout();
  const passwordInput = useRef<NativeTextInput>(null);
  const [recoveringPassword, setRecoveringPassword] = useState(false);
  const [authMode, setAuthModeState] = useState<AuthMode>(persistentAuthMode);

  const setAuthMode = (mode: AuthMode) => {
    persistentAuthMode = mode;
    setAuthModeState(mode);
  };

  // Sign In State
  const [loginIdentifier, setLoginIdentifier] = useState('');
  const [loginPassword, setLoginPassword] = useState('');
  const [showLoginPassword, setShowLoginPassword] = useState(false);

  // Register State
  const [registerStep, setRegisterStepState] = useState<RegisterStep>(persistentRegisterStep);

  const setRegisterStep = (step: RegisterStep) => {
    persistentRegisterStep = step;
    setRegisterStepState(step);
  };

  const [regFullName, setRegFullNameState] = useState(persistentFullName);
  const setRegFullName = (val: string) => {
    persistentFullName = val;
    setRegFullNameState(val);
  };

  const [regEmail, setRegEmailState] = useState(persistentEmail);
  const setRegEmail = (val: string) => {
    persistentEmail = val;
    setRegEmailState(val);
  };

  const [regPhone, setRegPhoneState] = useState(persistentPhone);
  const setRegPhone = (val: string) => {
    persistentPhone = val;
    setRegPhoneState(val);
  };

  const [otpCode, setOtpCodeState] = useState(persistentOtpCode);
  const setOtpCode = (val: string) => {
    persistentOtpCode = val;
    setOtpCodeState(val);
  };

  const [tempVerificationToken, setTempVerificationTokenState] = useState(persistentTempToken);
  const setTempVerificationToken = (val: string) => {
    persistentTempToken = val;
    setTempVerificationTokenState(val);
  };

  const [regPassword, setRegPassword] = useState('');
  const [regConfirmPassword, setRegConfirmPassword] = useState('');
  const [showRegPassword, setShowRegPassword] = useState(false);

  // Status & Feedback
  const [loading, setLoading] = useState(false);
  const [focusedField, setFocusedField] = useState<string | null>(null);
  const [resendSeconds, setResendSeconds] = useState(0);
  useEffect(() => {
    if (resendSeconds <= 0) return;
    const timer = setTimeout(() => setResendSeconds((seconds) => seconds - 1), 1000);
    return () => clearTimeout(timer);
  }, [resendSeconds]);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);

  // Backend Connection Diagnostics & Custom Host Modal
  const [showServerModal, setShowServerModal] = useState(false);
  const [serverInputUrl, setServerInputUrl] = useState(mobileApi.getBaseUrl());
  const [testingConn, setTestingConn] = useState(false);
  const [testConnResult, setTestConnResult] = useState<{ success: boolean; message: string } | null>(null);

  const handleTestConnection = async () => {
    setTestingConn(true);
    setTestConnResult(null);
    try {
      const res = await mobileApi.testUrl(serverInputUrl);
      setTestConnResult(res);
    } catch (err: any) {
      setTestConnResult({ success: false, message: err?.message || 'Connection test failed.' });
    } finally {
      setTestingConn(false);
    }
  };

  const handleSaveServerUrl = () => {
    if (!__DEV__) return;
    try {
      mobileApi.setBaseUrl(serverInputUrl);
      setShowServerModal(false);
      setErrorMessage('');
    } catch (error) {
      setTestConnResult({ success: false, message: error instanceof Error ? error.message : 'Enter a valid API address.' });
    }
  };

  // ---------------------------------------------------------------------------
  // Action Handlers
  // ---------------------------------------------------------------------------

  const handlePasswordLogin = async () => {
    if (loading) return;

    const cleanId = loginIdentifier.trim();
    const cleanPwd = loginPassword;

    if (!cleanId || !cleanPwd) {
      setErrorMessage('Please enter your email/username and password.');
      return;
    }

    setLoading(true);
    setErrorMessage(null);
    try {
      await authService.loginWithPassword(cleanId, cleanPwd);
      onSuccess();
    } catch (err: any) {
      setShowLoginPassword(false);
      if (err?.message === verifyBeforeLogin) {
        setLoginPassword('');
        setRegEmail(cleanId.includes('@') ? cleanId : '');
        setRegFullName('');
        setRegPhone('');
        setOtpCode('');
        setTempVerificationToken('');
        setRegisterStep('details');
        setAuthMode('register');
      }
      setErrorMessage(err?.message || 'Login failed. Please check credentials.');
    } finally {
      setLoading(false);
    }
  };

  const completeSocialLogin = useCallback(async (getToken: () => string | null | Promise<string | null>, provider: 'google' | 'apple' = 'google') => {
    setLoading(true);
    setErrorMessage(null);
    try {
      const token = await getToken();
      if (!token) return;
      await authService.loginWithIdentity(token, provider);
      onSuccess();
    } catch (error) {
      setErrorMessage(error instanceof Error ? error.message : 'Sign-in temporarily unavailable.');
    } finally {
      setLoading(false);
    }
  }, [onSuccess]);

  useEffect(() => {
    if (Platform.OS !== 'web' || typeof window === 'undefined') return;
    const result = finishGoogleWebSignIn(window);
    if (!result) return;
    if ('error' in result) {
      setErrorMessage(result.error);
    } else {
      void completeSocialLogin(() => result.idToken);
    }
  }, [completeSocialLogin]);

  const handleGoogleLogin = () => {
    if (!loading) void completeSocialLogin(requestGoogleIdentity);
  };

  const handleRequestOtp = async () => {
    if (!regFullName.trim() || !regEmail.trim()) {
      setErrorMessage('Full name and email address are required.');
      return;
    }

    if (!regEmail.includes('@') || !regEmail.includes('.')) {
      setErrorMessage('Please enter a valid email address.');
      return;
    }

    setLoading(true);
    setErrorMessage(null);
    setSuccessMessage(null);
    try {
      const response = await authService.requestOtp(regEmail.trim(), regFullName.trim(), regPhone.trim() || undefined);
      setSuccessMessage(response.message);
      setResendSeconds(60);
      setOtpCode('');
      setTempVerificationToken('');
      setRegisterStep('otp');
    } catch (err: any) {
      setErrorMessage(err?.message || 'Failed to dispatch verification code. Please try again.');
    } finally {
      setLoading(false);
    }
  };

  const handleVerifyOtp = async () => {
    if (!/^\d{6}$/.test(otpCode.trim())) {
      setErrorMessage('Please enter the complete 6-digit verification code.');
      return;
    }

    setLoading(true);
    setErrorMessage(null);
    setSuccessMessage(null);
    try {
      const token = await authService.verifyOtp(regEmail.trim(), otpCode.trim());
      setTempVerificationToken(token);
      setSuccessMessage('Email verified successfully! Now configure your password.');
      setRegisterStep('password');
    } catch (err: any) {
      setErrorMessage(err?.message || 'Invalid or expired verification code.');
    } finally {
      setLoading(false);
    }
  };

  const handleCompleteRegistration = async () => {
    if (!regPassword || regPassword.length < 6) {
      setErrorMessage('Password must be at least 6 characters long.');
      return;
    }

    if (regPassword !== regConfirmPassword) {
      setErrorMessage('Passwords do not match. Please re-enter.');
      return;
    }

    setLoading(true);
    setErrorMessage(null);
    try {
      await authService.completeRegistration(
        regEmail.trim(),
        regPassword,
        tempVerificationToken,
        regFullName.trim(),
        regPhone.trim() || undefined
      );
      // Reset persistent wizard variables upon successful login
      persistentAuthMode = 'login';
      persistentRegisterStep = 'details';
      persistentFullName = '';
      persistentEmail = '';
      persistentPhone = '';
      persistentOtpCode = '';
      persistentTempToken = '';
      onSuccess();
    } catch (err: any) {
      setErrorMessage(err?.message || 'Failed to complete registration.');
    } finally {
      setLoading(false);
    }
  };

  if (recoveringPassword) {
    return <PasswordRecoveryView initialEmail={loginIdentifier.includes('@') ? loginIdentifier : ''}
      onClose={() => setRecoveringPassword(false)} onComplete={() => {
        setRecoveringPassword(false);
        setErrorMessage('');
        setSuccessMessage('Password reset. Sign in with your new password.');
      }} />;
  }

  return (
    <AuthFormLayout>
      <View style={styles.heroSection}>
        <View style={styles.brandRow}>
          <View style={styles.brandMark} accessible={false} aria-hidden>
            <Text allowFontScaling={false} style={styles.brandInitial}>L</Text>
          </View>
          <Text style={styles.brandName}>Landzo</Text>
        </View>
        <Text accessibilityRole="header" style={styles.heroTitle}>Access your account</Text>
      </View>

      <View style={[styles.authCard, { padding: cardPadding }]}>
        <View style={styles.authNavigationSpacing}>
          <PremiumTabNavigation<AuthMode>
            accessibilityLabel="Account access"
            items={[
              { id: 'login', label: 'Sign in', icon: 'login', disabled: loading },
              { id: 'register', label: 'Create account', icon: 'account-plus-outline', disabled: loading },
            ]}
            activeTab={authMode}
            onTabChange={mode => {
              setAuthMode(mode);
              setErrorMessage(null);
              setSuccessMessage(null);
            }}
          />
        </View>

        {/* Global Error Banner */}
        {errorMessage && (
          <View style={styles.alertError} accessibilityRole="alert" accessibilityLiveRegion="assertive">
            <Text style={styles.alertErrorText}>{errorMessage}</Text>
            {__DEV__ && (errorMessage.includes('reach API') || errorMessage.includes('Network') || errorMessage.includes('network') || errorMessage.includes('failed')) && (
              <TouchableOpacity
                style={styles.errorActionBtn}
                onPress={() => {
                  setServerInputUrl(mobileApi.getBaseUrl());
                  setTestConnResult(null);
                  setShowServerModal(true);
                }}
                activeOpacity={0.8}
              >
                <Text style={styles.errorActionBtnText}>Connection settings</Text>
              </TouchableOpacity>
            )}
          </View>
        )}

        {/* Global Success Banner */}
        {successMessage && (
          <View style={styles.alertSuccess} accessibilityLiveRegion="polite">
            <Text style={styles.alertSuccessText}>{successMessage}</Text>
          </View>
        )}

        {/* ------------------------------------------------------------- */}
        {/* MODE 1: RETURNING USER SIGN IN                                */}
        {/* ------------------------------------------------------------- */}
        {authMode === 'login' && (
          <View>
            <View style={styles.fieldGroup}>
              <Text style={styles.fieldLabel}>Email or Username</Text>
              <TextInput
                accessibilityLabel="Email or username"
                autoComplete="username"
                editable={!loading}
                onFocus={() => setFocusedField('loginIdentifier')}
                onBlur={() => setFocusedField(null)}
                style={[styles.textInput, focusedField === 'loginIdentifier' && styles.inputFocused]}
                placeholder="e.g. yourname@example.com"
                placeholderTextColor="#94A3B8"
                value={loginIdentifier}
                onChangeText={setLoginIdentifier}
                autoCapitalize="none"
                keyboardType="email-address"
                autoCorrect={false}
                returnKeyType="next"
                submitBehavior="submit"
                onSubmitEditing={() => passwordInput.current?.focus()}
              />
            </View>

            <View style={styles.fieldGroup}>
              <View style={styles.labelRow}>
                <Text style={styles.fieldLabel}>Password</Text>
                <TouchableOpacity
                  accessibilityRole="button"
                  accessibilityLabel={showLoginPassword ? 'Hide password' : 'Show password'}
                  style={styles.passwordToggle}
                  hitSlop={4}
                  disabled={loading}
                  onPress={() => setShowLoginPassword(show => !show)}
                >
                  <Text style={styles.showPasswordText}>
                    {showLoginPassword ? 'Hide' : 'Show'}
                  </Text>
                </TouchableOpacity>
              </View>
              <TextInput
                ref={passwordInput}
                accessibilityLabel="Password"
                autoComplete="current-password"
                editable={!loading}
                onFocus={() => setFocusedField('loginPassword')}
                onBlur={() => setFocusedField(null)}
                style={[styles.textInput, focusedField === 'loginPassword' && styles.inputFocused]}
                placeholder="Enter account password"
                placeholderTextColor="#94A3B8"
                value={loginPassword}
                onChangeText={setLoginPassword}
                secureTextEntry={!showLoginPassword}
                returnKeyType="go"
                onSubmitEditing={handlePasswordLogin}
              />
            </View>

            <TouchableOpacity
              style={[styles.primaryBtn, loading && styles.buttonDisabled]}
              onPress={handlePasswordLogin}
              accessibilityRole="button"
              accessibilityLabel={loading ? 'Signing in' : 'Sign in with password'}
              accessibilityState={{ disabled: loading, busy: loading }}
              {...(Platform.OS === 'web' ? { 'aria-busy': loading } : {})}
              disabled={loading}
              activeOpacity={0.85}
            >
              {loading ? (
                <ActivityIndicator color="#FFFFFF" size="small" />
              ) : (
                <Text style={styles.primaryBtnText}>Sign in with password</Text>
              )}
            </TouchableOpacity>

            <ScreenButton label="Forgot Password?" variant="text" disabled={loading} onPress={() => {
              setRecoveringPassword(true);
              setErrorMessage('');
              setSuccessMessage('');
            }} />

            {!isExpoGoNative && <AppleButton onPress={() => {
              if (!loading) void completeSocialLogin(appleToken, 'apple');
            }} />}
            {!isExpoGoNative && (Platform.OS !== 'ios' || !!process.env.EXPO_PUBLIC_GOOGLE_IOS_CLIENT_ID) && <TouchableOpacity
              style={styles.googleBtn}
              onPress={handleGoogleLogin}
              accessibilityRole="button"
              accessibilityLabel="Continue with Google"
              disabled={loading}
              activeOpacity={0.85}
            >
              <View style={styles.googleIconBox} accessible={false} aria-hidden>
                <Text allowFontScaling={false} style={styles.googleIconLetter}>G</Text>
              </View>
              <Text style={styles.googleBtnText}>Continue with Google</Text>
            </TouchableOpacity>}
          </View>
        )}

        {/* ------------------------------------------------------------- */}
        {/* MODE 2: NEW USER REGISTRATION WITH OTP VERIFICATION           */}
        {/* ------------------------------------------------------------- */}
        {authMode === 'register' && (
          <View>
            <Text style={styles.stepCaption}>
              {registerStep === 'details' ? 'STEP 1 OF 3 · YOUR DETAILS' : registerStep === 'otp' ? 'STEP 2 OF 3 · VERIFY EMAIL' : 'STEP 3 OF 3 · SET PASSWORD'}
            </Text>
            <View style={styles.stepBar}>
              {(['details', 'otp', 'password'] as RegisterStep[]).map((step, index) => (
                <View key={step} style={styles.stepGroup} accessibilityLabel={`${index + 1}. ${['Your details', 'Verify email', 'Set password'][index]}${registerStep === step ? ', current step' : ''}`}>
                  <View style={[styles.stepDot, registerStep === step && styles.stepDotActive]}>
                    <Text allowFontScaling={false} style={[styles.stepDotText, registerStep === step && styles.stepDotTextActive]}>{index + 1}</Text>
                  </View>
                  <Text style={[styles.stepLabel, registerStep === step && styles.stepLabelActive]}>{['Details', 'Verify email', 'Password'][index]}</Text>
                </View>
              ))}
            </View>

            {/* Step 1: Contact Details & Request OTP */}
            {registerStep === 'details' && (
              <View>
                <Text style={styles.formHeaderTitle}>Create your account</Text>
                <Text style={styles.formHeaderSubtitle}>
                  Add your details. We will send a code to verify your email.
                </Text>

                <View style={styles.fieldGroup}>
                  <Text style={styles.fieldLabel}>Full Name *</Text>
                  <TextInput
                    accessibilityLabel="Full name"
                    autoComplete="name"
                    editable={!loading}
                    onFocus={() => setFocusedField('regFullName')}
                    onBlur={() => setFocusedField(null)}
                    style={[styles.textInput, focusedField === 'regFullName' && styles.inputFocused]}
                    placeholder="e.g. Ramesh Kannan"
                    placeholderTextColor="#94A3B8"
                    value={regFullName}
                    onChangeText={setRegFullName}
                  />
                </View>

                <View style={styles.fieldGroup}>
                  <Text style={styles.fieldLabel}>Email address *</Text>
                  <TextInput
                    accessibilityLabel="Email address"
                    autoComplete="email"
                    editable={!loading}
                    onFocus={() => setFocusedField('regEmail')}
                    onBlur={() => setFocusedField(null)}
                    style={[styles.textInput, focusedField === 'regEmail' && styles.inputFocused]}
                    placeholder="e.g. yourname@gmail.com"
                    placeholderTextColor="#94A3B8"
                    value={regEmail}
                    onChangeText={setRegEmail}
                    autoCapitalize="none"
                    keyboardType="email-address"
                  />
                </View>

                <View style={styles.fieldGroup}>
                  <Text style={styles.fieldLabel}>Phone Number (Optional)</Text>
                  <TextInput
                    accessibilityLabel="Phone number"
                    autoComplete="tel"
                    editable={!loading}
                    onFocus={() => setFocusedField('regPhone')}
                    onBlur={() => setFocusedField(null)}
                    style={[styles.textInput, focusedField === 'regPhone' && styles.inputFocused]}
                    placeholder="e.g. +91 98765 43210"
                    placeholderTextColor="#94A3B8"
                    value={regPhone}
                    onChangeText={setRegPhone}
                    keyboardType="phone-pad"
                  />
                </View>

                <TouchableOpacity
                  style={[styles.primaryBtn, loading && styles.buttonDisabled]}
                  onPress={handleRequestOtp}
                  accessibilityRole="button"
                  accessibilityLabel="Send verification code"
                  accessibilityState={{ busy: loading }}
                  disabled={loading}
                  activeOpacity={0.85}
                >
                  {loading ? (
                    <ActivityIndicator color="#FFFFFF" size="small" />
                  ) : (
                    <Text style={styles.primaryBtnText}>Send verification code</Text>
                  )}
                </TouchableOpacity>
                <TouchableOpacity
                  accessibilityRole="button"
                  accessibilityLabel="Enter an existing email verification code"
                  disabled={loading || !regEmail.includes('@')}
                  style={styles.resendButton}
                  onPress={() => {
                    setErrorMessage(null);
                    setSuccessMessage('Enter the latest code sent to this email address.');
                    setTempVerificationToken('');
                    setRegisterStep('otp');
                  }}
                >
                  <Text style={styles.resendText}>Already have a code? Enter it</Text>
                </TouchableOpacity>
              </View>
            )}

            {/* Step 2: Enter & Verify 6-digit OTP */}
            {registerStep === 'otp' && (
              <View>
                <Text style={styles.formHeaderTitle}>Verify Your Email</Text>
                <Text style={styles.formHeaderSubtitle}>
                  Enter the 6-digit code sent to <Text style={{ fontWeight: '700', color: Colors.primary }}>{regEmail}</Text>
                </Text>

                <View style={styles.fieldGroup}>
                  <Text style={styles.fieldLabel}>6-Digit Verification Code</Text>
                  <TextInput
                    accessibilityLabel="6-digit verification code"
                    autoComplete="one-time-code"
                    editable={!loading}
                    onFocus={() => setFocusedField('otpCode')}
                    onBlur={() => setFocusedField(null)}
                    style={[styles.textInput, styles.otpInput, focusedField === 'otpCode' && styles.inputFocused]}
                    placeholder="• • • • • •"
                    placeholderTextColor="#CBD5E1"
                    value={otpCode}
                    onChangeText={setOtpCode}
                    keyboardType="number-pad"
                    maxLength={6}
                  />
                </View>

                <TouchableOpacity
                  style={[styles.primaryBtn, loading && styles.buttonDisabled]}
                  onPress={handleVerifyOtp}
                  accessibilityRole="button"
                  accessibilityLabel="Verify email"
                  accessibilityState={{ busy: loading }}
                  disabled={loading}
                  activeOpacity={0.85}
                >
                  {loading ? (
                    <ActivityIndicator color="#FFFFFF" size="small" />
                  ) : (
                    <Text style={styles.primaryBtnText}>Verify email</Text>
                  )}
                </TouchableOpacity>

                <Text style={styles.helperText}>Your code expires in 5 minutes. Check your spam folder if it has not arrived.</Text>
                <TouchableOpacity
                  accessibilityRole="button"
                  disabled={loading || resendSeconds > 0}
                  onPress={handleRequestOtp}
                  style={styles.resendButton}
                >
                  <Text style={[styles.resendText, (loading || resendSeconds > 0) && styles.mutedText]}>
                    {resendSeconds > 0 ? `Resend code in ${resendSeconds}s` : 'Resend verification code'}
                  </Text>
                </TouchableOpacity>
                <View style={[styles.stepBackWrap, isStacked && styles.stackedActions]}>
                  <TouchableOpacity
                    style={styles.stepBackBtn}
                    onPress={() => setRegisterStep('details')}
                    accessibilityRole="button"
                    activeOpacity={0.75}
                  >
                    <Text style={styles.stepBackText}>← Change email or full name</Text>
                  </TouchableOpacity>
                </View>
              </View>
            )}

            {/* Step 3: Configure Password & Finalize */}
            {registerStep === 'password' && (
              <View>
                <Text style={styles.formHeaderTitle}>Choose a password</Text>
                <Text style={styles.formHeaderSubtitle}>
                  Your email is verified. Complete your account setup within 10 minutes.
                </Text>

                <View style={styles.fieldGroup}>
                  <View style={styles.labelRow}>
                    <Text style={styles.fieldLabel}>Create Password *</Text>
                    <TouchableOpacity accessibilityRole="button"
                      accessibilityLabel={showRegPassword ? 'Hide registration password' : 'Show registration password'}
                      style={styles.passwordToggle} hitSlop={4} disabled={loading} onPress={() => setShowRegPassword(show => !show)}>
                      <Text style={styles.showPasswordText}>{showRegPassword ? 'Hide' : 'Show'}</Text>
                    </TouchableOpacity>
                  </View>
                  <TextInput
                    accessibilityLabel="Create password"
                    autoComplete="new-password"
                    editable={!loading}
                    onFocus={() => setFocusedField('regPassword')}
                    onBlur={() => setFocusedField(null)}
                    style={[styles.textInput, focusedField === 'regPassword' && styles.inputFocused]}
                    placeholder="Minimum 6 characters"
                    placeholderTextColor="#94A3B8"
                    value={regPassword}
                    onChangeText={setRegPassword}
                    secureTextEntry={!showRegPassword}
                  />
                </View>

                <View style={styles.fieldGroup}>
                  <Text style={styles.fieldLabel}>Confirm Password *</Text>
                  <TextInput
                    accessibilityLabel="Confirm password"
                    autoComplete="new-password"
                    editable={!loading}
                    onFocus={() => setFocusedField('regConfirmPassword')}
                    onBlur={() => setFocusedField(null)}
                    style={[styles.textInput, focusedField === 'regConfirmPassword' && styles.inputFocused]}
                    placeholder="Re-enter password"
                    placeholderTextColor="#94A3B8"
                    value={regConfirmPassword}
                    onChangeText={setRegConfirmPassword}
                    secureTextEntry={!showRegPassword}
                  />
                </View>

                <TouchableOpacity
                  style={[styles.primaryBtn, loading && styles.buttonDisabled]}
                  onPress={handleCompleteRegistration}
                  accessibilityRole="button"
                  accessibilityLabel="Create account"
                  accessibilityState={{ busy: loading }}
                  disabled={loading}
                  activeOpacity={0.85}
                >
                  {loading ? (
                    <ActivityIndicator color="#FFFFFF" size="small" />
                  ) : (
                    <Text style={styles.primaryBtnText}>Create account</Text>
                  )}
                </TouchableOpacity>

                <View style={[styles.stepBackWrap, isStacked && styles.stackedActions]}>
                  <TouchableOpacity accessibilityRole="button" style={styles.stepBackBtn} onPress={() => { setTempVerificationToken(''); setRegisterStep('details'); }}>
                    <Text style={styles.stepBackText}>Start verification again</Text>
                  </TouchableOpacity>
                  <TouchableOpacity accessibilityRole="button" style={styles.stepBackBtn} onPress={() => setRegisterStep('details')}>
                    <Text style={styles.resendText}>Edit Details</Text>
                  </TouchableOpacity>
                </View>
              </View>
            )}
          </View>
        )}
      </View>
      {/* API Server Configuration Modal */}
      <Modal
        visible={__DEV__ && showServerModal}
        transparent
        animationType="fade"
        onRequestClose={() => setShowServerModal(false)}
      >
        <SafeAreaView style={styles.modalBackdrop}>
          <KeyboardAvoidingView style={styles.modalOverlay} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
            <ScrollView style={styles.modalCard} contentContainerStyle={{ padding: cardPadding }}
              keyboardShouldPersistTaps="handled">
            <View style={styles.modalHeaderRow}>
              <Text style={styles.modalTitle}>API Server Configuration</Text>
              <TouchableOpacity accessibilityRole="button" accessibilityLabel="Close connection settings"
                style={styles.passwordToggle} onPress={() => setShowServerModal(false)}>
                <Text style={styles.modalCloseText}>✕</Text>
              </TouchableOpacity>
            </View>

            <Text style={styles.modalSubtitle}>
              Connect the mobile app directly to your development host, local Wi-Fi IP, or staging server.
            </Text>

            <View style={styles.fieldGroup}>
              <Text style={styles.fieldLabel}>Backend API Base URL</Text>
              <TextInput
                style={styles.textInput}
                value={serverInputUrl}
                onChangeText={setServerInputUrl}
                autoCapitalize="none"
                autoCorrect={false}
                placeholder="e.g. http://192.168.1.15:5039/api/v1"
                placeholderTextColor="#94A3B8"
              />
            </View>

            {/* Live Connection Test Feedback */}
            {testConnResult && (
              <View style={[styles.testResultBox, testConnResult.success ? styles.testSuccess : styles.testFail]}>
                <Text style={testConnResult.success ? styles.testSuccessText : styles.testFailText}>
                  {testConnResult.success ? '✓' : '⚠️'} {testConnResult.message}
                </Text>
              </View>
            )}

            {/* Quick Presets */}
            <Text style={styles.presetLabel}>Quick Presets:</Text>
            <View style={styles.presetRow}>
              <TouchableOpacity
                style={styles.presetChip}
                onPress={() => {
                  setServerInputUrl('http://10.0.2.2:5039/api/v1');
                  setTestConnResult(null);
                }}
              >
                <Text style={styles.presetChipText}>Emulator (10.0.2.2)</Text>
              </TouchableOpacity>

              <TouchableOpacity
                style={styles.presetChip}
                onPress={() => {
                  setServerInputUrl('http://localhost:5039/api/v1');
                  setTestConnResult(null);
                }}
              >
                <Text style={styles.presetChipText}>Localhost:5039</Text>
              </TouchableOpacity>

              <TouchableOpacity
                style={styles.presetChip}
                onPress={() => {
                  setServerInputUrl('https://greenartapp-1.onrender.com/api/v1');
                  setTestConnResult(null);
                }}
              >
                <Text style={styles.presetChipText}>Render Cloud</Text>
              </TouchableOpacity>
            </View>

            {/* Actions */}
            <View style={[styles.modalActionRow, isStacked && styles.stackedActions]}>
              <TouchableOpacity
                style={styles.testBtn}
                onPress={handleTestConnection}
                disabled={testingConn}
              >
                {testingConn ? (
                  <ActivityIndicator size="small" color="#240046" />
                ) : (
                  <Text style={styles.testBtnText}>Test Ping</Text>
                )}
              </TouchableOpacity>

              <TouchableOpacity
                style={styles.saveServerBtn}
                onPress={handleSaveServerUrl}
              >
                <Text style={styles.saveServerBtnText}>Apply & Save</Text>
              </TouchableOpacity>
            </View>
            </ScrollView>
          </KeyboardAvoidingView>
        </SafeAreaView>
      </Modal>
      <View style={{ flexDirection: 'row', flexWrap: 'wrap', justifyContent: 'center', gap: 18 }}>
        {legalLinks.map(({ label, url }) => (
          <TouchableOpacity key={label} accessibilityRole="link" style={{ paddingVertical: 12 }}
            onPress={() => void Linking.openURL(url).catch(() => setErrorMessage('Unable to open ' + label + '.'))}>
            <Text style={{ color: '#50258F', fontSize: 14, textDecorationLine: 'underline' }}>{label}</Text>
          </TouchableOpacity>
        ))}
      </View>
    </AuthFormLayout>
  );
};

const styles = StyleSheet.create({
  heroSection: { alignItems: 'center', gap: 6, paddingHorizontal: 4 },
  brandRow: { flexDirection: 'row', alignItems: 'center', gap: 8, marginBottom: 4 },
  brandMark: { backgroundColor: Colors.primary, width: 34, height: 34, borderRadius: 10, alignItems: 'center', justifyContent: 'center' },
  brandInitial: { color: Colors.gold, fontSize: 20, lineHeight: 24, fontWeight: '700' },
  brandName: { color: Colors.primary, fontSize: 18, fontWeight: '700', flexShrink: 1 },
  heroTitle: { ...ScreenUI.heading, textAlign: 'center' },
  inputFocused: { borderColor: Colors.violetAccent, backgroundColor: Colors.primaryMuted },
  buttonDisabled: { opacity: 0.55 },
  helperText: { fontSize: 12, lineHeight: 19, color: Colors.textSecondary, marginTop: 14 },
  stepGroup: { flex: 1, minWidth: 0, alignItems: 'center', gap: 6 },
  stepLabel: { textAlign: 'center', fontSize: 11, color: Colors.textMuted },
  stepLabelActive: { color: Colors.primary, fontWeight: '700' },
  stepCaption: { fontSize: 10, fontWeight: '700', letterSpacing: 1, color: Colors.textMuted, marginBottom: 16 },
  resendButton: { minHeight: 44, alignItems: 'center', justifyContent: 'center', marginTop: 8 },
  mutedText: { color: Colors.textMuted },
  authCard: { ...ScreenUI.card, width: '100%', borderRadius: 18 },
  authNavigationSpacing: { marginBottom: 14 },
  alertError: {
    backgroundColor: '#FEF2F2',
    borderWidth: 1,
    borderColor: '#FECACA',
    borderRadius: 8,
    padding: 10,
    marginBottom: 14,
  },
  alertErrorText: {
    color: '#B91C1C',
    fontSize: 12,
    fontWeight: '600',
    lineHeight: 17,
  },
  alertSuccess: {
    backgroundColor: '#F0FDF4',
    borderWidth: 1,
    borderColor: '#BBF7D0',
    borderRadius: 8,
    padding: 10,
    marginBottom: 14,
  },
  alertSuccessText: {
    color: '#15803D',
    fontSize: 12,
    fontWeight: '600',
    lineHeight: 17,
  },
  formHeaderTitle: {
    fontSize: 24,
    fontWeight: '700',
    color: '#1E1B4B',
    marginBottom: 4,
  },
  formHeaderSubtitle: {
    fontSize: 12,
    color: '#64748B',
    marginBottom: 16,
    lineHeight: 17,
  },
  fieldGroup: {
    marginBottom: 14,
  },
  labelRow: {
    gap: 8,
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
  },
  fieldLabel: {
    fontSize: 12,
    fontWeight: '700',
    color: '#334155',
    marginBottom: 5,
    flexShrink: 1,
  },
  passwordToggle: { minHeight: 40, minWidth: 48, justifyContent: 'center', alignItems: 'center' },
  showPasswordText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#581C87',
  },
  textInput: { ...ScreenUI.input, fontSize: 16 },
  otpInput: {
    fontSize: 20,
    fontWeight: '800',
    letterSpacing: 6,
    textAlign: 'center',
    color: '#240046',
    backgroundColor: '#FAF5FF',
    borderColor: '#D4AF37',
  },
  primaryBtn: { ...ScreenUI.primary, marginTop: 2 },
  primaryBtnText: { ...ScreenUI.primaryText, flexShrink: 1 },
  googleBtn: {
    minHeight: 48,
    marginTop: 6,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: '#FFFFFF',
    borderWidth: 1.2,
    borderColor: '#E2E8F0',
    borderRadius: 10,
    paddingVertical: 10,
    paddingHorizontal: 12,
    gap: 8,
  },
  googleIconBox: {
    width: 20,
    height: 20,
    flexShrink: 0,
    borderRadius: 10,
    backgroundColor: '#4285F4',
    alignItems: 'center',
    justifyContent: 'center',
  },
  googleIconLetter: {
    color: '#FFFFFF',
    fontSize: 12,
    fontWeight: '900',
  },
  googleBtnText: { ...ScreenUI.secondaryText, flexShrink: 1 },
  stepBar: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    marginBottom: 16,
  },
  stepDot: {
    width: 24,
    height: 24,
    borderRadius: 12,
    backgroundColor: '#E2E8F0',
    alignItems: 'center',
    justifyContent: 'center',
  },
  stepDotActive: {
    backgroundColor: '#240046',
  },
  stepDotText: {
    fontSize: 11,
    fontWeight: '800',
    color: '#64748B',
  },
  stepDotTextActive: {
    color: '#FFFFFF',
  },
  stepLine: {
    flexBasis: 24,
    flexShrink: 1,
    height: 2,
    backgroundColor: '#E2E8F0',
    marginHorizontal: 4,
  },
  stepLineActive: {
    backgroundColor: '#D4AF37',
  },
  devHintBanner: {
    backgroundColor: '#FEFCE8',
    borderWidth: 1,
    borderColor: '#FDE68A',
    borderRadius: 8,
    padding: 8,
    marginBottom: 12,
  },
  devHintTitle: {
    fontSize: 10.5,
    fontWeight: '700',
    color: '#92400E',
  },
  devHintCode: {
    fontSize: 13,
    fontWeight: '800',
    color: '#B45309',
    marginTop: 2,
  },
  stackedActions: { flexDirection: 'column', alignItems: 'stretch' },
  stepBackWrap: {
    gap: 8,
    flexWrap: 'wrap',
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginTop: 14,
    paddingHorizontal: 2,
  },
  stepBackBtn: {
    minHeight: 44,
    justifyContent: 'center',
    paddingVertical: 6,
    paddingHorizontal: 10,
    borderRadius: 8,
    backgroundColor: '#F1F5F9',
    borderWidth: 1,
    borderColor: '#CBD5E1',
  },
  stepBackText: {
    fontSize: 12.5,
    color: '#0F172A',
    fontWeight: '700',
  },
  resendText: {
    fontSize: 11.5,
    color: '#581C87',
    fontWeight: '700',
  },
  errorActionBtn: {
    marginTop: 8,
    backgroundColor: '#FFFFFF',
    borderWidth: 1,
    borderColor: '#DC2626',
    borderRadius: 8,
    paddingVertical: 6,
    paddingHorizontal: 12,
    alignSelf: 'flex-start',
  },
  errorActionBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#DC2626',
  },
  serverPillBtn: {
    flexDirection: 'row',
    alignItems: 'center',
    marginTop: 18,
    backgroundColor: '#F3E8FF',
    borderWidth: 1,
    borderColor: Colors.border,
    borderRadius: 8,
    paddingVertical: 6,
    paddingHorizontal: 14,
    gap: 6,
  },
  serverPillDot: {
    width: 7,
    height: 7,
    borderRadius: 3.5,
    backgroundColor: '#22C55E',
  },
  serverPillLabel: {
    fontSize: 11,
    fontWeight: '700',
    color: '#6B21A8',
  },
  serverPillHost: {
    fontSize: 11,
    color: '#4B5563',
    maxWidth: 160,
  },
  serverPillAction: {
    fontSize: 11,
    fontWeight: '700',
    color: '#6B21A8',
    marginLeft: 4,
  },
  modalBackdrop: { flex: 1, backgroundColor: 'rgba(15, 23, 42, 0.6)' },
  modalOverlay: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    padding: 20,
  },
  modalCard: {
    flexGrow: 0,
    flexShrink: 1,
    width: '100%',
    maxWidth: 460,
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 8 },
    shadowOpacity: 0.08,
    shadowRadius: 16,
    elevation: 10,
  },
  modalHeaderRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: 6,
  },
  modalTitle: {
    flexShrink: 1,
    fontSize: 24,
    fontWeight: '700',
    color: '#240046',
  },
  modalCloseText: {
    fontSize: 18,
    fontWeight: '700',
    color: '#64748B',
    padding: 4,
  },
  modalSubtitle: {
    fontSize: 12,
    color: '#64748B',
    lineHeight: 16,
    marginBottom: 16,
  },
  testResultBox: {
    borderRadius: 8,
    padding: 10,
    marginTop: 6,
    marginBottom: 12,
  },
  testSuccess: {
    backgroundColor: '#ECFDF5',
    borderWidth: 1,
    borderColor: '#A7F3D0',
  },
  testSuccessText: {
    fontSize: 12,
    fontWeight: '700',
    color: '#065F46',
  },
  testFail: {
    backgroundColor: '#FEF2F2',
    borderWidth: 1,
    borderColor: '#FECACA',
  },
  testFailText: {
    fontSize: 12,
    fontWeight: '700',
    color: '#991B1B',
  },
  presetLabel: {
    fontSize: 11,
    fontWeight: '700',
    color: '#475569',
    marginTop: 8,
    marginBottom: 6,
  },
  presetRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 6,
    marginBottom: 18,
  },
  presetChip: {
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#D8B4FE',
    borderRadius: 8,
    paddingVertical: 5,
    paddingHorizontal: 10,
  },
  presetChipText: {
    fontSize: 10.5,
    fontWeight: '600',
    color: '#581C87',
  },
  modalActionRow: {
    flexDirection: 'row',
    gap: 10,
  },
  testBtn: {
    flex: 1,
    paddingVertical: 12,
    borderRadius: 10,
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#D4AF37',
    alignItems: 'center',
    justifyContent: 'center',
  },
  testBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#240046',
  },
  saveServerBtn: {
    flex: 1.3,
    paddingVertical: 12,
    borderRadius: 10,
    backgroundColor: '#240046',
    borderWidth: 1,
    borderColor: '#D4AF37',
    alignItems: 'center',
    justifyContent: 'center',
  },
  saveServerBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#FFFFFF',
  },
  demoFillBtn: {
    alignSelf: 'center',
    paddingVertical: 8,
    paddingHorizontal: 12,
    marginTop: 10,
    backgroundColor: '#F8FAFC',
    borderRadius: 8,
    borderWidth: 1,
    borderColor: '#E2E8F0',
  },
  demoFillBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#64748B',
  },
});

