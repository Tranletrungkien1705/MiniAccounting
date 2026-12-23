import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// SPA build ra thẳng ../wwwroot để ASP.NET serve tĩnh. emptyOutDir=false để giữ file khác trong wwwroot.
export default defineConfig({
  plugins: [react()],
  base: '/',
  build: {
    sourcemap: false,
    outDir: '../wwwroot',
    emptyOutDir: false,
    assetsDir: 'assets',
    rollupOptions: {
      output: {
        manualChunks(id) {
          const p = id.replace(/\\/g, '/')
          if (p.includes('/node_modules/')) {
            if (p.includes('/node_modules/three/')) return 'vendor-three' // chỉ cảnh 3D (tải sau) cần
            if (
              p.includes('/node_modules/react/') ||
              p.includes('/node_modules/react-dom/') ||
              p.includes('/node_modules/react-router') ||
              p.includes('/node_modules/scheduler/') ||
              p.includes('/node_modules/@remix-run/')
            ) {
              return 'vendor-react'
            }
            return 'vendor-misc'
          }
          if (p.includes('/vinacore-ui/')) return 'vendor-vinacore-ui'
          if (p.includes('/src/pages/')) return 'app-pages'
        }
      }
    }
  },
  server: {
    proxy: { '/api': 'http://localhost:5080' }
  }
})
