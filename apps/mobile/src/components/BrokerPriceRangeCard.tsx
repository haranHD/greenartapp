import { AppText as Text } from './AppText';
import React, { useEffect, useState } from 'react';
import { View, TouchableOpacity, ActivityIndicator, StyleSheet, useWindowDimensions } from 'react-native';
import { MarketPriceRange, mobileApi } from '../services/api';
import { authService } from '../services/auth';
import Feather from '@expo/vector-icons/Feather';
import { ScreenEntrance } from './ScreenEntrance';
import { Premium as P } from '../theme/premium';
import { convertCentToAcreRate, formatRateForUnit } from '../utils/formatters';

export function cleanAddress(str?: string | null): string {
  if (!str) return '';
  const parts = str.split(',').map(p => p.trim()).filter(Boolean);
  const seen = new Set<string>();
  const unique: string[] = [];
  for (const part of parts) {
    const lower = part.toLowerCase();
    if (/^\d{6}$/.test(part) || lower === 'india' || lower === 'selected pin location' || lower === 'taluk' || lower === 'sublocality') continue;
    if (!seen.has(lower)) {
      seen.add(lower);
      unique.push(part);
    }
  }
  return unique.join(', ');
}

function PriceHero({
  low,
  high,
  location,
  explanation,
  label,
  displayUnit,
  onSelectUnit,
}: {
  low: number;
  high: number;
  location: string;
  explanation: string;
  label: string;
  displayUnit: 'Cent' | 'SqFt' | 'Acre';
  onSelectUnit?: (unit: 'Cent' | 'SqFt' | 'Acre') => void;
}) {
  const { width, fontScale } = useWindowDimensions();
  const isSmall = width < 350;
  const compact = isSmall || width / fontScale < 375;
  const rateFontSize = isSmall ? 20 : compact ? 22 : 26;
  const rateLineHeight = isSmall ? 28 : compact ? 30 : 36;
  const unitLabel = displayUnit === 'Cent' ? 'cent' : displayUnit === 'SqFt' ? 'sq\u00a0ft' : 'acre';

  return (
    <ScreenEntrance>
      <View style={[styles.hero, compact && { padding: 16 }]}>
        <View pointerEvents="none" accessible={false} style={styles.art}>
          <View style={styles.halo} />
          <View style={[styles.building, { right: 18, height: 55 }]} />
          <View style={[styles.building, { right: 43, height: 80 }]} />
          <View style={[styles.building, { right: 68, height: 43 }]} />
          <View style={styles.goldCurve} />
        </View>

        <View style={styles.heroHeaderRow}>
          <Text style={styles.heroEyebrow}>{label}</Text>
          {onSelectUnit && (
            <View style={styles.unitToggleContainer}>
              {(['Cent', 'SqFt', 'Acre'] as const).map((unit) => {
                const isSelected = displayUnit === unit;
                const label = unit === 'Cent' ? 'Cent' : unit === 'SqFt' ? 'Sq.Ft' : 'Acre';
                return (
                  <TouchableOpacity
                    key={unit}
                    accessibilityRole="button"
                    accessibilityLabel={`View price per ${label}`}
                    accessibilityState={{ selected: isSelected }}
                    onPress={() => onSelectUnit(unit)}
                    style={[styles.unitToggleBtn, isSelected && styles.unitToggleBtnActive]}
                    activeOpacity={0.7}
                    hitSlop={{ top: 6, bottom: 6, left: 4, right: 4 }}
                  >
                    <Text style={[styles.unitToggleText, isSelected && styles.unitToggleTextActive]}>
                      {label}
                    </Text>
                  </TouchableOpacity>
                );
              })}
            </View>
          )}
        </View>

        <Text
          numberOfLines={1}
          adjustsFontSizeToFit
          minimumFontScale={0.7}
          style={[styles.heroRate, { fontSize: rateFontSize, lineHeight: rateLineHeight }]}
        >
          {formatRateForUnit(low, displayUnit)}{high !== low ? ` – ${formatRateForUnit(high, displayUnit)}` : ''}
          <Text style={styles.heroUnit}>{' /\u00a0'}{unitLabel}</Text>
        </Text>

        <View style={styles.heroLocationRow}>
          <Feather name="map-pin" size={17} color={P.champagne} />
          <Text style={styles.heroLocation}>{location}</Text>
        </View>

        <View style={styles.heroDivider} />
        <Text style={styles.heroBody}>{explanation}</Text>
      </View>
    </ScreenEntrance>
  );
}

export function BrokerPriceRangeCard({
  latitude,
  longitude,
  landUsage,
  roadAccess,
  locality,
  district,
  displayUnit,
  onSelectUnit,
  area,
  areaUnit,
}: {
  latitude: number;
  longitude: number;
  landUsage: number;
  roadAccess: string;
  locality?: string;
  district?: string;
  displayUnit: 'Cent' | 'SqFt' | 'Acre';
  onSelectUnit?: (unit: 'Cent' | 'SqFt' | 'Acre') => void;
  area?: number;
  areaUnit?: string;
}) {
  const [internalUnit, setInternalUnit] = useState<'Cent' | 'SqFt' | 'Acre'>(displayUnit);
  const [range, setRange] = useState<MarketPriceRange | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(false);
  const [retry, setRetry] = useState(0);
  const [researching, setResearching] = useState(false);
  const [researchMessage, setResearchMessage] = useState('');

  async function researchPrices() {
    const token = authService.getAccessToken();
    if (!token || !area || researching) return;
    // This UUID identifies a request for deduplication. It does not authorize it.
    const requestId = 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, digit => {
      const sample = Math.floor(Math.random() * 16);
      return (digit === 'x' ? sample : (sample & 3) | 8).toString(16);
    });
    setResearching(true);
    setResearchMessage('');
    try {
      const result = await mobileApi.generatePriceResearch({
        requestId, latitude, longitude, locality: locality ?? "", district: district ?? "", landUsage, roadAccess: roadAccess || 'Unknown', area, areaUnit,
      }, token);
      setRange(result.range);
      setResearchMessage(result.message);
    } catch (error) {
      setResearchMessage(error instanceof Error ? error.message : 'Source research is temporarily unavailable.');
    } finally {
      setResearching(false);
    }
  }

  useEffect(() => {
    setInternalUnit(displayUnit);
  }, [displayUnit]);

  const activeUnit = onSelectUnit ? displayUnit : internalUnit;
  const handleSelectUnit = (u: 'Cent' | 'SqFt' | 'Acre') => {
    setInternalUnit(u);
    onSelectUnit?.(u);
  };

  useEffect(() => {
    const controller = new AbortController(); let current = true;
    setRange(null); setLoading(true); setError(false);
    mobileApi.getMarketPriceRange(latitude, longitude, landUsage, roadAccess, controller.signal, area, areaUnit)
      .then(result => { if (current) setRange(result.range); })
      .catch(() => { if (current) setError(true); })
      .finally(() => { if (current) setLoading(false); });
    return () => { current = false; controller.abort(); };
  }, [latitude, longitude, landUsage, roadAccess, area, areaUnit, retry]);

  if (loading) return <View style={styles.card}><ActivityIndicator color="#290444" /><Text style={styles.body}>Checking available pricing…</Text></View>;
  if (error) return <View style={styles.card}><Text style={styles.body}>Pricing is temporarily unavailable.</Text><TouchableOpacity accessibilityRole="button" onPress={() => setRetry(x => x + 1)} style={styles.retryButton}><Text style={styles.retry}>Retry pricing</Text></TouchableOpacity></View>;
  if (!range) return (
    <View style={styles.empty}>
      <Text style={styles.location}>Price unavailable</Text>
      <Text style={styles.body}>Live market price unavailable for this location. We couldn't verify sufficient current market evidence.</Text>
      {Boolean(area) && (
        <TouchableOpacity accessibilityRole="button" disabled={researching} onPress={() => void researchPrices()} style={styles.retryButton}>
          <Text style={styles.retry}>{researching ? 'Checking authorized sources…' : 'Check current asking prices'}</Text>
        </TouchableOpacity>
      )}
      {Boolean(researchMessage) && <Text style={styles.body}>{researchMessage}</Text>}
    </View>
  );

  const lowAcre = convertCentToAcreRate(range.lowPerCent);
  const highAcre = convertCentToAcreRate(range.highPerCent);
  const low = activeUnit === 'Cent' ? range.lowPerCent : activeUnit === 'SqFt' ? range.lowPerSqFt : lowAcre;
  const high = activeUnit === 'Cent' ? range.highPerCent : activeUnit === 'SqFt' ? range.highPerSqFt : highAcre;
  const locationStr = cleanAddress(`${range.locality}, ${range.district}`);

  return (
    <>
      <PriceHero
        label={range.label}
        low={low}
        high={high}
        location={locationStr}
        displayUnit={activeUnit}
        onSelectUnit={handleSelectUnit}
        explanation={range.basis === 'AiSuggested' && range.sourceCount === 1
          ? 'One advertised asking-price observation. A market average cannot be established.'
          : range.basis === 'AiSuggested' && range.sourceCount === 2
            ? 'Two advertised asking-price observations. This observed range has limited evidence.'
            : range.notice}
      />
      <Text style={styles.body}>Coverage within {range.coverageRadiusMeters} m of the researched location.</Text>
      {range.observations?.map(observation => (
        <View key={observation.sourceUrl} style={styles.empty}>
          <Text style={styles.location}>{formatRateForUnit(observation.ratePerCent)} / cent · Advertised asking price</Text>
          <Text style={styles.body}>{observation.sourceName} · {observation.observationDate.slice(0, 10)} · {observation.locality}</Text>
          <Text style={styles.body}>{observation.sourceUrl}</Text>
          <Text style={styles.body}>{formatRateForUnit(observation.originalPrice)} for {observation.area} {observation.areaUnit}</Text>
        </View>
      ))}
    </>
  );
}

const styles = StyleSheet.create({
  hero: { padding: 22, gap: 13, backgroundColor: P.violet, borderColor: P.richViolet, borderWidth: 1, borderRadius: 24, overflow: 'hidden', shadowColor: P.violet, shadowOpacity: .16, shadowRadius: 16, shadowOffset: { width: 0, height: 7 }, elevation: 4 },
  heroHeaderRow: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 8 },
  heroEyebrow: { color: P.champagne, fontSize: 10, lineHeight: 17, letterSpacing: 1.1, fontWeight: '600' },
  unitToggleContainer: { flexDirection: 'row', alignItems: 'center', backgroundColor: 'rgba(255, 255, 255, 0.12)', borderRadius: 20, padding: 2, borderWidth: 1, borderColor: 'rgba(255, 255, 255, 0.18)' },
  unitToggleBtn: { paddingVertical: 4, paddingHorizontal: 10, borderRadius: 16, justifyContent: 'center', alignItems: 'center' },
  unitToggleBtnActive: { backgroundColor: P.champagne, shadowColor: '#000', shadowOffset: { width: 0, height: 1 }, shadowOpacity: 0.2, shadowRadius: 2, elevation: 2 },
  unitToggleText: { fontSize: 11, lineHeight: 15, fontWeight: '600', color: 'rgba(255, 255, 255, 0.75)' },
  unitToggleTextActive: { color: P.violet, fontWeight: '700' },
  heroRate: { fontSize: 32, lineHeight: 45, color: P.surface, fontWeight: '700', flexShrink: 1 }, heroUnit: { fontSize: 13, fontWeight: '500', color: '#E9E2F0' },
  heroLocationRow: { flexDirection: 'row', alignItems: 'flex-start', gap: 8 }, heroLocation: { flex: 1, color: P.surface, fontSize: 14, lineHeight: 23, fontWeight: '600' },
  heroDivider: { height: 1, backgroundColor: 'rgba(233,226,240,.20)' }, heroBody: { color: '#E9E2F0', fontSize: 12, lineHeight: 21, paddingRight: 22 },
  art: { position: 'absolute', bottom: 0, right: 0, width: 160, height: 130, opacity: .18 }, halo: { position: 'absolute', width: 230, height: 230, borderRadius: 115, right: -110, bottom: -90, backgroundColor: P.purple },
  building: { position: 'absolute', width: 22, bottom: 10, borderWidth: 1, borderColor: P.champagne, borderTopWidth: 3 }, goldCurve: { position: 'absolute', width: 250, height: 90, borderRadius: 125, borderWidth: 2, borderColor: P.gold, right: -50, bottom: -65, transform: [{ rotate: '-12deg' }] },
  card: { padding: 20, backgroundColor: '#FFFFFF', borderColor: '#DED0EE', borderWidth: 1, borderRadius: 16, marginBottom: 16, gap: 8 },
  empty: { gap: 7, padding: 14, borderRadius: 12, backgroundColor: '#F0F2F7', marginBottom: 16 },
  eyebrow: { fontSize: 10, letterSpacing: .8, fontWeight: '800', color: '#604074' },
  rate: { fontSize: 25, lineHeight: 34, fontWeight: '800', fontVariant: ['tabular-nums'], color: '#290444' },
  unit: { fontSize: 13, fontWeight: '500' },
  location: { fontSize: 14, fontWeight: '700', color: '#382646' },
  body: { fontSize: 13, lineHeight: 20, color: '#61566C' },
  retryButton: { minHeight: 44, justifyContent: 'center', alignSelf: 'flex-start' },
  retry: { color: '#290444', fontSize: 14, fontWeight: '600', paddingVertical: 8 },
});
