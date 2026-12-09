import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { quasar, transformAssetUrls } from '@quasar/vite-plugin'
import { viteSingleFile } from 'vite-plugin-singlefile'

// 页面整个内嵌进 bds-server（单文件 index.html.gz），所以构建产物必须是相对路径 + 全部内联。
const backend = process.env.BDS_BACKEND ?? 'http://127.0.0.1:8787'

export default defineConfig({
  base: './',
  plugins: [
    vue({ template: { transformAssetUrls } }),
    quasar(),
    viteSingleFile()
  ],
  build: {
    target: 'es2020',
    cssCodeSplit: false,
    assetsInlineLimit: Infinity,
    chunkSizeWarningLimit: 8192,
    rollupOptions: { output: { inlineDynamicImports: true } }
  },
  server: {
    port: 5181,
    strictPort: true,
    proxy: {
      '/v1': { target: backend, changeOrigin: false }
    }
  }
})
