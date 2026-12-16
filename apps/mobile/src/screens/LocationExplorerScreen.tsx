import { AppText as Text, AppTextInput as TextInput } from '../components/AppText';
import { PremiumPressable } from '../components/PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import { PremiumChoice } from '../components/PremiumChoice';
import { ScreenEntrance } from '../components/ScreenEntrance';
import Feather from '@expo/vector-icons/Feather';
import React from 'react';
import {
  StyleSheet,
  View,
  ScrollView,
  TouchableOpacity,
  ActivityIndicator,
  Platform,
  useWindowDimensions,
} from 'react-native';
import { LocalitySearchError } from '../components/LocalitySearchError';
import { Colors } from '../theme/colors';
import { NativeInteractiveMap } from '../components/NativeInteractiveMap';
import {
  LocalityReference,
  LocalitySuggestionDto,
  LandRecordDto,
} from '../types';

const bufferMeters = 100;

export interface LocationExplorerScreenProps {
  searchTabQuery: string;
  setSearchTabQuery: (q: string) => void;
  isSearchingTabGeocode: boolean;
  searchTabGeocodingSuggestions: LocalitySuggestionDto[];
  searchTabFilteredSuggestions: LocalityReference[];
  resolvingPlaceId: string | null;
  searchError: string | null;
  onRetrySearch: () => void;
  handleSelectGeocodingSuggestion: (item: LocalitySuggestionDto, fromTab: 'search') => void;
  handleSelectLocalityRef: (loc: LocalityReference) => void;
  handleSelectCoordinates: (lat: number, lng: number, localityName: string) => void;
  activeLocality: string;
  targetLat: number;
  targetLng: number;
  mapZoom: number;
  setMapZoom: React.Dispatch<React.SetStateAction<number>>;
  records: LandRecordDto[];
  pinRecordsWithin1km: number;
  currentUsageObj: { id: number; label: string };
  executeCalculation: (lat: number, lng: number, usage: number) => void;
  loadingEstimate: boolean;
  landUsage: number;
  localities: LocalityReference[];
  loadingLocalities: boolean;
  onUseCurrentLocation?: () => void;
  isLocating?: boolean;
  userDeviceLocation?: { latitude: number; longitude: number; accuracy?: number } | null;
  locationStatusMessage?: string | null;
  onLocateAddress?: (address: string) => Promise<void>;
  isLocatingAddress?: boolean;
  addressLocateStatus?: string | null;
}

export const LocationExplorerScreen: React.FC<LocationExplorerScreenProps> = ({
  searchTabQuery,
  setSearchTabQuery,
  isSearchingTabGeocode,
  searchTabGeocodingSuggestions,
  searchTabFilteredSuggestions,
  resolvingPlaceId,
  searchError,
  onRetrySearch,
  handleSelectGeocodingSuggestion,
  handleSelectLocalityRef,
  handleSelectCoordinates,
  activeLocality,
  targetLat,
  targetLng,
  mapZoom,
  setMapZoom,
  records,
  pinRecordsWithin1km,
  currentUsageObj,
  executeCalculation,
  loadingEstimate,
  landUsage,
  localities,
  loadingLocalities,
  onUseCurrentLocation,
  isLocating = false,
  userDeviceLocation = null,
  locationStatusMessage = null,
  onLocateAddress,
  isLocatingAddress = false,
  addressLocateStatus = null,
}) => {
  const { reduced } = useReducedMotion();
  const { width, height } = useWindowDimensions();
  const [searchFocused, setSearchFocused] = React.useState(false);
  const [isMapExpanded, setIsMapExpanded] = React.useState(false);
  const [mapHeight, setMapHeight] = React.useState(260);
  const district = localities.find(loc => loc.name === activeLocality)?.district;
  const compactSearch = width < 380;

  return (
    <ScrollView
      style={styles.scrollView}
      contentContainerStyle={styles.scrollBody}
      showsVerticalScrollIndicator={true}
      keyboardShouldPersistTaps="handled"
      nestedScrollEnabled={true}
    >
      <ScreenEntrance style={styles.layout}>
        <View style={styles.header}>
          <Text style={styles.title}>Location Explorer</Text>
          {(isLocating || userDeviceLocation) && (
            <Text accessibilityLiveRegion="polite" style={[styles.gpsStatus,
              !isLocating && (!userDeviceLocation?.accuracy || userDeviceLocation.accuracy > 20) && styles.approximate]}>
              {isLocating ? 'Finding location…' : userDeviceLocation?.accuracy
                ? `GPS ±${Math.ceil(userDeviceLocation.accuracy)} m` : 'Accuracy unknown'}
            </Text>
          )}
        </View>
        <Text style={styles.subtitle}>Search for an address or place a pin on the map.</Text>
        <View>
          <View style={[styles.searchBarBox, searchFocused && { borderColor: '#240046' }]}>
            <Feather accessible={false} name="search" size={18} color="#817889" />
            <TextInput
              accessibilityLabel="Search property location on map"
              autoCorrect={false}
              style={[styles.searchBarInput, Platform.OS === 'web' && ({ outlineStyle: 'none' } as any)]}
              onFocus={() => setSearchFocused(true)}
              onBlur={() => setSearchFocused(false)}
              placeholder="Search locality or address"
              placeholderTextColor="#90869B"
              value={searchTabQuery}
              onChangeText={setSearchTabQuery}
              onSubmitEditing={() => onLocateAddress && onLocateAddress(searchTabQuery)}
              returnKeyType="search"
            />
            {searchTabQuery ? (
              <TouchableOpacity onPress={() => setSearchTabQuery('')} accessibilityLabel="Clear location search" style={{ minWidth: 44, minHeight: 44, justifyContent: 'center', alignItems: 'center' }}>
                <Text style={{ color: '#817889', fontSize: 13, fontWeight: '700' }}>✕</Text>
              </TouchableOpacity>
            ) : null}
            <TouchableOpacity
              accessibilityLabel="Move Pin" accessibilityRole="button"
              style={[styles.locateBtn, (!searchTabQuery.trim() || isLocatingAddress) && styles.locateBtnDisabled]}
              onPress={() => onLocateAddress && onLocateAddress(searchTabQuery)}
              disabled={!searchTabQuery.trim() || isLocatingAddress}
              activeOpacity={0.8}
            >
              {isLocatingAddress ? (
                <ActivityIndicator size="small" color="#FFFFFF" />
              ) : compactSearch ? (
                <Feather name="arrow-right" color={searchTabQuery.trim() ? '#FFFFFF' : '#70647E'} size={18} />
              ) : (
                <Text style={[styles.locateBtnText, !searchTabQuery.trim() && { color: '#70647E' }]}>Move Pin</Text>
              )}
            </TouchableOpacity>
          </View>

          {/* Address Geocoding Status Banner */}
          {addressLocateStatus && (
            <View style={styles.addressStatusBanner}>
              <Text style={styles.addressStatusText}>{addressLocateStatus}</Text>
            </View>
          )}

          {/* Location Status Notice */}
          {locationStatusMessage && (
            <View style={{ marginTop: 8, padding: 8, backgroundColor: '#FEF3C7', borderRadius: 6, borderWidth: 1, borderColor: '#FDE68A' }}>
              <Text style={{ fontSize: 11, color: '#92400E', lineHeight: 15 }}>
                {locationStatusMessage}
              </Text>
            </View>
          )}

          {searchTabQuery.trim() !== '' && (
            <View style={styles.suggestionsContainer}>
              {searchError && <LocalitySearchError message={searchError} onRetry={onRetrySearch} />}
              {!searchError && searchTabQuery.trim().length < 2 && <Text style={styles.searchingText}>Type at least 2 characters to search.</Text>}
              {/* Direct Address Geocode & Pin Mover Row */}
              <TouchableOpacity
                style={styles.directLocateRow}
                onPress={() => onLocateAddress && onLocateAddress(searchTabQuery)}
                activeOpacity={0.8}
              >
                <View style={styles.directLocateIconBox}>
                  <Feather name="map-pin" size={16} color="#6D6873" />
                </View>
                <View style={{ flex: 1 }}>
                  <Text style={styles.directLocateTitle} numberOfLines={1}>
                    Move Pin to "{searchTabQuery}"
                  </Text>
                  <Text style={styles.directLocateSub}>
                    Geocode address and center Google Map here
                  </Text>
                </View>
                <Text style={styles.directLocateArrow}>→</Text>
              </TouchableOpacity>

              {isSearchingTabGeocode && searchTabGeocodingSuggestions.length === 0 && (
                <View style={styles.searchingRow}>
                  <ActivityIndicator size="small" color={Colors.primary} />
                  <Text style={styles.searchingText}>Finding matching locations…</Text>
                </View>
              )}

              {/* Google Places Geocoding Suggestions */}
              {searchTabGeocodingSuggestions.map((item) => (
                <TouchableOpacity
                  key={item.placeId}
                  style={styles.suggestionRow}
                  onPress={() => handleSelectGeocodingSuggestion(item, 'search')}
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

              {/* Pilot Reference Locality Fallback */}
              {searchTabFilteredSuggestions
                .filter(
                  (loc) =>
                    !searchTabGeocodingSuggestions.some(
                      (g) => g.mainText.toLowerCase() === loc.name.toLowerCase()
                    )
                )
                .map((loc) => (
                  <TouchableOpacity
                    key={loc.name}
                    style={styles.suggestionRow}
                    onPress={() => {
                      handleSelectLocalityRef(loc);
                      setSearchTabQuery('');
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

              {!searchError && searchTabQuery.trim().length >= 2 && !isSearchingTabGeocode &&
                searchTabGeocodingSuggestions.length === 0 &&
                searchTabFilteredSuggestions.length === 0 && (
                  <TouchableOpacity
                    style={styles.fallbackLocateRow}
                    onPress={() => onLocateAddress && onLocateAddress(searchTabQuery)}
                    activeOpacity={0.8}
                  >
                    <Feather name="map-pin" size={17} color="#6D6873" />
                    <View style={{ flex: 1 }}>
                      <Text style={styles.fallbackLocateTitle} numberOfLines={1}>
                        Place Pin at "{searchTabQuery}"
                      </Text>
                      <Text style={styles.fallbackLocateSub}>
                        Tap to geocode exact address and move Google Map pin
                      </Text>
                    </View>
                    <View style={styles.fallbackLocateBadge}>
                      <Text style={styles.fallbackLocateBadgeText}>Find Pin →</Text>
                    </View>
                  </TouchableOpacity>
                )}
            </View>
          )}

          {localities.length > 0 && <ScrollView
            horizontal
            showsHorizontalScrollIndicator={false}
            contentContainerStyle={{ gap: 6, marginTop: 10 }}
          >
            {localities.map((loc) => {
              const isSelected = activeLocality === loc.name;
              return (
                <PremiumChoice key={loc.name} label={`${loc.name} (${loc.recordCount})`} selected={isSelected} onPress={() => handleSelectLocalityRef(loc)} />
              );
            })}
          </ScrollView>}
        </View>

        <View style={styles.mapCard}>
          <View style={styles.panel}>
            <View style={styles.row}>
              <View style={styles.selectionLabel}>
                <Feather name="map-pin" size={14} color="#A57A19" />
                <Text style={styles.label}>Selected location</Text>
              </View>
              <Text style={styles.meta}>{bufferMeters} m buffer · {pinRecordsWithin1km} Comp{pinRecordsWithin1km === 1 ? '' : 's'}</Text>
            </View>
            <Text style={styles.name}>{activeLocality}</Text>
            {district && <Text style={styles.district}>{district}</Text>}
            <View style={styles.row}>
              <Text style={styles.meta}>{targetLat.toFixed(6)}° N, {targetLng.toFixed(6)}° E</Text>
              <Text style={styles.meta}>{currentUsageObj.label}</Text>
            </View>
          </View>
          <View
            style={[styles.map, isMapExpanded && { minHeight: Math.max(360, height * 0.72) }]}
            onLayout={({ nativeEvent }) => setMapHeight(Math.round(nativeEvent.layout.height))}
          >
            <View style={StyleSheet.absoluteFill}>
              <NativeInteractiveMap
                targetLat={targetLat}
                targetLng={targetLng}
                mapZoom={mapZoom}
                activeLocality={activeLocality}
                records={records}
                userLocation={userDeviceLocation}
                height={mapHeight}
                circleRadius={bufferMeters}
                onSelectLocation={(lat, lng) => handleSelectCoordinates(lat, lng, 'Map Pin')}
              />
            </View>
            <View style={styles.controls}>
              <TouchableOpacity
                accessibilityRole="button" accessibilityState={{ expanded: isMapExpanded }}
                accessibilityLabel={isMapExpanded ? 'Collapse map' : 'Expand map'}
                style={styles.touch}
                onPress={() => setIsMapExpanded(!isMapExpanded)}
                activeOpacity={0.8}
              >
                <View style={styles.icon}>
                  <Feather name={isMapExpanded ? 'minimize-2' : 'maximize-2'} size={18} color="#240046" />
                </View>
              </TouchableOpacity>
              <TouchableOpacity
                accessibilityRole="button"
                accessibilityLabel="Use My Current Location"
                accessibilityState={{ busy: isLocating, disabled: isLocating }}
                style={styles.touch}
                onPress={onUseCurrentLocation}
                disabled={isLocating}
                activeOpacity={0.75}
              >
                <View style={styles.icon}>
                  {isLocating ? <ActivityIndicator size="small" color="#240046" /> :
                    <Feather accessible={false} name="crosshair" size={20} color="#240046" />}
                </View>
              </TouchableOpacity>
            </View>
          </View>
        </View>
        <PremiumPressable reducedMotion={reduced}
          style={styles.primaryFindBtn}
          onPress={() => executeCalculation(targetLat, targetLng, landUsage)}
          disabled={loadingEstimate}
        >
          {loadingEstimate ? (
            <ActivityIndicator color="#FFFFFF" size="small" />
          ) : (
            <>
              <Text style={styles.primaryFindBtnText}>Find Land Value</Text>
              <Feather name="arrow-right" size={17} color="#D4AF37" />
            </>
          )}
        </PremiumPressable>
      </ScreenEntrance>
    </ScrollView>
  );
};

const styles = StyleSheet.create({
  scrollView: { flex: 1, backgroundColor: '#F8F8FA' },
  scrollBody: { flexGrow: 1, width: '100%', maxWidth: 960, alignSelf: 'center' },
  layout: { flexGrow: 1, padding: 16, gap: 12 },
  header: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 6 },
  title: { flexShrink: 1, fontSize: 24, lineHeight: 31, fontWeight: '700', color: '#240046', letterSpacing: -0.5 },
  subtitle: { marginTop: -8, fontSize: 13, lineHeight: 19, color: '#645B6C' },
  gpsStatus: { fontSize: 12, color: '#047857', fontWeight: '600', backgroundColor: '#E6F6EE', paddingHorizontal: 9, paddingVertical: 5, borderRadius: 16 },
  approximate: { color: '#92400E', backgroundColor: '#FEF3C7' },
  mapCard: { flexGrow: 1, backgroundColor: '#FFFFFF', borderRadius: 14, borderWidth: 1, borderColor: '#E5E0E9', overflow: 'hidden' },
  searchBarBox: {
    minHeight: 50, paddingLeft: 12, paddingRight: 5, gap: 7, flexDirection: 'row', alignItems: 'center',
    backgroundColor: '#FFFFFF', borderWidth: 1, borderColor: '#E5E0E9', borderRadius: 13,
  },
  searchBarInput: { flex: 1, minWidth: 0, fontSize: 14, color: '#21142B', padding: 0 },
  locateBtn: { minWidth: 36, minHeight: 36, paddingHorizontal: 9, borderRadius: 8, backgroundColor: '#240046', alignItems: 'center', justifyContent: 'center' },
  locateBtnDisabled: { backgroundColor: '#F2EEF6' },
  locateBtnText: { color: '#FFFFFF', fontSize: 12, fontWeight: '600' },
  addressStatusBanner: {
    marginTop: 8,
    padding: 10,
    backgroundColor: '#FAF5FF',
    borderRadius: 8,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  addressStatusText: {
    fontSize: 12,
    fontWeight: '600',
    color: '#240046',
    lineHeight: 16,
  },
  directLocateRow: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingVertical: 12,
    paddingHorizontal: 14,
    backgroundColor: '#FEFCE8',
    borderBottomWidth: 1.5,
    borderBottomColor: '#FDE68A',
    gap: 10,
  },
  directLocateIconBox: {
    width: 26,
    height: 26,
    borderRadius: 13,
    backgroundColor: '#FAF5FF',
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  directLocateTitle: {
    fontSize: 13,
    fontWeight: '800',
    color: '#240046',
  },
  directLocateSub: {
    fontSize: 11,
    color: '#B45309',
    marginTop: 1,
  },
  directLocateArrow: {
    fontSize: 15,
    fontWeight: '800',
    color: '#240046',
    marginLeft: 6,
  },
  fallbackLocateRow: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: 14,
    backgroundColor: '#FAF5FF',
    gap: 10,
  },
  fallbackLocateTitle: {
    fontSize: 13,
    fontWeight: '700',
    color: '#240046',
  },
  fallbackLocateSub: {
    fontSize: 11,
    color: '#64748B',
    marginTop: 2,
  },
  fallbackLocateBadge: {
    backgroundColor: '#240046',
    paddingHorizontal: 10,
    paddingVertical: 5,
    borderRadius: 8,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  fallbackLocateBadgeText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#FFFFFF',
  },
  suggestionsContainer: {
    backgroundColor: '#FFFFFF',
    borderRadius: 12,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    marginTop: 8,
    overflow: 'hidden',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 4 },
    shadowOpacity: 0.08,
    shadowRadius: 6,
    elevation: 4,
  },
  searchingRow: {
    padding: 12,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 8,
  },
  searchingText: {
    fontSize: 12,
    color: '#64748B',
  },
  suggestionRow: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingVertical: 10,
    paddingHorizontal: 14,
    borderBottomWidth: 1,
    borderBottomColor: '#FAF5FF',
  },
  suggestionName: {
    fontSize: 13,
    fontWeight: '700',
    color: '#1E1B4B',
  },
  suggestionDistrict: {
    fontSize: 11,
    color: '#64748B',
    marginTop: 2,
  },
  suggestionCountBadge: {
    backgroundColor: '#FEFCE8',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 10,
    borderWidth: 1,
    borderColor: '#FDE68A',
  },
  suggestionCountText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#B45309',
  },
  noSuggestionsText: {
    padding: 12,
    fontSize: 12,
    color: '#817889',
    textAlign: 'center',
  },
  map: { flexGrow: 1, minHeight: 260, backgroundColor: '#E5E0E9', overflow: 'hidden' },
  controls: { position: 'absolute', left: 8, bottom: 46 },
  touch: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  icon: {
    width: 40, height: 40, alignItems: 'center', justifyContent: 'center',
    backgroundColor: '#FFFFFF', borderRadius: 10, borderColor: '#E5E0E9', borderWidth: 1,
    shadowColor: '#21142B', shadowOffset: { width: 0, height: 1 }, shadowRadius: 3, shadowOpacity: 0.1, elevation: 2,
  },
  panel: { backgroundColor: '#FFFFFF', padding: 14, gap: 4 },
  row: { flexDirection: 'row', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', columnGap: 6, rowGap: 4 },
  selectionLabel: { flexDirection: 'row', alignItems: 'center', gap: 5 },
  label: { flexShrink: 1, fontSize: 12, color: '#240046', fontWeight: '600' },
  name: { fontSize: 18, fontWeight: '600', color: '#21142B' },
  district: { fontSize: 13, color: '#645B6C' },
  meta: { fontSize: 12, color: '#645B6C' },
  primaryFindBtn: {
    minHeight: 48, borderRadius: 12, backgroundColor: '#240046',
    flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 8,
  },
  primaryFindBtnText: { color: '#FFFFFF', fontSize: 15, fontWeight: '600' },
});
