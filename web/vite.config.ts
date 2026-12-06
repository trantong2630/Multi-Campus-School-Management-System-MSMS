import react from '@vitejs/plugin-react'
import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: {
    port: 5173,
    strictPort: true,   // API khởi động Vite ở cổng này (SpaProxy); bận thì báo lỗi thay vì tự nhảy cổng
    // API_PROXY trỏ tới backend đã deploy (vd. https://multi-campus.fptuany.online); changeOrigin để server nhận đúng Host.
    proxy: {
      '/api': { target: process.env.API_PROXY ?? 'http://localhost:5063', changeOrigin: true },
      '/signalr': {
        target: process.env.API_PROXY ?? 'http://localhost:5063',
        changeOrigin: true,
        ws: true,
      },
    },
  },
})
