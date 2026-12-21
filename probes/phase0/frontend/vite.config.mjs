import { defineConfig } from 'vite'

export default defineConfig({
  define: {
    'process.env.NODE_ENV': JSON.stringify('production'),
  },
  build: {
    lib: {
      entry: 'src/main.ts',
      name: 'ChisuPhase0',
      formats: ['iife'],
      fileName: () => 'reader.js',
      cssFileName: 'reader',
    },
  },
})
