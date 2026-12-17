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
const syncOnly = 'Import InstantDB only inside src/sync/.'
const loader = ':matches(ImportExpression, CallExpression[callee.name="require"], TSExternalModuleReference, TSImportType)'
const sdk = String.raw`/^@instantdb\u002freact(\u002f|$)/`
const noDynamicSdk = {
  selector: [
    `${loader} > Literal[value=${sdk}]`,
    `${loader} > TemplateLiteral > TemplateElement[value.cooked=${sdk}]`,
  ].join(', '),
  message: syncOnly,
}

export default defineConfig(
  { ignores: ['dist/**', 'dist-ssr/**', 'coverage/**'] },
  js.configs.recommended,
  {
    files: ['**/*.{ts,tsx,mts,cts}'],
    extends: [tseslint.configs.recommended],
  },
  {
    files: ['**/*.{js,jsx,mjs,cjs,ts,tsx,mts,cts}'],
    languageOptions: { parserOptions: { ecmaFeatures: { jsx: true } } },
    rules: { 'no-restricted-syntax': ['error', noRawHtml] },
  },
  {
    files: ['src/**/*.{js,jsx,mjs,cjs,ts,tsx,mts,cts}'],
    ignores: ['src/sync/**'],
    rules: {
      'no-restricted-imports': ['error', {
        patterns: [{ group: ['@instantdb/react', '@instantdb/react/*'], message: syncOnly }],
      }],
      'no-restricted-syntax': ['error', noRawHtml, noDynamicSdk],
    },
  },
)
