import { uploadType } from '../services/nativeCompatibility';
import { useEffect, useState } from 'react';
import Feather from '@expo/vector-icons/Feather';
import { Premium as P } from '../theme/premium';
import { ScrollView, StyleSheet, TouchableOpacity, View } from 'react-native';
import * as DocumentPicker from 'expo-document-picker';
import { DOCUMENT_TYPE_LABELS, DocumentSubmission, DocumentType } from '@greenart/shared-types';
import { AppText as Text, AppTextInput as TextInput } from './AppText';
import { authService } from '../services/auth';
import { mobileApi } from '../services/api';
import { ScreenUI } from '../theme/screenUI';

const MaxBytes = 8 * 1024 * 1024;

export const DocumentVaultView = () => {
  const [documents, setDocuments] = useState<DocumentSubmission[]>([]);
  const [file, setFile] = useState<DocumentPicker.DocumentPickerAsset | null>(null);
  const [documentType, setDocumentType] = useState(DocumentType.PattaChitta);
  const [surveyNumber, setSurveyNumber] = useState('');
  const [locality, setLocality] = useState('');
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [reload, setReload] = useState(0);
  const [loadError, setLoadError] = useState('');
  const [loading, setLoading] = useState(true);
  const [uploading, setUploading] = useState(false);
  const [status, setStatus] = useState('');
  const [error, setError] = useState('');

  useEffect(() => {
    const token = authService.getAccessToken();
    if (!token) return;
    const controller = new AbortController();
    setLoading(true);
    setLoadError('');
    mobileApi.getTitleDocuments(token, page, controller.signal).then(result => {
      if (controller.signal.aborted) return;
      setDocuments(current => {
        if (page === 1) return result.items;
        const knownIds = new Set(current.map(document => document.id));
        return [...current, ...result.items.filter(document => !knownIds.has(document.id))];
      });
      setHasMore(result.hasMore);
    }).catch((reason: unknown) => {
      if (!controller.signal.aborted) setLoadError(reason instanceof Error ? reason.message : 'Could not load title documents.');
    }).finally(() => {
      if (!controller.signal.aborted) setLoading(false);
    });
    return () => controller.abort();
  }, [page, reload]);

  const chooseFile = async () => {
    setError('');
    setStatus('');
    try {
      const result = await DocumentPicker.getDocumentAsync({ type: 'application/pdf', copyToCacheDirectory: true });
      if (result.canceled) return;
      const selected = result.assets[0];
      if (!selected || uploadType(selected.name, selected.mimeType, true) !== 'application/pdf' || (selected.size != null && selected.size > MaxBytes)) {
        setFile(null);
        setError('Choose a PDF file of up to 8 MB.');
        return;
      }
      setFile(selected);
    } catch {
      setError('The file could not be opened.');
    }
  };

  const submit = async () => {
    const token = authService.getAccessToken();
    if (!token || !file || uploading) return;
    setUploading(true);
    setError('');
    setStatus('');
    try {
      await mobileApi.uploadTitleDocument(token, file, { documentType, surveyNumber, locality, district: '' });
      setFile(null);
      setSurveyNumber('');
      setLocality('');
      setPage(1);
      setReload(value => value + 1);
      setStatus('Document submitted for review.');
    } catch (reason: unknown) {
      setError(reason instanceof Error ? reason.message : 'Could not submit the document.');
    } finally {
      setUploading(false);
    }
  };

  return (
    <View style={styles.content}>
      <View>
        <Text accessibilityRole="header" style={styles.heading}>Title documents</Text>
        <Text style={styles.subtitle}>Upload a PDF and track its review status.</Text>
      </View>

      <View style={styles.card}>
        <Text style={styles.label}>Document type</Text>
        <ScrollView horizontal nestedScrollEnabled keyboardShouldPersistTaps="handled"
          showsHorizontalScrollIndicator={false} style={styles.scroller} contentContainerStyle={styles.pills}>
          {Object.entries(DOCUMENT_TYPE_LABELS).map(([value, label]) => {
            const selected = documentType === value;
            return (
              <TouchableOpacity key={value} style={[styles.pill, selected && styles.activePill]}
                disabled={uploading} accessibilityRole="button" accessibilityLabel={label}
                accessibilityState={{ selected, disabled: uploading }} onPress={() => setDocumentType(value as DocumentType)}>
                {selected && <Feather accessible={false} name="check-circle" size={16} color={P.champagne} />}
                <Text numberOfLines={1} style={[styles.pillText, selected && styles.activeText]}>{label}</Text>
              </TouchableOpacity>
            );
          })}
        </ScrollView>
        <TextInput accessibilityLabel="Survey number" placeholder="Survey number (optional)"
          placeholderTextColor={P.secondary} style={styles.input} maxLength={100} value={surveyNumber} onChangeText={setSurveyNumber} editable={!uploading} />
        <TextInput accessibilityLabel="Locality" placeholder="Locality (optional)"
          placeholderTextColor={P.secondary} style={styles.input} maxLength={150} value={locality} onChangeText={setLocality} editable={!uploading} />
        <TouchableOpacity accessibilityRole="button" disabled={uploading} onPress={chooseFile}
          accessibilityLabel={file ? `Replace PDF, ${file.name}` : 'Choose a PDF, up to 8 MB'}
          style={[styles.picker, !!file && styles.attached]}>
          <Feather accessible={false} name={file ? 'file-text' : 'upload-cloud'} size={24} color={P.purple} />
          <View style={styles.fileInfo}>
            <Text numberOfLines={1} ellipsizeMode="middle" style={styles.label}>{file?.name ?? 'Choose a PDF'}</Text>
            <Text style={styles.subtitle}>{file ? 'Tap to replace' : 'Up to 8 MB'}</Text>
          </View>
          <Feather accessible={false} name={file ? 'check-circle' : 'plus'} size={18} color={P.purple} />
        </TouchableOpacity>
        <TouchableOpacity accessibilityRole="button" accessibilityState={{ disabled: !file || uploading, busy: uploading }}
          disabled={!file || uploading} onPress={submit} style={[styles.primary, (!file || uploading) && styles.disabled]}>
          <Text style={styles.primaryText}>{uploading ? 'Submitting…' : 'Submit document'}</Text>
        </TouchableOpacity>
        {!!error && <Text accessibilityRole="alert" style={styles.error}>{error}</Text>}
        {!!status && <Text accessibilityLiveRegion="polite" style={styles.text}>{status}</Text>}
      </View>

      <View style={styles.historyHeader}>
        <Text accessibilityRole="header" style={[styles.label, styles.fileInfo]}>Submitted documents</Text>
        <TouchableOpacity accessibilityRole="button" accessibilityLabel="Refresh documents" disabled={loading}
          style={styles.refresh} onPress={() => { setPage(1); setReload(value => value + 1); }}>
          <Feather name="refresh-cw" size={17} color={loading ? P.muted : P.violet} />
        </TouchableOpacity>
      </View>
      {loading && <Text accessibilityLiveRegion="polite" style={styles.text}>Loading documents…</Text>}
      {!!loadError && <Text accessibilityRole="alert" style={styles.error}>{loadError}</Text>}
      {!loading && documents.length === 0 && !loadError && <Text style={styles.text}>No documents submitted yet.</Text>}
      {documents.map(document => (
        <View style={styles.card} key={document.id}>
          <Text style={styles.label}>{document.fileName}</Text>
          <Text style={styles.text}>{DOCUMENT_TYPE_LABELS[document.documentType] ?? document.documentType} · {document.status}</Text>
          <Text style={styles.text}>Submitted {new Date(document.submittedAt).toLocaleDateString()}</Text>
          {!!document.reviewNotes && <Text style={styles.text}>{document.reviewNotes}</Text>}
        </View>
      ))}
      {!!loadError && <TouchableOpacity accessibilityRole="button" disabled={loading} style={styles.option}
        onPress={() => setReload(value => value + 1)}>
        <Text style={styles.selected}>Retry loading documents</Text>
      </TouchableOpacity>}
      {hasMore && !loadError && <TouchableOpacity accessibilityRole="button" disabled={loading} style={styles.option}
        onPress={() => { setError(''); setPage(value => value + 1); }}>
        <Text style={styles.selected}>Load more</Text>
      </TouchableOpacity>}
    </View>
  );
};

const styles = StyleSheet.create({
  content: { gap: 12 },
  heading: { ...ScreenUI.heading, fontSize: 20 },
  subtitle: ScreenUI.subtitle,
  card: { ...ScreenUI.card, padding: 16, gap: 12 },
  label: { color: '#240046', fontWeight: '700' },
  text: ScreenUI.subtitle,
  error: { color: '#991B1B' },
  scroller: { width: '100%', flexGrow: 0 },
  pills: { flexDirection: 'row', gap: 8 },
  pill: { minHeight: 44, flexDirection: 'row', alignItems: 'center', gap: 7, paddingHorizontal: 15,
    paddingVertical: 9, borderRadius: 999, backgroundColor: P.lavender },
  activePill: { backgroundColor: P.violet },
  pillText: { color: P.text, fontSize: 13, lineHeight: 19, fontWeight: '600' },
  activeText: { color: P.surface },
  picker: { flexDirection: 'row', alignItems: 'center', gap: 12, padding: 14, borderRadius: 12,
    borderWidth: 1, borderStyle: 'dashed', borderColor: P.muted, backgroundColor: P.background },
  attached: { borderStyle: 'solid', borderColor: P.purple, backgroundColor: P.lavender },
  fileInfo: { flex: 1, minWidth: 0 },
  historyHeader: { flexDirection: 'row', alignItems: 'center', gap: 8, marginBottom: -8 },
  refresh: { width: 44, height: 44, alignItems: 'center', justifyContent: 'center' },
  option: ScreenUI.secondary,
  selected: ScreenUI.secondaryText,
  input: ScreenUI.input,
  primary: { ...ScreenUI.primary, borderWidth: 0 },
  primaryText: ScreenUI.primaryText,
  disabled: { opacity: 0.55 },
});
