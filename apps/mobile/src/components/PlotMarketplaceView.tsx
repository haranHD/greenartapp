import { districtName } from '../utils/marketplaceDistricts';
import { AppText as Text, AppTextInput as TextInput } from './AppText';
import { EmptyPropertyIllustration } from './EmptyPropertyIllustration';
import { PremiumPressable } from './PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import MaterialCommunityIcons from '@expo/vector-icons/MaterialCommunityIcons';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScreenUI, withScreenStyles } from '../theme/screenUI';
import { ScreenEntrance } from './ScreenEntrance';
import { MarketplaceFilters } from './MarketplaceFilters';
import { PropertyThumbnail } from './PropertyThumbnail';
import React, { useState, useMemo } from 'react';
import {
  View,
  TouchableOpacity,
  ScrollView,
  Platform,
  useWindowDimensions,
} from 'react-native';
import { MarketplaceListing } from '@greenart/shared-types';

export interface PlotMarketplaceViewProps {
  listings: MarketplaceListing[];
  onSelectListing: (listing: MarketplaceListing) => void;
  onRequestValuationForLocality?: (locality: string) => void;
  favouriteIds?: string[];
  onToggleFavourite?: (listingId: string) => void;
}

export const PlotMarketplaceView: React.FC<PlotMarketplaceViewProps> = ({
  listings,
  onSelectListing,
  onRequestValuationForLocality,
  favouriteIds = [],
  onToggleFavourite,
}) => {
  const { reduced } = useReducedMotion();
  const { width } = useWindowDimensions();
  const isCompact = width < 370;
  const [searchQuery, setSearchQuery] = useState('');
  const [searchFocused, setSearchFocused] = useState(false);
  const [selectedDistrict, setSelectedDistrict] = useState<string>('All');
  const [selectedUsage, setSelectedUsage] = useState<string>('All');
  const [maxBudget, setMaxBudget] = useState<number | null>(null);


  const filteredListings = useMemo(() => {
    return listings.filter((item) => {
      // District filter
      if (selectedDistrict !== 'All' && districtName(item.district) !== selectedDistrict) {
        return false;
      }
      // Usage filter
      if (selectedUsage !== 'All' && item.landUsage !== selectedUsage) {
        return false;
      }
      // Budget filter
      if (maxBudget !== null && item.askingPriceTotal > maxBudget) {
        return false;
      }
      // Search query
      if (searchQuery.trim().length > 0) {
        const q = searchQuery.toLowerCase();
        const matchesLocality = item.locality.toLowerCase().includes(q);
        const matchesDistrict = item.district.toLowerCase().includes(q) || districtName(item.district).toLowerCase().includes(q);
        const matchesTitle = item.title.toLowerCase().includes(q);
        const matchesTaluk = item.taluk ? item.taluk.toLowerCase().includes(q) : false;
        if (!matchesLocality && !matchesDistrict && !matchesTitle && !matchesTaluk) {
          return false;
        }
      }
      return true;
    });
  }, [listings, searchQuery, selectedDistrict, selectedUsage, maxBudget]);

  const formatCurrency = (val: number) => {
    if (val >= 10000000) {
      return `₹${(val / 10000000).toFixed(2)} Cr`;
    }
    if (val >= 100000) {
      return `₹${(val / 100000).toFixed(2)} L`;
    }
    return `₹${val.toLocaleString('en-IN')}`;
  };

  return (
    <ScrollView style={styles.container} contentContainerStyle={[styles.contentContainer, isCompact && { paddingHorizontal: 14, paddingTop: 16 }]} keyboardShouldPersistTaps="handled">
      <ScreenEntrance>
        {/* Search Input */}
        <View style={styles.searchContainer}>
          <View style={[styles.searchInputWrapper, searchFocused && { borderColor: P.highlight }]}><Feather accessible={false} name="search" size={18} color={P.secondary} style={{ marginRight: 10 }} />
            <TextInput
              accessibilityLabel="Search land listings"
              style={[styles.searchInput, Platform.OS === 'web' && { outlineStyle: 'none' }]}
              onFocus={() => setSearchFocused(true)}
              onBlur={() => setSearchFocused(false)}
              placeholder="Search locality, taluk, or district (e.g. Saravanampatti)..."
              placeholderTextColor="#94A3B8"
              value={searchQuery}
              onChangeText={setSearchQuery}
            />
            {searchQuery.length > 0 && (
              <TouchableOpacity onPress={() => setSearchQuery('')} accessibilityLabel="Clear listing search" style={styles.clearBtn}>
                <Feather accessible={false} name="x" size={17} color={P.secondary} />
              </TouchableOpacity>
            )}
          </View>
        </View>

        <MarketplaceFilters district={selectedDistrict} usage={selectedUsage}
          resultCount={filteredListings.length} onDistrictChange={setSelectedDistrict}
          onUsageChange={setSelectedUsage} />

        {/* Listing Cards */}
        {filteredListings.length === 0 ? (
          <View style={styles.emptyState}><EmptyPropertyIllustration kind="land" />
            <Text style={styles.emptyTitle}>No matching land listings</Text>
            <Text style={styles.emptyMessage}>
              No active listings found for the selected filters. Try broadening your district or land usage search.
            </Text>
            <PremiumPressable reducedMotion={reduced}
              style={styles.resetFilterBtn}
              onPress={() => {
                setSearchQuery('');
                setSelectedDistrict('All');
                setSelectedUsage('All');
                setMaxBudget(null);
              }}
            >
              <Text style={styles.resetFilterBtnText}>Reset All Filters</Text><Feather accessible={false} name="rotate-ccw" size={15} color={P.champagne} />
            </PremiumPressable>
          </View>
        ) : (
          filteredListings.map((listing) => {
            const saved = favouriteIds.includes(listing.id);
            return (
              <View key={listing.id}>
                <PremiumPressable reducedMotion={reduced}
                  style={styles.card}
                  onPress={() => onSelectListing(listing)}
                  accessibilityLabel={`View property details for ${listing.title}`}
                >
                  {/* Plot Image Container */}
                  <View style={styles.cardImageContainer}>
                    <PropertyThumbnail uri={listing.images[0]} style={styles.cardImage} />
                    <View style={[styles.cardBadgeOverlay, onToggleFavourite && styles.withFavourite]}>
                      <View style={styles.usageTag}>
                        <Text style={styles.usageTagText}>{listing.landUsage}</Text>
                      </View>
                      {listing.isSellerVerified && (
                        <View style={styles.verifiedTag}>
                          <Text style={styles.verifiedTagText}>Seller verified</Text>
                        </View>
                      )}
                    </View>
                    <View style={styles.extentBadge}>
                      <Text style={styles.extentBadgeText}>
                        {listing.extentCent} Cents ({listing.extentSqFt.toLocaleString()} sq.ft)
                      </Text>
                    </View>
                  </View>

                  {/* Card Details */}
                  <View style={styles.cardBody}>
                    <Text style={styles.cardTitle} numberOfLines={2}>
                      {listing.title}
                    </Text>

                    <View style={styles.locationRow}>
                      <View style={styles.locationDot} />
                      <Text style={styles.locationText}>
                        {listing.locality}, {districtName(listing.district)} {listing.taluk ? `(${listing.taluk} Taluk)` : ''}
                      </Text>
                    </View>

                    {/* Price Display */}
                    <View style={styles.priceRow}>
                      <View>
                        <Text style={styles.priceLabel}>SELLER ASKING PRICE</Text>
                        <Text style={styles.priceTotal}>{formatCurrency(listing.askingPriceTotal)}</Text>
                      </View>
                      <View style={styles.rateCol}>
                        <Text style={styles.rateLabel}>RATE / CENT</Text>
                        <Text style={styles.rateValue}>{formatCurrency(listing.askingRatePerCent)}</Text>
                      </View>
                    </View>

                    {/* Benchmark Comparison Strip */}
                    <View style={styles.benchmarkStrip}>
                      <View style={styles.benchmarkItem}>
                        <Text style={styles.benchmarkLabel}>Govt Guideline Rate</Text>
                        <Text style={styles.benchmarkVal}>
                          {listing.guidelineRatePerCent ? `${formatCurrency(listing.guidelineRatePerCent)}/cent` : 'Pending'}
                        </Text>
                      </View>
                      <View style={styles.benchmarkDivider} />
                      <View style={styles.benchmarkItem}>
                        <Text style={styles.benchmarkLabel}>Market Median Estimate</Text>
                        <Text style={styles.benchmarkValHighlight}>
                          {listing.estimatedMarketMedianPerCent ? `${formatCurrency(listing.estimatedMarketMedianPerCent)}/cent` : 'Not available'}
                        </Text>
                      </View>
                    </View>

                    {/* Document Verification Checklist */}
                    <View style={styles.docRow}>
                      {listing.documentsAvailable.map((doc, idx) => (
                        <View key={idx} style={[styles.docChip, doc.verified ? styles.docChipVerified : styles.docChipUnverified]}>
                          <Text style={[styles.docChipText, doc.verified ? styles.docChipTextVerified : styles.docChipTextUnverified]}>
                            {doc.verified ? '✓' : '•'} {doc.type.replace('Registered', '').replace('Certificate', ' EC')}
                          </Text>
                        </View>
                      ))}
                    </View>

                    {/* View Details Action Button */}
                    <View style={styles.actionBtn}>
                      <Text style={styles.actionBtnText}>View property details →</Text>
                    </View>
                  </View>
                </PremiumPressable>
                {onToggleFavourite && (
                  <TouchableOpacity
                    style={styles.favouriteButton}
                    onPress={() => onToggleFavourite(listing.id)}
                    accessibilityRole="button"
                    accessibilityState={{ selected: saved }}
                    accessibilityLabel={saved ? 'Remove from favourites' : 'Save to favourites'}
                  >
                    <MaterialCommunityIcons accessible={false} name={saved ? 'heart' : 'heart-outline'}
                      size={23} color={saved ? '#B91C1C' : P.violet} />
                  </TouchableOpacity>
                )}
              </View>
            );
          })
        )}
      </ScreenEntrance>
    </ScrollView>
  );
};

const styles = withScreenStyles({
  container: {
    flex: 1,
    backgroundColor: '#F8FAFC',
  },
  contentContainer: {
    width: '100%',
    maxWidth: 960,
    alignSelf: 'center',
    paddingHorizontal: 20,
    paddingTop: 24,
    paddingBottom: 32,
  },
  searchContainer: {
    marginBottom: 12,
  },
  searchInputWrapper: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: '#FFFFFF',
    borderWidth: 1,
    borderColor: '#E2E8F0',
    borderRadius: 10,
    paddingHorizontal: 12,
    height: 44,
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.05,
    shadowRadius: 2,
    elevation: 1,
  },
  searchInput: {
    flex: 1,
    fontSize: 13,
    color: '#0F172A',
  },
  clearBtn: {
    padding: 6,
  },
  clearBtnText: {
    fontSize: 14,
    color: '#64748B',
    fontWeight: '600',
  },
  card: {
    backgroundColor: '#FFFFFF',
    borderRadius: 12,
    borderWidth: 1,
    borderColor: '#E2E8F0',
    marginBottom: 16,
    overflow: 'hidden',
    shadowColor: '#0F172A',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.06,
    shadowRadius: 8,
    elevation: 3,
  },
  cardImageContainer: {
    height: 170,
    width: '100%',
    position: 'relative',
    backgroundColor: '#E2E8F0',
  },
  cardImage: {
    width: '100%',
    height: '100%',
  },
  cardBadgeOverlay: {
    position: 'absolute',
    top: 10,
    left: 10,
    right: 10,
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 6,
    alignItems: 'center',
  },
  withFavourite: { right: 64 },
  favouriteButton: {
    position: 'absolute',
    top: 10,
    right: 10,
    zIndex: 1,
    width: 44,
    height: 44,
    borderRadius: 22,
    backgroundColor: P.surface,
    alignItems: 'center',
    justifyContent: 'center',
    shadowColor: P.violet,
    shadowOffset: { width: 0, height: 2 },
    shadowRadius: 5,
    shadowOpacity: 0.12,
    elevation: 4,
  },
  usageTag: {
    backgroundColor: 'rgba(15, 23, 42, 0.85)',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 4,
  },
  usageTagText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#FFFFFF',
    letterSpacing: 0.3,
  },
  verifiedTag: {
    backgroundColor: '#240046',
    borderWidth: 1,
    borderColor: '#D4AF37',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 4,
  },
  verifiedTagText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#FFFFFF',
  },
  extentBadge: {
    position: 'absolute',
    bottom: 10,
    left: 10,
    backgroundColor: 'rgba(36, 0, 70, 0.9)',
    paddingHorizontal: 10,
    paddingVertical: 4,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: 'rgba(212, 175, 55, 0.5)',
  },
  extentBadgeText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#FFFFFF',
  },
  cardBody: {
    padding: 14,
  },
  cardTitle: {
    fontSize: 15,
    fontWeight: '700',
    color: '#0F172A',
    lineHeight: 20,
    marginBottom: 6,
  },
  locationRow: {
    flexDirection: 'row',
    alignItems: 'center',
    marginBottom: 12,
  },
  locationDot: {
    width: 6,
    height: 6,
    borderRadius: 3,
    backgroundColor: '#D4AF37',
    marginRight: 6,
  },
  locationText: {
    fontSize: 12,
    color: '#64748B',
    fontWeight: '500',
  },
  priceRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-end',
    backgroundColor: '#FAF5FF',
    borderRadius: 8,
    padding: 10,
    marginBottom: 10,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  priceLabel: {
    fontSize: 9,
    fontWeight: '700',
    color: '#64748B',
    letterSpacing: 0.4,
    marginBottom: 2,
  },
  priceTotal: {
    fontSize: 18,
    fontWeight: '800',
    color: '#240046',
  },
  rateCol: {
    alignItems: 'flex-end',
  },
  rateLabel: {
    fontSize: 9,
    fontWeight: '700',
    color: '#64748B',
    letterSpacing: 0.4,
    marginBottom: 2,
  },
  rateValue: {
    fontSize: 13,
    fontWeight: '700',
    color: '#0F172A',
  },
  benchmarkStrip: {
    flexDirection: 'row',
    borderTopWidth: 1,
    borderBottomWidth: 1,
    borderColor: '#FAF5FF',
    paddingVertical: 8,
    marginBottom: 10,
  },
  benchmarkItem: {
    flex: 1,
  },
  benchmarkDivider: {
    width: 1,
    backgroundColor: '#E9D5FF',
    marginHorizontal: 8,
  },
  benchmarkLabel: {
    fontSize: 9,
    color: '#64748B',
    fontWeight: '500',
    marginBottom: 2,
  },
  benchmarkVal: {
    fontSize: 11,
    fontWeight: '700',
    color: '#334155',
  },
  benchmarkValHighlight: {
    fontSize: 11,
    fontWeight: '700',
    color: '#B45309',
  },
  docRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 6,
    marginBottom: 12,
  },
  docChip: {
    paddingHorizontal: 7,
    paddingVertical: 2,
    borderRadius: 4,
  },
  docChipVerified: {
    backgroundColor: '#FEFCE8',
    borderWidth: 1,
    borderColor: '#FDE68A',
  },
  docChipUnverified: {
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  docChipText: {
    fontSize: 10,
    fontWeight: '600',
  },
  docChipTextVerified: {
    color: '#B45309',
  },
  docChipTextUnverified: {
    color: '#64748B',
  },
  actionBtn: {
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#E9D5FF',
    borderRadius: 8,
    paddingVertical: 8,
    alignItems: 'center',
  },
  actionBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#240046',
  },
  emptyState: {
    backgroundColor: '#FFFFFF',
    borderRadius: 12,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    padding: 24,
    alignItems: 'center',
    marginTop: 16,
  },
  emptyTitle: {
    fontSize: 16,
    fontWeight: '700',
    color: '#0F172A',
    marginBottom: 6,
  },
  emptyMessage: {
    fontSize: 12,
    color: '#64748B',
    textAlign: 'center',
    lineHeight: 18,
    marginBottom: 16,
  },
  resetFilterBtn: {
    backgroundColor: '#240046',
    paddingHorizontal: 16,
    paddingVertical: 8,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  resetFilterBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
  },
}, {
  container: ScreenUI.canvas,
  searchContainer: { marginBottom: 0 }, searchInputWrapper: { borderRadius: 12, minHeight: 54, height: undefined, borderColor: P.border, shadowOpacity: 0 }, searchInput: { minWidth: 0, paddingVertical: 12, color: P.text, fontSize: 14 }, clearBtn: { minHeight: 44, minWidth: 36, alignItems: 'center', justifyContent: 'center' },
  card: { borderRadius: 20, borderColor: P.border, backgroundColor: P.surface, marginBottom: 0, shadowOpacity: .04 },
  cardTitle: { color: P.text, fontSize: 18, lineHeight: 25 }, cardBody: { padding: 18 }, locationText: { color: P.secondary, flex: 1 }, priceRow: { flexWrap: 'wrap', gap: 12 }, priceTotal: { color: P.violet }, rateValue: { color: P.purple },
  emptyState: { ...ScreenUI.card, alignItems: 'center', marginTop: 0, padding: 24 }, emptyTitle: { color: P.text, fontSize: 18, lineHeight: 25, textAlign: 'center' }, emptyMessage: { ...ScreenUI.subtitle, textAlign: 'center', marginBottom: 18 }, resetFilterBtn: ScreenUI.primary, resetFilterBtnText: ScreenUI.primaryText,
  actionBtn: ScreenUI.secondary, actionBtnText: ScreenUI.secondaryText,
});

