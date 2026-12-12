import { useEffect, useMemo, useState } from 'react';
import { Image, Platform, ScrollView, Share, StyleSheet, Switch, View } from 'react-native';
import { toQR } from 'toqr';
import type { BrokerCard, BrokerCardInput } from '@greenart/shared-types';
import { AppText as Text } from './AppText';
import { FormField } from './FormField';
import { ScreenButton } from './ScreenButton';
import { mobileApi } from '../services/api';
import { ScreenUI } from '../theme/screenUI';

const blank: BrokerCardInput = { brokerName: '', businessName: '', operatingLocation: '', sharePhone: false };
const escapeXml = (value: string) => value.replace(/[&<>"']/g, character =>
  ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;' }[character]!));

function qrMatrix(url: string) {
  const modules = toQR(url);
  const size = Math.sqrt(modules.length);
  if (!Number.isInteger(size)) throw new Error('Invalid QR matrix');
  return { modules, size };
}

function download(card: BrokerCard, qr: ReturnType<typeof qrMatrix>) {
  const modules = Array.from(qr.modules, (value, index) => value
    ? `<rect x="${index % qr.size + 4}" y="${Math.floor(index / qr.size) + 4}" width="1" height="1"/>` : '').join('');
  const codeSize = qr.size + 8;
  const fields = ['GreenArt • Premium Broker', card.brokerName, card.businessName,
    card.operatingLocation, card.publicPhone ?? '', card.brokerId,
    card.expiresAt ? `Membership valid through ${new Date(card.expiresAt).toLocaleDateString('en-IN', { timeZone: 'Asia/Kolkata' })}` : ''];
  const labels = fields.map((value, index) =>
    `<text x="26" y="${52 + index * 28}" font-size="${index === 1 ? 22 : 14}">${escapeXml(value)}</text>`).join('');
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 440 460"><rect width="440" height="460" fill="white"/><g fill="#260840" font-family="sans-serif">${labels}</g><svg x="88" y="225" width="215" height="215" viewBox="0 0 ${codeSize} ${codeSize}" shape-rendering="crispEdges">${modules}</svg></svg>`;
  const url = URL.createObjectURL(new Blob([svg], { type: 'image/svg+xml' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = 'greenart-broker-card.svg';
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function BrokerCardView({ card, share = false }: { card: BrokerCard; share?: boolean }) {
  const [note, setNote] = useState('');
  const qr = useMemo(() => card.active && card.publicUrl ? qrMatrix(card.publicUrl) : null, [card.active, card.publicUrl]);
  const shareCard = async () => {
    if (!card.publicUrl) return;
    try {
      if (Platform.OS !== 'web') await Share.share({ message: card.publicUrl });
      else if (navigator.share) await navigator.share({ title: card.brokerName, url: card.publicUrl });
      else {
        await navigator.clipboard.writeText(card.publicUrl);
        setNote('Public link copied.');
      }
    } catch {
      setNote('Use the public link below to share this card.');
    }
  };

  return <View style={styles.card}>
    {!!card.photoUrl && <Image source={{ uri: card.photoUrl }} accessibilityLabel="Broker profile photo" style={styles.photo} />}
    <Text style={ScreenUI.heading}>{card.brokerName}</Text>
    <Text style={ScreenUI.subtitle}>{card.businessName} · {card.operatingLocation}</Text>
    <Text style={ScreenUI.subtitle}>Broker ID {card.brokerId}</Text>
    {!!card.businessDescription && <Text>{card.businessDescription}</Text>}
    {!!card.publicPhone && <Text>{card.publicPhone}</Text>}
    <Text>{card.active ? 'Active Premium membership' : 'Inactive Broker Card'}</Text>
    {!!card.expiresAt && card.active && <Text style={ScreenUI.subtitle}>
      Valid through {new Date(card.expiresAt).toLocaleDateString('en-IN', { timeZone: 'Asia/Kolkata' })}
    </Text>}
    {qr && <View style={styles.qr} accessible accessibilityLabel="QR code for this broker’s public profile">
      {Array.from({ length: qr.size }, (_, row) => <View style={styles.qrRow} key={row}>
        {Array.from({ length: qr.size }, (_, col) => <View key={col} style={{
          width: 3, height: 3, backgroundColor: qr.modules[row * qr.size + col] ? '#000' : '#fff',
        }} />)}
      </View>)}
    </View>}
    {share && card.active && !card.publicUrl && <Text>Public sharing is currently unavailable.</Text>}
    {share && card.active && card.publicUrl && <>
      <Text selectable style={ScreenUI.subtitle}>{card.publicUrl}</Text>
      <ScreenButton label="Share Broker Card" variant="secondary" onPress={() => void shareCard()} />
      {Platform.OS === 'web' && qr && <ScreenButton label="Download card image" variant="secondary" onPress={() => download(card, qr)} />}
    </>}
    {!!note && <Text accessibilityLiveRegion="polite">{note}</Text>}
  </View>;
}

export function BrokerCardEditor({ token }: { token: string }) {
  const [card, setCard] = useState<BrokerCard | null>(null);
  const [input, setInput] = useState(blank);
  const [eligible, setEligible] = useState(false);
  const [editing, setEditing] = useState(false);
  const [status, setStatus] = useState('Loading Broker Card…');
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    let current = true;
    void mobileApi.getBrokerCard(token).then(result => {
      if (!current) return;
      setCard(result.card);
      setEligible(result.eligible);
      setStatus(result.eligible ? '' : 'An active Premium membership with Broker Card access is required.');
      if (result.card) {
        const { brokerName, businessName, operatingLocation, businessDescription, publicPhone, photoUrl } = result.card;
        setInput({ brokerName, businessName, operatingLocation, businessDescription: businessDescription ?? '',
          phone: publicPhone ?? '', sharePhone: !!publicPhone, photoUrl: photoUrl ?? '' });
      }
    }).catch(() => { if (current) setStatus('Could not load the Broker Card. Reopen this screen to retry.'); });
    return () => { current = false; };
  }, [token]);
  const save = async () => {
    if (busy) return;
    setBusy(true);
    try {
      const saved = await mobileApi.saveBrokerCard(token, { ...input, phone: input.sharePhone ? input.phone?.trim() || undefined : undefined });
      setCard(saved);
      setEditing(false);
      setStatus('Broker Card saved.');
    } catch {
      setStatus('Could not save the card. Check the required fields, photo URL and membership.');
    } finally {
      setBusy(false);
    }
  };
  return <View style={styles.card}>
    {!!status && <Text accessibilityLiveRegion="polite">{status}</Text>}
    {card && !editing && <BrokerCardView card={card} share />}
    {eligible && !card?.suspended && (editing ? <>
      {([
        ['brokerName', 'Broker name', 120], ['businessName', 'Business or agency', 150],
        ['operatingLocation', 'Operating location', 150], ['businessDescription', 'Business description', 500],
        ['photoUrl', 'Public HTTPS photo URL', 500],
      ] as const).map(([key, label, maxLength]) => <FormField key={key} label={label} maxLength={maxLength}
        value={input[key] ?? ''} onChangeText={value => setInput(old => ({ ...old, [key]: value }))} />)}
      <View style={styles.consent}><Text>Show phone number on my public card</Text>
        <Switch accessibilityLabel="Show phone number on my public card" value={input.sharePhone}
          onValueChange={value => setInput(old => ({ ...old, sharePhone: value }))} /></View>
      {input.sharePhone && <FormField label="Public phone" value={input.phone ?? ''} keyboardType="phone-pad"
        maxLength={25} onChangeText={value => setInput(old => ({ ...old, phone: value }))} />}
      <ScreenButton label="Save Broker Card" busy={busy} onPress={() => void save()}
        disabled={!input.brokerName.trim() || !input.businessName.trim() || !input.operatingLocation.trim()} />
      <ScreenButton label="Cancel editing" variant="secondary" disabled={busy} onPress={() => setEditing(false)} />
    </> : <ScreenButton label={card ? 'Edit Broker Card' : 'Create Broker Card'} onPress={() => setEditing(true)} />)}
  </View>;
}

export function PublicBrokerProfile({ id }: { id: string }) {
  const [result, setResult] = useState<BrokerCard | null>();
  useEffect(() => {
    const controller = new AbortController();
    void mobileApi.getPublicBrokerCard(id, controller.signal).then(setResult).catch(() => {
      if (!controller.signal.aborted) setResult(null);
    });
    return () => controller.abort();
  }, [id]);
  return <ScrollView contentContainerStyle={styles.public}>
    {result ? <BrokerCardView card={result} /> : <Text style={ScreenUI.heading}>
      {result === undefined ? 'Loading Broker Card…' : 'This Broker Card is unavailable.'}
    </Text>}
  </ScrollView>;
}

const styles = StyleSheet.create({
  card: { ...ScreenUI.card, gap: 12 },
  photo: { width: 72, height: 72, borderRadius: 36 },
  public: { padding: 20, width: '100%', maxWidth: 540, alignSelf: 'center' },
  qr: { alignSelf: 'flex-start', backgroundColor: '#fff', padding: 12 },
  qrRow: { flexDirection: 'row' },
  consent: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 },
});
