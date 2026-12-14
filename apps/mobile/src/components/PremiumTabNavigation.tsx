import MaterialCommunityIcons from '@expo/vector-icons/MaterialCommunityIcons';
import React, { useEffect, useRef, useState } from 'react';
import type { ComponentProps, KeyboardEvent } from 'react';
import { Animated, Easing, Platform, Pressable, ScrollView, StyleSheet, useWindowDimensions, View } from 'react-native';
import { useReducedMotion } from '../hooks/useReducedMotion';
import { containsTamil, fontForWeight } from '../theme/typography';

export const premiumTabScreenBackground = '#F8F7FB';

const violet = '#240046';
const gold = '#C9A34E';
const inactiveIcon = '#94889F';
const inactiveText = '#756781';
const divider = '#F0EDF3';
const gap = 8;
const duration = 220;

interface TabItem<Id extends string> {
  id: Id;
  label: string;
  icon: ComponentProps<typeof MaterialCommunityIcons>['name'];
  count?: number;
  disabled?: boolean;
}

interface NavigationProps<Id extends string> {
  items: readonly TabItem<Id>[];
  activeTab: Id;
  onTabChange: (id: Id) => void;
  accessibilityLabel: string;
  segmented?: boolean;
}

export function PremiumTabNavigation<Id extends string>({
  items, activeTab, onTabChange, accessibilityLabel, segmented = false,
}: NavigationProps<Id>) {
  const { reduced } = useReducedMotion();
  const { fontScale } = useWindowDimensions();
  const [viewportWidth, setViewportWidth] = useState(0);
  const scrollRef = useRef<ScrollView>(null);
  const tabRefs = useRef<Record<string, View | null>>({});
  const indicator = useRef(new Animated.Value(0)).current;
  const previousWidth = useRef(0);
  const activeIndex = items.findIndex(item => item.id === activeTab);
  const scrollable = items.length > 3
    || (viewportWidth > 0 && fontScale > 1.25 && viewportWidth < items.length * 88 * fontScale);
  const tabWidth = scrollable
    ? Math.max(120, Math.round(96 * fontScale))
    : (viewportWidth - (items.length - 1) * gap) / Math.max(items.length, 1);

  useEffect(() => {
    if (viewportWidth === 0 || tabWidth <= 0 || activeIndex < 0) return;

    const offset = activeIndex * (tabWidth + gap);
    const animate = !reduced && previousWidth.current === tabWidth;
    previousWidth.current = tabWidth;
    if (scrollable) {
      scrollRef.current?.scrollTo({ x: Math.max(0, offset - (viewportWidth - tabWidth) / 2), animated: animate });
    }
    if (!animate) {
      indicator.setValue(offset);
      return;
    }

    const animation = Animated.timing(indicator, {
      toValue: offset, duration, easing: Easing.out(Easing.cubic), useNativeDriver: Platform.OS !== 'web',
    });
    animation.start();
    return () => animation.stop();
  }, [activeIndex, indicator, reduced, scrollable, tabWidth, viewportWidth]);

  const handleKeyDown = (event: KeyboardEvent<HTMLElement>, id: Id) => {
    const enabled = items.filter(item => !item.disabled);
    const index = enabled.findIndex(item => item.id === id);
    if (index < 0) return;

    let nextIndex: number;
    switch (event.key) {
      case 'ArrowLeft': nextIndex = (index - 1 + enabled.length) % enabled.length; break;
      case 'ArrowRight': nextIndex = (index + 1) % enabled.length; break;
      case 'Home': nextIndex = 0; break;
      case 'End': nextIndex = enabled.length - 1; break;
      default: return;
    }
    event.preventDefault();
    const next = enabled[nextIndex];
    onTabChange(next.id);
    tabRefs.current[next.id]?.focus();
  };

  if (items.length === 0) return null;

  const focusableId = items.find(item => item.id === activeTab && !item.disabled)?.id
    ?? items.find(item => !item.disabled)?.id;
  const row = (
    <View style={styles.row}>
      {items.map(item => {
        const selected = activeTab === item.id;
        const label = item.count === undefined ? item.label : `${item.label}\u00a0(${item.count})`;
        return (
          <Pressable
            key={item.id}
            ref={view => { tabRefs.current[item.id] = view; }}
            accessibilityRole="tab"
            accessibilityLabel={label.replace('\u00a0', ' ')}
            accessibilityState={{ selected, disabled: item.disabled }}
            disabled={item.disabled}
            onPress={() => onTabChange(item.id)}
            {...(Platform.OS === 'web' ? {
              'aria-selected': selected,
              tabIndex: focusableId === item.id ? 0 : -1,
              onKeyDown: (event: KeyboardEvent<HTMLElement>) => handleKeyDown(event, item.id),
            } as const : {})}
            style={({ pressed }) => [
              styles.tab,
              segmented && styles.segment,
              segmented && selected && styles.activeSegment,
              scrollable ? { width: tabWidth } : styles.equalWidth,
              item.disabled && styles.disabled,
              pressed && styles.pressed,
              pressed && !reduced && styles.pressScale,
            ]}
          >
            <TabLabel label={label} icon={item.icon} selected={selected} reduced={reduced} />
            <View pointerEvents="none" style={styles.rail} />
          </Pressable>
        );
      })}
      {viewportWidth > 0 && tabWidth > 0 && activeIndex >= 0 && (
        <Animated.View
          pointerEvents="none"
          style={[styles.rail, { backgroundColor: gold, right: undefined, width: tabWidth, transform: [{ translateX: indicator }] }]}
        />
      )}
    </View>
  );

  return (
    <View accessibilityRole="tablist" accessibilityLabel={accessibilityLabel} style={[styles.surface, segmented && styles.segmentSurface]}>
      <View onLayout={event => setViewportWidth(event.nativeEvent.layout.width)}>
        {scrollable ? (
          <ScrollView ref={scrollRef} horizontal showsHorizontalScrollIndicator={false} nestedScrollEnabled>
            {row}
          </ScrollView>
        ) : row}
      </View>
    </View>
  );
}

function TabLabel({ label, icon, selected, reduced }: {
  label: string;
  icon: TabItem<string>['icon'];
  selected: boolean;
  reduced: boolean;
}) {
  const progress = useRef(new Animated.Value(selected ? 1 : 0)).current;
  useEffect(() => {
    if (reduced) {
      progress.setValue(selected ? 1 : 0);
      return;
    }
    const animation = Animated.timing(progress, {
      toValue: selected ? 1 : 0, duration, easing: Easing.out(Easing.cubic), useNativeDriver: false,
    });
    animation.start();
    return () => animation.stop();
  }, [progress, reduced, selected]);

  return (
    <View pointerEvents="none" style={styles.labelGroup}>
      <MaterialCommunityIcons
        name={icon}
        size={19}
        accessible={false}
        color={selected ? violet : inactiveIcon}
      />
      <Animated.Text style={[styles.label, {
        color: progress.interpolate({ inputRange: [0, 1], outputRange: [inactiveText, violet] }),
        fontFamily: fontForWeight(selected ? '600' : '400', containsTamil(label)),
      }]}>{label}</Animated.Text>
    </View>
  );
}

const styles = StyleSheet.create({
  surface: {
    backgroundColor: '#FFFFFF',
    borderColor: divider,
    borderWidth: 1,
    borderRadius: 20,
    paddingHorizontal: 10,
    paddingVertical: 9,
  },
  segmentSurface: { borderRadius: 14, paddingHorizontal: 5, paddingVertical: 5 },
  segment: { borderRadius: 10, justifyContent: 'center', paddingBottom: 5, minHeight: 52 },
  activeSegment: { backgroundColor: '#F5F1F8' },
  row: { flexDirection: 'row', gap, position: 'relative' },
  tab: { minWidth: 44, minHeight: 48, position: 'relative', justifyContent: 'flex-start', paddingBottom: 10 },
  equalWidth: { flex: 1 },
  labelGroup: { alignItems: 'center', gap: 4, paddingHorizontal: 2, paddingTop: 2 },
  label: { maxWidth: '100%', fontSize: 12, lineHeight: 17, textAlign: 'center' },
  rail: { height: 3, borderRadius: 2, position: 'absolute', left: 0, right: 0, bottom: 0, backgroundColor: divider },
  disabled: { opacity: 0.52 },
  pressed: { opacity: 0.78 },
  pressScale: { transform: [{ scale: 0.98 }] },
});
