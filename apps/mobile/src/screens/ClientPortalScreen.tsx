import { AppText as Text } from '../components/AppText';
import { PremiumPressable } from '../components/PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScreenUI, withScreenStyles } from '../theme/screenUI';
import { ScreenEntrance } from '../components/ScreenEntrance';
import { PremiumTabNavigation, premiumTabScreenBackground } from '../components/PremiumTabNavigation';
import React from 'react';
import {
  View,
  ScrollView,
  TouchableOpacity,
  useWindowDimensions,
} from 'react-native';
import { DocumentVaultView } from '../components/DocumentVaultView';
import {
  MobileTab,
  ListingEnquiry,
} from '../types';
import type { DailyValuationUsage, UserProfile } from '@greenart/shared-types';
import { AccountSettings } from '../components/AccountSettings';

export interface ClientPortalScreenProps {
  bottomInset: number;
  profileViewMode: 'overview' | 'vault' | 'enquiries';
  setProfileViewMode: (m: 'overview' | 'vault' | 'enquiries') => void;
  submittedEnquiries: ListingEnquiry[];
  usage: DailyValuationUsage | null;
  onPremium: () => void;
  onRefreshUsage: () => void;
  setActiveTab: (tab: MobileTab) => void;
  setPreviousTab: (tab: MobileTab) => void;
  currentUser?: UserProfile | null;
  onLogout?: () => void;
  favourites?: any[];
  onRemoveFavourite?: (listingId: string) => void;
  onOpenFavouriteListing?: (listingId: string) => void;
}

export const ClientPortalScreen: React.FC<ClientPortalScreenProps> = ({
  bottomInset,
  profileViewMode,
  setProfileViewMode,
  submittedEnquiries,
  usage,
  onPremium,
  onRefreshUsage,
  setActiveTab,
  setPreviousTab,
  currentUser = null,
  onLogout,
  favourites = [],
  onRemoveFavourite,
  onOpenFavouriteListing,
}) => {
  const { reduced } = useReducedMotion();
  const { width } = useWindowDimensions();
  const isCompact = width < 370;

  return (
    <ScrollView
      style={{ flex: 1, backgroundColor: premiumTabScreenBackground }}
      contentContainerStyle={[styles.scrollBody, isCompact && { paddingHorizontal: 14, paddingTop: 14 }, { paddingBottom: 24 + bottomInset }]}
      showsVerticalScrollIndicator={false}
      nestedScrollEnabled={true}
      keyboardShouldPersistTaps="handled"
    >
      <ScreenEntrance>
        <View style={styles.screenHeaderBox}>
          <Text style={styles.viewTitle}>Account & Settings</Text>
        </View>

        <PremiumTabNavigation
          accessibilityLabel="Account sections"
          items={[
            { id: 'overview', label: 'Account Details', icon: 'account-circle-outline' },
            { id: 'vault', label: 'Title Vault', icon: 'folder-lock-outline' },
            { id: 'enquiries', label: 'My Enquiries', icon: 'message-text-outline', count: submittedEnquiries.length },
          ]}
          activeTab={profileViewMode}
          onTabChange={setProfileViewMode}
        />

        {profileViewMode === 'vault' ? (
          <DocumentVaultView />
        ) : profileViewMode === 'enquiries' ? (
          <View style={styles.card}>
            <Text style={styles.cardTitle}>My Direct Land Enquiries</Text>
            <Text style={styles.cardSubtitle}>
              Your enquiries sent directly to property owners:
            </Text>
            {submittedEnquiries.length === 0 ? (
              <View style={{ paddingVertical: 24, alignItems: 'center' }}>
                <Text style={{ fontSize: 13, color: '#64748B' }}>
                  No plot enquiries submitted yet.
                </Text>
                <PremiumPressable reducedMotion={reduced}
                  style={[styles.primaryActionBtn, { marginTop: 14 }]}
                  onPress={() => setActiveTab('marketplace')}
                >
                  <Text style={styles.primaryActionBtnText}>Browse Available Plots</Text>
                </PremiumPressable>
              </View>
            ) : (
              <View style={{ gap: 12, marginTop: 10 }}>
                {submittedEnquiries.map((enq) => (
                  <View
                    key={enq.id}
                    style={{
                      backgroundColor: '#FAF8FC',
                      padding: 14,
                      borderRadius: 10,
                      borderWidth: 1,
                      borderColor: '#E9D5FF',
                    }}
                  >
                    <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' }}>
                      <Text style={{ fontSize: 14, fontWeight: '700', color: '#0F172A', flex: 1 }}>
                        {enq.listingTitle}
                      </Text>
                      <View style={{ backgroundColor: '#FEFCE8', paddingHorizontal: 6, paddingVertical: 2, borderRadius: 4, borderWidth: 1, borderColor: '#FDE68A' }}>
                        <Text style={{ fontSize: 10.5, fontWeight: '700', color: '#92400E' }}>{(enq as any).status || 'Submitted'}</Text>
                      </View>
                    </View>
                    <Text style={{ fontSize: 11, color: '#64748B', marginTop: 4 }}>
                      Sent {new Date(enq.submittedAt).toLocaleDateString()}
                    </Text>
                    {enq.offeredPriceTotal && (
                      <Text style={{ fontSize: 12.5, fontWeight: '700', color: '#240046', marginTop: 6 }}>
                        Offer Consideration: ₹{enq.offeredPriceTotal.toLocaleString('en-IN')}
                      </Text>
                    )}
                    <Text style={{ fontSize: 12, color: '#334155', marginTop: 6, lineHeight: 18 }}>
                      "{enq.message}"
                    </Text>
                  </View>
                ))}
              </View>
            )}

            <View style={{ marginTop: 22, paddingTop: 18, borderTopWidth: 1, borderTopColor: '#E2E8F0' }}>
              <Text style={styles.cardTitle}>Saved Properties ({favourites.length})</Text>
              <Text style={styles.cardSubtitle}>
                Properties you have saved to your shortlist:
              </Text>
              {favourites.length === 0 ? (
                <Text style={{ fontSize: 13, color: '#64748B', marginTop: 10 }}>
                  No saved properties yet. Tap Save on any property in the Properties tab.
                </Text>
              ) : (
                <View style={{ gap: 10, marginTop: 10 }}>
                  {favourites.map((fav: any) => (
                    <View
                      key={fav.listingId}
                      style={{
                        backgroundColor: '#FAF8FC',
                        padding: 12,
                        borderRadius: 10,
                        borderWidth: 1,
                        borderColor: '#E9D5FF',
                        gap: 6,
                      }}
                    >
                      <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
                        <Text style={{ fontSize: 14, fontWeight: '700', color: '#0F172A', flex: 1 }}>
                          {fav.title}
                        </Text>
                        <Text style={{ fontSize: 11, fontWeight: '700', color: fav.isAvailable ? '#15803D' : '#991B1B' }}>
                          {fav.isAvailable ? 'Available' : 'Unavailable'}
                        </Text>
                      </View>
                      <Text style={{ fontSize: 12, color: '#64748B' }}>
                        {fav.locality}, {fav.district}
                        {fav.isAvailable && fav.askingPriceTotal > 0 ? ` · ₹${Number(fav.askingPriceTotal).toLocaleString('en-IN')}` : ''}
                      </Text>
                      <View style={{ flexDirection: 'row', gap: 10 }}>
                        {fav.isAvailable && onOpenFavouriteListing && (
                          <TouchableOpacity onPress={() => onOpenFavouriteListing(fav.listingId)}>
                            <Text style={{ fontSize: 12, fontWeight: '700', color: '#5A189A' }}>View Property</Text>
                          </TouchableOpacity>
                        )}
                        {onRemoveFavourite && (
                          <TouchableOpacity onPress={() => onRemoveFavourite(fav.listingId)}>
                            <Text style={{ fontSize: 12, fontWeight: '700', color: '#B91C1C' }}>Remove</Text>
                          </TouchableOpacity>
                        )}
                      </View>
                    </View>
                  ))}
                </View>
              )}
            </View>
          </View>
        ) : (
          <>
            {currentUser && <AccountSettings key={currentUser.id} user={currentUser} usage={usage}
              onPremium={onPremium} onRefreshUsage={onRefreshUsage} onSignOut={onLogout} />}

            {/* Quick Services & Tools */}
            <View style={styles.card}>
              <TouchableOpacity
                style={styles.navRowItem}
                onPress={() => setActiveTab('sell')}
                activeOpacity={0.75}
              >
                <Feather accessible={false} name="briefcase" size={21} color={P.purple} />
                <View style={{ flex: 1 }}>
                  <Text style={styles.navRowTitle}>Land Owner & Seller Workspace</Text>
                  <Text style={styles.navRowSub}>Manage plot listings, title documents, or list a property</Text>
                </View>
                <Feather accessible={false} name="chevron-right" size={19} color={P.secondary} />
              </TouchableOpacity>

              <View style={styles.navRowDivider} />

              <TouchableOpacity
                style={styles.navRowItem}
                onPress={() => {
                  setPreviousTab('profile');
                  setActiveTab('guideline');
                }}
                activeOpacity={0.75}
              >
                <Feather accessible={false} name="book-open" size={21} color={P.purple} />
                <View style={{ flex: 1 }}>
                  <Text style={styles.navRowTitle}>Methodology & Statutory Benchmarks</Text>
                  <Text style={styles.navRowSub}>TNREGINET guideline rate principles and 1km spatial engine</Text>
                </View>
                <Feather accessible={false} name="chevron-right" size={19} color={P.secondary} />
              </TouchableOpacity>
            </View>

          </>
        )}
      </ScreenEntrance>
    </ScrollView>
  );
};

const styles = withScreenStyles({
  scrollBody: {
    width: '100%',
    maxWidth: 960,
    alignSelf: 'center',
    padding: 20,
    gap: 16,
  },
  screenHeaderBox: {
    marginBottom: 4,
  },
  viewTitle: {
    fontSize: 20,
    fontWeight: '800',
    color: '#0F172A',
    letterSpacing: -0.3,
  },
  viewSubtitle: {
    fontSize: 12.5,
    color: '#64748B',
    marginTop: 2,
    lineHeight: 18,
  },
  card: {
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    padding: 16,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.05,
    shadowRadius: 6,
    elevation: 2,
  },
  navRowItem: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingVertical: 10,
  },
  navRowTitle: {
    fontSize: 13.5,
    fontWeight: '700',
    color: '#1E293B',
  },
  navRowSub: {
    fontSize: 11.5,
    color: '#64748B',
    marginTop: 2,
    lineHeight: 16,
  },
  navRowChevron: {
    fontSize: 14,
    color: '#D4AF37',
    fontWeight: '800',
    marginLeft: 10,
  },
  navRowDivider: {
    height: 1,
    backgroundColor: '#FAF5FF',
    marginVertical: 4,
  },
  cardTitle: {
    fontSize: 15,
    fontWeight: '800',
    color: '#0F172A',
  },
  cardSubtitle: {
    fontSize: 12,
    color: '#64748B',
    marginTop: 2,
    marginBottom: 10,
  },
  profileHeroRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 14,
  },
  profileHeroAvatar: {
    width: 48,
    height: 48,
    borderRadius: 24,
    alignItems: 'center',
    justifyContent: 'center',
  },
  profileHeroAvatarText: {
    color: '#FFFFFF',
    fontSize: 16,
    fontWeight: '800',
  },
  profileOrgName: {
    fontSize: 15,
    fontWeight: '800',
    color: '#0F172A',
  },
  profileRoleTitle: {
    fontSize: 12,
    color: '#64748B',
    marginTop: 1,
  },
  rolePill: {
    backgroundColor: '#FEFCE8',
    borderWidth: 1,
    borderColor: '#FDE68A',
    paddingHorizontal: 6,
    paddingVertical: 2,
    borderRadius: 4,
  },
  rolePillText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#B45309',
  },
  statusPill: {
    backgroundColor: '#ECFDF5',
    borderWidth: 1,
    borderColor: '#A7F3D0',
    paddingHorizontal: 6,
    paddingVertical: 2,
    borderRadius: 4,
  },
  statusPillText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#047857',
  },
  detailsList: {
    marginTop: 12,
    borderTopWidth: 1,
    borderTopColor: '#FAF5FF',
    paddingTop: 8,
  },
  detailRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    paddingVertical: 6,
  },
  detailKey: {
    fontSize: 12,
    color: '#64748B',
  },
  detailVal: {
    fontSize: 12,
    fontWeight: '700',
    color: '#0F172A',
  },
  editSection: {
    marginTop: 12,
    borderTopWidth: 1,
    borderTopColor: '#FAF5FF',
    paddingTop: 12,
    gap: 10,
  },
  sectionHeader: {
    fontSize: 13,
    fontWeight: '700',
    color: '#240046',
    marginBottom: 4,
  },
  fieldWrap: {
    gap: 4,
  },
  inputLabel: {
    fontSize: 11,
    fontWeight: '700',
    color: '#475569',
  },
  textInput: {
    backgroundColor: '#FAF8FC',
    borderWidth: 1,
    borderColor: '#E2E8F0',
    borderRadius: 8,
    paddingHorizontal: 12,
    paddingVertical: 8,
    fontSize: 13,
    color: '#0F172A',
  },
  alertBanner: {
    padding: 8,
    borderRadius: 6,
    borderWidth: 1,
    marginTop: 10,
  },
  profileNoticeText: {
    fontSize: 12,
    color: '#475569',
    lineHeight: 18,
  },
  primaryActionBtn: {
    backgroundColor: '#240046',
    borderRadius: 10,
    paddingVertical: 10,
    paddingHorizontal: 16,
    alignItems: 'center',
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  primaryActionBtnText: {
    color: '#FFFFFF',
    fontSize: 14.5,
    fontWeight: '600',
  },
  secondaryActionBtn: {
    backgroundColor: '#FAF5FF',
    borderRadius: 10,
    paddingVertical: 10,
    alignItems: 'center',
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  secondaryActionBtnText: {
    color: '#240046',
    fontSize: 14.5,
    fontWeight: '600',
  },
}, {
  scrollBody: { ...ScreenUI.content }, screenHeaderBox: { marginBottom: 0 }, viewTitle: ScreenUI.heading,
  card: ScreenUI.card, cardTitle: { color: P.text, fontSize: 18, lineHeight: 25 }, cardSubtitle: ScreenUI.subtitle,
  profileHeroRow: { gap: 14, alignItems: 'center' }, profileHeroAvatar: { backgroundColor: P.violet, width: 56, height: 56, borderRadius: 28, borderWidth: 1, borderColor: P.gold }, profileOrgName: { color: P.text, fontSize: 19, lineHeight: 27 }, profileRoleTitle: { ...ScreenUI.subtitle, fontSize: 13 },
  detailsList: { borderTopColor: P.border, marginTop: 20, paddingTop: 12 }, detailRow: { flexWrap: 'wrap', gap: 8, paddingVertical: 10 }, detailKey: { color: P.secondary, fontSize: 13 }, detailVal: { color: P.text, fontSize: 13, flexShrink: 1 },
  textInput: ScreenUI.input, inputLabel: { ...ScreenUI.section, fontSize: 12 }, editSection: { borderTopColor: P.border, marginTop: 18, paddingTop: 18, gap: 14 }, sectionHeader: { fontSize: 16, lineHeight: 24, color: P.violet },
  primaryActionBtn: ScreenUI.primary, primaryActionBtnText: ScreenUI.primaryText, secondaryActionBtn: ScreenUI.secondary, secondaryActionBtnText: ScreenUI.secondaryText,
  navRowItem: { minHeight: 76, paddingVertical: 14, gap: 13 }, navRowTitle: { color: P.text, fontSize: 14, lineHeight: 21 }, navRowSub: { color: P.secondary, fontSize: 12, lineHeight: 19, marginTop: 4 }, navRowDivider: { backgroundColor: P.border },
  statusPill: { backgroundColor: P.lavender, borderColor: P.border, borderRadius: 6, paddingVertical: 4, paddingHorizontal: 8 }, statusPillText: { color: P.purple, fontSize: 10, fontWeight: '600' }, alertBanner: { padding: 13, borderRadius: 12 },
});
