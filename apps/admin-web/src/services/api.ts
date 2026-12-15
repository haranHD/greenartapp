import type { PremiumAdminData, PremiumConfiguration } from '../components/PremiumManagement';
import type { UsageMonetizationData, UsageSettings } from '../components/UsageMonetizationView';
import type { AppPlatform, AppVersionPolicy, AppVersionPolicyInput } from '@greenart/shared-types';
// Centralized Typed API Client for Greenart Properties Admin Console
import { DocumentStatus, DocumentSubmission, MarketplaceListing } from '@greenart/shared-types';

const hostedApi = 'https://greenartapp-1.onrender.com/api/v1';
const localHosts = ['localhost', '127.0.0.1', '[::1]'];
const localBrowser = typeof window !== 'undefined' && localHosts.includes(window.location.hostname);
const configuredApi = import.meta.env.VITE_API_BASE_URL?.trim();
const apiUrl = new URL(configuredApi || (localBrowser ? 'http://localhost:5039/api/v1' : hostedApi));
if (apiUrl.username || apiUrl.password || apiUrl.search || apiUrl.hash ||
    (apiUrl.protocol !== 'https:' && !(apiUrl.protocol === 'http:' && (import.meta.env.DEV ||
      (localBrowser && localHosts.includes(apiUrl.hostname)))))) {
  throw new Error('Configure an HTTPS GreenArt API URL without credentials or query parameters.');
}
const API_BASE_URL = apiUrl.toString().replace(/\/$/, '');

export interface ArchivedLandRecord {
  id: string;
  locality: string;
  district: string;
  landUsage: string;
  sourceCategory: string;
  verificationStatus: string;
  ratePerCent: number;
  observationDate: string;
  isSynthetic: boolean;
}

export interface ValuationMarketRow {
  locationKey: string;
  valuationId: string;
  locality?: string;
  district?: string;
  category: string;
  centralPerCent: number;
  lowPerCent?: number;
  highPerCent?: number;
  confidence?: string;
  evidenceType?: string;
  evidenceScope?: string;
  comparableCount?: number;
  researchDate?: string;
  createdUtc: string;
  expiresUtc: string;
  nextRefreshUtc: string;
  provider: string;
  model?: string;
  attribution: string;
  refreshStatus?: string;
  monthlyChangePercent?: number;
  yearlyChangePercent?: number;
}

export interface ValuationMarketPage {
  items: ValuationMarketRow[];
  hasMore: boolean;
}

export interface ValuationDatabasePage extends ValuationMarketPage {
  summary: {
    locations: number;
    currentRecords: number;
    snapshots: number;
    historicalRecords: number;
    due: number;
    cacheHits: number;
    lastResearchUtc?: string;
    successfulRefreshes: number;
    failedRefreshes: number;
    aiCalls: number;
    inputTokens: number;
    outputTokens: number;
    tavilyCalls: number;
    estimatedCostUsd: number;
  };
  remainingEstimatedRefreshUsd: number;
}

export interface HealthCheckResponse {
  status: string;
  application: string;
  environment: string;
  version: string;
  database: {
    connected: boolean;
    postgisEnabled: boolean;
    postgisVersion: string;
    engine: string;
  };
  timestampUtc: string;
}

export interface LocalityReference {
  name: string;
  district: string;
  latitude: number;
  longitude: number;
  guidelineRatePerCent: number;
  guidelineRatePerSqFt: number;
  recordCount: number;
}

export interface ApiLandRecord {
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

export interface CreateLandRecordPayload {
  locality: string;
  taluk?: string;
  streetOrLandmark?: string;
  surveyNumber?: string;
  latitude: number;
  longitude: number;
  landUsage: number;
  area: number;
  unit: number;
  price: number;
  sourceCategory: number;
  sourceReference?: string;
  observationDate?: string;
  notes?: string;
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
}

export interface CsvRowDiagnostic {
  rowNumber: number;
  locality?: string;
  surveyNumber?: string;
  severity: 'Error' | 'Warning' | 'Info';
  field: string;
  message: string;
}

export interface ValidatedRecordPreview {
  rowNumber: number;
  locality: string;
  taluk?: string;
  streetOrLandmark?: string;
  surveyNumber?: string;
  latitude: number;
  longitude: number;
  landUsage: string;
  area: number;
  unit: string;
  price: number;
  normalizedRatePerCent: number;
  normalizedRatePerSqFt: number;
  sourceCategory: string;
  sourceReference?: string;
  observationDate: string;
  verificationStatus: string;
  isDuplicate: boolean;
  duplicateReason?: string;
  isValid: boolean;
  errors: string[];
  warnings: string[];
}

export interface BatchImportSummaryResponse {
  dryRun: boolean;
  totalRows: number;
  validRows: number;
  invalidRows: number;
  duplicateRows: number;
  importedRows: number;
  skippedRows: number;
  timestampUtc: string;
  diagnostics: CsvRowDiagnostic[];
  previews: ValidatedRecordPreview[];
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

export interface EstimateSuccessResponse {
  evidenceNotice?: string;
  observations?: {
    id: string;
    ratePerCent: number;
    sourceReference: string;
    observationDate: string;
  }[];
  status: 'Success';
  targetCoordinates: { latitude: number; longitude: number };
  searchRadiusMeters: number;
  comparableRecordCount: number;
  confidence: string;
  priceRangePerCent: PriceRangeDto;
  priceRangePerSqFt: PriceRangeDto;
  earliestRecordDate: string;
  latestRecordDate: string;
  sourceBreakdown: SourceCategoryBreakdownDto[];
  governmentGuidelineReference?: GuidelineReferenceDto;
  guidelineLookupStatus?: string | null;
  guidelineLookupMessage?: string | null;
  disclaimer: string;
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
  liveMarketComps?: LiveMarketCompsDto;
}

export type EstimateApiResponse = EstimateSuccessResponse | EstimateInsufficientDataResponse;

export interface DistrictCoverageDetail {
  district: string;
  recordCount: number;
  verifiedCount: number;
  unverifiedCount: number;
  guidelineCount: number;
  status: 'PilotHub' | 'Moderate' | 'Sparse' | 'NoData' | string;
  latestObservationDate: string | null;
  activeLocalities: string[];
}

export interface StatewideCoverageSummary {
  totalRecords: number;
  totalVerified: number;
  totalUnverified: number;
  totalGuideline: number;
  activeDistrictsCount: number;
  totalTamilNaduDistricts: number;
  latestObservationDateUtc: string | null;
  districtBreakdown: DistrictCoverageDetail[];
}

export interface ImportBatchRecord {
  id: string;
  fileName: string;
  fileSizeBytes: number;
  totalRows: number;
  validRows: number;
  invalidRows: number;
  duplicateRows: number;
  importedRows: number;
  skippedRows: number;
  dryRun: boolean;
  triggeredBy: string;
  executedAtUtc: string;
  diagnosticSummary?: string;
}

export interface ProviderCoverage {
  regionName: string;
  coveredDistricts: string[];
  statewide: boolean;
  supportedLandUsages: string[];
}

export interface ProviderSummary {
  providerId: string;
  providerName: string;
  sourceCategory: string;
  permittedUsage: string;
  coverage: ProviderCoverage;
  lastUpdatedUtc: string;
  isLiveFeedAvailable: boolean;
  licenseTerms: string;
  dataIntegrityNote: string;
}

export interface DistrictMlStatus {
  district: string;
  totalRecords: number;
  verifiedTransactions: number;
  askingPrices: number;
  guidelineBenchmarks: number;
  clientResearch: number;
  densityStatus: string;
  isEligibleForMlTraining: boolean;
  requiredAdditionalRecords: number;
}

export interface MlTrainingFeatureSchema {
  featureName: string;
  dataType: string;
  description: string;
  isTarget: boolean;
  treatmentPolicy: string;
}

export interface MlReadinessAuditReport {
  auditTimestampUtc: string;
  minimumRequiredVerifiedPerDistrict: number;
  totalStatewideRecords: number;
  totalStatewideVerifiedTransactions: number;
  qualifiedDistrictsCount: number;
  districts: DistrictMlStatus[];
  featureSchema: MlTrainingFeatureSchema[];
  dataLeakageSafeguards: string[];
  validationBlockers: string[];
  productionReadinessVerdict: string;
}

export interface PriceProposal {
  provider: string; model: string; status: string; lowPerCent: number | null; highPerCent: number | null;
  reasoning: string; sources: string[]; generatedAtUtc: string;
}
export interface MarketEvidence {
  id: string; observation: { sourceName: string; sourceUrl: string; sourceCategory: string; locationDescription: string; landCategory: number; area: number; areaUnit: string; askingPrice: number; observationDate: string | null; askingContextQuote?: string; priceQuote: string; areaQuote: string; dateQuote: string; locationQuote: string; categoryQuote: string; coordinateQuote: string };
  resolvedUrl: string; retrievalStatus: string; retrievedAtUtc: string; ratePerCent: number | null; ratePerSqFt: number | null; distanceMeters: number | null; status: string; checks: string[];
}
export interface GroundedResearch {
  status: string; groundingStatus: string; modelName: string; promptVersion: string; researchTimestampUtc: string;
  lowPerCent: number | null; highPerCent: number | null; typicalPerCent: number | null; typicalPerSqFt: number | null;
  sourceCount: number; evidence: MarketEvidence[]; assumptions: string[]; limitations: string[]; searchAttributionHtml: string;
  attemptedCalls: number; totalTokens: number;
}
export interface EvidenceReview {
  status: string; evidenceQuality: string; reviewerModel: string; reviewedAtUtc: string; acceptedEvidenceIds: string[];
  rejectedEvidenceIds: string[]; calculationErrors: string[]; locationMismatch: boolean; categoryMismatch: boolean;
  contradictions: string[]; recommendedCorrections: string[]; attemptedCalls: number; totalTokens: number;
}
export interface ResearchDetail {
  item: PriceResearchItem;
  brokerObservations: { id: string; brokerName: string; brokerId: string; contactReference: string; brokerLocality: string; assessmentDateUtc: string; lowPerCent: number; typicalPerCent: number | null; highPerCent: number; evidenceNotes: string; documentReference: string; evidenceType: string; familiarity: string; sourceCategory: string; verificationStatus: string; differencePercentage: number | null }[];
  history: { id: string; action: string; performedBy: string; timestampUtc: string; details: string }[];
}
export interface PriceResearchItem {
  id: string; version: string; locality: string; district: string; latitude: number; longitude: number;
  landUsage: number; coverageRadiusMeters: number; roadAccess: string; context: string; status: string;
  createdAtUtc?: string; taluk?: string; inputArea?: number | null; inputAreaUnit?: string; pipelineVersion?: string;
  researchStatus?: string; aiReviewStatus?: string; research?: GroundedResearch | null; evidenceReview?: EvidenceReview | null;
  supersedesResearchId?: string | null;
  authorizedSources?: { name: string; url: string; rightsReference: string; retrievalAndStorageAuthorized: boolean; publicDisplayAuthorized: boolean; registeredForResearchId?: string; registeredBy?: string; registeredAtUtc?: string }[];
  proposals: PriceProposal[]; brokerName: string; brokerEvidence: string; observationCount: number;
  lowPerCent: number | null; highPerCent: number | null; brokerLowPerCent: number | null; brokerHighPerCent: number | null;
  brokerReviewedAtUtc: string | null; validUntilUtc: string | null; reviewNotes: string; reviewedBy: string;
}
export interface AdminSessionUser {
  id: string;
  email: string;
  fullName: string;
  role: string;
}

export type PropertyDecision = 'Active' | 'Rejected' | 'NeedsChanges' | 'Suspended';

export type ReviewStatus = 'Accepted' | 'Replacement' | 'Flagged' | 'Rejected';
export interface GpsEvidenceReview {
  id: string; status: ReviewStatus; reviewerId: string; comments?: string; reviewedAt: string;
}
export interface Evidence {
  id: string; latitude: number; longitude: number; selectedLatitude: number; selectedLongitude: number;
  distance: number; mismatch: boolean; accuracy: number; quality: string; mocked: boolean | null;
  address?: string; capturedAt: string; readingAt: string; receivedAt: string; history: GpsEvidenceReview[];
}

export interface PropertyReviewMedia {
  id: string;
  kind: string | number;
  url: string;
  contentType: string;
}

export interface AdminPropertyReview {
  sellerName: string;
  sellerEmail: string;
  sellerPhone?: string;
  isSellerVerified: boolean;
  listing: {
    id: string; title: string; description: string; landUsage: number | string;
    locality: string; district: string; state: string; taluk?: string; village?: string;
    streetAddress?: string; landmark?: string; surveyNumber?: string; landClassification?: string;
    latitude: number; longitude: number; extentCent: number; extentSqFt: number;
    askingPriceTotal: number; askingRatePerCent: number; negotiable: boolean; pricingNotes?: string;
    roadAccess?: string; roadWidthFeet?: number; roadFrontageFeet?: number; waterAvailable: boolean;
    electricityAvailable: boolean; fenced: boolean; plotDimensions?: string; approvalDetails?: string;
    status: number | string; saleStatus: number | string; rejectionReason?: string;
    version: number; updatedAtUtc: string; publishedAtUtc?: string; media: PropertyReviewMedia[];
  };
  moderationHistory: { previousStatus: number | string; newStatus: number | string; listingVersion: number;
    reason?: string; notes?: string; createdAtUtc: string }[];
}

class ApiClient {
  private accessToken = '';
  private currentAdmin: AdminSessionUser | null = null;
  private refreshPromise: Promise<AdminSessionUser | null> | null = null;
  private unauthorizedHandler: (() => void) | null = null;

  constructor() {
    try {
      if (typeof sessionStorage !== 'undefined') sessionStorage.removeItem('greenart_admin_api_key');
    } catch {
      // Session storage may be blocked by browser settings.
    }
  }

  setUnauthorizedHandler(handler: (() => void) | null): void {
    this.unauthorizedHandler = handler;
  }

  getCurrentAdmin(): AdminSessionUser | null {
    return this.currentAdmin;
  }

  priceResearch<T>(path = '', body?: unknown): Promise<T> {
    return this.request<T>(`/admin/price-research/${path}`, {
      method: body === undefined ? 'GET' : 'POST',
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });
  }

  private async request<T>(endpoint: string, options: RequestInit = {}, allowRetry = true): Promise<T> {
    const url = `${API_BASE_URL}${endpoint}`;
    const headers: Record<string, string> = {
      Accept: 'application/json',
      ...((options.headers as Record<string, string>) || {}),
    };

    const authToken = this.getAuthToken();
    if (authToken && !headers['Authorization']) {
      headers['Authorization'] = `Bearer ${authToken}`;
    }

    if (!(options.body instanceof FormData)) {
      headers['Content-Type'] = 'application/json';
    }

    try {
      const response = await fetch(url, { ...options, headers, redirect: 'error', credentials: 'include' });

      if (
        response.status === 401 &&
        allowRetry &&
        !endpoint.startsWith('/admin/auth/')
      ) {
        const refreshed = await this.adminRefresh();
        if (refreshed) {
          const retryHeaders: Record<string, string> = {
            ...headers,
            Authorization: `Bearer ${this.accessToken}`,
          };
          const retryResp = await fetch(url, { ...options, headers: retryHeaders, redirect: 'error', credentials: 'include' });
          if (retryResp.ok) {
            return (await retryResp.json()) as T;
          }
          if (retryResp.status === 401 || retryResp.status === 403) {
            this.clearSession();
            this.unauthorizedHandler?.();
          }
          throw new Error(`API Error: ${retryResp.status} ${retryResp.statusText}`);
        }
        this.clearSession();
        this.unauthorizedHandler?.();
      }

      if (!response.ok) {
        let errorMessage = `API Error: ${response.status} ${response.statusText}`;
        try {
          const errorJson = await response.json();
          if (errorJson && errorJson.error) {
            errorMessage = errorJson.error;
          } else if (errorJson && errorJson.message) {
            errorMessage = errorJson.message;
          }
        } catch {
          // Response body was not JSON
        }
        throw new Error(errorMessage);
      }

      return (await response.json()) as T;
    } catch (err: any) {
      if (err.name === 'TypeError' && err.message.includes('fetch')) {
        const hint = API_BASE_URL.includes('onrender.com')
          ? 'Cloud service may be waking up from sleep (Render free tier cold start ~45s). Please wait a moment and retry.'
          : 'Ensure ASP.NET Core backend is running on port 5039.';
        throw new Error(`Cannot reach API at ${API_BASE_URL}. ${hint}`);
      }
      throw err;
    }
  }

  // 1. System Health
  async getHealth(): Promise<HealthCheckResponse> {
    return this.request<HealthCheckResponse>('/health');
  }

  // 2. Reference Localities (dynamic aggregates from PostgreSQL)
  async getReferenceLocalities(): Promise<LocalityReference[]> {
    return this.request<LocalityReference[]>('/reference/localities');
  }

  // 3. List Land Records (with optional filters)
  async getLandRecords(locality?: string, landUsage?: number, sourceCategory?: number): Promise<ApiLandRecord[]> {
    const params = new URLSearchParams();
    if (locality && locality !== 'All') params.append('locality', locality);
    if (landUsage && landUsage > 0) params.append('landUsage', landUsage.toString());
    if (sourceCategory && sourceCategory > 0) params.append('sourceCategory', sourceCategory.toString());

    const queryString = params.toString() ? `?${params.toString()}` : '';
    return this.request<ApiLandRecord[]>(`/land-records${queryString}`);
  }

  // 4. Get Land Record by ID
  async getLandRecordById(id: string): Promise<ApiLandRecord> {
    return this.request<ApiLandRecord>(`/land-records/${id}`);
  }

  // 5. Calculate Indicative Market Estimate (PostGIS 1,000m spatial query)
  async calculateEstimate(
    latitude: number,
    longitude: number,
    landUsage: number = 1,
    radiusMeters: number = 1000
  ): Promise<EstimateApiResponse> {
    return this.request<EstimateApiResponse>('/estimates/calculate', {
      method: 'POST',
      body: JSON.stringify({
        latitude,
        longitude,
        landUsage,
        radiusMeters,
      }),
    });
  }

  // Short-lived Access Token held strictly in memory (HttpOnly cookie manages refresh)
  getAuthToken(): string {
    return this.accessToken;
  }

  setAuthToken(token: string | null): void {
    this.accessToken = token && token.trim() ? token.trim() : '';
  }

  clearSession(): void {
    this.accessToken = '';
    this.currentAdmin = null;
    if (typeof sessionStorage !== 'undefined') {
      sessionStorage.removeItem('greenart_auth_token');
      sessionStorage.removeItem('greenart_auth_user');
    }
  }

  getCurrentUser(): AdminSessionUser | null {
    return this.currentAdmin;
  }

  async adminLogin(email: string, password: string): Promise<AdminSessionUser> {
    const res = await this.request<{ accessToken: string; expiresInSeconds: number; admin: AdminSessionUser }>(
      '/admin/auth/login',
      {
        method: 'POST',
        headers: { 'X-Requested-With': 'XMLHttpRequest' },
        body: JSON.stringify({ email: email.trim(), password }),
      },
      false
    );
    if (!res?.accessToken || !res?.admin || res.admin.role !== 'Administrator') {
      this.clearSession();
      throw new Error('Invalid administrator credentials.');
    }
    this.accessToken = res.accessToken;
    this.currentAdmin = res.admin;
    return res.admin;
  }

  async adminRefresh(): Promise<AdminSessionUser | null> {
    if (this.refreshPromise) return this.refreshPromise;
    this.refreshPromise = (async () => {
      try {
        const res = await fetch(`${API_BASE_URL}/admin/auth/refresh`, {
          method: 'POST',
          redirect: 'error',
          credentials: 'include',
          headers: {
            Accept: 'application/json',
            'Content-Type': 'application/json',
            'X-Requested-With': 'XMLHttpRequest',
          },
        });
        if (!res.ok) {
          this.clearSession();
          return null;
        }
        const data = (await res.json()) as { accessToken?: string; admin?: AdminSessionUser };
        if (!data?.accessToken || !data?.admin || data.admin.role !== 'Administrator') {
          this.clearSession();
          return null;
        }
        this.accessToken = data.accessToken;
        this.currentAdmin = data.admin;
        return data.admin;
      } catch {
        return null;
      } finally {
        this.refreshPromise = null;
      }
    })();
    return this.refreshPromise;
  }

  async adminLogout(): Promise<void> {
    try {
      await fetch(`${API_BASE_URL}/admin/auth/logout`, {
        method: 'POST',
        redirect: 'error',
        credentials: 'include',
        headers: {
          Accept: 'application/json',
          'X-Requested-With': 'XMLHttpRequest',
          ...(this.accessToken ? { Authorization: `Bearer ${this.accessToken}` } : {}),
        },
      });
    } finally {
      this.clearSession();
    }
  }

  async getAdminMe(): Promise<AdminSessionUser | null> {
    if (this.accessToken) {
      try {
        const me = await this.request<AdminSessionUser>('/admin/auth/me', {}, false);
        if (me?.role === 'Administrator') {
          this.currentAdmin = me;
          return me;
        }
      } catch {
        // Fall through to refresh
      }
    }
    return this.adminRefresh();
  }

  async login(emailOrUsername: string, password: string): Promise<any> {
    const res = await this.request<any>('/auth/login', {
      method: 'POST',
      body: JSON.stringify({ emailOrUsername, password }),
    });
    if (res?.accessToken) {
      this.setAuthToken(res.accessToken);
      if (res.user && typeof sessionStorage !== 'undefined') {
        sessionStorage.setItem('greenart_auth_user', JSON.stringify(res.user));
      }
    }
    return res;
  }

  logout(): void {
    this.setAuthToken(null);
  }

  // 6. Create and Persist New Land Record
  async createLandRecord(payload: CreateLandRecordPayload): Promise<ApiLandRecord> {
    return this.request<ApiLandRecord>('/land-records', {
      method: 'POST',
      body: JSON.stringify(payload),
    });
  }

  // 7. Update Verification Status (Audit & Moderation)
  async updateVerificationStatus(
    id: string,
    status: number, // 1 = PendingReview, 2 = Verified, 3 = Rejected, 4 = Archived
    auditNote?: string
  ): Promise<ApiLandRecord> {
    return this.request<ApiLandRecord>(`/land-records/${id}/verification`, {
      method: 'PATCH',
      body: JSON.stringify({ status, auditNote }),
    });
  }

  // 8. Bulk CSV Land Records Import (Supports dryRun preview & skipDuplicates)
  async importCsv(
    file: File,
    dryRun: boolean = false,
    skipDuplicates: boolean = true
  ): Promise<BatchImportSummaryResponse> {
    const formData = new FormData();
    formData.append('file', file);

    const query = new URLSearchParams({
      dryRun: dryRun ? 'true' : 'false',
      skipDuplicates: skipDuplicates ? 'true' : 'false',
    });

    return this.request<BatchImportSummaryResponse>(`/land-records/import/csv?${query.toString()}`, {
      method: 'POST',
      body: formData,
    });
  }

  // 9. Download CSV Import Template
  async downloadCsvTemplate(): Promise<void> {
    try {
      const response = await fetch(`${API_BASE_URL}/land-records/import/csv-template`);
      if (response.ok) {
        const blob = await response.blob();
        const link = document.createElement('a');
        const url = URL.createObjectURL(blob);
        link.setAttribute('href', url);
        link.setAttribute('download', 'greenart_land_records_template.csv');
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        URL.revokeObjectURL(url);
        return;
      }
    } catch {
      // Fallback to client-side standard template
    }

    const headers = 'locality,taluk,streetOrLandmark,surveyNumber,latitude,longitude,landUsage,area,unit,price,sourceCategory,sourceReference,observationDate,district,state,country,notes';
    const sampleRows = [
      'Kannampalayam,Sulur,Trichy Road Branch,SF 142/2A,11.0015,77.0878,Residential,3.5,Cent,3675000,VerifiedTransaction,SRO Sulur Doc 3412/2023,2023-11-14,Coimbatore,Tamil Nadu,India,"Registered sale deed; rectangular plot facing 30ft road"',
      'Sulur,Sulur,Airport Road Bypass,SF 88/1,11.0260,77.1280,Commercial,2400,SqFt,4800000,AdvertisedAskingPrice,Local Broker Listing #SLR-22,2024-03-01,Coimbatore,Tamil Nadu,India,"Commercial frontage plot asking rate"',
      'Saravanampatti,Annur,Sathy Road Junction,SF 210/3,11.0820,76.9985,Residential,1.0,Acre,120000000,ClientResearch,Surveyor Field Valuation Sheet #12,2024-01-15,Coimbatore,Tamil Nadu,India,"One acre parcel assessed by field surveyor"'
    ];

    const csvContent = [headers, ...sampleRows].join('\r\n');
    const blob = new Blob([csvContent], { type: 'text/csv;charset=utf-8;' });
    const link = document.createElement('a');
    const url = URL.createObjectURL(blob);
    link.setAttribute('href', url);
    link.setAttribute('download', 'greenart_land_records_template.csv');
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    URL.revokeObjectURL(url);
  }

  // 10. Statewide Coverage Summary
  async getCoverageSummary(): Promise<StatewideCoverageSummary> {
    return this.request<StatewideCoverageSummary>('/coverage/summary');
  }

  // 11. Batch Import Audit History
  async getImportHistory(limit: number = 20): Promise<ImportBatchRecord[]> {
    return this.request<ImportBatchRecord[]>(`/land-records/import/history?limit=${limit}`);
  }

  // 12. External Land Price Data Providers
  async getLandLensConfiguration(): Promise<{ configured: boolean; status: string }> {
    return this.request('/integrations/landlens/status');
  }

  async getProviders(): Promise<ProviderSummary[]> {
    return this.request<ProviderSummary[]>('/providers');
  }

  // 13. ML Production Readiness Audit
  async getMlReadiness(): Promise<MlReadinessAuditReport> {
    return this.request<MlReadinessAuditReport>('/ml/readiness');
  }

  async getValuations(filters: { q: string; district: string; category: string }, page: number, signal: AbortSignal) {
    const params = new URLSearchParams({ ...filters, page: String(page) });
    return this.request<ValuationDatabasePage>(`/admin/valuations?${params}`, { signal });
  }

  async getValuationHistory(locationKey: string, category: string, page: number, signal: AbortSignal) {
    const params = new URLSearchParams({ locationKey, category, page: String(page) });
    return this.request<ValuationMarketPage>(`/admin/valuations/history?${params}`, { signal });
  }

  // 14. Registered User Accounts
  async getUsers(search?: string): Promise<AdminUserRecord[]> {
    const params = new URLSearchParams({ pageSize: '100' });
    if (search && search.trim()) params.set('q', search.trim());
    const page = await this.request<{ items: AdminUserRecord[] }>(`/admin/users?${params.toString()}`);
    return Array.isArray(page?.items) ? page.items : [];
  }

  async updateUserStatus(
    userId: string,
    accountStatus: 'Active' | 'Suspended' | 'Deactivated',
    reason: string
  ): Promise<AdminUserRecord> {
    return this.request<AdminUserRecord>(`/admin/users/${userId}/status`, {
      method: 'PATCH',
      body: JSON.stringify({ accountStatus, reason }),
    });
  }

  async getDashboardSummary(): Promise<AdminDashboardSummary> {
    return this.request<AdminDashboardSummary>('/admin/dashboard');
  }

  async getAuditLog(entityType?: string, page = 1, pageSize = 30): Promise<{ items: AdminAuditEntry[]; hasMore: boolean }> {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (entityType) params.set('entityType', entityType);
    return this.request<{ items: AdminAuditEntry[]; hasMore: boolean }>(`/admin/audit?${params.toString()}`);
  }

  async reinstateSeller(userId: string, reason: string): Promise<unknown> {
    return this.request(`/admin/sellers/${userId}/reinstate`, {
      method: 'PATCH',
      body: JSON.stringify({ reason }),
    });
  }

  async getArchivedLandRecords(search: string, page: number, signal?: AbortSignal) {
    const params = new URLSearchParams({ q: search, page: String(page) });
    return this.request<{ items: ArchivedLandRecord[]; hasMore: boolean }>(`/admin/land-records?${params}`, { signal });
  }

  async getTitleDocuments(page: number, signal?: AbortSignal) {
    return this.request<{ items: DocumentSubmission[]; hasMore: boolean }>(`/admin/documents?page=${page}`, { signal });
  }

  async getPendingTitleDocumentCount(signal?: AbortSignal) {
    const result = await this.request<{ pending: number }>('/admin/documents/summary', { signal });
    return result.pending;
  }

  async reviewTitleDocument(id: string, decision: DocumentStatus.Verified | DocumentStatus.Rejected, notes?: string) {
    return this.request<DocumentSubmission>(`/admin/documents/${encodeURIComponent(id)}/review`, {
      method: 'PATCH',
      body: JSON.stringify({ decision, notes }),
    });
  }

  memberships<T>(path: string, options?: RequestInit) {
    return this.request<T>('/admin/memberships/' + path, options);
  }

  getPremiumAdmin(filters: URLSearchParams, signal?: AbortSignal) {
    return this.request<PremiumAdminData>(`/admin/premium?${filters}`, { signal });
  }

  savePremiumConfiguration(config: PremiumConfiguration) {
    return this.request<{ revision: number }>('/admin/premium/settings', { method: 'PUT', body: JSON.stringify(config) });
  }

  moderateBroker(brokerId: string, suspended: boolean) {
    return this.request<{ suspended: boolean }>(`/admin/premium/broker-cards/${encodeURIComponent(brokerId)}`,
      { method: 'PUT', body: JSON.stringify({ suspended }) });
  }

  getUsageMonetization(filters: URLSearchParams, signal?: AbortSignal) {
    return this.request<UsageMonetizationData>(`/admin/valuation-monetization?${filters}`, { signal });
  }

  saveUsageMonetization(settings: UsageSettings) {
    return this.request<UsageSettings>('/admin/valuation-monetization/settings',
      { method: 'PUT', body: JSON.stringify(settings) });
  }

  async getAppVersionPolicies(signal?: AbortSignal): Promise<AppVersionPolicy[]> {
    const response = await this.request<{ items: AppVersionPolicy[] }>('/admin/app-versions', { signal });
    return response.items;
  }

  saveAppVersionPolicy(platform: AppPlatform, policy: AppVersionPolicyInput) {
    return this.request<AppVersionPolicy>(`/admin/app-versions/${platform}`, { method: 'PUT', body: JSON.stringify(policy) });
  }

  gpsEvidence(listing: string) {
    return this.request<Evidence[]>(`/properties/${listing}/gps`);
  }

  reviewEvidence(listing: string, id: string, status: ReviewStatus, comments: string) {
    return this.request<GpsEvidenceReview>(`/properties/${listing}/gps/${id}/reviews`, {
      method: 'POST', body: JSON.stringify({ status, comments }),
    });
  }

  async fetchAuthorizedMediaObjectUrl(mediaUrl: string): Promise<string> {
    const base = new URL(API_BASE_URL, window.location.origin);
    const url = new URL(mediaUrl, base.origin);
    const apiPath = base.pathname.replace(/\/$/, '');
    const uuid = '[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}';
    const protectedPath = new RegExp(`^/(?:properties/${uuid}/media/${uuid}|properties/${uuid}/gps/${uuid}/(?:original|watermarked)|admin/documents/${uuid}/file)$`, 'i');
    if (url.origin !== base.origin || url.username || url.password || url.search || url.hash ||
        !url.pathname.startsWith(apiPath + '/') || !protectedPath.test(url.pathname.slice(apiPath.length))) {
      throw new Error('Invalid protected media address.');
    }

    const requestFile = () => fetch(url, {
      headers: this.accessToken ? { Authorization: `Bearer ${this.accessToken}` } : {},
      credentials: 'same-origin',
      cache: 'no-store',
      redirect: 'error',
    });
    let response = await requestFile();
    if (response.status === 401 && await this.adminRefresh()) response = await requestFile();
    if (!response.ok) throw new Error(`Unable to load protected media (HTTP ${response.status}).`);
    return URL.createObjectURL(await response.blob());
  }

  getAdminProperties(params: URLSearchParams, signal?: AbortSignal) {
    return this.request<{ items: AdminPropertyReview[]; hasMore: boolean }>(`/admin/properties?${params}`, { signal });
  }

  getAdminProperty(id: string, signal?: AbortSignal) {
    return this.request<AdminPropertyReview>(`/admin/properties/${encodeURIComponent(id)}`, { signal });
  }

  moderateProperty(id: string, decision: PropertyDecision, version: number, reason?: string) {
    return this.request<AdminPropertyReview>(`/admin/properties/${encodeURIComponent(id)}/moderation`, {
      method: 'PATCH', body: JSON.stringify({ decision, version, reason }),
    });
  }

  // Legacy Marketplace Moderation
  async getPendingMarketplaceListings(): Promise<MarketplaceListing[]> {
    return this.request<MarketplaceListing[]>('/admin/marketplace/listings/pending');
  }

  async reviewMarketplaceListing(
    id: string,
    action: 'Approve' | 'Reject',
    reason?: string,
    notes?: string
  ): Promise<MarketplaceListing> {
    return this.request<MarketplaceListing>(`/admin/marketplace/listings/${id}/review`, {
      method: 'POST',
      body: JSON.stringify({ action, reason, notes }),
    });
  }

  // 16. Location Surveys for Broker Ground Rate Verification
  async getAdminSurveys(status?: string): Promise<SurveyVerificationRequestDto[]> {
    const query = status ? `?status=${encodeURIComponent(status)}` : '';
    return this.request<SurveyVerificationRequestDto[]>(`/admin/surveys${query}`);
  }

  async confirmAdminSurvey(
    id: string,
    request: ConfirmSurveyRequest
  ): Promise<{ message: string; survey: SurveyVerificationRequestDto; recordId: string }> {
    return this.request<{ message: string; survey: SurveyVerificationRequestDto; recordId: string }>(
      `/admin/surveys/${id}/confirm`,
      {
        method: 'POST',
        body: JSON.stringify(request),
      }
    );
  }

  // 17. Seller Verification & Onboarding
  async getSellerApplications(status?: string, page = 1, pageSize = 25): Promise<SellerApplicationQueueResponse> {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) params.set('status', status);
    return this.request<SellerApplicationQueueResponse>(`/admin/sellers/applications?${params.toString()}`);
  }

  async getSellerApplicationDetail(id: string): Promise<SellerApplicationDetailResponse> {
    return this.request<SellerApplicationDetailResponse>(`/admin/sellers/applications/${id}`);
  }

  async reviewSellerApplication(
    id: string,
    payload: { decision: 'Approved' | 'Rejected' | 'NeedsInformation'; applicantFeedback?: string; reviewNotes?: string; version: number }
  ): Promise<unknown> {
    const decision = { NeedsInformation: 2, Approved: 3, Rejected: 4 }[payload.decision];
    return this.request(`/admin/sellers/applications/${id}`, {
      method: 'PATCH',
      body: JSON.stringify({ ...payload, decision }),
    });
  }

  async suspendSeller(userId: string, reason: string): Promise<unknown> {
    return this.request(`/admin/sellers/${userId}/suspend`, {
      method: 'PATCH',
      body: JSON.stringify({ reason }),
    });
  }

  // 18. Enquiry Management
  async getAdminEnquiries(params?: {
    status?: string;
    listingId?: string;
    sellerId?: string;
    page?: number;
    pageSize?: number;
  }): Promise<AdminEnquiryQueueResponse> {
    const qs = new URLSearchParams();
    if (params?.status) qs.set('status', params.status);
    if (params?.listingId) qs.set('listingId', params.listingId);
    if (params?.sellerId) qs.set('sellerId', params.sellerId);
    qs.set('page', String(params?.page ?? 1));
    qs.set('pageSize', String(params?.pageSize ?? 25));
    return this.request<AdminEnquiryQueueResponse>(`/admin/properties/enquiries?${qs.toString()}`);
  }

  async updateAdminEnquiryStatus(
    id: string,
    status: 'Submitted' | 'Contacted' | 'Closed' | 'Spam'
  ): Promise<AdminEnquiryDto> {
    return this.request<AdminEnquiryDto>(`/admin/properties/enquiries/${id}`, {
      method: 'PATCH',
      body: JSON.stringify({ status }),
    });
  }
}

export interface SurveyVerificationRequestDto {
  id: string;
  latitude: number;
  longitude: number;
  locality: string;
  district: string;
  landUsage: string;
  targetArea?: number;
  targetAreaUnit?: string;
  estimatedRatePerCent: number;
  estimatedRatePerSqFt: number;
  guidelineRatePerCent?: number;
  status: string;
  createdAtUtc: string;
  confirmedAtUtc?: string;
  brokerName?: string;
  brokerPhone?: string;
  confirmedRatePerCent?: number;
  notes?: string;
}

export interface ConfirmSurveyRequest {
  brokerName: string;
  brokerPhone: string;
  confirmedRatePerCent: number;
  notes?: string;
}

export interface AdminUserRecord {
  id: string;
  email: string;
  fullName: string;
  phoneNumber?: string;
  avatarUrl?: string;
  role: 'Customer' | 'Reviewer' | 'Administrator';
  accountStatus: 'Active' | 'Suspended' | 'Deactivated';
  isEmailVerified: boolean;
  isSellerVerified: boolean;
  sellerType: 'IndividualOwner' | 'Promoter' | 'LicensedAgent';
  createdAtUtc: string;
  lastLoginAtUtc?: string;
  hasPassword: boolean;
  hasGoogleAuth: boolean;
  propertyCount?: number;
  enquiryCount?: number;
}

export interface AdminDashboardSummary {
  totalCustomers: number;
  activeCustomers: number;
  verifiedSellers: number;
  pendingSellerApplications: number;
  suspendedSellers: number;
  totalProperties: number;
  publishedProperties: number;
  pendingPropertyApprovals: number;
  rejectedProperties: number;
  soldProperties: number;
  totalEnquiries: number;
  openEnquiries: number;
  categoryDistribution: { label: string; count: number }[];
  districtDistribution: { label: string; count: number }[];
  statusDistribution: { label: string; count: number }[];
  recentCustomers: { id: string; fullName: string; email: string; accountStatus: string; isSellerVerified: boolean; createdAtUtc: string }[];
  recentSellerApplications: SellerApplicationQueueItem[];
  recentProperties: { id: string; title: string; locality: string; district: string; status: string; askingPriceTotal: number; createdAtUtc: string }[];
  recentEnquiries: { id: string; listingTitle: string; buyerName: string; status: string; submittedAtUtc: string }[];
}

export interface AdminAuditEntry {
  id: string;
  timestampUtc: string;
  actorUserId?: string | null;
  action: string;
  entityType: string;
  entityId: string;
  previousStatus?: string | null;
  newStatus?: string | null;
  detail?: string | null;
}

export type SellerApplicationStatus = 'NotApplied' | 'PendingReview' | 'NeedsInformation' | 'Approved' | 'Rejected' | 'Suspended';

export interface SellerApplicationQueueItem {
  id: string;
  userId: string;
  applicantName: string;
  sellerType: 'IndividualOwner' | 'Promoter' | 'LicensedAgent';
  submittedAtUtc: string;
  status: SellerApplicationStatus;
  version: number;
}

export interface SellerApplicationQueueResponse {
  page: number;
  pageSize: number;
  hasMore: boolean;
  items: SellerApplicationQueueItem[];
}

export interface SellerApplicationDetailResponse {
  application: {
    id: string;
    userId: string;
    status: SellerApplicationStatus;
    applicantFeedback?: string | null;
    submittedAtUtc: string;
    reviewedAtUtc?: string | null;
    version: number;
    details: {
      applicantName: string;
      sellerType: 'IndividualOwner' | 'Promoter' | 'LicensedAgent';
      contactInformation: string;
      operatingDistrict: string;
      operatingLocality?: string | null;
      businessDetails?: string | null;
      authorisationInformation?: string | null;
      declaresAccuracy: boolean;
    };
  };
  sellerStatus?: SellerApplicationStatus | null;
  reviewedByUserId?: string | null;
  reviewNotes?: string | null;
  suspensionReason?: string | null;
}

export type EnquiryStatusType = 'Submitted' | 'Contacted' | 'Closed' | 'Spam';

export interface AdminEnquiryDto {
  id: string;
  listingId: string;
  listingTitle: string;
  listingLocality: string;
  listingDistrict: string;
  buyerUserId: string;
  buyerName: string;
  buyerPhone?: string | null;
  buyerEmail?: string | null;
  sellerId: string;
  sellerName: string;
  offeredPriceTotal?: number | null;
  message: string;
  status: EnquiryStatusType;
  submittedAtUtc: string;
  updatedAtUtc: string;
}

export interface AdminEnquiryQueueResponse {
  page: number;
  pageSize: number;
  hasMore: boolean;
  totalCount: number;
  submittedCount: number;
  contactedCount: number;
  closedCount: number;
  spamCount: number;
  items: AdminEnquiryDto[];
}

export const api = new ApiClient();

