import type { BrokerCard, BrokerCardInput, PremiumMembership, PremiumPaymentRecord, PremiumSubscription } from '@greenart/shared-types';
import type { DailyValuationUsage, DayPassTransaction } from '@greenart/shared-types';
import { connection, MobileApiError, safeApiFailure } from './apiErrors';
import type { AppPlatform } from '@greenart/shared-types';
import type { DocumentSubmission, DocumentType, LiveMarketPrice } from '@greenart/shared-types';

export interface BrokerPriceRange {
  researchId: string; locality: string; district: string; landUsage: string; roadAccess: string;
  coverageRadiusMeters: number; lowPerCent: number; highPerCent: number; lowPerSqFt: number;
  highPerSqFt: number; observationCount: number; reviewedAtUtc: string; validUntilUtc: string;
  label: string; notice: string;
}

export interface MarketPriceRange extends Omit<BrokerPriceRange, 'reviewedAtUtc'> {
  basis: 'AiSuggested' | 'BrokerReviewed';
  reviewedAtUtc: string | null; generatedAtUtc: string | null; providers: string[];
  observations?: (Omit<SaleObservation, 'id' | 'sourceReference' | 'coordinates' | 'distanceMeters' | 'landUsage'> & {
    sourceName: string; sourceUrl: string; landCategory: number; latitude?: number; longitude?: number; distanceMeters: number | null;
  })[];
  sourceCount?: number; evidenceUrl?: string | null; reviewStatus?: string; groundingStatus?: string; typicalPerCent?: number | null;
}

interface LiveValuationLocation {
  targetCoordinates: { latitude: number; longitude: number };
  locality: string;
  district: string;
}

export type LiveMarketValuationResponse = LiveValuationLocation & (
  | { status: 'Success'; price: LiveMarketPrice }
  | { status: 'NoLiveMarketData'; price: null; message: string; unavailableReason?: string }
);

export interface LiveValuationInput {
  latitude: number;
  longitude: number;
  locality: string;
  district: string;
  landUsage?: number;
  area?: number;
  areaUnit?: string;
}

export interface ValuationLocation { locality: string; district: string; state: string }
export interface ConfirmedPin { latitude: number; longitude: number; location?: ValuationLocation }

export const AREA_CATEGORIES = ['Residential', 'Commercial', 'AgriculturalDry', 'AgriculturalWet', 'Industrial'] as const;
export type AreaCategory = typeof AREA_CATEGORIES[number];
export const AREA_CATEGORY_LABELS: Record<AreaCategory, string> = {
  Residential: 'Residential land', Commercial: 'Commercial land', AgriculturalDry: 'Agricultural dry land',
  AgriculturalWet: 'Agricultural wet land', Industrial: 'Industrial land',
};
export interface AreaRate { perCent: number; perSqFt: number; perAcre: number }
export interface ExtentValue {
  label: string;
  extentInCents: number;
  lowTotalInr: number | null;
  centralTotalInr: number | null;
  highTotalInr: number | null;
}
export interface AreaCategoryResult {
  category: AreaCategory;
  status: 'Available' | 'Queued' | 'Running' | 'Unavailable';
  central: AreaRate | null;
  low: AreaRate | null;
  high: AreaRate | null;
  sourceCategory: 'AdvertisedAskingPrice' | 'VerifiedTransactions' | 'MixedMarketEvidence' | 'ClaudeIndicativeEstimate' | null;
  provider?: string | null;
  researchedUtc: string | null;
  lastUpdatedUtc: string | null;
  expiresUtc: string | null;
  origin: 'Cache' | 'Live' | 'Fixture' | null;
  limitation: string | null;
  coverage?: { policy?: string; researchDate?: string; twoKeyVerified?: boolean } | null;
  reliability?: string | null;
  sources: { source: string; url: string; observationDateUtc: string | null; licenseUrl?: string | null }[] | null;
  extentValues?: ExtentValue[] | null;
  totalCandidateCount?: number | null;
  rejectedComparablesCount?: number | null;
  estimateComparablesCount?: number | null;
  rejectionReasons?: string[] | null;
  usableComparablesCount?: number | null;
  localityScope?: string | null;
  evidenceType?: string | null;
  confidenceLimitation?: string | null;
}
export interface DevelopmentAssessment {
  status: string;
  summary?: string | null;
  confidence?: string | null;
  growthIndicators?: string[];
  sources?: { source: string; url: string; observationDateUtc?: string | null; licenseUrl?: string | null }[];
}
export interface NearbyComparison {
  title?: string | null;
  landCategory?: string | null;
  evidenceType?: string | null;
  localityScope?: string | null;
  isValidatedEvidence?: boolean | null;
  normalizedPricePerCentInr?: number | null;
  locality?: string | null;
  landType?: string | null;
  approximateDistance?: string | null;
  propertyExtent?: string | null;
  totalAskingPriceInr?: number | null;
  originalPriceUnit?: string | null;
  sourceUrl?: string | null;
  listingDate?: string | null;
}
export interface MarketConsiderations {
  askingPriceSummary?: string | null;
  indicativeMarketValue?: string | null;
  expectedSellingPrice?: string | null;
  buyerNegotiation?: string | null;
  sellerPricing?: string | null;
}
export interface AreaContextSummary {
  status: string;
  summaryText?: string | null;
  highlights?: string[];
}
export interface AreaValuationResponse {
  selectedLocation: ConfirmedPin;
  locality: string | null;
  taluk: string | null;
  district: string | null;
  state: string | null;
  categories: AreaCategoryResult[];
  isSynthetic?: boolean;
  researchDate?: string | null;
  cacheStatus?: 'Saved' | 'OlderResearch' | null;
  currency?: string | null;
  priceBasis?: string | null;
  developmentAssessment?: DevelopmentAssessment | null;
  nearbyComparisons?: NearbyComparison[] | null;
  locationAdvantages?: string[] | null;
  marketConsiderations?: MarketConsiderations | null;
  areaContext?: AreaContextSummary | null;
  landLens?: {
    guidelinePerSqFt: number | null;
    guidelinePerCent: number | null;
    classification: string | null;
    status: string;
    marketStatus: string;
  } | null;
}
export interface NearbyAskingListing {
  id: string; title: string; locality: string; district: string; taluk: string | null;
  landUsage: string | null; extentCent: number; extentSqFt: number;
  askingPriceTotal: number; askingRatePerCent: number;
}

export interface PublicResearchEvidence {
  researchId: string; locality: string; district: string; researchStatus: string; reviewStatus: string; groundingStatus: string;
  sourceCategory: string; searchAttributionHtml: string; limitations: string[];
  evidence: {
    id: string; sourceName: string; sourceUrl: string; sourceCategory: string; verificationStatus: string;
    observationDate: string | null; retrievedAtUtc: string; locationDescription: string; distanceMeters: number | null;
    originalArea: number; originalAreaUnit: string; originalAskingPrice: number; ratePerCent: number | null; ratePerSqFt: number | null
  }[];
}
function validateMarketPriceRange(range: MarketPriceRange | null): void {
  if (range?.basis === 'AiSuggested' && (range.groundingStatus !== 'AuthorizedSourcesRetrieved' || range.reviewStatus !== 'PassedEvidenceReview' || (range.sourceCount ?? 0) < 1))
    throw new ApiUnavailableError('Saved AI output has insufficient grounded evidence. Use the updated research workflow.');
  if (range != null && (!['AiSuggested', 'BrokerReviewed'].includes(range.basis) ||
    !Number.isFinite(range.lowPerCent) || !Number.isFinite(range.highPerCent) || range.lowPerCent <= 0 || range.highPerCent < range.lowPerCent ||
    !Number.isFinite(range.lowPerSqFt) || !Number.isFinite(range.highPerSqFt) || range.lowPerSqFt <= 0 || range.highPerSqFt < range.lowPerSqFt)) {
    throw new ApiUnavailableError('The saved price range could not be validated.');
  }
}

// Centralized Typed API Client for Greenart Mobile Application
import { Platform, NativeModules } from 'react-native';
import Constants from 'expo-constants';

import type { MarketplaceListing, SellerStatusDto, SellerType } from '@greenart/shared-types';
import { LandUsageType, ListingStatus, normalizeListingStatus, normalizeListingSaleStatus, SellerStatus, SellerType as SellerTypeEnum } from '@greenart/shared-types';

const toBackendSellerType = (value: SellerType | string | number): number => {
  if (typeof value === 'number') return value;
  switch (value) {
    case SellerTypeEnum.Promoter:
    case 'Promoter':
      return 1;
    case SellerTypeEnum.LicensedAgent:
    case 'LicensedAgent':
      return 2;
    default:
      return 0;
  }
};

const normalizeSellerTypeValue = (raw: unknown): SellerType => {
  if (raw === 1 || raw === '1' || raw === 'Promoter') return SellerTypeEnum.Promoter;
  if (raw === 2 || raw === '2' || raw === 'LicensedAgent') return SellerTypeEnum.LicensedAgent;
  return SellerTypeEnum.IndividualOwner;
};

const normalizeSellerStatusValue = (raw: unknown): SellerStatus => {
  if (typeof raw === 'string') {
    const t = raw.trim();
    if (t === 'PendingReview' || t === '1') return SellerStatus.PendingReview;
    if (t === 'NeedsInformation' || t === '2') return SellerStatus.NeedsInformation;
    if (t === 'Approved' || t === '3') return SellerStatus.Approved;
    if (t === 'Rejected' || t === '4') return SellerStatus.Rejected;
    if (t === 'Suspended' || t === '5') return SellerStatus.Suspended;
    return SellerStatus.NotApplied;
  }
  switch (raw) {
    case 1: return SellerStatus.PendingReview;
    case 2: return SellerStatus.NeedsInformation;
    case 3: return SellerStatus.Approved;
    case 4: return SellerStatus.Rejected;
    case 5: return SellerStatus.Suspended;
    default: return SellerStatus.NotApplied;
  }
};

const normalizeSellerStatusDto = (dto: any): SellerStatusDto => {
  if (!dto || typeof dto !== 'object') {
    return { status: SellerStatus.NotApplied };
  }
  const app = dto.application && typeof dto.application === 'object'
    ? {
      ...dto.application,
      status: normalizeSellerStatusValue(dto.application.status),
      details: dto.application.details
        ? { ...dto.application.details, sellerType: normalizeSellerTypeValue(dto.application.details.sellerType) }
        : dto.application.details,
    }
    : dto.application;
  return {
    ...dto,
    status: normalizeSellerStatusValue(dto.status),
    application: app,
  };
};

const toBackendLandUsage = (value: string | number): number => {
  if (typeof value === 'number') return value;
  switch (value) {
    case LandUsageType.Commercial:
    case 'Commercial':
      return 1;
    case LandUsageType.AgriculturalDry:
    case 'AgriculturalDry':
      return 2;
    case LandUsageType.AgriculturalWet:
    case 'AgriculturalWet':
      return 3;
    case LandUsageType.Industrial:
    case 'Industrial':
      return 4;
    default:
      return 0;
  }
};

export interface PropertyDraftFields {
  title: string;
  description?: string;
  landUsage: string;
  area: number;
  areaUnit?: string | number;
  askingPriceTotal: number;
  negotiable?: boolean;
  pricingNotes?: string;
  latitude: number;
  longitude: number;
  locality: string;
  village?: string;
  taluk?: string;
  district: string;
  state?: string;
  streetAddress?: string;
  landmark?: string;
  surveyNumber?: string;
  landClassification?: string;
  sellerRelationship?: string;
  roadAccess?: string;
  roadWidthFeet?: number;
  roadFrontageFeet?: number;
  waterAvailable?: boolean;
  electricityAvailable?: boolean;
  fenced?: boolean;
  plotDimensions?: string;
  approvalDetails?: string;
  version?: number;
  creationRequestId?: string;
  savePrivately?: boolean;
}

export interface SellerPropertyDraft extends Omit<PropertyDraftFields, 'area' | 'areaUnit' | 'landUsage' | 'version'> {
  id: string;
  version: number;
  landUsage: LandUsageType;
  enteredArea: number;
  enteredAreaUnit: number | string;
  extentCent: number;
  status: ListingStatus;
  media: { id: string; kind: number | string; contentType: string; isCover: boolean }[];
}

const toBackendAreaUnit = (value?: string | number): number => {
  if (typeof value === 'number') return value;
  switch (value) {
    case 'Acres':
    case 'Acre':
      return 1;
    case 'SquareFeet':
    case 'SqFt':
      return 2;
    default:
      return 0;
  }
};

const extractApiErrorMessage = (body: any, fallback: string): string => {
  if (typeof body?.error === 'string' && body.error.trim()) return body.error;
  if (typeof body?.title === 'string' && body.title.trim()) return body.title;
  if (body?.errors && typeof body.errors === 'object') {
    const firstKey = Object.keys(body.errors)[0];
    const firstList = firstKey ? body.errors[firstKey] : null;
    if (Array.isArray(firstList) && typeof firstList[0] === 'string') return firstList[0];
  }
  return fallback;
};

const normalizeLandUsage = (raw: unknown): LandUsageType => {
  if (typeof raw === 'string') {
    const trimmed = raw.trim();
    if (trimmed === 'Commercial' || trimmed === '1') return LandUsageType.Commercial;
    if (trimmed === 'AgriculturalDry' || trimmed === '2') return LandUsageType.AgriculturalDry;
    if (trimmed === 'AgriculturalWet' || trimmed === '3') return LandUsageType.AgriculturalWet;
    if (trimmed === 'Industrial' || trimmed === '4') return LandUsageType.Industrial;
    if (trimmed === 'MixedUse') return LandUsageType.MixedUse;
    return LandUsageType.Residential;
  }
  switch (raw) {
    case 1:
      return LandUsageType.Commercial;
    case 2:
      return LandUsageType.AgriculturalDry;
    case 3:
      return LandUsageType.AgriculturalWet;
    case 4:
      return LandUsageType.Industrial;
    default:
      return LandUsageType.Residential;
  }
};

type LegacyListingResponse = Omit<MarketplaceListing,
  'coordinates' | 'createdAt' | 'updatedAt' | 'images' | 'documentsAvailable'> & {
    latitude: number;
    longitude: number;
    createdAtUtc: string;
    updatedAtUtc: string;
    images?: MarketplaceListing['images'] | null;
    documentsAvailable?: MarketplaceListing['documentsAvailable'] | null;
  };

type CreateMarketplaceListingRequest = Pick<MarketplaceListing,
  'title' | 'description' | 'locality' | 'district' | 'state' | 'taluk' | 'streetAddress' |
  'surveyNumber' | 'landUsage' | 'extentCent' | 'askingPriceTotal'> & MarketplaceListing['coordinates'];

function toMarketplaceListing(response: LegacyListingResponse): MarketplaceListing {
  const { latitude, longitude, createdAtUtc, updatedAtUtc, images, documentsAvailable, ...listing } = response;
  return {
    ...listing,
    coordinates: { latitude, longitude },
    createdAt: createdAtUtc,
    updatedAt: updatedAtUtc,
    images: Array.isArray(images) ? images : [],
    documentsAvailable: Array.isArray(documentsAvailable) ? documentsAvailable : [],
  };
}

export class ValuationRequestError extends Error {
  constructor(public readonly code: string | undefined, message: string) { super(message); }
}

export class ApiUnavailableError extends Error {
  constructor(message: string = 'Could not reach the server. Please try again.') {
    super(message);
    this.name = 'ApiUnavailableError';
    Object.setPrototypeOf(this, ApiUnavailableError.prototype);
  }
}

export class ApiValidationError extends Error {
  statusCode: number;
  constructor(message: string, statusCode: number = 400) {
    super(message);
    this.name = 'ApiValidationError';
    this.statusCode = statusCode;
    Object.setPrototypeOf(this, ApiValidationError.prototype);
  }
}

export class LocalityApiError extends Error {
  constructor(message: string, public readonly code: string = 'geocoding_unavailable') {
    super(message);
    this.name = 'LocalityApiError';
  }
}

export interface PriceRangeDto {
  minRate: number;
  percentile25: number;
  medianRate: number;
  percentile75: number;
  maxRate: number;
  unit: string;
}

export interface SourceCategoryBreakdownDto {
  category: string;
  count: number;
}

export interface GuidelineReferenceDto {
  guidelineRatePerCent: number;
  guidelineRatePerSqFt: number;
  locality: string;
  surveyNumber?: string;
  legalNotice: string;
  sectionLabel?: string;
}

export interface AskingPriceReferenceDto {
  observations?: SaleObservation[];
  listingCount: number;
  medianRatePerSqFt: number;
  medianRatePerCent: number;
  minRatePerSqFt: number;
  maxRatePerSqFt: number;
  notice: string;
  sectionLabel?: string;
}

export interface TotalValuationDto {
  totalEstimatedPrice: number;
  totalPriceMin: number;
  totalPriceMax: number;
  areaValue: number;
  areaUnit: string;
  equivalentSqFt: number;
  equivalentCents: number;
  totalGuidelinePrice?: number;
}

export interface ValuationFactorBreakdownDto {
  baseLocalityRatePerCent: number;
  roadFrontageAdjustmentPerCent: number;
  amenitiesAdjustmentPerCent: number;
  roadFrontageType: string;
  surroundingAmenitiesType: string;
  roadAdjustmentReason: string;
  amenityAdjustmentReason: string;
}

export interface AiLandPriceIntelligenceResponse {
  status: 'Success' | 'Fallback';
  targetCoordinates: { latitude: number; longitude: number };
  locality: string;
  district: string;
  landUsage: string;
  estimatedCurrentPricePerCent: number | null;
  estimatedCurrentPricePerSqFt: number | null;
  priceRangeSummary: string;
  marketSentiment: string;
  growthDrivers: string[];
  negotiationTips: string[];
  dueDiligenceChecklist: string[];
  governmentGuidelineReference?: GuidelineReferenceDto;
  guidelineLookupStatus?: string | null;
  guidelineLookupMessage?: string | null;
  totalValuation?: TotalValuationDto;
  model: string;
  generatedAtUtc: string;
  factorBreakdown?: ValuationFactorBreakdownDto;
  sectionLabel?: string;
}

export interface SourceCitationDto {
  title: string;
  url: string;
  portal: string;
}

export interface LiveMarketCompsDto {
  minPricePerCentLakhs: number;
  maxPricePerCentLakhs: number;
  pricePerSqFtRange: string;
  comparableListingsCount: number;
  keyLandmarksUsed: string[];
  sourceSummary: string;
  sourcePortals: string[];
  resolvedLocality: string;
  citations?: SourceCitationDto[];
  microMarketTier?: string;
  minPricePerSqFt?: number;
  maxPricePerSqFt?: number;
  pricePerAcreLakhs?: number | null;
  confidenceLevel?: string;
  valuationRationale?: string;
  isLiveSearchGrounded?: boolean;
}

export interface SaleObservation {
  id: string;
  sourceReference: string;
  observationDate: string;
  evidenceCategory: string;
  verificationStatus: string;
  originalPrice: number;
  area: number;
  areaUnit: string;
  ratePerCent: number;
  locality: string;
  landUsage: string;
  coordinates: { latitude: number; longitude: number };
  distanceMeters: number;
}

export interface EstimateSuccessResponse {
  observations?: SaleObservation[];
  evidenceNotice?: string;
  status: 'Success';
  targetCoordinates: { latitude: number; longitude: number };
  searchRadiusMeters: number;
  comparableRecordCount: number;
  confidence: 'High' | 'Moderate' | 'Low' | string;
  priceRangePerCent: PriceRangeDto;
  priceRangePerSqFt: PriceRangeDto;
  earliestRecordDate: string;
  latestRecordDate: string;
  sourceBreakdown: SourceCategoryBreakdownDto[];
  governmentGuidelineReference?: GuidelineReferenceDto;
  guidelineLookupStatus?: string | null;
  guidelineLookupMessage?: string | null;
  disclaimer: string;
  askingPriceReference?: AskingPriceReferenceDto;
  totalValuation?: TotalValuationDto;
  calculationExplanation?: string;
  factorBreakdown?: ValuationFactorBreakdownDto;
  sectionLabel?: string;
  liveMarketComps?: LiveMarketCompsDto;
}

export interface EstimateInsufficientDataResponse {
  status: 'InsufficientData' | 'NoLiveMarketData';
  targetCoordinates: { latitude: number; longitude: number };
  searchRadiusMeters: number;
  comparableRecordsFound: number;
  minimumRequiredRecords: number;
  message: string;
  recommendations: string[];
  governmentGuidelineReference?: GuidelineReferenceDto;
  guidelineLookupStatus?: string | null;
  guidelineLookupMessage?: string | null;
  askingPriceReference?: AskingPriceReferenceDto;
  totalGuidelineValuation?: number;
  factorBreakdown?: ValuationFactorBreakdownDto;
  sectionLabel?: string;
  liveMarketComps?: LiveMarketCompsDto;
}

export type EstimateApiResponse = EstimateSuccessResponse | EstimateInsufficientDataResponse;

export interface LocalityReference {
  name: string;
  district: string;
  latitude: number;
  longitude: number;
  guidelineRatePerCent: number;
  guidelineRatePerSqFt: number;
  recordCount: number;
}

export interface LocalitySuggestionDto {
  deviceResult?: LocalityDetailsDto;
  placeId: string;
  mainText: string;
  secondaryText: string;
  fullText: string;
  types: string[];
}

export interface LocalityDetailsDto {
  placeId: string;
  name: string;
  formattedAddress: string;
  latitude: number;
  longitude: number;
  locality: string;
  district: string;
  state: string;
  country: string;
}

export interface LandRecordDto {
  id: string;
  country: string;
  state: string;
  district: string;
  taluk?: string;
  locality: string;
  streetOrLandmark?: string;
  surveyNumber?: string;
  latitude: number;
  longitude: number;
  landUsage: string;
  originalArea: number;
  originalUnit: string;
  originalPrice: number;
  normalizedRatePerCent: number;
  normalizedRatePerSqFt: number;
  sourceCategory: string;
  sourceReference?: string;
  observationDate: string;
  verificationStatus: string;
  isSynthetic: boolean;
  notes?: string;
}

export interface NearbyLandRecordDto extends LandRecordDto {
  distanceMeters: number;
}

export interface HealthStatusResponse {
  status: string;
  database?: {
    connected: boolean;
    postgisVersion?: string;
  };
}

const apiAddress = /^(https?):\/\/([a-z0-9.-]+|\[[a-f0-9:]+\])(?::\d{1,5})?(?:\/[a-z0-9_./-]*)?$/i;
const development = typeof __DEV__ !== 'undefined' && __DEV__;

const getApiBaseUrl = (): string => {
  const hostedApi = 'https://greenartapp-1.onrender.com/api/v1';
  const configured = process.env.EXPO_PUBLIC_API_URL?.trim() || '';
  const host = Platform.OS === 'web' && typeof window !== 'undefined' ? window.location.hostname : '';
  const localBrowser = ['localhost', '127.0.0.1', '[::1]'].includes(host);
  let envUrl = '';
  if (configured) {
    const address = apiAddress.exec(configured);
    if (!address) throw new Error('Configure a GreenArt API URL without credentials or query parameters.');
    const [, protocol, hostname] = address;
    const configuredLoopback = ['localhost', '127.0.0.1', '[::1]', '10.0.2.2'].includes(hostname.toLowerCase());
    if (protocol.toLowerCase() === 'https' || development || (localBrowser && configuredLoopback)) {
      envUrl = configured.replace(/\/$/, '');
    }
    if (development && configuredLoopback && Platform.OS !== 'web') envUrl = '';
  }

  if (Platform.OS === 'web') {
    if (envUrl) return envUrl;
    return localBrowser || (development && host) ? `http://${host}:5039/api/v1` : hostedApi;
  }

  if (!development || envUrl) {
    return envUrl || hostedApi;
  }

  // 3. Physical phone in Expo Go: auto-detect host computer IP from Metro bundle URL or Expo Constants
  try {
    const hostUri =
      Constants.expoConfig?.hostUri ||
      (Constants as any)?.manifest2?.extra?.expoGo?.debuggerHost ||
      (Constants as any)?.manifest?.debuggerHost ||
      (Constants as any)?.linkingUri;

    if (hostUri && typeof hostUri === 'string') {
      const match = hostUri.match(/(?:exp:\/\/|https?:\/\/)?([^:/]+)/);
      if (match && match[1] && match[1] !== 'localhost' && match[1] !== '127.0.0.1') {
        const detectedUrl = `http://${match[1]}:5039/api/v1`;
        return detectedUrl;
      }
    }
  } catch {
    // Continue
  }

  try {
    const scriptURL = (NativeModules as any)?.SourceCode?.scriptURL;
    if (typeof scriptURL === 'string') {
      const match = scriptURL.match(/^https?:\/\/([^:/]+)/);
      if (match && match[1] && match[1] !== 'localhost' && match[1] !== '127.0.0.1') {
        const detectedUrl = `http://${match[1]}:5039/api/v1`;
        return detectedUrl;
      }
    }
  } catch {
    // Fall back to emulator/default
  }

  // 4. Android runtime (Emulator vs Physical Device):
  if (Platform.OS === 'android') {
    const isEmulator = (Platform.constants as any)?.Brand === 'google' ||
      ((Platform.constants as any)?.Model && String((Platform.constants as any)?.Model).toLowerCase().includes('emulator')) ||
      ((Platform.constants as any)?.Model && String((Platform.constants as any)?.Model).toLowerCase().includes('sdk'));

    if (isEmulator) {
      return 'http://10.0.2.2:5039/api/v1';
    }
    return hostedApi;
  }

  return hostedApi;
};

class MobileApiClient {
  private activeBaseUrl: string | null = null;

  public getBaseUrl(): string {
    if (this.activeBaseUrl) return this.activeBaseUrl;
    if (development && Platform.OS === 'web' && typeof window !== 'undefined') {
      try {
        const saved = window.sessionStorage.getItem('greenart_custom_api_url');
        if (saved && apiAddress.test(saved)) {
          this.activeBaseUrl = saved;
          return saved;
        }
      } catch {
        // Session storage may be blocked by browser settings.
      }
    }
    this.activeBaseUrl = getApiBaseUrl();
    return this.activeBaseUrl;
  }

  public setBaseUrl(url: string): void {
    let clean = url.trim();
    if (!apiAddress.test(clean) || (!development && !clean.toLowerCase().startsWith('https://'))) {
      throw new Error('Enter a valid GreenArt API address without credentials or query parameters.');
    }
    if (clean.endsWith('/')) clean = clean.slice(0, -1);
    if (!clean.endsWith('/api/v1') && !clean.includes('/api/')) {
      clean = `${clean}/api/v1`;
    }
    this.activeBaseUrl = clean;
    if (development && Platform.OS === 'web' && typeof window !== 'undefined') {
      try { window.sessionStorage.setItem('greenart_custom_api_url', clean); } catch { }
    }
  }

  public async testUrl(url: string): Promise<{ success: boolean; message: string }> {
    let clean = url.trim();
    if (!apiAddress.test(clean) || (!development && !clean.toLowerCase().startsWith('https://'))) {
      return { success: false, message: 'Enter a valid GreenArt API address without credentials or query parameters.' };
    }
    if (clean.endsWith('/')) clean = clean.slice(0, -1);
    if (!clean.endsWith('/api/v1') && !clean.includes('/api/')) {
      clean = `${clean}/api/v1`;
    }
    const startTime = Date.now();
    try {
      const resp = await this.doFetch(`${clean}/health`, { headers: { Accept: 'application/json' } }, 6000);
      const elapsed = Date.now() - startTime;
      if (resp.ok || resp.status === 200 || resp.status === 503) {
        return { success: true, message: `Connected! Response received in ${elapsed}ms.` };
      }
      return { success: false, message: 'The service is temporarily unavailable.' };
    } catch (err: any) {
      return { success: false, message: 'Could not connect. Check your connection and try again.' };
    }
  }

  private async doFetch(url: string, options: RequestInit = {}, timeoutMs: number): Promise<Response> {
    if (connection.isOffline()) throw new MobileApiError('offline');
    const controller = new AbortController();
    const callerSignal = options.signal;
    const abort = () => controller.abort();
    if (callerSignal?.aborted) controller.abort();
    callerSignal?.addEventListener('abort', abort, { once: true });
    let timedOut = false;
    const timeoutId = setTimeout(() => { timedOut = true; abort(); }, timeoutMs);
    try {
      const response = await fetch(url, { ...options, signal: controller.signal });
      if (response.ok) {
        if (url.endsWith('/health') || connection.issue() === 'service') connection.publish(null);
        return response;
      }
      // A feature's upstream provider can fail while the API is still reachable.
      if (url.endsWith('/health') && response.status >= 500) connection.publish('service');
      const rawBody = await response.json().catch(() => null);
      const safe = safeApiFailure(response.status, rawBody, url);
      // Replace upstream errors before older feature code can read raw JSON or HTTP reason phrases.
      return new Response(JSON.stringify(safe), { status: response.status, headers: { 'Content-Type': 'application/json' } });
    } catch (error) {
      if (callerSignal?.aborted) throw error;
      if (connection.isOffline()) throw new MobileApiError('offline');
      if (timedOut || (error instanceof Error && error.name === 'AbortError')) throw new MobileApiError('timeout');
      if (error instanceof TypeError || (error instanceof Error && /network request failed|failed to fetch|load failed/i.test(error.message))) {
        connection.publish('service');
        throw new MobileApiError('unreachable');
      }
      throw new MobileApiError('unexpected');
    } finally {
      clearTimeout(timeoutId);
      callerSignal?.removeEventListener('abort', abort);
    }
  }

  private fetchWithTimeout(path: string, options: RequestInit = {}, timeoutMs?: number): Promise<Response> {
    const base = this.getBaseUrl();
    const url = path.startsWith('http') ? path : `${base}${path.startsWith('/') ? '' : '/'}${path}`;
    return this.doFetch(url, options, timeoutMs ?? (base.includes('onrender.com') ? 35000 : 5000));
  }

  async getAppVersionPolicy(platform: AppPlatform, signal?: AbortSignal): Promise<unknown> {
    const response = await this.fetchWithTimeout(`/app-versions/${platform}`, { signal, cache: 'no-store' }, 5000);
    if (!response.ok) throw new ApiUnavailableError('Unable to check for an app update.');
    return (await response.json()).policy;
  }

  async getHealth(): Promise<HealthStatusResponse> {
    try {
      const response = await this.fetchWithTimeout(`/health`, {
        headers: { Accept: 'application/json' },
      }, 3500);
      if (!response.ok) return { status: 'Degraded' };
      return (await response.json()) as HealthStatusResponse;
    } catch {
      return { status: 'Offline' };
    }
  }

  async setSellerPush(access: string, token: string, enabled: boolean): Promise<void> {
    const response = await this.fetchWithTimeout('/sellers/me/push', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + access },
      body: JSON.stringify({ token, enabled }),
    }, enabled ? 10000 : 3000);
    if (!response.ok) throw new Error('Unable to update seller notifications.');
  }

  async getMySellerStatus(token: string): Promise<SellerStatusDto> {
    const response = await this.fetchWithTimeout('/sellers/me', {
      headers: { Accept: 'application/json', Authorization: `Bearer ${token}` },
    }, 10000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(extractApiErrorMessage(body, 'Unable to load seller verification status.'));
    }
    return normalizeSellerStatusDto(body);
  }

  async resolveLocation(
    latitude: number,
    longitude: number
  ): Promise<{ locality?: string; taluk?: string; district?: string; state?: string; formattedAddress?: string } | null> {
    try {
      const response = await this.fetchWithTimeout('/location/resolve', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ latitude, longitude }),
      }, 6000);
      if (!response.ok) return null;
      return await response.json();
    } catch {
      return null;
    }
  }

  async applyAsSeller(
    token: string,
    payload: {
      applicantName: string;
      sellerType: SellerType;
      contactInformation: string;
      operatingDistrict: string;
      operatingLocality?: string;
      businessDetails?: string;
      authorisationInformation?: string;
      declaresAccuracy: boolean;
      version?: number;
    }
  ): Promise<SellerStatusDto> {
    const response = await this.fetchWithTimeout('/sellers/apply', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({
        ...payload,
        sellerType: toBackendSellerType(payload.sellerType),
      }),
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(extractApiErrorMessage(body, 'Unable to submit seller application.'));
    }
    return normalizeSellerStatusDto(body);
  }

  async correctSellerApplication(
    token: string,
    payload: {
      applicantName: string;
      sellerType: SellerType;
      contactInformation: string;
      operatingDistrict: string;
      operatingLocality?: string;
      businessDetails?: string;
      authorisationInformation?: string;
      declaresAccuracy: boolean;
      version: number;
    }
  ): Promise<SellerStatusDto> {
    const response = await this.fetchWithTimeout('/sellers/me/application', {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({
        ...payload,
        sellerType: toBackendSellerType(payload.sellerType),
      }),
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(extractApiErrorMessage(body, 'Unable to resubmit seller application.'));
    }
    return normalizeSellerStatusDto(body);
  }

  async getAreaValuation(pin: ConfirmedPin, token: string, signal?: AbortSignal, idempotencyKey?: string): Promise<AreaValuationResponse> {
    const send = () => this.fetchWithTimeout('/estimates/area-market', {
      method: 'POST', signal,
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', Authorization: `Bearer ${token}` },
      body: JSON.stringify({ latitude: pin.latitude, longitude: pin.longitude, location: pin.location,
        includeIndustrial: true, acceptOlderResearch: true, idempotencyKey }),
    }, 185000);
    const response = await send();
    // Only repeat a transient failure when the server can deduplicate the check.
    if (idempotencyKey && [502, 503, 504].includes(response.status)) {
      const failure = await response.clone().json().catch(() => null);
      if (['UpstreamServerError', 'ValuationUsageUnavailable', 'ValuationCacheUnavailable'].includes(failure?.code)) {
        await new Promise(resolve => setTimeout(resolve, 1500));
        if (!signal?.aborted) return this.readAreaValuation(await send(), pin, false);
      }
    }
    return this.readAreaValuation(response, pin, false);
  }

  private async accountRequest<T>(path: string, body?: object, token?: string, signal?: AbortSignal, method = body ? 'POST' : 'GET'): Promise<T> {
    const response = await this.fetchWithTimeout(path, {
      signal, method,
      headers: { 'Content-Type': 'application/json', Accept: 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}) },
      body: body ? JSON.stringify(body) : undefined,
    }, 15000);
    const payload = await response.json().catch(() => null);
    if (!response.ok) throw new ApiUnavailableError(extractApiErrorMessage(payload, 'This action is temporarily unavailable.'));
    return payload as T;
  }

  membership(token: string, signal?: AbortSignal) {
    return this.accountRequest<import("./membership").AccountMembership>("/memberships/me", undefined, token, signal);
  }

  getPremiumMembership(token: string, signal?: AbortSignal) {
    return this.accountRequest<PremiumMembership>('/premium/membership', undefined, token, signal);
  }

  startPremiumCheckout(token: string) {
    return this.accountRequest<{ checkoutId: string }>('/premium/checkout', {}, token);
  }

  verifyPremium(token: string, product: string, purchaseToken: string) {
    return this.accountRequest<PremiumSubscription>('/premium/verify', { product, purchaseToken }, token);
  }

  getBrokerCard(token: string) {
    return this.accountRequest<{ card: BrokerCard | null; eligible: boolean }>('/premium/broker-card', undefined, token);
  }

  saveBrokerCard(token: string, card: BrokerCardInput) {
    return this.accountRequest<BrokerCard>('/premium/broker-card', card, token, undefined, 'PUT');
  }

  getPublicBrokerCard(id: string, signal?: AbortSignal) {
    return this.accountRequest<BrokerCard>(`/broker-cards/${encodeURIComponent(id)}`, undefined, undefined, signal);
  }

  getDailyUsage(token: string, signal?: AbortSignal) {
    return this.accountRequest<DailyValuationUsage>('/estimates/usage', undefined, token, signal);
  }

  getPaymentHistory(token: string) {
    return this.accountRequest<{ items: DayPassTransaction[]; subscriptionItems?: PremiumPaymentRecord[] }>('/valuation-payments', undefined, token);
  }

  startDayPassCheckout(token: string, provider: 'android' | 'ios', product: string) {
    return this.accountRequest<{ checkoutId: string }>('/valuation-payments/checkout', { provider, product }, token);
  }

  cancelDayPassCheckout(token: string, checkoutId: string) {
    return this.accountRequest<void>(`/valuation-payments/checkout/${encodeURIComponent(checkoutId)}/cancel`, {}, token);
  }

  verifyDayPass(token: string, provider: 'android' | 'ios', product: string, purchaseReference: string) {
    return this.accountRequest<{ state: DayPassTransaction['state'] }>('/valuation-payments/verify',
      { provider, product, purchaseReference }, token);
  }

  async requestPasswordRecovery(email: string) {
    const response = await this.accountRequest<unknown>('/auth/forgot-password', { email });
    if (!response || typeof response !== 'object' || Array.isArray(response)) {
      throw new ApiUnavailableError('Could not confirm the code request. Please try again.');
    }
    const { expiresIn, resendAfter } = response as Record<string, unknown>;
    const readSeconds = (value: unknown) => typeof value === 'number' && Number.isSafeInteger(value) && value >= 0
      ? value : undefined;
    return { expiresIn: readSeconds(expiresIn), resendAfter: readSeconds(resendAfter) };
  }

  verifyPasswordRecovery(email: string, otp: string) {
    return this.accountRequest<{ recoveryToken: string; expiresIn: number }>('/auth/forgot-password/verify', { email, otp });
  }

  resetPassword(email: string, recoveryToken: string, newPassword: string, confirmPassword: string) {
    return this.accountRequest<void>('/auth/reset-password', { email, recoveryToken, newPassword, confirmPassword });
  }

  deleteAccount(token: string, credentials: { password?: string; googleIdToken?: string; appleIdToken?: string }) {
    return this.accountRequest<void>('/me/delete', credentials, token);
  }

  async getDevelopmentAreaValuation(pin: ConfirmedPin, signal?: AbortSignal): Promise<AreaValuationResponse> {
    if (!__DEV__) throw new ApiUnavailableError('Valuation fixtures require a development build.');
    const host = Platform.OS === 'android' ? '10.0.2.2' : '127.0.0.1';
    const response = await this.doFetch(`http://${host}:5057/api/v1/estimates/area-market`, {
      method: 'POST', signal, redirect: 'error', cache: 'no-store',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ latitude: pin.latitude, longitude: pin.longitude }),
    }, 10000);
    return this.readAreaValuation(response, pin, true);
  }

  private async readAreaValuation(response: Response, pin: ConfirmedPin, synthetic: boolean): Promise<AreaValuationResponse> {
    if (!response.ok) {
      const body = await response.json().catch(() => null);
      throw new ValuationRequestError(body?.code, extractApiErrorMessage(body, 'Valuation is temporarily unavailable.'));
    }
    const result = await response.json() as AreaValuationResponse;
    const validRate = (rate: AreaRate | null) => rate != null &&
      [rate.perCent, rate.perSqFt, rate.perAcre].every(value => Number.isFinite(value) && value > 0);
    const validPriceSource = (row: AreaCategoryResult) => row.sourceCategory === 'ClaudeIndicativeEstimate'
      ? row.coverage?.policy === 'ClaudeIndicativeRange' && row.evidenceType === 'ClaudeIndicativeEstimate' &&
        row.provider === 'Claude' && row.reliability === 'Low' && !synthetic
      : ['AdvertisedAskingPrice', 'VerifiedTransactions', 'MixedMarketEvidence'].includes(row.sourceCategory ?? '');
    const validAreaRange = (row: AreaCategoryResult) =>
      (row.coverage?.policy !== 'AreaLevelAskingRates' && row.sourceCategory !== 'ClaudeIndicativeEstimate') ||
      (!!row.low && !!row.central && !!row.high && row.low.perCent < row.high.perCent &&
        (['perCent', 'perSqFt', 'perAcre'] as const).every(unit => row.low![unit] <= row.central![unit] && row.central![unit] <= row.high![unit]) &&
        ['Low', 'Moderate', 'High'].includes(row.reliability ?? ''));
    const olderResearch = result?.cacheStatus === 'OlderResearch';
    if ((result?.isSynthetic === true) !== synthetic ||
      (olderResearch && (synthetic || !result.researchDate ||
        !Array.isArray(result.categories) || !result.categories.some(row => row?.status === 'Available' && (row.usableComparablesCount ?? 0) > 0))) ||
      !Number.isFinite(result?.selectedLocation?.latitude) || !Number.isFinite(result?.selectedLocation?.longitude) ||
      Math.abs(result.selectedLocation.latitude - pin.latitude) > 1e-5 || Math.abs(result.selectedLocation.longitude - pin.longitude) > 1e-5 ||
      !Array.isArray(result.categories) || result.categories.length !== AREA_CATEGORIES.length ||
      !AREA_CATEGORIES.every(category => result.categories.some(row => row?.category === category)) ||
      result.categories.some(row => (row.origin === 'Fixture') !== synthetic || (row.status === 'Available'
        ? !validRate(row.central) || (row.low != null && !validRate(row.low)) || (row.high != null && !validRate(row.high)) || !validAreaRange(row) ||
        !validPriceSource(row) ||
        !Number.isFinite(Date.parse(row.lastUpdatedUtc ?? '')) ||
        (olderResearch ? row.origin !== 'Cache' || !Number.isFinite(Date.parse(row.expiresUtc ?? '')) :
          row.origin === 'Live' || row.origin === 'Fixture' ? row.expiresUtc != null :
          !Number.isFinite(Date.parse(row.expiresUtc ?? '')) || Date.parse(row.expiresUtc!) <= Date.now())
        : !['Queued', 'Running', 'Unavailable'].includes(row.status) || row.central != null || row.low != null || row.high != null)))
      throw new ApiUnavailableError('The area valuation response could not be verified.');
    return result;
  }

  async getNearbyAskingListings(pin: ConfirmedPin, signal?: AbortSignal): Promise<NearbyAskingListing[]> {
    const query = new URLSearchParams({ latitude: String(pin.latitude), longitude: String(pin.longitude), pageSize: '4' });
    const response = await this.fetchWithTimeout(`/properties/map?${query}`, {
      signal, headers: { Accept: 'application/json' },
    }, 15000);
    if (!response.ok) throw new ApiUnavailableError('Nearby property listings could not be loaded.');
    const page = await response.json();
    if (!Array.isArray(page?.items)) throw new ApiUnavailableError('Nearby property listings could not be loaded.');
    return page.items;
  }

  async getPublishedListing(id: string, signal?: AbortSignal): Promise<MarketplaceListing> {
    const response = await this.fetchWithTimeout(`/marketplace/listings/${encodeURIComponent(id)}`, { signal }, 12000);
    if (!response.ok) throw new ApiUnavailableError('This property is no longer available.');
    return toMarketplaceListing(await response.json());
  }

  async calculateLiveMarketValuation(input: LiveValuationInput, accessToken: string): Promise<LiveMarketValuationResponse> {
    const requestId = 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, digit => {
      const sample = Math.floor(Math.random() * 16);
      return (digit === 'x' ? sample : (sample & 3) | 8).toString(16);
    });
    const response = await this.fetchWithTimeout('/pricing/research', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
      body: JSON.stringify({ ...input, requestId, liveValuation: true, roadAccess: '' }),
    }, 130000);
    if (!response.ok) {
      let message = 'Current pricing is temporarily unavailable.';
      try { const body = await response.json(); message = body.error || message; } catch { }
      if (response.status === 401) message = 'Your session has expired. Sign in again to check the market price.';
      throw new ApiUnavailableError(message);
    }
    const result = await response.json() as LiveMarketValuationResponse;
    if (result.status === 'NoLiveMarketData' && result.price === null) return result;
    const price = result.price;
    if (result.status !== 'Success' || price == null || !['AdvertisedAskingPrice', 'VerifiedCompletedSale'].includes(price.basis) ||
      ![price.perCent, price.perSqFt, price.perAcre].every(rate => Number.isFinite(rate) && rate > 0) ||
      !Number.isFinite(Date.parse(price.latestObservationDate)) || !Number.isFinite(Date.parse(price.researchedAtUtc)) ||
      (price.lowPerCent !== null || price.highPerCent !== null) &&
      !(price.lowPerCent != null && price.highPerCent != null && Number.isFinite(price.highPerCent) &&
        price.lowPerCent > 0 && price.lowPerCent < price.highPerCent &&
        price.lowPerCent <= price.perCent && price.perCent <= price.highPerCent)) {
      throw new ApiUnavailableError('The current price could not be verified.');
    }
    return result;
  }

  async generatePriceResearch(input: { requestId: string; locality: string; district: string; latitude: number; longitude: number; landUsage: number; roadAccess: string; area?: number; areaUnit?: string; taluk?: string }, accessToken: string): Promise<{ range: MarketPriceRange | null; status: string; cached: boolean; message: string }> {
    const response = await this.fetchWithTimeout('/pricing/research', {
      method: 'POST', headers: { 'Content-Type': 'application/json', Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
      body: JSON.stringify(input),
    }, 130000);
    if (!response.ok) {
      let message = response.status === 401 ? 'Your session has expired. Sign in again to generate an AI suggestion.' : 'Could not complete AI research. Refresh saved pricing before trying again.';
      try { const body = await response.json(); message = body.error || message; } catch { }
      throw new ApiUnavailableError(message);
    }
    const result = await response.json();
    validateMarketPriceRange(result.range);
    return result;
  }

  async getResearchEvidence(id: string, signal?: AbortSignal): Promise<PublicResearchEvidence> {
    const response = await this.fetchWithTimeout(`/pricing/research/${encodeURIComponent(id)}/evidence`, { signal, headers: { Accept: 'application/json' } }, 10000);
    if (!response.ok) throw new ApiUnavailableError('Supporting evidence is unavailable.');
    return await response.json();
  }

  async getMarketPriceRange(latitude: number, longitude: number, landUsage: number, roadAccess: string, signal?: AbortSignal, area?: number, areaUnit?: string): Promise<{ range: MarketPriceRange | null }> {
    const query = new URLSearchParams({ latitude: String(latitude), longitude: String(longitude), landUsage: String(landUsage), roadAccess });
    if (area != null && Number.isFinite(area) && area > 0) { query.set('area', String(area)); query.set('areaUnit', areaUnit || 'Cent'); }
    const response = await this.fetchWithTimeout(`/pricing/market-range?${query}`, { signal, headers: { Accept: 'application/json' } }, 10000);
    if (response.status === 404) throw new ApiUnavailableError('Price research is temporarily unavailable.');
    if (!response.ok) throw new ApiUnavailableError('Price research is temporarily unavailable.');
    const result = await response.json();
    validateMarketPriceRange(result.range);
    return result;
  }

  async getBrokerPriceRange(latitude: number, longitude: number, landUsage: number, roadAccess: string, signal?: AbortSignal): Promise<{ range: BrokerPriceRange | null }> {
    const query = new URLSearchParams({ latitude: String(latitude), longitude: String(longitude), landUsage: String(landUsage), roadAccess });
    const response = await this.fetchWithTimeout(`/pricing/broker-range?${query}`, { signal, headers: { Accept: 'application/json' } }, 10000);
    if (!response.ok) throw new ApiUnavailableError('Broker-reviewed pricing is temporarily unavailable.');
    return await response.json();
  }

  async calculateEstimate(
    latitude: number,
    longitude: number,
    landUsage: number = 1,
    radiusMeters: number = 1000,
    localityName?: string,
    districtName?: string,
    roadFrontage?: string,
    surroundingAmenities?: string, targetArea?: number, targetAreaUnit?: number
  ): Promise<EstimateApiResponse> {
    let response: Response;
    try {
      response = await this.fetchWithTimeout(`/estimates/calculate`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'application/json',
        },
        body: JSON.stringify({
          latitude,
          longitude,
          landUsage,
          radiusMeters,
          locality: localityName,
          district: districtName,
          roadFrontage,
          surroundingAmenities,
          targetArea, targetAreaUnit,
        }),
      }, 45000);
    } catch (error: any) {
      if (error instanceof MobileApiError && error.kind === 'timeout') {
        throw new ApiUnavailableError('Valuation took too long. Please retry the calculation.');
      }
      throw new ApiUnavailableError('Could not reach the server. Please try again.');
    }

    if (!response.ok) {
      let errorMsg = `HTTP ${response.status}: ${response.statusText}`;
      try {
        const errJson = await response.json();
        if (errJson && errJson.error) errorMsg = errJson.error;
        else if (errJson && errJson.message) errorMsg = errJson.message;
      } catch {
        // Not JSON
      }
      if (response.status === 400) {
        throw new ApiValidationError(errorMsg, 400);
      }
      throw new ApiUnavailableError('The valuation service returned an error. Please retry shortly.');
    }

    return (await response.json()) as EstimateApiResponse;
  }

  async getAiLandIntelligence(
    latitude: number,
    longitude: number,
    landUsage: number = 1,
    targetArea?: number,
    targetAreaUnit?: number,
    locality?: string,
    district?: string,
    roadFrontage?: string,
    surroundingAmenities?: string
  ): Promise<AiLandPriceIntelligenceResponse> {
    let response: Response;
    try {
      response = await this.fetchWithTimeout(`/estimates/ai-intelligence`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'application/json',
        },
        body: JSON.stringify({
          latitude,
          longitude,
          landUsage,
          targetArea,
          targetAreaUnit,
          locality,
          district,
          roadFrontage,
          surroundingAmenities,
        }),
      });
    } catch {
      throw new ApiUnavailableError('Could not reach the server. Please try again.');
    }

    if (!response.ok) {
      let errorMsg = `HTTP ${response.status}: ${response.statusText}`;
      try {
        const errJson = await response.json();
        if (errJson && errJson.error) errorMsg = errJson.error;
        else if (errJson && errJson.message) errorMsg = errJson.message;
      } catch { }
      if (response.status === 400) {
        throw new ApiValidationError(errorMsg, 400);
      }
      throw new ApiUnavailableError('Could not reach the server. Please try again.');
    }

    return (await response.json()) as AiLandPriceIntelligenceResponse;
  }

  async getLocalities(): Promise<LocalityReference[]> {
    try {
      const response = await this.fetchWithTimeout(`/reference/localities`, {
        headers: { Accept: 'application/json' },
      });
      if (!response.ok) {
        throw new Error(`Failed to load localities: ${response.statusText}`);
      }
      const data = (await response.json()) as LocalityReference[];
      return Array.isArray(data) ? data : [];
    } catch {
      // An unavailable reference source must not invent counts or guideline prices.
      return [];
    }
  }

  async getLandRecords(params?: {
    locality?: string;
    landUsage?: number;
    sourceCategory?: number;
    district?: string;
  }): Promise<LandRecordDto[]> {
    try {
      const query = new URLSearchParams();
      if (params?.locality) query.append('locality', params.locality);
      if (params?.landUsage !== undefined) query.append('landUsage', params.landUsage.toString());
      if (params?.sourceCategory !== undefined) query.append('sourceCategory', params.sourceCategory.toString());
      if (params?.district) query.append('district', params.district);

      const path = `/land-records${query.toString() ? `?${query.toString()}` : ''}`;
      const response = await this.fetchWithTimeout(path, {
        headers: { Accept: 'application/json' },
      });
      if (!response.ok) {
        throw new Error(`Failed to load land records: ${response.statusText}`);
      }
      const data = (await response.json()) as LandRecordDto[];
      if (Array.isArray(data)) return data;
      return [];
    } catch {
      // Do not return fallback records as verified evidence
      return [];
    }
  }

  async getNearbyLandRecords(
    latitude: number,
    longitude: number,
    radiusMeters: number = 1000,
    landUsage?: number
  ): Promise<NearbyLandRecordDto[]> {
    try {
      const query = new URLSearchParams({
        latitude: latitude.toString(),
        longitude: longitude.toString(),
        radiusMeters: radiusMeters.toString(),
      });
      if (landUsage !== undefined) {
        query.append('landUsage', landUsage.toString());
      }

      const response = await this.fetchWithTimeout(`/land-records/nearby?${query.toString()}`, {
        headers: { Accept: 'application/json' },
      });

      if (!response.ok) {
        throw new Error(`HTTP ${response.status}: ${response.statusText}`);
      }

      return (await response.json()) as NearbyLandRecordDto[];
    } catch {
      // Do not return fallback records as verified nearby evidence
      return [];
    }
  }

  private async requestLocality(path: string, signal?: AbortSignal): Promise<Response> {
    try {
      // Keep searches and details on the configured backend; do not switch environments.
      const response = await this.doFetch(`${this.getBaseUrl()}${path}`, { signal, headers: { Accept: 'application/json' } }, 12000);
      if (response.status === 404 && !path.startsWith('/localities/search')) return response;
      if (!response.ok) {
        let payload: any = null;
        try { payload = await response.json(); } catch { }
        throw new LocalityApiError(payload?.error || payload?.message || 'Location search is temporarily unavailable. Please try again or choose on the map.', payload?.code);
      }
      return response;
    } catch (error: any) {
      if (signal?.aborted) { const cancelled = new Error('Request cancelled'); cancelled.name = 'AbortError'; throw cancelled; }
      if (error instanceof LocalityApiError) throw error;
      throw new LocalityApiError(error?.name === 'AbortError'
        ? 'Location search timed out. Please try again or choose on the map.'
        : 'Cannot reach location search. Check your connection and try again, or choose on the map.');
    }
  }

  async searchLocalities(query: string, signal?: AbortSignal): Promise<LocalitySuggestionDto[]> {
    if (!query || query.trim().length < 2) return [];
    const response = await this.requestLocality(`/localities/search?q=${encodeURIComponent(query.trim())}`, signal);
    let data: any;
    try { data = await response.json(); } catch { throw new LocalityApiError('Location search returned an unreadable response. Please try again.', 'geocoding_invalidresponse'); }
    if (!Array.isArray(data) || data.some(item => typeof item?.placeId !== 'string' || typeof item?.mainText !== 'string'))
      throw new LocalityApiError('Location search returned an unreadable response. Please try again.', 'geocoding_invalidresponse');
    return data as LocalitySuggestionDto[];
  }

  async getLocalityDetails(placeId: string, signal?: AbortSignal): Promise<LocalityDetailsDto | null> {
    if (!placeId.trim()) return null;
    const response = await this.requestLocality(`/localities/details?placeId=${encodeURIComponent(placeId.trim())}`, signal);
    if (response.status === 404) return null;
    let details: LocalityDetailsDto;
    try { details = await response.json(); } catch { throw new LocalityApiError('Could not read the selected location. Please try again.'); }
    if (!Number.isFinite(details?.latitude) || !Number.isFinite(details?.longitude) ||
      Math.abs(details.latitude) > 90 || Math.abs(details.longitude) > 180)
      throw new LocalityApiError('The selected place did not return valid coordinates. Please choose another result.');
    return details;
  }

  async geocodeAddress(address: string): Promise<LocalityDetailsDto | null> {
    if (!address.trim()) return null;
    const response = await this.requestLocality(`/localities/geocode?address=${encodeURIComponent(address.trim())}`);
    if (response.status === 404) return null;
    return await response.json() as LocalityDetailsDto;
  }

  async appleChallenge(): Promise<string> {
    const response = await this.fetchWithTimeout('/auth/apple/challenge', { method: 'POST' }, 8000);
    if (!response.ok) throw new Error('Apple sign-in is unavailable.');
    const { nonce } = await response.json();
    if (typeof nonce !== 'string' || !nonce) throw new Error('Apple sign-in is unavailable.');
    return nonce;
  }

  public async loginWithIdentity(idToken: string, provider: 'apple' | 'google' = 'google'): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/auth/' + provider,
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ idToken }),
      },
      12000
    );
    if (!response.ok) {
      let errMsg = 'Sign-in failed.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async requestOtp(email: string, fullName: string, phoneNumber?: string): Promise<{ message: string; devOtpHint?: string }> {
    const response = await this.fetchWithTimeout(
      '/auth/register/request-otp',
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ email, fullName, phoneNumber }),
      },
      75000
    );
    if (!response.ok) {
      let errMsg = 'Failed to request verification code.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async verifyOtp(email: string, otp: string): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/auth/register/verify-otp',
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ email, otp }),
      },
      10000
    );
    if (!response.ok) {
      let errMsg = 'Verification code is invalid or expired.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async completeRegistration(
    email: string,
    password: string,
    tempVerificationToken: string,
    fullName?: string,
    phoneNumber?: string
  ): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/auth/register/complete',
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ email, password, tempVerificationToken, fullName, phoneNumber }),
      },
      12000
    );
    if (!response.ok) {
      let errMsg = 'Failed to complete registration.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async loginWithPassword(emailOrUsername: string, password: string): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/auth/login',
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ emailOrUsername, password }),
      },
      30000
    );
    if (!response.ok) {
      let errMsg = 'Invalid email/username or password.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async refreshTokens(refreshToken: string): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/auth/refresh',
      {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ refreshToken }),
      },
      8000
    );
    if (!response.ok) return null;
    return await response.json();
  }

  public async revokeToken(refreshToken: string): Promise<void> {
    try {
      await this.fetchWithTimeout(
        '/auth/revoke',
        {
          method: 'POST',
          headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
          body: JSON.stringify({ refreshToken }),
        },
        5000
      );
    } catch { }
  }

  public async getCurrentUser(accessToken: string): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/me',
      {
        method: 'GET',
        headers: {
          Authorization: `Bearer ${accessToken}`,
          Accept: 'application/json',
        },
      },
      8000
    );
    if (!response.ok) return null;
    return await response.json();
  }

  public async updateProfile(
    fullName: string,
    phoneNumber?: string,
    avatarUrl?: string,
    accessToken?: string
  ): Promise<any> {
    const response = await this.fetchWithTimeout(
      '/me',
      {
        method: 'PUT',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'application/json',
          ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
        },
        body: JSON.stringify({ fullName, phoneNumber, avatarUrl }),
      },
      10000
    );

    if (!response.ok) {
      let errMsg = 'Failed to update profile.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async changePassword(currentPassword: string, newPassword: string, confirmPassword: string, accessToken: string) {
    await this.accountRequest<void>('/auth/change-password', { currentPassword, newPassword, confirmPassword }, accessToken);
  }

  public async browsePublicProperties(params?: {
    q?: string;
    district?: string;
    landUsage?: string;
    minPrice?: number;
    maxPrice?: number;
    sort?: string;
    page?: number;
    pageSize?: number;
  }): Promise<MarketplaceListing[]> {
    const query = new URLSearchParams();
    if (params?.q?.trim()) query.set('q', params.q.trim());
    if (params?.district && params.district !== 'All') query.set('district', params.district);
    if (params?.landUsage) query.set('landUsage', params.landUsage);
    if (params?.minPrice && params.minPrice > 0) query.set('minPrice', String(params.minPrice));
    if (params?.maxPrice && params.maxPrice > 0) query.set('maxPrice', String(params.maxPrice));
    if (params?.sort) query.set('sort', params.sort);
    query.set('page', String(params?.page ?? 1));
    query.set('pageSize', String(params?.pageSize ?? 25));

    const response = await this.fetchWithTimeout(`/properties?${query.toString()}`, {
      headers: { Accept: 'application/json' },
    }, 10000);
    if (!response.ok) return [];
    const page = await response.json();
    const items: any[] = Array.isArray(page?.items) ? page.items : [];
    const baseRoot = this.getBaseUrl().replace(/\/api\/v1$/, '');
    return items.map((item) => ({
      id: item.id,
      title: item.title,
      description: item.description || '',
      sellerId: '',
      sellerName: item.sellerDisplayName || 'Verified Seller',
      sellerType: item.sellerType || SellerTypeEnum.IndividualOwner,
      isSellerVerified: item.isSellerVerified === true,
      state: item.state || 'Tamil Nadu',
      district: item.district || '',
      taluk: item.taluk || undefined,
      locality: item.locality || '',
      coordinates: {
        latitude: Number(item.approximateLatitude ?? 0),
        longitude: Number(item.approximateLongitude ?? 0),
      },
      landUsage: normalizeLandUsage(item.landUsage),
      extentCent: Number(item.extentCent ?? 0),
      extentSqFt: Number(item.extentSqFt ?? 0),
      roadWidthFeet: item.roadWidthFeet ?? undefined,
      askingPriceTotal: Number(item.askingPriceTotal ?? 0),
      askingRatePerCent: Number(item.askingRatePerCent ?? 0),
      askingRatePerSqFt: Number(item.askingRatePerSqFt ?? 0),
      status: ListingStatus.Active,
      images: Array.isArray(item.photos)
        ? item.photos.map((p: any) => (String(p.url).startsWith('http') ? p.url : `${baseRoot}${p.url}`))
        : [],
      documentsAvailable: [],
      createdAt: item.publishedAtUtc || new Date().toISOString(),
      updatedAt: item.publishedAtUtc || new Date().toISOString(),
    }));
  }

  public async getSellerProperties(accessToken: string): Promise<MarketplaceListing[]> {
    if (!accessToken || !accessToken.includes('.')) return [];
    const response = await this.fetchWithTimeout('/sellers/me/properties?pageSize=50', {
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 10000);
    if (!response.ok) throw new ApiUnavailableError('Unable to load your property listings.');
    const page = await response.json();
    const items: any[] = Array.isArray(page?.items) ? page.items : [];
    const baseRoot = this.getBaseUrl().replace(/\/api\/v1$/, '');
    return items.map((item) => ({
      id: item.id,
      title: item.title,
      description: item.description || '',
      sellerId: '',
      sellerName: 'You',
      isSellerVerified: true,
      state: item.state || 'Tamil Nadu',
      district: item.district || '',
      taluk: item.taluk || undefined,
      locality: item.locality || '',
      streetAddress: item.streetAddress || undefined,
      surveyNumber: item.surveyNumber || undefined,
      coordinates: { latitude: Number(item.latitude ?? 0), longitude: Number(item.longitude ?? 0) },
      landUsage: normalizeLandUsage(item.landUsage),
      extentCent: Number(item.extentCent ?? 0),
      extentSqFt: Number(item.extentSqFt ?? 0),
      roadWidthFeet: item.roadWidthFeet ?? undefined,
      askingPriceTotal: Number(item.askingPriceTotal ?? 0),
      askingRatePerCent: Number(item.askingRatePerCent ?? 0),
      askingRatePerSqFt: Number(item.askingRatePerSqFt ?? 0),
      status: normalizeListingStatus(item.status),
      rejectionReason: item.rejectionReason || undefined,
      moderationNotes: item.moderationNotes || undefined,
      version: Number(item.version ?? 1),
      saleStatus: normalizeListingSaleStatus(item.saleStatus),
      images: Array.isArray(item.media)
        ? item.media.filter((m: any) => m.kind === 'Photo' || m.kind === 0).map((m: any) => `${baseRoot}${m.url}`)
        : [],
      documentsAvailable: [],
      createdAt: item.createdAtUtc || new Date().toISOString(),
      updatedAt: item.updatedAtUtc || new Date().toISOString(),
    }));
  }

  public async getSellerPropertyDraft(id: string, accessToken: string): Promise<SellerPropertyDraft> {
    const response = await this.fetchWithTimeout(`/sellers/me/properties/${encodeURIComponent(id)}`, {
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(extractApiErrorMessage(body, 'Unable to open your property listing.'));
    }
    return { ...body, landUsage: normalizeLandUsage(body.landUsage), status: normalizeListingStatus(body.status) };
  }

  public createPropertyDraft(payload: PropertyDraftFields, accessToken: string) {
    return this.writePropertyDraft('/properties', 'POST', payload, accessToken);
  }

  public updatePropertyDraft(id: string, payload: PropertyDraftFields, accessToken: string) {
    return this.writePropertyDraft(`/properties/${encodeURIComponent(id)}`, 'PATCH', payload, accessToken);
  }

  private async writePropertyDraft(path: string, method: 'POST' | 'PATCH', payload: PropertyDraftFields,
    accessToken: string): Promise<SellerPropertyDraft> {
    const response = await this.fetchWithTimeout(path, {
      method,
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        Authorization: `Bearer ${accessToken}`,
      },
      body: JSON.stringify({
        ...payload,
        landUsage: toBackendLandUsage(payload.landUsage),
        areaUnit: toBackendAreaUnit(payload.areaUnit),
      }),
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(extractApiErrorMessage(body, 'Unable to save your property listing.'));
    }
    return { ...body, landUsage: normalizeLandUsage(body.landUsage), status: normalizeListingStatus(body.status) };
  }

  public async submitPropertyForReview(id: string, accessToken: string): Promise<any> {
    const response = await this.fetchWithTimeout(`/properties/${encodeURIComponent(id)}/submit`, {
      method: 'POST',
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(extractApiErrorMessage(body, 'Unable to submit property for review.'));
    }
    return body;
  }

  public async updatePropertySaleStatus(
    id: string,
    saleStatus: 'Available' | 'Sold' | 'Unpublished' | 'Archived',
    version: number,
    accessToken: string
  ): Promise<any> {
    const response = await this.fetchWithTimeout(`/sellers/me/properties/${encodeURIComponent(id)}/sale-status`, {
      method: 'PATCH',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        Authorization: `Bearer ${accessToken}`,
      },
      body: JSON.stringify({ saleStatus, version }),
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || 'Unable to update property sale status.');
    }
    return body;
  }

  async getTitleDocuments(token: string, page: number, signal?: AbortSignal): Promise<{ items: DocumentSubmission[]; hasMore: boolean }> {
    const response = await this.fetchWithTimeout(`/documents?page=${page}`, {
      signal,
      headers: { Authorization: `Bearer ${token}` },
    }, 12000);
    if (!response.ok) throw new ApiUnavailableError('Could not load your title documents.');
    return response.json();
  }

  async uploadTitleDocument(token: string, file: { uri: string; name: string; file?: File },
    details: { documentType: DocumentType; surveyNumber: string; locality: string; district: string }): Promise<void> {
    const body = new FormData();
    if (Platform.OS === 'web') {
      const blob = file.file ?? await (await fetch(file.uri)).blob();
      body.append('file', blob, file.name);
    } else {
      body.append('file', { uri: file.uri, name: file.name, type: 'application/pdf' } as any);
    }
    body.append('documentType', details.documentType);
    for (const field of ['surveyNumber', 'locality', 'district'] as const) {
      if (details[field].trim()) body.append(field, details[field].trim());
    }
    const response = await this.fetchWithTimeout('/documents', {
      method: 'POST', headers: { Authorization: `Bearer ${token}` }, body,
    }, 30000);
    if (!response.ok) {
      const error = await response.json().catch(() => null);
      throw new ApiUnavailableError(error?.error || 'Could not submit the document.');
    }
  }

  public async uploadPropertyMedia(
    listingId: string,
    file: { uri: string; name: string; mimeType: string; size?: number; webFile?: any },
    kind: 'Photo' | 'VerificationDocument',
    isCover: boolean,
    accessToken: string,
    signal?: AbortSignal
  ): Promise<{ id: string; kind: string; contentType: string; isCover: boolean; sortOrder: number; url: string }> {
    const maxBytes = 10 * 1024 * 1024;
    if (file.size != null && file.size > maxBytes) {
      throw new ApiUnavailableError(`${file.name} exceeds the 10 MB file size limit.`);
    }

    const formData = new FormData();
    if (Platform.OS === 'web') {
      if (file.webFile) {
        formData.append('file', file.webFile, file.name);
      } else {
        const blobRes = await fetch(file.uri);
        const blob = await blobRes.blob();
        if (blob.size > maxBytes) {
          throw new ApiUnavailableError(`${file.name} exceeds the 10 MB file size limit.`);
        }
        formData.append('file', blob, file.name);
      }
    } else {
      formData.append('file', {
        uri: file.uri,
        name: file.name,
        type: file.mimeType || (kind === 'Photo' ? 'image/jpeg' : 'application/pdf'),
      } as any);
    }

    formData.append('kind', kind);
    formData.append('isCover', isCover ? 'true' : 'false');

    const response = await this.fetchWithTimeout(`/properties/${encodeURIComponent(listingId)}/media`, {
      method: 'POST',
      signal,
      headers: {
        Accept: 'application/json',
        Authorization: `Bearer ${accessToken}`,
      },
      body: formData,
    }, 30000);

    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || `Failed to upload ${file.name}.`);
    }
    return body;
  }

  public async deletePropertyMedia(listingId: string, mediaId: string, accessToken: string): Promise<void> {
    const response = await this.fetchWithTimeout(
      `/properties/${encodeURIComponent(listingId)}/media/${encodeURIComponent(mediaId)}`,
      {
        method: 'DELETE',
        headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
      },
      10000
    );
    if (!response.ok) {
      const body = await response.json().catch(() => null);
      throw new ApiUnavailableError(body?.error || 'Unable to delete media.');
    }
  }

  public async reorderPropertyMedia(
    listingId: string,
    coverMediaId: string | undefined,
    orderedPhotoIds: string[] | undefined,
    accessToken: string
  ): Promise<any[]> {
    const response = await this.fetchWithTimeout(`/properties/${encodeURIComponent(listingId)}/media`, {
      method: 'PATCH',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        Authorization: `Bearer ${accessToken}`,
      },
      body: JSON.stringify({ coverMediaId, orderedPhotoIds }),
    }, 10000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || 'Unable to update cover photo.');
    }
    return Array.isArray(body) ? body : [];
  }

  public async addFavourite(listingId: string, accessToken: string): Promise<void> {
    const response = await this.fetchWithTimeout(`/properties/${encodeURIComponent(listingId)}/favourite`, {
      method: 'POST',
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 8000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || 'Unable to save property to favourites.');
    }
  }

  public async removeFavourite(listingId: string, accessToken: string): Promise<void> {
    const response = await this.fetchWithTimeout(`/properties/${encodeURIComponent(listingId)}/favourite`, {
      method: 'DELETE',
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 8000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || 'Unable to remove property from favourites.');
    }
  }

  public async getMyFavourites(accessToken: string): Promise<any[]> {
    if (!accessToken || !accessToken.includes('.')) return [];
    const response = await this.fetchWithTimeout('/users/me/favourites', {
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 10000);
    if (!response.ok) return [];
    const items = await response.json().catch(() => []);
    return Array.isArray(items) ? items : [];
  }

  public async submitPropertyEnquiry(
    listingId: string,
    message: string,
    offeredPriceTotal: number | undefined,
    accessToken: string,
    shareContact = true
  ): Promise<any> {
    const response = await this.fetchWithTimeout(`/properties/${encodeURIComponent(listingId)}/enquiries`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        Authorization: `Bearer ${accessToken}`,
      },
      body: JSON.stringify({ message, offeredPriceTotal, shareContact }),
    }, 12000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || 'Unable to submit enquiry.');
    }
    return body;
  }

  public async getBuyerEnquiries(accessToken: string): Promise<any[]> {
    if (!accessToken || !accessToken.includes('.')) return [];
    const response = await this.fetchWithTimeout('/users/me/enquiries', {
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 10000);
    if (!response.ok) return [];
    const items = await response.json().catch(() => []);
    return Array.isArray(items) ? items : [];
  }

  public async getSellerEnquiries(accessToken: string): Promise<any[]> {
    if (!accessToken || !accessToken.includes('.')) return [];
    const response = await this.fetchWithTimeout('/sellers/me/enquiries', {
      headers: { Accept: 'application/json', Authorization: `Bearer ${accessToken}` },
    }, 10000);
    if (!response.ok) return [];
    const items = await response.json().catch(() => []);
    return Array.isArray(items) ? items : [];
  }

  public async updateSellerEnquiryStatus(
    enquiryId: string,
    status: 'Contacted' | 'Closed' | 'Spam',
    accessToken: string
  ): Promise<any> {
    const response = await this.fetchWithTimeout(`/sellers/me/enquiries/${encodeURIComponent(enquiryId)}`, {
      method: 'PATCH',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json',
        Authorization: `Bearer ${accessToken}`,
      },
      body: JSON.stringify({ status }),
    }, 10000);
    const body = await response.json().catch(() => null);
    if (!response.ok) {
      throw new ApiUnavailableError(body?.error || 'Unable to update enquiry status.');
    }
    return body;
  }

  public async getMarketplaceListings(
    district?: string,
    landUsage?: number,
    maxPrice?: number,
    search?: string
  ): Promise<MarketplaceListing[]> {
    const params = new URLSearchParams();
    if (district && district !== 'All') params.append('district', district);
    if (landUsage && landUsage > 0) params.append('landUsage', landUsage.toString());
    if (maxPrice && maxPrice > 0) params.append('maxPrice', maxPrice.toString());
    if (search && search.trim()) params.append('search', search.trim());

    const qs = params.toString() ? `?${params.toString()}` : '';
    const response = await this.fetchWithTimeout(
      `/marketplace/listings${qs}`,
      { headers: { Accept: 'application/json' } },
      8000
    );

    if (!response.ok) return [];
    return ((await response.json()) as LegacyListingResponse[]).map(toMarketplaceListing);
  }

  public async getMyMarketplaceListings(accessToken?: string): Promise<MarketplaceListing[]> {
    if (!accessToken || !accessToken.includes('.')) return [];
    try {
      const response = await this.fetchWithTimeout(
        '/marketplace/listings/my',
        {
          headers: {
            Accept: 'application/json',
            Authorization: `Bearer ${accessToken}`,
          },
        },
        8000
      );

      if (!response.ok) return [];
      return ((await response.json()) as LegacyListingResponse[]).map(toMarketplaceListing);
    } catch {
      return [];
    }
  }

  public async createMarketplaceListing(data: CreateMarketplaceListingRequest, accessToken?: string): Promise<MarketplaceListing> {
    const response = await this.fetchWithTimeout(
      '/marketplace/listings',
      {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'application/json',
          ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
        },
        body: JSON.stringify(data),
      },
      12000
    );

    if (!response.ok) {
      let errMsg = 'Failed to submit marketplace listing.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return toMarketplaceListing(await response.json());
  }

  public async submitListingEnquiry(
    listingId: string,
    message: string,
    offeredPriceTotal?: number,
    accessToken?: string
  ): Promise<any> {
    const response = await this.fetchWithTimeout(
      `/marketplace/listings/${listingId}/enquiries`,
      {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'application/json',
          ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
        },
        body: JSON.stringify({ message, offeredPriceTotal }),
      },
      10000
    );

    if (!response.ok) {
      let errMsg = 'Failed to submit enquiry.';
      try {
        const errJson = await response.json();
        errMsg = errJson.error || errJson.message || errMsg;
      } catch { }
      throw new Error(errMsg);
    }
    return await response.json();
  }

  public async getMyListingEnquiries(accessToken?: string): Promise<any[]> {
    if (!accessToken || !accessToken.includes('.')) return [];
    try {
      const response = await this.fetchWithTimeout(
        '/marketplace/enquiries/my',
        {
          headers: {
            Accept: 'application/json',
            Authorization: `Bearer ${accessToken}`,
          },
        },
        8000
      );

      if (!response.ok) return [];
      return await response.json();
    } catch {
      return [];
    }
  }
}

export const mobileApi = new MobileApiClient();


