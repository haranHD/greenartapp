import { AppText as Text } from './AppText';
import React, { useEffect, useRef, useState } from 'react';
import { View, StyleSheet, ActivityIndicator, TouchableOpacity } from 'react-native';

export interface NativeInteractiveMapProps {
  targetLat: number;
  targetLng: number;
  mapZoom: number;
  activeLocality: string;
  records: any[];
  onSelectLocation: (lat: number, lng: number) => void;
  style?: any;
  apiKey?: string;
  userLocation?: { latitude: number; longitude: number } | null;
  height?: number;
  circleRadius?: number;
}

export const NativeInteractiveMap: React.FC<NativeInteractiveMapProps> = ({
  targetLat,
  targetLng,
  mapZoom,
  activeLocality,
  records,
  onSelectLocation,
  style,
  apiKey,
  height = 420,
  circleRadius = 100,
}) => {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const mapInstanceRef = useRef<any>(null);
  const markerRef = useRef<any>(null);
  const circleRef = useRef<any>(null);
  const recordMarkersRef = useRef<any[]>([]);

  const [engine, setEngine] = useState<'loading' | 'google' | 'unavailable'>('loading');
  const [mapType, setMapType] = useState<'roadmap' | 'satellite' | 'hybrid'>('roadmap');
  const [failure, setFailure] = useState({ message: '', reload: false });
  const [loadAttempt, setLoadAttempt] = useState(0);
  const effectiveKey = (apiKey || process.env.EXPO_PUBLIC_GOOGLE_MAPS_WEB_KEY || '').trim();
  const mapHeight = style?.height || height || 420;

  useEffect(() => {
    if (!effectiveKey) {
      setFailure({ message: 'Google Maps is not configured for this site.', reload: true });
      setEngine('unavailable');
      return;
    }

    const browser = window as typeof window & { google?: any; gm_authFailure?: () => void };
    const previousAuthFailure = browser.gm_authFailure;
    let failed = false;
    const authFailure = () => {
      failed = true;
      setFailure({ message: 'Google Maps could not authorize this site.', reload: true });
      setEngine('unavailable');
      previousAuthFailure?.();
    };
    browser.gm_authFailure = authFailure;
    const restoreAuth = () => {
      if (browser.gm_authFailure === authFailure) browser.gm_authFailure = previousAuthFailure;
    };
    const ready = () => typeof browser.google?.maps?.Map === 'function';
    if (ready()) {
      setEngine('google');
      return restoreAuth;
    }

    setEngine('loading');
    const scriptId = 'google-maps-js-sdk';
    const existing = document.getElementById(scriptId);
    const script = existing ?? document.createElement('script');
    const finish = () => {
      cleanup();
      if (failed) return;
      if (ready()) {
        setEngine('google');
      } else {
        script.remove();
        setFailure({ message: 'Google Maps could not load. Check your connection and try again.', reload: false });
        setEngine('unavailable');
      }
    };
    const timeout = window.setTimeout(finish, 20000);
    const cleanup = () => {
      window.clearTimeout(timeout);
      script.removeEventListener('load', finish);
      script.removeEventListener('error', finish);
    };
    script.addEventListener('load', finish);
    script.addEventListener('error', finish);
    if (!existing && script instanceof HTMLScriptElement) {
      script.id = scriptId;
      script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(effectiveKey)}&libraries=geometry,marker`;
      script.async = true;
      document.head.appendChild(script);
    }
    return () => {
      cleanup();
      restoreAuth();
    };
  }, [effectiveKey, loadAttempt]);

  useEffect(() => {
    if (engine !== 'google' || !containerRef.current) return;
    const google = (window as any).google;
    if (!google?.maps) return;

    try {
      const center = { lat: targetLat, lng: targetLng };

      if (!mapInstanceRef.current || !mapInstanceRef.current.setCenter) {
        containerRef.current.innerHTML = '';

        const map = new google.maps.Map(containerRef.current, {
          center,
          zoom: mapZoom,
          mapTypeId: mapType,
          disableDefaultUI: false,
          zoomControl: true,
          streetViewControl: false,
          mapTypeControl: false,
          fullscreenControl: false,
        });

        // Target Center Marker (Royal Violet with Gold border)
        const marker = new google.maps.Marker({
          position: center,
          map,
          draggable: true,
          title: `Target: ${activeLocality}`,
          icon: {
            path: google.maps.SymbolPath.CIRCLE,
            scale: 10,
            fillColor: '#240046',
            fillOpacity: 1,
            strokeColor: '#D4AF37',
            strokeWeight: 3,
          },
        });

        // 100m Buffer Circle (Gold border & subtle wash)
        const circle = new google.maps.Circle({
          map,
          center,
          radius: circleRadius,
          fillColor: '#D4AF37',
          fillOpacity: 0.12,
          strokeColor: '#D4AF37',
          strokeOpacity: 0.85,
          strokeWeight: 2,
        });

        marker.addListener('dragend', (e: any) => {
          const lat = Math.round(e.latLng.lat() * 1000000) / 1000000;
          const lng = Math.round(e.latLng.lng() * 1000000) / 1000000;
          circle.setCenter({ lat, lng });
          onSelectLocation(lat, lng);
        });

        map.addListener('click', (e: any) => {
          const lat = Math.round(e.latLng.lat() * 1000000) / 1000000;
          const lng = Math.round(e.latLng.lng() * 1000000) / 1000000;
          marker.setPosition({ lat, lng });
          circle.setCenter({ lat, lng });
          onSelectLocation(lat, lng);
        });

        mapInstanceRef.current = map;
        markerRef.current = marker;
        circleRef.current = circle;
      } else {
        mapInstanceRef.current.setCenter(center);
        mapInstanceRef.current.setZoom(mapZoom);
        mapInstanceRef.current.setMapTypeId(mapType);
        if (markerRef.current) markerRef.current.setPosition(center);
        if (circleRef.current) circleRef.current.setCenter(center);
      }

      // Sync Comparable Markers
      if (recordMarkersRef.current.length > 0) {
        recordMarkersRef.current.forEach((m) => m.setMap(null));
        recordMarkersRef.current = [];
      }

      records.forEach((r) => {
        const dotColor =
          r.sourceCategory === 'VerifiedTransaction'
            ? '#D4AF37'
            : r.sourceCategory === 'GovernmentGuideline'
              ? '#7C3AED'
              : '#F59E0B';

        const recMarker = new google.maps.Marker({
          position: { lat: r.latitude, lng: r.longitude },
          map: mapInstanceRef.current,
          title: `${r.locality} (₹${(r.normalizedRatePerCent / 100000).toFixed(2)}L/cent)`,
          icon: {
            path: google.maps.SymbolPath.CIRCLE,
            scale: 5,
            fillColor: dotColor,
            fillOpacity: 0.9,
            strokeColor: '#FFFFFF',
            strokeWeight: 1.5,
          },
        });
        recordMarkersRef.current.push(recMarker);
      });
    } catch (error) {
      console.error('Google Maps initialization failed', error);
      setFailure({ message: 'Google Maps could not start. Please try again.', reload: false });
      setEngine('unavailable');
    }
  }, [engine, targetLat, targetLng, mapZoom, mapType, activeLocality, records, onSelectLocation]);

  useEffect(() => {
    return () => {
      const map = mapInstanceRef.current;
      if (map) {
        const events = (window as any).google?.maps?.event;
        events?.clearInstanceListeners(map);
        if (markerRef.current) events?.clearInstanceListeners(markerRef.current);
        markerRef.current?.setMap(null);
        circleRef.current?.setMap(null);
        recordMarkersRef.current.forEach(marker => marker.setMap(null));
      }
      mapInstanceRef.current = null;
      markerRef.current = null;
      circleRef.current = null;
      recordMarkersRef.current = [];
    };
  }, [engine]);

  return (
    <View style={[styles.canvasWrapper, { height: mapHeight }, style]}>
      {/* Native Web DOM Container with forced pixel height */}
      <div
        id="greenart-mobile-map-canvas"
        ref={containerRef}
        style={{
          width: '100%',
          height: `${mapHeight}px`,
          minHeight: `${mapHeight}px`,
          backgroundColor: '#FAF5FF',
          position: 'relative',
          overflow: 'hidden',
        }}
      />

      {/* Loading Overlay */}
      {engine === 'loading' && (
        <View style={styles.loadingOverlay}>
          <ActivityIndicator size="small" color="#240046" />
          <Text style={styles.loadingText}>Loading Google Maps…</Text>
        </View>
      )}

      {engine === 'unavailable' && (
        <View style={styles.loadingOverlay}>
          <Text style={styles.loadingText}>{failure.message}</Text>
          <TouchableOpacity accessibilityRole="button" onPress={() => {
            if (failure.reload) window.location.reload();
            else setLoadAttempt(attempt => attempt + 1);
          }}>
            <Text style={styles.engineBadgeText}>{failure.reload ? 'Reload page' : 'Retry map'}</Text>
          </TouchableOpacity>
        </View>
      )}

      {engine === 'google' && (
        <View style={styles.topControlOverlay}>
          <View style={styles.typeSwitcher}>
            {(['roadmap', 'hybrid', 'satellite'] as const).map(type => (
              <TouchableOpacity key={type} accessibilityRole="button"
                accessibilityState={{ selected: mapType === type }} onPress={() => setMapType(type)}>
                <Text style={[styles.typeBtn, mapType === type && styles.typeBtnActive]}>
                  {type === 'roadmap' ? 'Road' : type === 'hybrid' ? 'Hybrid' : 'Satellite'}
                </Text>
              </TouchableOpacity>
            ))}
          </View>
        </View>
      )}
    </View>
  );
};

const styles = StyleSheet.create({
  canvasWrapper: {
    height: 280,
    width: '100%',
    backgroundColor: '#FAF5FF',
    position: 'relative',
    overflow: 'hidden',
  },
  loadingOverlay: {
    ...StyleSheet.absoluteFill,
    backgroundColor: 'rgba(250, 245, 255, 0.85)',
    justifyContent: 'center',
    alignItems: 'center',
    zIndex: 10,
    gap: 8,
  },
  loadingText: {
    fontSize: 12,
    fontWeight: '700',
    color: '#240046',
  },
  topControlOverlay: {
    position: 'absolute',
    top: 8,
    left: 8,
    right: 8,
    flexWrap: 'wrap',
    gap: 4,
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    zIndex: 1000,
    pointerEvents: 'box-none',
  },
  engineBadgeText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#240046',
  },
  typeSwitcher: {
    flexDirection: 'row',
    backgroundColor: 'rgba(255, 255, 255, 0.96)',
    borderRadius: 11,
    borderWidth: 1,
    borderColor: '#E5E0E9',
    padding: 2,
    gap: 2,
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.06,
    shadowRadius: 3,
    elevation: 2,
  },
  typeBtn: {
    fontSize: 12,
    fontWeight: '700',
    color: '#6B7280',
    paddingHorizontal: 9,
    paddingVertical: 7,
    borderRadius: 8,
  },
  typeBtnActive: {
    backgroundColor: '#240046',
    color: '#FFFFFF',
  },
});
