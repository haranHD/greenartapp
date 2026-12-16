const { getDefaultConfig } = require('expo/metro-config');
const { checkPublicEnv } = require('../../scripts/check-public-env.cjs');


const projectRoot = __dirname;
checkPublicEnv(projectRoot, 'EXPO_PUBLIC_', [
  'EXPO_PUBLIC_API_URL',
  'EXPO_PUBLIC_PRIVACY_URL',
  'EXPO_PUBLIC_TERMS_URL',
  'EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID',
  'EXPO_PUBLIC_GOOGLE_ANDROID_CLIENT_ID',
  'EXPO_PUBLIC_GOOGLE_IOS_CLIENT_ID',
  'EXPO_PUBLIC_GOOGLE_MAPS_IOS_WEBVIEW_KEY',
  'EXPO_PUBLIC_GOOGLE_MAPS_ANDROID_WEBVIEW_KEY',
  'EXPO_PUBLIC_GOOGLE_MAPS_WEB_KEY',
  'EXPO_PUBLIC_GOOGLE_MAPS_WEBVIEW_KEY',
  'EXPO_PUBLIC_MAP_PROVIDER',
  'EXPO_PUBLIC_VALUATION_FIXTURES',
], process.env.NODE_ENV);

module.exports = getDefaultConfig(projectRoot);
