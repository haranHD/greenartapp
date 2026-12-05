import { AppText as Text, AppTextInput as TextInput } from '../components/AppText';
import React, { useEffect, useState } from 'react';
import {
  View,
  TouchableOpacity,
  ActivityIndicator,
  ScrollView,
  StyleSheet,
  Platform,
  Modal,
  useWindowDimensions,
} from 'react-native';
import { Colors } from '../theme/colors';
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
  const { width } = useWindowDimensions();
  const isCompact = width < 370;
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
    mobileApi.setBaseUrl(serverInputUrl);
    setErrorMessage(null);
    setShowServerModal(false);
    setSuccessMessage(`API host updated to: ${mobileApi.getBaseUrl()}`);
  };

  // ---------------------------------------------------------------------------
  // Action Handlers
  // ---------------------------------------------------------------------------

  const handlePasswordLogin = async () => {
    const cleanId = loginIdentifier.trim();
    const cleanPwd = loginPassword.trim();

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
      setErrorMessage(err?.message || 'Login failed. Please check credentials.');
    } finally {
      setLoading(false);
    }
  };

  const obtainWebGoogleIdToken = (clientId: string): Promise<string> => {
    return new Promise((resolve, reject) => {
      if (typeof window === 'undefined') {
        reject(new Error('Google Sign-In is only available in a browser session.'));
        return;
      }

      const redirectUri = window.location.origin;
      const nonce = `${Date.now()}-${Math.random().toString(36).slice(2, 12)}`;
      const authUrl =
        `https://accounts.google.com/o/oauth2/v2/auth` +
        `?client_id=${encodeURIComponent(clientId)}` +
        `&redirect_uri=${encodeURIComponent(redirectUri)}` +
        `&response_type=id_token` +
        `&scope=${encodeURIComponent('openid email profile')}` +
        `&nonce=${encodeURIComponent(nonce)}` +
        `&prompt=select_account`;

      const width = 500;
      const height = 620;
      const left = Math.max(0, Math.round((window.screenX || 0) + ((window.outerWidth || 1024) - width) / 2));
      const top = Math.max(0, Math.round((window.screenY || 0) + ((window.outerHeight || 768) - height) / 2));
      const popup = window.open(
        authUrl,
        'greenart_google_signin',
        `width=${width},height=${height},left=${left},top=${top},popup=yes`
      );

      if (!popup) {
        reject(new Error('Popup was blocked by the browser. Please allow popups and try again.'));
        return;
      }

      const startedAt = Date.now();
      const timer = window.setInterval(() => {
        try {
          if (popup.closed) {
            window.clearInterval(timer);
            reject(new Error('Google Sign-In was cancelled.'));
            return;
          }

          if (Date.now() - startedAt > 120_000) {
            window.clearInterval(timer);
            popup.close();
            reject(new Error('Google Sign-In timed out. Please try again.'));
            return;
          }

          const popupHref = popup.location?.href;
          if (!popupHref || !popupHref.startsWith(redirectUri)) {
            return;
          }

          const hash = popup.location.hash || '';
          const search = popup.location.search || '';
          const params = new URLSearchParams(hash.startsWith('#') ? hash.slice(1) : search);
          const idToken = params.get('id_token');
          const oauthError = params.get('error');

          if (idToken) {
            window.clearInterval(timer);
            popup.close();
            resolve(idToken);
          } else if (oauthError) {
            window.clearInterval(timer);
            popup.close();
            reject(new Error(`Google Sign-In failed (${oauthError}).`));
          }
        } catch {
          // Cross-origin while user is on accounts.google.com; keep polling until redirected back.
        }
      }, 250);
    });
  };

  const handleGoogleLogin = async () => {
    setLoading(true);
    setErrorMessage(null);
    try {
      const injectedToken =
        typeof window !== 'undefined' && typeof (window as any).googleIdToken === 'string'
          ? (window as any).googleIdToken.trim()
          : '';

      if (injectedToken) {
        await authService.loginWithGoogle(injectedToken);
        onSuccess();
        return;
      }

      const webClientId = (process.env.EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID || '').trim();
      if (!webClientId) {
        setErrorMessage('Google Sign-In is not configured yet. Set EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID or sign in with email and password.');
        return;
      }

      if (Platform.OS !== 'web') {
        // Native Android/iOS APK flow via @react-native-google-signin/google-signin
        let GoogleSignin: any;
        let statusCodes: any;
        try {
          ({ GoogleSignin, statusCodes } = require('@react-native-google-signin/google-signin'));
        } catch {
          setErrorMessage('Google Sign-In native module is not available in Expo Go. Build the APK or dev client to use Google Sign-In.');
          return;
        }

        try {
          GoogleSignin.configure({
            webClientId,
            offlineAccess: false,
          });
          await GoogleSignin.hasPlayServices({ showPlayServicesUpdateDialog: true });
          const signInResult = await GoogleSignin.signIn();
          const nativeIdToken = signInResult?.data?.idToken ?? signInResult?.idToken;
          if (!nativeIdToken) {
            setErrorMessage('Google Sign-In did not return an ID token. Check your Web Client ID and Android SHA-1 in Google Cloud Console.');
            return;
          }
          await authService.loginWithGoogle(nativeIdToken);
          onSuccess();
          return;
        } catch (nativeErr: any) {
          if (nativeErr?.code === statusCodes?.SIGN_IN_CANCELLED) {
            return;
          }
          if (nativeErr?.code === statusCodes?.PLAY_SERVICES_NOT_AVAILABLE) {
            setErrorMessage('Google Play Services are required for Google Sign-In on this device.');
            return;
          }
          throw nativeErr;
        }
      }

      const googleIdToken = await obtainWebGoogleIdToken(webClientId);
      await authService.loginWithGoogle(googleIdToken);
      onSuccess();
    } catch (err: any) {
      setErrorMessage(err?.message || 'Google authentication failed.');
    } finally {
      setLoading(false);
    }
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
      await authService.requestOtp(regEmail.trim(), regFullName.trim(), regPhone.trim() || undefined);
      setSuccessMessage('A 6-digit verification code has been dispatched to your email.');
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
    if (!otpCode.trim() || otpCode.trim().length !== 6) {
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

  return (
    <ScrollView
      style={styles.container}
      contentContainerStyle={[styles.scrollContent, isCompact && { paddingHorizontal: 14 }]}
      keyboardShouldPersistTaps="handled"
    >
      <View style={styles.heroSection}>
        <Text style={styles.brandEyebrow}>PROPERTY INSIGHTS</Text>
        <Text style={styles.heroTitle}>Access your account</Text>
        <Text style={styles.heroSubtitle}>Explore land records, understand local prices, and manage your property enquiries in one place.</Text>
      </View>

      {/* Main Authentication Card */}
      <View style={[styles.authCard, isCompact && { padding: 18 }]}>
        {/* Mode Switcher Tabs */}
        <View style={styles.tabSwitcher}>
          <TouchableOpacity
            disabled={loading}
            accessibilityRole="tab"
            style={[styles.tabButton, authMode === 'login' && styles.tabButtonActive]}
            onPress={() => {
              setAuthMode('login');
              setErrorMessage(null);
              setSuccessMessage(null);
            }}
            activeOpacity={0.8}
          >
            <Text style={[styles.tabButtonText, authMode === 'login' && styles.tabButtonTextActive]}>
              Sign In
            </Text>
          </TouchableOpacity>

          <TouchableOpacity
            disabled={loading}
            accessibilityRole="tab"
            style={[styles.tabButton, authMode === 'register' && styles.tabButtonActive]}
            onPress={() => {
              setAuthMode('register');
              setErrorMessage(null);
              setSuccessMessage(null);
            }}
            activeOpacity={0.8}
          >
            <Text style={[styles.tabButtonText, authMode === 'register' && styles.tabButtonTextActive]}>
              Create account
            </Text>
          </TouchableOpacity>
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
          <View style={styles.formContainer}>
            <Text style={styles.formHeaderTitle}>Welcome back</Text>
            <Text style={styles.formHeaderSubtitle}>
              Sign in to continue to your property workspace.
            </Text>

            <View style={styles.fieldGroup}>
              <Text style={styles.fieldLabel}>Email or Username</Text>
              <TextInput
                accessibilityLabel="Email or username"
                autoComplete="email"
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
              />
            </View>

            <View style={styles.fieldGroup}>
              <View style={styles.labelRow}>
                <Text style={styles.fieldLabel}>Password</Text>
                <TouchableOpacity onPress={() => setShowLoginPassword(!showLoginPassword)}>
                  <Text style={styles.showPasswordText}>
                    {showLoginPassword ? 'Hide' : 'Show'}
                  </Text>
                </TouchableOpacity>
              </View>
              <TextInput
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
              />
            </View>

            <TouchableOpacity
              style={[styles.primaryBtn, loading && styles.buttonDisabled]}
              onPress={handlePasswordLogin}
              disabled={loading}
              activeOpacity={0.85}
            >
              {loading ? (
                <ActivityIndicator color="#FFFFFF" size="small" />
              ) : (
                <Text style={styles.primaryBtnText}>Sign In</Text>
              )}
            </TouchableOpacity>

            <View style={styles.dividerRow}>
              <View style={styles.dividerLine} />
              <Text style={styles.dividerText}>or continue with</Text>
              <View style={styles.dividerLine} />
            </View>

            {/* Google OAuth Alternative */}
            <TouchableOpacity
              style={styles.googleBtn}
              onPress={handleGoogleLogin}
              disabled={loading}
              activeOpacity={0.85}
            >
              <View style={styles.googleIconBox}>
                <Text style={styles.googleIconLetter}>G</Text>
              </View>
              <Text style={styles.googleBtnText}>Continue with Google</Text>
            </TouchableOpacity>

            <View style={styles.switchHintWrap}>
              <Text style={styles.switchHintText}>First time using the app? </Text>
              <TouchableOpacity onPress={() => setAuthMode('register')}>
                <Text style={styles.switchHintLink}>Create an account</Text>
              </TouchableOpacity>
            </View>
          </View>
        )}

        {/* ------------------------------------------------------------- */}
        {/* MODE 2: NEW USER REGISTRATION WITH OTP VERIFICATION           */}
        {/* ------------------------------------------------------------- */}
        {authMode === 'register' && (
          <View style={styles.formContainer}>
            <Text style={styles.stepCaption}>
              {registerStep === 'details' ? 'STEP 1 OF 3 · YOUR DETAILS' : registerStep === 'otp' ? 'STEP 2 OF 3 · VERIFY EMAIL' : 'STEP 3 OF 3 · SET PASSWORD'}
            </Text>
            <View style={styles.stepBar}>
              {(['details', 'otp', 'password'] as RegisterStep[]).map((step, index) => (
                <View key={step} style={styles.stepGroup} accessibilityLabel={`${index + 1}. ${['Your details', 'Verify email', 'Set password'][index]}${registerStep === step ? ', current step' : ''}`}>
                  <View style={[styles.stepDot, registerStep === step && styles.stepDotActive]}>
                    <Text style={[styles.stepDotText, registerStep === step && styles.stepDotTextActive]}>{index + 1}</Text>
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
                <View style={styles.stepBackWrap}>
                  <TouchableOpacity
                    style={styles.stepBackBtn}
                    onPress={() => setRegisterStep('details')}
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
                    <TouchableOpacity onPress={() => setShowRegPassword(!showRegPassword)}>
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
                  disabled={loading}
                  activeOpacity={0.85}
                >
                  {loading ? (
                    <ActivityIndicator color="#FFFFFF" size="small" />
                  ) : (
                    <Text style={styles.primaryBtnText}>Create account</Text>
                  )}
                </TouchableOpacity>

                <View style={styles.stepBackWrap}>
                  <TouchableOpacity onPress={() => { setTempVerificationToken(''); setRegisterStep('details'); }}>
                    <Text style={styles.stepBackText}>Start verification again</Text>
                  </TouchableOpacity>
                  <TouchableOpacity onPress={() => setRegisterStep('details')}>
                    <Text style={styles.resendText}>Edit Details</Text>
                  </TouchableOpacity>
                </View>
              </View>
            )}
          </View>
        )}
      </View>
      <Text style={styles.authFooter}>Land records and indicative valuations</Text>

      {/* API Server Configuration Modal */}
      <Modal
        visible={showServerModal}
        transparent
        animationType="fade"
        onRequestClose={() => setShowServerModal(false)}
      >
        <View style={styles.modalOverlay}>
          <View style={styles.modalCard}>
            <View style={styles.modalHeaderRow}>
              <Text style={styles.modalTitle}>API Server Configuration</Text>
              <TouchableOpacity onPress={() => setShowServerModal(false)}>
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
            <View style={styles.modalActionRow}>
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
          </View>
        </View>
      </Modal>
    </ScrollView>
  );
};

const styles = StyleSheet.create({
  brandLogo: { width: 170, height: 48, marginBottom: 20 },
  brandEyebrow: { fontSize: 10, fontWeight: '700', letterSpacing: 2, color: Colors.violetAccent, marginBottom: 10 },
  heroTitle: { fontSize: 27, lineHeight: 34, letterSpacing: -0.7, fontWeight: '700', textAlign: 'center', color: Colors.primary, maxWidth: 380 },
  heroSubtitle: { fontSize: 14, lineHeight: 22, color: Colors.textSecondary, textAlign: 'center', marginTop: 12, maxWidth: 370 },
  authFooter: { fontSize: 11, lineHeight: 18, color: Colors.textMuted, textAlign: 'center', marginTop: 24 },
  inputFocused: { borderColor: Colors.violetAccent, backgroundColor: Colors.primaryMuted },
  buttonDisabled: { opacity: 0.55 },
  helperText: { fontSize: 12, lineHeight: 19, color: Colors.textSecondary, marginTop: 14 },
  stepGroup: { flex: 1, alignItems: 'center', gap: 6 },
  stepLabel: { fontSize: 11, color: Colors.textMuted },
  stepLabelActive: { color: Colors.primary, fontWeight: '700' },
  stepCaption: { fontSize: 10, fontWeight: '700', letterSpacing: 1, color: Colors.textMuted, marginBottom: 16 },
  resendButton: { minHeight: 44, alignItems: 'center', justifyContent: 'center', marginTop: 8 },
  mutedText: { color: Colors.textMuted },
  container: {
    flex: 1,
    backgroundColor: Colors.background,
  },
  scrollContent: {
    flexGrow: 1,
    padding: 20,
    paddingTop: Platform.OS === 'ios' ? 40 : 20,
    paddingBottom: 24,
    alignItems: 'center',
    justifyContent: 'center',
  },
  heroSection: {
    alignItems: 'center',
    marginBottom: 28,
    maxWidth: 460,
    width: '100%',
  },
  heroIconWrapper: {
    width: 84,
    height: 84,
    alignItems: 'center',
    justifyContent: 'center',
    position: 'relative',
  },
  heroMapImage: {
    width: 84,
    height: 84,
  },
  heroPinImage: {
    position: 'absolute',
    top: 14,
    left: 28,
    width: 28,
    height: 28,
  },
  authCard: {
    width: '100%',
    maxWidth: 460,
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    padding: 28,
    borderWidth: 1,
    borderColor: Colors.border,
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 6 },
    shadowOpacity: 0.05,
    shadowRadius: 16,
    elevation: 4,
  },
  tabSwitcher: {
    flexDirection: 'row',
    backgroundColor: '#F1F3F7',
    borderRadius: 10,
    padding: 3,
    marginBottom: 18,
  },
  tabButton: {
    minHeight: 44,
    justifyContent: 'center',
    flex: 1,
    paddingVertical: 10,
    alignItems: 'center',
    borderRadius: 10,
  },
  tabButtonActive: {
    backgroundColor: '#240046',
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0,
    shadowRadius: 4,
    elevation: 2,
  },
  tabButtonText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#581C87',
  },
  tabButtonTextActive: {
    color: '#FFFFFF',
  },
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
  formContainer: {},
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
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: 5,
  },
  fieldLabel: {
    fontSize: 12,
    fontWeight: '700',
    color: '#334155',
    marginBottom: 5,
  },
  showPasswordText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#581C87',
  },
  textInput: {
    minHeight: 48,
    backgroundColor: '#FFFFFF',
    borderWidth: 1.2,
    borderColor: '#E2E8F0',
    borderRadius: 10,
    paddingHorizontal: 12,
    paddingVertical: 12,
    fontSize: 15,
    color: '#0F172A',
  },
  otpInput: {
    fontSize: 20,
    fontWeight: '800',
    letterSpacing: 6,
    textAlign: 'center',
    color: '#240046',
    backgroundColor: '#FAF5FF',
    borderColor: '#D4AF37',
  },
  primaryBtn: {
    minHeight: 48,
    justifyContent: 'center',
    backgroundColor: '#240046',
    borderRadius: 10,
    paddingVertical: 12,
    alignItems: 'center',
    marginTop: 6,
    borderWidth: 1,
    borderColor: Colors.primary,
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 3 },
    shadowOpacity: 0.08,
    shadowRadius: 5,
    elevation: 3,
  },
  primaryBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
    letterSpacing: 0.4,
  },
  dividerRow: {
    flexDirection: 'row',
    alignItems: 'center',
    marginVertical: 16,
  },
  dividerLine: {
    flex: 1,
    height: 1,
    backgroundColor: '#E2E8F0',
  },
  dividerText: {
    paddingHorizontal: 10,
    fontSize: 11,
    fontWeight: '600',
    color: '#94A3B8',
    textTransform: 'uppercase',
  },
  googleBtn: {
    minHeight: 48,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: '#FFFFFF',
    borderWidth: 1.2,
    borderColor: '#E2E8F0',
    borderRadius: 10,
    paddingVertical: 10,
    gap: 8,
  },
  googleIconBox: {
    width: 20,
    height: 20,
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
  googleBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#1E293B',
  },
  switchHintWrap: {
    flexDirection: 'row',
    justifyContent: 'center',
    alignItems: 'center',
    marginTop: 14,
  },
  switchHintText: {
    fontSize: 12,
    color: '#64748B',
  },
  switchHintLink: {
    fontSize: 12,
    fontWeight: '700',
    color: '#581C87',
  },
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
    width: 32,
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
  stepBackWrap: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginTop: 14,
    paddingHorizontal: 2,
  },
  stepBackBtn: {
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
  complianceBox: {
    marginTop: 24,
    alignItems: 'center',
    gap: 4,
  },
  complianceItem: {
    fontSize: 10.5,
    color: '#94A3B8',
    fontWeight: '500',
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
  modalOverlay: {
    flex: 1,
    backgroundColor: 'rgba(15, 23, 42, 0.6)',
    justifyContent: 'center',
    alignItems: 'center',
    padding: 20,
  },
  modalCard: {
    width: '100%',
    maxWidth: 460,
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    padding: 22,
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

