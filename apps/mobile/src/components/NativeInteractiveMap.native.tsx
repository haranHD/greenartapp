import { AppText as Text } from './AppText';
import Feather from '@expo/vector-icons/Feather';
import React, { useRef, useEffect, useState } from 'react';
import { Platform, View, StyleSheet, ActivityIndicator, TouchableOpacity } from 'react-native';
import { WebView } from 'react-native-webview';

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
  const webViewRef = useRef<any>(null);
  const WebViewComponent: any = WebView;
  const [isLoading, setIsLoading] = useState(true);
  const [hasError, setHasError] = useState(false);
  const isInternalUpdateRef = useRef(false);

  // Keep the legacy shared key out of Android bundles.
  const platformKey = Platform.OS === 'android'
    ? process.env.EXPO_PUBLIC_GOOGLE_MAPS_ANDROID_WEBVIEW_KEY
    : process.env.EXPO_PUBLIC_GOOGLE_MAPS_IOS_WEBVIEW_KEY || process.env.EXPO_PUBLIC_GOOGLE_MAPS_WEBVIEW_KEY;
  const effectiveKey = apiKey?.trim() || platformKey?.trim() || '';
  const mapHeight = style?.height || height || 420;

  // Sync coordinates into the WebView without reloading the page
  useEffect(() => {
    if (isInternalUpdateRef.current) {
      isInternalUpdateRef.current = false;
      return;
    }
    if (webViewRef.current && !isLoading && !hasError) {
      const js = `if (window.updatePosition) { window.updatePosition(${targetLat}, ${targetLng}, ${mapZoom}); } true;`;
      webViewRef.current.injectJavaScript(js);
    }
  }, [targetLat, targetLng, mapZoom, isLoading, hasError]);

  // Sync records markers into the WebView
  useEffect(() => {
    if (webViewRef.current && !isLoading && !hasError) {
      const simplifiedRecords = records.map((r) => ({
        id: r.id,
        latitude: r.latitude,
        longitude: r.longitude,
        sourceCategory: r.sourceCategory,
      }));
      const js = `if (window.updateRecords) { window.updateRecords(${JSON.stringify(simplifiedRecords)}); } true;`;
      webViewRef.current.injectJavaScript(js);
    }
  }, [records, isLoading, hasError]);

  const handleMessage = (event: any) => {
    try {
      const data = JSON.parse(event.nativeEvent.data);
      if (data?.type === 'MAP_FALLBACK') {
        if (__DEV__ && ['missing-key', 'authorization', 'script', 'initialization'].includes(data.reason)) {
          console.warn('Google Maps fallback:', data.reason);
        }
      } else if (data?.type === 'MAP_UNAVAILABLE') {
        setIsLoading(false);
        setHasError(true);
      } else if (data?.type === 'LOCATION_SELECTED') {
        const lat = parseFloat(data.latitude);
        const lng = parseFloat(data.longitude);

        // Coordinate integrity check
        if (!isNaN(lat) && !isNaN(lng) && lat >= 6.0 && lat <= 38.0 && lng >= 68.0 && lng <= 98.0) {
          isInternalUpdateRef.current = true;
          onSelectLocation(lat, lng);
        }
      }
    } catch (err) {
      console.warn('Native map message parsing error:', err);
    }
  };

  const simplifiedInitialRecords = records.map((r) => ({
    id: r.id,
    latitude: r.latitude,
    longitude: r.longitude,
    sourceCategory: r.sourceCategory,
  }));
  const serializeForScript = (value: unknown) => JSON.stringify(value).replace(/</g, '\\u003c');

  const htmlContent = `
<!DOCTYPE html>
<html>
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no" />
  <style>
    * { box-sizing: border-box; -webkit-tap-highlight-color: transparent; }
    html, body {
      margin: 0;
      padding: 0;
      width: 100%;
      height: 100%;
      overflow: hidden;
      background: #F8FAFC;
      font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;
    }
    #map { width: 100%; height: 100%; position: absolute; top: 0; left: 0; }
    #map-provider {
      position: absolute;
      bottom: 12px;
      left: 8px;
      z-index: 1001;
      padding: 4px 8px;
      border-radius: 8px;
      background: #fff;
      color: #240046;
      font-size: 11px;
      font-weight: 600;
    }

    /* Top Right: Map Type Toggle Bar */
    .mode-bar {
      position: absolute;
      top: 10px;
      right: 10px;
      z-index: 1000;
      background: #FFFFFF;
      backdrop-filter: blur(4px);
      border: 1px solid #E5E0E9;
      border-radius: 11px;
      padding: 2px;
      display: flex;
      gap: 3px;
      box-shadow: 0 1px 4px rgba(36,0,70,0.08);
    }
    .mode-btn {
      border: none;
      background: transparent;
      padding: 7px 9px;
      border-radius: 8px;
      font-size: 12px;
      line-height: 16px;
      font-weight: 600;
      color: #475569;
      cursor: pointer;
      transition: all 0.18s ease;
    }
    .mode-btn.active {
      background: #240046;
      color: #FFFFFF;
      box-shadow: none;
    }

    /* Luxury Pin for Leaflet Fallback */
    .target-pin-wrap {
      display: flex;
      align-items: center;
      justify-content: center;
    }
    .luxury-target-pin {
      position: relative;
      width: 26px;
      height: 26px;
      display: flex;
      align-items: center;
      justify-content: center;
    }
    .pin-core-disc {
      position: relative;
      width: 22px;
      height: 22px;
      border-radius: 50%;
      background: #240046;
      border: 2px solid #fff;
      box-shadow: 0 1px 3px rgba(36, 0, 70, 0.22);
      display: flex;
      align-items: center;
      justify-content: center;
    }
    .pin-accent {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: #D4AF37;
    }

    .leaflet-control-attribution {
      font-size: 8px !important;
      background: rgba(255,255,255,0.75) !important;
      padding: 1px 5px !important;
    }
  </style>

</head>
<body>
  <div id="map"></div>
  <div id="map-provider" aria-live="polite"></div>

  <!-- Top-Right Mode Bar -->
  <div class="mode-bar">
    <button id="btn-road" class="mode-btn active" onclick="switchMapType('roadmap')">Road</button>
    <button id="btn-hybrid" class="mode-btn" onclick="switchMapType('hybrid')">Hybrid</button>
    <button id="btn-sat" class="mode-btn" onclick="switchMapType('satellite')">Satellite</button>
  </div>

  <script>
    var isGoogleActive = false;
    var gMap, gMarker, gCircle, gRecordMarkers = [];
    var lMap, lMarker, lCircle, lRecordLayer, lStreetLayer, lSatLayer;
    var currentMapType = 'roadmap';

    function postLocation(lat, lng) {
      if (window.ReactNativeWebView && window.ReactNativeWebView.postMessage) {
        window.ReactNativeWebView.postMessage(JSON.stringify({
          type: 'LOCATION_SELECTED',
          latitude: lat,
          longitude: lng
        }));
      }
    }

    function updateModeButtons(type) {
      currentMapType = type;
      var buttons = document.querySelectorAll('.mode-btn');
      buttons.forEach(function(b) { b.classList.remove('active'); });
      var targetId = type === 'roadmap' ? 'btn-road' : type === 'hybrid' ? 'btn-hybrid' : 'btn-sat';
      var el = document.getElementById(targetId);
      if (el) el.classList.add('active');
    }

    function switchMapType(type) {
      updateModeButtons(type);
      if (isGoogleActive && gMap) {
        gMap.setMapTypeId(type);
      } else if (lMap) {
        document.getElementById('map-provider').textContent = type === 'roadmap' ? 'OpenStreetMap' : 'Esri World Imagery';
        if (type === 'roadmap') {
          if (lSatLayer && lMap.hasLayer(lSatLayer)) lMap.removeLayer(lSatLayer);
          if (lStreetLayer && !lMap.hasLayer(lStreetLayer)) lMap.addLayer(lStreetLayer);
        } else {
          if (lStreetLayer && lMap.hasLayer(lStreetLayer)) lMap.removeLayer(lStreetLayer);
          if (lSatLayer && !lMap.hasLayer(lSatLayer)) lMap.addLayer(lSatLayer);
        }
      }
    }

    function initGoogleMaps() {
      try {
        var centerPos = { lat: ${targetLat}, lng: ${targetLng} };
        gMap = new google.maps.Map(document.getElementById('map'), {
          center: centerPos,
          zoom: ${mapZoom},
          mapTypeId: 'roadmap',
          disableDefaultUI: true,
          zoomControl: false,
          streetViewControl: false,
          mapTypeControl: false,
          fullscreenControl: false,
          gestureHandling: 'greedy'
        });

        isGoogleActive = true;

        window.recenterMap = function() {
          var p = centerPos;
          if (gMarker && gMarker.getPosition) p = gMarker.getPosition();
          if (gMap) { gMap.panTo(p); gMap.setZoom(${mapZoom}); }
        };

        gMarker = new google.maps.Marker({
          position: centerPos,
          map: gMap,
          draggable: true,
          title: ${serializeForScript(`Target: ${activeLocality}`)},
          icon: {
            path: google.maps.SymbolPath.CIRCLE,
            scale: 10,
            fillColor: '#240046',
            fillOpacity: 1,
            strokeColor: '#D4AF37',
            strokeWeight: 3.5
          }
        });

        gCircle = new google.maps.Circle({
          map: gMap,
          center: centerPos,
          radius: ${circleRadius},
          fillColor: '#D4AF37',
          fillOpacity: 0.14,
          strokeColor: '#D4AF37',
          strokeOpacity: 0.9,
          strokeWeight: 2
        });

        gMarker.addListener('dragend', function(e) {
          var lat = Math.round(e.latLng.lat() * 1000000) / 1000000;
          var lng = Math.round(e.latLng.lng() * 1000000) / 1000000;
          gCircle.setCenter({ lat: lat, lng: lng });
          postLocation(lat, lng);
        });

        gMap.addListener('click', function(e) {
          var lat = Math.round(e.latLng.lat() * 1000000) / 1000000;
          var lng = Math.round(e.latLng.lng() * 1000000) / 1000000;
          gMarker.setPosition({ lat: lat, lng: lng });
          gCircle.setCenter({ lat: lat, lng: lng });
          postLocation(lat, lng);
        });

        window.updatePosition = function(lat, lng, zoom) {
          var p = { lat: lat, lng: lng };
          if (gMarker) gMarker.setPosition(p);
          if (gCircle) gCircle.setCenter(p);
          if (gMap) gMap.setCenter(p);
        };

        window.updateRecords = function(recs) {
          gRecordMarkers.forEach(function(m) { m.setMap(null); });
          gRecordMarkers = [];
          if (!recs) return;

          recs.forEach(function(r) {
            var dotColor = '#16a34a';
            if (r.sourceCategory === 'GovernmentGuideline') dotColor = '#2563eb';
            else if (r.sourceCategory === 'AdvertisedAskingPrice') dotColor = '#ea580c';

            var m = new google.maps.Marker({
              position: { lat: r.latitude, lng: r.longitude },
              map: gMap,
              icon: {
                path: google.maps.SymbolPath.CIRCLE,
                scale: 5,
                fillColor: dotColor,
                fillOpacity: 0.9,
                strokeColor: '#FFFFFF',
                strokeWeight: 1.5
              }
            });
            gRecordMarkers.push(m);
          });
        };

        window.updateRecords(${serializeForScript(simplifiedInitialRecords)});
        document.getElementById('map-provider').textContent = 'Google Maps';
        return true;
      } catch (err) {
        console.warn('Google Maps initialization failed');
        return false;
      }
    }

    function initLeaflet() {
      if (isGoogleActive || lMap) return;
      if (!window.L) {
        window.ReactNativeWebView?.postMessage(JSON.stringify({ type: 'MAP_UNAVAILABLE' }));
        return;
      }

      var mapEl = document.getElementById('map');
      mapEl.innerHTML = '';

      lMap = L.map('map', {
        zoomControl: false,
        attributionControl: true
      }).setView([${targetLat}, ${targetLng}], ${mapZoom});

      lStreetLayer = L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        attribution: '&copy; OpenStreetMap contributors',
        subdomains: 'abc',
        maxZoom: 19
      }).addTo(lMap);

      // Esri Satellite World Imagery
      lSatLayer = L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', {
        attribution: '&copy; Esri World Imagery',
        maxZoom: 19
      });

      var pinIcon = L.divIcon({
        className: 'target-pin-wrap',
        html: '<div class="luxury-target-pin"><div class="pin-core-disc"><div class="pin-accent"></div></div></div>',
        iconSize: [28, 28],
        iconAnchor: [14, 14]
      });

      lMarker = L.marker([${targetLat}, ${targetLng}], { icon: pinIcon, draggable: true }).addTo(lMap);

      lMarker.on('dragend', function(e) {
        var pos = e.target.getLatLng();
        var lat = Math.round(pos.lat * 1000000) / 1000000;
        var lng = Math.round(pos.lng * 1000000) / 1000000;
        if (lCircle) lCircle.setLatLng([lat, lng]);
        postLocation(lat, lng);
      });

      lCircle = L.circle([${targetLat}, ${targetLng}], {
        radius: ${circleRadius},
        color: '#D4AF37',
        fillColor: '#D4AF37',
        fillOpacity: 0.11,
        weight: 1.5
      }).addTo(lMap);

      lRecordLayer = L.layerGroup().addTo(lMap);

      lMap.on('click', function(e) {
        var lat = Math.round(e.latlng.lat * 1000000) / 1000000;
        var lng = Math.round(e.latlng.lng * 1000000) / 1000000;
        window.updatePosition(lat, lng, lMap.getZoom());
        postLocation(lat, lng);
      });

      window.updatePosition = function(lat, lng, zoom) {
        if (lMarker) lMarker.setLatLng([lat, lng]);
        if (lCircle) lCircle.setLatLng([lat, lng]);
        if (lMap) lMap.setView([lat, lng], zoom || lMap.getZoom());
      };

      window.recenterMap = function() {
        var p = [${targetLat}, ${targetLng}];
        if (lMarker && lMarker.getLatLng) p = lMarker.getLatLng();
        if (lMap) { lMap.setView(p, ${mapZoom}); }
      };

      window.updateRecords = function(recs) {
        if (!lRecordLayer) return;
        lRecordLayer.clearLayers();
        if (!recs) return;

        recs.forEach(function(r) {
          var dotColor = '#16a34a';
          if (r.sourceCategory === 'GovernmentGuideline') dotColor = '#2563eb';
          else if (r.sourceCategory === 'AdvertisedAskingPrice') dotColor = '#ea580c';

          var icon = L.divIcon({
            className: 'rec-icon',
            html: '<div style="background:' + dotColor + ';border:1.5px solid #ffffff;border-radius:50%;width:10px;height:10px;box-shadow:0 1px 3px rgba(0,0,0,0.25);"></div>',
            iconSize: [10, 10],
            iconAnchor: [5, 5]
          });

          L.marker([r.latitude, r.longitude], { icon: icon }).addTo(lRecordLayer);
        });
      };

      window.updateRecords(${serializeForScript(simplifiedInitialRecords)});
      document.getElementById('btn-hybrid').hidden = true;
      switchMapType('roadmap');
    }

    // Register callbacks before loading either SDK. A slow fallback CDN must not block Google.
    var fallbackStarted = false;
    function fallback(reason) {
      if (fallbackStarted) return;
      fallbackStarted = true;
      clearTimeout(googleTimeout);
      isGoogleActive = false;
      window.ReactNativeWebView?.postMessage(JSON.stringify({ type: 'MAP_FALLBACK', reason: reason }));
      var css = document.createElement('link');
      css.rel = 'stylesheet';
      css.href = 'https://unpkg.com/leaflet@1.9.4/dist/leaflet.css';
      document.head.appendChild(css);
      var leaflet = document.createElement('script');
      leaflet.onload = initLeaflet;
      leaflet.onerror = initLeaflet;
      leaflet.src = 'https://unpkg.com/leaflet@1.9.4/dist/leaflet.js';
      document.head.appendChild(leaflet);
    }
    window.gm_authFailure = function() { fallback('authorization'); };
    window.startGoogleMap = function() {
      if (fallbackStarted) return;
      clearTimeout(googleTimeout);
      if (!initGoogleMaps()) fallback('initialization');
    };
    var googleTimeout;
    if (${Boolean(effectiveKey)}) {
      var sdk = document.createElement('script');
      sdk.async = true;
      sdk.onerror = function() { fallback('script'); };
      sdk.src = 'https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(effectiveKey)}&loading=async&callback=startGoogleMap&libraries=geometry';
      googleTimeout = setTimeout(function() { fallback('script'); }, 15000);
      document.head.appendChild(sdk);
    } else {
      fallback('missing-key');
    }
  </script>
</body>
</html>
  `;

  return (
    <View style={[styles.container, { height: mapHeight }, style]}>
      {hasError ? (
        <View style={[styles.errorContainer, { height: mapHeight }]}>
          <Text style={styles.errorText}>Unable to load interactive map tiles.</Text>
          <TouchableOpacity
            style={styles.retryBtn}
            onPress={() => {
              setHasError(false);
              setIsLoading(true);
              webViewRef.current?.reload();
            }}
          >
            <Text style={styles.retryBtnText}>Retry Map</Text>
          </TouchableOpacity>
        </View>
      ) : (
        <View
          style={[styles.webviewWrapper, { height: mapHeight }]}
          pointerEvents="auto"
        >
          <WebViewComponent
            ref={webViewRef}
            originWhitelist={['*']}
            source={{
              html: htmlContent,
              baseUrl: Platform.OS === 'android' && platformKey
                ? 'https://greenartapp-mobile.vercel.app/'
                : 'https://greenartproperties.com',
            }}
            onMessage={handleMessage}
            onLoadStart={() => setIsLoading(true)}
            onLoadEnd={() => setIsLoading(false)}
            onError={() => {
              setIsLoading(false);
              setHasError(true);
            }}
            style={[styles.webview, { height: mapHeight }]}
            javaScriptEnabled={true}
            domStorageEnabled={true}
            nestedScrollEnabled={true}
            overScrollMode="never"
            scrollEnabled={false}
            showsHorizontalScrollIndicator={false}
            showsVerticalScrollIndicator={false}
            androidHardwareAccelerationDisabled={false}
            mixedContentMode="always"
            allowFileAccess={true}
          />
        </View>
      )}

      {/* Floating Quick Recenter Button */}
      {!isLoading && !hasError && (
        <TouchableOpacity
          style={styles.recenterIconBtn}
          onPress={() => {
            const js = `if (window.recenterMap) { window.recenterMap(); } true;`;
            webViewRef.current?.injectJavaScript(js);
          }}
          activeOpacity={0.85}
          accessibilityLabel="Recenter map pin"
        >
          <Feather name="crosshair" size={20} color="#240046" />
        </TouchableOpacity>
      )}

      {isLoading && (
        <View style={styles.loadingOverlay}>
          <ActivityIndicator size="small" color="#240046" />
          <Text style={styles.loadingText}>Loading Map Engine...</Text>
        </View>
      )}
    </View>
  );
};

const styles = StyleSheet.create({
  container: {
    width: '100%',
    backgroundColor: '#FAF5FF',
    position: 'relative',
    overflow: 'hidden',
  },
  webviewWrapper: {
    width: '100%',
  },
  webview: {
    width: '100%',
    backgroundColor: '#FAF5FF',
  },
  recenterIconBtn: {
    position: 'absolute',
    bottom: 12,
    right: 12,
    zIndex: 20,
    width: 38,
    height: 38,
    borderRadius: 19,
    backgroundColor: '#FFFFFF',
    borderWidth: 1.5,
    borderColor: '#D4AF37',
    alignItems: 'center',
    justifyContent: 'center',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.25,
    shadowRadius: 4,
    elevation: 5,
  },
  recenterIconText: {
    fontSize: 16,
  },
  loadingOverlay: {
    ...StyleSheet.absoluteFill,
    backgroundColor: 'rgba(250, 245, 255, 0.85)',
    alignItems: 'center',
    justifyContent: 'center',
    zIndex: 10,
    gap: 8,
  },
  loadingText: {
    fontSize: 11,
    color: '#240046',
    fontWeight: '700',
  },
  errorContainer: {
    flex: 1,
    alignItems: 'center',
    justifyContent: 'center',
    padding: 20,
    gap: 12,
  },
  errorText: {
    fontSize: 12,
    color: '#64748B',
    textAlign: 'center',
  },
  retryBtn: {
    backgroundColor: '#240046',
    paddingHorizontal: 16,
    paddingVertical: 8,
    borderRadius: 8,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  retryBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
  },
});
