import { SafeAreaView } from 'react-native-safe-area-context';
import { AppText as Text } from './AppText';
import React from 'react';
import {
  View,
  Modal,
  ScrollView,
  TouchableOpacity,
  StyleSheet,
  Platform,
  useWindowDimensions,
} from 'react-native';
import { ValuationPdfReport } from '@greenart/shared-types';
import { formatRateForUnit } from '../utils/formatters';

export interface ValuationPdfModalProps {
  report: ValuationPdfReport | null;
  visible: boolean;
  onClose: () => void;
}

export const ValuationPdfModal: React.FC<ValuationPdfModalProps> = ({
  report,
  visible,
  onClose,
}) => {
  const { width, fontScale } = useWindowDimensions();
  const isCompact = width / fontScale < 390;
  if (!report) return null;

  const handlePrintOrDownload = () => {
    if (Platform.OS === 'web' && typeof window !== 'undefined') {
      window.print();
    } else {
      alert(`Valuation Report ${report.reportId} ready for export. Printing is available in web mode.`);
    }
  };

  const { price } = report;

  return (
    <Modal visible={visible} animationType="slide" transparent={false} onRequestClose={onClose}>
      <SafeAreaView style={styles.container}>
        {/* Top Control Bar */}
        <View style={styles.topControlBar}>
          <TouchableOpacity accessibilityRole="button" onPress={onClose} style={styles.closeBtn} activeOpacity={0.7}>
            <Text style={styles.closeBtnText}>✕ Close</Text>
          </TouchableOpacity>
          <Text accessibilityRole="header" style={styles.barTitle}>Land Valuation Report</Text>
          <TouchableOpacity accessibilityRole="button" onPress={handlePrintOrDownload} style={styles.printBtn} activeOpacity={0.8}>
            <Text style={styles.printBtnText}>{isCompact ? 'Print PDF' : 'Download / Print PDF'}</Text>
          </TouchableOpacity>
        </View>

        {/* Printable Certificate Sheet */}
        <ScrollView contentContainerStyle={[styles.scrollContent, isCompact && { padding: 10 }]}>
          <View style={[styles.paperSheet, isCompact && { padding: 14 }]}>
            {/* Certificate Header */}
            <View style={styles.certHeader}>
              <View>
                <Text style={styles.certBrand}>GREENART</Text>

              </View>
              <View style={styles.certMetaCol}>
                <Text style={styles.certReportId}>REPORT ID: {report.reportId}</Text>
                <Text style={styles.certDate}>
                  Generated: {new Date(report.generatedAt).toLocaleDateString('en-IN', {
                    day: '2-digit',
                    month: 'short',
                    year: 'numeric',
                    hour: '2-digit',
                    minute: '2-digit',
                  })}
                </Text>
              </View>
            </View>

            <View style={styles.certDivider} />

            {/* Title */}
            <View style={styles.titleSection}>
              <Text style={styles.sheetHeading}>INDICATIVE LAND MARKET PRICE</Text>
              <Text style={styles.sheetSubheading}>
                {price.basis === 'VerifiedCompletedSale' ? 'Verified completed sales' : 'Advertised asking prices'} for comparable land near the selected pin.
              </Text>
            </View>

            {/* Target Property Subject Profile */}
            <View style={styles.sectionBlock}>
              <Text style={styles.sectionBlockHeader}>1. SUBJECT LAND IDENTIFIERS</Text>
              <View style={styles.gridTable}>
                <View style={styles.gridRow}>
                  <Text style={styles.gridKey}>Locality & Taluk:</Text>
                  <Text style={styles.gridVal}>{report.targetLocation.locality}, {report.targetLocation.district}</Text>
                </View>
                <View style={styles.gridRow}>
                  <Text style={styles.gridKey}>State Jurisdiction:</Text>
                  <Text style={styles.gridVal}>{report.targetLocation.state}, India</Text>
                </View>
                <View style={styles.gridRow}>
                  <Text style={styles.gridKey}>Geographic Coordinates:</Text>
                  <Text style={styles.gridVal}>
                    {report.targetLocation.coordinates.latitude.toFixed(5)}° N, {report.targetLocation.coordinates.longitude.toFixed(5)}° E
                  </Text>
                </View>
                <View style={styles.gridRow}>
                  <Text style={styles.gridKey}>Comparable land type:</Text>
                  <Text style={styles.gridVal}>{report.landUsage}</Text>
                </View>
              </View>
            </View>

            <View style={styles.sectionBlock}>
              <Text style={styles.sectionBlockHeader}>INDICATIVE RATES</Text>
              <View style={styles.marketBufferPdfRow}>
                <View style={[styles.marketBufferPill, styles.marketBufferPillHighlight]}>
                  <Text style={styles.marketBufferPdfLabel}>PER CENT</Text>
                  <Text style={styles.marketBufferPdfVal}>{formatRateForUnit(price.perCent)}</Text>
                </View>
                <View style={styles.marketBufferPill}>
                  <Text style={styles.marketBufferPdfLabel}>PER SQUARE FOOT</Text>
                  <Text style={styles.marketBufferPdfVal}>{formatRateForUnit(price.perSqFt, 'SqFt')}</Text>
                </View>
                <View style={styles.marketBufferPill}>
                  <Text style={styles.marketBufferPdfLabel}>PER ACRE</Text>
                  <Text style={styles.marketBufferPdfVal}>{formatRateForUnit(price.perAcre, 'Acre')}</Text>
                </View>
              </View>
              {price.lowPerCent != null && price.highPerCent != null && (
                <Text style={styles.gridVal}>
                  Observed range per cent {formatRateForUnit(price.lowPerCent)} – {formatRateForUnit(price.highPerCent)}
                </Text>
              )}
              <Text style={styles.gridVal}>
                Latest observation {new Date(price.latestObservationDate).toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'Asia/Kolkata' })}
              </Text>
            </View>

            <View style={styles.disclaimerBlock}>
              <Text style={styles.disclaimerBody}>{price.basis === 'VerifiedCompletedSale' ? 'Historical sale prices are indicative. Future sale prices can differ.' : 'Rates reflect advertised asking prices. Final sale prices can differ.'}</Text>
            </View>

            {/* Certificate Footer */}
            <View style={styles.certFooter}>
              <Text style={styles.certFooterText}>
                Indicative property valuation · Tamil Nadu
              </Text>
              <Text style={styles.certFooterText}>
                Confidential Document • For Indicative Valuation & Strategic Underwriting Only
              </Text>
            </View>
          </View>
        </ScrollView>
      </SafeAreaView>
    </Modal>
  );
};

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: '#334155',
  },
  topControlBar: {
    minHeight: 54,
    paddingVertical: 4,
    flexWrap: 'wrap',
    gap: 8,
    backgroundColor: '#0F172A',
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: 16,
  },
  closeBtn: {
    minHeight: 44,
    justifyContent: 'center',
    backgroundColor: '#1E293B',
    paddingHorizontal: 10,
    paddingVertical: 6,
    borderRadius: 6,
  },
  closeBtnText: {
    color: '#F8FAFC',
    fontSize: 14,
    fontWeight: '600',
  },
  barTitle: {
    flexGrow: 1,
    flexShrink: 1,
    flexBasis: 92,
    textAlign: 'center',
    color: '#FFFFFF',
    fontSize: 13,
    fontWeight: '700',
  },
  printBtn: {
    minHeight: 44,
    justifyContent: 'center',
    backgroundColor: '#240046',
    borderWidth: 1,
    borderColor: '#D4AF37',
    paddingHorizontal: 12,
    paddingVertical: 6,
    borderRadius: 6,
  },
  printBtnText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '600',
  },
  scrollContent: {
    padding: 16,
    alignItems: 'center',
  },
  paperSheet: {
    width: '100%',
    maxWidth: 680,
    backgroundColor: '#FFFFFF',
    borderRadius: 6,
    padding: 24,
    shadowColor: '#240046',
    shadowOffset: { width: 0, height: 4 },
    shadowOpacity: 0.15,
    shadowRadius: 12,
    elevation: 8,
    borderWidth: 1,
    borderColor: '#E9D5FF',
  },
  certHeader: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 8,
    justifyContent: 'space-between',
    alignItems: 'flex-start',
  },
  certBrand: {
    fontSize: 18,
    fontWeight: '900',
    color: '#240046',
    letterSpacing: 1,
  },
  certMetaCol: {
    alignItems: 'flex-end',
  },
  certReportId: {
    fontSize: 11,
    fontWeight: '800',
    color: '#0F172A',
  },
  certDate: {
    fontSize: 10,
    color: '#64748B',
    marginTop: 2,
  },
  certDivider: {
    height: 2,
    backgroundColor: '#D4AF37',
    marginVertical: 14,
  },
  titleSection: {
    alignItems: 'center',
    marginBottom: 16,
  },
  sheetHeading: {
    fontSize: 14,
    fontWeight: '800',
    color: '#0F172A',
    textAlign: 'center',
    letterSpacing: 0.5,
  },
  sheetSubheading: {
    fontSize: 10,
    color: '#64748B',
    textAlign: 'center',
    marginTop: 4,
    maxWidth: 500,
  },
  sectionBlock: {
    marginBottom: 16,
  },
  sectionBlockHeader: {
    fontSize: 11,
    fontWeight: '800',
    color: '#240046',
    letterSpacing: 0.5,
    borderBottomWidth: 1,
    borderBottomColor: '#E9D5FF',
    paddingBottom: 4,
    marginBottom: 8,
  },
  gridTable: {
    gap: 4,
  },
  gridRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: 4,
    justifyContent: 'space-between',
    paddingVertical: 2,
  },
  gridKey: {
    fontSize: 11,
    color: '#64748B',
  },
  gridVal: {
    flexShrink: 1,
    fontSize: 11,
    color: '#0F172A',
    fontWeight: '600',
  },
  marketBufferPdfRow: {
    flexDirection: 'row',
    marginBottom: 8,
  },
  marketBufferPill: {
    flex: 1,
    backgroundColor: '#FAF5FF',
    borderWidth: 1,
    borderColor: '#E9D5FF',
    borderRadius: 6,
    paddingVertical: 6,
    paddingHorizontal: 8,
    alignItems: 'center',
    marginRight: 6,
  },
  marketBufferPillHighlight: {
    backgroundColor: '#F3E8FF',
    borderColor: '#D8B4FE',
    marginRight: 0,
    marginLeft: 6,
  },
  marketBufferPdfLabel: {
    fontSize: 8.5,
    fontWeight: '700',
    color: '#6B21A8',
    letterSpacing: 0.4,
    marginBottom: 2,
  },
  marketBufferPdfVal: {
    fontSize: 12,
    fontWeight: '800',
    color: '#240046',
  },
  disclaimerBlock: {
    borderLeftWidth: 3,
    borderLeftColor: '#D97706',
    paddingLeft: 8,
    marginBottom: 16,
  },
  disclaimerBody: {
    fontSize: 9,
    lineHeight: 13,
    color: '#64748B',
  },
  certFooter: {
    borderTopWidth: 1,
    borderTopColor: '#E2E8F0',
    paddingTop: 10,
    alignItems: 'center',
    gap: 2,
  },
  certFooterText: {
    fontSize: 9,
    color: '#94A3B8',
  },
});

