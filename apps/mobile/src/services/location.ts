// Consent-Based Device Location Service for Greenart Properties
// Foreground-only location access for nearby land search.
// Zero background tracking. Zero permanent device location storage.

import { Alert, Linking, Platform } from 'react-native';
import * as Location from 'expo-location';

import { collectGpsFix, type FixResult } from './gpsFix';

class LocationService {
  public async requestForegroundLocation(signal?: AbortSignal): Promise<FixResult> {
    if (Platform.OS === 'web') {
      if (typeof navigator === 'undefined' || !navigator.geolocation) {
        return { success: false, status: 'unavailable', errorMessage: 'Location is unavailable in this browser.' };
      }
      return collectGpsFix(async (sample, fail) => {
        const id = navigator.geolocation.watchPosition(sample, error => {
          if (error.code === error.PERMISSION_DENIED) fail(true);
          // A watch may recover from transient unavailability before the deadline.
        }, { enableHighAccuracy: true, maximumAge: 0, timeout: 15000 });
        return { remove: () => navigator.geolocation.clearWatch(id) };
      }, signal);
    }

    try {
      let perm = await Location.getForegroundPermissionsAsync();
      if (!perm.granted) {
        perm = await Location.requestForegroundPermissionsAsync();
      }

      if (!perm.granted) {
        if (perm.canAskAgain === false) {
          Alert.alert(
            'Location Permission Needed',
            'Please allow Location access in App Settings to pin your live GPS location on the map.',
            [
              { text: 'Cancel', style: 'cancel' },
              { text: 'Open Settings', onPress: () => { void (Linking as any).openSettings?.(); } },
            ]
          );
        }
        return {
          success: false,
          status: 'denied',
          errorMessage: 'Location permission is required to pin your live GPS location.',
        };
      }

      let servicesEnabled = await Location.hasServicesEnabledAsync();
      if (!servicesEnabled && Platform.OS === 'android') {
        try {
          await Location.enableNetworkProviderAsync();
          servicesEnabled = await Location.hasServicesEnabledAsync();
        } catch {
          servicesEnabled = await Location.hasServicesEnabledAsync();
        }
      }

      if (!servicesEnabled) {
        return {
          success: false,
          status: 'unavailable',
          errorMessage: 'Device GPS / Location is turned off. Please turn on Location Services and tap Use My Current Location again.',
        };
      }

      return await collectGpsFix((sample, fail) => Location.watchPositionAsync({
        accuracy: Location.Accuracy.Highest,
        distanceInterval: 0,
        timeInterval: 1000,
      }, sample, () => fail()), signal);
    } catch {
      return {
        success: false,
        status: 'unavailable',
        errorMessage: 'Unable to retrieve GPS location. Please turn on Location Services or search manually.',
      };
    }
  }
}

export const locationService = new LocationService();
