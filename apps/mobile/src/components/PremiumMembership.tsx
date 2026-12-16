import { checkoutEnabled } from '../services/membership';
import { useCallback, useEffect, useRef, useState } from 'react';
import { KeyboardAvoidingView, Linking, Modal, Platform, ScrollView, StyleSheet, View } from 'react-native';
import Constants, { ExecutionEnvironment } from 'expo-constants';
import type { Purchase } from 'expo-iap';
import type { PremiumMembership as Membership } from '@greenart/shared-types';
import { SafeAreaView } from 'react-native-safe-area-context';
import { AppText as Text } from './AppText';
import { BrokerCardEditor } from './BrokerCardView';
import { midnightLabel } from './PremiumDayPass';
import { ScreenButton } from './ScreenButton';
import { mobileApi } from '../services/api';
import { Premium } from '../theme/premium';
import { ScreenUI } from '../theme/screenUI';

const android = checkoutEnabled && Platform.OS === 'android' && Constants.executionEnvironment !== ExecutionEnvironment.StoreClient;
const playManageUrl = 'https://play.google.com/store/account/subscriptions?package=group.greenart.mobile';

export function PremiumMembership({ token, userId, initialPanel, onClose, onVerified, onDayPass }: {
  token: string; userId: string; initialPanel: 'membership' | 'card'; onClose: () => void;
  onVerified: () => void; onDayPass: () => void;
}) {
  const [panel, setPanel] = useState(initialPanel);
  const [membership, setMembership] = useState<Membership>();
  const [retailPrice, setRetailPrice] = useState<string>();
  const [status, setStatus] = useState('Loading membership…');
  const [busy, setBusy] = useState(false);
  const actions = useRef<{ buy?: () => Promise<void>; restore?: () => Promise<void> }>({});
  const running = useRef(false);
  const verifyCallback = useRef(onVerified);
  verifyCallback.current = onVerified;
  const refresh = useCallback(async () => {
    const data = await mobileApi.getPremiumMembership(token);
    setMembership(data);
    return data;
  }, [token]);
  useEffect(() => {
    void refresh().then(() => setStatus('')).catch(() => setStatus('Could not load membership. Try again.'));
  }, [refresh]);

  const product = membership?.canRestore ? membership.storeProduct : undefined;
  useEffect(() => {
    if (!android || !product || panel !== 'membership') return;
    let active = true;
    let release = () => {};
    const verifying = new Set<string>();
    let checkoutId: string | undefined;
    const setup = async () => {
      const sdk = await import('expo-iap');
      await sdk.initConnection();
      if (!active) { await sdk.endConnection(); return; }
      const verify = async (purchase: Purchase) => {
        const proof = purchase.purchaseToken;
        if (!active || purchase.productId !== product || !proof || verifying.has(proof)) return;
        verifying.add(proof);
        try {
          const result = await mobileApi.verifyPremium(token, product, proof);
          if (!active) return;
          await refresh();
          verifyCallback.current();
          setStatus(result.state === 'Pending' ? 'Payment is pending. Premium activates after store verification.' :
            `Subscription status: ${result.state}.`);
        } catch {
          if (active) setStatus('Could not verify the subscription. Use Restore purchases to retry.');
        } finally {
          verifying.delete(proof);
        }
      };
      const updates = sdk.purchaseUpdatedListener(purchase => void verify(purchase));
      const errors = sdk.purchaseErrorListener(error => {
        if (!active) return;
        const cancelled = /cancel/i.test(error.code ?? '');
        if (cancelled && checkoutId) {
          void mobileApi.cancelDayPassCheckout(token, checkoutId).catch(() => {});
          checkoutId = undefined;
        }
        setStatus(cancelled ? 'Purchase cancelled.' : 'The store could not complete the purchase.');
      });
      release = () => { updates.remove(); errors.remove(); void sdk.endConnection().catch(() => {}); };
      actions.current.restore = async () => {
        const purchases = await sdk.getAvailablePurchases();
        const matches = purchases.filter(purchase => purchase.productId === product);
        if (!matches.length) setStatus('Google Play returned no purchases for this subscription.');
        for (const purchase of matches) await verify(purchase);
      };
      const products = await sdk.fetchProducts({ skus: [product], type: 'subs' });
      if (!active) return;
      const sale = products?.find(item => item.type === 'subs' && item.platform === 'android' && item.id === product);
      if (!sale || sale.type !== 'subs' || sale.platform !== 'android') return;
      const offer = sale.subscriptionOffers.find(item => item.offerTokenAndroid && !item.installmentPlanDetailsAndroid &&
        item.pricingPhasesAndroid?.pricingPhaseList.length === 1 &&
        item.pricingPhasesAndroid.pricingPhaseList[0].billingPeriod === 'P1M' &&
        item.pricingPhasesAndroid.pricingPhaseList[0].recurrenceMode === 1);
      if (!offer?.offerTokenAndroid) return;
      setRetailPrice(offer.pricingPhasesAndroid!.pricingPhaseList[0].formattedPrice);
      actions.current.buy = async () => {
        const current = await refresh();
        if (current.checkoutProduct !== product) {
          setStatus('Checkout is unavailable. Review your current membership and payment status.');
          return;
        }
        const reservation = await mobileApi.startPremiumCheckout(token);
        checkoutId = reservation.checkoutId;
        if (!active) {
          await mobileApi.cancelDayPassCheckout(token, reservation.checkoutId);
          return;
        }
        await sdk.requestPurchase({ type: 'subs', request: { google: {
          skus: [product], obfuscatedAccountId: userId, subscriptionOffers: [{ sku: product, offerToken: offer.offerTokenAndroid! }],
        } } });
      };
    };
    void setup().catch(() => { if (active) setStatus('Google Play is currently unavailable.'); });
    return () => {
      active = false;
      actions.current = {};
      release();
    };
  }, [panel, product, refresh, token, userId]);

  const perform = async (action: () => Promise<unknown>) => {
    if (running.current) return;
    running.current = true;
    setBusy(true);
    setStatus('');
    try { await action(); }
    catch { setStatus('Could not complete this action. Try again.'); }
    finally { running.current = false; setBusy(false); }
  };
  const usage = membership?.usage;
  return <Modal visible animationType="slide" onRequestClose={onClose}>
    <SafeAreaView style={styles.safe}>
      <KeyboardAvoidingView style={styles.safe} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={styles.content}>
        <Text style={ScreenUI.heading}>{panel === 'card' ? 'My Broker Card' : 'Membership'}</Text>
        {panel === 'card' ? <BrokerCardEditor token={token} /> : <>
          {!!status && <Text accessibilityLiveRegion="polite">{status}</Text>}
          {!membership && <ScreenButton label="Refresh membership" busy={busy} onPress={() => void perform(refresh)} />}
          {usage && membership && <>
            <View style={styles.card}>
              <Text style={ScreenUI.heading}>{usage.premiumExpiresAt ? 'Premium' : usage.paidAllowance ? 'Day Pass' : 'Free'}</Text>
              <Text>{usage.freeRemaining + usage.paidRemaining} searches remaining today</Text>
              <Text style={ScreenUI.subtitle}>Daily reset {midnightLabel(usage.resetAt)}. Unused searches expire at reset.</Text>
              {!!usage.premiumExpiresAt && <Text>Membership valid through {new Date(usage.premiumExpiresAt).toLocaleDateString('en-IN', { timeZone: 'Asia/Kolkata' })}</Text>}
            </View>
            <View style={styles.card}><Text style={ScreenUI.heading}>Free</Text>
              <Text>{usage.freeAllowance} daily valuation searches, marketplace and standard account access.</Text></View>
            <View style={styles.card}><Text style={ScreenUI.heading}>Day Pass</Text>
              <Text>One-time purchase, ends at midnight IST. {usage.premiumAllowance > 0 ? `${usage.premiumAllowance} extra searches.` : 'Extra search allowance pending.'}</Text>
              <ScreenButton label={checkoutEnabled && usage.checkoutAvailable ? 'View Day Pass' : 'Day Pass checkout unavailable'}
                variant="secondary" disabled={!checkoutEnabled || !usage.checkoutAvailable} onPress={onDayPass} /></View>
            <View style={styles.card}><Text style={ScreenUI.heading}>Monthly Premium</Text>
              <Text>{retailPrice ? `${retailPrice} per month` : 'Pricing coming soon.'}</Text>
              <Text>{usage.freeAllowance + membership.premiumAdditionalAllowance} daily searches and a Premium membership indicator.</Text>
              <View style={styles.preview} accessibilityLabel="Broker Card preview">
                <Text style={styles.previewTitle}>Broker Card preview</Text>
                <Text>Name • Business • Operating location</Text>
                <Text style={ScreenUI.subtitle}>Premium membership · Broker ID · QR profile link</Text>
              </View>
              {android && retailPrice && membership.checkoutProduct
                ? <ScreenButton label={`Subscribe for ${retailPrice}/month`} busy={busy} onPress={() => void perform(async () => actions.current.buy?.())} />
                : <Text style={ScreenUI.subtitle}>Subscription checkout is currently unavailable.</Text>}
              {android && membership.canRestore && <ScreenButton label="Restore purchases" variant="secondary" busy={busy}
                onPress={() => void perform(async () => {
                  if (!actions.current.restore) { setStatus('Google Play is still loading. Try again shortly.'); return; }
                  await actions.current.restore();
                })} />}
              <ScreenButton label={Platform.OS === "ios" ? "Manage App Store subscriptions" : "Manage Google Play subscription"} variant="secondary" onPress={() => void perform(() => Linking.openURL(Platform.OS === "ios" ? "https://apps.apple.com/account/subscriptions" : playManageUrl))} />
              <ScreenButton label="My Broker Card" variant="secondary" onPress={() => setPanel('card')} />
            </View>
            {!!membership.history.length && <View style={styles.card}>
              <Text style={ScreenUI.heading}>Subscription activity</Text>
              {membership.history.map((entry, index) => <Text key={`${entry.updatedAt}-${index}`}>
                {entry.state} · {new Date(entry.updatedAt).toLocaleDateString('en-IN', { timeZone: 'Asia/Kolkata' })}
              </Text>)}
            </View>}
          </>}
        </>}
        {panel === 'card' && <ScreenButton label="View membership" variant="secondary" onPress={() => setPanel('membership')} />}
        <ScreenButton label="Close" variant="secondary" onPress={onClose} />
      </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  </Modal>;
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: Premium.background },
  content: { padding: 20, gap: 16, width: '100%', maxWidth: 530, alignSelf: 'center' },
  card: { ...ScreenUI.card, gap: 10 },
  preview: { backgroundColor: Premium.background, borderRadius: 12, padding: 12, gap: 4 },
  previewTitle: { color: Premium.violet, fontWeight: '700' },
});
