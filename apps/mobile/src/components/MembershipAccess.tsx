import React, { createContext, useContext, useEffect, useState } from 'react';
import { Platform, AppState, Modal, ScrollView, StyleSheet, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import MaterialCommunityIcons from '@expo/vector-icons/MaterialCommunityIcons';
import { mobileApi } from '../services/api';
import { connection } from '../services/apiErrors';
import { authService } from '../services/auth';
import { AccountMembership, membershipStore, activePremium, allowed } from '../services/membership';
import { Premium as P } from '../theme/premium';
import { ScreenUI } from '../theme/screenUI';
import { useReducedMotion } from '../hooks/useReducedMotion';
import { AppText as Text } from './AppText';
import { ScreenButton } from './ScreenButton';
import { BrokerCardEditor } from './BrokerCardView';

type Panel = 'premium'|'locked'|'card'|null;
type State = { data?: AccountMembership; failed: boolean; refresh: () => void; open: (panel: Panel) => void };
const Context = createContext<State>({ failed: false, refresh() {}, open() {} });
const date = (v: string) => new Date(v).toLocaleDateString('en-IN', { day:'numeric', month:'short', year:'numeric' });

export function MembershipProvider({ user, children }: { user?: string; children: React.ReactNode }) {
  const [data,setData] = useState<AccountMembership>();
  const [failed,setFailed] = useState(false);
  const [round,reload] = useState(0);
  const [panel,open] = useState<Panel>(null);
  const refresh = () => reload(n=>n+1);
  const { reduced } = useReducedMotion();
  useEffect(() => {
    const sub = AppState.addEventListener('change', value => { if (value==='active') refresh(); });
    const unsubscribe = connection.onRecovered(refresh);
    return () => { unsubscribe(); sub.remove(); };
  }, []);
  useEffect(() => {
    const token = authService.getAccessToken();
    if (!user || !token) return;
    const controller = new AbortController();
    setFailed(false);
    mobileApi.membership(token,controller.signal).then(result => {
      if (controller.signal.aborted) return;
      if (result.member.userId !== user) throw new Error('Membership account mismatch');
      setData(result);
    }).catch(() => {
      if (!controller.signal.aborted) { setFailed(true); setData(undefined); }
    });
    return () => controller.abort();
  }, [round,user,panel]);
  useEffect(() => {
    const until = data?.member.expiresAt;
    const remaining = until ? Date.parse(until)-Date.now() : 0;
    const timer = setTimeout(refresh, remaining>0 ? Math.min(remaining+100,300000) : 300000);
    return () => clearTimeout(timer);
  }, [data,round]);
  const close = () => open(null);
  return <Context.Provider value={{data,failed,refresh,open}}>
    {children}
    {panel==='locked' && <UpgradeSheet />}
    {(panel==='premium'||panel==='card') && <Modal animationType={reduced?'none':'slide'} onRequestClose={close}>
      <SafeAreaView style={{flex:1,backgroundColor:P.background}}>
        <ScrollView contentContainerStyle={styles.content}>
          <View style={styles.row}><Text style={ScreenUI.heading}>{panel==='card'?'My Broker Card':'Land OG Premium'}</Text>
            <ScreenButton label="Close" variant="text" onPress={close}/></View>
          {panel==='card' && allowed(data,'brokerCard') && authService.getAccessToken()
            ? <BrokerCardEditor token={authService.getAccessToken()!}/> : <PremiumScreen />}
        </ScrollView>
      </SafeAreaView>
    </Modal>}
  </Context.Provider>;
}

export function useFeaturePermission(feature: 'extraSearches'|'brokerCard') {
  return allowed(useContext(Context).data,feature);
}
export function PremiumBadge() {
  return <View style={{flexDirection:'row',alignItems:'center',gap:5}}>
    <MaterialCommunityIcons name="crown" size={19} color={P.gold}/><Text style={styles.title}>Premium</Text>
  </View>;
}
export function LockedFeature() {
  return <MaterialCommunityIcons accessibilityLabel="Locked" name="lock-outline" size={18} color={P.secondary}/>;
}
export function MembershipStatusCard({ profile=false }: { profile?: boolean }) {
  const {data,failed,refresh,open} = useContext(Context);
  const card = useFeaturePermission('brokerCard');
  if (!data) return failed ? <ScreenButton label="Membership unavailable · Retry" variant="text" onPress={refresh}/> :
    <View accessibilityLabel="Loading membership" accessibilityState={{busy:true}} style={styles.skeleton}/>;
  const m=data.member;
  const premium=activePremium(data);
  return <View style={styles.box}>
    <View style={styles.row}>
      <View style={{flexShrink:1}}>{premium?<PremiumBadge/>:<Text style={styles.title}>{profile?'Free':'Land OG Premium'}</Text>}
        <Text style={ScreenUI.subtitle}>{premium?'Active membership':profile?'Active membership':'Compare plans'}</Text></View>
      <ScreenButton variant="compact" label={premium?(profile?'Manage Membership':'View details'):'Explore Premium'} onPress={()=>open('premium')}/>
    </View>
    {profile && <>
      <Text style={ScreenUI.subtitle}>{m.tier} · {m.status} · Activated {date(m.activatedAt)}{m.expiresAt?' · Ends '+date(m.expiresAt):''}</Text>
      {m.source==='Development' && <Text>Development simulation</Text>}
      <View style={styles.row}><Text style={styles.title}>Digital Broker Card</Text>
        {!card && <LockedFeature/>}<ScreenButton variant="text" label={card?'Open card':'View access'} onPress={()=>open(card?'card':'locked')}/></View>
    </>}
  </View>;
}

function PremiumScreen() {
  const {data}=useContext(Context);
  if (!data) return <MembershipStatusCard/>;
  const {plans,member:m}=data;
  return <>
    <View style={styles.box}>
      {activePremium(data)?<PremiumBadge/>:<Text style={styles.title}>Free membership</Text>}
      <Text>{m.tier} · {m.status} · {m.source}</Text>
      <Text style={ScreenUI.subtitle}>Activated {date(m.activatedAt)}{m.expiresAt?' · Ends '+date(m.expiresAt):''}</Text>
      <Text>{m.searches} searches today · Daily plan limit {data.features.dailyLimit}</Text>
    </View>
    <Text style={styles.title}>Compare benefits</Text>
    {(['free','premium'] as const).map(key=><View key={key} style={[styles.box,key==='premium' && {borderColor:P.gold}]}>
      {key==='premium'?<PremiumBadge/>:<Text style={styles.title}>Free</Text>}
      <Text>{plans[key].dailyLimit} daily valuation searches</Text>
      <Text style={ScreenUI.subtitle}>Digital Broker Card · {plans[key].brokerCard?'Included':'Unavailable'}</Text>
    </View>)}
    <Text style={styles.title}>Pricing coming soon</Text>
    <Text style={ScreenUI.subtitle}>{(membershipStore(data, Platform.OS)?.provider ?? Platform.OS) === "ios" ? "Apple StoreKit is planned for iOS." : "Google Play Billing is planned for Android."} Purchases are unavailable.</Text>
    <ScreenButton label="Upgrade to Premium · Coming Soon" disabled onPress={()=>{}}/>
    <Text style={styles.title}>Membership history</Text>
    {!data.history.length && <Text>No changes recorded.</Text>}
    {data.history.map((e,i)=><Text key={i} style={ScreenUI.subtitle}>{date(e.recordedAt)} · {e.action} · {e.source}</Text>)}
  </>;
}

export function UpgradeSheet() {
  const {open,data}=useContext(Context);
  const {reduced}=useReducedMotion();
  return <Modal transparent animationType={reduced?'none':'fade'} onRequestClose={()=>open(null)}>
    <View style={{flex:1,justifyContent:'flex-end',backgroundColor:'#24004666'}}>
      <SafeAreaView edges={['bottom']} style={[styles.content,{backgroundColor:P.surface,borderTopLeftRadius:20,borderTopRightRadius:20}]}>
        <PremiumBadge/><Text>{data?.plans.premium.brokerCard?'Digital Broker Card requires active Premium membership.':'Digital Broker Card access is currently unavailable.'}</Text>
        <ScreenButton label="Explore Premium" onPress={()=>open('premium')}/>
        <ScreenButton label="Close" variant="text" onPress={()=>open(null)}/>
      </SafeAreaView>
    </View>
  </Modal>;
}

export function MembershipLimit({dismiss}: {dismiss:()=>void}) {
  const {open}=useContext(Context);
  useEffect(()=>{open('premium'); dismiss();},[open,dismiss]);
  return null;
}
const styles=StyleSheet.create({
  content:{padding:18,gap:14,width:'100%',maxWidth:680,alignSelf:'center'},
  row:{flexDirection:'row',flexWrap:'wrap',alignItems:'center',justifyContent:'space-between',gap:8},
  box:{backgroundColor:P.surface,borderWidth:1,borderColor:P.border,borderRadius:14,padding:13,gap:8,marginVertical:6},
  title:{color:P.violet,fontSize:16,fontWeight:'700'},
  skeleton:{height:66,backgroundColor:P.lavender,borderRadius:14,marginVertical:6},
});
