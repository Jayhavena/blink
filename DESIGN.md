# DESIGN.md — Blink MVP Product & Architecture Specification

> Status: **Finalized MVP Baseline**
> Scope: Ultra-lightweight personal thought & todo capture PWA with multi-device real-time sync.

---

## 1. Product Positioning & Core Goal
- **Name**: `Blink`
- **Core Metric**: From picking up a device to typing the first character in **under 2 seconds**.
- **Target Devices**:
  - **Windows** (Edge/Chrome installed PWA, taskbar shortcut e.g. `Win + 2`, supports `360px` docked side-strip window).
  - **Xiaomi Android / HyperOS** (Chrome/Edge installed PWA, full-screen standalone app).
  - **iPad / iPadOS** (Safari "Add to Home Screen", primary usage inside **Slide Over** floating pane).
- **Architecture Principle**: Zero custom backend, zero hand-rolled sync/conflict resolution. Delegate real-time sync, offline cache, and authentication to **InstantDB**, and build only the thinnest possible PWA shell.

---

## 2. Explicit MVP Non-Goals (Scope Redlines)
To keep Blink fast and maintainable, the MVP explicitly excludes:
- Markdown formatting / rich-text rendering (plain text only, except auto-linked URLs).
- `#tags`, nested folders, or workspaces.
- Image, audio, or file attachments.
- Voice input APIs (users rely on OS keyboard / voice-to-text input).
- Scheduled alarms, due dates, or push notifications.
- OAuth / social login (Google/GitHub redirects break standalone iPadOS PWA sessions).

---

## 3. Data Model & Permissions

### 3.1 Single Entity: `items`
Todos and fleeting notes share one unified table (`instant.schema.ts`). Converting between note and todo flips a single boolean.

| Field | Type | Constraints / Notes |
| :--- | :--- | :--- |
| `id` | `string` | Client-generated UUID |
| `ownerId` | `string` | Authenticated user ID (`auth.id`), indexed |
| `content` | `string` | Plain text body (trimmed, non-empty) |
| `isTodo` | `boolean` | `false` = Note (default), `true` = Todo |
| `done` | `boolean` | Default `false`; meaningful when `isTodo === true` |
| `pinned` | `boolean` | Default `false`; pins item within its own section |
| `createdAt` | `number` | Epoch ms; used for relative time & default reverse-chronological sort |
| `updatedAt` | `number` | Epoch ms; updated on edit/toggle/pin/convert |
| `doneAt` | `number \| null` | Epoch ms set when checked; `null` when unchecked |
| `deletedAt` | `number \| null` | Soft-delete epoch ms; `null` = active, non-null = hidden from UI |

### 3.2 Access Control (`instant.perms.ts`)
Strict per-user isolation with zero hardcoded emails:
- `view`, `create`, `update`, `delete`: allowed ONLY when `auth.id != null && auth.id == data.ownerId` (on create, validate incoming `ownerId == auth.id`).

### 3.3 Local-Only State (Never Synced)
- **Composer Draft**: Unsent text in the input box is written to `localStorage` on every change, restored on reload, and cleared immediately upon successful submit.

---

## 4. Visual System (Style A: High-Contrast Monochrome)
- **Aesthetic**: Linear / minimalist utility style. Clean neutral grays, crisp borders, high legibility, zero decorative bloat.
- **Theme**: Automatically follows OS `prefers-color-scheme` (light / dark).
  - Light mode: pure/near-white canvas (`#FFFFFF` / `#FAFAFA`), deep charcoal ink (`#111111`), subtle hairline borders (`#E5E5E5`), muted secondary text (`#666666`).
  - Dark mode: deep obsidian canvas (`#0A0A0A` / `#121212`), soft off-white ink (`#EDEDED`), subtle dark borders (`#262626`), muted secondary text (`#888888`).
- **Layout Geometry**:
  - Centered single-column container with `max-w-[680px]`.
  - Fully functional down to `360px` viewport width (no horizontal overflow, no crushed controls).
  - Root viewport uses `h-[100dvh]` and respects `env(safe-area-inset-bottom)` for iPadOS/Android gesture bars.
- **Typography**: System sans-serif stack (`-apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Microsoft YaHei", sans-serif`) for instant load with zero webfont latency.

---

## 5. Page Layout & Interaction Specification

### 5.1 Responsive Composer Placement
- **Desktop & iPad Landscape (`>= 640px`)**: Composer is pinned near the **top** right under the TopBar.
- **Mobile Portrait (`< 640px`, e.g., Xiaomi phone)**: Composer is **sticky at the bottom**, riding directly above the soft keyboard (`100dvh` layout), with a generous tap target so opening & tapping takes one thumb motion.

### 5.2 TopBar (Minimal Control Header)
- **Left**:
  - Compact filter tabs: `全部` | `待办` | `灵感`.
  - Inline local keyword search input (in-memory case-insensitive match on `content`, instant filtering, clear button). Desktop shortcut `/` or `Ctrl+K` focuses search (when not already typing in an input/textarea).
- **Right**:
  - Minimal sync status indicator dot (Green = synced, Gray = offline / local cached, Subtle pulse = syncing) with tooltip/aria-label.
  - Compact overflow menu (`...`): `导出 Markdown`, `导出 JSON`, `退出登录`.

### 5.3 Composer (Zero-Friction Plain-Text Capture)
- Single auto-growing `<textarea>` — NO title field, NO prefix syntax (e.g., no `[] ` parsing), NO category dropdown.
- Right-side action controls:
  - Primary button: **Send** (saves as Note, `isTodo: false`).
  - Adjacent subtle checkbox icon button: **Save as Todo** (`isTodo: true`, lands directly in the top Unfinished Todos section).
- Keyboard shortcuts (desktop):
  - `Enter` -> Send as Note.
  - `Ctrl + Enter` (or `Cmd + Enter`) -> Save as Todo.
  - `Shift + Enter` -> Insert newline.
  - **Mandatory IME Guard**: Check `e.nativeEvent.isComposing` (and `keyCode === 229` fallback); NEVER submit while an IME composition session is active.
  - Empty / whitespace-only input does nothing on submit.

### 5.4 Sections & Independent Pinning
Items where `deletedAt == null` are partitioned as follows:
1. **Unfinished Todos Section** (`isTodo === true && done === false`)
   - Fixed at the top of the list area. Hidden completely when count is 0.
   - Sort order: `pinned` DESC (`true` first), then `createdAt` DESC.
2. **Notes Stream** (`isTodo === false`)
   - Below Unfinished Todos. Independent section pinning.
   - Sort order: `pinned` DESC (`true` first), then `createdAt` DESC.
3. **Completed Todos Section** (`isTodo === true && done === true`)
   - Anchored at the bottom as a collapsible disclosure: `已完成 (N)`, collapsed by default.
   - Sort order when expanded: `doneAt` DESC (fallback `updatedAt` DESC).
   - Header includes a subtle `清空已完成` action (batch sets `deletedAt = Date.now()` on completed todos, with Undo Toast support).

Filter behavior:
- `全部`: Unfinished Todos + Notes Stream + Completed Todos (collapsed).
- `待办`: Unfinished Todos + Completed Todos (collapsed).
- `灵感`: Notes Stream only.

### 5.5 Item Row Behavior
- **Content Display**: Plain text with preserved newlines (`whitespace-pre-wrap break-words`).
- **Safe URL Linkification**: `http://` and `https://` URLs are parsed into safe React `<a>` segments (`target="_blank" rel="noopener noreferrer"`). Clicking a link opens the URL and MUST stop propagation so it does not trigger inline edit. NEVER use `dangerouslySetInnerHTML`.
- **Relative Timestamp**: Subtle timestamp (`刚刚`, `X分钟前`, `X小时前`, `昨天 HH:mm`, `MM-DD HH:mm`, or `YYYY-MM-DD`).
- **Todo Check with 500ms Delayed Sink**:
  - Clicking a todo checkbox immediately applies strikethrough + muted color in place.
  - After a **500ms delay**, the item commits `done: true, doneAt: Date.now()` (or transitions visually) into the bottom Completed section.
  - Clicking again during the 500ms window cancels the timer and keeps the todo active (prevents mis-tap frustration).
- **Inline Edit**:
  - Clicking item text enters inline `<textarea>` edit mode (no modal, no detail page).
  - Blur or `Ctrl/Cmd + Enter` saves trimmed text (if emptied, either cancel/revert to avoid accidental empty records).
  - `Esc` cancels edit and restores original text.
- **Touch-Friendly Non-Hover Actions**:
  - Never hide essential actions behind `:hover`. Provide a clean, low-contrast action trigger (e.g., compact icon/menu button on each row) accessible equally on Windows, Android, and iPad.
  - Row actions: `置顶 / 取消置顶`, `转为待办 / 转为灵感`, `删除`.
- **Soft Delete & Undo Toast**:
  - Clicking delete immediately sets `deletedAt = Date.now()` (no confirm modal).
  - Displays a 5-second bottom toast (`已删除 · 撤销`). Clicking `撤销` restores `deletedAt = null`.

---

## 6. Three-Platform PWA Pitfall Guards
1. **iPadOS OAuth Breakage**: Use Email + 6-digit Magic Code (`AuthGate.tsx`) inside the PWA container only.
2. **iPadOS Autofocus Restriction**: Do not rely on `autofocus`; make the composer container visually obvious with a large tap zone.
3. **Android Soft Keyboard & Viewport**: Use `100dvh` + `interactive-widget=resizes-content` viewport meta where supported + safe-area padding so the sticky bottom composer stays cleanly above the keyboard.
4. **Android Background Process Kill**: Real-time `localStorage` draft backup/restore.
5. **Windows Chinese IME**: Strict `isComposing` guard on `Enter` / `Ctrl+Enter`.
6. **Windows Narrow Docked Window**: Clean layout at `360px` width without horizontal scroll.

---

## 7. Frontend Layering & Directory Boundaries
```text
src/
├── sync/
│   ├── instantClient.ts   # InstantDB init & schema binding (ONLY place touching SDK setup)
│   ├── syncAdapter.ts     # Public hooks/actions: useAuth, useItems, sync status
│   └── types.ts           # Pure domain types (Item, FilterType, SyncStatus)
├── utils/
│   ├── linkify.ts         # Safe URL segment parser
│   ├── timeFormat.ts      # Relative Chinese timestamp formatter
│   ├── draftStorage.ts    # localStorage draft read/write/clear
│   └── exportData.ts      # Markdown & JSON file download helpers
├── components/
│   ├── AuthGate.tsx       # Email + 6-digit Magic Code login screen
│   ├── TopBar.tsx         # Filters, local search, sync dot, export/logout menu
│   ├── Composer.tsx       # Adaptive plain-text composer + Todo icon + IME guard
│   ├── ItemRow.tsx        # Single item: linkify, inline edit, 500ms check, actions
│   ├── ItemSections.tsx   # Unfinished Todos, Notes Stream, Completed collapsible
│   └── UndoToast.tsx      # 5-second soft-delete undo toast
├── App.tsx                # Top-level layout & global keyboard shortcuts
└── main.tsx               # Entry point & silent PWA registration
instant.schema.ts          # InstantDB schema definition
instant.perms.ts           # InstantDB per-user security rules
```

---

## 8. PWA Update & Deployment Strategy
- Hosted on **Cloudflare Pages** or **Vercel**, wired to auto-deploy on merge to `main`.
- `vite-plugin-pwa` configured with `registerType: 'autoUpdate'` and Workbox `generateSW` precaching the app shell.
- New releases download silently in the background and take effect on next launch/refresh—no intrusive "New version available" banners.

---

## 9. MVP Acceptance Criteria
1. **Cross-Device Sync & Offline Loop**: Entry created on Device A appears on Device B within ~2s online; offline cold-start works, creating/checking items offline succeeds locally and merges cleanly without duplicates upon reconnect.
2. **User Data Isolation**: Logging in with a second email shows an empty workspace; unauthenticated requests cannot read any items.
3. **Windows Ergonomics**: Chinese IME candidate selection via `Enter` never submits prematurely; `360px` narrow window has no horizontal overflow; `/` and `Ctrl+K` focus search.
4. **Xiaomi Android Ergonomics**: Installed via Chrome/Edge as full-screen PWA; bottom composer rides above keyboard cleanly; killing app mid-typing preserves unsent draft on reopen.
5. **iPad Ergonomics**: Installed via Safari and usable inside Slide Over; Magic Code login completes inside PWA container; safe-area spacing avoids Home indicator overlap; all row actions work smoothly via touch without hover.
