import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'
import { VitePWA } from 'vite-plugin-pwa'
import { version } from './package.json'

const build = new Date().toISOString()

export default defineConfig({
  define: { 'import.meta.env.VITE_BLINK_BUILD': JSON.stringify(build) },
  build: { rollupOptions: { output: { manualChunks: { react: ['react', 'react-dom/client'] } } } },
  plugins: [
    {
      name: 'blink-version',
      generateBundle() {
        this.emitFile({ type: 'asset', fileName: 'version.json', source: JSON.stringify({ version, build }) })
      },
    },
    react(),
    VitePWA({
      strategies: 'generateSW',
      registerType: 'autoUpdate',
      injectRegister: null,
      workbox: {
        globPatterns: ['**/*.{html,js,css,json}'],
        // A direct bootstrap APK link must not navigate to the offline app shell.
        navigateFallbackDenylist: [/^\/blink\/android\//],
      },
      manifest: {
        name: 'Blink',
        short_name: 'Blink',
        lang: 'zh-CN',
        start_url: '/',
        display: 'standalone',
        theme_color: '#ffffff',
        background_color: '#ffffff',
        icons: [
          { src: '/blink-192.png', sizes: '192x192', type: 'image/png' },
          { src: '/blink-512.png', sizes: '512x512', type: 'image/png' },
          { src: '/blink.svg', sizes: 'any', type: 'image/svg+xml' },
        ],
      },
      includeAssets: ['apple-touch-icon.png'],
    }),
  ],
  test: { environment: 'node' },
})
