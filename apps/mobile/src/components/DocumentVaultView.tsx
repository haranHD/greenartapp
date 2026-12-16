import { uploadType } from '../services/nativeCompatibility';
import { useEffect, useState } from 'react';
import { StyleSheet, TouchableOpacity, View } from 'react-native';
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
      <Text style={styles.heading}>Title documents</Text>
      <Text style={styles.subtitle}>Submit a PDF and check its review status here.</Text>

      <View style={styles.card}>
        <Text style={styles.label}>Document type</Text>
        <View style={styles.types}>
          {Object.entries(DOCUMENT_TYPE_LABELS).map(([value, label]) => (
            <TouchableOpacity key={value} style={styles.option} disabled={uploading} accessibilityRole="button"
              accessibilityState={{ selected: documentType === value }} onPress={() => setDocumentType(value as DocumentType)}>
              <Text style={documentType === value ? styles.selected : styles.text}>{label}</Text>
            </TouchableOpacity>
          ))}
        </View>
        <TextInput accessibilityLabel="Survey number" placeholder="Survey number (optional)"
          style={styles.input} maxLength={100} value={surveyNumber} onChangeText={setSurveyNumber} editable={!uploading} />
        <TextInput accessibilityLabel="Locality" placeholder="Locality (optional)"
          style={styles.input} maxLength={150} value={locality} onChangeText={setLocality} editable={!uploading} />
        <TouchableOpacity accessibilityRole="button" disabled={uploading} onPress={chooseFile} style={styles.option}>
          <Text style={styles.selected}>Choose a PDF (up to 8 MB)</Text>
        </TouchableOpacity>
        {file && <Text style={styles.text}>{file.name}</Text>}
        <TouchableOpacity accessibilityRole="button" accessibilityState={{ disabled: !file || uploading, busy: uploading }}
          disabled={!file || uploading} onPress={submit} style={[styles.primary, (!file || uploading) && styles.disabled]}>
          <Text style={styles.primaryText}>{uploading ? 'Submitting…' : 'Submit document'}</Text>
        </TouchableOpacity>
        {!!error && <Text accessibilityRole="alert" style={styles.error}>{error}</Text>}
        {!!status && <Text accessibilityLiveRegion="polite" style={styles.text}>{status}</Text>}
      </View>

      {loading && <Text accessibilityLiveRegion="polite" style={styles.text}>Loading documents…</Text>}
      {!!loadError && <Text accessibilityRole="alert" style={styles.error}>{loadError}</Text>}
      {!loading && documents.length === 0 && !loadError && <Text style={styles.text}>You have no submitted documents.</Text>}
      {documents.map(document => (
        <View style={styles.card} key={document.id}>
          <Text style={styles.label}>{document.fileName}</Text>
          <Text style={styles.text}>{DOCUMENT_TYPE_LABELS[document.documentType] ?? document.documentType} · {document.status}</Text>
          <Text style={styles.text}>Submitted {new Date(document.submittedAt).toLocaleDateString()}</Text>
          {!!document.reviewNotes && <Text style={styles.text}>{document.reviewNotes}</Text>}
        </View>
      ))}
      <View style={styles.types}>
        <TouchableOpacity accessibilityRole="button" disabled={loading} style={styles.option} onPress={() => {
          setError('');
          setPage(1);
          setReload(value => value + 1);
        }}><Text style={styles.selected}>Refresh documents</Text></TouchableOpacity>
        {!!loadError && <TouchableOpacity accessibilityRole="button" disabled={loading} style={styles.option}
          onPress={() => setReload(value => value + 1)}>
          <Text style={styles.selected}>Retry loading documents</Text>
        </TouchableOpacity>}
        {hasMore && !loadError && <TouchableOpacity accessibilityRole="button" disabled={loading} style={styles.option}
          onPress={() => { setError(''); setPage(value => value + 1); }}>
          <Text style={styles.selected}>Load more</Text>
        </TouchableOpacity>}
      </View>
    </View>
  );
};

const styles = StyleSheet.create({
  content: { gap: 12 },
  heading: { ...ScreenUI.heading, fontSize: 20 },
  subtitle: ScreenUI.subtitle,
  card: { ...ScreenUI.card, gap: 10 },
  label: { color: '#240046', fontWeight: '700' },
  text: { color: '#475569' },
  error: { color: '#991B1B' },
  types: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  option: { borderWidth: 1, borderColor: '#E7E1ED', borderRadius: 8, padding: 10 },
  selected: { color: '#240046', fontWeight: '700' },
  input: { borderWidth: 1, borderColor: '#E7E1ED', borderRadius: 8, padding: 10, color: '#240046' },
  primary: ScreenUI.primary,
  primaryText: ScreenUI.primaryText,
  disabled: { opacity: 0.5 },
});
