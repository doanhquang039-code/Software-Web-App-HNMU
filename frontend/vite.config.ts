import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: 'http://localhost:5050', changeOrigin: true },
      '/hubs': { target: 'http://localhost:5050', changeOrigin: true, ws: true },
      '/signin-google': { target: 'http://localhost:5050', changeOrigin: true },
      '/signin-microsoft': { target: 'http://localhost:5050', changeOrigin: true },
    }
  },
  build: {
    outDir: '../backend/WebChamThi.API/wwwroot',
    emptyOutDir: true,
  }
})
