import { useEffect, useRef, useState, type ComponentProps } from 'react';
import { Animated, Keyboard, KeyboardAvoidingView, Modal, Platform, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import Feather from '@expo/vector-icons/Feather';
import MaterialCommunityIcons from '@expo/vector-icons/MaterialCommunityIcons';
import { LandUsageType } from '@greenart/shared-types';
import { AppText as Text, AppTextInput as TextInput } from './AppText';
import { PremiumPressable } from './PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import { containsTamil, fontForWeight } from '../theme/typography';
import { ScreenUI } from '../theme/screenUI';

const palette = {
  violet: '#240046',
  gold: '#C9A34E',
  background: '#F8F7FB',
  surface: '#FFFFFF',
  border: '#E5DFEC',
  muted: '#5C506C',
};

const quickDistricts = ['All', 'Coimbatore', 'Erode', 'Tiruppur', 'Chennai', 'Salem'];
const usageOptions = [
  { value: 'All', label: 'All', icon: 'view-grid-outline' },
  { value: LandUsageType.Residential, label: 'Residential', icon: 'home-outline' },
  { value: LandUsageType.Commercial, label: 'Commercial', icon: 'office-building-outline' },
  { value: LandUsageType.AgriculturalWet, label: 'Agricultural', icon: 'sprout-outline' },
] as const;

interface FilterChoiceProps {
  label: string;
  group: 'District' | 'Land usage';
  selected: boolean;
  reduced: boolean;
  icon?: ComponentProps<typeof MaterialCommunityIcons>['name'];
  onPress: () => void;
}

function FilterChoice({ label, group, selected, reduced, icon, onPress }: FilterChoiceProps) {
  const selection = useRef(new Animated.Value(selected ? 1 : 0)).current;

  useEffect(() => {
    if (reduced) {
      selection.setValue(selected ? 1 : 0);
      return;
    }
    const transition = Animated.timing(selection, {
      toValue: selected ? 1 : 0,
      duration: 200,
      useNativeDriver: false,
    });
    transition.start();
    return () => transition.stop();
  }, [reduced, selected, selection]);

  const backgroundColor = selection.interpolate({ inputRange: [0, 1], outputRange: [palette.surface, palette.violet] });
  const borderColor = selection.interpolate({ inputRange: [0, 1], outputRange: [palette.border, palette.gold] });
  const labelColor = selection.interpolate({ inputRange: [0, 1], outputRange: [palette.muted, palette.surface] });

  if (icon) {
    return (
      <PremiumPressable reducedMotion={reduced} onPress={onPress}
        accessibilityLabel={`${group}: ${label}`} accessibilityState={{ selected }}
        containerStyle={styles.usageCell} style={styles.usageButton}>
        <View style={[styles.usageCard, selected && styles.usageActive]}>
          <MaterialCommunityIcons accessible={false} name={icon} size={24} color={selected ? '#D4AF37' : palette.violet} />
        </View>
        {selected && <View style={styles.usageIndicator} />}
      </PremiumPressable>
    );
  }

  return (
    <PremiumPressable reducedMotion={reduced} onPress={onPress}
      accessibilityLabel={`${group}: ${label}`} accessibilityState={{ selected }}
      style={styles.districtButton}>
      <Animated.View style={[styles.chip, { backgroundColor, borderColor }]}>
        <Animated.Text style={[styles.chipLabel, {
          color: labelColor,
          fontFamily: fontForWeight('500', containsTamil(label)),
        }]}>{label}</Animated.Text>
      </Animated.View>
    </PremiumPressable>
  );
}

interface MarketplaceFiltersProps {
  districts: string[];
  district: string;
  usage: string;
  resultCount: number;
  onDistrictChange: (district: string) => void;
  onUsageChange: (usage: string) => void;
}

export function MarketplaceFilters({ districts, district, usage, resultCount, onDistrictChange, onUsageChange }: MarketplaceFiltersProps) {
  const insets = useSafeAreaInsets();
  const { reduced } = useReducedMotion();
  const [sheetOpen, setSheetOpen] = useState(false);
  const [query, setQuery] = useState('');
  const districtScroll = useRef<ScrollView>(null);
  const districtOffsets = useRef(new Map<string, number>());

  const knownDistricts = new Map(quickDistricts.map(name => [name.toLowerCase(), name]));
  for (const name of districts) {
    const key = name.toLowerCase();
    if (name.trim() && !knownDistricts.has(key)) knownDistricts.set(key, name);
  }
  const chips = quickDistricts.includes(district) ? quickDistricts : ['All', district, ...quickDistricts.slice(1)];
  const allDistricts = [...knownDistricts.values()].slice(1).sort((first, second) => first.localeCompare(second, 'en-IN'));
  const search = query.trim().toLowerCase();
  const matchingDistricts = ['All', ...allDistricts].filter(name => name.toLowerCase().includes(search));
  const usageLabel = usageOptions.find(option => option.value === usage)?.label;

  const closeSheet = () => {
    Keyboard.dismiss();
    setSheetOpen(false);
  };

  const chooseDistrict = (name: string) => {
    onDistrictChange(name);
    closeSheet();
    districtScroll.current?.scrollTo({ x: districtOffsets.current.get(name) ?? 0, animated: !reduced });
  };

  return (
    <View style={styles.filters}>
      <Text accessibilityRole="header" style={styles.heading}>Explore Properties</Text>

      <View>
        <View style={styles.sectionHeader}>
          <Text style={styles.sectionLabel}>District</Text>
          <PremiumPressable reducedMotion={reduced} accessibilityLabel="View all districts"
            accessibilityState={{ expanded: sheetOpen }} style={styles.viewAll}
            onPress={() => { setQuery(''); setSheetOpen(true); }}>
            <Text style={styles.link}>View all</Text>
            <Feather accessible={false} name="chevron-right" size={13} color={palette.violet} />
          </PremiumPressable>
        </View>
        <ScrollView ref={districtScroll} horizontal showsHorizontalScrollIndicator={false}
          keyboardShouldPersistTaps="handled" style={styles.districtScroll} contentContainerStyle={styles.districtRow}>
          {chips.map(name => (
            <View key={name} onLayout={({ nativeEvent }) => districtOffsets.current.set(name, nativeEvent.layout.x)}>
              <FilterChoice label={name} group="District" selected={district === name} reduced={reduced}
                onPress={() => onDistrictChange(name)} />
            </View>
          ))}
        </ScrollView>
      </View>

      <View style={styles.usageSection}>
        <Text style={styles.sectionLabel} numberOfLines={1}>
          Land usage<Text style={styles.usageLabel}>{`  ·  ${usageLabel}`}</Text>
        </Text>
        <ScrollView horizontal={true} showsHorizontalScrollIndicator={false}
          keyboardShouldPersistTaps="handled" contentContainerStyle={styles.usageRow}>
          {usageOptions.map(option => (
            <FilterChoice key={option.value} group="Land usage" label={option.label} icon={option.icon}
              selected={usage === option.value} reduced={reduced} onPress={() => onUsageChange(option.value)} />
          ))}
        </ScrollView>
      </View>

      <View style={styles.results} accessibilityLiveRegion="polite">
        <View style={[styles.indicator, resultCount === 0 && styles.emptyIndicator]} />
        <Text style={styles.resultsText}>
          Showing <Text style={styles.count}>{resultCount.toLocaleString('en-IN')}</Text> available {resultCount === 1 ? 'plot' : 'plots'}
        </Text>
      </View>

      <Modal visible={sheetOpen} transparent animationType={reduced ? 'none' : 'slide'} onRequestClose={closeSheet}>
        <KeyboardAvoidingView style={styles.sheetContainer} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
          <Pressable style={styles.backdrop} onPress={closeSheet} accessible={false} />
          <View accessibilityViewIsModal style={[styles.sheet, { paddingBottom: Math.max(insets.bottom, 16) }]}>
            <View style={styles.sectionHeader}>
              <Text accessibilityRole="header" style={styles.heading}>Select district</Text>
              <PremiumPressable reducedMotion={reduced} accessibilityLabel="Close district selector"
                style={styles.close} onPress={closeSheet}>
                <Feather accessible={false} name="x" size={21} color={palette.violet} />
              </PremiumPressable>
            </View>
            <TextInput accessibilityLabel="Search districts" placeholder="Search districts"
              placeholderTextColor={palette.muted} style={styles.search} value={query} onChangeText={setQuery}
              autoCorrect={false} returnKeyType="search" />
            <ScrollView style={styles.sheetList} keyboardShouldPersistTaps="handled">
              {matchingDistricts.map(name => (
                <PremiumPressable key={name} reducedMotion={reduced} accessibilityLabel={name === 'All' ? 'All districts' : name}
                  accessibilityState={{ selected: district === name }} style={styles.sheetRow} onPress={() => chooseDistrict(name)}>
                  <Text style={[styles.sheetLabel, district === name && styles.count]}>{name === 'All' ? 'All districts' : name}</Text>
                  {district === name && <Feather accessible={false} name="check" size={18} color={palette.violet} />}
                </PremiumPressable>
              ))}
              {matchingDistricts.length === 0 && <Text style={styles.emptySearch}>No districts match your search.</Text>}
            </ScrollView>
          </View>
        </KeyboardAvoidingView>
      </Modal>
    </View>
  );
}

const styles = StyleSheet.create({
  filters: { backgroundColor: palette.background, borderRadius: 20, paddingHorizontal: 12, paddingTop: 12, paddingBottom: 4, gap: 4 },
  heading: { color: palette.violet, fontSize: 18, lineHeight: 25, fontWeight: '700' },
  sectionHeader: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  sectionLabel: { color: palette.violet, fontSize: 13, lineHeight: 19, fontWeight: '500' },
  viewAll: { minHeight: 44, paddingLeft: 10, flexDirection: 'row', alignItems: 'center', gap: 3 },
  link: { color: palette.violet, fontSize: 12, lineHeight: 18 },
  districtScroll: { maxWidth: '100%', flexGrow: 0 },
  districtRow: { gap: 8 },
  districtButton: { minHeight: 48, minWidth: 48, justifyContent: 'center' },
  chip: { minHeight: 38, paddingHorizontal: 12, paddingVertical: 7, borderWidth: 1, borderRadius: 999, alignItems: 'center', justifyContent: 'center' },
  chipLabel: { fontSize: 13, lineHeight: 19 },
  usageSection: { gap: 8, marginTop: 4 },
  usageRow: { flexGrow: 1, flexDirection: 'row', flexWrap: 'nowrap', justifyContent: 'space-between', gap: 12 },
  usageCell: { flexShrink: 0 },
  usageButton: { alignItems: 'center', height: 57, gap: 4 },
  usageCard: { width: 50, height: 50, borderRadius: 12, alignItems: 'center', justifyContent: 'center', backgroundColor: '#F5F1F8' },
  usageActive: { backgroundColor: palette.violet },
  usageIndicator: { width: 14, height: 3, borderRadius: 2, backgroundColor: '#D4AF37' },
  usageLabel: { fontWeight: '700' },
  results: { flexDirection: 'row', alignItems: 'center', gap: 8, borderTopWidth: 1, borderColor: palette.border, marginTop: 12, paddingVertical: 11 },
  indicator: { width: 7, height: 7, borderRadius: 4, backgroundColor: '#539A6C' },
  emptyIndicator: { backgroundColor: '#AAA0B5' },
  resultsText: { flex: 1, color: palette.muted, fontSize: 13, lineHeight: 19 },
  count: { color: palette.violet, fontWeight: '500' },
  sheetContainer: { flex: 1, justifyContent: 'flex-end' },
  backdrop: { position: 'absolute', top: 0, right: 0, bottom: 0, left: 0, backgroundColor: 'rgba(36, 0, 70, 0.24)' },
  sheet: { backgroundColor: palette.surface, padding: 16, borderTopLeftRadius: 24, borderTopRightRadius: 24, maxHeight: '86%', width: '100%', maxWidth: 560, alignSelf: 'center', gap: 8 },
  close: { minHeight: 48, minWidth: 48, alignItems: 'center', justifyContent: 'center' },
  search: { ...ScreenUI.input, borderColor: palette.border },
  sheetList: { flexGrow: 0, flexShrink: 1, minHeight: 0 },
  sheetRow: { minHeight: 48, flexDirection: 'row', alignItems: 'center', gap: 10, borderBottomWidth: StyleSheet.hairlineWidth, borderColor: palette.border },
  sheetLabel: { flex: 1, color: palette.muted, fontSize: 14 },
  emptySearch: { color: palette.muted, fontSize: 13, paddingVertical: 14 },
});
