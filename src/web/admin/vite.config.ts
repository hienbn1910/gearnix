import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The admin app lives under /admin/ (ADR 0009). The browser only talks to this dev server;
// /api is forwarded to the local API, so the app and the API share one origin.
export default defineConfig({
  base: '/admin/',
  plugins: [react(), tailwindcss()],
  server: {
    port: 5174,
    strictPort: true,
    proxy: {
      '/api': 'http://localhost:5296',
    },
  },
})
