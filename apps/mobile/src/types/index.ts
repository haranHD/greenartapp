// Shared Application & Screen Types for Greenart Mobile

import { MobileTab } from '../components/FloatingBottomNav';
import {
  LandRecordDto,
  EstimateApiResponse,
  EstimateSuccessResponse,
  EstimateInsufficientDataResponse,
  LiveMarketCompsDto,
  SourceCitationDto,
  LocalityReference,
  LocalitySuggestionDto,
  NearbyLandRecordDto,
  HealthStatusResponse,
  ApiUnavailableError,
  ApiValidationError,
} from '../services/api';
import {
  MarketplaceListing,
  DocumentSubmission,
  ValuationPdfReport,
  ListingEnquiry,
} from '@greenart/shared-types';

export type EstimateStep = 'selection' | 'result';

export interface ValuationHistoryItem {
  id: string;
  locality: string;
  district: string;
  targetLat: number;
  targetLng: number;
  landUsage: number;
  landUsageLabel: string;
  ratePerCent: number;
  ratePerSqFt: number;
  basis: 'AdvertisedAskingPrice' | 'VerifiedCompletedSale';
  calculatedAt: string;
}

export {
  ApiUnavailableError,
  ApiValidationError,
};

export type {
  MobileTab,
  LandRecordDto,
  EstimateApiResponse,
  EstimateSuccessResponse,
  EstimateInsufficientDataResponse,
  LiveMarketCompsDto,
  SourceCitationDto,
  LocalityReference,
  LocalitySuggestionDto,
  NearbyLandRecordDto,
  HealthStatusResponse,
  MarketplaceListing,
  DocumentSubmission,
  ValuationPdfReport,
  ListingEnquiry,
};
