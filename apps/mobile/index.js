import { registerRootComponent } from 'expo';
import { Platform } from 'react-native';

const web = Platform.OS === 'web' && typeof document !== 'undefined';
if (!web || document.documentElement.classList.contains('app') || !document.querySelector('.site')) {
  if (web) document.title = 'Land OG';
  registerRootComponent(require('./App').default);
}
