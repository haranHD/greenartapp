import { AppText as Text, AppTextInput as TextInput } from '../components/AppText';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScreenUI, withScreenStyles } from '../theme/screenUI';
import { ScreenEntrance } from '../components/ScreenEntrance';
import { PremiumChoice } from '../components/PremiumChoice';
import { PremiumPressable } from '../components/PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import React, { useRef } from 'react';
import {
  View,
  ScrollView,
  TouchableOpacity,
  ActivityIndicator,
  useWindowDimensions,
} from 'react-native';
import {
  formatRateForUnit,
} from '../utils/formatters';
import {
  MobileTab,
  EstimateStep,
} from '../types';

import type { LiveMarketValuationResponse } from '../services/api';

export interface ValuationScreenProps {
  bottomInset: number;
  estimateStep: EstimateStep;
  setEstimateStep: (step: EstimateStep) => void;
  activeLocality: string;
  activeDistrict?: string;
  targetLat: number;
  targetLng: number;
  landUsage: number;
  showAdvancedCoords: boolean;
  setShowAdvancedCoords: (s: boolean) => void;
  latInput: string;
  setLatInput: (s: string) => void;
  lngInput: string;
  setLngInput: (s: string) => void;
  handleManualCoordSubmit: () => void;
  executeCalculation: (lat: number, lng: number, usage: number) => void;
  loadingEstimate: boolean;
  estimateError: string | null;
  estimate: LiveMarketValuationResponse | null;
  handleGenerateValuationPdf: (estimate: Extract<LiveMarketValuationResponse, { status: 'Success' }>) => void;
  setActiveTab: (tab: MobileTab) => void;
}

export const ValuationScreen: React.FC<ValuationScreenProps> = ({
  bottomInset,
  estimateStep,
  setEstimateStep,
  activeLocality,
  activeDistrict,
  targetLat,
  targetLng,
  landUsage,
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
}) => {
  const scrollRef = useRef<any>(null);
  const { reduced } = useReducedMotion();
  const { width, fontScale } = useWindowDimensions();
  const isCompact = width < 370;
  const stackLocationHeader = width / fontScale < 640 || activeLocality.length > 32;
  const calculate = () => executeCalculation(targetLat, targetLng, landUsage);
  const price = estimate?.price;
  return (
    <ScrollView ref={scrollRef}
      style={{ flex: 1, backgroundColor: P.background }}
      contentContainerStyle={[styles.scrollBody, isCompact && { paddingHorizontal: 14, paddingTop: 14 }, { paddingBottom: 24 + bottomInset }]}
      showsVerticalScrollIndicator={false}
      keyboardShouldPersistTaps="handled"
      nestedScrollEnabled={true}
    >
      <ScreenEntrance>
        <View style={styles.stepTabsRow}>
          <PremiumChoice variant="segment" label="1. Location" selected={estimateStep === 'selection'} onPress={() => setEstimateStep('selection')} />
          <PremiumChoice variant="segment" label="2. Valuation Result" selected={estimateStep === 'result'} onPress={() => { if (loadingEstimate) setEstimateStep('result'); else calculate(); }} />
        </View>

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
              style={[styles.primaryActionBtn, { marginTop: 16 }]}
              onPress={calculate}
            >
              <Text style={styles.primaryActionBtnText}>Check Market Price</Text>
            </PremiumPressable>
          </View>
        )}

        {estimateStep === 'result' && (
          <>
            {loadingEstimate ? (
              <View style={styles.loadingCard}>
                <ActivityIndicator size="large" color={P.violet} />
                <Text style={styles.loadingCardTitle}>Checking current market prices</Text>
                <Text style={styles.cardSubtitle}>Looking for recent prices near your pin.</Text>
              </View>
            ) : estimate?.status === 'Success' && price ? (
              <>
                <View style={styles.valuationHeroCard}>
                  <Text style={styles.valTag}>INDICATIVE MARKET PRICE</Text>
                  <Text style={styles.valLocalityTitle}>{estimate.locality} · {estimate.district}</Text>
                  <Text style={styles.liveRate}>{formatRateForUnit(price.perCent)} / Cent</Text>
                  <View style={styles.rangesGrid}>
                    <View style={styles.rangeBox}>
                      <Text style={styles.rangeBoxLabel}>Per square foot</Text>
                      <Text style={styles.rangeBoxVal}>{formatRateForUnit(price.perSqFt, 'SqFt')}</Text>
                    </View>
                    <View style={styles.rangeBox}>
                      <Text style={styles.rangeBoxLabel}>Per acre</Text>
                      <Text style={styles.rangeBoxVal}>{formatRateForUnit(price.perAcre, 'Acre')}</Text>
                    </View>
                  </View>
                  {price.lowPerCent != null && price.highPerCent != null && (
                    <View style={styles.estimatedRangeBanner}>
                      <Text style={styles.estimatedRangeLabel}>Observed range per cent</Text>
                      <Text style={styles.estimatedRangeVal}>
                        {formatRateForUnit(price.lowPerCent)} – {formatRateForUnit(price.highPerCent)}
                      </Text>
                    </View>
                  )}
                  {price.comparableLandCategory && <Text style={styles.cardSubtitle}>Nearby comparables · {price.comparableLandCategory.replace(/([a-z])([A-Z])/g, '$1 $2')}</Text>}
                  <Text style={styles.cardSubtitle}>
                    {price.basis === 'VerifiedCompletedSale' ? 'Verified completed sales' : 'Advertised asking prices'} · Latest observation {new Date(price.latestObservationDate).toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'Asia/Kolkata' })}
                  </Text>
                </View>
                <TouchableOpacity style={styles.exportPdfBtn} onPress={() => handleGenerateValuationPdf(estimate)}>
                  <Text style={styles.exportPdfBtnText}>View Valuation Report</Text>
                </TouchableOpacity>
              </>
            ) : (
              <View style={styles.insufficientDataCard}>
                <Text style={styles.cardTitle}>Market price unavailable</Text>
                {estimate?.status === 'NoLiveMarketData' && (
                  <Text style={styles.cardSubtitle}>
                    {[estimate.locality || activeLocality, estimate.district].filter(Boolean).join(' · ')}
                    {' · '}{estimate.targetCoordinates.latitude.toFixed(5)}, {estimate.targetCoordinates.longitude.toFixed(5)}
                  </Text>
                )}
                <Text style={styles.cardSubtitle}>{estimateError || estimate?.message ||
                  "Live market price unavailable for this location. We couldn't verify sufficient current market evidence."}</Text>
                <TouchableOpacity style={styles.primaryActionBtn} onPress={calculate}>
                  <Text style={styles.primaryActionBtnText}>Try Again</Text>
                </TouchableOpacity>
              </View>
            )}
            {!loadingEstimate && (
              <TouchableOpacity style={styles.secondaryActionBtn} onPress={() => setEstimateStep('selection')}>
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
  insufficientDataCard: { backgroundColor: '#FFFFFF', borderRadius: 8, padding: 18, borderWidth: 1, borderColor: '#E5E2E9', borderLeftWidth: 2, borderLeftColor: '#D4AF37' },
}, {
  card: ScreenUI.card, cardHeaderRow: { flexWrap: 'wrap', gap: 14 }, cardTitle: { color: P.text, fontSize: 20, lineHeight: 28 }, cardSubtitle: { ...ScreenUI.subtitle, marginTop: 5 }, cardSectionLabel: { ...ScreenUI.section, marginBottom: 4 }, cardDivider: { backgroundColor: P.border, marginVertical: 22 },
  stepTabsRow: ScreenUI.segments,
  changeLocBtn: ScreenUI.secondary, changeLocBtnText: ScreenUI.secondaryText,
  advancedDrawerToggle: { minHeight: 46, paddingVertical: 12, borderColor: P.border }, advancedDrawerText: { color: P.purple, fontSize: 13 }, advancedDrawerContent: { backgroundColor: P.lavender, borderRadius: 14, padding: 14 }, coordInputsRow: { flexWrap: 'wrap', gap: 12 }, coordTextInput: ScreenUI.input, applyCoordBtn: ScreenUI.secondary, applyCoordBtnText: ScreenUI.secondaryText,
  primaryActionBtn: ScreenUI.primary, primaryActionBtnText: ScreenUI.primaryText, secondaryActionBtn: ScreenUI.secondary, secondaryActionBtnText: ScreenUI.secondaryText,
  valuationHeroCard: { ...ScreenUI.card, borderTopWidth: 2, borderTopColor: P.gold }, valLocalityTitle: { color: P.text, fontSize: 20 }, estimatedRangeBanner: { flexWrap: 'wrap', gap: 12, borderRadius: 14, backgroundColor: P.lavender, borderColor: P.border }, insufficientDataCard: { ...ScreenUI.card, borderLeftWidth: 2, borderLeftColor: P.gold }, loadingCard: ScreenUI.card,
});

