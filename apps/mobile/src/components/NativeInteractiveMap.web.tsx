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
  userLocation,
  height = 420,
  circleRadius = 100,
}) => {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const mapInstanceRef = useRef<any>(null);
  const markerRef = useRef<any>(null);
  const circleRef = useRef<any>(null);
  const recordMarkersRef = useRef<any[]>([]);

  const [engine, setEngine] = useState<'loading' | 'google' | 'leaflet' | 'unavailable'>('loading');
  const [mapType, setMapType] = useState<'roadmap' | 'satellite' | 'hybrid'>('roadmap');
  const [useGoogle, setUseGoogle] = useState(true);
  const [googleFailed, setGoogleFailed] = useState(false);
  const [loadAttempt, setLoadAttempt] = useState(0);
  const effectiveKey = (apiKey || process.env.EXPO_PUBLIC_GOOGLE_MAPS_WEB_KEY || '').trim();
  const mapHeight = style?.height || height || 420;

  useEffect(() => {
    const browser = window as typeof window & { google?: any; L?: any; gm_authFailure?: () => void };
    const wantsGoogle = Boolean(effectiveKey && useGoogle && !googleFailed);
    const provider = wantsGoogle ? 'google' : 'leaflet';
    const scriptId = wantsGoogle ? 'google-maps-js-sdk' : 'greenart-leaflet-js';
    const ready = () => wantsGoogle ? typeof browser.google?.maps?.Map === 'function' : typeof browser.L?.map === 'function';
    const previousAuthFailure = browser.gm_authFailure;
    const authFailure = () => {
      setGoogleFailed(true);
      previousAuthFailure?.();
    };
    if (wantsGoogle) browser.gm_authFailure = authFailure;

    if (!wantsGoogle && !document.getElementById('greenart-leaflet-css')) {
      const stylesheet = document.createElement('link');
      stylesheet.id = 'greenart-leaflet-css';
      stylesheet.rel = 'stylesheet';
      stylesheet.href = 'https://unpkg.com/leaflet@1.9.4/dist/leaflet.css';
      document.head.appendChild(stylesheet);
    }

    if (ready()) {
      setEngine(provider);
      return () => {
        if (browser.gm_authFailure === authFailure) browser.gm_authFailure = previousAuthFailure;
      };
    }

    setEngine('loading');
    const existing = document.getElementById(scriptId) as HTMLScriptElement | null;
    const script = existing ?? document.createElement('script');
    const onError = () => {
      script.remove();
      if (wantsGoogle) setGoogleFailed(true);
      else setEngine('unavailable');
    };
    const onLoad = () => {
      clearTimeout(timeout);
      if (ready()) setEngine(provider);
      else onError();
    };
    const timeout = window.setTimeout(() => {
      if (ready()) setEngine(provider);
      else onError();
    }, 10000);
    script.addEventListener('load', onLoad);
    script.addEventListener('error', onLoad);
    if (!existing) {
      script.id = scriptId;
      script.src = wantsGoogle
        ? `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(effectiveKey)}&libraries=geometry`
        : 'https://unpkg.com/leaflet@1.9.4/dist/leaflet.js';
      script.async = true;
      document.head.appendChild(script);
    }
    return () => {
      clearTimeout(timeout);
      script.removeEventListener('load', onLoad);
      script.removeEventListener('error', onLoad);
      if (browser.gm_authFailure === authFailure) browser.gm_authFailure = previousAuthFailure;
    };
  }, [effectiveKey, googleFailed, loadAttempt, useGoogle]);

  // -------------------------------------------------------------------------
  // 2. Map Engine: GOOGLE MAPS
  // -------------------------------------------------------------------------
  useEffect(() => {
    if (engine !== 'google' || !containerRef.current) return;
    const google = (window as any).google;
    if (!google?.maps) return;

    try {
      const center = { lat: targetLat, lng: targetLng };

      if (!mapInstanceRef.current || !mapInstanceRef.current.setCenter) {
        // Clear container in case another engine left nodes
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
    } catch {
      setGoogleFailed(true);
    }
  }, [engine, targetLat, targetLng, mapZoom, mapType, activeLocality, records, onSelectLocation]);

  // -------------------------------------------------------------------------
  // 3. Map Engine: LEAFLET / OPENSTREETMAP (Resilient Offline & Key Fallback)
  // -------------------------------------------------------------------------
  useEffect(() => {
    if (engine !== 'leaflet' || !containerRef.current) return;
    const L = (window as any).L;
    if (!L) return;

    try {
      const createPinIcon = () =>
        L.divIcon({
          className: 'custom-pin',
          html: '<div style="background-color:#240046;width:24px;height:24px;border-radius:12px;border:2px solid #fff;box-sizing:border-box;box-shadow:0 1px 3px rgba(36,0,70,0.22);display:flex;align-items:center;justify-content:center;cursor:grab;"><div style="background-color:#D4AF37;width:6px;height:6px;border-radius:3px;"></div></div>',
          iconSize: [24, 24],
          iconAnchor: [12, 12],
        });

      if (!mapInstanceRef.current || !mapInstanceRef.current.setView || !containerRef.current.querySelector('.leaflet-pane')) {
        containerRef.current.innerHTML = '';
        if ((containerRef.current as any)._leaflet_id) {
          delete (containerRef.current as any)._leaflet_id;
        }

        const map = L.map(containerRef.current, {
          zoomControl: false,
        }).setView([targetLat, targetLng], mapZoom);

        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
          attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors',
          maxZoom: 19,
        }).addTo(map);

        const marker = L.marker([targetLat, targetLng], {
          icon: createPinIcon(),
          draggable: true,
        }).addTo(map);

        const tooltip = document.createElement('span');
        tooltip.textContent = `Target: ${activeLocality}`;
        marker.bindTooltip(tooltip, { direction: 'top', offset: [0, -12] });

        marker.on('dragend', (e: any) => {
          const pos = e.target.getLatLng();
          const lat = Math.round(pos.lat * 1000000) / 1000000;
          const lng = Math.round(pos.lng * 1000000) / 1000000;
          if (circleRef.current) circleRef.current.setLatLng([lat, lng]);
          onSelectLocation(lat, lng);
        });

        const circle = L.circle([targetLat, targetLng], {
          radius: circleRadius,
          color: '#D4AF37',
          weight: 1.5,
          fillColor: '#D4AF37',
          fillOpacity: 0.12,
        }).addTo(map);

        map.on('click', (e: any) => {
          const lat = Math.round(e.latlng.lat * 1000000) / 1000000;
          const lng = Math.round(e.latlng.lng * 1000000) / 1000000;
          marker.setLatLng([lat, lng]);
          circle.setLatLng([lat, lng]);
          onSelectLocation(lat, lng);
        });

        mapInstanceRef.current = map;
        markerRef.current = marker;
        circleRef.current = circle;
      } else {
        mapInstanceRef.current.setView([targetLat, targetLng], mapZoom);
        if (markerRef.current) markerRef.current.setLatLng([targetLat, targetLng]);
        if (circleRef.current) circleRef.current.setLatLng([targetLat, targetLng]);
      }

      // Sync Comparable Layer
      if (recordMarkersRef.current.length > 0) {
        recordMarkersRef.current.forEach((layer) => {
          try {
            mapInstanceRef.current.removeLayer(layer);
          } catch {
            // ignore
          }
        });
        recordMarkersRef.current = [];
      }

      records.forEach((r) => {
        const dotColor =
          r.sourceCategory === 'VerifiedTransaction'
            ? '#D4AF37'
            : r.sourceCategory === 'GovernmentGuideline'
              ? '#7C3AED'
              : '#F59E0B';

        const recMarker = L.circleMarker([r.latitude, r.longitude], {
          radius: 5,
          color: '#FFFFFF',
          fillColor: dotColor,
          fillOpacity: 0.9,
          weight: 1.5,
        }).addTo(mapInstanceRef.current);

        const typeLabel =
          r.sourceCategory === 'VerifiedTransaction'
            ? 'Verified Deed'
            : r.sourceCategory === 'GovernmentGuideline'
              ? 'TN Guideline'
              : 'Asking Price';

        recMarker.bindTooltip(`${typeLabel}: ₹${(r.normalizedRatePerCent / 100000).toFixed(2)}L/cent`, {
          direction: 'top',
          offset: [0, -5],
        });

        recordMarkersRef.current.push(recMarker);
      });
    } catch {
      setEngine('unavailable');
    }
  }, [engine, targetLat, targetLng, mapZoom, activeLocality, records, onSelectLocation]);

  // -------------------------------------------------------------------------
  // 4. Cleanup when changing providers or leaving the map
  // -------------------------------------------------------------------------
  useEffect(() => {
    return () => {
      const map = mapInstanceRef.current;
      if (map?.remove) {
        map.remove();
      } else if (map) {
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

  useEffect(() => {
    const container = containerRef.current;
    if (engine !== 'leaflet' || !container) return;
    const resize = () => mapInstanceRef.current?.invalidateSize?.({ animate: false });
    resize();
    if (typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(resize);
    observer.observe(container);
    return () => observer.disconnect();
  }, [engine, mapHeight]);

  const canSwitchProvider = Boolean(effectiveKey && !googleFailed && (engine === 'google' || engine === 'leaflet'));
  const providerText = engine === 'google' ? 'Google Maps' : engine === 'leaflet' ? 'OpenStreetMap' : 'Connecting…';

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
          <Text style={styles.loadingText}>Initializing Map Engine...</Text>
        </View>
      )}

      {engine === 'unavailable' && (
        <View style={styles.loadingOverlay}>
          <Text style={styles.loadingText}>Unable to load the map.</Text>
          <TouchableOpacity accessibilityRole="button" onPress={() => setLoadAttempt(attempt => attempt + 1)}>
            <Text style={styles.engineBadgeText}>Retry map</Text>
          </TouchableOpacity>
        </View>
      )}

      {engine !== 'unavailable' && <View style={styles.topControlOverlay}>
        {canSwitchProvider ? (
          <TouchableOpacity
            style={styles.engineBadge}
            onPress={() => setUseGoogle(current => !current)}
            accessibilityRole="button"
            accessibilityLabel={engine === 'google' ? 'Switch to OpenStreetMap' : 'Switch to Google Maps'}
          >
            <Text style={styles.engineBadgeText}>{providerText}</Text>
            <Text style={styles.engineSwitchHint}>⇄</Text>
          </TouchableOpacity>
        ) : (
          <View style={styles.engineBadge}>
            <Text style={styles.engineBadgeText}>{providerText}</Text>
          </View>
        )}

        {engine === 'google' && (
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
        )}
      </View>}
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
  engineBadge: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: 'rgba(255, 255, 255, 0.96)',
    paddingHorizontal: 9,
    paddingVertical: 5,
    borderRadius: 12,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.15,
    shadowRadius: 3,
    elevation: 2,
    gap: 6,
  },
  engineBadgeText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#240046',
  },
  engineSwitchHint: {
    fontSize: 11,
    fontWeight: '800',
    color: '#D4AF37',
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
