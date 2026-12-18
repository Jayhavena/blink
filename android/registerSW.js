// Keep the packaged page usable if the first launch cannot reach the deployment.
if ('serviceWorker' in globalThis.navigator) {
  const register = () => globalThis.navigator.serviceWorker.register('/sw.js').catch(() => {
    globalThis.addEventListener('online', register, { once: true })
  })
  globalThis.addEventListener('load', register, { once: true })
}
