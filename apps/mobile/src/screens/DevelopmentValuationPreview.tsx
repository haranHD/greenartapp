import React, { useEffect, useState } from 'react';
import { mobileApi, type AreaValuationResponse } from '../services/api';
import { ValuationScreen } from './ValuationScreen';

const pin = { latitude: 11.4471, longitude: 77.684 };
const noop = () => {};

export function DevelopmentValuationPreview() {
  const [attempt, setAttempt] = useState(0);
  const [estimate, setEstimate] = useState<AreaValuationResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    mobileApi.getDevelopmentAreaValuation(pin, controller.signal).then(result => {
      if (!controller.signal.aborted) setEstimate(result);
    }).catch(() => {
      if (!controller.signal.aborted) setError('Start the local GreenArt valuation fixture server on port 5057, then try again.');
    }).finally(() => {
      if (!controller.signal.aborted) setLoading(false);
    });
    return () => controller.abort();
  }, [attempt]);

  return <ValuationScreen developmentFixture bottomInset={0} estimateStep="result" setEstimateStep={noop}
    activeLocality="Bhavani" activeDistrict="Erode" targetLat={pin.latitude} targetLng={pin.longitude}
    showAdvancedCoords={false} setShowAdvancedCoords={noop} latInput="11.4471" setLatInput={noop}
    lngInput="77.6840" setLngInput={noop} handleManualCoordSubmit={noop}
    executeCalculation={() => setAttempt(value => value + 1)} loadingEstimate={loading} estimateError={error}
    estimate={estimate} handleGenerateValuationPdf={noop} setActiveTab={noop} nearbyAskingListings={[]}
    nearbyAskingError={null} loadingNearbyAsks={false} freshCategories={[]} onSelectListing={noop} />;
}
