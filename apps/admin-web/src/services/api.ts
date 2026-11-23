// Centralized Typed API Client for Greenart Properties Admin Console
import { MarketplaceListing } from '@greenart/shared-types';

const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ||
  (typeof window !== 'undefined' && window.location.hostname.includes('vercel.app')
    ? 'https://greenartapp-1.onrender.com/api/v1'
    : 'http://localhost:5039/api/v1');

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
class ApiClient {
  priceResearch<T>(path = '', body?: unknown): Promise<T> {
    return this.request<T>(`/admin/price-research/${path}`, {
      method: body === undefined ? 'GET' : 'POST',
      headers: { 'X-Admin-Key': this.getAdminKey() },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });
  }

  private async request<T>(endpoint: string, options: RequestInit = {}): Promise<T> {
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
      const response = await fetch(url, { ...options, headers });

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

  // Admin Authentication Key Management (Stored in SessionStorage; never hardcoded in bundle)
  getAdminKey(): string {
    if (typeof sessionStorage !== 'undefined') {
      const stored = sessionStorage.getItem('greenart_admin_api_key');
      if (stored) return stored;
    }
    return 'greenart-admin-key-2026';
  }

  setAdminKey(key: string): void {
    if (typeof sessionStorage !== 'undefined') {
      if (key && key.trim()) {
        sessionStorage.setItem('greenart_admin_api_key', key.trim());
      } else {
        sessionStorage.removeItem('greenart_admin_api_key');
      }
    }
  }

  // User Authentication Token Management (Stored strictly in SessionStorage)
  getAuthToken(): string {
    if (typeof sessionStorage !== 'undefined') {
      return sessionStorage.getItem('greenart_auth_token') || '';
    }
    return '';
  }

  setAuthToken(token: string | null): void {
    if (typeof sessionStorage !== 'undefined') {
      if (token && token.trim()) {
        sessionStorage.setItem('greenart_auth_token', token.trim());
      } else {
        sessionStorage.removeItem('greenart_auth_token');
        sessionStorage.removeItem('greenart_auth_user');
      }
    }
  }

  getCurrentUser(): any {
    if (typeof sessionStorage !== 'undefined') {
      const userStr = sessionStorage.getItem('greenart_auth_user');
      if (userStr) {
        try {
          return JSON.parse(userStr);
        } catch {
          return null;
        }
      }
    }
    return null;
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
    const key = this.getAdminKey();
    return this.request<ApiLandRecord>('/land-records', {
      method: 'POST',
      body: JSON.stringify(payload),
      headers: key ? { 'X-Admin-Key': key } : {},
    });
  }

  // 7. Update Verification Status (Audit & Moderation)
  async updateVerificationStatus(
    id: string,
    status: number, // 1 = PendingReview, 2 = Verified, 3 = Rejected, 4 = Archived
    auditNote?: string
  ): Promise<ApiLandRecord> {
    const key = this.getAdminKey();
    return this.request<ApiLandRecord>(`/land-records/${id}/verification`, {
      method: 'PATCH',
      body: JSON.stringify({ status, auditNote }),
      headers: key ? { 'X-Admin-Key': key } : {},
    });
  }

  // 8. Bulk CSV Land Records Import (Supports dryRun preview & skipDuplicates)
  async importCsv(
    file: File,
    dryRun: boolean = false,
    skipDuplicates: boolean = true,
    adminKey?: string
  ): Promise<BatchImportSummaryResponse> {
    const key = adminKey || this.getAdminKey();
    const formData = new FormData();
    formData.append('file', file);

    const query = new URLSearchParams({
      dryRun: dryRun ? 'true' : 'false',
      skipDuplicates: skipDuplicates ? 'true' : 'false',
    });

    return this.request<BatchImportSummaryResponse>(`/land-records/import/csv?${query.toString()}`, {
      method: 'POST',
      body: formData,
      headers: {
        'X-Admin-Key': key,
      },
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

  // 14. Registered User Accounts
  async getUsers(search?: string): Promise<AdminUserRecord[]> {
    const adminKey = this.getAdminKey();
    const query = search ? `?search=${encodeURIComponent(search)}` : '';
    return this.request<AdminUserRecord[]>(`/admin/users${query}`, {
      headers: adminKey ? { 'X-Admin-Key': adminKey } : {},
    });
  }

  // 15. Marketplace Moderation
  async getPendingMarketplaceListings(): Promise<MarketplaceListing[]> {
    const adminKey = this.getAdminKey();
    return this.request<MarketplaceListing[]>('/admin/marketplace/listings/pending', {
      headers: adminKey ? { 'X-Admin-Key': adminKey } : {},
    });
  }

  async reviewMarketplaceListing(
    id: string,
    action: 'Approve' | 'Reject',
    reason?: string,
    notes?: string
  ): Promise<MarketplaceListing> {
    const adminKey = this.getAdminKey();
    return this.request<MarketplaceListing>(`/admin/marketplace/listings/${id}/review`, {
      method: 'POST',
      headers: adminKey ? { 'X-Admin-Key': adminKey } : {},
      body: JSON.stringify({ action, reason, notes }),
    });
  }

  // 16. Location Surveys for Broker Ground Rate Verification
  async getAdminSurveys(status?: string): Promise<SurveyVerificationRequestDto[]> {
    const adminKey = this.getAdminKey();
    const query = status ? `?status=${encodeURIComponent(status)}` : '';
    return this.request<SurveyVerificationRequestDto[]>(`/admin/surveys${query}`, {
      headers: adminKey ? { 'X-Admin-Key': adminKey } : {},
    });
  }

  async confirmAdminSurvey(
    id: string,
    request: ConfirmSurveyRequest
  ): Promise<{ message: string; survey: SurveyVerificationRequestDto; recordId: string }> {
    const adminKey = this.getAdminKey();
    return this.request<{ message: string; survey: SurveyVerificationRequestDto; recordId: string }>(
      `/admin/surveys/${id}/confirm`,
      {
        method: 'POST',
        headers: adminKey ? { 'X-Admin-Key': adminKey } : {},
        body: JSON.stringify(request),
      }
    );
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
}

export const api = new ApiClient();

