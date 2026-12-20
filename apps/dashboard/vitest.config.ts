import path from 'node:path'
import { defineConfig } from 'vitest/config'
import viteReact from '@vitejs/plugin-react'

export default defineConfig({
  resolve: {
    tsconfigPaths: true,
    alias: [
      { find: '#', replacement: path.resolve(import.meta.dirname, 'src') },
      { find: '@', replacement: path.resolve(import.meta.dirname, 'src') },
      {
        find: /^monaco-editor$/,
        replacement: path.resolve(
          import.meta.dirname,
          'node_modules/monaco-editor/esm/vs/editor/editor.api.js',
        ),
      },
    ],
  },
  plugins: [viteReact()],
  test: {
    environment: 'jsdom',
    globals: true,
    pool: 'forks',
    testTimeout: 15000,
    env: {
      VITE_API_URL: 'http://localhost:3000/api',
    },
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    coverage: {
      provider: 'v8',
      reporter: ['text', 'json-summary'],
      include: [
        'src/feature/roles/**/*.{ts,tsx}',
        'src/feature/users/**/*.{ts,tsx}',
        'src/feature/plans/**/*.{ts,tsx}',
        'src/routes/_authenticated/_platformAdmin/plans.tsx',
        'src/routes/accept-invitation.tsx',
        'src/routes/verify-email-change.tsx',
        'src/components/ui/summary-cards.tsx',
        'src/components/ui/card.tsx',
        'src/components/ui/collapsible.tsx',
        'src/components/ui/responsive-row-actions.tsx',
        'src/components/ui/segmented-control.tsx',
        'src/components/ui/expandable-dialog.tsx',
        'src/components/ui/alert-dialog.tsx',
      ],
      exclude: [
        'src/**/*.test.{ts,tsx}',
        'src/feature/roles/roles-types.ts',
        'src/feature/users/users-types.ts',
        'src/feature/plans/plans-types.ts',
      ],
    },
  },
})
