import type { PremiumPaymentRecord } from '@greenart/shared-types';
import { PremiumMembership } from './PremiumMembership';
import { useRef, useState, type ReactNode } from 'react';
import { Linking, StyleSheet, TouchableOpacity, View } from 'react-native';
import { nativeApplicationVersion, nativeBuildVersion } from 'expo-application';
import Constants from 'expo-constants';
import Feather from '@expo/vector-icons/Feather';
import type { DailyValuationUsage, DayPassTransaction, UserProfile } from '@greenart/shared-types';
import { AppText as Text } from './AppText';
import { useAppUpdateCheck } from './AppUpdateGate';
import { FormField } from './FormField';
import { LoadingStatus } from './LoadingStatus';
import { midnightLabel, remainingChecksLabel } from './PremiumDayPass';
import { ScreenButton } from './ScreenButton';
import { mobileApi } from '../services/api';
import { authService } from '../services/auth';
import { requestGoogleIdentity } from '../services/googleIdentity';
import { ScreenUI } from '../theme/screenUI';
import { Premium as P } from '../theme/premium';

type Panel = 'profile' | 'password' | 'security' | 'usage' | 'payments' | 'help' | 'about' | 'delete';
type Icon = React.ComponentProps<typeof Feather>['name'];

function Group({ title, children }: { title: string; children: ReactNode }) {
  return <View style={styles.group}>
    <Text accessibilityRole="header" style={styles.title}>{title}</Text>
    {children}
  </View>;
}

function Row({ label, icon, onPress, detail, destructive = false }: {
  label: string; icon: Icon; onPress?: () => void; detail?: string; destructive?: boolean;
}) {
  const color = destructive ? '#9D2433' : P.violet;
  const content = <>
    <Feather accessible={false} name={icon} size={18} color={color} />
    <Text style={[styles.rowLabel, { color }]}>{label}</Text>
    {detail && <Text style={styles.rowDetail}>{detail}</Text>}
    {onPress && <Feather name="chevron-right" size={16} color={P.secondary} />}
  </>;
  return onPress
    ? <TouchableOpacity accessibilityRole="button" accessibilityLabel={label} style={styles.row} onPress={onPress}>{content}</TouchableOpacity>
    : <View style={styles.row}>{content}</View>;
}

export function AccountSettings({ user, usage, onPremium, onRefreshUsage, onSignOut }: {
  user: UserProfile;
  usage: DailyValuationUsage | null;
  onPremium: () => void;
  onRefreshUsage: () => void;
  onSignOut?: () => void;
}) {
  const [membershipPanel, setMembershipPanel] = useState<'membership' | 'card' | null>(null);
  const accessToken = authService.getAccessToken();
  const [panel, setPanel] = useState<Panel | null>(null);
  const [name, setName] = useState(user.fullName);
  const [phone, setPhone] = useState(user.phoneNumber ?? '');
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [updateNotice, setUpdateNotice] = useState('');
  const [deletePhrase, setDeletePhrase] = useState('');
  const [feedback, setFeedback] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [payments, setPayments] = useState<DayPassTransaction[]>([]);
  const [subscriptionPayments, setSubscriptionPayments] = useState<PremiumPaymentRecord[]>([]);
  const running = useRef(false);
  const checkForUpdate = useAppUpdateCheck();
  const appVersion = nativeApplicationVersion ?? Constants.expoConfig?.version ?? '';
  const initials = user.fullName.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('').toUpperCase();
  const legal = [
    { label: 'Terms & Conditions', icon: 'file-text' as const, url: process.env.EXPO_PUBLIC_TERMS_URL },
    { label: 'Privacy Policy', icon: 'shield' as const, url: process.env.EXPO_PUBLIC_PRIVACY_URL },
  ];

  const open = (value: Panel | null) => {
    if (running.current) return;
    setPanel(value);
    setError('');
    setFeedback('');
    setCurrentPassword('');
    setNewPassword('');
    setConfirmation('');
    setDeletePhrase('');
    setName(user.fullName);
    setPhone(user.phoneNumber ?? '');
  };
  const run = async (action: () => Promise<void>) => {
    if (running.current) return;
    running.current = true;
    setBusy(true);
    setError('');
    setFeedback('');
    try {
      await action();
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'This action could not be completed.');
    } finally {
      running.current = false;
      setBusy(false);
    }
  };
  const loadPayments = () => void run(async () => {
    const token = authService.getAccessToken();
    if (!token) throw new Error('Sign in again to view payment history.');
    const history = await mobileApi.getPaymentHistory(token);
    setPayments(history.items);
    setSubscriptionPayments(history.subscriptionItems ?? []);
  });
  const messages = <>
    {!!feedback && <Text accessibilityLiveRegion="polite" style={styles.feedback}>{feedback}</Text>}
    {!!error && <Text accessibilityRole="alert" style={styles.error}>{error}</Text>}
  </>;


  return <>
    <View style={styles.header}>
      <View style={styles.avatar}><Text style={styles.initials}>{initials}</Text></View>
      <View style={styles.identity}>
        <Text style={styles.userName}>{user.fullName}</Text>
        <Text style={ScreenUI.subtitle}>{user.email}</Text>
        <Text style={styles.plan}>{usage?.premiumExpiresAt ? 'Premium member' : usage?.paidAllowance ? 'Day Pass' : 'Free plan'}</Text>
      </View>
      <ScreenButton label="Edit profile" variant="compact" onPress={() => open('profile')} disabled={busy} />
    </View>

    {panel === 'profile' && <Group title="Edit profile">
      <FormField label="Full name" value={name} onChangeText={setName} autoCapitalize="words" maxLength={150} />
      <FormField label="Phone number" value={phone} onChangeText={setPhone} keyboardType="phone-pad" maxLength={25} />
      <ScreenButton label="Save profile" busy={busy} onPress={() => void run(async () => {
        if (!name.trim()) throw new Error('Enter your full name.');
        await authService.updateProfile(name.trim(), phone.trim() || undefined);
        setFeedback('Profile saved.');
      })} />
      {messages}
      <ScreenButton label={feedback ? 'Done' : 'Cancel'} variant="text" disabled={busy} onPress={() => open(null)} />
    </Group>}

    <Group title="Account">
      <Row label="Edit Profile" icon="edit-3" onPress={() => open('profile')} />
      {user.hasPassword && <Row label="Change Password" icon="lock" onPress={() => open('password')} />}
      <Row label="Account Security" icon="shield" onPress={() => open(panel === 'security' ? null : 'security')} />
      {panel === 'security' && <Text style={ScreenUI.subtitle}>{user.hasPassword
        ? 'You sign in with a password. Changing it ends existing refresh sessions on all devices.'
        : 'You sign in with Google. Manage your password and sign-in security in your Google Account.'}</Text>}
      {panel === 'password' && <>
        <FormField label="Current password" password value={currentPassword} onChangeText={setCurrentPassword} textContentType="password" />
        <FormField label="New password" password value={newPassword} onChangeText={setNewPassword} textContentType="newPassword" maxLength={128} />
        <FormField label="Confirm new password" password value={confirmation} onChangeText={setConfirmation} textContentType="newPassword" maxLength={128} />
        <ScreenButton label="Change password" busy={busy} onPress={() => void run(async () => {
          if (!currentPassword || newPassword.length < 8) throw new Error('Enter your current password and a new password of at least eight characters.');
          if (newPassword !== confirmation) throw new Error('The new passwords do not match.');
          await authService.changePassword(currentPassword, newPassword, confirmation);
          setCurrentPassword('');
          setNewPassword('');
          setConfirmation('');
          setFeedback('Password updated. Use the new password the next time you sign in.');
        })} />
        {messages}
        <ScreenButton label={feedback ? 'Done' : 'Cancel'} variant="text" disabled={busy} onPress={() => open(null)} />
      </>}
    </Group>

    <Group title="Usage & Payments">
      {usage ? <View style={styles.usage}>
        <Text style={styles.title}>{remainingChecksLabel(usage)}</Text>
        <Text style={ScreenUI.subtitle}>{usage.freeUsed} of {usage.freeAllowance + (usage.premiumAdditionalAllowance ?? 0)} plan searches used today.
          {usage.paidAllowance > 0 && ` ${usage.paidRemaining} Day Pass searches remaining.`}</Text>
        <Text style={ScreenUI.subtitle}>Next reset {midnightLabel(usage.resetAt)}</Text>
      </View> : <Text style={ScreenUI.subtitle}>Daily usage is currently unavailable.</Text>}
      <Row label="Daily Valuation Usage" icon="bar-chart-2" onPress={() => {
        open(panel === 'usage' ? null : 'usage');
        onRefreshUsage();
      }} />
      {panel === 'usage' && <Text style={ScreenUI.subtitle}>Successful price checks count toward your daily allowance. Viewing a saved result or converting units uses no checks.</Text>}
      <Row label="Current Membership" icon="award" onPress={() => setMembershipPanel('membership')} />
      <Row label={usage?.premiumExpiresAt ? 'Manage Subscription' : 'Upgrade to Premium'} icon="award"
        onPress={() => setMembershipPanel('membership')} />
      <Row label="My Broker Card" icon="credit-card" onPress={() => setMembershipPanel('card')} />
      {accessToken && membershipPanel && <PremiumMembership token={accessToken} userId={user.id}
        initialPanel={membershipPanel} onClose={() => setMembershipPanel(null)} onVerified={onRefreshUsage}
        onDayPass={() => { setMembershipPanel(null); onPremium(); }} />}
      <Row label="Day Pass" icon="award" onPress={onPremium} />
      <Row label="Payment History" icon="credit-card" onPress={() => { open('payments'); loadPayments(); }} />
      {panel === 'payments' && error && messages}
      {panel === 'payments' && (busy ? <LoadingStatus label="Loading payments…" /> : <>
        {!payments.length && !subscriptionPayments.length && !error && <Text style={ScreenUI.subtitle}>No payments to show.</Text>}
        {subscriptionPayments.map(payment => <View key={payment.orderReference} style={styles.payment}>
          <Text style={styles.rowLabel}>Premium subscription · {payment.state.toLowerCase().replaceAll('_', ' ')}</Text>
          <Text style={ScreenUI.subtitle}>Order {payment.orderReference} · {midnightLabel(payment.updatedAt)}
            {payment.currency && payment.amountMinor != null && ` · ${new Intl.NumberFormat('en-IN', {
              style: 'currency', currency: payment.currency,
            }).format(payment.amountMinor / 100)}`}</Text>
        </View>)}
        {payments.map(payment => <View key={payment.id} style={styles.payment}>
          <Text style={styles.rowLabel}>{payment.state} · {payment.currency && payment.amountMinor != null
            ? new Intl.NumberFormat('en-IN', { style: 'currency', currency: payment.currency }).format(payment.amountMinor / 100)
            : 'Day Pass'}</Text>
          <Text style={ScreenUI.subtitle}>Reference {payment.reference} · {midnightLabel(payment.purchasedAt)}</Text>
        </View>)}
      </>)}
    </Group>

    <Group title="Application">
      <Row label="App Version" icon="smartphone" detail={appVersion + (nativeBuildVersion ? ` (${nativeBuildVersion})` : '')} />
      <Row label="Check for Updates" icon="refresh-cw" onPress={() => void run(async () => setUpdateNotice(await checkForUpdate()))} />
      {!!updateNotice && <Text accessibilityLiveRegion="polite" style={ScreenUI.subtitle}>{updateNotice}</Text>}
    </Group>

    <Group title="Support & Information">
      <Row label="Help & Support" icon="help-circle" onPress={() => open(panel === 'help' ? null : 'help')} />
      {panel === 'help' && <Text style={ScreenUI.subtitle}>If a check fails, use Retry once your connection returns. For a payment question, keep the reference from Payment History.</Text>}
      {legal.filter(item => !!item.url && /^https:\/\//i.test(item.url)).map(item =>
        <Row key={item.label} label={item.label} icon={item.icon} onPress={() => void run(() => Linking.openURL(item.url!))} />)}
      <Row label="About Application" icon="info" onPress={() => open(panel === 'about' ? null : 'about')} />
      {panel === 'about' && <Text style={ScreenUI.subtitle}>GreenArt provides property listings, land records, and indicative land price estimates.</Text>}
    </Group>

    <Group title="Account Actions">
      <Row label="Sign Out" icon="log-out" onPress={onSignOut} />
      {user.role === 'Customer' && <Row label="Delete Account" icon="trash-2" destructive onPress={() => open('delete')} />}
      {panel === 'delete' && <>
        <Text style={ScreenUI.subtitle}>This ends your access and removes your profile from GreenArt. Type DELETE and confirm your identity.</Text>
        <FormField label="Type DELETE to confirm" value={deletePhrase} onChangeText={setDeletePhrase} autoCapitalize="characters" />
        {user.hasPassword && <FormField label="Current password" password value={currentPassword} onChangeText={setCurrentPassword} />}
        <ScreenButton label={user.hasPassword ? 'Permanently delete account' : 'Confirm with Google and delete'}
          variant="destructive" disabled={deletePhrase !== 'DELETE' || (!!user.hasPassword && !currentPassword)} busy={busy}
          onPress={() => void run(async () => {
            if (user.hasPassword) await authService.deleteAccount({ password: currentPassword });
            else {
              const googleIdToken = await requestGoogleIdentity(true);
              if (googleIdToken) await authService.deleteAccount({ googleIdToken });
            }
          })} />
        {messages}
        <ScreenButton label={feedback ? 'Done' : 'Cancel'} variant="text" disabled={busy} onPress={() => open(null)} />
      </>}
    </Group>
    {panel === null && messages}
  </>;
}

const styles = StyleSheet.create({
  header: { ...ScreenUI.card, flexDirection: 'row', alignItems: 'center', gap: 12, flexWrap: 'wrap' },
  avatar: { backgroundColor: P.violet, width: 52, height: 52, borderRadius: 26, alignItems: 'center', justifyContent: 'center' },
  initials: { color: '#FFFFFF', fontWeight: '700', fontSize: 17 },
  identity: { flexGrow: 1, flexShrink: 1, minWidth: 120 },
  userName: { color: P.text, fontWeight: '700', fontSize: 18 },
  plan: { color: P.purple, fontWeight: '600', fontSize: 12 },
  group: { ...ScreenUI.card, paddingVertical: 12, gap: 10 },
  title: { color: P.violet, fontWeight: '700', fontSize: 16 },
  row: { minHeight: 48, flexDirection: 'row', alignItems: 'center', gap: 9, borderBottomWidth: StyleSheet.hairlineWidth, borderColor: P.border },
  rowLabel: { color: P.violet, fontWeight: '600', fontSize: 14, flex: 1 },
  rowDetail: { color: P.secondary, fontSize: 12, flexShrink: 1 },
  usage: { backgroundColor: P.lavender, padding: 12, borderRadius: 11, gap: 4 },
  payment: { backgroundColor: P.lavender, padding: 10, borderRadius: 11 },
  feedback: { color: '#166534', fontSize: 13 },
  error: { color: '#991B1B', fontSize: 13 },
});
