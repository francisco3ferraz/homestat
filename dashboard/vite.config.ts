import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// In development the backend runs separately; Aspire passes its address in API_URL.
const apiUrl = process.env.API_URL ?? 'http://localhost:5296'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: Number(process.env.PORT ?? 5297),
    proxy: {
      '/api': apiUrl,
    },
  },
})
