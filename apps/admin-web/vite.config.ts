import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { createRequire } from 'node:module';

const { checkPublicEnv } = createRequire(import.meta.url)('../../scripts/check-public-env.cjs');

const publicVariables = ['VITE_API_BASE_URL', 'VITE_GOOGLE_MAPS_WEB_KEY', 'VITE_APP_TITLE'];

export default defineConfig(({ mode }) => {
  checkPublicEnv(__dirname, 'VITE_', publicVariables, mode, {
    ignoredProcessPrefix: process.env.VERCEL === '1' ? 'VITE_VERCEL_' : undefined,
  });
  return {
    plugins: [react()],
    envPrefix: publicVariables,
    server: { port: 5173 },
  };
});
