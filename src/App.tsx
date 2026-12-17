import { Zap } from 'lucide-react'

export default function App() {
  return (
    <main className="mx-auto grid h-[100dvh] max-w-[680px] place-items-center px-4 pb-[env(safe-area-inset-bottom)]">
      <h1 className="flex items-center gap-2 text-3xl font-semibold tracking-tight">
        <Zap aria-hidden="true" fill="currentColor" />
        Blink
      </h1>
    </main>
  )
}
