import { useCallback, useEffect, useRef, useState } from 'react';
import { AppState, StyleSheet, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import * as Network from 'expo-network';
import Feather from '@expo/vector-icons/Feather';
import { AppText as Text } from './AppText';
import { LoadingStatus } from './LoadingStatus';
import { ScreenButton } from './ScreenButton';
import { Premium } from '../theme/premium';
import { ScreenUI } from '../theme/screenUI';
import { connection, failureMessages } from '../services/apiErrors';
import { mobileApi } from '../services/api';

export function ConnectionStatus() {
  const insets = useSafeAreaInsets();
  const [issue, setIssue] = useState(connection.issue);
  const [checking, setChecking] = useState(false);
  const inFlight = useRef<AbortController | null>(null);

  const recover = useCallback(async () => {
    if (connection.isOffline() || inFlight.current) return;
    const controller = new AbortController();
    inFlight.current = controller;
    setChecking(true);
    try {
      for (const wait of [0, 1800, 3500]) {
        if (wait) await new Promise(resolve => setTimeout(resolve, wait));
        if (controller.signal.aborted || connection.isOffline() || !connection.issue()) return;
        if ((await mobileApi.getHealth()).status === 'Healthy') {
          if (!controller.signal.aborted) connection.publish(null);
          return;
        }
      }
    } finally {
      if (inFlight.current === controller) {
        inFlight.current = null;
        setChecking(false);
      }
    }
  }, []);

  useEffect(() => {
    const update = (state: Network.NetworkState) => {
      const previous = connection.isOffline();
      const next = state.isConnected === false || state.isInternetReachable === false;
      connection.setOffline(next);
      if (!next && previous) void recover();
    };
    const subscription = Network.addNetworkStateListener(update);
    void Network.getNetworkStateAsync().then(update).catch(() => {});
    const appState = AppState.addEventListener('change', state => {
      if (state === 'active') {
        void Network.getNetworkStateAsync().then(update).catch(() => {});
        if (connection.issue() === 'service') void recover();
      }
    });
    const unsubscribe = connection.subscribe(setIssue);
    return () => {
      subscription.remove();
      appState.remove();
      unsubscribe();
      inFlight.current?.abort();
      inFlight.current = null;
    };
  }, [recover]);

  if (!issue) return null;
  const offline = issue === 'offline';
  const retry = async () => {
    try {
      const state = await Network.getNetworkStateAsync();
      connection.setOffline(state.isConnected === false || state.isInternetReachable === false);
    } catch {}
    await recover();
  };
  return <View pointerEvents="box-none" style={[styles.layer, { top: insets.top + 8 }]}>
    <View style={styles.card} accessibilityLiveRegion="polite">
      <View style={styles.heading}>
        <Feather name={offline ? 'wifi-off' : 'cloud-off'} size={20} color={Premium.violet} />
        <Text style={styles.title}>{offline ? 'No Internet Connection' : 'Service Temporarily Unavailable'}</Text>
      </View>
      <Text style={ScreenUI.subtitle}>{offline ? failureMessages.offline : "We're having trouble connecting. Please try again shortly."}</Text>
      {checking && !offline ? <LoadingStatus label="Reconnecting…" /> :
        <ScreenButton label="Retry" variant="compact" onPress={() => void retry()} />}
    </View>
  </View>;
}

const styles = StyleSheet.create({
  layer: { position: 'absolute', zIndex: 100, left: 12, right: 12, alignItems: 'center' },
  card: { ...ScreenUI.card, padding: 14, width: '100%', maxWidth: 420, gap: 8, alignItems: 'flex-start' },
  heading: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  title: { fontSize: 16, fontWeight: '700', color: Premium.violet, flexShrink: 1 },
});
