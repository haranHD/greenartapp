import * as Location from 'expo-location';
import { Platform } from 'react-native';
import type { LocalitySuggestionDto } from './api';

async function canGeocode() {
  return Platform.OS === 'ios' || (Platform.OS === 'android' && (await Location.getForegroundPermissionsAsync()).granted);
}

export async function deviceLocationHint(latitude: number, longitude: number) {
  try {
    if (!await canGeocode()) return null;
    const [address] = await Location.reverseGeocodeAsync({ latitude, longitude });
    if (address?.isoCountryCode !== 'IN') return null;
    const locality = address.district || address.city;
    const district = address.subregion;
    const state = address.region;
    return locality && district && state ? { locality, district, state } : null;
  } catch {
    return null;
  }
}

// Return candidates for explicit selection. Never move a pin on a failed autocomplete.
export async function deviceSuggestions(query: string, signal: AbortSignal): Promise<LocalitySuggestionDto[]> {
  try {
    if (signal.aborted || query.length < 3 || !await canGeocode()) return [];
    const matches = await Location.geocodeAsync(query + ', India');
    const results: LocalitySuggestionDto[] = [];
    for (const { latitude, longitude } of matches.slice(0, 3)) {
      if (signal.aborted) return [];
      const hint = await deviceLocationHint(latitude, longitude);
      if (!hint) continue;
      const placeId = 'device:' + latitude + ',' + longitude;
      const secondaryText = [hint.district, hint.state].join(', ');
      const fullText = hint.locality + ', ' + secondaryText;
      results.push({ placeId, mainText: hint.locality, secondaryText, fullText, types: ['locality'],
        deviceResult: { ...hint, placeId, latitude, longitude, name: hint.locality, country: 'India', formattedAddress: fullText } });
    }
    return results;
  } catch {
    return [];
  }
}
