import { convertCentToAcreRate } from '../utils/formatters';
import { AppText as Text, AppTextInput as TextInput } from './AppText';
import { EmptyPropertyIllustration } from './EmptyPropertyIllustration';
import { PremiumPressable } from './PremiumPressable';
import { useReducedMotion } from '../hooks/useReducedMotion';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScreenUI, withScreenStyles } from '../theme/screenUI';
import { ScreenEntrance } from './ScreenEntrance';
import { PremiumChoice } from './PremiumChoice';
import React, { useEffect, useState } from 'react';
import {
  View,
  TouchableOpacity,
  ScrollView,
  StyleSheet,
  Alert,
  ActivityIndicator,
  Image,
  Linking,
} from 'react-native';
import * as RN from 'react-native';
import * as ImagePicker from 'expo-image-picker';
import * as DocumentPicker from 'expo-document-picker';
import {
  MarketplaceListing,
  ListingStatus,
  SellerStatus,
  SellerStatusDto,
  SellerType,
  LandUsageType,
  DocumentType,
  UserProfile,
} from '@greenart/shared-types';
import { mobileApi } from '../services/api';
import { authService } from '../services/auth';

export interface SellLandFlowViewProps {
  userListings: MarketplaceListing[];
  onSaveListing: (listing: MarketplaceListing) => Promise<boolean>;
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
  userListings,
  onSaveListing,
  onSelectListing,
  currentUser,
  onRefreshSellerListings,
}) => {
  const { reduced } = useReducedMotion();
  const [activeSubTab, setActiveSubTab] = useState<'create' | 'workspace' | 'enquiries'>('workspace');

  const [submitting, setSubmitting] = useState(false);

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
  const [sellerStatus, setSellerStatus] = useState<SellerStatusDto | null>(null);
  const [loadingSellerStatus, setLoadingSellerStatus] = useState(false);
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

  const loadSellerStatus = async () => {
    const token = authService.getAccessToken();
    if (!token) {
      setSellerStatus(null);
      return;
    }
    setLoadingSellerStatus(true);
    setSellerError(null);
    try {
      const status = await mobileApi.getMySellerStatus(token);
      setSellerStatus(status);
      if (status.application?.details) {
        const d = status.application.details;
        setApplicantName(d.applicantName || currentUser?.fullName || '');
        setSellerTypeInput(d.sellerType || SellerType.IndividualOwner);
        setContactInfo(d.contactInformation || currentUser?.phoneNumber || currentUser?.email || '');
        setOperatingDistrict(d.operatingDistrict || 'Erode');
        setOperatingLocality(d.operatingLocality || '');
        setBusinessDetails(d.businessDetails || '');
        setAuthorisationInfo(d.authorisationInformation || '');
      }
    } catch (err: any) {
      setSellerError(err?.message || 'Unable to load seller verification status.');
    } finally {
      setLoadingSellerStatus(false);
    }
  };

  useEffect(() => {
    void loadSellerStatus();
    const appState = (RN as any).AppState;
    const sub = appState?.addEventListener?.('change', (nextState: string) => {
      if (nextState === 'active') {
        void loadSellerStatus();
      }
    });
    return () => sub?.remove?.();
  }, [currentUser?.id]);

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

      setSellerStatus(updated);
      setShowSellerForm(false);
    } catch (err: any) {
      setSellerError(err?.message || 'Unable to submit seller application.');
    } finally {
      setSubmittingSellerApp(false);
    }
  };

  // Form States for New Listing
  const [district, setDistrict] = useState('Coimbatore');
  const [taluk, setTaluk] = useState('');
  const [locality, setLocality] = useState('');
  const [streetAddress, setStreetAddress] = useState('');
  const [surveyNumber, setSurveyNumber] = useState('');
  const [landUsage, setLandUsage] = useState<LandUsageType>(LandUsageType.Residential);
  const [extentCent, setExtentCent] = useState('');
  const [roadWidthFeet, setRoadWidthFeet] = useState('30');
  const [facing, setFacing] = useState('North');
  const [askingPriceTotal, setAskingPriceTotal] = useState('');
  const [description, setDescription] = useState('');
  const [selectedDocs, setSelectedDocs] = useState<{ [key in DocumentType]?: boolean }>({
    [DocumentType.PattaChitta]: true,
    [DocumentType.RegisteredSaleDeed]: true,
  });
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
    let perm = await ImagePicker.getMediaLibraryPermissionsAsync();
    const isPermitted = (p: ImagePicker.MediaLibraryPermissionResponse) =>
      p.granted || (p as any).accessPrivileges === 'limited';

    if (!isPermitted(perm)) {
      perm = await ImagePicker.requestMediaLibraryPermissionsAsync();
    }

    if (!isPermitted(perm)) {
      if (perm.canAskAgain === false) {
        setMediaError('Photo library access is disabled in system settings. Enable Photos permission in App Settings, or use Attach Document.');
        Alert.alert(
          'Photo Permission Needed',
          'Please allow Photos access in your device settings to select property images.',
          [
            { text: 'Cancel', style: 'cancel' },
            { text: 'Open Settings', onPress: () => { void (Linking as any).openSettings?.(); } },
          ]
        );
      } else {
        setMediaError('Photo library permission is required to select property photographs.');
      }
      return;
    }
    const result = await ImagePicker.launchImageLibraryAsync({
      mediaTypes: ImagePicker.MediaTypeOptions.Images,
      allowsMultipleSelection: true,
      quality: 0.85,
      selectionLimit: 12,
    });
    if (result.canceled || !result.assets?.length) return;

    const added: QueuedMediaItem[] = [];
    for (const asset of result.assets) {
      if (asset.fileSize && asset.fileSize > MAX_FILE_BYTES) {
        setMediaError(`${asset.fileName || 'Photo'} exceeds the 10 MB limit.`);
        continue;
      }
      added.push({
        localId: `ph-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        uri: asset.uri,
        name: asset.fileName || `photo_${Date.now()}.jpg`,
        mimeType: asset.mimeType || 'image/jpeg',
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

  const handleCapturePhoto = async () => {
    setMediaError(null);
    const perm = await ImagePicker.requestCameraPermissionsAsync();
    if (!perm.granted) {
      setMediaError('Camera permission is required to capture property photographs.');
      return;
    }
    const result = await ImagePicker.launchCameraAsync({
      mediaTypes: ImagePicker.MediaTypeOptions.Images,
      quality: 0.85,
    });
    if (result.canceled || !result.assets?.[0]) return;
    const asset = result.assets[0];
    if (asset.fileSize && asset.fileSize > MAX_FILE_BYTES) {
      setMediaError('Captured photo exceeds the 10 MB limit.');
      return;
    }
    setQueuedPhotos((prev) => [
      ...prev,
      {
        localId: `cam-${Date.now()}`,
        uri: asset.uri,
        name: asset.fileName || `camera_${Date.now()}.jpg`,
        mimeType: asset.mimeType || 'image/jpeg',
        size: asset.fileSize,
        webFile: (asset as any).file,
        isCover: prev.length === 0,
        status: 'queued' as const,
      },
    ].slice(0, 12));
  };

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
      added.push({
        localId: `doc-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        uri: asset.uri,
        name: asset.name,
        mimeType: asset.mimeType || 'application/pdf',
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
    setQueuedPhotos((prev) => prev.map((p) => ({ ...p, isCover: p.localId === localId })));
  };

  const handleRemoveQueuedPhoto = async (item: QueuedMediaItem) => {
    const token = authService.getAccessToken();
    if (item.status === 'uploaded' && item.remoteId && activeDraftId && token) {
      try {
        await mobileApi.deletePropertyMedia(activeDraftId, item.remoteId, token);
      } catch { }
    }
    setQueuedPhotos((prev) => {
      const next = prev.filter((p) => p.localId !== item.localId);
      if (next.length > 0 && !next.some((p) => p.isCover)) {
        next[0] = { ...next[0], isCover: true };
      }
      return next;
    });
  };

  const handleRemoveQueuedDoc = async (item: QueuedMediaItem) => {
    const token = authService.getAccessToken();
    if (item.status === 'uploaded' && item.remoteId && activeDraftId && token) {
      try {
        await mobileApi.deletePropertyMedia(activeDraftId, item.remoteId, token);
      } catch { }
    }
    setQueuedDocs((prev) => prev.filter((d) => d.localId !== item.localId));
  };

  const uploadQueuedItem = async (
    draftId: string,
    item: QueuedMediaItem,
    kind: 'Photo' | 'VerificationDocument',
    token: string
  ): Promise<boolean> => {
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
      return true;
    } catch (err: any) {
      setList((prev) => prev.map((x) => (x.localId === item.localId ? { ...x, status: 'failed', error: err?.message || 'Upload failed' } : x)));
      return false;
    }
  };

  const handleUpdateSaleStatus = async (item: MarketplaceListing & { version?: number }, saleStatus: 'Sold' | 'Unpublished' | 'Available') => {
    const token = authService.getAccessToken();
    if (!token) return;
    try {
      await mobileApi.updatePropertySaleStatus(item.id, saleStatus, item.version ?? 1, token);
      await onRefreshSellerListings?.();
    } catch (err: any) {
      alert(err?.message || 'Unable to update listing status.');
    }
  };

  const parsedExtent = parseFloat(extentCent) || 0;
  const parsedTotal = parseFloat(askingPriceTotal) || 0;
  const computedRatePerCent = parsedExtent > 0 ? Math.round(parsedTotal / parsedExtent) : 0;
  const computedExtentSqFt = Math.round(parsedExtent * 435.6);

  const handleToggleDoc = (docType: DocumentType) => {
    setSelectedDocs((prev) => ({
      ...prev,
      [docType]: !prev[docType],
    }));
  };

  const handleSubmitListing = async (status: ListingStatus) => {
    if (submitting) return;
    const token = authService.getAccessToken();
    if (!token) {
      alert('You must be signed in to create a property listing.');
      return;
    }
    if (!locality.trim()) {
      alert('Locality is required.');
      return;
    }
    if (parsedExtent <= 0) {
      alert('Please enter a valid land extent in Cents.');
      return;
    }
    if (parsedTotal <= 0) {
      alert('Please enter a valid total asking price.');
      return;
    }

    setSubmitting(true);
    setMediaError(null);
    try {
      let draftId = activeDraftId;
      if (!draftId) {
        const title = `${parsedExtent} Cents ${landUsage} Plot in ${locality.trim()}`;
        const desc = description.trim() || `Clear title ${landUsage.toLowerCase()} plot in ${locality.trim()}, ${district.trim()}. Extent: ${parsedExtent} Cents (${computedExtentSqFt} sq.ft). Road width: ${roadWidthFeet} ft.`;
        const draft = await mobileApi.createPropertyDraft({
          title,
          description: desc,
          landUsage: String(landUsage),
          area: parsedExtent,
          areaUnit: 'Cents',
          askingPriceTotal: parsedTotal,
          latitude: 11.0168,
          longitude: 76.9558,
          locality: locality.trim(),
          taluk: taluk.trim() || undefined,
          district: district.trim(),
          state: 'Tamil Nadu',
          streetAddress: streetAddress.trim() || undefined,
          surveyNumber: surveyNumber.trim() || undefined,
          roadWidthFeet: parseFloat(roadWidthFeet) || 30,
        }, token);
        draftId = draft.id as string;
        setActiveDraftId(draftId);
      }

      let allUploadsOk = true;
      for (const photo of queuedPhotos) {
        if (photo.status === 'uploaded') continue;
        const ok = await uploadQueuedItem(draftId, photo, 'Photo', token);
        if (!ok) allUploadsOk = false;
      }
      for (const doc of queuedDocs) {
        if (doc.status === 'uploaded') continue;
        const ok = await uploadQueuedItem(draftId, doc, 'VerificationDocument', token);
        if (!ok) allUploadsOk = false;
      }

      if (!allUploadsOk) {
        setMediaError('Some files failed to upload. Your draft is saved—tap Retry on failed files and submit again.');
        return;
      }

      if (status === ListingStatus.PendingReview) {
        await mobileApi.submitPropertyForReview(draftId, token);
        alert('Your plot and media have been submitted for administrative review.');
      } else {
        alert('Your plot draft and uploaded media have been saved.');
      }

      setActiveDraftId(null);
      setQueuedPhotos([]);
      setQueuedDocs([]);
      await onRefreshSellerListings?.();
      setActiveSubTab('workspace');
    } catch (err: any) {
      alert(err?.message || 'Unable to save or submit property listing.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <ScrollView style={styles.container} contentContainerStyle={styles.contentContainer} keyboardShouldPersistTaps="handled">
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
          {sellerError && <Text accessibilityRole="alert" style={styles.sellerErrorText}>{sellerError}</Text>}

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
                  <View style={styles.twoColRow}>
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

        <View style={styles.subTabRow}>
          <PremiumChoice variant="segment" label={`My Listings (${userListings.length})`} selected={activeSubTab === 'workspace'} onPress={() => setActiveSubTab('workspace')} />
          <PremiumChoice variant="segment" label="Post New Plot" selected={activeSubTab === 'create'} onPress={() => setActiveSubTab('create')} />
          <PremiumChoice variant="segment" label={`Enquiries (${sellerEnquiries.length})`} selected={activeSubTab === 'enquiries'} onPress={() => setActiveSubTab('enquiries')} />
        </View>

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
            {userListings.length === 0 ? (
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

                  return (
                    <TouchableOpacity
                      key={item.id}
                      style={styles.listingCard}
                      onPress={() => onSelectListing(item)}
                      activeOpacity={0.8}
                    >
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
                            {String(item.status ?? 'Draft').toUpperCase()}
                          </Text>
                        </View>
                      </View>

                      <Text style={styles.listingTitle}>{item.title}</Text>

                      <View style={styles.listingMetricsRow}>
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
                        <View style={{ flexDirection: 'row', gap: 10, alignItems: 'center' }}>
                          {isActive && (item as any).saleStatus !== 'Unpublished' && (
                            <>
                              <TouchableOpacity onPress={() => void handleUpdateSaleStatus(item as any, 'Sold')}>
                                <Text style={{ fontSize: 12, fontWeight: '700', color: '#15803D' }}>Mark Sold</Text>
                              </TouchableOpacity>
                              <TouchableOpacity onPress={() => void handleUpdateSaleStatus(item as any, 'Unpublished')}>
                                <Text style={{ fontSize: 12, fontWeight: '700', color: '#B45309' }}>Unpublish</Text>
                              </TouchableOpacity>
                            </>
                          )}
                          {isActive && (item as any).saleStatus === 'Unpublished' && (
                            <TouchableOpacity onPress={() => void handleUpdateSaleStatus(item as any, 'Available')}>
                              <Text style={{ fontSize: 12, fontWeight: '700', color: '#5A189A' }}>Republish</Text>
                            </TouchableOpacity>
                          )}
                          <Text style={styles.footerActionText}>Manage Listing →</Text>
                        </View>
                      </View>
                    </TouchableOpacity>
                  );
                })}
              </View>
            )}
          </View>
        ) : (
          /* Form: Post New Plot */
          <View style={styles.formContainer}>
            {/* Section 1: Location & Revenue Coordinates */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>1. Revenue & Location Identifiers</Text>

              <View style={styles.inputGroup}>
                <Text style={styles.inputLabel}>DISTRICT (TAMIL NADU) *</Text>
                <TextInput
                  style={styles.textInput}
                  accessibilityLabel="Listing district"
                  value={district}
                  onChangeText={setDistrict}
                  placeholder="e.g. Coimbatore, Erode, Tiruppur"
                  placeholderTextColor="#94A3B8"
                />
              </View>

              <View style={styles.twoColRow}>
                <View style={[styles.inputGroup, { flex: 1 }]}>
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
                <View style={[styles.inputGroup, { flex: 1 }]}>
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

              <View style={styles.twoColRow}>
                <View style={[styles.inputGroup, { flex: 1 }]}>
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
                <View style={[styles.inputGroup, { flex: 1 }]}>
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

            {/* Section 2: Land Extent & Usage */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>2. Land Extent & Usage</Text>

              <View style={styles.inputGroup}>
                <Text style={styles.inputLabel}>LAND USAGE TYPE</Text>
                <View style={styles.usagePills}>
                  {[LandUsageType.Residential, LandUsageType.Commercial, LandUsageType.AgriculturalWet].map((u) => (
                    <PremiumChoice key={u} label={u === 'AgriculturalWet' ? 'Agricultural' : u} selected={landUsage === u} onPress={() => setLandUsage(u)} />
                  ))}
                </View>
              </View>

              <View style={styles.twoColRow}>
                <View style={[styles.inputGroup, { flex: 1 }]}>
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

                <View style={[styles.inputGroup, { flex: 1 }]}>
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
              <Text style={styles.formSectionTitle}>3. Asking price</Text>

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

            {/* Section 4: Title Documents Checklist */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>4. Title & Revenue Proof Documents</Text>
              <Text style={styles.docNotice}>
                Record which ownership documents are available. Document review is required before relying on them as title evidence.
              </Text>

              <View style={styles.docCheckboxList}>
                {[
                  { type: DocumentType.PattaChitta, label: 'Patta / Chitta Revenue Record' },
                  { type: DocumentType.RegisteredSaleDeed, label: 'Registered Sale Deed Copy' },
                  { type: DocumentType.FMBPlan, label: 'Field Measurement Book (FMB) Sketch' },
                  { type: DocumentType.EncumbranceCertificate, label: 'Encumbrance Certificate (EC)' },
                ].map((doc) => {
                  const isSelected = !!selectedDocs[doc.type];
                  return (
                    <TouchableOpacity
                      key={doc.type}
                      accessibilityRole="checkbox" accessibilityState={{ checked: isSelected }}
                      style={[styles.docCheckRow, isSelected && styles.docCheckRowSelected]}
                      onPress={() => handleToggleDoc(doc.type)}
                      activeOpacity={0.7}
                    >
                      <View style={[styles.checkbox, isSelected && styles.checkboxSelected]}>
                        {isSelected && <Text style={styles.checkboxCheck}>✓</Text>}
                      </View>
                      <Text style={[styles.docCheckLabel, isSelected && styles.docCheckLabelSelected]}>
                        {doc.label}
                      </Text>
                    </TouchableOpacity>
                  );
                })}
              </View>
            </View>

            {/* Section 5: Property Photos & Private Verification Documents */}
            <View style={styles.formSection}>
              <Text style={styles.formSectionTitle}>5. Property Photographs & Documents</Text>
              <Text style={styles.docNotice}>
                Photographs are shown publicly only after approval. Verification documents remain private to you and administrators. Max 10 MB per file.
              </Text>

              {mediaError && <Text accessibilityRole="alert" style={styles.sellerErrorText}>{mediaError}</Text>}

              <View style={{ flexDirection: 'row', gap: 10, flexWrap: 'wrap', marginBottom: 12 }}>
                <TouchableOpacity style={[styles.draftBtn, { paddingHorizontal: 14 }]} onPress={() => void handlePickGalleryPhotos()}>
                  <Text style={styles.draftBtnText}>+ Select Photos</Text>
                </TouchableOpacity>
                <TouchableOpacity style={[styles.draftBtn, { paddingHorizontal: 14 }]} onPress={() => void handleCapturePhoto()}>
                  <Text style={styles.draftBtnText}>📷 Camera</Text>
                </TouchableOpacity>
                <TouchableOpacity style={[styles.draftBtn, { paddingHorizontal: 14 }]} onPress={() => void handlePickDocuments()}>
                  <Text style={styles.draftBtnText}>📄 Attach Document</Text>
                </TouchableOpacity>
              </View>

              {queuedPhotos.length > 0 && (
                <View style={{ gap: 8, marginBottom: 14 }}>
                  <Text style={styles.inputLabel}>SELECTED PHOTOGRAPHS ({queuedPhotos.length}/12)</Text>
                  <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}>
                    {queuedPhotos.map((photo) => (
                      <View key={photo.localId} style={{ width: 136, backgroundColor: '#FAF8FC', borderRadius: 10, borderWidth: 1, borderColor: photo.isCover ? P.gold : P.border, padding: 6, gap: 4 }}>
                        <Image source={{ uri: photo.uri }} style={{ width: '100%', height: 84, borderRadius: 6, backgroundColor: '#E2E8F0' }} />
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
                            <TouchableOpacity onPress={() => { const t = authService.getAccessToken(); if (t) void uploadQueuedItem(activeDraftId, photo, 'Photo', t); }}>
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
                          <TouchableOpacity onPress={() => { const t = authService.getAccessToken(); if (t) void uploadQueuedItem(activeDraftId, doc, 'VerificationDocument', t); }}>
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
              <Text style={styles.formSectionTitle}>6. Description & Highlights</Text>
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

            {/* Action Buttons */}
            <View style={styles.buttonStack}>
              <PremiumPressable reducedMotion={reduced}
                style={styles.submitBtn}
                disabled={submitting}
                onPress={() => handleSubmitListing(ListingStatus.PendingReview)}
              >
                <Text style={styles.submitBtnText}>{submitting ? 'Submitting…' : 'Submit for Review →'}</Text>
              </PremiumPressable>

              <PremiumPressable reducedMotion={reduced}
                style={styles.draftBtn}
                disabled={submitting}
                onPress={() => handleSubmitListing(ListingStatus.Draft)}
              >
                <Text style={styles.draftBtnText}>Save as Private Draft</Text>
              </PremiumPressable>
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
  subTabRow: {
    flexDirection: 'row',
    backgroundColor: '#FAF5FF',
    borderRadius: 8,
    padding: 3,
    marginBottom: 16,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  subTabBtn: {
    flex: 1,
    paddingVertical: 8,
    alignItems: 'center',
    borderRadius: 6,
  },
  subTabBtnActive: {
    backgroundColor: '#FFFFFF',
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.1,
    shadowRadius: 2,
    elevation: 2,
  },
  subTabBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: '#64748B',
  },
  subTabBtnTextActive: {
    color: '#240046',
    fontWeight: '700',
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
  usagePills: {
    flexDirection: 'row',
    gap: 8,
    marginTop: 4,
  },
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
  container: ScreenUI.canvas, header: { marginBottom: 0 }, badge: { backgroundColor: 'transparent', borderWidth: 0, padding: 0, marginBottom: 8 }, badgeText: ScreenUI.eyebrow, title: ScreenUI.heading, subtitle: { ...ScreenUI.subtitle, marginTop: 8 },
  subTabRow: ScreenUI.segments, workspaceBox: { marginTop: 0 }, emptyWorkspace: { ...ScreenUI.card, alignItems: 'center', padding: 24 }, emptyTitle: { color: P.text, fontSize: 18, lineHeight: 25, textAlign: 'center' }, emptyMsg: { ...ScreenUI.subtitle, textAlign: 'center', marginBottom: 20 }, ctaButton: ScreenUI.primary, ctaButtonText: ScreenUI.primaryText,
  listingCard: ScreenUI.card, listingTopRow: { flexWrap: 'wrap', gap: 10 }, listingLocality: { color: P.secondary }, listingTitle: { color: P.text, fontSize: 18, lineHeight: 25 }, listingMetricsRow: { flexWrap: 'wrap', gap: 18 }, listingFooterRow: { flexWrap: 'wrap', gap: 10 },
  formContainer: { gap: 18 }, formSection: ScreenUI.card, formSectionTitle: { color: P.violet, fontSize: 16, lineHeight: 24, fontWeight: '700', marginBottom: 16 }, inputLabel: { ...ScreenUI.section, fontSize: 11, marginBottom: 7 }, textInput: { ...ScreenUI.input, minWidth: 0 }, twoColRow: { flexWrap: 'wrap', gap: 12 }, inputGroup: { minWidth: 0, marginBottom: 16 }, helperText: { ...ScreenUI.subtitle, fontSize: 12 },
  usagePill: ScreenUI.chip, usagePillActive: ScreenUI.chipActive, usagePillText: ScreenUI.chipText, usagePillTextActive: ScreenUI.chipTextActive,
  calculatedRateCard: { backgroundColor: P.lavender, borderColor: P.border, borderRadius: 14, padding: 16 }, calcRateValue: { color: P.violet, fontSize: 23, lineHeight: 31 }, calcRateSub: { ...ScreenUI.subtitle, fontSize: 12 },
  docNotice: { ...ScreenUI.subtitle, marginBottom: 14 }, docCheckRow: { minHeight: 50, borderRadius: 12, borderColor: P.border, backgroundColor: P.surface, padding: 12 }, docCheckRowSelected: { borderColor: '#D9C4E9', backgroundColor: P.lavender }, docCheckLabel: { color: P.secondary, flex: 1, fontSize: 13, lineHeight: 20 }, docCheckLabelSelected: { color: P.violet },
  submitBtn: ScreenUI.primary, submitBtnText: ScreenUI.primaryText, draftBtn: ScreenUI.secondary, draftBtnText: ScreenUI.secondaryText,
});

