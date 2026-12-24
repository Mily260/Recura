import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { VitePWA } from 'vite-plugin-pwa';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
    VitePWA({
      registerType: 'autoUpdate',
      manifest: false,
      includeAssets: ['favicon.svg', 'favicon.ico', 'apple-touch-icon.png', 'theme-init.js'],
      workbox: {
        importScripts: ['/sw-push.js'],
        navigateFallbackDenylist: [/^\/api/, /^\/openapi/, /^\/catalog/],
        runtimeCaching: [
          {
            // RegExpRoute tests url.href; check sameOrigin and pathname prefix explicitly.
            urlPattern: ({ url, sameOrigin }) =>
              sameOrigin && /^https?:\/\/[^/]+\/catalog\/icons\//.test(String(url)),
            handler: 'CacheFirst',
            options: {
              cacheName: 'recura-catalog-icons',
              expiration: {
                maxEntries: 128,
                maxAgeSeconds: 60 * 60 * 24 * 30,
              },
            },
          },
        ],
      },
    }),
  ],
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: 'http://localhost:5080',
        changeOrigin: true,
      },
      '/catalog': {
        target: 'http://localhost:5080',
        changeOrigin: true,
      },
      '/openapi': {
        target: 'http://localhost:5080',
        changeOrigin: true,
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    globals: true,
  },
});
