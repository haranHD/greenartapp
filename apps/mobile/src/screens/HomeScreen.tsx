import { MembershipStatusCard } from '../components/MembershipAccess';
import { AppText as Text, AppTextInput as TextInput } from '../components/AppText';
import React, { useEffect, useRef, useState } from 'react';
import Feather from '@expo/vector-icons/Feather';
import {
  View,
  ScrollView,
  TouchableOpacity,
  ActivityIndicator,
  StyleSheet,
  Platform,
  useWindowDimensions,
  Animated,
  Easing,
} from 'react-native';
import { LocalitySearchError } from '../components/LocalitySearchError';
import { Premium } from '../theme/premium';
import { PropertyHero } from '../components/PropertyHero';
import { PremiumPressable } from '../components/PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import { Colors } from '../theme/colors';
import { FeatureIcon } from '../components/FeatureIcon';
import { searchHistoryService, SearchHistoryItem } from '../services/searchHistory';
import {
  MobileTab,
  LocalityReference,
  LocalitySuggestionDto,
  EstimateStep,
} from '../types';
import { MarketplaceListing } from '@greenart/shared-types';
import { PropertyThumbnail } from '../components/PropertyThumbnail';

export interface HomeScreenProps {
  homeSearchQuery: string;
  setHomeSearchQuery: (q: string) => void;
  isSearchingHomeGeocode: boolean;
  homeGeocodingSuggestions: LocalitySuggestionDto[];
  homeFilteredSuggestions: LocalityReference[];
  resolvingPlaceId: string | null;
  searchError: string | null;
  onRetrySearch: () => void;
  handleSelectGeocodingSuggestion: (item: LocalitySuggestionDto, fromTab: 'home') => void;
  handleSelectLocalityRef: (loc: LocalityReference) => void;
  handleSelectCoordinates?: (lat: number, lng: number, localityName: string) => void;
  activeLocality: string;
  targetLat: number;
  targetLng: number;
  currentUsageObj: { id: number; label: string };
  executeCalculation: (lat: number, lng: number, usage: number) => void;
  setActiveTab: (tab: MobileTab) => void;
  setEstimateStep: (step: EstimateStep) => void;
  setPreviousTab: (tab: MobileTab) => void;
  marketplaceListings?: MarketplaceListing[];
  onSelectListing?: (listing: MarketplaceListing) => void;
}

export const HomeScreen: React.FC<HomeScreenProps> = ({
  homeSearchQuery,
  setHomeSearchQuery,
  isSearchingHomeGeocode,
  homeGeocodingSuggestions,
  homeFilteredSuggestions,
  resolvingPlaceId,
  searchError,
  onRetrySearch,
  handleSelectGeocodingSuggestion,
  handleSelectLocalityRef,
  handleSelectCoordinates,
  activeLocality,
  targetLat,
  targetLng,
  currentUsageObj,
  executeCalculation,
  setActiveTab,
  setEstimateStep,
  setPreviousTab,
  marketplaceListings = [],
  onSelectListing,
}) => {
  const [searchFocused, setSearchFocused] = useState(false);
  const [searchHistory, setSearchHistory] = useState<SearchHistoryItem[]>(() =>
    searchHistoryService.getHistory()
  );

  useEffect(() => {
    const unsub = searchHistoryService.subscribe((items: SearchHistoryItem[]) => {
      setSearchHistory(items);
    });
    return unsub;
  }, []);

  const handleSelectHistoryItem = (item: SearchHistoryItem) => {
    if (item.latitude && item.longitude && handleSelectCoordinates) {
      handleSelectCoordinates(item.latitude, item.longitude, item.name);
    } else {
      setHomeSearchQuery(item.name);
    }
    setSearchFocused(false);
  };

  const matchingHistory = homeSearchQuery.trim()
    ? searchHistory.filter(
      (h: SearchHistoryItem) =>
        h.name.toLowerCase().includes(homeSearchQuery.toLowerCase().trim()) ||
        (h.district && h.district.toLowerCase().includes(homeSearchQuery.toLowerCase().trim()))
    )
    : searchHistory;
  const { width, fontScale } = useWindowDimensions();
  const wide = width >= 768;
  const isCompact = width < 370;
  const stacked = isCompact || width / fontScale < 480;
  const { reduced: reducedMotion, ready } = useReducedMotion();
  const entrance = useRef(new Animated.Value(1)).current;
  const focus = useRef(new Animated.Value(0)).current;
  useEffect(() => {
    if (!ready || reducedMotion) { entrance.setValue(1); return; }
    entrance.setValue(.96);
    const animation = Animated.timing(entrance, { toValue: 1, duration: 300, easing: Easing.out(Easing.cubic), useNativeDriver: Platform.OS !== 'web' });
    animation.start(); return () => animation.stop();
  }, [ready, reducedMotion, entrance]);
  useEffect(() => {
    focus.stopAnimation();
    if (reducedMotion) { focus.setValue(searchFocused ? 1 : 0); return; }
    const animation = Animated.timing(focus, { toValue: searchFocused ? 1 : 0, duration: 160, useNativeDriver: false });
    animation.start(); return () => animation.stop();
  }, [searchFocused, reducedMotion, focus]);
  return (
    <ScrollView
      style={{ flex: 1, backgroundColor: Premium.background }}
      contentContainerStyle={[styles.scrollBody, { paddingHorizontal: isCompact ? 14 : 20, paddingTop: isCompact ? 14 : 20, paddingBottom: 24 }]}
      showsVerticalScrollIndicator={false}
      keyboardShouldPersistTaps="handled"
      nestedScrollEnabled={true}
    >
      <Animated.View style={{ gap: isCompact ? 14 : 16, opacity: entrance, transform: [{ translateY: entrance.interpolate({ inputRange: [.96, 1], outputRange: [5, 0], extrapolate: 'clamp' }) }] }}>
        <View style={[styles.heroSearchLayout, wide && styles.heroSearchLayoutWide]}>
          <PropertyHero wide={wide} compact={isCompact} />

          {/* Primary Location-Search Card */}
          <View style={[styles.primarySearchCard, isCompact && { padding: 14 }, wide && { flex: 1, justifyContent: 'center' }]}>
            <View style={styles.searchHeading}><Feather accessible={false} name="map-pin" size={19} color={Premium.purple} /><Text style={styles.searchCardTitle}>Find a property</Text></View>
            <Text style={styles.searchCardSub}>
              Choose the property location you want to research.
            </Text>

            <Animated.View style={[styles.searchBarBox, { borderColor: focus.interpolate({ inputRange: [0, 1], outputRange: [Premium.border, Premium.highlight] }) }, searchFocused && styles.searchFocus]}>
              <Feather accessible={false} name="search" size={18} color="#73677C" style={{ marginRight: 10 }} />
              <TextInput
                accessibilityLabel="Search property location"
                autoCorrect={false}
                style={[styles.searchBarInput, Platform.OS === 'web' && ({ outlineStyle: 'none' } as any)]}
                onFocus={() => setSearchFocused(true)}
                onBlur={() => setSearchFocused(false)}
                placeholder="Search a locality, town or district"
                placeholderTextColor="#94A3B8"
                value={homeSearchQuery}
                onChangeText={setHomeSearchQuery}
                returnKeyType="search"
              />
              {homeSearchQuery ? (
                <TouchableOpacity onPress={() => setHomeSearchQuery('')} accessibilityLabel="Clear location search" style={{ minWidth: 44, minHeight: 44, justifyContent: 'center', alignItems: 'center' }}>
                  <Feather accessible={false} name="x" size={17} color={Premium.secondary} />
                </TouchableOpacity>
              ) : null}
            </Animated.View>

            {/* Search History Dropdown (when query is empty and input is focused) */}
            {searchFocused && homeSearchQuery.trim() === '' && searchHistory.length > 0 && (
              <View style={styles.suggestionsContainer}>
                <View style={styles.historyHeaderRow}>
                  <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
                    <Feather name="clock" size={13} color="#6B21A8" />
                    <Text style={styles.historyHeaderText}>Recent searches</Text>
                  </View>
                  <TouchableOpacity
                    onPress={() => searchHistoryService.clearHistory()}
                    hitSlop={{ top: 8, bottom: 8, left: 8, right: 8 }}
                  >
                    <Text style={styles.historyClearText}>Clear</Text>
                  </TouchableOpacity>
                </View>

                {searchHistory.map((item: SearchHistoryItem) => (
                  <View key={item.id} style={styles.suggestionRow}>
                    <TouchableOpacity
                      style={{ flex: 1, flexDirection: 'row', alignItems: 'center', gap: 10 }}
                      onPress={() => handleSelectHistoryItem(item)}
                    >
                      <Feather name="clock" size={15} color="#94A3B8" />
                      <View style={{ flex: 1 }}>
                        <Text style={styles.suggestionName}>{item.name}</Text>
                        {item.district ? <Text style={styles.suggestionDistrict}>{item.district}</Text> : null}
                      </View>
                      <View style={styles.historyBadge}>
                        <Text style={styles.historyBadgeText}>Recent</Text>
                      </View>
                    </TouchableOpacity>

                    <TouchableOpacity
                      onPress={() => searchHistoryService.removeSearch(item.id)}
                      style={{ padding: 6 }}
                      hitSlop={{ top: 6, bottom: 6, left: 6, right: 6 }}
                    >
                      <Feather name="x" size={14} color="#94A3B8" />
                    </TouchableOpacity>
                  </View>
                ))}
              </View>
            )}

            {/* Autocomplete Suggestions Dropdown */}
            {homeSearchQuery.trim() !== '' && (
              <View style={styles.suggestionsContainer}>
                {searchError && <LocalitySearchError message={searchError} onRetry={onRetrySearch} />}
                {!searchError && homeSearchQuery.trim().length < 2 && <Text style={styles.searchingText}>Type at least 2 characters to search.</Text>}
                {isSearchingHomeGeocode && homeGeocodingSuggestions.length === 0 && (
                  <View style={styles.searchingRow}>
                    <ActivityIndicator size="small" color={Colors.primary} />
                    <Text style={styles.searchingText}>Finding matching locations…</Text>
                  </View>
                )}

                {/* Matching recent search history items */}
                {matchingHistory.length > 0 && (
                  <>
                    <View style={styles.historyHeaderRow}>
                      <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
                        <Feather name="clock" size={12} color="#6B21A8" />
                        <Text style={styles.historyHeaderText}>Recent search match</Text>
                      </View>
                    </View>
                    {matchingHistory.slice(0, 3).map((item: SearchHistoryItem) => (
                      <TouchableOpacity
                        key={`hist-${item.id}`}
                        style={styles.suggestionRow}
                        onPress={() => handleSelectHistoryItem(item)}
                      >
                        <Feather name="clock" size={15} color="#6B21A8" style={{ marginRight: 4 }} />
                        <View style={{ flex: 1 }}>
                          <Text style={styles.suggestionName}>{item.name}</Text>
                          {item.district ? <Text style={styles.suggestionDistrict}>{item.district}</Text> : null}
                        </View>
                        <View style={styles.historyBadge}>
                          <Text style={styles.historyBadgeText}>Recent</Text>
                        </View>
                      </TouchableOpacity>
                    ))}
                  </>
                )}

                {/* Google Places Geocoding Suggestions */}
                {homeGeocodingSuggestions.map((item) => (
                  <TouchableOpacity
                    key={item.placeId}
                    style={styles.suggestionRow}
                    onPress={() => handleSelectGeocodingSuggestion(item, 'home')}
                    disabled={resolvingPlaceId !== null}
                  >
                    <View style={{ flex: 1 }}>
                      <Text style={styles.suggestionName}>{item.mainText}</Text>
                      <Text style={styles.suggestionDistrict}>{item.secondaryText}</Text>
                    </View>
                    {resolvingPlaceId === item.placeId ? (
                      <ActivityIndicator size="small" color={Colors.warning} />
                    ) : (
                      <View style={styles.suggestionCountBadge}>
                        <Text style={styles.suggestionCountText}>Place</Text>
                      </View>
                    )}
                  </TouchableOpacity>
                ))}

                {/* Existing reference-locality suggestions */}
                {homeFilteredSuggestions
                  .filter(
                    (loc) =>
                      !homeGeocodingSuggestions.some(
                        (g) => g.mainText.toLowerCase() === loc.name.toLowerCase()
                      )
                  )
                  .map((loc) => (
                    <TouchableOpacity
                      key={loc.name}
                      style={styles.suggestionRow}
                      onPress={() => {
                        handleSelectLocalityRef(loc);
                        setHomeSearchQuery('');
                      }}
                    >
                      <View style={{ flex: 1 }}>
                        <Text style={styles.suggestionName}>{loc.name}</Text>
                        <Text style={styles.suggestionDistrict}>{loc.district}</Text>
                      </View>
                      <View style={styles.suggestionCountBadge}>
                        <Text style={styles.suggestionCountText}>{loc.recordCount} Records</Text>
                      </View>
                    </TouchableOpacity>
                  ))}

                {!searchError && homeSearchQuery.trim().length >= 2 && !isSearchingHomeGeocode &&
                  homeGeocodingSuggestions.length === 0 &&
                  homeFilteredSuggestions.length === 0 &&
                  matchingHistory.length === 0 && (
                    <Text style={styles.noSuggestionsText}>No matching localities found.</Text>
                  )}
              </View>
            )}

            {/* Selected Location Pill */}
            <PremiumPressable reducedMotion={reducedMotion} accessibilityLabel="Change selected property location" style={styles.selectedLocalityBar} onPress={() => setActiveTab('search')}>
              <View style={styles.selectedPin}><Feather accessible={false} name="map-pin" size={17} color={Premium.purple} /></View>
              <View style={{ flex: 1 }}>
                <Text style={styles.selectedLocalityName}>
                  {activeLocality}
                </Text>
                <Text style={styles.selectedLocalityDistrict}>
                  {currentUsageObj.label} land · {targetLat.toFixed(4)}, {targetLng.toFixed(4)}
                </Text>
              </View>
              <Feather accessible={false} name="chevron-right" size={17} color={Premium.purple} />
            </PremiumPressable>

            {/* Action Buttons Row */}
            <View style={[styles.searchCtaRow, stacked && styles.actionsStacked]}>
              {/* Primary CTA */}
              <PremiumPressable
                reducedMotion={reducedMotion}
                containerStyle={stacked ? styles.actionStacked : styles.primaryActionContainer}
                style={styles.primaryFindBtn}
                onPress={() => executeCalculation(targetLat, targetLng, currentUsageObj.id)}
              >
                <Text numberOfLines={1} style={styles.primaryFindBtnText}>Estimate land value</Text><Feather accessible={false} name="arrow-right" size={15} color={Premium.champagne} />
              </PremiumPressable>

              {/* Secondary Action */}
              <PremiumPressable
                reducedMotion={reducedMotion}
                containerStyle={stacked ? styles.actionStacked : styles.secondaryActionContainer}
                style={styles.secondaryMapBtn}
                onPress={() => setActiveTab('search')}
              >
                <Feather accessible={false} name="map" size={16} color={Premium.violet} /><Text numberOfLines={1} style={styles.secondaryMapBtnText}>Choose on map</Text>
              </PremiumPressable>
            </View>
          </View>

        </View>

        <MembershipStatusCard />
        {/* PRIMARY GREENART MODULES (Section 8 Requirement) */}
        <View style={styles.sectionHeading}>
          <Text style={styles.sectionTitle}>GreenArt Services</Text>
          <Text style={styles.sectionCaption}>Select a primary module to get started</Text>
        </View>

        <View style={[styles.modulesGrid, isCompact && styles.modulesGridCompact]}>
          {/* Module 1: Find Land Value */}
          <TouchableOpacity
            style={[styles.moduleCard, styles.moduleCardPrimary]}
            activeOpacity={0.88}
            onPress={() => {
              setActiveTab('estimate');
              setEstimateStep('selection');
            }}
          >
            <View style={styles.moduleHeaderRow}>
              <View style={[styles.moduleIconBox, { backgroundColor: '#3C096C' }]}>
                <Feather name="bar-chart-2" size={18} color="#E8D49A" />
              </View>
              <View style={styles.moduleBadgePrimary}>
                <Text style={styles.moduleBadgePrimaryText}>VALUATION</Text>
              </View>
            </View>
            <Text style={styles.moduleTitlePrimary}>Find Land Value</Text>
            <Text style={styles.moduleDescPrimary}>
              Indicative market rates, TN guideline values & locality comparables.
            </Text>
            <View style={styles.moduleFooterRow}>
              <Text style={styles.moduleActionTextPrimary}>Check Value →</Text>
            </View>
          </TouchableOpacity>

          {/* Module 2: Explore Properties */}
          <TouchableOpacity
            style={styles.moduleCard}
            activeOpacity={0.88}
            onPress={() => setActiveTab('marketplace')}
          >
            <View style={styles.moduleHeaderRow}>
              <View style={[styles.moduleIconBox, { backgroundColor: '#FAF5FF' }]}>
                <Feather name="map" size={18} color={Premium.violet} />
              </View>
              <View style={styles.moduleBadge}>
                <Text style={styles.moduleBadgeText}>MARKETPLACE</Text>
              </View>
            </View>
            <Text style={styles.moduleTitle}>Explore Properties</Text>
            <Text style={styles.moduleDesc}>
              Browse direct owner and promoter land parcels across Tamil Nadu.
            </Text>
            <View style={styles.moduleFooterRow}>
              <Text style={styles.moduleActionText}>Browse Plots →</Text>
            </View>
          </TouchableOpacity>

          {/* Module 3: Sell Your Land */}
          <TouchableOpacity
            style={styles.moduleCard}
            activeOpacity={0.88}
            onPress={() => setActiveTab('sell')}
          >
            <View style={styles.moduleHeaderRow}>
              <View style={[styles.moduleIconBox, { backgroundColor: '#FEFCE8' }]}>
                <Feather name="plus-square" size={18} color="#B45309" />
              </View>
              <View style={[styles.moduleBadge, { backgroundColor: '#FEF3C7', borderColor: '#FDE68A' }]}>
                <Text style={[styles.moduleBadgeText, { color: '#B45309' }]}>DIRECT SALE</Text>
              </View>
            </View>
            <Text style={styles.moduleTitle}>Sell Your Land</Text>
            <Text style={styles.moduleDesc}>
              List your plot with institutional verification for genuine buyers.
            </Text>
            <View style={styles.moduleFooterRow}>
              <Text style={styles.moduleActionText}>List Property →</Text>
            </View>
          </TouchableOpacity>
        </View>

        {/* FEATURED PROPERTIES DISCOVERY (Section 8 Requirement) */}
        {marketplaceListings.length > 0 && (
          <View style={styles.featuredSection}>
            <View style={styles.sectionHeaderBetween}>
              <View>
                <Text style={styles.sectionTitle}>Featured Properties</Text>
                <Text style={styles.sectionCaption}>Active direct listings in Tamil Nadu</Text>
              </View>
              <TouchableOpacity
                onPress={() => setActiveTab('marketplace')}
                style={styles.viewAllBtn}
                activeOpacity={0.8}
              >
                <Text style={styles.viewAllText}>View All ({marketplaceListings.length}) →</Text>
              </TouchableOpacity>
            </View>

            <View style={styles.featuredListingsList}>
              {marketplaceListings.slice(0, 3).map((listing) => {
                const formatLakhs = (val: number) => {
                  if (val >= 10000000) return `₹${(val / 10000000).toFixed(2)} Cr`;
                  if (val >= 100000) return `₹${(val / 100000).toFixed(2)} L`;
                  return `₹${val.toLocaleString('en-IN')}`;
                };

                return (
                  <TouchableOpacity
                    key={listing.id}
                    style={styles.featuredCard}
                    activeOpacity={0.88}
                    onPress={() => onSelectListing ? onSelectListing(listing) : setActiveTab('marketplace')}
                  >
                    <View style={styles.featuredCardThumb}>
                      <PropertyThumbnail uri={listing.images[0]} style={styles.featuredCardImage} />
                      <View style={styles.featuredUsageTag}>
                        <Text style={styles.featuredUsageTagText}>{listing.landUsage}</Text>
                      </View>
                    </View>

                    <View style={styles.featuredCardContent}>
                      <Text style={styles.featuredCardTitle} numberOfLines={1}>{listing.title}</Text>
                      <Text style={styles.featuredCardLocality}>
                        {listing.locality}, {listing.district}
                      </Text>

                      <View style={styles.featuredCardMetaRow}>
                        <Text style={styles.featuredCardExtent}>
                          {listing.extentCent} Cents ({listing.extentSqFt.toLocaleString()} sq.ft)
                        </Text>
                        <Text style={styles.featuredCardPrice}>
                          {formatLakhs(listing.askingPriceTotal)}
                        </Text>
                      </View>
                    </View>
                  </TouchableOpacity>
                );
              })}
            </View>
          </View>
        )}

        {/* EVIDENCE TRANSPARENCY NOTICE */}
        <View style={styles.evidenceNote}>
          <View style={styles.infoHeading}>
            <Feather accessible={false} name="shield" size={16} color={Premium.purple} />
            <Text style={styles.evidenceNoteTitle}>Institutional Valuation Transparency</Text>
          </View>
          <Text style={styles.evidenceNoteBody}>
            GreenArt segregates government guideline values, registered deed transaction benchmarks, and seller advertised asking prices. Asking prices represent owner expectations and are not statutory valuations.
          </Text>
        </View>

        {/* FOOTER */}
        <View style={styles.footerContainer}>
          <Text style={styles.footerBrand}>GreenArt Real Estate Intelligence</Text>
          <Text style={styles.footerCopyright}>© 2026 GreenArt Properties · Tamil Nadu, India</Text>
        </View>
      </Animated.View>
    </ScrollView>
  );
};

const styles = StyleSheet.create({
  scrollBody: { padding: 20, gap: 18, width: '100%', maxWidth: 1120, alignSelf: 'center' },
  heroSearchLayout: { gap: 16 },
  heroSearchLayoutWide: { flexDirection: 'row', alignItems: 'stretch', gap: 24 },
  primarySearchCard: { minWidth: 0, backgroundColor: Premium.surface, borderRadius: 16, padding: 18, borderWidth: 1, borderColor: Premium.border, shadowColor: Premium.violet, shadowOffset: { width: 0, height: 3 }, shadowOpacity: .045, shadowRadius: 12, elevation: 1 },
  searchHeading: { flexDirection: 'row', alignItems: 'center', gap: 9, marginBottom: 5 },
  searchCardTitle: { fontSize: 18, fontWeight: '700', color: Premium.text, flexShrink: 1 },
  searchCardSub: { fontSize: 13, lineHeight: 20, color: Premium.secondary, marginBottom: 16 },
  searchBarBox: { flexDirection: 'row', alignItems: 'center', backgroundColor: '#FDFCFE', borderRadius: 12, borderWidth: 1, paddingHorizontal: 12, minHeight: 50, marginBottom: 12 },
  searchFocus: { backgroundColor: Premium.surface, shadowColor: Premium.highlight, shadowOffset: { width: 0, height: 0 }, shadowOpacity: .1, shadowRadius: 4, elevation: 1 },
  searchBarInput: { flex: 1, minWidth: 0, fontSize: 14, color: Premium.text, paddingVertical: 12 },
  suggestionsContainer: { backgroundColor: Premium.surface, borderRadius: 12, borderWidth: 1, borderColor: Premium.border, marginBottom: 12, overflow: 'hidden' },
  historyHeaderRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingHorizontal: 14,
    paddingTop: 10,
    paddingBottom: 8,
    borderBottomWidth: 1,
    borderBottomColor: Premium.lavender,
    backgroundColor: '#FAF5FF',
  },
  historyHeaderText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#6B21A8',
    textTransform: 'uppercase',
    letterSpacing: 0.6,
  },
  historyClearText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#94A3B8',
  },
  historyBadge: {
    backgroundColor: '#EDE9FE',
    paddingHorizontal: 7,
    paddingVertical: 2,
    borderRadius: 6,
  },
  historyBadgeText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#6D28D9',
  },
  searchingRow: { padding: 14, flexDirection: 'row', alignItems: 'center', gap: 8 },
  searchingText: { padding: 12, fontSize: 12, lineHeight: 19, color: Premium.secondary },
  suggestionRow: { minHeight: 52, flexDirection: 'row', alignItems: 'center', paddingVertical: 12, paddingHorizontal: 14, borderBottomWidth: 1, borderBottomColor: Premium.lavender, gap: 8 },
  suggestionName: { fontSize: 14, fontWeight: '600', color: Premium.text },
  suggestionDistrict: { fontSize: 12, lineHeight: 18, color: Premium.secondary, marginTop: 3 },
  suggestionCountBadge: { backgroundColor: Premium.lightGold, paddingHorizontal: 8, paddingVertical: 4, borderRadius: 6 },
  suggestionCountText: { fontSize: 10, fontWeight: '600', color: Colors.goldText },
  noSuggestionsText: { padding: 14, fontSize: 12, color: Premium.secondary, textAlign: 'center' },
  selectedLocalityBar: { flexDirection: 'row', alignItems: 'center', backgroundColor: Premium.lavender, padding: 11, borderRadius: 11, borderWidth: 1, borderColor: Premium.border, marginBottom: 14, gap: 10 },
  selectedPin: { width: 30, height: 34, alignItems: 'center', justifyContent: 'center' },
  selectedLocalityName: { fontSize: 14, fontWeight: '700', color: Premium.text },
  selectedLocalityDistrict: { fontSize: 12, lineHeight: 19, color: Premium.secondary, marginTop: 3 },
  searchCtaRow: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },
  actionsStacked: { flexDirection: 'column' },
  primaryActionContainer: { flex: 1.2, minWidth: 156 },
  secondaryActionContainer: { flex: 1, minWidth: 136 },
  actionStacked: { width: '100%' },
  primaryFindBtn: { minHeight: 48, flexGrow: 1, flexDirection: 'row', gap: 8, backgroundColor: Premium.violet, borderRadius: 12, paddingVertical: 12, paddingHorizontal: 14, alignItems: 'center', justifyContent: 'center', borderWidth: 1, borderColor: '#806032' },
  primaryFindBtnText: { color: '#FFFFFF', fontSize: 14.5, lineHeight: 21, fontWeight: '600', textAlign: 'center' },
  secondaryMapBtn: { minHeight: 48, flexGrow: 1, flexDirection: 'row', gap: 8, backgroundColor: Premium.surface, borderRadius: 12, paddingVertical: 12, paddingHorizontal: 14, alignItems: 'center', justifyContent: 'center', borderWidth: 1, borderColor: '#DDD0E8' },
  secondaryMapBtnText: { color: Premium.violet, fontSize: 14.5, lineHeight: 21, fontWeight: '600', textAlign: 'center' },
  sectionHeading: { gap: 4, marginTop: 4 },
  sectionTitle: { fontSize: 18, fontWeight: '700', color: Premium.text },
  sectionCaption: { fontSize: 13, lineHeight: 20, color: Premium.secondary },

  modulesGrid: {
    gap: 12,
  },
  modulesGridCompact: {
    gap: 10,
  },
  moduleCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 14,
    padding: 16,
    borderWidth: 1,
    borderColor: '#E8E2EC',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.04,
    shadowRadius: 6,
    elevation: 2,
  },
  moduleCardPrimary: {
    backgroundColor: '#240046',
    borderColor: '#D4AF37',
    borderWidth: 1.5,
  },
  moduleHeaderRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: 10,
  },
  moduleIconBox: {
    width: 36,
    height: 36,
    borderRadius: 10,
    alignItems: 'center',
    justifyContent: 'center',
  },
  moduleBadgePrimary: {
    backgroundColor: '#3C096C',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  moduleBadgePrimaryText: {
    fontSize: 10,
    fontWeight: '800',
    color: '#E8D49A',
    letterSpacing: 0.6,
  },
  moduleBadge: {
    backgroundColor: '#FAF5FF',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  moduleBadgeText: {
    fontSize: 10,
    fontWeight: '800',
    color: '#5A189A',
    letterSpacing: 0.6,
  },
  moduleTitlePrimary: {
    fontSize: 17,
    fontWeight: '800',
    color: '#FFFFFF',
    marginBottom: 4,
  },
  moduleTitle: {
    fontSize: 17,
    fontWeight: '800',
    color: '#17121F',
    marginBottom: 4,
  },
  moduleDescPrimary: {
    fontSize: 13,
    lineHeight: 19,
    color: '#E8D49A',
    marginBottom: 12,
  },
  moduleDesc: {
    fontSize: 13,
    lineHeight: 19,
    color: '#64748B',
    marginBottom: 12,
  },
  moduleFooterRow: {
    flexDirection: 'row',
    justifyContent: 'flex-end',
  },
  moduleActionTextPrimary: {
    fontSize: 13,
    fontWeight: '700',
    color: '#D4AF37',
  },
  moduleActionText: {
    fontSize: 13,
    fontWeight: '700',
    color: '#240046',
  },

  featuredSection: {
    gap: 12,
    marginTop: 6,
  },
  sectionHeaderBetween: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-end',
    flexWrap: 'wrap',
    gap: 8,
  },
  viewAllBtn: {
    paddingVertical: 4,
  },
  viewAllText: {
    fontSize: 13,
    fontWeight: '700',
    color: '#5A189A',
  },
  featuredListingsList: {
    gap: 12,
  },
  featuredCard: {
    flexDirection: 'row',
    backgroundColor: '#FFFFFF',
    borderRadius: 12,
    padding: 10,
    borderWidth: 1,
    borderColor: '#E8E2EC',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.03,
    shadowRadius: 4,
    elevation: 1,
    gap: 12,
  },
  featuredCardThumb: {
    width: 80,
    height: 74,
    borderRadius: 8,
    overflow: 'hidden',
    position: 'relative',
  },
  featuredCardImage: {
    width: '100%',
    height: '100%',
  },
  featuredUsageTag: {
    position: 'absolute',
    top: 4,
    left: 4,
    backgroundColor: 'rgba(36, 0, 70, 0.85)',
    paddingHorizontal: 5,
    paddingVertical: 1,
    borderRadius: 4,
  },
  featuredUsageTagText: {
    fontSize: 9,
    fontWeight: '700',
    color: '#FFFFFF',
  },
  featuredCardContent: {
    flex: 1,
    justifyContent: 'space-between',
  },
  featuredCardTitle: {
    fontSize: 14,
    fontWeight: '700',
    color: '#17121F',
  },
  featuredCardLocality: {
    fontSize: 12,
    color: '#64748B',
  },
  featuredCardMetaRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingTop: 4,
    borderTopWidth: 1,
    borderTopColor: '#F1F5F9',
  },
  featuredCardExtent: {
    fontSize: 11,
    fontWeight: '600',
    color: '#475569',
  },
  featuredCardPrice: {
    fontSize: 13,
    fontWeight: '800',
    color: '#B45309',
  },

  evidenceNote: { backgroundColor: Premium.lavender, padding: 18, borderWidth: 1, borderColor: Premium.border, borderRadius: 14, borderLeftWidth: 2, borderLeftColor: Premium.gold },
  infoHeading: { flexDirection: 'row', alignItems: 'center', gap: 8, marginBottom: 8 },
  evidenceNoteTitle: { color: Premium.text, fontSize: 14, lineHeight: 21, fontWeight: '700', flexShrink: 1 },
  evidenceNoteBody: { color: Premium.secondary, fontSize: 13, lineHeight: 21 },

  footerContainer: {
    paddingVertical: 20,
    alignItems: 'center',
    borderTopWidth: 1,
    borderTopColor: '#E8E2EC',
    gap: 4,
    marginTop: 8,
  },
  footerBrand: {
    fontSize: 12,
    fontWeight: '700',
    color: '#240046',
    letterSpacing: 0.3,
  },
  footerCopyright: {
    fontSize: 11,
    color: '#94A3B8',
  },
});
