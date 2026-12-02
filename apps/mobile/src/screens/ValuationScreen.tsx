import { AppText as Text, AppTextInput as TextInput } from '../components/AppText';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScreenUI, withScreenStyles } from '../theme/screenUI';
import { ScreenEntrance } from '../components/ScreenEntrance';
import { PremiumChoice } from '../components/PremiumChoice';
import { PremiumPressable } from '../components/PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import React, { useMemo, useRef, useState } from 'react';
import {
  View,
  ScrollView,
  TouchableOpacity,
  ActivityIndicator,
  Linking,
  useWindowDimensions,
} from 'react-native';
import {
  formatRateForUnit,
} from '../utils/formatters';
import {
  MobileTab,
  EstimateStep,
} from '../types';
import { AREA_CATEGORIES, AREA_CATEGORY_LABELS, AreaCategory, AreaCategoryResult, AreaValuationResponse, NearbyAskingListing } from '../services/api';

const EXTENT_PRESETS: { label: string; cents: number }[] = [
  { label: '1 cent', cents: 1 },
  { label: '2 cents', cents: 2 },
  { label: '3 cents', cents: 3 },
  { label: '5 cents', cents: 5 },
  { label: '10 cents', cents: 10 },
  { label: '20 cents', cents: 20 },
  { label: '30 cents', cents: 30 },
  { label: '50 cents', cents: 50 },
  { label: '1 acre', cents: 100 },
  { label: '2 acres', cents: 200 },
  { label: '3 acres', cents: 300 },
  { label: '5 acres', cents: 500 },
];

export interface ValuationScreenProps {
  developmentFixture?: boolean;
  bottomInset: number;
  estimateStep: EstimateStep;
  setEstimateStep: (step: EstimateStep) => void;
  activeLocality: string;
  activeDistrict?: string;
  targetLat: number;
  targetLng: number;
  showAdvancedCoords: boolean;
  setShowAdvancedCoords: (s: boolean) => void;
  latInput: string;
  setLatInput: (s: string) => void;
  lngInput: string;
  setLngInput: (s: string) => void;
  handleManualCoordSubmit: () => void;
  executeCalculation: (lat: number, lng: number) => void;
  loadingEstimate: boolean;
  estimateError: string | null;
  estimate: AreaValuationResponse | null;
  handleGenerateValuationPdf: (category: AreaCategoryResult) => void;
  setActiveTab: (tab: MobileTab) => void;
  nearbyAskingListings: NearbyAskingListing[];
  nearbyAskingError: string | null;
  loadingNearbyAsks: boolean;
  freshCategories: string[];
  onSelectListing: (id: string) => void;
}

export const ValuationScreen: React.FC<ValuationScreenProps> = ({
  developmentFixture = false,
  bottomInset,
  estimateStep,
  setEstimateStep,
  activeLocality,
  activeDistrict,
  targetLat,
  targetLng,
  showAdvancedCoords,
  setShowAdvancedCoords,
  latInput,
  setLatInput,
  lngInput,
  setLngInput,
  handleManualCoordSubmit,
  executeCalculation,
  loadingEstimate,
  estimateError,
  estimate,
  handleGenerateValuationPdf,
  setActiveTab,
  nearbyAskingListings,
  nearbyAskingError,
  loadingNearbyAsks,
  freshCategories,
  onSelectListing,
}) => {
  const scrollRef = useRef<any>(null);
  const { reduced } = useReducedMotion();
  const { width, fontScale } = useWindowDimensions();
  const isCompact = width < 370;
  const stackLocationHeader = width / fontScale < 640 || activeLocality.length > 32;
  const calculate = () => {
    if (!loadingEstimate) {
      executeCalculation(targetLat, targetLng);
    }
  };
  const synthetic = developmentFixture || estimate?.isSynthetic === true;

  const [selectedCalcCategory, setSelectedCalcCategory] = useState<AreaCategory | null>(null);
  const [selectedPresetCents, setSelectedPresetCents] = useState<number>(1);
  const [customExtentText, setCustomExtentText] = useState<string>('');
  const [customExtentUnit, setCustomExtentUnit] = useState<'cents' | 'acres'>('cents');
  const [sourcesExpanded, setSourcesExpanded] = useState<boolean>(false);

  const availableCategories = useMemo(
    () => (estimate?.categories ?? []).filter((c) => c.status === 'Available' && c.central != null),
    [estimate]
  );

  const activeCalcCategory = useMemo(() => {
    if (availableCategories.length === 0) return null;
    const matched = availableCategories.find((c) => c.category === selectedCalcCategory);
    return matched ?? availableCategories[0];
  }, [availableCategories, selectedCalcCategory]);

  const parsedCustomCents = useMemo(() => {
    const trimmed = customExtentText.trim();
    if (!trimmed) return null;
    const numeric = Number(trimmed);
    if (!Number.isFinite(numeric) || numeric <= 0) return null;
    return customExtentUnit === 'acres' ? numeric * 100 : numeric;
  }, [customExtentText, customExtentUnit]);

  const activeExtentCents = parsedCustomCents ?? selectedPresetCents;

  const calculatedTotals = useMemo(() => {
    if (!activeCalcCategory || !activeCalcCategory.central) return null;
    if (parsedCustomCents === null) {
      const backendMatch = activeCalcCategory.extentValues?.find(
        (ev) => Math.abs(ev.extentInCents - activeExtentCents) < 0.001
      );
      if (backendMatch && backendMatch.centralTotalInr != null) {
        return {
          low: backendMatch.lowTotalInr,
          central: backendMatch.centralTotalInr,
          high: backendMatch.highTotalInr,
        };
      }
    }
    return {
      low: activeCalcCategory.low ? Math.round(activeCalcCategory.low.perCent * activeExtentCents) : null,
      central: Math.round(activeCalcCategory.central.perCent * activeExtentCents),
      high: activeCalcCategory.high ? Math.round(activeCalcCategory.high.perCent * activeExtentCents) : null,
    };
  }, [activeCalcCategory, activeExtentCents, parsedCustomCents]);

  const aggregatedSources = useMemo(() => {
    const seen = new Set<string>();
    const items: { source: string; url: string; observationDate?: string | null; category?: string }[] = [];
    const addSource = (source: string, url: string, observationDate?: string | null, category?: string) => {
      const key = url || source;
      if (!key || seen.has(key)) return;
      seen.add(key);
      items.push({ source: source || 'Market listing', url, observationDate, category });
    };

    for (const cat of estimate?.categories ?? []) {
      for (const s of cat.sources ?? []) {
        addSource(s.source, s.url, s.observationDateUtc, AREA_CATEGORY_LABELS[cat.category]);
      }
    }
    for (const s of estimate?.developmentAssessment?.sources ?? []) {
      addSource(s.source, s.url, s.observationDateUtc, 'Development');
    }
    for (const comp of estimate?.nearbyComparisons ?? []) {
      if (comp.sourceUrl) {
        addSource(comp.locality ? `${comp.locality} (${comp.landType ?? 'Listing'})` : 'Nearby comparison', comp.sourceUrl, comp.listingDate, 'Comparable');
      }
    }
    return items;
  }, [estimate]);

  const formatCurrency = (val: number) => {
    if (val >= 10000000) return `₹${(val / 10000000).toFixed(2)} Cr`;
    if (val >= 100000) return `₹${(val / 100000).toFixed(2)} L`;
    return `₹${val.toLocaleString('en-IN')}`;
  };

  return (
    <ScrollView ref={scrollRef}
      style={{ flex: 1, backgroundColor: P.background }}
      contentContainerStyle={[styles.scrollBody, isCompact && { paddingHorizontal: 14, paddingTop: 14 }, { paddingBottom: 24 + bottomInset }]}
      showsVerticalScrollIndicator={false}
      keyboardShouldPersistTaps="handled"
      nestedScrollEnabled={true}
    >
      <ScreenEntrance>
        {!synthetic && <View style={styles.stepTabsRow}>
          <PremiumChoice variant="segment" label="1. Location" selected={estimateStep === 'selection'} onPress={() => setEstimateStep('selection')} />
          <PremiumChoice variant="segment" label="2. Valuation Result" selected={estimateStep === 'result'} onPress={() => { if (loadingEstimate) setEstimateStep('result'); else calculate(); }} />
        </View>}

        {/* STEP 1: SELECTION */}
        {estimateStep === 'selection' && (
          <View style={[styles.card, isCompact && { padding: 14 }]}>
            {/* Target Location Header */}
            <View style={[styles.cardHeaderRow, stackLocationHeader && styles.locationHeaderStacked]}>
              <View style={[styles.locationSummary, stackLocationHeader && styles.locationSummaryStacked]}>
                <View style={{ flexDirection: 'row', alignItems: 'center', gap: 7 }}><Feather accessible={false} name="map-pin" size={15} color={P.purple} /><Text style={styles.cardSectionLabel}>TARGET LOCATION</Text></View>
                <Text style={styles.cardTitle}>{activeLocality}</Text>
                <Text style={styles.cardSubtitle}>
                  {targetLat.toFixed(4)}° N, {targetLng.toFixed(4)}° E{activeDistrict ? ` · ${activeDistrict}` : ''}
                </Text>
              </View>
              <TouchableOpacity
                style={[styles.changeLocBtn, stackLocationHeader && styles.changeLocBtnStacked]}
                onPress={() => setActiveTab('search')}
                activeOpacity={0.8}
              >
                <Text style={styles.changeLocBtnText}>Change on Map</Text>
              </TouchableOpacity>
            </View>

            <View style={styles.cardDivider} />

            {/* Collapsible Advanced Coordinates Drawer */}
            <TouchableOpacity
              accessibilityRole="button" accessibilityState={{ expanded: showAdvancedCoords }}
              style={styles.advancedDrawerToggle}
              onPress={() => setShowAdvancedCoords(!showAdvancedCoords)}
            >
              <Text style={styles.advancedDrawerText}>
                {showAdvancedCoords ? 'Hide coordinate inputs' : 'Manual coordinate override'}
              </Text>
            </TouchableOpacity>

            {showAdvancedCoords && (
              <View style={styles.advancedDrawerContent}>
                <View style={styles.coordInputsRow}>
                  <View style={{ flex: 1 }}>
                    <Text style={styles.inputMiniLabel}>Latitude</Text>
                    <TextInput
                      accessibilityLabel="Override latitude"
                      style={styles.coordTextInput}
                      value={latInput}
                      onChangeText={setLatInput}
                      keyboardType="numeric"
                      placeholder="11.0012"
                    />
                  </View>
                  <View style={{ flex: 1 }}>
                    <Text style={styles.inputMiniLabel}>Longitude</Text>
                    <TextInput
                      accessibilityLabel="Override longitude"
                      style={styles.coordTextInput}
                      value={lngInput}
                      onChangeText={setLngInput}
                      keyboardType="numeric"
                      placeholder="77.0874"
                    />
                  </View>
                </View>
                <TouchableOpacity
                  style={styles.applyCoordBtn}
                  onPress={handleManualCoordSubmit}
                >
                  <Text style={styles.applyCoordBtnText}>Apply Coordinates</Text>
                </TouchableOpacity>
              </View>
            )}

            {/* Primary Calculate Valuation CTA */}
            <PremiumPressable reducedMotion={reduced}
              style={[styles.primaryActionBtn, { marginTop: 16 }, loadingEstimate && { opacity: 0.6 }]}
              onPress={calculate}
              disabled={loadingEstimate}
            >
              <Text style={styles.primaryActionBtnText}>{loadingEstimate ? 'Preparing Market Valuation...' : 'Check Market Price'}</Text>
            </PremiumPressable>
          </View>
        )}

        {estimateStep === 'result' && (
          <>
            {loadingEstimate ? (
              <View style={{ gap: 12 }}>
                <View style={styles.loadingCard}>
                  <ActivityIndicator size="large" color={P.violet} />
                  <Text style={styles.loadingCardTitle}>{synthetic ? 'Running synthetic valuation' : 'Researching current land market information'}</Text>
                  <Text style={styles.cardSubtitle}>
                    {synthetic
                      ? 'Loading local development fixtures.'
                      : 'Identifying selected location, researching current land market information, and preparing market valuation.'}
                  </Text>
                </View>
                {[0, 1, 2].map((idx) => (
                  <View key={idx} style={styles.skeletonCard} accessibilityLabel="Loading price estimate">
                    <View style={[styles.skeletonBar, { width: '48%', height: 16 }]} />
                    <View style={[styles.skeletonBar, { width: '72%', height: 26, marginTop: 10 }]} />
                    <View style={{ flexDirection: 'row', gap: 10, marginTop: 12 }}>
                      <View style={[styles.skeletonBar, { flex: 1, height: 42 }]} />
                      <View style={[styles.skeletonBar, { flex: 1, height: 42 }]} />
                    </View>
                  </View>
                ))}
              </View>
            ) : (
              <View style={[styles.insufficientDataCard, { gap: 14 }, isCompact && { padding: 14 }]}>
                <View style={{ gap: 6 }}>
                  <Text style={styles.unavailableTitle}>{synthetic ? 'Synthetic valuation test' : estimate?.landLens ? 'Land valuation' : 'Area market rates'}</Text>
                  {synthetic && <Text style={styles.cardSubtitle}>Development fixture prices only</Text>}
                  <View style={[styles.locationMetaPill, { marginBottom: 0 }]}>
                    <Feather accessible={false} name="map-pin" size={13} color={P.purple} />
                    <Text style={styles.locationMetaText}>
                      {[estimate?.locality || activeLocality, estimate?.taluk, estimate?.district || activeDistrict, estimate?.state]
                        .filter(Boolean).join(' · ')}
                      {' · '}{targetLat.toFixed(4)}° N, {targetLng.toFixed(4)}° E
                    </Text>
                  </View>
                </View>

                {estimateError && <Text accessibilityRole="alert" style={styles.unavailableDescription}>{estimateError}</Text>}

                {estimate?.landLens && (
                  estimate.landLens.guidelinePerSqFt != null && estimate.landLens.guidelinePerCent != null ? (
                    <View style={[styles.valuationHeroCard, { gap: 6 }]}>
                      <Text style={styles.valTag}>STATUTORY GUIDELINE · LANDLENS</Text>
                      <Text style={styles.valLocalityTitle}>Government guideline value</Text>
                      <Text style={styles.liveRate}>{formatRateForUnit(estimate.landLens.guidelinePerSqFt, 'SqFt')} / sq ft</Text>
                      <View style={styles.rangesGrid}>
                        <View style={styles.rangeBox}>
                          <Text style={styles.rangeBoxLabel}>Per cent</Text>
                          <Text style={styles.rangeBoxVal}>{formatRateForUnit(estimate.landLens.guidelinePerCent)} / cent</Text>
                        </View>
                        {!!estimate.landLens.classification && (
                          <View style={styles.rangeBox}>
                            <Text style={styles.rangeBoxLabel}>Classification</Text>
                            <Text style={styles.rangeBoxVal}>{estimate.landLens.classification}</Text>
                          </View>
                        )}
                      </View>
                    </View>
                  ) : (
                    <View style={styles.guidelineMutedBanner}>
                      <Feather accessible={false} name="info" size={14} color="#64748B" />
                      <View style={{ flex: 1 }}>
                        <Text style={styles.guidelineMutedTitle}>Government guideline value (LandLens)</Text>
                        <Text style={styles.guidelineMutedText}>{estimate.landLens.status}</Text>
                      </View>
                    </View>
                  )
                )}

                {estimate?.categories.some(row => row.status === 'Available') ? (
                  <View style={{ gap: 12 }}>
                    <Text style={styles.cardSectionLabel}>LIVE MARKET ASKING ESTIMATES</Text>
                    {estimate.categories.filter(row => row.status === 'Available').map(row => {
                      const price = row.central;
                      if (!price) return null;
                      const areaLevel = row.coverage?.policy === 'AreaLevelAskingRates';
                      const areaRange = areaLevel && row.low && row.high ? { low: row.low, high: row.high } : null;
                      return (
                        <View key={row.category} style={[styles.valuationHeroCard, { gap: 8 }]}>
                          <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 6 }}>
                            <Text style={styles.valLocalityTitle}>{AREA_CATEGORY_LABELS[row.category]}</Text>
                            <View style={row.provider?.includes('2-Key Verified') ? styles.verifiedPill : styles.livePill}>
                              <Text style={row.provider?.includes('2-Key Verified') ? styles.verifiedPillText : styles.livePillText}>
                                {synthetic ? 'SYNTHETIC FIXTURE' :
                                  row.provider?.includes('2-Key Verified') ? '2-KEY VERIFIED' :
                                    row.provider ? row.provider.toUpperCase() :
                                      row.origin === 'Live' ? 'LIVE RESEARCH' : 'VERIFIED RESEARCH'}
                              </Text>
                            </View>
                          </View>

                          <Text style={styles.liveRate}>
                            {areaRange ? `${formatRateForUnit(areaRange.low.perCent)} – ${formatRateForUnit(areaRange.high.perCent)}` : formatRateForUnit(price.perCent)} / cent
                          </Text>

                          <View style={styles.rangesGrid}>
                            <View style={styles.rangeBox}>
                              <Text style={styles.rangeBoxLabel}>Per square foot</Text>
                              <Text style={styles.rangeBoxVal}>
                                {areaRange ? `${formatRateForUnit(areaRange.low.perSqFt, 'SqFt')} – ${formatRateForUnit(areaRange.high.perSqFt, 'SqFt')}` : formatRateForUnit(price.perSqFt, 'SqFt')}
                              </Text>
                            </View>
                            <View style={styles.rangeBox}>
                              <Text style={styles.rangeBoxLabel}>Per acre</Text>
                              <Text style={styles.rangeBoxVal}>
                                {areaRange ? `${formatRateForUnit(areaRange.low.perAcre, 'Acre')} – ${formatRateForUnit(areaRange.high.perAcre, 'Acre')}` : formatRateForUnit(price.perAcre, 'Acre')}
                              </Text>
                            </View>
                            {areaRange && (
                              <View style={styles.rangeBox}>
                                <Text style={styles.rangeBoxLabel}>Midpoint per cent</Text>
                                <Text style={styles.rangeBoxVal}>{formatRateForUnit(price.perCent)} / cent</Text>
                              </View>
                            )}
                          </View>

                          {!areaLevel && row.low && row.high && (
                            <View style={styles.estimatedRangeBanner}>
                              <Text style={styles.estimatedRangeLabel}>Observed range per cent</Text>
                              <Text style={styles.estimatedRangeVal}>{formatRateForUnit(row.low.perCent)} – {formatRateForUnit(row.high.perCent)}</Text>
                            </View>
                          )}

                          <View style={{ gap: 3, marginTop: 2 }}>
                            {!!row.limitation && <Text style={styles.cardSubtitle}>{row.limitation}</Text>}
                            {!!row.reliability && <Text style={styles.cardSubtitle}>Confidence: {row.reliability}</Text>}
                            <Text style={styles.cardSubtitle}>
                              {areaLevel && row.coverage?.researchDate
                                ? `Research date ${row.coverage.researchDate}`
                                : `Updated ${new Date(row.lastUpdatedUtc!).toLocaleString('en-IN', { timeZone: 'Asia/Kolkata' })}`}
                            </Text>
                            {synthetic ? (
                              <Text style={styles.cardSubtitle}>Source: Synthetic listing</Text>
                            ) : !!row.sources?.length && (
                              <Text style={styles.cardSubtitle}>
                                Sources:{' '}
                                {row.sources.map((source, index) => (
                                  <React.Fragment key={source.url}>
                                    <Text
                                      accessibilityRole="link"
                                      style={{ color: P.purple, textDecorationLine: 'underline', fontWeight: '600' }}
                                      onPress={() => { if (source.url?.startsWith('https://')) void Linking.openURL(source.url).catch(() => { }); }}
                                    >
                                      {index > 0 ? ', ' : ''}{source.source}
                                    </Text>
                                    {source.licenseUrl?.startsWith('https://') && (
                                      <Text
                                        accessibilityRole="link"
                                        style={{ color: P.purple }}
                                        onPress={() => { void Linking.openURL(source.licenseUrl!).catch(() => { }); }}
                                      > (Licence)</Text>
                                    )}
                                  </React.Fragment>
                                ))}
                              </Text>
                            )}
                          </View>

                          {!synthetic && row.origin !== 'Live' && !!row.researchedUtc && !!row.sources?.length && (
                            <TouchableOpacity style={styles.exportPdfBtn} onPress={() => handleGenerateValuationPdf(row)}>
                              <Text style={styles.exportPdfBtnText}>View Category Report</Text>
                            </TouchableOpacity>
                          )}
                        </View>
                      );
                    })}

                    <TouchableOpacity style={[styles.secondaryActionBtn, loadingEstimate && { opacity: 0.6 }]} onPress={calculate} activeOpacity={0.8} disabled={loadingEstimate}>
                      <Text style={styles.secondaryActionBtnText}>Refresh Market Prices</Text>
                    </TouchableOpacity>
                  </View>
                ) : !estimateError ? (
                  <View style={{ gap: 10 }}>
                    {!estimate?.landLens && estimate?.categories.map(row => (
                      <View key={row.category} style={styles.valuationHeroCard}>
                        <Text style={styles.valLocalityTitle}>{AREA_CATEGORY_LABELS[row.category]}</Text>
                        <Text style={styles.cardSubtitle}>
                          {row.status === 'Queued' ? 'Research queued' : row.status === 'Running' ? 'Research in progress' : 'Reliable market price information is currently limited for this land category.'}
                        </Text>
                        {!!row.limitation && <Text style={styles.cardSubtitle}>{row.limitation}</Text>}
                      </View>
                    ))}
                    {estimate?.landLens && (
                      <View style={styles.guidelineMutedBanner}>
                        <Feather accessible={false} name="alert-circle" size={14} color="#B45309" />
                        <View style={{ flex: 1 }}>
                          <Text style={styles.guidelineMutedTitle}>Market asking prices</Text>
                          <Text style={styles.guidelineMutedText}>{estimate.landLens.marketStatus || 'There is insufficient validated asking-price evidence.'}</Text>
                        </View>
                      </View>
                    )}
                    <TouchableOpacity style={[styles.primaryActionBtn, loadingEstimate && { opacity: 0.6 }]} onPress={calculate} activeOpacity={0.8} disabled={loadingEstimate}>
                      <Text style={styles.primaryActionBtnText}>Check Again</Text>
                    </TouchableOpacity>
                  </View>
                ) : (
                  <TouchableOpacity style={[styles.primaryActionBtn, loadingEstimate && { opacity: 0.6 }]} onPress={calculate} activeOpacity={0.8} disabled={loadingEstimate}>
                    <Text style={styles.primaryActionBtnText}>Try Again</Text>
                  </TouchableOpacity>
                )}

                {/* UNAVAILABLE CATEGORIES (when partial availability exists) */}
                {!estimateError && availableCategories.length > 0 && (estimate?.categories ?? []).some(row => row.status !== 'Available') && (
                  <View style={{ gap: 8, marginTop: 4 }}>
                    <Text style={styles.cardSectionLabel}>OTHER LAND CATEGORIES</Text>
                    {(estimate?.categories ?? []).filter(row => row.status !== 'Available').map(row => (
                      <View key={row.category} style={styles.unavailableCategoryCard}>
                        <View style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' }}>
                          <Text style={styles.unavailableCategoryTitle}>{AREA_CATEGORY_LABELS[row.category]}</Text>
                          <Text style={styles.unavailableCategoryBadge}>Unavailable</Text>
                        </View>
                        <Text style={styles.cardSubtitle}>
                          {row.limitation || 'Reliable market price information is currently limited for this land category.'}
                        </Text>
                      </View>
                    ))}
                  </View>
                )}

                {/* INTERACTIVE LAND EXTENT CALCULATOR */}
                {!estimateError && availableCategories.length > 0 && activeCalcCategory && calculatedTotals && (
                  <View style={styles.calculatorCard}>
                    <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
                      <Feather accessible={false} name="sliders" size={16} color={P.purple} />
                      <Text style={styles.nearbySectionTitle}>Land Extent Calculator</Text>
                    </View>
                    <Text style={styles.cardSubtitle}>Select a land category and extent to estimate total value from current rates.</Text>

                    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: 8, paddingVertical: 4 }}>
                      {availableCategories.map((cat) => {
                        const isSelected = cat.category === activeCalcCategory.category;
                        return (
                          <TouchableOpacity
                            key={cat.category}
                            style={[styles.calcChip, isSelected && styles.calcChipSelected]}
                            onPress={() => setSelectedCalcCategory(cat.category)}
                          >
                            <Text style={[styles.calcChipText, isSelected && styles.calcChipTextSelected]}>
                              {AREA_CATEGORY_LABELS[cat.category]}
                            </Text>
                          </TouchableOpacity>
                        );
                      })}
                    </ScrollView>

                    <View style={styles.calcPresetGrid}>
                      {EXTENT_PRESETS.map((preset) => {
                        const isSelected = parsedCustomCents === null && selectedPresetCents === preset.cents;
                        return (
                          <TouchableOpacity
                            key={preset.label}
                            style={[styles.calcPresetBtn, isSelected && styles.calcPresetBtnSelected]}
                            onPress={() => {
                              setCustomExtentText('');
                              setSelectedPresetCents(preset.cents);
                            }}
                          >
                            <Text style={[styles.calcPresetText, isSelected && styles.calcPresetTextSelected]}>{preset.label}</Text>
                          </TouchableOpacity>
                        );
                      })}
                    </View>

                    <View style={{ flexDirection: 'row', gap: 8, alignItems: 'center' }}>
                      <TextInput
                        style={[styles.coordTextInput, { flex: 1 }]}
                        value={customExtentText}
                        onChangeText={setCustomExtentText}
                        keyboardType="numeric"
                        placeholder="Custom extent (e.g. 7.5)"
                        placeholderTextColor="#94A3B8"
                      />
                      <TouchableOpacity
                        style={[styles.calcChip, customExtentUnit === 'cents' && styles.calcChipSelected]}
                        onPress={() => setCustomExtentUnit('cents')}
                      >
                        <Text style={[styles.calcChipText, customExtentUnit === 'cents' && styles.calcChipTextSelected]}>Cents</Text>
                      </TouchableOpacity>
                      <TouchableOpacity
                        style={[styles.calcChip, customExtentUnit === 'acres' && styles.calcChipSelected]}
                        onPress={() => setCustomExtentUnit('acres')}
                      >
                        <Text style={[styles.calcChipText, customExtentUnit === 'acres' && styles.calcChipTextSelected]}>Acres</Text>
                      </TouchableOpacity>
                    </View>

                    <View style={styles.rangesGrid}>
                      {calculatedTotals.low != null && (
                        <View style={styles.rangeBox}>
                          <Text style={styles.rangeBoxLabel}>Low estimate</Text>
                          <Text style={styles.rangeBoxVal}>{formatCurrency(calculatedTotals.low)}</Text>
                        </View>
                      )}
                      <View style={styles.rangeBox}>
                        <Text style={styles.rangeBoxLabel}>Central estimate</Text>
                        <Text style={[styles.rangeBoxVal, { color: P.violet }]}>{formatCurrency(calculatedTotals.central)}</Text>
                      </View>
                      {calculatedTotals.high != null && (
                        <View style={styles.rangeBox}>
                          <Text style={styles.rangeBoxLabel}>High estimate</Text>
                          <Text style={styles.rangeBoxVal}>{formatCurrency(calculatedTotals.high)}</Text>
                        </View>
                      )}
                    </View>
                  </View>
                )}

                {/* AREA DEVELOPMENT INTELLIGENCE */}
                {!estimateError && (estimate?.developmentAssessment || (estimate?.locationAdvantages?.length ?? 0) > 0 || (estimate?.areaContext?.highlights?.length ?? 0) > 0) && (
                  <View style={styles.calculatorCard}>
                    <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
                      <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
                        <Feather accessible={false} name="trending-up" size={16} color={P.purple} />
                        <Text style={styles.nearbySectionTitle}>Area Development Intelligence</Text>
                      </View>
                      {!!estimate?.developmentAssessment?.status && (
                        <View style={styles.livePill}>
                          <Text style={styles.livePillText}>{estimate.developmentAssessment.status.toUpperCase()}</Text>
                        </View>
                      )}
                    </View>

                    {!!estimate?.developmentAssessment?.summary && (
                      <Text style={styles.cardSubtitle}>{estimate.developmentAssessment.summary}</Text>
                    )}

                    {!!estimate?.developmentAssessment?.confidence && (
                      <Text style={styles.cardSubtitle}>Confidence: {estimate.developmentAssessment.confidence}</Text>
                    )}

                    {(estimate?.areaContext?.highlights?.length ?? 0) > 0 && (
                      <View style={{ gap: 4 }}>
                        <Text style={styles.cardSectionLabel}>NEARBY INFRASTRUCTURE</Text>
                        {estimate!.areaContext!.highlights!.map((item, idx) => (
                          <Text key={idx} style={styles.cardSubtitle}>• {item}</Text>
                        ))}
                      </View>
                    )}

                    {(estimate?.developmentAssessment?.growthIndicators?.length ?? 0) > 0 && (
                      <View style={{ gap: 4 }}>
                        <Text style={styles.cardSectionLabel}>GROWTH & DEVELOPMENT INDICATORS</Text>
                        {estimate!.developmentAssessment!.growthIndicators!.map((item, idx) => (
                          <Text key={idx} style={styles.cardSubtitle}>• {item}</Text>
                        ))}
                      </View>
                    )}

                    {(estimate?.locationAdvantages?.length ?? 0) > 0 && (
                      <View style={{ gap: 4 }}>
                        <Text style={styles.cardSectionLabel}>LOCATION ADVANTAGES</Text>
                        {estimate!.locationAdvantages!.map((item, idx) => (
                          <Text key={idx} style={styles.cardSubtitle}>• {item}</Text>
                        ))}
                      </View>
                    )}

                    {!!estimate?.marketConsiderations && (
                      <View style={{ gap: 4 }}>
                        <Text style={styles.cardSectionLabel}>MARKET CONSIDERATIONS</Text>
                        {!!estimate.marketConsiderations.askingPriceSummary && <Text style={styles.cardSubtitle}>Asking prices: {estimate.marketConsiderations.askingPriceSummary}</Text>}
                        {!!estimate.marketConsiderations.indicativeMarketValue && <Text style={styles.cardSubtitle}>Indicative value: {estimate.marketConsiderations.indicativeMarketValue}</Text>}
                        {!!estimate.marketConsiderations.buyerNegotiation && <Text style={styles.cardSubtitle}>Buyer notes: {estimate.marketConsiderations.buyerNegotiation}</Text>}
                        {!!estimate.marketConsiderations.sellerPricing && <Text style={styles.cardSubtitle}>Seller notes: {estimate.marketConsiderations.sellerPricing}</Text>}
                      </View>
                    )}
                  </View>
                )}

                {/* EXPANDABLE MARKET SOURCES & TRANSPARENCY */}
                {!estimateError && estimate && (
                  <View style={styles.calculatorCard}>
                    <TouchableOpacity
                      style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' }}
                      onPress={() => setSourcesExpanded((prev) => !prev)}
                      accessibilityRole="button"
                    >
                      <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
                        <Feather accessible={false} name="book-open" size={16} color={P.purple} />
                        <Text style={styles.nearbySectionTitle}>Market Sources & Transparency ({aggregatedSources.length})</Text>
                      </View>
                      <Feather accessible={false} name={sourcesExpanded ? 'chevron-up' : 'chevron-down'} size={18} color={P.purple} />
                    </TouchableOpacity>

                    <Text style={styles.cardSubtitle}>
                      Basis: {estimate.priceBasis === 'VerifiedTransactions' ? 'Verified transaction evidence' : 'Advertised asking prices'}
                      {estimate.researchDate ? ` · Research date: ${estimate.researchDate}` : ''}
                    </Text>

                    {sourcesExpanded && (
                      <View style={{ gap: 8, marginTop: 4 }}>
                        {aggregatedSources.length > 0 ? (
                          aggregatedSources.map((src, idx) => (
                            <View key={`${src.url}-${idx}`} style={styles.sourceItemRow}>
                              <Text style={styles.unavailableCategoryTitle}>{src.source}</Text>
                              <Text style={styles.cardSubtitle}>
                                {[src.category, src.observationDate ? `Date: ${src.observationDate}` : null].filter(Boolean).join(' · ')}
                              </Text>
                              {src.url?.startsWith('https://') && (
                                <Text
                                  accessibilityRole="link"
                                  style={{ color: P.purple, textDecorationLine: 'underline', fontSize: 12, fontWeight: '600' }}
                                  onPress={() => { void Linking.openURL(src.url).catch(() => { }); }}
                                >
                                  {src.url}
                                </Text>
                              )}
                            </View>
                          ))
                        ) : (
                          <Text style={styles.cardSubtitle}>No external source links were returned for this query.</Text>
                        )}
                      </View>
                    )}

                    <Text style={styles.disclaimerText}>
                      Indicative market estimates based on available research. Actual property values may vary.
                    </Text>
                  </View>
                )}
              </View>
            )}

            {/* NEARBY PROPERTY ASKING PRICES (Section 11 Requirement) */}
            {!synthetic && <View style={[styles.nearbySectionCard, isCompact && { padding: 14 }]}>
              <View style={styles.nearbySectionHeader}>
                <View style={{ flexDirection: 'row', alignItems: 'center', gap: 8, flexShrink: 1 }}>
                  <Feather accessible={false} name="tag" size={16} color={P.purple} />
                  <Text style={styles.nearbySectionTitle}>Nearby Property Asking Prices</Text>
                </View>
                <View style={styles.advertisedBadge}>
                  <Text style={styles.advertisedBadgeText}>Advertised Asking</Text>
                </View>
              </View>

              <Text style={styles.nearbyNoticeText}>
                Advertised asking prices from active listings near this location. These represent owner/broker expectations and are distinct from verified statutory registrations.
              </Text>

              {loadingNearbyAsks ? (
                <ActivityIndicator accessibilityLabel="Loading nearby property listings" color={P.violet} />
              ) : nearbyAskingError ? (
                <Text accessibilityRole="alert" style={styles.nearbyEmptyText}>{nearbyAskingError}</Text>
              ) : nearbyAskingListings.length > 0 ? (
                <View style={styles.nearbyListingsGrid}>
                  {nearbyAskingListings.map((listing) => (
                    <TouchableOpacity
                      key={listing.id}
                      style={styles.nearbyListingCard}
                      activeOpacity={0.8}
                      onPress={() => onSelectListing(listing.id)}
                    >
                      <View style={styles.nearbyListingTopRow}>
                        <Text style={styles.nearbyListingTitle} numberOfLines={1}>{listing.title}</Text>
                        <View style={styles.nearbyUsageBadge}>
                          <Text style={styles.nearbyUsageBadgeText}>{listing.landUsage}</Text>
                        </View>
                      </View>

                      <Text style={styles.nearbyListingLocality}>
                        {listing.locality}, {listing.district} {listing.taluk ? `(${listing.taluk})` : ''}
                      </Text>

                      <View style={styles.nearbyMetricsRow}>
                        <View>
                          <Text style={styles.nearbyMetricLabel}>LAND EXTENT</Text>
                          <Text style={styles.nearbyMetricValue}>{listing.extentCent} Cents ({listing.extentSqFt.toLocaleString()} sq.ft)</Text>
                        </View>
                        <View style={{ alignItems: 'flex-end' }}>
                          <Text style={styles.nearbyMetricLabel}>SELLER ASKING PRICE</Text>
                          <Text style={styles.nearbyPriceHighlight}>
                            {formatCurrency(listing.askingPriceTotal)}
                            {listing.askingRatePerCent > 0 ? ` (${formatCurrency(listing.askingRatePerCent)}/ct)` : ''}
                          </Text>
                        </View>
                      </View>

                      <View style={styles.nearbyCardFooter}>
                        <Text style={styles.viewDetailsText}>View property details →</Text>
                      </View>
                    </TouchableOpacity>
                  ))}
                </View>
              ) : (
                <View style={styles.nearbyEmptyBox}>
                  <Feather name="info" size={18} color="#94A3B8" style={{ marginBottom: 6 }} />
                  <Text style={styles.nearbyEmptyText}>
                    No published listings were found within the search radius of this pin.
                  </Text>
                </View>
              )}
            </View>}

            {!synthetic && !loadingEstimate && (
              <TouchableOpacity style={styles.secondaryActionBtn} onPress={() => setEstimateStep('selection')} activeOpacity={0.8}>
                <Text style={styles.secondaryActionBtnText}>Change Location</Text>
              </TouchableOpacity>
            )}
          </>
        )}
      </ScreenEntrance>
    </ScrollView>
  );
};

const styles = withScreenStyles({
  liveRate: { color: P.violet, fontSize: 30, lineHeight: 40, fontWeight: '800' },
  scrollBody: {
    width: '100%',
    maxWidth: 960,
    alignSelf: 'center',
    padding: 20,
    gap: 18,
  },
  stepTabsRow: {
    flexDirection: 'row',
    backgroundColor: '#EDEBF0',
    borderRadius: 6,
    padding: 3,
    gap: 3,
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
  locationHeaderStacked: { flexDirection: 'column', alignItems: 'stretch' },
  locationSummary: { flex: 1, minWidth: 0 },
  locationSummaryStacked: { flex: 0, width: '100%' },
  changeLocBtnStacked: { alignSelf: 'flex-start', maxWidth: '100%' },
  cardHeaderRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
  },
  cardSectionLabel: {
    fontSize: 10,
    fontWeight: '800',
    color: '#D4AF37',
    letterSpacing: 0.5,
    marginBottom: 4,
  },
  cardDivider: {
    height: 1,
    backgroundColor: '#F1F5F9',
    marginVertical: 14,
  },
  cardTitle: {
    fontSize: 16,
    fontWeight: '800',
    color: '#0F172A',
  },
  cardSubtitle: {
    fontSize: 12,
    color: '#64748B',
    marginTop: 2,
  },
  changeLocBtn: {
    backgroundColor: '#FAF5FF',
    paddingHorizontal: 10,
    paddingVertical: 6,
    borderRadius: 8,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  changeLocBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#240046',
  },
  usageGrid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 8,
    marginTop: 12,
  },
  advancedDrawerToggle: {
    marginTop: 14,
    paddingVertical: 6,
    alignItems: 'center',
  },
  advancedDrawerText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#64748B',
  },
  advancedDrawerContent: {
    backgroundColor: '#FAF5FF',
    borderRadius: 10,
    padding: 12,
    marginTop: 6,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  coordInputsRow: {
    flexDirection: 'row',
    gap: 10,
  },
  inputMiniLabel: {
    fontSize: 10,
    fontWeight: '700',
    color: '#64748B',
    marginBottom: 4,
  },
  coordTextInput: {
    backgroundColor: '#FFFFFF',
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    paddingHorizontal: 8,
    paddingVertical: 6,
    fontSize: 12,
    color: '#0F172A',
  },
  applyCoordBtn: {
    backgroundColor: '#240046',
    borderRadius: 8,
    paddingVertical: 8,
    alignItems: 'center',
    marginTop: 10,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  applyCoordBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#FFFFFF',
  },
  primaryActionBtn: {
    backgroundColor: '#240046',
    borderRadius: 8,
    paddingVertical: 14,
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: 1,
    borderColor: '#240046',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 3 },
    shadowOpacity: 0.08,
    shadowRadius: 6,
    elevation: 3,
  },
  primaryActionBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
    letterSpacing: 0.3,
  },
  secondaryActionBtn: {
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    paddingVertical: 13,
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: 1.5,
    borderColor: '#E9D5FF',
  },
  secondaryActionBtnText: {
    color: '#240046',
    fontSize: 14,
    fontWeight: '600',
  },
  exportPdfBtn: {
    backgroundColor: '#240046',
    borderRadius: 8,
    paddingVertical: 14,
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: 1,
    borderColor: '#D4AF37',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0,
    shadowRadius: 4,
    elevation: 3,
  },
  exportPdfBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
    letterSpacing: 0.3,
  },
  loadingCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    padding: 28,
    alignItems: 'center',
    borderWidth: 1,
    borderColor: '#E9D5FF',
    gap: 8,
  },
  loadingCardTitle: {
    fontSize: 16,
    fontWeight: '800',
    color: '#0F172A',
    marginTop: 8,
  },
  valuationHeroCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 8,
    padding: 20,
    borderWidth: 1.5,
    borderColor: '#D4AF37',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 4 },
    shadowOpacity: 0.12,
    shadowRadius: 10,
    elevation: 4,
  },
  valTag: {
    fontSize: 11,
    fontWeight: '700',
    color: '#B45309',
    textTransform: 'uppercase',
    letterSpacing: 0.4,
  },
  valLocalityTitle: {
    fontSize: 16,
    fontWeight: '800',
    color: '#0F172A',
    marginTop: 2,
  },
  estimatedRangeBanner: {
    backgroundColor: '#FAF5FF',
    borderRadius: 10,
    paddingVertical: 9,
    paddingHorizontal: 12,
    marginTop: 14,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
  },
  estimatedRangeLabel: {
    fontSize: 11,
    fontWeight: '700',
    color: '#7E22CE',
    textTransform: 'uppercase',
    letterSpacing: 0.4,
  },
  estimatedRangeVal: {
    fontSize: 13,
    fontWeight: '800',
    color: '#240046',
  },
  rangesGrid: {
    gap: 8,
    backgroundColor: '#F8FAFC',
    borderRadius: 12,
    padding: 12,
    borderWidth: 1,
    borderColor: '#E2E8F0',
  },
  rangeBox: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
  },
  rangeBoxLabel: {
    fontSize: 11,
    color: '#64748B',
  },
  rangeBoxVal: {
    fontSize: 12,
    fontWeight: '700',
    color: '#0F172A',
  },
  guidelineMutedBanner: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: 10,
    backgroundColor: '#F8FAFC',
    borderRadius: 10,
    padding: 12,
    borderWidth: 1,
    borderColor: '#E2E8F0',
  },
  guidelineMutedTitle: {
    fontSize: 12,
    fontWeight: '700',
    color: '#334155',
    marginBottom: 2,
  },
  guidelineMutedText: {
    fontSize: 12,
    lineHeight: 17,
    color: '#64748B',
  },
  verifiedPill: {
    backgroundColor: '#FEF3C7',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#FDE68A',
  },
  verifiedPillText: {
    fontSize: 10,
    fontWeight: '800',
    color: '#92400E',
    letterSpacing: 0.4,
  },
  livePill: {
    backgroundColor: '#F3E8FF',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#DDD6FE',
  },
  livePillText: {
    fontSize: 10,
    fontWeight: '800',
    color: '#5B21B6',
    letterSpacing: 0.4,
  },
  insufficientDataCard: { backgroundColor: '#FFFFFF', borderRadius: 12, padding: 20, borderWidth: 1, borderColor: '#E5E2E9', borderLeftWidth: 3, borderLeftColor: '#D4AF37', shadowColor: '#240046', shadowOffset: { width: 0, height: 2 }, shadowOpacity: 0.05, shadowRadius: 6, elevation: 2 },
  unavailableBadgeRow: { flexDirection: 'row', alignItems: 'center', gap: 6, marginBottom: 6 },
  unavailableTitle: { fontSize: 18, lineHeight: 24, fontWeight: '800', color: '#17121F', marginBottom: 8 },
  locationMetaPill: { flexDirection: 'row', alignItems: 'center', gap: 6, backgroundColor: '#FAF5FF', paddingHorizontal: 10, paddingVertical: 6, borderRadius: 8, borderWidth: 1, borderColor: '#E9D5FF', alignSelf: 'flex-start', marginBottom: 12 },
  locationMetaText: { fontSize: 12, fontWeight: '600', color: '#3C096C' },
  unavailableDescription: { fontSize: 13, lineHeight: 20, color: '#475569', marginBottom: 16 },
  unavailableActionsRow: { flexDirection: 'row', flexWrap: 'wrap', gap: 10 },

  nearbySectionCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 14,
    padding: 18,
    borderWidth: 1,
    borderColor: '#E8E2EC',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.04,
    shadowRadius: 8,
    elevation: 2,
    marginTop: 6,
  },
  nearbySectionHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    flexWrap: 'wrap',
    gap: 8,
    marginBottom: 6,
  },
  nearbySectionTitle: {
    fontSize: 15,
    fontWeight: '800',
    color: '#240046',
    letterSpacing: -0.2,
  },
  advertisedBadge: {
    backgroundColor: '#FEF3C7',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#FDE68A',
  },
  advertisedBadgeText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#B45309',
    textTransform: 'uppercase',
    letterSpacing: 0.4,
  },
  nearbyNoticeText: {
    fontSize: 12,
    lineHeight: 18,
    color: '#64748B',
    marginBottom: 14,
  },
  nearbyListingsGrid: {
    gap: 12,
  },
  nearbyListingCard: {
    backgroundColor: '#FAF8F5',
    borderRadius: 10,
    padding: 14,
    borderWidth: 1,
    borderColor: '#E8E2EC',
  },
  nearbyListingTopRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    gap: 8,
    marginBottom: 4,
  },
  nearbyListingTitle: {
    fontSize: 14,
    fontWeight: '700',
    color: '#17121F',
    flex: 1,
  },
  nearbyUsageBadge: {
    backgroundColor: '#EDE9FE',
    paddingHorizontal: 6,
    paddingVertical: 2,
    borderRadius: 4,
  },
  nearbyUsageBadgeText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#5B21B6',
  },
  nearbyListingLocality: {
    fontSize: 12,
    color: '#64748B',
    marginBottom: 10,
  },
  nearbyMetricsRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-end',
    paddingTop: 8,
    borderTopWidth: 1,
    borderTopColor: '#E2E8F0',
  },
  nearbyMetricLabel: {
    fontSize: 9,
    fontWeight: '800',
    color: '#64748B',
    letterSpacing: 0.5,
    marginBottom: 2,
  },
  nearbyMetricValue: {
    fontSize: 12,
    fontWeight: '700',
    color: '#17121F',
  },
  nearbyPriceHighlight: {
    fontSize: 13,
    fontWeight: '800',
    color: '#B45309',
  },
  nearbyCardFooter: {
    marginTop: 8,
    alignItems: 'flex-end',
  },
  viewDetailsText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#5A189A',
  },
  nearbyEmptyBox: {
    padding: 20,
    alignItems: 'center',
    backgroundColor: '#F8FAFC',
    borderRadius: 10,
    borderWidth: 1,
    borderColor: '#E2E8F0',
    gap: 8,
  },
  nearbyEmptyText: {
    fontSize: 12,
    lineHeight: 18,
    color: '#64748B',
    textAlign: 'center',
  },
  browseAllBtn: {
    backgroundColor: '#240046',
    borderRadius: 8,
    paddingHorizontal: 14,
    paddingVertical: 8,
    marginTop: 6,
  },
  browseAllBtnText: {
    fontSize: 12,
    fontWeight: '600',
    color: '#FFFFFF',
  },
  skeletonCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 16,
    padding: 18,
    borderWidth: 1,
    borderColor: P.border,
  },
  skeletonBar: {
    backgroundColor: '#EDEBF0',
    borderRadius: 8,
  },
  unavailableCategoryCard: {
    backgroundColor: '#F8FAFC',
    borderRadius: 12,
    padding: 12,
    borderWidth: 1,
    borderColor: '#E2E8F0',
    gap: 4,
  },
  unavailableCategoryTitle: {
    fontSize: 14,
    fontWeight: '700',
    color: P.text,
  },
  unavailableCategoryBadge: {
    fontSize: 11,
    fontWeight: '700',
    color: '#64748B',
    backgroundColor: '#E2E8F0',
    paddingHorizontal: 8,
    paddingVertical: 2,
    borderRadius: 6,
  },
  calculatorCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 16,
    padding: 16,
    borderWidth: 1,
    borderColor: P.border,
    gap: 10,
  },
  calcChip: {
    paddingHorizontal: 12,
    paddingVertical: 7,
    borderRadius: 999,
    borderWidth: 1,
    borderColor: P.border,
    backgroundColor: '#F8FAFC',
  },
  calcChipSelected: {
    backgroundColor: P.violet,
    borderColor: P.violet,
  },
  calcChipText: {
    fontSize: 12,
    fontWeight: '600',
    color: P.text,
  },
  calcChipTextSelected: {
    color: '#FFFFFF',
  },
  calcPresetGrid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 8,
  },
  calcPresetBtn: {
    paddingHorizontal: 10,
    paddingVertical: 6,
    borderRadius: 8,
    borderWidth: 1,
    borderColor: P.border,
    backgroundColor: '#FFFFFF',
  },
  calcPresetBtnSelected: {
    backgroundColor: P.lavender,
    borderColor: P.purple,
  },
  calcPresetText: {
    fontSize: 12,
    fontWeight: '600',
    color: P.text,
  },
  calcPresetTextSelected: {
    color: P.violet,
    fontWeight: '700',
  },
  sourceItemRow: {
    padding: 10,
    borderRadius: 10,
    backgroundColor: '#F8FAFC',
    borderWidth: 1,
    borderColor: '#E2E8F0',
    gap: 3,
  },
  disclaimerText: {
    fontSize: 11,
    lineHeight: 16,
    color: '#64748B',
    fontStyle: 'italic',
    marginTop: 4,
  },
}, {
  card: ScreenUI.card, cardHeaderRow: { flexWrap: 'wrap', gap: 14 }, cardTitle: { color: P.text, fontSize: 20, lineHeight: 28 }, cardSubtitle: { ...ScreenUI.subtitle, marginTop: 5 }, cardSectionLabel: { ...ScreenUI.section, marginBottom: 4 }, cardDivider: { backgroundColor: P.border, marginVertical: 22 },
  stepTabsRow: ScreenUI.segments,
  changeLocBtn: ScreenUI.secondary, changeLocBtnText: ScreenUI.secondaryText,
  advancedDrawerToggle: { minHeight: 46, paddingVertical: 12, borderColor: P.border }, advancedDrawerText: { color: P.purple, fontSize: 13 }, advancedDrawerContent: { backgroundColor: P.lavender, borderRadius: 14, padding: 14 }, coordInputsRow: { flexWrap: 'wrap', gap: 12 }, coordTextInput: ScreenUI.input, applyCoordBtn: ScreenUI.secondary, applyCoordBtnText: ScreenUI.secondaryText,
  primaryActionBtn: ScreenUI.primary, primaryActionBtnText: ScreenUI.primaryText, secondaryActionBtn: ScreenUI.secondary, secondaryActionBtnText: ScreenUI.secondaryText,
  valuationHeroCard: { ...ScreenUI.card, borderTopWidth: 2, borderTopColor: P.gold }, valLocalityTitle: { color: P.text, fontSize: 20 }, estimatedRangeBanner: { flexWrap: 'wrap', gap: 12, borderRadius: 14, backgroundColor: P.lavender, borderColor: P.border }, insufficientDataCard: { ...ScreenUI.card, borderLeftWidth: 2, borderLeftColor: P.gold }, loadingCard: ScreenUI.card,
});

