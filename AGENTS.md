# AGENTS.md — Blink Repository Rules (Single Source of Truth)

All coding agents (local or cloud, including Codex, OpenCode, Claude Code, Cursor, etc.) MUST read this file, `DESIGN.md`, and `STATUS.md` before making any changes.

## 1. Project Summary
**Blink** is an ultra-lightweight, local-first personal capture PWA for fleeting thoughts and todos, synchronized across Windows, Xiaomi Android (HyperOS), and iPad (iPadOS Safari / Slide Over).
- Product spec, data schema, UX rules, and visual system live in `DESIGN.md`.
- Current roadmap and progress live in `STATUS.md`.

## 2. Locked Tech Stack & Versions (DO NOT DEVIATE)
- **Package Manager**: `npm` ONLY (`package-lock.json`). NEVER use `pnpm`, `yarn`, or `bun`.
- **Node Version**: Node 22 LTS (`.nvmrc` = `22`).
- **Frontend**: React 19 + Vite 6 + TypeScript 5 (`strict: true`).
- **Styling**: Tailwind CSS **v3.4** (`tailwind.config.ts`). Do NOT introduce Tailwind v4 CSS-first syntax.
- **Icons**: `lucide-react` ONLY. Do NOT hand-write ad-hoc SVGs for standard UI icons.
- **PWA**: `vite-plugin-pwa` (Workbox `generateSW`, `registerType: 'autoUpdate'`, silent updates with no intrusive reload toast).
- **Sync & Auth Engine**: `@instantdb/react` ONLY.
- **Dependency Discipline**: Do NOT install new third-party dependencies without explicit approval from the maintainer.

## 3. Architecture & Scope Redlines
1. **Strict Sync Isolation**: `@instantdb/react` may ONLY be imported inside `src/sync/`. Components in `src/components/`, utilities in `src/utils/`, and `src/App.tsx` MUST NEVER import or call InstantDB SDK APIs directly.
2. **Respect MVP Non-Goals**: Never add Markdown rendering, `#tags`, folders, image/file uploads, alarms/push notifications, voice APIs, or OAuth social login. See `DESIGN.md` §2.
3. **Three-Platform Guardrails (Mandatory)**:
   - Auth uses **Email Magic Code ONLY** (no OAuth redirects that break iPadOS standalone PWA sessions).
   - Desktop `Enter` submit MUST check IME composition state (`e.nativeEvent.isComposing` / `isComposing`) so Chinese IME selection never triggers accidental submit.
   - Composer draft MUST persist in `localStorage` in real time to prevent loss when Android kills background tabs.
   - Layout MUST use `100dvh`, `env(safe-area-inset-bottom)`, max-width `680px`, and remain usable down to `360px` width.
   - Zero hover-only critical actions (touch-first parity for Android & iPad).
4. **Strict File Allowlist**: Only modify files explicitly allowed by the current task sheet. Do NOT refactor unrelated files or reformat untouched code.

## 4. Public Repo Security & Cloud Push Boundaries
This is a **Public GitHub repository** with automatic production deploys upon merging to `main`.
1. **No Secrets or PII**: NEVER commit `.env.local`, API keys, admin tokens, or personal email addresses. Keep `VITE_INSTANT_APP_ID` solely in `.env.local` (gitignored) and hosting env settings.
2. **No Hardcoded Emails in Permissions**: `instant.perms.ts` MUST enforce generic per-user isolation (`auth.id != null && auth.id == data.ownerId`).
3. **Human-Only Cloud Push**: Agents MAY edit `instant.schema.ts` and `instant.perms.ts` in the repo, but MUST NEVER execute `npx instant-cli login` or `npx instant-cli push`, and MUST NEVER request or store InstantDB admin tokens. When schema/perms change, explicitly flag in your handoff summary that the maintainer needs to review the diff and push manually from their local machine.

## 5. Multi-Agent Git & `STATUS.md` Workflow
1. **Branch Isolation**: Work on an isolated feature branch (e.g., `feat/<task-name>`) or git worktree. NEVER commit directly to `main`.
2. **No Auto-Push**: NEVER run `git push` automatically unless explicitly instructed by the maintainer. Use small, clean, semantic local commits (`feat:`, `fix:`, `chore:`, `test:`).
3. **Avoid `STATUS.md` Merge Conflicts**: Agents working on parallel feature branches MUST NOT edit `STATUS.md` unless the task explicitly says so. Instead, end your turn with a concise handoff block (changed files, `npm run verify` output, and follow-up items) so the maintainer updates `STATUS.md` once on `main` after merge.
4. **Line Endings**: Always use LF (`\n`) per `.gitattributes`.

## 6. Mandatory Verification Gate
Once Phase 1 scaffolding is present, EVERY code task MUST pass the unified verification command before reporting completion:
```bash
npm run verify
```
(`npm run verify` runs `tsc --noEmit`, `eslint`, `vitest run`, and `vite build`.)
- Report the actual command output. Never claim a task is complete without running `npm run verify` (or explicitly stating why a check cannot run in the current environment).
