// Consent-Based Device Location Service for Greenart Properties
// Foreground-only location access for nearby land search.
// Zero background tracking. Zero permanent device location storage.

import { Alert, Linking, Platform } from 'react-native';
import * as Location from 'expo-location';

export type LocationPermissionStatus = 'undetermined' | 'granted' | 'denied' | 'unavailable';

export interface DeviceLocationResult {
  latitude: number;
  longitude: number;
  accuracy?: number;
  timestamp: number;
}

export interface LocationServiceResponse {
  success: boolean;
  location?: DeviceLocationResult;
  status: LocationPermissionStatus;
  errorMessage?: string;
}

class LocationService {
  private lastKnownLocation: DeviceLocationResult | null = null;
  private permissionStatus: LocationPermissionStatus = 'undetermined';

  public getPermissionStatus(): LocationPermissionStatus {
    return this.permissionStatus;
  }

  public getLastKnownLocation(): DeviceLocationResult | null {
    return this.lastKnownLocation;
  }

  /**
   * Requests foreground location permission and ensures device GPS / Location Services are enabled.
   */
  public async requestForegroundLocation(): Promise<LocationServiceResponse> {
    if (Platform.OS !== 'web') {
      return this.requestNativeForegroundLocation();
    }

    if (typeof navigator === 'undefined' || !navigator.geolocation) {
      this.permissionStatus = 'unavailable';
      return {
        success: false,
        status: 'unavailable',
        errorMessage: 'GPS geolocation is not supported on this browser.',
      };
    }

    return new Promise((resolve) => {
      const options: PositionOptions = {
        enableHighAccuracy: true,
        timeout: 15000,
        maximumAge: 15000,
      };

      navigator.geolocation.getCurrentPosition(
        (position: GeolocationPosition) => {
          resolve(
            this.buildSuccessResult(
              position.coords.latitude,
              position.coords.longitude,
              position.coords.accuracy,
              position.timestamp
            )
          );
        },
        (error: GeolocationPositionError) => {
          let errorMessage = 'Unable to acquire device GPS location.';
          let status: LocationPermissionStatus = 'unavailable';

          switch (error.code) {
            case error.PERMISSION_DENIED:
              status = 'denied';
              errorMessage = 'Location access was declined. Enable Location in your browser site settings or search manually.';
              break;
            case error.POSITION_UNAVAILABLE:
              status = 'unavailable';
              errorMessage = 'Device location is turned off or unavailable. Turn on GPS/Location and try again.';
              break;
            case error.TIMEOUT:
              status = 'unavailable';
              errorMessage = 'GPS request timed out. Please try again or search manually.';
              break;
          }

          this.permissionStatus = status;
          resolve({ success: false, status, errorMessage });
        },
        options
      );
    });
  }

  private async requestNativeForegroundLocation(): Promise<LocationServiceResponse> {
    try {
      let perm = await Location.getForegroundPermissionsAsync();
      if (!perm.granted) {
        perm = await Location.requestForegroundPermissionsAsync();
      }

      if (!perm.granted) {
        this.permissionStatus = 'denied';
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
        this.permissionStatus = 'unavailable';
        return {
          success: false,
          status: 'unavailable',
          errorMessage: 'Device GPS / Location is turned off. Please turn on Location Services and tap Use My Current Location again.',
        };
      }

      let pos: Location.LocationObject | null = null;
      try {
        pos = await Location.getCurrentPositionAsync({
          accuracy: Location.Accuracy.High,
        });
      } catch {
        pos = await Location.getLastKnownPositionAsync();
      }

      if (!pos) {
        this.permissionStatus = 'unavailable';
        return {
          success: false,
          status: 'unavailable',
          errorMessage: 'Unable to get a live GPS fix right now. Move near an open sky or search manually.',
        };
      }

      return this.buildSuccessResult(
        pos.coords.latitude,
        pos.coords.longitude,
        pos.coords.accuracy ?? undefined,
        pos.timestamp
      );
    } catch {
      this.permissionStatus = 'unavailable';
      return {
        success: false,
        status: 'unavailable',
        errorMessage: 'Unable to retrieve GPS location. Please turn on Location Services or search manually.',
      };
    }
  }

  private buildSuccessResult(
    lat: number,
    lng: number,
    accuracy?: number,
    timestamp?: number
  ): LocationServiceResponse {
    if (typeof lat !== 'number' || typeof lng !== 'number' || isNaN(lat) || isNaN(lng) ||
        lat < -90 || lat > 90 || lng < -180 || lng > 180) {
      return {
        success: false,
        status: 'unavailable',
        errorMessage: 'Invalid GPS coordinates returned by device.',
      };
    }

    const result: DeviceLocationResult = {
      latitude: Math.round(lat * 100000) / 100000,
      longitude: Math.round(lng * 100000) / 100000,
      accuracy: accuracy ? Math.round(accuracy) : undefined,
      timestamp: timestamp || Date.now(),
    };

    this.permissionStatus = 'granted';
    this.lastKnownLocation = result;

    return {
      success: true,
      location: result,
      status: 'granted',
    };
  }
}

export const locationService = new LocationService();
