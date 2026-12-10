import { createContext, useContext, useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { AppState, Linking, Modal, Platform, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { applicationId, nativeApplicationVersion, nativeBuildVersion } from 'expo-application';
import type { AppVersionPolicy } from '@greenart/shared-types';
import { AppText as Text } from './AppText';
import { ScreenButton } from './ScreenButton';
import { decideUpdate, isOfficialStoreUrl, readVersionPolicy } from '../services/appUpdates';
import { mobileApi } from '../services/api';
import { ScreenUI } from '../theme/screenUI';
import { Premium } from '../theme/premium';

const intervalMs = 15 * 60 * 1000;
const platform = Platform.OS === 'android' || Platform.OS === 'ios' ? Platform.OS : null;
const installedBuild = platform && applicationId === 'group.greenart.mobile' && nativeApplicationVersion
  ? nativeBuildVersion : null;

const UpdateCheckContext = createContext<() => Promise<string>>(async () => 'Check for updates in your app store.');
export const useAppUpdateCheck = () => useContext(UpdateCheckContext);

export function AppUpdateGate({ children }: { children: ReactNode }) {
  const [policy, setPolicy] = useState<AppVersionPolicy | null>(null);
  const [dismissed, setDismissed] = useState<string | null>(null);
  const [checking, setChecking] = useState(false);
  const [opening, setOpening] = useState(false);
  const [storeError, setStoreError] = useState('');
  const pending = useRef<AbortController | null>(null);
  const checkedAt = useRef(0);
  const decision = platform && installedBuild ? decideUpdate(platform, installedBuild, policy) : 'current';
  const policyKey = policy ? `${policy.revision}:${policy.latestBuild}` : '';
  const mandatory = decision === 'mandatory';

  const check = useCallback(async (force = false) => {
    if (!platform || !installedBuild || pending.current || (!force && Date.now() - checkedAt.current < intervalMs)) return;
    const controller = new AbortController();
    pending.current = controller;
    checkedAt.current = Date.now();
    setChecking(true);
    try {
      const response = await mobileApi.getAppVersionPolicy(platform, controller.signal);
      const next = readVersionPolicy(response, platform);
      if (!controller.signal.aborted) {
        setPolicy(next);
        return next;
      }
    } catch {
      if (!controller.signal.aborted) setPolicy(null);
      if (force) return undefined;
    } finally {
      if (pending.current === controller) {
        pending.current = null;
        setChecking(false);
      }
    }
  }, []);

  const recheckOnReturn = useRef(false);
  recheckOnReturn.current = mandatory;
  useEffect(() => {
    if (!installedBuild) return;
    void check();
    const listener = AppState.addEventListener('change', state => {
      if (state === 'active') void check(recheckOnReturn.current);
    });
    const interval = setInterval(() => {
      if (AppState.currentState === 'active') void check();
    }, intervalMs);
    return () => {
      listener.remove();
      clearInterval(interval);
      pending.current?.abort();
      pending.current = null;
      checkedAt.current = 0;
    };
  }, [check]);

  useEffect(() => { setStoreError(''); }, [policyKey]);

  const openStore = async () => {
    if (!policy || !isOfficialStoreUrl(policy.platform, policy.storeUrl)) return;
    setOpening(true);
    setStoreError('');
    try {
      await Linking.openURL(policy.storeUrl);
    } catch {
      setStoreError('The store could not be opened. Please try again.');
    } finally {
      setOpening(false);
    }
  };

  const visible = !!policy && (mandatory || (decision === 'optional' && policyKey !== dismissed));
  const dismiss = () => { if (!mandatory) setDismissed(policyKey); };

  const checkManually = async () => {
    if (!platform || !installedBuild) return 'This version is delivered through the browser or a development build.';
    if (pending.current) return 'An update check is already running.';
    setDismissed(null);
    const latest = await check(true);
    if (latest === undefined) return 'Updates could not be checked. Try again shortly.';
    return decideUpdate(platform, installedBuild, latest) === 'current'
      ? 'Your app is up to date.' : 'An update is available.';
  };

  return (
    <UpdateCheckContext.Provider value={checkManually}>
      {children}
      {visible && policy && (
        <Modal visible transparent={!mandatory} animationType="fade" onRequestClose={dismiss}>
          <SafeAreaView style={[styles.safe, !mandatory && styles.overlay]}>
            <ScrollView contentContainerStyle={styles.content} keyboardShouldPersistTaps="handled">
              <View style={styles.card} accessibilityViewIsModal>
                {mandatory && <Text style={ScreenUI.eyebrow}>Update required</Text>}
                <Text accessibilityRole="header" style={ScreenUI.heading}>{policy.title}</Text>
                <Text style={ScreenUI.subtitle}>Installed version {nativeApplicationVersion} · Available version {policy.latestVersion}</Text>
                {!!policy.description && <Text style={styles.description}>{policy.description}</Text>}
                {!!policy.releaseNotes && <Text style={styles.notes}>{policy.releaseNotes}</Text>}
                {!!storeError && <Text accessibilityRole="alert" style={styles.error}>{storeError}</Text>}
                <ScreenButton label="Update now" busy={opening} onPress={() => void openStore()} />
                <ScreenButton variant="secondary" busy={mandatory && checking}
                  label={mandatory ? 'Check again' : 'Later'} onPress={mandatory ? () => void check(true) : dismiss} />
              </View>
            </ScrollView>
          </SafeAreaView>
        </Modal>
      )}
    </UpdateCheckContext.Provider>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: Premium.background },
  overlay: { backgroundColor: 'rgba(22,0,38,0.48)' },
  content: { flexGrow: 1, justifyContent: 'center', padding: 20 },
  card: { ...ScreenUI.card, gap: 12, width: '100%', maxWidth: 460, alignSelf: 'center' },
  description: { color: Premium.text, lineHeight: 22 },
  notes: { color: Premium.secondary, lineHeight: 21 },
  error: { color: '#991B1B', lineHeight: 20 },
});
