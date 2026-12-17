import { renderToStaticMarkup } from 'react-dom/server'
import { expect, it } from 'vitest'
import App from './App'

it('renders Blink as the only heading text and hides the decorative icon from assistive technology', () => {
  const html = renderToStaticMarkup(<App />)
  expect(html).toMatch(/<main\b[^>]*><h1\b[^>]*><svg\b[^>]*aria-hidden="true"/)
  expect(html.replace(/<[^>]+>/g, '')).toBe('Blink')
})
