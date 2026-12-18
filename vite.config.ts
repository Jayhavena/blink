import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'
import { VitePWA } from 'vite-plugin-pwa'

export default defineConfig({
  plugins: [
    react(),
    VitePWA({
      strategies: 'generateSW',
      registerType: 'autoUpdate',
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
