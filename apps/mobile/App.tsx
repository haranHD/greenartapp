import { linkDestination } from './src/services/nativeCompatibility';
import { deviceLocationHint } from './src/services/deviceGeocoding';
import { useSellerReview } from './src/hooks/useSellerReview';
import { sellerDismissal } from './src/services/sellerDismissal';
import { sellerNotice } from './src/utils/sellerNotice';
import { PublicBrokerProfile } from './src/components/BrokerCardView';
import { randomUUID } from 'expo-crypto';
import { ConnectionStatus } from './src/components/ConnectionStatus';
import { MembershipProvider, MembershipLimit } from './src/components/MembershipAccess';
import { remainingChecksLabel } from './src/components/PremiumDayPass';
import { connection } from './src/services/apiErrors';
import { AppText as Text } from './src/components/AppText';
import { AppUpdateGate } from './src/components/AppUpdateGate';
import { AppFontLoader } from './src/components/AppFontLoader';
import { DevelopmentValuationPreview } from './src/screens/DevelopmentValuationPreview';
import React, { useState, useEffect, useRef, useMemo } from 'react';
import {
  View,
  TouchableOpacity,
  BackHandler,
  Linking,
  Platform,
  StatusBar,
  KeyboardAvoidingView,
  StyleSheet,
} from 'react-native';
import * as RN from 'react-native';
import { SafeAreaProvider, SafeAreaView } from 'react-native-safe-area-context';
import { DailyValuationUsage, UserProfile } from '@greenart/shared-types';
import { authService, AuthState } from './src/services/auth';
import type { DeviceLocationResult } from './src/services/gpsFix';
import { locationService } from './src/services/location';

import {
  mobileApi,
  ValuationRequestError,
  LandRecordDto,
  AREA_CATEGORY_LABELS,
  AreaCategoryResult,
  AreaValuationResponse,
  NearbyAskingListing,
  LocalityReference,
  LocalitySuggestionDto,
  ConfirmedPin,
  NearbyLandRecordDto,
  HealthStatusResponse,
} from './src/services/api';
import { FloatingBottomNav, MobileTab } from './src/components/FloatingBottomNav';
import { AppHeader } from './src/components/AppHeader';
import { PlotMarketplaceView } from './src/components/PlotMarketplaceView';
import { PlotDetailModal } from './src/components/PlotDetailModal';
import { SellLandFlowView } from './src/components/SellLandFlowView';
import { ValuationPdfModal } from './src/components/ValuationPdfModal';
import { AnimatedMapLandingScreen } from './src/components/AnimatedMapLandingScreen';
import { searchHistoryService } from './src/services/searchHistory';

import {
  HomeScreen,
  LocationExplorerScreen,
  ValuationScreen,
  HistoryScreen,
  ClientPortalScreen,
  NearbyRecordsSubScreen,
  GuidelineSubScreen,
  AuthGatewayScreen,
} from './src/screens';

import {
  EstimateStep,
  ValuationHistoryItem,
  MarketplaceListing,
  ValuationPdfReport,
  ListingEnquiry,
} from './src/types';
import { LAND_USAGES } from './src/utils/formatters';
import { useLocalitySearch } from './src/hooks/useLocalitySearch';
import { geocodingService } from './src/services/geocoding';

// =========================================================================
// Error Boundary (Resilience for Enterprise Mobile & Web)
// =========================================================================
interface ErrorBoundaryProps {
  children: React.ReactNode;
}

interface ErrorBoundaryState {
  hasError: boolean;
  errorMessage: string;
}

class SafeErrorBoundary extends React.Component<ErrorBoundaryProps, ErrorBoundaryState> {
  constructor(props: ErrorBoundaryProps) {
    super(props);
    this.state = { hasError: false, errorMessage: '' };
  }

  static getDerivedStateFromError(error: any): ErrorBoundaryState {
    return {
      hasError: true,
      errorMessage: error?.message || String(error),
    };
  }

  componentDidCatch(error: any, errorInfo: any) {
    console.error('Greenart Mobile Error Boundary caught an error:', error, errorInfo);
  }

  handleReload = () => {
    this.setState({ hasError: false, errorMessage: '' });
    if (typeof window !== 'undefined' && window.location) {
      window.location.reload();
    }
  };

  render() {
    if (this.state.hasError) {
      return (
        <SafeAreaView style={styles.errorContainer}>
          <Text style={styles.errorHeader}>Application Notice</Text>
          <Text style={styles.errorSubtext}>{this.state.errorMessage}</Text>
          <TouchableOpacity style={styles.retryBtn} onPress={this.handleReload}>
            <Text style={styles.retryBtnText}>Reload Application</Text>
          </TouchableOpacity>
        </SafeAreaView>
      );
    }
    return this.props.children;
  }
}

const ErrorBoundary: any = SafeErrorBoundary;

// =========================================================================
// Main Application Component
// =========================================================================
function GreenartMobileApp() {
  const [activeTab, setActiveTab] = useState<MobileTab>('home');
  const [sellerWorkspaceVisited, setSellerWorkspaceVisited] = useState(false);
  useEffect(() => {
    if (activeTab === 'sell') setSellerWorkspaceVisited(true);
  }, [activeTab]);
  const [previousTab, setPreviousTab] = useState<MobileTab>('home');
  const [estimateStep, setEstimateStep] = useState<EstimateStep>('selection');

  // Selected Target Location & Zoning
  const [targetLat, setTargetLat] = useState<number>(11.0012);
  const [targetLng, setTargetLng] = useState<number>(77.0874);
  const [activeLocality, setActiveLocality] = useState<string>('Kannampalayam');
  const [activeDistrict, setActiveDistrict] = useState<string>('Coimbatore');
  const [landUsage, setLandUsage] = useState<number>(1);

  // Search & Navigation State
  const [showAdvancedCoords, setShowAdvancedCoords] = useState<boolean>(false);
  const [latInput, setLatInput] = useState<string>('11.0012');
  const [lngInput, setLngInput] = useState<string>('77.0874');
  const [homeSearchQuery, setHomeSearchQuery] = useState<string>('');
  const [searchTabQuery, setSearchTabQuery] = useState<string>('');
  const [mapZoom, setMapZoom] = useState<number>(15);

  // Valuation Calculation State
  const [loadingEstimate, setLoadingEstimate] = useState<boolean>(false);
  const [estimateError, setEstimateError] = useState<string | null>(null);
  const [estimate, setEstimate] = useState<AreaValuationResponse | null>(null);
  const [freshCategories, setFreshCategories] = useState<string[]>([]);
  const [nearbyAskingListings, setNearbyAskingListings] = useState<NearbyAskingListing[]>([]);
  const [nearbyAskingError, setNearbyAskingError] = useState<string | null>(null);
  const [loadingNearbyAsks, setLoadingNearbyAsks] = useState(false);

  // Real Valuation History (Session Saved Valuations)
  const [valuationHistory, setValuationHistory] = useState<ValuationHistoryItem[]>([]);

  // Auth & User Profile State
  const [currentUser, setCurrentUser] = useState<UserProfile | null>(null);
  const [isAuthenticated, setIsAuthenticated] = useState<boolean>(false);
  const [isInitializingSession, setIsInitializingSession] = useState<boolean>(true);
  const [landingAnimDone, setLandingAnimDone] = useState<boolean>(false);

  const review = useSellerReview(isAuthenticated ? currentUser?.id : undefined);
  const notice = sellerNotice(review.sellerStatus);
  const userId = currentUser?.id;
  const noticeId = notice?.id;
  const dismissal = useMemo(() => {
    if (!userId || !noticeId) return;
    const record = sellerDismissal(userId, noticeId);
    return record.isDismissed() ? undefined : record;
  }, [userId, noticeId]);
  const [dismissedReview, setDismissedReview] = useState<typeof dismissal>();
  const dismissReview = () => {
    setDismissedReview(dismissal);
    dismissal?.dismiss();
  };

  // Device Location State
  const [userDeviceLocation, setUserDeviceLocation] = useState<DeviceLocationResult | null>(null);
  const gpsRequest = useRef<AbortController | null>(null);
  useEffect(() => () => gpsRequest.current?.abort(), [activeTab]);
  const [isLocating, setIsLocating] = useState<boolean>(false);
  const [locationStatusMessage, setLocationStatusMessage] = useState<string | null>(null);

  // Initialize session on launch
  useEffect(() => {
    let isMounted = true;
    const unsubscribe = authService.subscribe((state: AuthState) => {
      if (!isMounted) return;
      setCurrentUser(state.user);
      setIsAuthenticated(state.isAuthenticated);
    });

    (async () => {
      try {
        await authService.initializeSession();
      } catch (err) {
        console.error('Session initialization error:', err);
      } finally {
        if (isMounted) {
          setIsInitializingSession(false);
        }
      }
    })();

    const reconnect = connection.onRecovered(() => {
      if (authService.getAccessToken()) void authService.initializeSession();
    });
    return () => {
      isMounted = false;
      unsubscribe();
      reconnect();
    };
  }, []);

  const handleLogout = async () => {
    await authService.logout();
    setIsAuthenticated(false);
  };

  const handleUseCurrentLocation = async () => {
    gpsRequest.current?.abort();
    const controller = new AbortController();
    gpsRequest.current = controller;
    const before = calculationSeqRef.current;
    setIsLocating(true);
    setLocationStatusMessage(null);
    try {
      const res = await locationService.requestForegroundLocation(controller.signal);
      if (controller.signal.aborted || before !== calculationSeqRef.current) return;
      if (!res.success) {
        setLocationStatusMessage(res.errorMessage);
        return;
      }

      const { latitude, longitude, accuracy } = res.location;
      gpsRequest.current = null;
      setIsLocating(false);
      handleSelectCoordinates(latitude, longitude, 'My Current Location');
      setUserDeviceLocation(res.location);
      setMapZoom(accuracy && accuracy <= 30 ? 18 : 16);
      if (!accuracy || accuracy > 20) {
        setLocationStatusMessage('Approximate location. Check the pin and drag it onto your property before valuing.');
      }

      // A place name is optional and must never reposition a GPS or manually adjusted pin.
      const selection = calculationSeqRef.current;
      const remote = await mobileApi.resolveLocation(latitude, longitude);
      const resolved = remote?.locality && remote.district && remote.state
        ? remote : await deviceLocationHint(latitude, longitude) ?? remote;
      if (selection !== calculationSeqRef.current || gpsRequest.current) return;
      if (resolved?.locality || resolved?.district) {
        setActiveLocality([resolved.locality, resolved.district].filter(Boolean).join(', '));
        if (resolved.locality && resolved.district && resolved.state) {
          resolvedValuationPin.current = { latitude, longitude, location: {
            locality: resolved.locality, district: resolved.district, state: resolved.state,
          } };
        }
      }
    } catch {
      if (!controller.signal.aborted && before === calculationSeqRef.current) {
        setLocationStatusMessage('Unable to retrieve location. Manual search is active.');
      }
    } finally {
      if (gpsRequest.current === controller) {
        gpsRequest.current = null;
        setIsLocating(false);
      }
    }
  };

  // Backend Data State (Clean state strictly loaded from verified backend)
  const [records, setRecords] = useState<LandRecordDto[]>([]);
  const [, setLoadingRecords] = useState<boolean>(false);
  const [localities, setLocalities] = useState<LocalityReference[]>([]);
  const [loadingLocalities, setLoadingLocalities] = useState<boolean>(false);
  const [backendHealth, setBackendHealth] = useState<HealthStatusResponse | null>(null);
  const [dailyUsage, setDailyUsage] = useState<DailyValuationUsage | null>(null);
  const [membershipRequested, setMembershipRequested] = useState(false);
  const [destination, setDestination] = useState<ReturnType<typeof linkDestination>>(null);
  useEffect(() => {
    if (Platform.OS === 'web') return;
    let live = true;
    const receive = ({ url }: { url: string }) => {
      const route = linkDestination(url);
      if (live && route) setDestination(route);
    };
    const listener = Linking.addEventListener('url', receive);
    void Linking.getInitialURL().then(url => { if (url) receive({ url }); }).catch(() => {});
    return () => { live = false; listener.remove(); };
  }, []);
  useEffect(() => {
    if (!isAuthenticated || !currentUser || !destination) return;
    if (destination === 'membership') setMembershipRequested(true);
    else setActiveTab(destination);
    setDestination(null);
  }, [isAuthenticated, currentUser, destination]);

  const usageOwner = useRef<string | null>(null);
  const recentResults = useRef(new Map<string, AreaValuationResponse>());
  const retryCheck = useRef<{ latitude: number; longitude: number; id: string } | null>(null);

  async function refreshUsage(signal?: AbortSignal) {
    const token = authService.getAccessToken();
    if (!token) return;
    try {
      const result = await mobileApi.getDailyUsage(token, signal);
      if (!signal?.aborted && token === authService.getAccessToken()) setDailyUsage(result);
    } catch {
      // A failed read cannot reset the server allowance.
    }
  }

  useEffect(() => {
    if (usageOwner.current !== (currentUser?.id ?? null)) {
      usageOwner.current = currentUser?.id ?? null;
      setDailyUsage(null);
      setMembershipRequested(false);
      recentResults.current.clear();
      retryCheck.current = null;
      setValuationHistory([]);
      setEstimate(null);
    }
    if (!isAuthenticated || !currentUser) return;
    const controller = new AbortController();
    if (activeTab === 'estimate' || activeTab === 'profile' || activeTab === 'home')
      void refreshUsage(controller.signal);
    const recovered = connection.onRecovered(() => void refreshUsage(controller.signal));
    let timer: ReturnType<typeof setTimeout> | undefined;
    if (dailyUsage?.resetAt) {
      const delay = Date.parse(dailyUsage.resetAt) - Date.now();
      if (delay > 0 && delay < 86_500_000) timer = setTimeout(() => void refreshUsage(controller.signal), delay + 250);
    }
    return () => { controller.abort(); recovered(); if (timer) clearTimeout(timer); };
  }, [isAuthenticated, currentUser?.id, activeTab, dailyUsage?.resetAt]);

  // Screen D: Server-Side Nearby Records State
  const [filterRecordSource, setFilterRecordSource] = useState<string>('All');
  const [recordsRadiusScope, setRecordsRadiusScope] = useState<'within1km' | 'all'>('within1km');
  const [nearbyRecords, setNearbyRecords] = useState<NearbyLandRecordDto[]>([]);
  const [loadingNearby, setLoadingNearby] = useState<boolean>(false);
  const [nearbyError, setNearbyError] = useState<string | null>(null);

  const { suggestions: homeGeocodingSuggestions, isLoading: isSearchingHomeGeocode, error: homeSearchError, retry: retryHomeSearch } = useLocalitySearch(homeSearchQuery);
  const { suggestions: searchTabGeocodingSuggestions, isLoading: isSearchingTabGeocode, error: tabSearchError, retry: retryTabSearch } = useLocalitySearch(searchTabQuery);
  const [resolvingPlaceId, setResolvingPlaceId] = useState<string | null>(null);
  const [selectionError, setSelectionError] = useState<{ tab: 'home' | 'search'; message: string } | null>(null);
  const selectionSequence = useRef(0);
  useEffect(() => setSelectionError(null), [homeSearchQuery, searchTabQuery]);

  // Request sequence trackers to discard stale responses and prevent duplicate submissions
  const calculationSeqRef = useRef<number>(0);
  const resolvedValuationPin = useRef<ConfirmedPin | null>(null);
  const valuationRequest = useRef<AbortController | null>(null);
  const valuationInFlight = useRef<{ latitude: number; longitude: number } | null>(null);
  useEffect(() => () => valuationRequest.current?.abort(), []);
  const nearbySeqRef = useRef<number>(0);

  // Marketplace, Document Vault & Valuation PDF State
  const [marketplaceListings, setMarketplaceListings] = useState<MarketplaceListing[]>([]);
  const [sellerListings, setSellerListings] = useState<{ ownerId: string; items: MarketplaceListing[] } | null>(null);
  const userSubmittedListings = sellerListings && sellerListings.ownerId === currentUser?.id ? sellerListings.items : [];
  const [selectedListing, setSelectedListing] = useState<MarketplaceListing | null>(null);
  const [detailModalVisible, setDetailModalVisible] = useState<boolean>(false);
  const [valuationPdfReport, setValuationPdfReport] = useState<ValuationPdfReport | null>(null);
  const [pdfModalVisible, setPdfModalVisible] = useState<boolean>(false);
  const [submittedEnquiries, setSubmittedEnquiries] = useState<ListingEnquiry[]>([]);
  const [favourites, setFavourites] = useState<any[]>([]);
  const [profileViewMode, setProfileViewMode] = useState<'overview' | 'vault' | 'enquiries'>('overview');

  const handleSelectListing = (listing: MarketplaceListing) => {
    setSelectedListing(listing);
    setDetailModalVisible(true);
  };

  const [sellerListingsLoading, setSellerListingsLoading] = useState(false);
  const [sellerListingsError, setSellerListingsError] = useState<string | null>(null);
  const sellerListingsRequest = useRef(0);
  const refreshSellerListings = async () => {
    const token = authService.getAccessToken();
    const ownerId = currentUser?.id;
    if (!token || !token.includes('.') || !ownerId) return;
    const request = ++sellerListingsRequest.current;
    setSellerListingsLoading(true);
    setSellerListingsError(null);
    const isCurrentRequest = () => request === sellerListingsRequest.current && token === authService.getAccessToken();
    try {
      const listings = await mobileApi.getSellerProperties(token);
      if (isCurrentRequest()) setSellerListings({ ownerId, items: listings });
    } catch (error) {
      if (isCurrentRequest()) setSellerListingsError(error instanceof Error ? error.message : 'Unable to load your listings.');
    } finally {
      if (isCurrentRequest()) setSellerListingsLoading(false);
    }
  };

  const handleToggleFavourite = async (listingId: string) => {
    const token = authService.getAccessToken();
    if (!token) {
      alert('Please sign in to save properties to your favourites.');
      return;
    }
    const alreadySaved = favourites.some((f) => f.listingId === listingId);
    try {
      if (alreadySaved) {
        await mobileApi.removeFavourite(listingId, token);
      } else {
        await mobileApi.addFavourite(listingId, token);
      }
      const updated = await mobileApi.getMyFavourites(token);
      setFavourites(updated);
    } catch (err: any) {
      alert(err?.message || 'Unable to update saved properties.');
    }
  };

  const handleSubmitEnquiry = async (enquiry: ListingEnquiry): Promise<boolean> => {
    const token = authService.getAccessToken();
    if (!token) {
      alert('You must be signed in to submit an enquiry.');
      return false;
    }
    try {
      await mobileApi.submitPropertyEnquiry(
        enquiry.listingId,
        enquiry.message,
        enquiry.offeredPriceTotal,
        token,
        true
      );
      const updated = await mobileApi.getBuyerEnquiries(token);
      setSubmittedEnquiries(updated.map((e: any) => ({
        id: e.id,
        listingId: e.listingId,
        listingTitle: e.listingTitle,
        buyerName: e.buyerName,
        buyerPhone: e.buyerPhone || '',
        offeredPriceTotal: e.offeredPriceTotal,
        message: e.message,
        submittedAt: e.submittedAtUtc,
        status: e.status,
      })));
      return true;
    } catch (err: any) {
      alert(err?.message || 'Failed to submit enquiry to server. Please try again.');
      return false;
    }
  };

  const currentUsageObj = LAND_USAGES.find((u) => u.id === landUsage) || LAND_USAGES[0];

  const handleGenerateValuationPdf = (category: AreaCategoryResult) => {
    if (!estimate || !category.central || !category.researchedUtc || category.origin === 'Live') return;
    const dates = (category.sources ?? []).map(source => source.observationDateUtc)
      .filter((date): date is string => date !== null).sort();
    if (!dates.length) return;
    const label = AREA_CATEGORY_LABELS[category.category];
    const report: ValuationPdfReport = {
      reportId: `GA-VAL-${new Date().getFullYear()}-TN-${Date.now()}`,
      generatedAt: new Date().toISOString(),
      targetLocation: {
        locality: estimate.locality ?? activeLocality,
        district: estimate.district ?? '',
        state: estimate.state ?? '',
        coordinates: estimate.selectedLocation,
      },
      landUsage: label,
      price: {
        ...category.central, lowPerCent: category.low?.perCent ?? null, highPerCent: category.high?.perCent ?? null,
        basis: 'AdvertisedAskingPrice', comparableLandCategory: label,
        latestObservationDate: dates[dates.length - 1], researchedAtUtc: category.researchedUtc,
      },
    };
    setValuationPdfReport(report);
    setPdfModalVisible(true);
  };

  // Android Hardware Back Button Handling
  useEffect(() => {
    if (Platform.OS !== 'android') return;

    const onBackPress = () => {
      if (activeTab === 'estimate' && estimateStep === 'result') {
        setEstimateStep('selection');
        return true;
      }
      if (activeTab === 'records' || activeTab === 'guideline') {
        setActiveTab(previousTab);
        return true;
      }
      if (activeTab !== 'home') {
        setActiveTab('home');
        return true;
      }
      return false;
    };

    const backHandler = BackHandler.addEventListener('hardwareBackPress', onBackPress);
    return () => backHandler.remove();
  }, [activeTab, estimateStep, previousTab]);

  // Synchronize marketplace, seller listings, favourites, and enquiries on tab switch and foreground resume
  useEffect(() => {
    const syncAll = async () => {
      try {
        const pub = await mobileApi.browsePublicProperties();
        setMarketplaceListings(pub);
      } catch { }

      const token = authService.getAccessToken();
      if (token && token.includes('.')) {
        try {
          void refreshSellerListings();
          const [favs, enqs] = await Promise.all([
            mobileApi.getMyFavourites(token),
            mobileApi.getBuyerEnquiries(token),
          ]);
          setFavourites(favs);
          setSubmittedEnquiries(enqs.map((e: any) => ({
            id: e.id,
            listingId: e.listingId,
            listingTitle: e.listingTitle,
            buyerName: e.buyerName,
            buyerPhone: e.buyerPhone || '',
            offeredPriceTotal: e.offeredPriceTotal,
            message: e.message,
            submittedAt: e.submittedAtUtc,
            status: e.status,
          })));
        } catch { }
      }
    };

    if (activeTab === 'marketplace' || activeTab === 'sell' || activeTab === 'profile') {
      void syncAll();
    }

    const appState = (RN as any).AppState;
    const sub = appState?.addEventListener?.('change', (nextState: string) => {
      if (nextState === 'active') {
        void syncAll();
      }
    });
    return () => sub?.remove?.();
  }, [activeTab]);

  // Initial Data Fetching with Resilient Fallback & Auto-Recovery (for Render cold starts)
  useEffect(() => {
    let isMounted = true;
    let loading = false;

    const initData = async () => {
      if (!isMounted || loading || connection.isOffline()) return;
      loading = true;
      try {
        const health = await mobileApi.getHealth();
        if (isMounted) {
          setBackendHealth(health);
        }
      } catch {
        if (isMounted) setBackendHealth({ status: 'Offline' });
      }

      setLoadingLocalities(true);
      try {
        const locs = await mobileApi.getLocalities();
        if (isMounted && locs) {
          setLocalities(locs);
        }
      } catch (err: any) {
        console.log('[App] Localities fallback active:', err?.message || err);
      } finally {
        if (isMounted) setLoadingLocalities(false);
      }

      setLoadingRecords(true);
      try {
        const recs = await mobileApi.getLandRecords();
        if (isMounted && recs && recs.length > 0) {
          setRecords(recs);
        }
      } catch (err: any) {
        console.log('[App] Land records fallback active:', err?.message || err);
      } finally {
        if (isMounted) setLoadingRecords(false);
      }

      // Live Marketplace Listings
      try {
        const liveListings = await mobileApi.browsePublicProperties();
        if (isMounted && liveListings) {
          setMarketplaceListings(liveListings);
        }
      } catch (err: any) {
        console.log('[App] Marketplace listings unavailable:', err?.message || err);
      }

      loading = false;
    };

    const unsubscribe = connection.onRecovered(() => void initData());
    void initData();
    return () => { isMounted = false; unsubscribe(); };
  }, []);

  // Fetch authenticated user's private listings and direct enquiries
  useEffect(() => {
    let isMounted = true;
    if (isAuthenticated) {
      const fetchUserData = async () => {
        const token = authService.getAccessToken();
        if (!token || !token.includes('.')) return;

        void refreshSellerListings();

        try {
          const [myFavs, myEnqs] = await Promise.all([
            mobileApi.getMyFavourites(token),
            mobileApi.getBuyerEnquiries(token),
          ]);
          if (isMounted) {
            setFavourites(myFavs);
            setSubmittedEnquiries(myEnqs.map((e: any) => ({
              id: e.id,
              listingId: e.listingId,
              listingTitle: e.listingTitle,
              buyerName: e.buyerName,
              buyerPhone: e.buyerPhone || '',
              offeredPriceTotal: e.offeredPriceTotal,
              message: e.message,
              submittedAt: e.submittedAtUtc,
              status: e.status,
            })));
          }
        } catch { }
      };
      fetchUserData();
    }
    return () => {
      isMounted = false;
    };
  }, [isAuthenticated]);

  // Server-side Proximity Fetching for Screen D
  const fetchNearbyRecords = async (lat: number, lng: number, scope: 'within1km' | 'all') => {
    const currentSeq = ++nearbySeqRef.current;
    setLoadingNearby(true);
    setNearbyError(null);
    try {
      const radius = scope === 'within1km' ? 1000 : 5000;
      const data = await mobileApi.getNearbyLandRecords(lat, lng, radius);
      if (nearbySeqRef.current !== currentSeq) return;
      setNearbyRecords(data);
    } catch (err: any) {
      if (nearbySeqRef.current !== currentSeq) return;
      console.log('[App] Proximity fetch error:', err?.message || err);
      setNearbyRecords([]);
      setNearbyError(err?.message || 'Unable to load nearby records from server.');
    } finally {
      if (nearbySeqRef.current === currentSeq) {
        setLoadingNearby(false);
      }
    }
  };

  useEffect(() => {
    if (activeTab === 'records') {
      fetchNearbyRecords(targetLat, targetLng, recordsRadiusScope);
    }
  }, [activeTab, targetLat, targetLng, recordsRadiusScope]);

  const handleSelectGeocodingSuggestion = async (suggestion: LocalitySuggestionDto, fromTab: 'home' | 'search') => {
    const sequence = ++selectionSequence.current;
    setResolvingPlaceId(suggestion.placeId);
    setSelectionError(null);
    try {
      const details = suggestion.deviceResult ?? await mobileApi.getLocalityDetails(suggestion.placeId);
      if (sequence !== selectionSequence.current) return;
      if (!details) throw new Error('This place could not be located. Choose another result or place the pin on the map.');
      handleSelectCoordinates(details.latitude, details.longitude, details.name, details);
      setActiveDistrict(details.district || '');
      searchHistoryService.addSearch({
        name: details.name,
        district: details.district || '',
        latitude: details.latitude,
        longitude: details.longitude,
        placeId: suggestion.placeId,
      });
      setHomeSearchQuery('');
      setSearchTabQuery('');
    } catch (error: any) {
      if (sequence === selectionSequence.current)
        setSelectionError({ tab: fromTab, message: error?.message || 'Could not locate this place. Please try again.' });
    } finally {
      if (sequence === selectionSequence.current) setResolvingPlaceId(null);
    }
  };

  // Coordinate & Locality Selection Handlers
  const handleSelectCoordinates = (lat: number, lng: number, localityName: string, resolved?: Partial<NonNullable<ConfirmedPin['location']>>) => {
    gpsRequest.current?.abort();
    setUserDeviceLocation(null);
    const { locality, district, state } = resolved ?? {};
    resolvedValuationPin.current = locality && district && state
      ? { latitude: lat, longitude: lng, location: { locality, district, state } }
      : null;
    setActiveDistrict('');
    calculationSeqRef.current++;
    valuationRequest.current?.abort();
    setFreshCategories([]);
    setNearbyAskingListings([]);
    setNearbyAskingError(null);
    setLoadingNearbyAsks(false);
    setEstimateError(null);
    setLoadingEstimate(false);
    setEstimate(null);
    setEstimateStep('selection');
    setTargetLat(lat);
    setTargetLng(lng);
    setLatInput(lat.toFixed(6));
    setLngInput(lng.toFixed(6));
    setActiveLocality(localityName);
    setLocationStatusMessage(null);
    setSelectionError(null);
    setHomeSearchQuery('');
    setSearchTabQuery('');
  };

  const [isLocatingAddress, setIsLocatingAddress] = useState<boolean>(false);
  const [addressLocateStatus, setAddressLocateStatus] = useState<string | null>(null);

  // Property details supplied by the user

  const handleLocateAddress = async (rawAddress: string) => {
    if (!rawAddress || !rawAddress.trim()) return;
    setIsLocatingAddress(true);
    setAddressLocateStatus('Locating address on Google Map...');

    try {
      const resolved = await geocodingService.geocodeAddress(rawAddress.trim());
      if (resolved) {
        handleSelectCoordinates(resolved.latitude, resolved.longitude, resolved.name, resolved);
        setActiveDistrict(resolved.district || '');
        setMapZoom(16); // Focus directly on the resolved address
        searchHistoryService.addSearch({
          name: resolved.name,
          district: resolved.district || '',
          latitude: resolved.latitude,
          longitude: resolved.longitude,
        });
        setAddressLocateStatus(`📍 Pin placed at: ${resolved.name} (${resolved.latitude.toFixed(6)}, ${resolved.longitude.toFixed(6)})`);
        setSearchTabQuery('');
        setHomeSearchQuery('');
      } else {
        setAddressLocateStatus(`Could not resolve "${rawAddress}". Try entering the nearby town or landmark.`);
      }
    } catch (err: any) {
      setAddressLocateStatus(err?.message || 'Location search is unavailable. Please try again.');
    } finally {
      setIsLocatingAddress(false);
      setTimeout(() => setAddressLocateStatus(null), 6000);
    }
  };

  const handleSelectLocalityRef = (loc: LocalityReference) => {
    handleSelectCoordinates(loc.latitude, loc.longitude, loc.name);
    setActiveDistrict(loc.district);
    searchHistoryService.addSearch({
      name: loc.name,
      district: loc.district,
      latitude: loc.latitude,
      longitude: loc.longitude,
    });
    setHomeSearchQuery('');
    setSearchTabQuery('');
  };

  const handleManualCoordSubmit = () => {
    const lat = parseFloat(latInput);
    const lng = parseFloat(lngInput);
    if (isNaN(lat) || isNaN(lng)) {
      setEstimateError('Please enter valid numeric coordinates.');
      return;
    }
    handleSelectCoordinates(lat, lng, 'Custom Coordinates');
    void executeCalculation(lat, lng);
  };

  // Valuation Calculation Action
  const executeCalculation = async (lat: number = targetLat, lng: number = targetLng) => {
    const previous = retryCheck.current;
    const requestId = previous?.latitude === lat && previous.longitude === lng ? previous.id : randomUUID();
    if (valuationInFlight.current?.latitude === lat && valuationInFlight.current.longitude === lng &&
        !valuationRequest.current?.signal.aborted) return;
    valuationInFlight.current = { latitude: lat, longitude: lng };
    valuationRequest.current?.abort();
    const controller = new AbortController();
    valuationRequest.current = controller;
    retryCheck.current = { latitude: lat, longitude: lng, id: requestId };
    const currentSeq = ++calculationSeqRef.current;
    const isCurrent = () => !controller.signal.aborted && currentSeq === calculationSeqRef.current;
    const resolvedPin = resolvedValuationPin.current;
    const pin = resolvedPin?.latitude === lat && resolvedPin.longitude === lng
      ? resolvedPin : { latitude: lat, longitude: lng };
    setLoadingEstimate(true);
    setEstimateError(null);
    setEstimate(null);
    setFreshCategories([]);
    setNearbyAskingListings([]);
    setNearbyAskingError(null);
    setLoadingNearbyAsks(true);
    setEstimateStep('result');
    setActiveTab('estimate');

    void mobileApi.getNearbyAskingListings(pin, controller.signal).then(listings => {
      if (isCurrent()) setNearbyAskingListings(listings);
    }).catch(() => {
      if (isCurrent()) setNearbyAskingError('Nearby property listings could not be loaded.');
    }).finally(() => {
      if (isCurrent()) setLoadingNearbyAsks(false);
    });

    const pending = new Set<string>();
    const fresh = new Set<string>();
    const deadline = Date.now() + 6 * 60_000;
    const categoryIds = { Residential: 1, Commercial: 2, AgriculturalWet: 3, AgriculturalDry: 4, Industrial: 5 };
    let delay = 5000;
    try {
      const token = authService.getAccessToken();
      if (!token) throw new Error('Sign in again to check the market price.');
      while (isCurrent()) {
        let result: AreaValuationResponse;
        try {
          result = await mobileApi.getAreaValuation(pin, token, controller.signal, requestId);
        } catch (error) {
          if (error instanceof ValuationRequestError && ['ValuationRequestPending', 'DuplicateRequestInFlight'].includes(error.code ?? '') &&
            isCurrent() && Date.now() + delay < deadline) {
            await new Promise(resolve => setTimeout(resolve, delay));
            delay = Math.min(delay * 2, 30000);
            continue;
          }
          throw error;
        }
        if (!isCurrent()) return;
        const running = result.categories.filter(row => row.status === 'Queued' || row.status === 'Running');
        running.forEach(row => pending.add(row.category));
        const available = result.categories.filter(row => row.status === 'Available' && row.central && row.origin !== 'Live');
        available.forEach(row => { if (pending.has(row.category)) fresh.add(row.category); });
        setFreshCategories([...fresh]);
        setEstimate(result);
        setLoadingEstimate(false);
        if (available.length) {
          const entries: ValuationHistoryItem[] = available.map(row => ({
            id: `${lat}:${lng}:${row.category}:${row.lastUpdatedUtc}`,
            locality: result.locality ?? 'Selected pin', district: result.district ?? '',
            targetLat: lat, targetLng: lng, landUsage: categoryIds[row.category],
            landUsageLabel: AREA_CATEGORY_LABELS[row.category],
            ratePerCent: row.central!.perCent, ratePerSqFt: row.central!.perSqFt,
            basis: 'AdvertisedAskingPrice',
            calculatedAt: new Date(row.lastUpdatedUtc!).toLocaleDateString('en-IN', { timeZone: 'Asia/Kolkata' }),
          }));
          setValuationHistory(previous => [...entries, ...previous.filter(old => !entries.some(entry =>
            old.targetLat === lat && old.targetLng === lng && old.landUsage === entry.landUsage))].slice(0, 20));
        }
        if (result.categories.some(row => row.status === 'Available' && row.central)) {
          retryCheck.current = null;
          if (available.length) {
            recentResults.current.set(`${lat}:${lng}`, result);
            while (recentResults.current.size > 20)
              recentResults.current.delete(recentResults.current.keys().next().value!);
          }
          break;
        }
        if (!running.length) { retryCheck.current = null; break; }
        if (Date.now() + delay > deadline) {
          setEstimateError('Research is still pending. Check again later for updated rates.');
          break;
        }
        await new Promise(resolve => setTimeout(resolve, delay));
        delay = Math.min(delay * 2, 30000);
      }
    } catch (err: unknown) {
      if (isCurrent()) {
        if (err instanceof ValuationRequestError && err.code === 'DailyValuationLimit') setMembershipRequested(true);
        setEstimateError(err instanceof Error ? err.message : 'Area valuation could not be loaded.');
      }
    } finally {
      if (valuationRequest.current === controller) valuationInFlight.current = null;
      if (isCurrent()) {
        setLoadingEstimate(false);
        void refreshUsage();
      }
    }
  };

  const openNearbyListing = async (id: string) => {
    const request = valuationRequest.current;
    try {
      const listing = await mobileApi.getPublishedListing(id, request?.signal);
      if (request === valuationRequest.current && !request?.signal.aborted) handleSelectListing(listing);
    } catch (err: unknown) {
      if (request === valuationRequest.current && !request?.signal.aborted)
        alert(err instanceof Error ? err.message : 'This property could not be opened.');
    }
  };

  // Search Autocomplete filtering
  const filterSuggestionsByText = (text: string) => {
    const q = text.toLowerCase().trim();
    if (!q) return [];
    return localities.filter(
      (loc) => loc.name.toLowerCase().includes(q) || loc.district.toLowerCase().includes(q)
    );
  };

  const homeFilteredSuggestions = filterSuggestionsByText(homeSearchQuery);
  const searchTabFilteredSuggestions = filterSuggestionsByText(searchTabQuery);

  // Screen D filtered nearby records
  const displayedNearbyRecords = nearbyRecords.filter((r) => {
    if (filterRecordSource === 'All') return true;
    return r.sourceCategory === filterRecordSource;
  });
  const nearbyWithin1kmCount = nearbyRecords.filter((r) => r.distanceMeters <= 1000).length;

  // Proximity count within 1,000m of targetLat, targetLng
  const pinRecordsWithin1km = useMemo(() => {
    return records.filter((r) => {
      const dLat = ((r.latitude - targetLat) * Math.PI) / 180;
      const dLon = ((r.longitude - targetLng) * Math.PI) / 180;
      const a =
        Math.sin(dLat / 2) * Math.sin(dLat / 2) +
        Math.cos((targetLat * Math.PI) / 180) *
        Math.cos((r.latitude * Math.PI) / 180) *
        Math.sin(dLon / 2) *
        Math.sin(dLon / 2);
      const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
      const distance = 6371000 * c;
      return distance <= 1000;
    }).length;
  }, [records, targetLat, targetLng]);

  if (!landingAnimDone) {
    return (
      <AnimatedMapLandingScreen
        onAnimationComplete={() => setLandingAnimDone(true)}
        minDurationMs={2400}
        isReady={!isInitializingSession}
      />
    );
  }

  if (!isAuthenticated) {
    return (
      <SafeAreaView style={styles.container}>
        <StatusBar barStyle="dark-content" backgroundColor="#FAF8FC" />
        <AuthGatewayScreen
          onSuccess={() => {
            setIsAuthenticated(true);
          }}
        />
      </SafeAreaView>
    );
  }

  return (
    <SafeAreaView edges={['top', 'left', 'right']} style={[styles.container, { backgroundColor: '#FFFFFF' }]}>
      <StatusBar barStyle="dark-content" backgroundColor="#FFFFFF" />

      <MembershipProvider key={currentUser?.id} user={currentUser?.id}>
      <KeyboardAvoidingView
        style={{ flex: 1 }}
        behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      >
        {/* Compact Branded App Header */}
        <AppHeader
          isHealthy={backendHealth?.status === 'Healthy'}
          healthStatus={backendHealth?.status}
          user={currentUser}
          onPressProfile={() => {
            setPreviousTab(activeTab);
            setActiveTab('profile');
          }}
        />

        {notice && dismissal && dismissal !== dismissedReview && !detailModalVisible && !pdfModalVisible && !membershipRequested && (
          <RN.Modal
            transparent
            animationType="fade"
            onRequestClose={dismissReview}
          >
            <View style={{ flex: 1, justifyContent: 'center', alignItems: 'center', padding: 20, backgroundColor: 'rgba(23, 9, 38, 0.55)' }}>
              <View accessibilityViewIsModal style={{ width: '100%', maxWidth: 420, maxHeight: '80%', backgroundColor: '#FFFFFF', borderRadius: 20, padding: 22, gap: 16 }}>
                <Text accessibilityRole="header" style={{ color: '#320950', fontSize: 21, fontWeight: '700' }}>
                  {notice.title}
                </Text>
                <RN.ScrollView style={{ flexShrink: 1, flexGrow: 0 }}>
                  <Text accessibilityRole="alert" selectable style={{ color: '#35294A', fontSize: 16, lineHeight: 24 }}>
                    {notice.message}
                  </Text>
                </RN.ScrollView>
                <TouchableOpacity
                  accessibilityRole="button"
                  onPress={dismissReview}
                  style={{ backgroundColor: '#420B69', borderRadius: 12, padding: 14, alignItems: 'center' }}
                >
                  <Text style={{ color: '#FFFFFF', fontWeight: '700', fontSize: 16 }}>Got it</Text>
                </TouchableOpacity>
              </View>
            </View>
          </RN.Modal>
        )}

        {/* Screen Viewport Container */}
        <View style={styles.screenContainer}>
          {activeTab === 'home' && (
            <HomeScreen
              homeSearchQuery={homeSearchQuery}
              setHomeSearchQuery={setHomeSearchQuery}
              isSearchingHomeGeocode={isSearchingHomeGeocode}
              homeGeocodingSuggestions={homeGeocodingSuggestions}
              searchError={selectionError?.tab === 'home' ? selectionError.message : homeSearchError}
              onRetrySearch={retryHomeSearch}
              homeFilteredSuggestions={homeFilteredSuggestions}
              resolvingPlaceId={resolvingPlaceId}
              handleSelectGeocodingSuggestion={handleSelectGeocodingSuggestion}
              handleSelectLocalityRef={handleSelectLocalityRef}
              activeLocality={activeLocality}
              targetLat={targetLat}
              targetLng={targetLng}
              currentUsageObj={currentUsageObj}
              handleSelectCoordinates={handleSelectCoordinates}
              executeCalculation={(lat, lng) => { void executeCalculation(lat, lng); }}
              setActiveTab={setActiveTab}
              setEstimateStep={setEstimateStep}
              setPreviousTab={setPreviousTab}
              marketplaceListings={marketplaceListings}
              onSelectListing={handleSelectListing}
            />
          )}

          {activeTab === 'search' && (
            <LocationExplorerScreen
              searchTabQuery={searchTabQuery}
              setSearchTabQuery={setSearchTabQuery}
              isSearchingTabGeocode={isSearchingTabGeocode}
              searchTabGeocodingSuggestions={searchTabGeocodingSuggestions}
              searchError={selectionError?.tab === 'search' ? selectionError.message : tabSearchError}
              onRetrySearch={retryTabSearch}
              searchTabFilteredSuggestions={searchTabFilteredSuggestions}
              resolvingPlaceId={resolvingPlaceId}
              handleSelectGeocodingSuggestion={handleSelectGeocodingSuggestion}
              handleSelectLocalityRef={handleSelectLocalityRef}
              handleSelectCoordinates={handleSelectCoordinates}
              activeLocality={activeLocality}
              targetLat={targetLat}
              targetLng={targetLng}
              mapZoom={mapZoom}
              setMapZoom={setMapZoom}
              records={records}
              pinRecordsWithin1km={pinRecordsWithin1km}
              currentUsageObj={currentUsageObj}
              executeCalculation={(lat, lng) => { void executeCalculation(lat, lng); }}
              loadingEstimate={loadingEstimate}
              landUsage={landUsage}
              localities={localities}
              loadingLocalities={loadingLocalities}
              onUseCurrentLocation={handleUseCurrentLocation}
              isLocating={isLocating}
              userDeviceLocation={userDeviceLocation}
              locationStatusMessage={locationStatusMessage}
              onLocateAddress={handleLocateAddress}
              isLocatingAddress={isLocatingAddress}
              addressLocateStatus={addressLocateStatus}
            />
          )}

          {activeTab === 'estimate' && (
            <ValuationScreen
              estimateStep={estimateStep}
              setEstimateStep={setEstimateStep}
              activeLocality={activeLocality}
              activeDistrict={activeDistrict}
              targetLat={targetLat}
              targetLng={targetLng}
              showAdvancedCoords={showAdvancedCoords}
              setShowAdvancedCoords={setShowAdvancedCoords}
              latInput={latInput}
              setLatInput={setLatInput}
              lngInput={lngInput}
              setLngInput={setLngInput}
              handleManualCoordSubmit={handleManualCoordSubmit}
              executeCalculation={executeCalculation}
              loadingEstimate={loadingEstimate}
              estimateError={estimateError}
              estimate={estimate}
              handleGenerateValuationPdf={handleGenerateValuationPdf}
              setActiveTab={setActiveTab}
              nearbyAskingListings={nearbyAskingListings}
              nearbyAskingError={nearbyAskingError}
              loadingNearbyAsks={loadingNearbyAsks}
              freshCategories={freshCategories}
              usageLabel={dailyUsage ? remainingChecksLabel(dailyUsage) : undefined}
              onExplorePremium={dailyUsage && !dailyUsage.freeRemaining && !dailyUsage.paidRemaining
                ? () => setMembershipRequested(true) : undefined}
              onSelectListing={openNearbyListing}
            />
          )}

          {activeTab === 'history' && (
            <HistoryScreen
              valuationHistory={valuationHistory}
              setValuationHistory={setValuationHistory}
              onStartValuation={() => {
                setActiveTab('estimate');
                setEstimateStep('selection');
              }}
              onOpenValuation={item => {
                handleSelectCoordinates(item.targetLat, item.targetLng, item.locality);
                setActiveDistrict(item.district);
                setLandUsage(item.landUsage);
                const saved = recentResults.current.get(`${item.targetLat}:${item.targetLng}`);
                valuationRequest.current?.abort();
                setEstimate(saved ?? null);
                setEstimateError(saved ? null : 'This recent result is no longer available. Choose Check market prices to start a new check.');
                setLoadingEstimate(false);
                setLoadingNearbyAsks(false);
                setNearbyAskingListings([]);
                setNearbyAskingError(null);
                setFreshCategories([]);
                setEstimateStep('result');
                setActiveTab('estimate');
              }}
            />
          )}

          {activeTab === 'profile' && (
            <ClientPortalScreen
              profileViewMode={profileViewMode}
              setProfileViewMode={setProfileViewMode}
              submittedEnquiries={submittedEnquiries}
              usage={dailyUsage}
              onRefreshUsage={() => void refreshUsage()}
              setActiveTab={setActiveTab}
              setPreviousTab={setPreviousTab}
              currentUser={currentUser}
              onLogout={handleLogout}
              favourites={favourites}
              onRemoveFavourite={(listingId) => { void handleToggleFavourite(listingId); }}
              onOpenFavouriteListing={(listingId) => {
                const match = marketplaceListings.find((l) => l.id === listingId);
                if (match) handleSelectListing(match);
              }}
            />
          )}

          {activeTab === 'records' && (
            <NearbyRecordsSubScreen
              previousTab={previousTab}
              setActiveTab={setActiveTab}
              activeLocality={activeLocality}
              targetLat={targetLat}
              targetLng={targetLng}
              displayedNearbyRecords={displayedNearbyRecords}
              recordsRadiusScope={recordsRadiusScope}
              setRecordsRadiusScope={setRecordsRadiusScope}
              nearbyRecords={nearbyRecords}
              nearbyWithin1kmCount={nearbyWithin1kmCount}
              filterRecordSource={filterRecordSource}
              setFilterRecordSource={setFilterRecordSource}
              loadingNearby={loadingNearby}
              nearbyError={nearbyError}
              fetchNearbyRecords={fetchNearbyRecords}
            />
          )}

          {activeTab === 'guideline' && (
            <GuidelineSubScreen
              previousTab={previousTab}
              setActiveTab={setActiveTab}
              localities={localities}
              loadingLocalities={loadingLocalities}
            />
          )}

          {activeTab === 'marketplace' && (
            <PlotMarketplaceView
              listings={marketplaceListings}
              onSelectListing={handleSelectListing}
              favouriteIds={favourites.map((f) => f.listingId)}
              onToggleFavourite={(listingId) => { void handleToggleFavourite(listingId); }}
              onRequestValuationForLocality={(loc) => {
                setActiveLocality(loc);
                setActiveTab('estimate');
                setEstimateStep('selection');
              }}
            />
          )}

          {(sellerWorkspaceVisited || activeTab === 'sell') && (
            <View style={[{ flex: 1 }, activeTab !== 'sell' && { display: 'none' }]}>
              <SellLandFlowView review={review} key={currentUser?.id} visible={activeTab === 'sell'}
                listingsLoading={sellerListingsLoading} listingsError={sellerListingsError}
                userListings={userSubmittedListings} onSelectListing={handleSelectListing} currentUser={currentUser}
                onRefreshSellerListings={refreshSellerListings} />
            </View>
          )}
        </View>

        {currentUser && membershipRequested && <MembershipLimit dismiss={() => setMembershipRequested(false)} />}

        {/* Institutional Modals */}
        <PlotDetailModal
          listing={selectedListing}
          visible={detailModalVisible}
          onClose={() => setDetailModalVisible(false)}
          onSubmitEnquiry={handleSubmitEnquiry}
          isFavourite={!!selectedListing && favourites.some((f) => f.listingId === selectedListing.id)}
          onToggleFavourite={(listingId) => { void handleToggleFavourite(listingId); }}
          currentUserName={currentUser?.fullName || ''}
          currentUserPhone={currentUser?.phoneNumber || ''}
          onOpenValuation={(loc, coords) => {
            handleSelectCoordinates(coords.latitude, coords.longitude, loc);
            setActiveTab('estimate');
          }}
        />

        <ValuationPdfModal
          report={valuationPdfReport}
          visible={pdfModalVisible}
          onClose={() => setPdfModalVisible(false)}
        />

        {/* Floating Bottom Navigation */}
        <FloatingBottomNav
          activeTab={activeTab}
          onSelectTab={(tab) => {
            if (tab === 'estimate') {
              setEstimateStep('selection');
            }
            setActiveTab(tab);
          }}
        />
      </KeyboardAvoidingView>
      </MembershipProvider>
    </SafeAreaView>
  );
}

// =========================================================================
// Root Export with Error Boundary & Platform Metrics
// =========================================================================
const WEB_INITIAL_METRICS = {
  insets: { top: 0, left: 0, right: 0, bottom: 0 },
  frame: {
    x: 0,
    y: 0,
    width: typeof window !== 'undefined' ? window.innerWidth : 412,
    height: typeof window !== 'undefined' ? window.innerHeight : 922,
  },
};

export default function App() {
  const brokerId = Platform.OS === 'web' && typeof window !== 'undefined'
    ? new URLSearchParams(window.location.search).get('broker') : null;
  return (
    <AppFontLoader><SafeAreaProvider initialMetrics={Platform.OS === 'web' ? WEB_INITIAL_METRICS : undefined}>
      <ErrorBoundary>
        {brokerId ? <PublicBrokerProfile id={brokerId} /> : __DEV__ && process.env.EXPO_PUBLIC_VALUATION_FIXTURES === '1' ? <DevelopmentValuationPreview /> : <AppUpdateGate><GreenartMobileApp /><ConnectionStatus /></AppUpdateGate>}
      </ErrorBoundary>
    </SafeAreaProvider></AppFontLoader>
  );
}

// =========================================================================
// Root Layout Styles
// =========================================================================
const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: '#F7F7FA',
  },
  screenContainer: {
    flex: 1,
  },
  errorContainer: {
    flex: 1,
    backgroundColor: '#F7F7FA',
    justifyContent: 'center',
    alignItems: 'center',
    padding: 24,
  },
  errorHeader: {
    fontSize: 18,
    fontWeight: '800',
    color: '#0F172A',
    marginBottom: 8,
  },
  errorSubtext: {
    fontSize: 13,
    color: '#64748B',
    textAlign: 'center',
    lineHeight: 18,
    marginBottom: 20,
    maxWidth: 280,
  },
  retryBtn: {
    backgroundColor: '#240046',
    borderRadius: 12,
    paddingVertical: 12,
    paddingHorizontal: 24,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  retryBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '700',
  },
  launchLoadingContainer: {
    flex: 1,
    backgroundColor: '#240046',
    alignItems: 'center',
    justifyContent: 'center',
    padding: 24,
  },
  launchBadgeOuter: {
    width: 104,
    height: 104,
    borderRadius: 52,
    borderWidth: 3,
    borderColor: '#D4AF37',
    alignItems: 'center',
    justifyContent: 'center',
    marginBottom: 20,
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 6 },
    shadowOpacity: 0.35,
    shadowRadius: 10,
    elevation: 8,
  },
  launchBadgeInner: {
    width: 90,
    height: 90,
    borderRadius: 45,
    backgroundColor: '#3C096C',
    borderWidth: 1.5,
    borderColor: '#FDE68A',
    alignItems: 'center',
    justifyContent: 'center',
  },
  launchLetterG: {
    fontSize: 50,
    fontWeight: '800',
    color: '#D4AF37',
    fontFamily: Platform.OS === 'ios' ? 'Georgia' : 'serif',
    marginTop: -2,
  },
  launchBrandTitle: {
    fontSize: 19,
    fontWeight: '800',
    color: '#FFFFFF',
    letterSpacing: 2,
    marginBottom: 8,
  },
  launchPill: {
    paddingHorizontal: 14,
    paddingVertical: 5,
    borderRadius: 20,
    backgroundColor: '#30005C',
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  launchPillText: {
    fontSize: 11,
    fontWeight: '700',
    color: '#D4AF37',
    letterSpacing: 1,
  },
});
