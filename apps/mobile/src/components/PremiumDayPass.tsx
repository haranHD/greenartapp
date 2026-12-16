import { checkoutEnabled } from '../services/membership';
import { useEffect, useRef, useState } from 'react';
import { AppState, Modal, Platform, ScrollView, StyleSheet, View } from 'react-native';
import Constants, { ExecutionEnvironment } from 'expo-constants';
import type { Purchase, Product } from 'expo-iap';
import type { DailyValuationUsage } from '@greenart/shared-types';
import { SafeAreaView } from 'react-native-safe-area-context';
import { AppText as Text } from './AppText';
import { LoadingStatus } from './LoadingStatus';
import { ScreenButton } from './ScreenButton';
import { mobileApi } from '../services/api';
import { ScreenUI } from '../theme/screenUI';
import { Premium } from '../theme/premium';

export function midnightLabel(resetAt: string) {
  return new Intl.DateTimeFormat('en-IN', { timeZone: 'Asia/Kolkata', weekday: 'short', day: 'numeric',
    month: 'short', hour: 'numeric', minute: '2-digit', timeZoneName: 'short' }).format(new Date(resetAt));
}

export function remainingChecksLabel(usage: DailyValuationUsage) {
  if (!usage.freeRemaining) return usage.paidRemaining
    ? `${usage.paidRemaining} Day Pass check${usage.paidRemaining === 1 ? '' : 's'} remaining`
    : usage.premiumExpiresAt ? 'Daily Premium limit reached' : 'Daily free limit reached';
  if (usage.premiumExpiresAt) return `${usage.freeRemaining} plan searches remaining today`;
  return `${usage.freeRemaining} free check${usage.freeRemaining === 1 ? '' : 's'} remaining today`;
}

interface Props {
  visible: boolean;
  usage: DailyValuationUsage | null;
  userId: string;
  token: string;
  onClose: () => void;
  onVerified: () => void;
}

export function PremiumDayPass({ visible, usage, userId, token, onClose, onVerified }: Props) {
  const provider = Platform.OS === 'android' || Platform.OS === 'ios' ? Platform.OS : null;
  const productId = provider === 'android' ? usage?.androidProduct : provider === 'ios' ? usage?.iosProduct : undefined;
  const checkoutReady = checkoutEnabled && visible && !!provider && !!productId && !!usage?.checkoutAvailable &&
    Constants.executionEnvironment !== ExecutionEnvironment.StoreClient;
  const [offer, setOffer] = useState<Product | null>(null);
  const [phase, setPhase] = useState<'ready' | 'loading' | 'checkout' | 'verifying' | 'pending' | 'retry'>('loading');
  const [message, setMessage] = useState('');
  const buy = useRef<(() => void) | null>(null);
  const recover = useRef<(() => void) | null>(null);
  const busy = useRef(false);
  const checkoutStarted = useRef(false);
  const checkoutId = useRef<string | null>(null);
  const currentPurchase = useRef<Purchase | null>(null);
  const onVerifiedRef = useRef(onVerified);
  onVerifiedRef.current = onVerified;

  useEffect(() => {
    if (!checkoutReady || !provider || !productId) return;
    let active = true;
    let stop = () => {};
    setOffer(null);
    setMessage('');
    setPhase('loading');
    const setup = async () => {
      const sdk = await import('expo-iap');
      await sdk.initConnection();
      if (!active) { await sdk.endConnection(); return; }
      const verify = async (purchase: Purchase) => {
        if (!active || purchase.productId !== productId || busy.current) return;
        const reference = provider === 'android' ? purchase.purchaseToken :
          ('transactionId' in purchase ? purchase.transactionId ?? purchase.id : purchase.id);
        if (!reference) return;
        currentPurchase.current = purchase;
        checkoutStarted.current = false;
        busy.current = true;
        setPhase('verifying');
        try {
          const payment = await mobileApi.verifyDayPass(token, provider, productId, reference);
          if (!active) return;
          if (payment.state === 'Pending') {
            setMessage('Your payment is pending. Refresh payment status before trying again.');
            setPhase('pending');
          } else if (payment.state === 'Verified') {
            if (provider === 'ios') await sdk.finishTransaction({ purchase, isConsumable: true });
            currentPurchase.current = null;
            setMessage('Payment verified. Your available checks have been updated.');
            setPhase('ready');
            onVerifiedRef.current();
          } else {
            setMessage('This payment did not activate a day pass.');
            setPhase('pending');
          }
        } catch {
          if (active) {
            setMessage('Verification is taking longer than expected. Check payment status before trying again.');
            setPhase('retry');
          }
        } finally {
          busy.current = false;
        }
      };
      const restore = async () => {
        if (!active || busy.current) return;
        if (currentPurchase.current) { await verify(currentPurchase.current); return; }
        try {
          const purchases = await sdk.getAvailablePurchases();
          const matching = purchases?.find(purchase => purchase.productId === productId);
          if (matching) await verify(matching);
        } catch {
          if (active) { setPhase('retry'); setMessage('The store is temporarily unavailable. Try checking payment status again.'); }
        }
      };
      const updates = sdk.purchaseUpdatedListener(purchase => void verify(purchase));
      const errors = sdk.purchaseErrorListener(error => {
        if (!active || busy.current) return;
        const cancelled = /cancel/i.test(error.code ?? '');
        checkoutStarted.current = false;
        if (cancelled && checkoutId.current) {
          void mobileApi.cancelDayPassCheckout(token, checkoutId.current).catch(() => {});
          checkoutId.current = null;
        }
        setMessage(cancelled ? 'Purchase cancelled.' : 'The store could not complete the purchase.');
        setPhase('ready');
      });
      const foreground = AppState.addEventListener('change', state => { if (state === 'active') void restore(); });
      stop = () => { updates.remove(); errors.remove(); foreground.remove(); void sdk.endConnection().catch(() => {}); };
      recover.current = () => void restore();
      const items = await sdk.fetchProducts({ skus: [productId], type: 'in-app' });
      if (!active) return;
      const candidate = items?.find(item => item.id === productId && item.type === 'in-app') as Product | undefined;
      setOffer(candidate ?? null);
      setPhase('ready');
      await restore();

      buy.current = () => {
        if (checkoutStarted.current || busy.current || currentPurchase.current) return;
        checkoutStarted.current = true;
        setMessage('');
        setPhase('checkout');
        void (async () => {
          const reserved = await mobileApi.startDayPassCheckout(token, provider, productId);
          checkoutId.current = reserved.checkoutId;
          if (!active) {
            await mobileApi.cancelDayPassCheckout(token, reserved.checkoutId);
            return;
          }
          await sdk.requestPurchase({
            request: provider === 'ios'
              ? { apple: { sku: productId, appAccountToken: userId, quantity: 1 } }
              : { google: { skus: [productId], obfuscatedAccountId: userId } },
            type: 'in-app',
          });
        })().catch(() => {
          checkoutStarted.current = false;
          if (active && !busy.current) { setPhase('retry'); setMessage('Check payment status before starting another purchase.'); }
        });
      };
    };

    void setup().catch(() => {
      if (active) { setPhase('retry'); setMessage('Store checkout is temporarily unavailable.'); }
    });
    return () => {
      active = false;
      stop();
      buy.current = null;
      recover.current = null;
      currentPurchase.current = null;
      checkoutStarted.current = false;
      busy.current = false;
    };
  }, [checkoutReady, productId, provider, token, userId]);

  return <Modal visible={visible} animationType="slide" onRequestClose={onClose}>
    <SafeAreaView style={styles.safe}>
      <ScrollView contentContainerStyle={styles.content}>
        <View style={styles.card}>
          <Text accessibilityRole="header" style={ScreenUI.heading}>Unlock More Land Price Checks</Text>
          <Text style={styles.plan}>Day Pass</Text>
          <Text style={ScreenUI.subtitle}>Continue exploring land prices with additional valuation checks today.</Text>
          {checkoutReady && offer ? <>
            <Text style={styles.price}>{offer.displayPrice}</Text>
            <Text style={ScreenUI.subtitle}>{usage?.premiumAllowance} additional checks. One-time purchase with access until {midnightLabel(usage!.resetAt)}.</Text>
          </> : <Text style={ScreenUI.subtitle}>{checkoutReady ? 'Checking store price and availability.' : 'Purchases are currently unavailable.'}
            {!!usage?.resetAt && ` Free checks reset at ${midnightLabel(usage.resetAt)}.`}</Text>}
          {checkoutReady && (phase === 'loading' || phase === 'verifying') &&
            <LoadingStatus label={phase === 'verifying' ? 'Verifying payment…' : 'Loading store…'} />}
          {!!message && <Text accessibilityLiveRegion="polite" style={ScreenUI.subtitle}>{message}</Text>}
          {checkoutReady && (phase === 'pending' || phase === 'retry' || phase === 'checkout') &&
            <ScreenButton label="Check payment status" variant="secondary" onPress={() => recover.current?.()} />}
          <ScreenButton label="Unlock More Checks" onPress={() => buy.current?.()}
            disabled={!checkoutReady || !offer || phase !== 'ready'} />
          <ScreenButton label="Maybe Later" variant="secondary" onPress={onClose} />
        </View>
      </ScrollView>
    </SafeAreaView>
  </Modal>;
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: Premium.background },
  content: { flexGrow: 1, justifyContent: 'center', padding: 20 },
  card: { ...ScreenUI.card, width: '100%', maxWidth: 470, alignSelf: 'center', gap: 14 },
  plan: { color: Premium.violet, fontWeight: '700', fontSize: 18 },
  price: { color: Premium.violet, fontSize: 26, fontWeight: '700' },
});
