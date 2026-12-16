import React, { useEffect, useRef, useState } from 'react';
import { AppState, Image, Modal, Pressable, StyleSheet, Text, View, Linking } from 'react-native';
import { CameraView, Camera } from 'expo-camera';
import * as Location from 'expo-location';
import { randomUUID } from 'expo-crypto';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { mobileApi } from '../services/api';
import { gpsRequest, matchLabel, metadata, permissions, Preview, Rules, Shot, usable } from '../services/gpsPhoto';
import { LoadingStatus } from './LoadingStatus';

type Props = { listing: string; token: string; close: () => void; saved: (id: string, version: number, uri: string) => void };
const gold = '#D4AF37';
const message = (e: unknown) => e instanceof Error ? e.message : 'Camera unavailable. Try again.';

export function GpsCamera({ listing, token, close, saved }: Props) {
  const url = mobileApi.getBaseUrl() + '/properties/' + listing + '/gps';
  const camera = useRef<CameraView>(null);
  const lock = useRef(false);
  const insets = useSafeAreaInsets();
  const [rules, setRules] = useState<Rules>();
  const [point, setPoint] = useState<Location.LocationObject>();
  const [active, setActive] = useState(true);
  const [ready, setReady] = useState(false);
  const [front, setFront] = useState(false);
  const [flash, setFlash] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState('');
  const [attempt, retry] = useState(0);
  const [shot, setShot] = useState<Shot>();
  const [preview, setPreview] = useState<Preview>();
  const [now, tick] = useState(Date.now());
  useEffect(() => {
    const sub = AppState.addEventListener('change', state => {
      if (state !== 'active') {
        setRules(undefined);
        setReady(false);
      }
      setActive(state === 'active');
    });
    return () => sub.remove();
  }, []);
  useEffect(() => {
    if (!active || shot || error) return;
    let live = true;
    let subscription: Location.LocationSubscription | undefined;
    let last = Date.now();
    setReady(false);
    setPoint(undefined);
    setRules(undefined);
    setError('');
    const timer = setInterval(() => {
      tick(Date.now());
      if (Date.now() - last > 30000) {
        setError('GPS timed out. Move outdoors and retry.');
        subscription?.remove();
        live = false;
        clearInterval(timer);
      }
    }, 1000);
    async function start() {
      await permissions(Camera.requestCameraPermissionsAsync, Location.requestForegroundPermissionsAsync);
      if (!live) return;
      if (!await Location.hasServicesEnabledAsync()) throw Error('Turn on device location and retry.');
      if (!live) return;
      const settings = await gpsRequest<Rules>(url + '/settings', token);
      if (!live) return;
      setRules(settings);
      subscription = await Location.watchPositionAsync({ accuracy: Location.Accuracy.High, distanceInterval: 0, timeInterval: 1500 }, p => {
        if (!live) return;
        if (usable(p, settings, Date.now())) last = Date.now();
        setPoint(p);
        tick(Date.now());
      }, () => { if (live) setError('GPS unavailable. Check location settings.'); });
      if (!live) subscription.remove();
    }
    start().catch(e => { clearInterval(timer); if (live) setError(message(e)); });
    return () => { live = false; clearInterval(timer); subscription?.remove(); };
  }, [active, shot, attempt, token, url, error]);

  async function run(label: string, action: () => Promise<void>) {
    if (lock.current) return;
    lock.current = true;
    setBusy(label);
    setError('');
    try { await action(); }
    catch (e) { setError(message(e)); }
    finally { lock.current = false; setBusy(''); }
  }
  async function prepare(photo: Shot) {
    setPreview(await gpsRequest<Preview>(url + '/preview', token, photo.fix));
  }
  function capture() {
    void run('Preparing preview…', async () => {
      const date = new Date();
      if (!point || !rules || !usable(point, rules, +date) || !camera.current) throw Error('Wait for a fresh location.');
      const fix = metadata(randomUUID(), point, date);
      const image = await camera.current.takePictureAsync({ quality: 1, skipProcessing: false });
      if (!image) throw Error('Camera failed. Please retry.');
      const photo = { ...image, fix };
      setShot(photo);
      await prepare(photo);
    });
  }
  function upload(photo: Shot) {
    void run('Uploading…', async () => {
      const data = new FormData();
      data.append('metadata', JSON.stringify(photo.fix));
      data.append('file', { uri: photo.uri, name: 'gps.jpg', type: 'image/jpeg' } as any);
      const result = await gpsRequest<{ id: string; version: number }>(url, token, data, n => setBusy(n === 100 ? 'Saving photo…' : 'Uploading ' + n + '%'));
      saved(result.id, result.version, photo.uri);
    });
  }
  const ok = point && rules && usable(point, rules, now);
  const action = (label: string, onPress: () => void) => <Pressable disabled={!!busy} onPress={onPress} hitSlop={8}>
    <Text style={s.button}>{label}</Text></Pressable>;
  return <Modal visible onRequestClose={() => !busy && close()}>
    <View style={{ flex: 1, backgroundColor: '#121212', paddingLeft: insets.left, paddingRight: insets.right, paddingTop: insets.top, paddingBottom: insets.bottom }}>
      <View style={s.row}>{action('‹ Back', close)}<Text style={s.title}>GPS Camera</Text>
        {!shot && !front ? action(flash ? 'Flash on' : 'Flash off', () => setFlash(!flash)) : <View />}</View>
      <View style={{ flex: 1, justifyContent: 'center', alignItems: 'center' }}>
        {shot ? <View style={{ width: '100%', maxHeight: '100%', aspectRatio: shot.width / shot.height }}>
          <Image source={{ uri: shot.uri }} style={StyleSheet.absoluteFill} resizeMode="contain" />
          {preview && <View style={s.stamp}>{preview.lines.map((line, i) => <Text key={i} adjustsFontSizeToFit numberOfLines={1}
            style={{ color: i ? 'white' : gold, fontSize: 12, fontWeight: i ? '400' : '700' }}>{line}</Text>)}</View>}
        </View> : active && rules && !error && <CameraView ref={camera} key={String(front)} style={StyleSheet.absoluteFill}
          facing={front ? 'front' : 'back'} flash={!front && flash ? 'on' : 'off'} onCameraReady={() => setReady(true)}
          onMountError={() => { setFront(false); setError('Camera unavailable. Check access and retry.'); }} />}
      </View>
      {busy && <View style={{ backgroundColor: 'white', paddingHorizontal: 16 }}><LoadingStatus label={busy} /></View>}
      {!!error && <View><Text style={s.info}>{error}</Text>
        {!shot && <View style={s.row}>{action('Settings', () => void Linking.openSettings())}{action('Retry', () => { setError(''); retry(x => x + 1); })}</View>}</View>}
      {shot ? <>
        {preview && <><Text style={[s.info, { color: preview.mismatch ? gold : 'white' }]}>{matchLabel(preview)}</Text>
          <Text numberOfLines={2} style={s.info}>{preview.address || 'Address unavailable'}</Text></>}
        <View style={s.row}>{action('Retake', () => { setRules(undefined); setReady(false); setShot(undefined); setPreview(undefined); setError(''); })}
          {preview ? action('Use Photo', () => upload(shot)) : action('Retry preview', () => void run('Preparing preview…', () => prepare(shot)))}</View>
      </> : !error && <>
        <Text style={s.info}>{ok ? (point.coords.accuracy! <= rules.preferred ? 'GPS · Excellent' : 'GPS · Ready') : 'Finding accurate GPS…'}
          {point && '   ±' + Math.ceil(point.coords.accuracy ?? 0) + ' m\n' + point.coords.latitude.toFixed(6) + ', ' + point.coords.longitude.toFixed(6)}</Text>
        <View style={s.row}><View style={{ width: 65 }} />
          <Pressable accessibilityLabel="Take GPS photo" accessibilityRole="button" disabled={!ok || !ready || !!busy} onPress={capture}
            style={[s.shutter, { opacity: ok && ready ? 1 : .35 }]}><View style={s.inner} /></Pressable>
          {action('Switch', () => { setReady(false); setFront(!front); })}</View>
      </>}
    </View>
  </Modal>;
}
const s = StyleSheet.create({
  row: { flexWrap: "wrap", flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', paddingHorizontal: 18, paddingVertical: 13 },
  button: { fontWeight: '700', color: gold, padding: 6 },
  title: { color: 'white', fontWeight: '700', fontSize: 17 },
  info: { color: 'white', fontSize: 13, lineHeight: 18, textAlign: 'center', marginTop: 8, paddingHorizontal: 12 },
  stamp: { position: 'absolute', bottom: 0, width: '100%', padding: 9, backgroundColor: 'rgba(36,0,70,.78)' },
  shutter: { width: 68, height: 68, borderRadius: 34, borderColor: gold, borderWidth: 3, padding: 4 },
  inner: { flex: 1, borderRadius: 30, backgroundColor: 'white' },
});
