import React, { useState } from 'react';
import * as RN from 'react-native';
import {
  Linking,
  Platform,
  StyleSheet,
  TouchableOpacity,
  View,
} from 'react-native';
import Feather from '@expo/vector-icons/Feather';
import { AppText as Text } from './AppText';
import { AREA_CATEGORY_LABELS, AreaCategory, AreaCategoryResult } from '../services/api';
import {
  computeRangeMarkerPercent,
  extractHostname,
  formatInrCompact,
  formatUnitRateCompact,
  getConfidenceStyle,
} from '../utils/valuationDisplay';

const RNLayoutAnimation = (RN as any).LayoutAnimation;
const RNUIManager = (RN as any).UIManager;

if (Platform.OS === 'android' && RNUIManager?.setLayoutAnimationEnabledExperimental) {
  RNUIManager.setLayoutAnimationEnabledExperimental(true);
}

const VIOLET = '#240046';
const GOLD = '#C9A227';
const BG_NEUTRAL = '#F7F5FA';
const CARD_BG = '#FFFFFF';
const SECONDARY_TEXT = '#74677F';
const BORDER = '#E8E0EF';

const CATEGORY_ICONS: Record<AreaCategory, keyof typeof Feather.glyphMap> = {
  Residential: 'home',
  Commercial: 'briefcase',
  AgriculturalDry: 'sun',
  AgriculturalWet: 'droplet',
  Industrial: 'layers',
};

const CATEGORY_DISPLAY_NAMES: Record<AreaCategory, string> = {
  Residential: 'Residential Land',
  Commercial: 'Commercial Land',
  AgriculturalDry: 'Agricultural Dry Land',
  AgriculturalWet: 'Agricultural Wet Land',
  Industrial: 'Industrial Land',
};

export interface LandValuationCardProps {
  row: AreaCategoryResult;
  synthetic?: boolean;
  reducedMotion?: boolean;
  onGenerateReport?: (category: AreaCategoryResult) => void;
}

export const LandValuationCard: React.FC<LandValuationCardProps> = ({
  row,
  synthetic = false,
  reducedMotion = false,
  onGenerateReport,
}) => {
  const [insightsOpen, setInsightsOpen] = useState(false);

  const scopeLabel = row.localityScope === 'LocalitySpecific' ? 'Local market estimate'
    : row.localityScope === 'NearbyMarket' ? 'Nearby-market estimate'
    : row.localityScope === 'BroaderMarket' ? 'Broader-market reference' : 'Indicative market estimate';
  const counts = [
    row.totalCandidateCount != null ? `${row.totalCandidateCount} candidate(s)` : null,
    row.usableComparablesCount != null ? `${row.usableComparablesCount} usable comparable(s)` : null,
    row.rejectedComparablesCount != null ? `${row.rejectedComparablesCount} rejected` : null,
  ].filter(Boolean).join(' · ');
  const iconName = CATEGORY_ICONS[row.category] ?? 'map-pin';
  const title = CATEGORY_DISPLAY_NAMES[row.category] ?? AREA_CATEGORY_LABELS[row.category] ?? row.category;

  const toggleInsights = () => {
    if (!reducedMotion && Platform.OS !== 'web' && RNLayoutAnimation?.configureNext) {
      RNLayoutAnimation.configureNext(RNLayoutAnimation.Presets.easeInEaseOut);
    }
    setInsightsOpen((prev) => !prev);
  };

  if (row.status !== 'Available' || !row.central) {
    const statusText =
      row.status === 'Queued'
        ? 'Market research queued.'
        : row.status === 'Running'
          ? 'Market research in progress.'
          : 'Insufficient market evidence.';

    return (
      <View style={styles.unavailableCard} accessibilityLabel={`${title} unavailable`}>
        <View style={styles.unavailableHeader}>
          <View style={styles.categoryIdentity}>
            <View style={styles.unavailableIconWrap}>
              <Feather accessible={false} name={iconName} size={15} color={SECONDARY_TEXT} />
            </View>
            <Text style={styles.unavailableTitle}>{title}</Text>
          </View>
          <View style={styles.unavailableBadge}>
            <Text style={styles.unavailableBadgeText}>
              {row.status === 'Queued' || row.status === 'Running' ? row.status : 'Unavailable'}
            </Text>
          </View>
        </View>
        <Text style={styles.unavailableStatus}>{statusText}</Text>
        {!!row.limitation && <Text style={styles.unavailableReason}>{row.limitation}</Text>}
        {!!counts && <Text style={styles.unavailableReason}>{counts}</Text>}
        {row.localityScope === 'BroaderMarket' && <Text style={styles.unavailableReason}>Broader-market evidence</Text>}
        {!!row.confidenceLimitation && row.confidenceLimitation !== row.limitation &&
          <Text style={styles.unavailableReason}>{row.confidenceLimitation}</Text>}
        {row.rejectionReasons?.map((reason, index) =>
          <Text key={index} style={styles.unavailableReason}>{reason}</Text>)}
        {!synthetic && row.sources?.map(source => (
          <TouchableOpacity key={source.url} accessibilityRole="link"
            disabled={!source.url.startsWith('https://')}
            onPress={() => void Linking.openURL(source.url).catch(() => {})}>
            <Text style={styles.sourceTitle}>{source.source}</Text>
          </TouchableOpacity>
        ))}
      </View>
    );
  }

  const central = row.central;
  const low = row.low;
  const high = row.high;
  const hasRange = !!low && !!high;
  const markerPct = computeRangeMarkerPercent(low?.perCent, central.perCent, high?.perCent);
  const conf = getConfidenceStyle(row.reliability);
  const hasInsights = !!row.limitation || (row.sources?.length ?? 0) > 0;
  const disclaimer = row.evidenceType === 'VerifiedTransaction'
    ? 'Based on verified transaction evidence.'
    : row.evidenceType === 'MixedVerifiedAndAsking'
      ? 'Based on transaction evidence and advertised asking prices.'
      : 'Based on advertised asking prices, not confirmed sale transactions.';

  const sqFtText = hasRange
    ? `${formatUnitRateCompact(low.perSqFt, 'SqFt')} – ${formatUnitRateCompact(high.perSqFt, 'SqFt')}`
    : formatUnitRateCompact(central.perSqFt, 'SqFt');
  const acreText = hasRange
    ? `${formatUnitRateCompact(low.perAcre, 'Acre')} – ${formatUnitRateCompact(high.perAcre, 'Acre')}`
    : formatUnitRateCompact(central.perAcre, 'Acre');

  return (
    <View style={styles.card}>
      {/* Header */}
      <View style={styles.headerRow}>
        <View style={styles.categoryIdentity}>
          <View style={styles.iconBadge}>
            <Feather accessible={false} name={iconName} size={16} color={VIOLET} />
          </View>
          <View style={{ flex: 1, minWidth: 0 }}>
            <Text style={styles.categoryName} numberOfLines={1}>
              {title}
            </Text>
            <Text style={styles.categorySub}>
              {synthetic ? 'Development fixture estimate' : scopeLabel}
            </Text>
          </View>
        </View>
        {conf && (
          <View style={[styles.confPill, { backgroundColor: conf.bgColor, borderColor: conf.borderColor }]}>
            <View style={[styles.confDot, { backgroundColor: conf.dotColor }]} />
            <Text style={[styles.confText, { color: conf.textColor }]}>{conf.label}</Text>
          </View>
        )}
      </View>

      {/* Central Estimate Hero */}
      <View style={styles.heroPanel}>
        <View style={styles.heroTopRow}>
          <View style={styles.heroGoldAccent} />
          <Text style={styles.heroEyebrow}>{row.localityScope === 'BroaderMarket' ? 'REGIONAL REFERENCE' : 'CENTRAL ESTIMATE'}</Text>
        </View>
        <View style={styles.heroPriceRow}>
          <Text
            style={styles.heroPrice}
            numberOfLines={1}
            adjustsFontSizeToFit
            minimumFontScale={0.75}
          >
            {formatInrCompact(central.perCent)}
          </Text>
          <Text style={styles.heroUnit}>/ cent</Text>
        </View>
      </View>

      {/* Low & High Side-by-Side */}
      {hasRange && (
        <>
          <View style={styles.lowHighGrid}>
            <View style={styles.boundCard}>
              <Text style={styles.boundLabel}>LOW ESTIMATE</Text>
              <View style={styles.boundPriceRow}>
                <Text
                  style={styles.boundPrice}
                  numberOfLines={1}
                  adjustsFontSizeToFit
                  minimumFontScale={0.78}
                >
                  {formatInrCompact(low.perCent)}
                </Text>
                <Text style={styles.boundUnit}>/ cent</Text>
              </View>
            </View>
            <View style={styles.boundCard}>
              <Text style={styles.boundLabel}>HIGH ESTIMATE</Text>
              <View style={styles.boundPriceRow}>
                <Text
                  style={styles.boundPrice}
                  numberOfLines={1}
                  adjustsFontSizeToFit
                  minimumFontScale={0.78}
                >
                  {formatInrCompact(high.perCent)}
                </Text>
                <Text style={styles.boundUnit}>/ cent</Text>
              </View>
            </View>
          </View>

          {/* Minimal Horizontal Range Indicator */}
          <View style={styles.rangeBlock} accessibilityLabel={`Central estimate positioned between ${formatInrCompact(low.perCent)} and ${formatInrCompact(high.perCent)}`}>
            <View style={styles.rangeTrack}>
              <View style={[styles.rangeFill, { width: `${markerPct}%` }]} />
              <View style={[styles.rangeMarkerOuter, { left: `${markerPct}%` }]}>
                <View style={styles.rangeMarkerInner} />
              </View>
            </View>
            <View style={styles.rangeScaleLabels}>
              <Text style={styles.rangeScaleText}>{formatInrCompact(low.perCent)}</Text>
              <Text style={styles.rangeScaleCenterText}>Central</Text>
              <Text style={styles.rangeScaleText}>{formatInrCompact(high.perCent)}</Text>
            </View>
          </View>
        </>
      )}

      {/* Compact Unit Conversion Summary */}
      <View style={styles.conversionRow}>
        <View style={styles.conversionCell}>
          <Text style={styles.conversionLabel}>PER SQ FT</Text>
          <Text
            style={styles.conversionValue}
            numberOfLines={1}
            adjustsFontSizeToFit
            minimumFontScale={0.8}
          >
            {sqFtText}
          </Text>
        </View>
        <View style={styles.conversionDivider} />
        <View style={styles.conversionCell}>
          <Text style={styles.conversionLabel}>PER ACRE</Text>
          <Text
            style={styles.conversionValue}
            numberOfLines={1}
            adjustsFontSizeToFit
            minimumFontScale={0.8}
          >
            {acreText}
          </Text>
        </View>
      </View>

      {/* Evidence Disclaimer (Always Visible) */}
      <View style={styles.disclaimerRow}>
        <Feather accessible={false} name="info" size={12} color={SECONDARY_TEXT} style={{ marginTop: 2 }} />
        <Text style={styles.disclaimerText}>{disclaimer}</Text>
      </View>

      {/* Collapsible Market Insights & Sources */}
      {hasInsights && (
        <View style={styles.insightsSection}>
          <TouchableOpacity
            style={styles.insightsToggle}
            onPress={toggleInsights}
            activeOpacity={0.75}
            accessibilityRole="button"
            accessibilityState={{ expanded: insightsOpen }}
          >
            <View style={{ flexDirection: 'row', alignItems: 'center', gap: 7 }}>
              <Feather accessible={false} name="file-text" size={14} color={VIOLET} />
              <Text style={styles.insightsToggleText}>
                Market Insights & Sources
                {(row.sources?.length ?? 0) > 0 ? ` (${row.sources!.length})` : ''}
              </Text>
            </View>
            <Feather
              accessible={false}
              name={insightsOpen ? 'chevron-up' : 'chevron-down'}
              size={16}
              color={SECONDARY_TEXT}
            />
          </TouchableOpacity>

          {insightsOpen && (
            <View style={styles.insightsBody}>
              {(typeof row.usableComparablesCount === 'number' || row.localityScope || row.evidenceType || row.confidenceLimitation) && (
                <View style={styles.evidenceBox}>
                  <Text style={styles.evidenceLabel}>COMPARABLE EVIDENCE SUMMARY</Text>
                  <Text style={styles.evidenceText}>
                    {[
                      typeof row.usableComparablesCount === 'number'
                        ? `${row.usableComparablesCount} usable comparable${row.usableComparablesCount === 1 ? '' : 's'}`
                        : null,
                      row.localityScope === 'LocalitySpecific'
                        ? 'Locality-specific'
                        : row.localityScope === 'BroaderMarket'
                          ? 'Broader market reference'
                          : null,
                      row.localityScope === 'NearbyMarket' ? 'Nearby market' : null,
                      row.evidenceType ? row.evidenceType.replace(/([a-z])([A-Z])/g, '$1 $2') : null,
                    ]
                      .filter(Boolean)
                      .join(' · ')}
                  </Text>
                  {!!row.confidenceLimitation && (
                    <Text style={[styles.evidenceText, { marginTop: 4, color: SECONDARY_TEXT }]}>
                      {row.confidenceLimitation}
                    </Text>
                  )}
                </View>
              )}

              {!!row.limitation && (
                <View style={styles.evidenceBox}>
                  <Text style={styles.evidenceLabel}>EVIDENCE & LIMITATIONS</Text>
                  <Text style={styles.evidenceText}>{row.limitation}</Text>
                </View>
              )}

              {!synthetic && (row.sources?.length ?? 0) > 0 && (
                <View style={{ gap: 6 }}>
                  <Text style={styles.evidenceLabel}>SUPPORTING SOURCES</Text>
                  {row.sources!.map((src, idx) => {
                    const host = extractHostname(src.url);
                    const canOpen = !!src.url && src.url.startsWith('https://');
                    return (
                      <TouchableOpacity
                        key={`${src.url}-${idx}`}
                        style={styles.sourceRow}
                        disabled={!canOpen}
                        activeOpacity={0.7}
                        accessibilityRole={canOpen ? 'link' : 'text'}
                        onPress={() => {
                          if (canOpen) {
                            void Linking.openURL(src.url).catch(() => {});
                          }
                        }}
                      >
                        <View style={{ flex: 1, minWidth: 0 }}>
                          <Text style={styles.sourceTitle} numberOfLines={2}>
                            {src.source}
                          </Text>
                          {!!host && <Text style={styles.sourceHost}>{host}</Text>}
                        </View>
                        {canOpen && (
                          <Feather accessible={false} name="external-link" size={14} color={VIOLET} />
                        )}
                      </TouchableOpacity>
                    );
                  })}
                </View>
              )}

              {!synthetic && row.origin !== 'Live' && !!row.researchedUtc && (row.sources?.length ?? 0) > 0 && onGenerateReport && (
                <TouchableOpacity
                  style={styles.reportBtn}
                  onPress={() => onGenerateReport(row)}
                  activeOpacity={0.8}
                >
                  <Text style={styles.reportBtnText}>View Category Report</Text>
                </TouchableOpacity>
              )}
            </View>
          )}
        </View>
      )}
    </View>
  );
};

const styles = StyleSheet.create({
  card: {
    backgroundColor: CARD_BG,
    borderRadius: 18,
    padding: 16,
    borderWidth: 1,
    borderColor: BORDER,
    shadowColor: VIOLET,
    shadowOffset: { width: 0, height: 3 },
    shadowOpacity: 0.06,
    shadowRadius: 10,
    elevation: 2,
    gap: 12,
  },
  headerRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    flexWrap: 'wrap',
    gap: 8,
  },
  categoryIdentity: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 10,
    flex: 1,
    minWidth: 160,
  },
  iconBadge: {
    width: 34,
    height: 34,
    borderRadius: 10,
    backgroundColor: BG_NEUTRAL,
    borderWidth: 1,
    borderColor: BORDER,
    alignItems: 'center',
    justifyContent: 'center',
  },
  categoryName: {
    fontSize: 16,
    fontWeight: '700',
    color: VIOLET,
  },
  categorySub: {
    fontSize: 11,
    color: SECONDARY_TEXT,
    marginTop: 1,
  },
  confPill: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 5,
    paddingHorizontal: 9,
    paddingVertical: 4,
    borderRadius: 999,
    borderWidth: 1,
  },
  confDot: {
    width: 6,
    height: 6,
    borderRadius: 3,
  },
  confText: {
    fontSize: 11,
    fontWeight: '600',
  },
  heroPanel: {
    backgroundColor: VIOLET,
    borderRadius: 14,
    paddingHorizontal: 16,
    paddingVertical: 14,
    borderWidth: 1,
    borderColor: '#3C096C',
  },
  heroTopRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 6,
    marginBottom: 4,
  },
  heroGoldAccent: {
    width: 14,
    height: 2,
    borderRadius: 1,
    backgroundColor: GOLD,
  },
  heroEyebrow: {
    fontSize: 10,
    fontWeight: '700',
    letterSpacing: 0.9,
    color: GOLD,
  },
  heroPriceRow: {
    flexDirection: 'row',
    alignItems: 'baseline',
    gap: 6,
  },
  heroPrice: {
    fontSize: 28,
    lineHeight: 34,
    fontWeight: '800',
    color: '#FFFFFF',
    fontVariant: ['tabular-nums'],
    flexShrink: 1,
  },
  heroUnit: {
    fontSize: 13,
    fontWeight: '600',
    color: '#E8E0EF',
  },
  lowHighGrid: {
    flexDirection: 'row',
    gap: 10,
  },
  boundCard: {
    flex: 1,
    minWidth: 0,
    backgroundColor: BG_NEUTRAL,
    borderRadius: 12,
    paddingHorizontal: 12,
    paddingVertical: 10,
    borderWidth: 1,
    borderColor: BORDER,
  },
  boundLabel: {
    fontSize: 10,
    fontWeight: '700',
    letterSpacing: 0.6,
    color: SECONDARY_TEXT,
    marginBottom: 4,
  },
  boundPriceRow: {
    flexDirection: 'row',
    alignItems: 'baseline',
    gap: 4,
  },
  boundPrice: {
    fontSize: 16,
    fontWeight: '700',
    color: VIOLET,
    fontVariant: ['tabular-nums'],
    flexShrink: 1,
  },
  boundUnit: {
    fontSize: 11,
    color: SECONDARY_TEXT,
    fontWeight: '500',
  },
  rangeBlock: {
    paddingTop: 2,
    gap: 5,
  },
  rangeTrack: {
    height: 6,
    borderRadius: 3,
    backgroundColor: BORDER,
    justifyContent: 'center',
    position: 'relative',
  },
  rangeFill: {
    height: 6,
    borderRadius: 3,
    backgroundColor: GOLD,
    opacity: 0.55,
  },
  rangeMarkerOuter: {
    position: 'absolute',
    width: 14,
    height: 14,
    borderRadius: 7,
    marginLeft: -7,
    backgroundColor: VIOLET,
    borderWidth: 2,
    borderColor: '#FFFFFF',
    alignItems: 'center',
    justifyContent: 'center',
    shadowColor: VIOLET,
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.25,
    shadowRadius: 2,
    elevation: 2,
  },
  rangeMarkerInner: {
    width: 4,
    height: 4,
    borderRadius: 2,
    backgroundColor: GOLD,
  },
  rangeScaleLabels: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
  },
  rangeScaleText: {
    fontSize: 10,
    color: SECONDARY_TEXT,
    fontVariant: ['tabular-nums'],
  },
  rangeScaleCenterText: {
    fontSize: 10,
    fontWeight: '600',
    color: VIOLET,
  },
  conversionRow: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: BG_NEUTRAL,
    borderRadius: 12,
    borderWidth: 1,
    borderColor: BORDER,
    paddingVertical: 10,
    paddingHorizontal: 12,
  },
  conversionCell: {
    flex: 1,
    minWidth: 0,
  },
  conversionDivider: {
    width: 1,
    height: 28,
    backgroundColor: BORDER,
    marginHorizontal: 12,
  },
  conversionLabel: {
    fontSize: 10,
    fontWeight: '700',
    letterSpacing: 0.6,
    color: SECONDARY_TEXT,
    marginBottom: 2,
  },
  conversionValue: {
    fontSize: 13,
    fontWeight: '700',
    color: VIOLET,
    fontVariant: ['tabular-nums'],
  },
  disclaimerRow: {
    flexDirection: 'row',
    alignItems: 'flex-start',
    gap: 6,
  },
  disclaimerText: {
    flex: 1,
    fontSize: 11,
    lineHeight: 16,
    color: SECONDARY_TEXT,
  },
  insightsSection: {
    borderTopWidth: 1,
    borderTopColor: BORDER,
    paddingTop: 10,
  },
  insightsToggle: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingVertical: 4,
  },
  insightsToggleText: {
    fontSize: 13,
    fontWeight: '700',
    color: VIOLET,
  },
  insightsBody: {
    marginTop: 10,
    gap: 10,
  },
  evidenceBox: {
    backgroundColor: BG_NEUTRAL,
    borderRadius: 10,
    padding: 10,
    borderWidth: 1,
    borderColor: BORDER,
    gap: 4,
  },
  evidenceLabel: {
    fontSize: 10,
    fontWeight: '700',
    letterSpacing: 0.6,
    color: SECONDARY_TEXT,
  },
  evidenceText: {
    fontSize: 12,
    lineHeight: 18,
    color: VIOLET,
  },
  sourceRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: 10,
    backgroundColor: BG_NEUTRAL,
    borderRadius: 10,
    paddingHorizontal: 12,
    paddingVertical: 9,
    borderWidth: 1,
    borderColor: BORDER,
  },
  sourceTitle: {
    fontSize: 12,
    fontWeight: '600',
    color: VIOLET,
  },
  sourceHost: {
    fontSize: 11,
    color: SECONDARY_TEXT,
    marginTop: 2,
  },
  reportBtn: {
    alignSelf: 'flex-start',
    paddingHorizontal: 12,
    paddingVertical: 8,
    borderRadius: 10,
    borderWidth: 1,
    borderColor: VIOLET,
  },
  reportBtnText: {
    fontSize: 12,
    fontWeight: '700',
    color: VIOLET,
  },
  unavailableCard: {
    backgroundColor: CARD_BG,
    borderRadius: 16,
    padding: 14,
    borderWidth: 1,
    borderColor: BORDER,
    gap: 5,
  },
  unavailableHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: 8,
  },
  unavailableIconWrap: {
    width: 28,
    height: 28,
    borderRadius: 8,
    backgroundColor: BG_NEUTRAL,
    borderWidth: 1,
    borderColor: BORDER,
    alignItems: 'center',
    justifyContent: 'center',
  },
  unavailableTitle: {
    fontSize: 14,
    fontWeight: '700',
    color: VIOLET,
    flexShrink: 1,
  },
  unavailableBadge: {
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 999,
    backgroundColor: BG_NEUTRAL,
    borderWidth: 1,
    borderColor: BORDER,
  },
  unavailableBadgeText: {
    fontSize: 10,
    fontWeight: '600',
    color: SECONDARY_TEXT,
  },
  unavailableStatus: {
    fontSize: 12,
    fontWeight: '600',
    color: SECONDARY_TEXT,
  },
  unavailableReason: {
    fontSize: 11,
    lineHeight: 16,
    color: SECONDARY_TEXT,
  },
});
