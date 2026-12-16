import { uploadType } from '../services/nativeCompatibility';
import { convertCentToAcreRate } from '../utils/formatters';
import { AppText as Text, AppTextInput as TextInput } from './AppText';
import { EmptyPropertyIllustration } from './EmptyPropertyIllustration';
import { PremiumPressable } from './PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScreenUI, withScreenStyles } from '../theme/screenUI';
import { ScreenEntrance } from './ScreenEntrance';
import { PremiumTabNavigation, premiumTabScreenBackground } from './PremiumTabNavigation';
import { GpsCamera } from './GpsCamera';
import React, { useEffect, useRef, useState } from 'react';
import {
  View,
  TouchableOpacity,
  ScrollView,
  Alert,
  ActivityIndicator,
  Image,
} from 'react-native';
import * as RN from 'react-native';
import * as ImagePicker from 'expo-image-picker';
import * as DocumentPicker from 'expo-document-picker';
import {
  MarketplaceListing,
  ListingStatus,
  listingStatusLabel,
  SellerStatus,
  SellerType,
  LandUsageType,
  UserProfile,
} from '@greenart/shared-types';
import { mobileApi, PropertyDraftFields, SellerPropertyDraft } from '../services/api';
import { ScreenButton } from './ScreenButton';
import { authService } from '../services/auth';

import type { useSellerReview } from '../hooks/useSellerReview';

const usageLabels: Record<LandUsageType, string> = {
  [LandUsageType.Residential]: 'Residential',
  [LandUsageType.Commercial]: 'Commercial',
  [LandUsageType.AgriculturalWet]: 'Agricultural wet',
  [LandUsageType.AgriculturalDry]: 'Agricultural dry',
  [LandUsageType.Industrial]: 'Industrial',
  [LandUsageType.MixedUse]: 'Mixed use',
};

function ListingAction({ label, onPress, disabled }: {
  label: string;
  onPress: () => void;
  disabled?: boolean;
}) {
  const { reduced } = useReducedMotion();
  return (
    <PremiumPressable
      accessibilityLabel={label}
      reducedMotion={reduced}
      disabled={disabled}
      onPress={onPress}
      style={styles.pill}
    >
      <Text numberOfLines={1} style={styles.pillText}>{label}</Text>
    </PremiumPressable>
  );
}

function LandUsageSelector({ value, onChange }: {
  value: LandUsageType;
  onChange: (usage: LandUsageType) => void;
}) {
  const scroll = useRef<ScrollView>(null);
  const [viewport, setViewport] = useState(0);
  const [content, setContent] = useState(0);
  const items = useRef(new Map<LandUsageType, RN.LayoutRectangle>());
  const { reduced } = useReducedMotion();

  function reveal(usage: LandUsageType, animated: boolean) {
    const item = items.current.get(usage);
    if (!item || !viewport) return;
    const x = Math.max(0, item.x - (viewport - item.width) / 2);
    scroll.current?.scrollTo({ x, animated: animated && !reduced });
  }

  useEffect(() => {
    reveal(value, false);
  }, [value, viewport, content]);

  return (
    <View accessibilityRole="radiogroup" accessibilityLabel="Land usage type">
      <Text style={styles.inputLabel}>LAND USAGE TYPE</Text>
      <ScrollView
        ref={scroll}
        horizontal
        nestedScrollEnabled
        keyboardShouldPersistTaps="handled"
        showsHorizontalScrollIndicator={false}
        style={styles.pillScroll}
        contentContainerStyle={styles.pillRow}
        onLayout={event => setViewport(event.nativeEvent.layout.width)}
        onContentSizeChange={width => setContent(width)}
      >
        {Object.values(LandUsageType).map(usage => {
          const selected = value === usage;
          return (
            <TouchableOpacity
              key={usage}
              accessibilityRole="radio"
              accessibilityState={{ checked: selected }}
              accessibilityLabel={usageLabels[usage]}
              onLayout={event => items.current.set(usage, event.nativeEvent.layout)}
              onPress={() => selected ? reveal(usage, true) : onChange(usage)}
              activeOpacity={0.8}
              style={[styles.pill, selected && styles.pillActive]}
            >
              <Feather accessible={false} name={selected ? 'check-circle' : 'circle'}
                size={16} color={selected ? P.champagne : P.muted} />
              <Text numberOfLines={1} style={[styles.pillText, selected && styles.pillTextActive]}>
                {usageLabels[usage]}
              </Text>
            </TouchableOpacity>
          );
        })}
      </ScrollView>
    </View>
  );
}

export interface SellLandFlowViewProps {
  review: ReturnType<typeof useSellerReview>;
  userListings: MarketplaceListing[];
  visible: boolean;
  listingsLoading: boolean;
  listingsError: string | null;
  onSelectListing: (listing: MarketplaceListing) => void;
  currentUser?: UserProfile | null;
  onRefreshSellerListings?: () => Promise<void>;
}

interface QueuedMediaItem {
  localId: string;
  uri: string;
  name: string;
  mimeType: string;
  size?: number;
  webFile?: any;
  isCover: boolean;
  status: 'queued' | 'uploading' | 'uploaded' | 'failed';
  error?: string;
  remoteId?: string;
}

export const SellLandFlowView: React.FC<SellLandFlowViewProps> = ({
  review,
  userListings,
  visible,
  listingsLoading,
  listingsError,
  onSelectListing,
  currentUser,
  onRefreshSellerListings,
}) => {
  const { reduced } = useReducedMotion();
  const { width, fontScale } = RN.useWindowDimensions();
  const narrowForm = width / fontScale < 530;
  const columns = [styles.twoColRow, narrowForm && styles.stackedFields];
  const columnInput = [styles.inputGroup, narrowForm ? styles.stackedInput : styles.columnInput];
  const [activeSubTab, setActiveSubTab] = useState<'create' | 'workspace' | 'enquiries'>('workspace');

  const [submitting, setSubmitting] = useState(false);
  const operation = useRef(false);
  const submissionForm = useRef<ScrollView>(null);
  const [formMessage, setFormMessage] = useState<string | null>(null);
  const [workspaceMessage, setWorkspaceMessage] = useState<string | null>(null);
  const [workspaceError, setWorkspaceError] = useState<string | null>(null);

  // Seller Received Enquiries State
  const [sellerEnquiries, setSellerEnquiries] = useState<any[]>([]);
  const [loadingEnquiries, setLoadingEnquiries] = useState(false);
  const [enquiryError, setEnquiryError] = useState<string | null>(null);

  const loadSellerEnquiries = async () => {
    const token = authService.getAccessToken();
    if (!token) return;
    setLoadingEnquiries(true);
    setEnquiryError(null);
    try {
      const items = await mobileApi.getSellerEnquiries(token);
      setSellerEnquiries(items);
    } catch (err: any) {
      setEnquiryError(err?.message || 'Unable to load received enquiries.');
    } finally {
      setLoadingEnquiries(false);
    }
  };

  useEffect(() => {
    if (activeSubTab === 'enquiries') {
      void loadSellerEnquiries();
    }
  }, [activeSubTab, currentUser?.id]);

  const handleUpdateEnquiryStatus = async (enquiryId: string, status: 'Contacted' | 'Closed') => {
    const token = authService.getAccessToken();
    if (!token) return;
    try {
      const updated = await mobileApi.updateSellerEnquiryStatus(enquiryId, status, token);
      setSellerEnquiries((prev) => prev.map((e) => (e.id === enquiryId ? updated : e)));
    } catch (err: any) {
      setEnquiryError(err?.message || 'Unable to update enquiry status.');
    }
  };

  // Seller Verification State
  const { sellerStatus, loadingSellerStatus, refreshError } = review;
  const [sellerError, setSellerError] = useState<string | null>(null);
  const [showSellerForm, setShowSellerForm] = useState(false);
  const [submittingSellerApp, setSubmittingSellerApp] = useState(false);
  const [applicantName, setApplicantName] = useState(currentUser?.fullName || '');
  const [sellerTypeInput, setSellerTypeInput] = useState<SellerType>((currentUser?.sellerType as SellerType) || SellerType.IndividualOwner);
  const [contactInfo, setContactInfo] = useState(currentUser?.phoneNumber || currentUser?.email || '');
  const [operatingDistrict, setOperatingDistrict] = useState('Erode');
  const [operatingLocality, setOperatingLocality] = useState('');
  const [businessDetails, setBusinessDetails] = useState('');
  const [authorisationInfo, setAuthorisationInfo] = useState('');
  const [declaresAccuracy, setDeclaresAccuracy] = useState(true);

  useEffect(() => {
    if (showSellerForm) return;
    const d = sellerStatus?.application?.details;
    if (!d) return;
    setApplicantName(d.applicantName || currentUser?.fullName || '');
    setSellerTypeInput(d.sellerType || SellerType.IndividualOwner);
    setContactInfo(d.contactInformation || currentUser?.phoneNumber || currentUser?.email || '');
    setOperatingDistrict(d.operatingDistrict || 'Erode');
    setOperatingLocality(d.operatingLocality || '');
    setBusinessDetails(d.businessDetails || '');
    setAuthorisationInfo(d.authorisationInformation || '');
  }, [sellerStatus?.application?.details, showSellerForm]);

  const handleSubmitSellerApplication = async () => {
    if (submittingSellerApp) return;
    const token = authService.getAccessToken();
    if (!token) {
      setSellerError('Please sign in to apply for seller verification.');
      return;
    }
    if (!applicantName.trim() || !contactInfo.trim() || !operatingDistrict.trim()) {
      setSellerError('Full name, contact information, and operating district are required.');
      return;
    }
    if (sellerTypeInput === SellerType.LicensedAgent && !authorisationInfo.trim()) {
      setSellerError('Licensed agents must provide RERA or license authorisation details.');
      return;
    }
    if (!declaresAccuracy) {
      setSellerError('Please confirm that your seller verification details are accurate.');
      return;
    }

    setSubmittingSellerApp(true);
    setSellerError(null);
    try {
      const payload = {
        applicantName: applicantName.trim(),
        sellerType: sellerTypeInput,
        contactInformation: contactInfo.trim(),
        operatingDistrict: operatingDistrict.trim(),
        operatingLocality: operatingLocality.trim() || undefined,
        businessDetails: businessDetails.trim() || undefined,
        authorisationInformation: authorisationInfo.trim() || undefined,
        declaresAccuracy,
      };
      const isCorrection =
        (sellerStatus?.status === SellerStatus.NeedsInformation || sellerStatus?.status === SellerStatus.Rejected) &&
        sellerStatus.application?.version != null;

      const updated = isCorrection
        ? await mobileApi.correctSellerApplication(token, { ...payload, version: sellerStatus!.application!.version })
        : await mobileApi.applyAsSeller(token, payload);

      review.submitted(updated);
      setShowSellerForm(false);
    } catch (err: any) {
      setSellerError(err?.message || 'Unable to submit seller application.');
    } finally {
      setSubmittingSellerApp(false);
    }
  };

  // Form States for New Listing
  const [title, setTitle] = useState('');
  const [state, setState] = useState('Tamil Nadu');
  const [latitude, setLatitude] = useState('');
  const [longitude, setLongitude] = useState('');
  const draftSnapshot = useRef<SellerPropertyDraft | null>(null);
  const draftVersion = useRef(0);
  const [district, setDistrict] = useState('Coimbatore');
  const [taluk, setTaluk] = useState('');
  const [locality, setLocality] = useState('');
  const [streetAddress, setStreetAddress] = useState('');
  const [surveyNumber, setSurveyNumber] = useState('');
  const [landUsage, setLandUsage] = useState<LandUsageType>(LandUsageType.Residential);
  const [extentCent, setExtentCent] = useState('');
  const [roadWidthFeet, setRoadWidthFeet] = useState('');
  const [askingPriceTotal, setAskingPriceTotal] = useState('');
  const [description, setDescription] = useState('');
  const [queuedPhotos, setQueuedPhotos] = useState<QueuedMediaItem[]>([]);
  const [queuedDocs, setQueuedDocs] = useState<QueuedMediaItem[]>([]);
  const [activeDraftId, setActiveDraftId] = useState<string | null>(null);
  const [mediaError, setMediaError] = useState<string | null>(null);

  const MAX_FILE_BYTES = 10 * 1024 * 1024;

  const formatBytes = (bytes?: number) => {
    if (!bytes) return '';
    if (bytes >= 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  };

  const handlePickGalleryPhotos = async () => {
    setMediaError(null);
    const result = await ImagePicker.launchImageLibraryAsync({
      mediaTypes: ImagePicker.MediaTypeOptions.Images,
      allowsMultipleSelection: true,
      quality: 0.85,
      preferredAssetRepresentationMode: ImagePicker.UIImagePickerPreferredAssetRepresentationMode.Compatible,
      selectionLimit: 12,
    });
    if (result.canceled || !result.assets?.length) return;

    const added: QueuedMediaItem[] = [];
    for (const asset of result.assets) {
      if (asset.fileSize && asset.fileSize > MAX_FILE_BYTES) {
        setMediaError(`${asset.fileName || 'Photo'} exceeds the 10 MB limit.`);
        continue;
      }
      const mimeType = uploadType(asset.fileName || asset.uri, asset.mimeType);
      if (!mimeType) {
        setMediaError('Unsupported file format. Choose JPEG, PNG or WebP photos, or attach a PDF document.');
        continue;
      }
      added.push({
        localId: `ph-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        uri: asset.uri,
        name: asset.fileName || `photo_${Date.now()}.jpg`,
        mimeType,
        size: asset.fileSize,
        webFile: (asset as any).file,
        isCover: queuedPhotos.length === 0 && added.length === 0,
        status: 'queued',
      });
    }
    if (added.length > 0) {
      setQueuedPhotos((prev) => [...prev, ...added].slice(0, 12));
    }
  };

  const [cameraToken, setCameraToken] = useState<string | null>(null);

  const handlePickDocuments = async () => {
    setMediaError(null);
    const result = await DocumentPicker.getDocumentAsync({
      type: ['application/pdf', 'image/jpeg', 'image/png', 'image/webp'],
      multiple: true,
      copyToCacheDirectory: true,
    });
    if (result.canceled || !result.assets?.length) return;

    const added: QueuedMediaItem[] = [];
    for (const asset of result.assets) {
      if (asset.size && asset.size > MAX_FILE_BYTES) {
        setMediaError(`${asset.name} exceeds the 10 MB limit.`);
        continue;
      }
      const mimeType = uploadType(asset.name, asset.mimeType, true);
      if (!mimeType) {
        setMediaError('Unsupported file format. Choose JPEG, PNG or WebP photos, or attach a PDF document.');
        continue;
      }
      added.push({
        localId: `doc-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        uri: asset.uri,
        name: asset.name,
        mimeType,
        size: asset.size,
        webFile: (asset as any).file,
        isCover: false,
        status: 'queued',
      });
    }
    if (added.length > 0) {
      setQueuedDocs((prev) => [...prev, ...added].slice(0, 10));
    }
  };

  const handleSetCoverPhoto = (localId: string) => {
    if (operation.current) return;
    setQueuedPhotos((prev) => prev.map((p) => ({ ...p, isCover: p.localId === localId })));
  };

  const removeUploadedMedia = async (item: QueuedMediaItem) => {
    if (operation.current || item.status === 'uploading') return false;
    if (item.status !== 'uploaded') return true;
    const token = authService.getAccessToken();
    if (!item.remoteId || !activeDraftId || !token) return false;

    operation.current = true;
    setMediaError(null);
    try {
      await mobileApi.deletePropertyMedia(activeDraftId, item.remoteId, token);
      draftVersion.current++;
      return true;
    } catch (error) {
      setMediaError(error instanceof Error ? error.message : 'Unable to remove the attachment.');
      return false;
    } finally {
      operation.current = false;
    }
  };

  const handleRemoveQueuedPhoto = async (item: QueuedMediaItem) => {
    if (!await removeUploadedMedia(item)) return;
    setQueuedPhotos((previous) => {
      const next = previous.filter((photo) => photo.localId !== item.localId);
      if (next.length && !next.some((photo) => photo.isCover)) next[0] = { ...next[0], isCover: true };
      return next;
    });
  };

  const handleRemoveQueuedDoc = async (item: QueuedMediaItem) => {
    if (await removeUploadedMedia(item)) setQueuedDocs((previous) => previous.filter((doc) => doc.localId !== item.localId));
  };

  const uploadQueuedItem = async (
    draftId: string,
    item: QueuedMediaItem,
    kind: 'Photo' | 'VerificationDocument',
    token: string
  ): Promise<string | null> => {
    const setList = kind === 'Photo' ? setQueuedPhotos : setQueuedDocs;
    setList((prev) => prev.map((x) => (x.localId === item.localId ? { ...x, status: 'uploading', error: undefined } : x)));
    try {
      const uploaded = await mobileApi.uploadPropertyMedia(
        draftId,
        { uri: item.uri, name: item.name, mimeType: item.mimeType, size: item.size, webFile: item.webFile },
        kind,
        item.isCover,
        token
      );
      setList((prev) => prev.map((x) => (x.localId === item.localId ? { ...x, status: 'uploaded', remoteId: uploaded.id } : x)));
      draftVersion.current++;
      return uploaded.id;
    } catch (err: any) {
      setList((prev) => prev.map((x) => (x.localId === item.localId ? { ...x, status: 'failed', error: err?.message || 'Upload failed' } : x)));
      return null;
    }
  };

  const handleUpdateSaleStatus = async (item: MarketplaceListing, saleStatus: 'Sold' | 'Unpublished' | 'Available') => {
    const token = authService.getAccessToken();
    if (!token || operation.current || item.version === undefined) return;
    operation.current = true;
    setSubmitting(true);
    setWorkspaceError(null);
    setWorkspaceMessage(null);
    try {
      await mobileApi.updatePropertySaleStatus(item.id, saleStatus, item.version, token);
      setWorkspaceMessage(saleStatus === 'Available' ? 'Listing republished.' : saleStatus === 'Sold' ? 'Listing marked sold.' : 'Listing unpublished.');
      await onRefreshSellerListings?.();
    } catch (error) {
      setWorkspaceError(error instanceof Error ? error.message : 'Unable to update listing status.');
    } finally {
      operation.current = false;
      setSubmitting(false);
    }
  };

  const parsedExtent = Number(extentCent);
  const parsedTotal = Number(askingPriceTotal);
  const computedRatePerCent = parsedExtent > 0 ? Math.round(parsedTotal / parsedExtent) : 0;
  const computedExtentSqFt = Math.round(parsedExtent * 435.6);

  const clearEditor = () => {
    setTitle('');
    setState('Tamil Nadu');
    setDistrict('Coimbatore');
    setTaluk('');
    setLocality('');
    setStreetAddress('');
    setSurveyNumber('');
    setLandUsage(LandUsageType.Residential);
    setExtentCent('');
    setRoadWidthFeet('');
    setAskingPriceTotal('');
    setLatitude('');
    setLongitude('');
    setDescription('');
    setActiveDraftId(null);
    setQueuedPhotos([]);
    setQueuedDocs([]);
    setMediaError(null);
    setFormMessage(null);
    draftSnapshot.current = null;
    draftVersion.current = 0;
  };

  const openListingEditor = async (item: MarketplaceListing) => {
    if (operation.current) return;
    const token = authService.getAccessToken();
    if (!token) return;
    // Keep unfinished edits available when the seller briefly visits the workspace.
    if (activeDraftId === item.id) {
      setActiveSubTab('create');
      return;
    }
    if (activeDraftId || locality.trim() || queuedPhotos.length || queuedDocs.length) {
      setWorkspaceError('Finish or close the current editor before opening another listing.');
      return;
    }

    operation.current = true;
    setSubmitting(true);
    setWorkspaceError(null);
    setWorkspaceMessage(null);
    try {
      const draft = await mobileApi.getSellerPropertyDraft(item.id, token);
      if (![ListingStatus.Draft, ListingStatus.NeedsChanges, ListingStatus.Rejected, ListingStatus.Active].includes(draft.status)) {
        throw new Error('This listing is no longer editable. Refresh the workspace for its latest status.');
      }
      draftSnapshot.current = draft;
      draftVersion.current = draft.version;
      setActiveDraftId(draft.id);
      setTitle(draft.title);
      setState(draft.state ?? 'Tamil Nadu');
      setDistrict(draft.district);
      setTaluk(draft.taluk ?? '');
      setLocality(draft.locality);
      setStreetAddress(draft.streetAddress ?? '');
      setSurveyNumber(draft.surveyNumber ?? '');
      setLandUsage(draft.landUsage);
      setExtentCent(String(draft.extentCent));
      setRoadWidthFeet(String(draft.roadWidthFeet ?? ''));
      setAskingPriceTotal(String(draft.askingPriceTotal));
      setLatitude(String(draft.latitude));
      setLongitude(String(draft.longitude));
      setDescription(draft.description ?? '');
      const photos: QueuedMediaItem[] = [];
      const documents: QueuedMediaItem[] = [];
      for (const file of draft.media) {
        const isPhoto = file.kind === 0 || file.kind === 'Photo';
        const group = isPhoto ? photos : documents;
        group.push({
          localId: file.id, remoteId: file.id, status: 'uploaded', uri: '',
          name: isPhoto ? `Saved photo ${group.length + 1}` : `Saved document ${group.length + 1}`,
          mimeType: file.contentType, isCover: file.isCover,
        });
      }
      setQueuedPhotos(photos);
      setQueuedDocs(documents);
      setActiveSubTab('create');
      submissionForm.current?.scrollTo({ y: 0, animated: false });
    } catch (error) {
      setWorkspaceError(error instanceof Error ? error.message : 'Unable to open listing.');
    } finally {
      operation.current = false;
      setSubmitting(false);
    }
  };

  const retryUpload = async (item: QueuedMediaItem, kind: 'Photo' | 'VerificationDocument') => {
    const token = authService.getAccessToken();
    if (!token || !activeDraftId || operation.current) return;
    operation.current = true;
    try {
      await uploadQueuedItem(activeDraftId, item, kind, token);
    } finally {
      operation.current = false;
    }
  };

  const handleSubmitListing = async (status: ListingStatus, camera = false) => {
    if (operation.current) return;
    const token = authService.getAccessToken();
    const coordinates = { latitude: Number(latitude), longitude: Number(longitude) };
    const review = status === ListingStatus.PendingReview;

    let validationMessage: string | null = null;
    if (!token) validationMessage = 'Sign in to save a listing.';
    else if (!locality.trim() || !district.trim() || !state.trim()) validationMessage = 'Enter the locality, district and state.';
    else if (!Number.isFinite(parsedExtent) || parsedExtent <= 0) validationMessage = 'Enter a valid land extent in cents.';
    else if (!Number.isFinite(parsedTotal) || parsedTotal <= 0) validationMessage = 'Enter a valid total asking price.';
    else if (!latitude.trim() || !longitude.trim() || !Number.isFinite(coordinates.latitude) ||
      !Number.isFinite(coordinates.longitude) || Math.abs(coordinates.latitude) > 90 ||
      Math.abs(coordinates.longitude) > 180 || (coordinates.latitude === 0 && coordinates.longitude === 0)) {
      validationMessage = 'Enter valid latitude and longitude for the property.';
    } else if (roadWidthFeet.trim() && (!Number.isFinite(Number(roadWidthFeet)) || Number(roadWidthFeet) < 0)) {
      validationMessage = 'Enter a valid road width.';
    } else if (review && (!queuedPhotos.length || !queuedDocs.length)) {
      validationMessage = 'Add at least one property photo and one private verification document.';
    }
    setFormMessage(validationMessage);
    if (validationMessage || !token) return;

    operation.current = true;
    setSubmitting(true);
    setMediaError(null);
    setWorkspaceError(null);
    setWorkspaceMessage(null);
    try {
      const previous = draftSnapshot.current;
      const originalExtent = previous?.extentCent === parsedExtent;
      const payload: PropertyDraftFields = {
        title: title.trim() || `${parsedExtent} Cent ${landUsage} plot in ${locality.trim()}`,
        description: description.trim(),
        landUsage,
        area: originalExtent ? previous.enteredArea : parsedExtent,
        areaUnit: originalExtent ? previous.enteredAreaUnit : 'Cents',
        askingPriceTotal: parsedTotal,
        ...coordinates,
        locality: locality.trim(),
        taluk: taluk.trim() || undefined,
        district: district.trim(),
        state: state.trim(),
        streetAddress: streetAddress.trim() || undefined,
        surveyNumber: surveyNumber.trim() || undefined,
        roadWidthFeet: roadWidthFeet.trim() ? Number(roadWidthFeet) : undefined,
        negotiable: previous?.negotiable,
        pricingNotes: previous?.pricingNotes,
        village: previous?.village,
        landmark: previous?.landmark,
        landClassification: previous?.landClassification,
        sellerRelationship: previous?.sellerRelationship,
        roadAccess: previous?.roadAccess,
        roadFrontageFeet: previous?.roadFrontageFeet,
        waterAvailable: previous?.waterAvailable,
        electricityAvailable: previous?.electricityAvailable,
        fenced: previous?.fenced,
        plotDimensions: previous?.plotDimensions,
        approvalDetails: previous?.approvalDetails,
        version: draftVersion.current || undefined,
        savePrivately: true,
      };
      if (camera && previous?.status === ListingStatus.Active) {
        if (coordinates.latitude !== previous.latitude || coordinates.longitude !== previous.longitude)
          setMediaError('Save your changed property pin before taking a GPS photo.');
        else setCameraToken(token);
        return;
      }
      const saved = activeDraftId
        ? await mobileApi.updatePropertyDraft(activeDraftId, payload, token)
        : await mobileApi.createPropertyDraft(payload, token);
      setActiveDraftId(saved.id);
      draftSnapshot.current = saved;
      draftVersion.current = saved.version;
      if (camera) {
        setCameraToken(token);
        return;
      }

      let coverId: string | undefined;
      let allUploadsOk = true;
      for (const photo of queuedPhotos) {
        const id = photo.remoteId ?? await uploadQueuedItem(saved.id, photo, 'Photo', token);
        if (!id) allUploadsOk = false;
        else if (photo.isCover) coverId = id;
      }
      for (const doc of queuedDocs) {
        if (!doc.remoteId && !await uploadQueuedItem(saved.id, doc, 'VerificationDocument', token)) allUploadsOk = false;
      }
      if (!allUploadsOk) {
        setFormMessage('Your listing was saved. Retry or remove failed attachments before submitting.');
        return;
      }
      const existingCover = saved.media.find((file) => file.isCover)?.id;
      if (coverId && existingCover !== coverId && queuedPhotos.some((photo) => photo.remoteId === coverId)) {
        await mobileApi.reorderPropertyMedia(saved.id, coverId, undefined, token);
        draftVersion.current++;
      }
      const needsReview = saved.status !== ListingStatus.Active || draftVersion.current !== saved.version;
      if (review && needsReview) await mobileApi.submitPropertyForReview(saved.id, token);

      setWorkspaceMessage(review && needsReview ? 'Listing submitted for review.' : 'Listing saved.');
      clearEditor();
      setActiveSubTab('workspace');
      submissionForm.current?.scrollTo({ y: 0, animated: false });
      await onRefreshSellerListings?.();
    } catch (error) {
      setFormMessage(error instanceof Error ? error.message : 'Unable to save or submit property listing.');
    } finally {
      operation.current = false;
      setSubmitting(false);
    }
  };

  useEffect(() => {
    if (RN.Platform.OS !== 'android' || !visible || activeSubTab !== 'create') return;
    const handler = RN.BackHandler.addEventListener('hardwareBackPress', () => {
      if (!operation.current) setActiveSubTab('workspace');
      return true;
    });
    return () => handler.remove();
  }, [activeSubTab, visible]);

  return (
    <ScrollView ref={submissionForm} style={styles.container} contentContainerStyle={styles.contentContainer}
      keyboardShouldPersistTaps="handled" keyboardDismissMode="on-drag" automaticallyAdjustKeyboardInsets>
      <ScreenEntrance>
        {/* Top Header */}
        <View style={styles.header}>
          <View style={styles.badge}>
            <Text style={styles.badgeText}>LAND OWNER WORKSPACE</Text>
          </View>
          <Text style={styles.title}>Sell Land & Track Plots</Text>
          <Text style={styles.subtitle}>
            Direct institutional marketplace. List your plot with genuine survey numbers and title documents for verified buyers.
          </Text>
        </View>

        {/* Seller Verification Status & Onboarding Card */}
        <View style={styles.sellerVerificationCard}>
          <View style={styles.sellerHeaderRow}>
            <View style={{ flex: 1, gap: 2 }}>
              <Text style={styles.sellerCardEyebrow}>SELLER VERIFICATION</Text>
              <Text style={styles.sellerCardTitle}>
                {sellerStatus?.status === SellerStatus.Approved
                  ? 'Approved Verified Seller'
                  : sellerStatus?.status === SellerStatus.PendingReview
                    ? 'Application Under Review'
                    : sellerStatus?.status === SellerStatus.Rejected
                      ? 'Application Rejected'
                      : sellerStatus?.status === SellerStatus.NeedsInformation
                        ? 'Corrections Requested'
                        : sellerStatus?.status === SellerStatus.Suspended
                          ? 'Seller Access Suspended'
                          : 'Apply for Seller Access'}
              </Text>
            </View>
            <View
              style={[
                styles.sellerStatusBadge,
                sellerStatus?.status === SellerStatus.Approved && styles.sellerBadgeApproved,
                sellerStatus?.status === SellerStatus.PendingReview && styles.sellerBadgePending,
                (sellerStatus?.status === SellerStatus.Rejected || sellerStatus?.status === SellerStatus.Suspended) && styles.sellerBadgeRejected,
              ]}
            >
              <Text style={styles.sellerStatusBadgeText}>
                {sellerStatus?.status === SellerStatus.Approved
                  ? 'Approved'
                  : sellerStatus?.status === SellerStatus.PendingReview
                    ? 'Pending Review'
                    : sellerStatus?.status === SellerStatus.Rejected
                      ? 'Rejected'
                      : sellerStatus?.status === SellerStatus.NeedsInformation
                        ? 'Needs Info'
                        : sellerStatus?.status === SellerStatus.Suspended
                          ? 'Suspended'
                          : 'Not Applied'}
              </Text>
            </View>
          </View>

          {loadingSellerStatus && <ActivityIndicator size="small" color={P.violet} />}
          {(sellerError || refreshError) && <Text accessibilityRole="alert" style={styles.sellerErrorText}>{sellerError || refreshError}</Text>}

          {!authService.getAccessToken() ? (
            <Text style={styles.sellerHelperText}>
              Sign in from the Account tab to apply for seller verification or track your application status.
            </Text>
          ) : sellerStatus?.status === SellerStatus.Approved ? (
            <Text style={styles.sellerHelperText}>
              Verified as {sellerStatus.application?.details?.sellerType || 'Seller'} in {sellerStatus.application?.details?.operatingDistrict || 'Tamil Nadu'}.
              {sellerStatus.approvedAtUtc ? ` Approved ${new Date(sellerStatus.approvedAtUtc).toLocaleDateString('en-IN')}.` : ''}
            </Text>
          ) : sellerStatus?.status === SellerStatus.PendingReview ? (
            <Text style={styles.sellerHelperText}>
              Your seller application ({sellerStatus.application?.details?.sellerType}) for {sellerStatus.application?.details?.operatingDistrict} is pending admin review.
            </Text>
          ) : sellerStatus?.status === SellerStatus.Suspended ? (
            <Text style={styles.sellerErrorText}>
              Reason: {sellerStatus.suspensionReason || 'Contact support for details.'}
            </Text>
          ) : (
            <View style={{ gap: 10 }}>
              {(sellerStatus?.status === SellerStatus.Rejected || sellerStatus?.status === SellerStatus.NeedsInformation) && (
                <View style={styles.sellerFeedbackBox}>
                  <Text style={styles.sellerFeedbackLabel}>Reviewer Feedback</Text>
                  <Text style={styles.sellerFeedbackText}>
                    {sellerStatus.application?.applicantFeedback || 'Please review your seller details and resubmit.'}
                  </Text>
                </View>
              )}

              {!showSellerForm ? (
                <TouchableOpacity style={styles.sellerApplyBtn} onPress={() => setShowSellerForm(true)} activeOpacity={0.85}>
                  <Text style={styles.sellerApplyBtnText}>
                    {sellerStatus?.status === SellerStatus.Rejected || sellerStatus?.status === SellerStatus.NeedsInformation
                      ? 'Correct & Resubmit Application'
                      : 'Apply as Verified Seller'}
                  </Text>
                </TouchableOpacity>
              ) : (
                <View style={{ gap: 10, marginTop: 4 }}>
                  <View>
                    <Text style={styles.inputLabel}>APPLICANT NAME *</Text>
                    <TextInput style={styles.textInput} value={applicantName} onChangeText={setApplicantName} placeholder="Full legal name" />
                  </View>
                  <View>
                    <Text style={styles.inputLabel}>SELLER TYPE *</Text>
                    <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 8 }}>
                      {[
                        { value: SellerType.IndividualOwner, label: 'Individual Owner' },
                        { value: SellerType.Promoter, label: 'Promoter' },
                        { value: SellerType.LicensedAgent, label: 'Licensed Agent' },
                      ].map((t) => (
                        <TouchableOpacity
                          key={t.value}
                          style={[
                            styles.usagePill,
                            { flex: 0, flexGrow: 1, minWidth: '30%', paddingHorizontal: 10 },
                            sellerTypeInput === t.value && styles.usagePillActive,
                          ]}
                          onPress={() => setSellerTypeInput(t.value)}
                        >
                          <Text
                            style={[styles.usagePillText, sellerTypeInput === t.value && styles.usagePillTextActive]}
                            numberOfLines={1}
                          >
                            {t.label}
                          </Text>
                        </TouchableOpacity>
                      ))}
                    </View>
                  </View>
                  <View>
                    <Text style={styles.inputLabel}>CONTACT INFORMATION *</Text>
                    <TextInput style={styles.textInput} value={contactInfo} onChangeText={setContactInfo} placeholder="Phone number or email" />
                  </View>
                  <View style={columns}>
                    <View style={[styles.inputGroup, { flex: 1, marginBottom: 0 }]}>
                      <Text style={styles.inputLabel}>OPERATING DISTRICT *</Text>
                      <TextInput style={styles.textInput} value={operatingDistrict} onChangeText={setOperatingDistrict} placeholder="e.g. Erode" />
                    </View>
                    <View style={[styles.inputGroup, { flex: 1, marginBottom: 0 }]}>
                      <Text style={styles.inputLabel}>LOCALITY</Text>
                      <TextInput style={styles.textInput} value={operatingLocality} onChangeText={setOperatingLocality} placeholder="e.g. Perundurai" />
                    </View>
                  </View>
                  <View>
                    <Text style={styles.inputLabel}>DOCUMENT / BUSINESS DETAILS</Text>
                    <TextInput
                      style={[styles.textInput, { minHeight: 60 }]}
                      value={businessDetails}
                      onChangeText={setBusinessDetails}
                      multiline
                      placeholder="Patta/Chitta, ownership background, or agency details"
                    />
                  </View>
                  <View>
                    <Text style={styles.inputLabel}>
                      AUTHORISATION / RERA / ID REFERENCE {sellerTypeInput === SellerType.LicensedAgent ? '*' : '(OPTIONAL)'}
                    </Text>
                    <TextInput
                      style={styles.textInput}
                      value={authorisationInfo}
                      onChangeText={setAuthorisationInfo}
                      placeholder="RERA registration, broker license, or ID reference"
                    />
                  </View>
                  <TouchableOpacity
                    style={[styles.docCheckRow, declaresAccuracy && styles.docCheckRowSelected]}
                    onPress={() => setDeclaresAccuracy((prev) => !prev)}
                  >
                    <View style={[styles.checkbox, declaresAccuracy && styles.checkboxSelected]}>
                      {declaresAccuracy && <Text style={styles.checkboxCheck}>✓</Text>}
                    </View>
                    <Text style={[styles.docCheckLabel, declaresAccuracy && styles.docCheckLabelSelected]}>
                      I declare that all submitted seller details and documents are accurate.
                    </Text>
                  </TouchableOpacity>
                  <View style={{ flexDirection: 'row', gap: 10 }}>
                    <TouchableOpacity
                      style={[styles.sellerApplyBtn, { flex: 1 }, submittingSellerApp && { opacity: 0.6 }]}
                      onPress={handleSubmitSellerApplication}
                      disabled={submittingSellerApp}
                    >
                      <Text style={styles.sellerApplyBtnText}>
                        {submittingSellerApp ? 'Submitting...' : 'Submit Application'}
                      </Text>
                    </TouchableOpacity>
                    <TouchableOpacity
                      style={[styles.draftBtn, { paddingHorizontal: 14 }]}
                      onPress={() => setShowSellerForm(false)}
                      disabled={submittingSellerApp}
                    >
                      <Text style={styles.draftBtnText}>Cancel</Text>
                    </TouchableOpacity>
                  </View>
                </View>
              )}
            </View>
          )}
        </View>

        <PremiumTabNavigation
          accessibilityLabel="Property management"
          items={[
            { id: 'workspace', label: 'My Listings', icon: 'view-grid-outline', count: userListings.length },
            { id: 'create', label: activeDraftId ? 'Listing editor' : 'Post New Plot', icon: 'plus-box-outline' },
            { id: 'enquiries', label: 'Enquiries', icon: 'forum-outline', count: sellerEnquiries.length },
          ]}
          activeTab={activeSubTab}
          onTabChange={setActiveSubTab}
        />

        {activeSubTab === 'enquiries' ? (
          <View style={styles.workspaceBox}>
            <View style={{ gap: 10 }}>
              {loadingEnquiries && <ActivityIndicator size="small" color={P.violet} />}
              {enquiryError && <Text accessibilityRole="alert" style={styles.sellerErrorText}>{enquiryError}</Text>}
              {!loadingEnquiries && sellerEnquiries.length === 0 ? (
                <View style={styles.emptyWorkspace}>
                  <EmptyPropertyIllustration kind="document" />
                  <Text style={styles.emptyTitle}>No buyer enquiries yet</Text>
                  <Text style={styles.emptyMsg}>
                    Enquiries submitted by buyers on your approved listings will appear here.
                  </Text>
                </View>
              ) : (
                sellerEnquiries.map((enq) => (
                  <View key={enq.id} style={styles.listingCard}>
                    <View style={styles.listingTopRow}>
                      <Text style={styles.listingTitle}>{enq.listingTitle}</Text>
                      <View style={styles.sellerStatusBadge}>
                        <Text style={styles.sellerStatusBadgeText}>{enq.status}</Text>
                      </View>
                    </View>
                    <Text style={styles.listingLocality}>
                      Buyer: {enq.buyerName}
                      {enq.buyerPhone ? ` · ${enq.buyerPhone}` : ''}
                      {enq.buyerEmail ? ` · ${enq.buyerEmail}` : ''}
                    </Text>
                    {enq.offeredPriceTotal != null && (
                      <Text style={styles.sellerHelperText}>
                        Offered: ₹{Number(enq.offeredPriceTotal).toLocaleString('en-IN')}
                      </Text>
                    )}
                    <Text style={styles.sellerHelperText}>{enq.message}</Text>
                    <View style={{ flexDirection: 'row', gap: 8, marginTop: 6 }}>
                      {enq.status === 'Submitted' && (
                        <TouchableOpacity
                          style={[styles.sellerApplyBtn, { paddingHorizontal: 14 }]}
                          onPress={() => void handleUpdateEnquiryStatus(enq.id, 'Contacted')}
                        >
                          <Text style={styles.sellerApplyBtnText}>Mark Contacted</Text>
                        </TouchableOpacity>
                      )}
                      {enq.status !== 'Closed' && (
                        <TouchableOpacity
                          style={[styles.draftBtn, { paddingHorizontal: 14 }]}
                          onPress={() => void handleUpdateEnquiryStatus(enq.id, 'Closed')}
                        >
                          <Text style={styles.draftBtnText}>Close Enquiry</Text>
                        </TouchableOpacity>
                      )}
                    </View>
                  </View>
                ))
              )}
            </View>
          </View>
        ) : activeSubTab === 'workspace' ? (
          /* Workspace Screen */
          <View style={styles.workspaceBox}>
            {workspaceMessage && <Text accessibilityLiveRegion="polite" style={{ color: P.violet, marginBottom: 12 }}>{workspaceMessage}</Text>}
            {(workspaceError || listingsError) && <View style={styles.workspaceFeedback}>
              <Text accessibilityRole="alert" style={styles.sellerErrorText}>{workspaceError || listingsError}</Text>
              <ScreenButton label="Refresh listings" variant="compact" disabled={submitting}
                onPress={() => { setWorkspaceError(null); void onRefreshSellerListings?.(); }} />
            </View>}
            {listingsLoading && userListings.length === 0 ? <ActivityIndicator color={P.violet} /> : userListings.length === 0 && !listingsError ? (
              <View style={styles.emptyWorkspace}><EmptyPropertyIllustration kind="document" />
                <Text style={styles.emptyTitle}>No land plots listed yet</Text>
                <Text style={styles.emptyMsg}>
                  Post your land plot with survey numbers and title documents to connect with serious institutional and retail buyers.
                </Text>
                <PremiumPressable reducedMotion={reduced}
                  style={styles.ctaButton}
                  onPress={() => setActiveSubTab('create')}
                >
                  <Feather accessible={false} name="plus" size={17} color={P.champagne} /><Text style={styles.ctaButtonText}>Create First Plot Listing</Text>
                </PremiumPressable>
              </View>
            ) : (
              <View style={styles.listingStack}>
                {userListings.map((item) => {
                  const isPending = item.status === ListingStatus.PendingReview;
                  const isActive = item.status === ListingStatus.Active;
                  const isDraft = item.status === ListingStatus.Draft;
                  const isRejected = item.status === ListingStatus.Rejected;
                  const needsChanges = item.status === ListingStatus.NeedsChanges;
                  const mayEdit = isDraft || isRejected || needsChanges || isActive;

                  return (
                    <View key={item.id} style={styles.listingCard}>
                      <View style={styles.listingTopRow}>
                        <Text style={styles.listingLocality}>{item.locality}, {item.district}</Text>
                        <View
                          style={[
                            styles.statusTag,
                            isActive && styles.statusTagActive,
                            isPending && styles.statusTagPending,
                            isDraft && styles.statusTagDraft,
                            isRejected && styles.statusTagRejected,
                          ]}
                        >
                          <Text
                            style={[
                              styles.statusTagText,
                              isActive && styles.statusTextGreen,
                              isPending && styles.statusTextAmber,
                              isDraft && styles.statusTextGray,
                              isRejected && styles.statusTextRed,
                            ]}
                          >
                            {listingStatusLabel(item.status, item.saleStatus)}
                          </Text>
                        </View>
                      </View>

                      <Text style={styles.listingTitle}>{item.title}</Text>

                      <View style={[styles.listingMetricsRow, width < 385 && { flexDirection: 'column' }]}>
                        <View>
                          <Text style={styles.metricLabel}>EXTENT</Text>
                          <Text style={styles.metricValue}>{item.extentCent} Cents</Text>
                        </View>
                        <View>
                          <Text style={styles.metricLabel}>ASKING RATE</Text>
                          <Text style={styles.metricValue}>₹{(item.askingRatePerCent / 100000).toFixed(2)} L / Cent</Text>
                        </View>
                        <View>
                          <Text style={styles.metricLabel}>TOTAL VALUE</Text>
                          <Text style={styles.metricValueGreen}>₹{(item.askingPriceTotal / 100000).toFixed(2)} L</Text>
                        </View>
                      </View>

                      {item.rejectionReason && (
                        <View style={styles.rejectionNotice}>
                          <Text style={styles.rejectionTitle}>Reviewer Feedback:</Text>
                          <Text style={styles.rejectionMsg}>{item.rejectionReason}</Text>
                        </View>
                      )}

                      <View style={styles.listingFooterRow}>
                        <Text style={styles.footerDocsText}>
                          {item.images.length} photo{item.images.length === 1 ? '' : 's'}
                        </Text>
                        <ScrollView
                          horizontal
                          nestedScrollEnabled
                          showsHorizontalScrollIndicator={false}
                          keyboardShouldPersistTaps="handled"
                          style={styles.pillScroll}
                          contentContainerStyle={styles.pillRow}
                        >
                          {mayEdit && <ListingAction disabled={submitting}
                            label={needsChanges || isRejected ? 'Edit and resubmit' : isDraft ? 'Continue draft' : 'Edit listing'}
                            onPress={() => { void openListingEditor(item); }} />}
                          {isActive && item.saleStatus === 'Available' && <>
                            <ListingAction label="Unpublish" disabled={submitting}
                              onPress={() => void handleUpdateSaleStatus(item, 'Unpublished')} />
                            <ListingAction label="Mark sold" disabled={submitting}
                              onPress={() => RN.Platform.OS === 'web'
                                ? window.confirm('Mark this property as sold?') && void handleUpdateSaleStatus(item, 'Sold')
                                : Alert.alert('Mark as sold?', 'The property will leave the public marketplace.', [
                                  { text: 'Cancel', style: 'cancel' },
                                  { text: 'Mark sold', onPress: () => void handleUpdateSaleStatus(item, 'Sold') },
                                ])} />
                          </>}
                          {isActive && item.saleStatus === 'Unpublished' && <ListingAction label="Republish" disabled={submitting}
                            onPress={() => void handleUpdateSaleStatus(item, 'Available')} />}
                          {isActive && item.saleStatus === 'Available' && <ListingAction label="View public listing"
                            onPress={() => onSelectListing(item)} />}
                        </ScrollView>
                      </View>
                    </View>
                  );
                })}
              </View>
            )}
          </View>
        ) : (
          /* Form: Post New Plot */
          <View style={styles.formContainer}>
            <View style={styles.cardActions}>
              <ScreenButton label="Back to listings" variant="compact" disabled={submitting}
                onPress={() => setActiveSubTab('workspace')} />
              <ScreenButton label="Close editor" variant="compact" disabled={submitting} onPress={() => {
                const close = () => { clearEditor(); setActiveSubTab('workspace'); };
                if (RN.Platform.OS === 'web') { if (window.confirm('Close the editor and discard unsaved edits?')) close(); }
                else Alert.alert('Close listing editor?', 'Unsaved edits will be discarded.', [
                  { text: 'Keep editing', style: 'cancel' }, { text: 'Close editor', onPress: close },
                ]);
              }} />
            </View>
            {/* Section 1: Location & Revenue Coordinates */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>Property and location</Text>
              <View style={styles.inputGroup}>
                <Text style={styles.inputLabel}>LISTING TITLE</Text>
                <TextInput style={styles.textInput} accessibilityLabel="Listing title" value={title} onChangeText={setTitle}
                  maxLength={140} placeholder="Describe the plot" />
              </View>
              <View style={styles.inputGroup}>
                <Text style={styles.inputLabel}>STATE *</Text>
                <TextInput style={styles.textInput} accessibilityLabel="Listing state" value={state} onChangeText={setState}
                  placeholder="Tamil Nadu" />
              </View>

              <View style={styles.inputGroup}>
                <Text style={styles.inputLabel}>DISTRICT *</Text>
                <TextInput
                  style={styles.textInput}
                  accessibilityLabel="Listing district"
                  value={district}
                  onChangeText={setDistrict}
                  placeholder="e.g. Coimbatore, Erode, Tiruppur"
                  placeholderTextColor="#94A3B8"
                />
              </View>

              <View style={columns}>
                <View style={columnInput}>
                  <Text style={styles.inputLabel}>LOCALITY / VILLAGE *</Text>
                  <TextInput
                    style={styles.textInput}
                    accessibilityLabel="Listing locality"
                    value={locality}
                    onChangeText={setLocality}
                    placeholder="e.g. Saravanampatti"
                    placeholderTextColor="#94A3B8"
                  />
                </View>
                <View style={columnInput}>
                  <Text style={styles.inputLabel}>TALUK</Text>
                  <TextInput
                    style={styles.textInput}
                    accessibilityLabel="Listing taluk"
                    value={taluk}
                    onChangeText={setTaluk}
                    placeholder="e.g. Annur"
                    placeholderTextColor="#94A3B8"
                  />
                </View>
              </View>

              <View style={columns}>
                <View style={columnInput}>
                  <Text style={styles.inputLabel} numberOfLines={1}>SURVEY NUMBER</Text>
                  <TextInput
                    style={styles.textInput}
                    accessibilityLabel="Listing survey number"
                    value={surveyNumber}
                    onChangeText={setSurveyNumber}
                    placeholder="e.g. 318/2B"
                    placeholderTextColor="#94A3B8"
                  />
                </View>
                <View style={columnInput}>
                  <Text style={styles.inputLabel} numberOfLines={1}>STREET / LANDMARK</Text>
                  <TextInput
                    style={styles.textInput}
                    accessibilityLabel="Listing street or landmark"
                    value={streetAddress}
                    onChangeText={setStreetAddress}
                    placeholder="e.g. Near Bus Stand"
                    placeholderTextColor="#94A3B8"
                  />
                </View>
              </View>
            </View>

            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>Property coordinates</Text>
              <Text style={styles.docNotice}>Use your property pin. The marketplace shows an approximate location.</Text>
              <View style={columns}>
                <View style={columnInput}>
                  <Text style={styles.inputLabel}>LATITUDE *</Text>
                  <TextInput style={styles.textInput} accessibilityLabel="Property latitude" value={latitude}
                    onChangeText={setLatitude} inputMode="decimal" placeholder="11.01234" />
                </View>
                <View style={columnInput}>
                  <Text style={styles.inputLabel}>LONGITUDE *</Text>
                  <TextInput style={styles.textInput} accessibilityLabel="Property longitude" value={longitude}
                    onChangeText={setLongitude} inputMode="decimal" placeholder="76.95678" />
                </View>
              </View>
            </View>

            {/* Section 2: Land Extent & Usage */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>Land extent and use</Text>

              <View style={styles.inputGroup}>
                <LandUsageSelector value={landUsage} onChange={setLandUsage} />
              </View>

              <View style={columns}>
                <View style={columnInput}>
                  <Text style={styles.inputLabel}>EXTENT IN CENTS *</Text>
                  <TextInput
                    style={styles.textInput}
                    accessibilityLabel="Land extent in cents"
                    value={extentCent}
                    onChangeText={setExtentCent}
                    placeholder="e.g. 5.5"
                    placeholderTextColor="#94A3B8"
                    keyboardType="numeric"
                  />
                  {parsedExtent > 0 && (
                    <Text style={styles.helperText}>≈ {computedExtentSqFt.toLocaleString()} Sq.Ft • {(parsedExtent / 100).toFixed(2)} Acres</Text>
                  )}
                </View>

                <View style={columnInput}>
                  <Text style={styles.inputLabel}>ROAD WIDTH (FEET)</Text>
                  <TextInput
                    style={styles.textInput}
                    accessibilityLabel="Road width in feet"
                    value={roadWidthFeet}
                    onChangeText={setRoadWidthFeet}
                    placeholder="e.g. 30"
                    placeholderTextColor="#94A3B8"
                    keyboardType="numeric"
                  />
                </View>
              </View>
            </View>

            {/* Section 3: Commercial Pricing */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>Asking price</Text>

              <View style={styles.inputGroup}>
                <Text style={styles.inputLabel}>TOTAL SELLER ASKING PRICE (INR) *</Text>
                <TextInput
                  style={styles.textInput}
                  accessibilityLabel="Total asking price in rupees"
                  value={askingPriceTotal}
                  onChangeText={setAskingPriceTotal}
                  placeholder="e.g. 4950000 (49.5 Lakhs)"
                  placeholderTextColor="#94A3B8"
                  keyboardType="numeric"
                />
              </View>

              {computedRatePerCent > 0 && (
                <View style={styles.calculatedRateCard}>
                  <Text style={styles.calcRateLabel}>COMPUTED ASKING RATE PER CENT</Text>
                  <Text style={styles.calcRateValue}>₹{computedRatePerCent.toLocaleString('en-IN')} / Cent</Text>
                  <Text style={styles.calcRateSub}>
                    ≈ ₹{Math.round(computedRatePerCent / 435.6).toLocaleString('en-IN')} / sq.ft • {(() => {
                      const acreVal = convertCentToAcreRate(computedRatePerCent);
                      return acreVal >= 10000000 ? `₹${(acreVal / 10000000).toFixed(2)} Cr / Acre` : `₹${(acreVal / 100000).toFixed(2)} L / Acre`;
                    })()}
                  </Text>
                </View>
              )}
            </View>

            {/* Section 5: Property Photos & Private Verification Documents */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>Photographs and private documents</Text>
              <Text style={styles.docNotice}>
                Photographs are shown publicly only after approval. Verification documents remain private to you and administrators. Add a photo and a document to submit. Review does not establish legal title. Max 10 MB per file.
              </Text>

              {mediaError && <Text accessibilityRole="alert" style={styles.sellerErrorText}>{mediaError}</Text>}

              <View style={[styles.cardActions, { marginBottom: 12 }]}>
                <ScreenButton variant="compact" label="Upload from Gallery" disabled={submitting} onPress={() => void handlePickGalleryPhotos().catch(() => setMediaError('Could not open this file. Please try again.'))} />
                {RN.Platform.OS !== 'web' && <ScreenButton variant="compact" label="Capture GPS Photo"  disabled={submitting || queuedPhotos.length >= 12} onPress={() => void handleSubmitListing(ListingStatus.Draft, true)} />}
                <ScreenButton variant="compact" label="Attach document" disabled={submitting} onPress={() => void handlePickDocuments().catch(() => setMediaError('Could not open this file. Please try again.'))} />
              </View>

              {RN.Platform.OS !== 'web' && <Text style={styles.inputLabel}>{draftSnapshot.current?.status === ListingStatus.Active
                ? 'Adding a GPS photo removes this listing from publication until a new review.'
                : 'GPS Camera saves this draft privately before opening. GPS details stay private.'}</Text>}
              {cameraToken && activeDraftId && visible && <GpsCamera listing={activeDraftId} token={cameraToken}
                close={() => setCameraToken(null)}
                saved={(id, version, uri) => {
                  draftVersion.current = version;
                  setQueuedPhotos(prev => prev.some(x => x.remoteId === id) ? prev : [...prev, {
                    localId: id, remoteId: id, name: 'GPS photo', mimeType: 'image/jpeg', uri,
                    isCover: !prev.length, status: 'uploaded' as const,
                  }]);
                  setCameraToken(null);
                }} />}
              {queuedPhotos.length > 0 && (
                <View style={{ gap: 8, marginBottom: 14 }}>
                  <Text style={styles.inputLabel}>SELECTED PHOTOGRAPHS ({queuedPhotos.length}/12)</Text>
                  <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}>
                    {queuedPhotos.map((photo) => (
                      <View key={photo.localId} style={{ width: 136, backgroundColor: '#FAF8FC', borderRadius: 10, borderWidth: 1, borderColor: photo.isCover ? P.gold : P.border, padding: 6, gap: 4 }}>
                        {photo.uri ? <Image source={{ uri: photo.uri }} style={{ width: '100%', height: 84, borderRadius: 6, backgroundColor: '#E2E8F0' }} />
                          : <Feather accessible={false} name="image" size={24} color={P.purple} />}
                        <Text numberOfLines={1} style={{ fontSize: 11, fontWeight: '600', color: P.text }}>{photo.name}</Text>
                        <Text style={{ fontSize: 10, color: photo.status === 'failed' ? '#B91C1C' : photo.status === 'uploaded' ? '#15803D' : '#64748B' }}>
                          {photo.isCover ? '★ Cover · ' : ''}{photo.status === 'uploading' ? 'Uploading...' : photo.status === 'uploaded' ? 'Uploaded' : photo.status === 'failed' ? 'Failed' : 'Ready'}
                        </Text>
                        <View style={{ flexDirection: 'row', gap: 6, flexWrap: 'wrap' }}>
                          {!photo.isCover && (
                            <TouchableOpacity onPress={() => handleSetCoverPhoto(photo.localId)}>
                              <Text style={{ fontSize: 11, fontWeight: '700', color: P.purple }}>Set Cover</Text>
                            </TouchableOpacity>
                          )}
                          {photo.status === 'failed' && activeDraftId && (
                            <TouchableOpacity onPress={() => void retryUpload(photo, 'Photo')}>
                              <Text style={{ fontSize: 11, fontWeight: '700', color: '#B45309' }}>Retry</Text>
                            </TouchableOpacity>
                          )}
                          <TouchableOpacity onPress={() => void handleRemoveQueuedPhoto(photo)}>
                            <Text style={{ fontSize: 11, fontWeight: '700', color: '#B91C1C' }}>Remove</Text>
                          </TouchableOpacity>
                        </View>
                      </View>
                    ))}
                  </View>
                </View>
              )}

              {queuedDocs.length > 0 && (
                <View style={{ gap: 8, marginBottom: 8 }}>
                  <Text style={styles.inputLabel}>PRIVATE VERIFICATION DOCUMENTS ({queuedDocs.length}/10)</Text>
                  {queuedDocs.map((doc) => (
                    <View key={doc.localId} style={{ flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', padding: 10, borderRadius: 10, backgroundColor: '#F8FAFC', borderWidth: 1, borderColor: '#E2E8F0', gap: 8 }}>
                      <View style={{ flex: 1 }}>
                        <Text numberOfLines={1} style={{ fontSize: 12, fontWeight: '700', color: P.text }}>{doc.name}</Text>
                        <Text style={{ fontSize: 11, color: doc.status === 'failed' ? '#B91C1C' : doc.status === 'uploaded' ? '#15803D' : '#64748B' }}>
                          {formatBytes(doc.size)}{doc.size ? ' · ' : ''}{doc.status === 'uploading' ? 'Uploading...' : doc.status === 'uploaded' ? 'Uploaded' : doc.status === 'failed' ? (doc.error || 'Failed') : 'Ready'}
                        </Text>
                      </View>
                      <View style={{ flexDirection: 'row', gap: 10 }}>
                        {doc.status === 'failed' && activeDraftId && (
                          <TouchableOpacity onPress={() => void retryUpload(doc, 'VerificationDocument')}>
                            <Text style={{ fontSize: 12, fontWeight: '700', color: '#B45309' }}>Retry</Text>
                          </TouchableOpacity>
                        )}
                        <TouchableOpacity onPress={() => void handleRemoveQueuedDoc(doc)}>
                          <Text style={{ fontSize: 12, fontWeight: '700', color: '#B91C1C' }}>Remove</Text>
                        </TouchableOpacity>
                      </View>
                    </View>
                  ))}
                </View>
              )}
            </View>

            {/* Section 6: Description */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>Description</Text>
              <TextInput
                style={[styles.textInput, styles.textArea]}
                accessibilityLabel="Listing description"
                value={description}
                onChangeText={setDescription}
                placeholder="Mention proximity to arterial roads, water source, zoning clearance..."
                placeholderTextColor="#94A3B8"
                multiline
                numberOfLines={3}
              />
            </View>

            <View style={styles.buttonStack}>
              {formMessage && <Text accessibilityRole="alert" style={styles.sellerErrorText}>{formMessage}</Text>}
              <ScreenButton label="Submit for review" busy={submitting}
                onPress={() => void handleSubmitListing(ListingStatus.PendingReview)} />
              <ScreenButton label={draftSnapshot.current?.status === ListingStatus.Active ? 'Save changes' : 'Save privately'}
                variant="secondary" disabled={submitting} onPress={() => void handleSubmitListing(ListingStatus.Draft)} />
            </View>
          </View>
        )}
      </ScreenEntrance>
    </ScrollView>
  );
};

const styles = withScreenStyles({
  container: {
    flex: 1,
    backgroundColor: '#F8FAFC',
  },
  contentContainer: {
    width: '100%',
    maxWidth: 960,
    alignSelf: 'center',
    paddingHorizontal: 20,
    paddingTop: 24,
    paddingBottom: 32,
  },
  header: {
    marginBottom: 16,
  },
  badge: {
    alignSelf: 'flex-start',
    backgroundColor: '#FEFCE8',
    borderWidth: 1,
    borderColor: '#FDE68A',
    paddingHorizontal: 8,
    paddingVertical: 3,
    borderRadius: 4,
    marginBottom: 6,
  },
  badgeText: {
    fontSize: 10,
    fontWeight: '700',
    color: '#B45309',
  },
  title: {
    fontSize: 22,
    fontWeight: '800',
    color: '#0F172A',
  },
  subtitle: {
    fontSize: 12,
    color: '#475569',
    marginTop: 4,
    lineHeight: 18,
  },
  workspaceBox: {
    gap: 12,
  },
  emptyWorkspace: {
    backgroundColor: '#FFFFFF',
    borderRadius: 12,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    padding: 28,
    alignItems: 'center',
  },
  emptyTitle: {
    fontSize: 16,
    fontWeight: '700',
    color: '#0F172A',
    marginBottom: 6,
  },
  emptyMsg: {
    fontSize: 12,
    color: '#64748B',
    textAlign: 'center',
    lineHeight: 18,
    marginBottom: 16,
  },
  ctaButton: {
    backgroundColor: '#240046',
    paddingHorizontal: 16,
    paddingVertical: 10,
    borderRadius: 8,
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  ctaButtonText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
  },
  listingStack: {
    gap: 12,
  },
  listingCard: {
    backgroundColor: '#FFFFFF',
    borderRadius: 10,
    borderWidth: 1,
    borderColor: '#E2E8F0',
    padding: 14,
    shadowColor: '#0F172A',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.05,
    shadowRadius: 4,
    elevation: 2,
  },
  listingTopRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: 6,
  },
  listingLocality: {
    fontSize: 11,
    fontWeight: '700',
    color: '#64748B',
  },
  statusTag: {
    paddingHorizontal: 8,
    paddingVertical: 2,
    borderRadius: 4,
  },
  statusTagActive: {
    backgroundColor: '#FEFCE8',
    borderWidth: 1,
    borderColor: '#FDE68A',
  },
  statusTagPending: {
    backgroundColor: '#FEF3C7',
    borderWidth: 1,
    borderColor: '#FDE68A',
  },
  statusTagDraft: {
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  statusTagRejected: {
    backgroundColor: '#FEE2E2',
    borderWidth: 1,
    borderColor: '#FECACA',
  },
  statusTagText: {
    fontSize: 9,
    fontWeight: '800',
    letterSpacing: 0.3,
  },
  statusTextGreen: {
    color: '#B45309',
  },
  statusTextAmber: {
    color: '#B45309',
  },
  statusTextGray: {
    color: '#475569',
  },
  statusTextRed: {
    color: '#DC2626',
  },
  listingTitle: {
    fontSize: 14,
    fontWeight: '700',
    color: '#0F172A',
    marginBottom: 10,
  },
  listingMetricsRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    backgroundColor: '#F8FAFC',
    borderRadius: 6,
    padding: 10,
    marginBottom: 8,
  },
  metricLabel: {
    fontSize: 9,
    color: '#64748B',
    fontWeight: '700',
    marginBottom: 2,
  },
  metricValue: {
    fontSize: 12,
    fontWeight: '700',
    color: '#0F172A',
  },
  metricValueGreen: {
    fontSize: 12,
    fontWeight: '800',
    color: '#240046',
  },
  rejectionNotice: {
    backgroundColor: '#FEF2F2',
    borderWidth: 1,
    borderColor: '#FECACA',
    borderRadius: 6,
    padding: 8,
    marginBottom: 8,
  },
  rejectionTitle: {
    fontSize: 10,
    fontWeight: '700',
    color: '#DC2626',
    marginBottom: 2,
  },
  rejectionMsg: {
    fontSize: 11,
    color: '#991B1B',
  },
  listingFooterRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingTop: 8,
    borderTopWidth: 1,
    borderTopColor: '#FAF5FF',
  },
  footerDocsText: {
    fontSize: 11,
    color: '#64748B',
  },
  footerActionText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#240046',
  },
  workspaceFeedback: { alignItems: 'flex-start', gap: 8, marginBottom: 14 },
  cardActions: { flexDirection: 'row', flexWrap: 'wrap', gap: 8, alignItems: 'center' },
  stackedFields: { flexDirection: 'column', flexWrap: 'nowrap', alignItems: 'stretch', gap: 0 },
  stackedInput: { width: '100%' },
  columnInput: { flex: 1 },
  formContainer: {
    gap: 14,
  },
  formSection: {
    backgroundColor: '#FFFFFF',
    borderRadius: 10,
    borderWidth: 1,
    borderColor: '#E9D5FF',
    padding: 14,
    gap: 10,
  },
  formSectionTitle: {
    fontSize: 13,
    fontWeight: '800',
    color: '#0F172A',
    marginBottom: 4,
  },
  inputGroup: {
    gap: 4,
  },
  inputLabel: {
    fontSize: 10,
    fontWeight: '700',
    color: '#64748B',
    letterSpacing: 0.3,
  },
  textInput: {
    backgroundColor: '#FFFFFF',
    borderWidth: 1,
    borderColor: '#E2D9EC',
    borderRadius: 8,
    paddingHorizontal: 12,
    paddingVertical: 10,
    minHeight: 44,
    fontSize: 14,
    color: '#191225',
  },
  textArea: {
    height: 78,
    textAlignVertical: 'top',
  },
  twoColRow: {
    flexDirection: 'row',
    alignItems: 'flex-end',
    gap: 10,
  },
  helperText: {
    fontSize: 10,
    color: '#B45309',
    fontWeight: '600',
    marginTop: 2,
  },
  pillScroll: { width: '100%', flexGrow: 0 },
  pillRow: { gap: 8, flexDirection: 'row' },
  pill: {
    flexShrink: 0,
    minHeight: 44,
    flexDirection: 'row',
    alignItems: 'center',
    gap: 7,
    paddingHorizontal: 15,
    paddingVertical: 9,
    borderRadius: 999,
    backgroundColor: P.lavender,
  },
  pillActive: { backgroundColor: P.violet },
  pillText: {
    flexShrink: 1,
    fontSize: 13,
    lineHeight: 19,
    fontWeight: '600',
    color: P.text,
  },
  pillTextActive: { color: P.surface },
  usagePill: {
    flex: 1,
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#E9D5FF',
    paddingVertical: 8,
    borderRadius: 6,
    alignItems: 'center',
  },
  usagePillActive: {
    backgroundColor: '#240046',
    borderColor: '#D4AF37',
  },
  usagePillText: {
    fontSize: 11,
    fontWeight: '600',
    color: '#475569',
  },
  usagePillTextActive: {
    color: '#FFFFFF',
    fontWeight: '700',
  },
  calculatedRateCard: {
    backgroundColor: '#FEFCE8',
    borderWidth: 1,
    borderColor: '#FDE68A',
    borderRadius: 8,
    padding: 10,
    alignItems: 'center',
  },
  calcRateLabel: {
    fontSize: 9,
    fontWeight: '700',
    color: '#B45309',
    marginBottom: 2,
  },
  calcRateValue: {
    fontSize: 16,
    fontWeight: '800',
    color: '#240046',
  },
  calcRateSub: {
    fontSize: 10,
    color: '#B45309',
    marginTop: 2,
  },
  docNotice: {
    fontSize: 11,
    color: '#64748B',
    lineHeight: 16,
  },
  docCheckboxList: {
    gap: 8,
  },
  docCheckRow: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: '#FAF5FF',
    padding: 8,
    borderRadius: 6,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  docCheckRowSelected: {
    borderColor: '#D4AF37',
    backgroundColor: '#FAF5FF',
  },
  checkbox: {
    width: 18,
    height: 18,
    borderRadius: 4,
    borderWidth: 1.5,
    borderColor: '#94A3B8',
    alignItems: 'center',
    justifyContent: 'center',
    marginRight: 10,
  },
  checkboxSelected: {
    backgroundColor: '#240046',
    borderColor: '#D4AF37',
  },
  checkboxCheck: {
    color: '#FFFFFF',
    fontSize: 11,
    fontWeight: '800',
  },
  docCheckLabel: {
    fontSize: 12,
    color: '#334155',
  },
  docCheckLabelSelected: {
    fontWeight: '700',
    color: '#240046',
  },
  buttonStack: {
    gap: 10,
    marginTop: 6,
  },
  submitBtn: {
    backgroundColor: '#240046',
    paddingVertical: 12,
    borderRadius: 8,
    alignItems: 'center',
    borderWidth: 1,
    borderColor: '#D4AF37',
  },
  submitBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
  },
  draftBtn: {
    backgroundColor: '#FFFFFF',
    borderWidth: 1,
    borderColor: '#CBD5E1',
    paddingVertical: 10,
    borderRadius: 8,
    alignItems: 'center',
  },
  draftBtnText: {
    color: '#475569',
    fontSize: 14,
    fontWeight: '600',
  },
  sellerVerificationCard: { ...ScreenUI.card, borderTopWidth: 2, borderTopColor: P.gold, gap: 10 },
  sellerHeaderRow: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 10 },
  sellerCardEyebrow: { ...ScreenUI.eyebrow, fontSize: 10 },
  sellerCardTitle: { color: P.text, fontSize: 16, fontWeight: '700' },
  sellerStatusBadge: { backgroundColor: '#EDEBF0', paddingHorizontal: 10, paddingVertical: 4, borderRadius: 999 },
  sellerBadgeApproved: { backgroundColor: '#DCFCE7' },
  sellerBadgePending: { backgroundColor: '#FEF3C7' },
  sellerBadgeRejected: { backgroundColor: '#FEE2E2' },
  sellerStatusBadgeText: { fontSize: 11, fontWeight: '700', color: P.violet },
  sellerHelperText: { ...ScreenUI.subtitle, fontSize: 12 },
  sellerErrorText: { fontSize: 12, color: '#B91C1C', fontWeight: '600' },
  sellerFeedbackBox: { backgroundColor: '#FEF2F2', borderRadius: 10, padding: 10, borderWidth: 1, borderColor: '#FECACA', gap: 2 },
  sellerFeedbackLabel: { fontSize: 11, fontWeight: '700', color: '#991B1B' },
  sellerFeedbackText: { fontSize: 12, color: '#7F1D1D' },
  sellerApplyBtn: { ...ScreenUI.primary, paddingVertical: 11, alignItems: 'center', borderRadius: 10 },
  sellerApplyBtnText: { ...ScreenUI.primaryText, fontSize: 13 },
}, {
  container: { ...ScreenUI.canvas, backgroundColor: premiumTabScreenBackground }, header: { marginBottom: 0 }, badge: { backgroundColor: 'transparent', borderWidth: 0, padding: 0, marginBottom: 8 }, badgeText: ScreenUI.eyebrow, title: ScreenUI.heading, subtitle: { ...ScreenUI.subtitle, marginTop: 8 },
  workspaceBox: { marginTop: 0 }, emptyWorkspace: { ...ScreenUI.card, alignItems: 'center', padding: 24 }, emptyTitle: { color: P.text, fontSize: 18, lineHeight: 25, textAlign: 'center' }, emptyMsg: { ...ScreenUI.subtitle, textAlign: 'center', marginBottom: 20 }, ctaButton: ScreenUI.primary, ctaButtonText: ScreenUI.primaryText,
  listingCard: ScreenUI.card, listingTopRow: { flexWrap: 'wrap', gap: 10 }, listingLocality: { color: P.secondary }, listingTitle: { color: P.text, fontSize: 18, lineHeight: 25 }, listingMetricsRow: { flexWrap: 'wrap', gap: 14 }, listingFooterRow: { flexWrap: 'wrap', gap: 10 },
  formContainer: { gap: 18 }, formSection: ScreenUI.card, formSectionTitle: { color: P.violet, fontSize: 16, lineHeight: 24, fontWeight: '700', marginBottom: 16 }, inputLabel: { ...ScreenUI.section, fontSize: 11, marginBottom: 7 }, textInput: { ...ScreenUI.input, minWidth: 0 }, twoColRow: { flexWrap: 'wrap', gap: 12 }, inputGroup: { minWidth: 0, marginBottom: 16 }, helperText: { ...ScreenUI.subtitle, fontSize: 12 },
  usagePill: ScreenUI.chip, usagePillActive: ScreenUI.chipActive, usagePillText: ScreenUI.chipText, usagePillTextActive: ScreenUI.chipTextActive,
  calculatedRateCard: { backgroundColor: P.lavender, borderColor: P.border, borderRadius: 14, padding: 16 }, calcRateValue: { color: P.violet, fontSize: 23, lineHeight: 31 }, calcRateSub: { ...ScreenUI.subtitle, fontSize: 12 },
  docNotice: { ...ScreenUI.subtitle, marginBottom: 14 }, docCheckRow: { minHeight: 50, borderRadius: 12, borderColor: P.border, backgroundColor: P.surface, padding: 12 }, docCheckRowSelected: { borderColor: '#D9C4E9', backgroundColor: P.lavender }, docCheckLabel: { color: P.secondary, flex: 1, fontSize: 13, lineHeight: 20 }, docCheckLabelSelected: { color: P.violet },
  submitBtn: ScreenUI.primary, submitBtnText: ScreenUI.primaryText, draftBtn: ScreenUI.secondary, draftBtnText: ScreenUI.secondaryText,
});

