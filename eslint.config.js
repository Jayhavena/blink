import js from '@eslint/js'
import { defineConfig } from 'eslint/config'
import tseslint from 'typescript-eslint'

const noRawHtml = {
  selector: [
    ':matches(Identifier, JSXIdentifier)[name="dangerouslySetInnerHTML"]',
    'Literal[value="dangerouslySetInnerHTML"]',
    'TemplateElement[value.cooked="dangerouslySetInnerHTML"]',
  ].join(', '),
  message: 'Render plain text and link segments only.',
}

// no-restricted-imports covers static imports and re-exports only.
const syncOnly = 'Import database SDKs only inside src/sync/.'
const loader = ':matches(ImportExpression, CallExpression[callee.name="require"], TSExternalModuleReference, TSImportType)'
const sdk = String.raw`/^@(supabase\u002f[^\u002f]+|instantdb\u002freact)(\u002f|$)/`
const noDynamicSdk = {
  selector: [
    `${loader} > Literal[value=${sdk}]`,
    `${loader} > TemplateLiteral > TemplateElement[value.cooked=${sdk}]`,
  ].join(', '),
  message: syncOnly,
}

const sources = ['**/*.{js,jsx,mjs,cjs,ts,tsx,mts,cts}']

export default defineConfig(
  { ignores: ['dist/**', 'dist-ssr/**', 'coverage/**'] },
  js.configs.recommended,
  {
    files: ['**/*.{ts,tsx,mts,cts}'],
    extends: [tseslint.configs.recommended],
  },
  {
    files: sources,
    languageOptions: { parserOptions: { ecmaFeatures: { jsx: true } } },
    rules: { 'no-restricted-syntax': ['error', noRawHtml] },
  },
  {
    files: sources,
    ignores: ['src/sync/**'],
    rules: {
      'no-restricted-imports': ['error', {
        patterns: [{ group: ['@supabase/*', '@supabase/**', '@instantdb/react', '@instantdb/react/*'], message: syncOnly }],
      }],
      'no-restricted-syntax': ['error', noRawHtml, noDynamicSdk],
    },
  },
)
