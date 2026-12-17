# STATUS.md — Blink Progress Board

> **Update Policy**: `STATUS.md` is the single progress anchor on `main`. Feature-branch agents should NOT edit this file directly during parallel work; report a concise handoff summary and let the maintainer update `STATUS.md` after merging to `main`.

## 当前阶段 (Current Phase)
- **Phase 0: 仓库初始化与前置准备（尚未进入业务代码开发）**

---

## 进行中 (In Progress)
- [ ] 完成 GitHub 公开仓库初始化，推入首批协作文档与工程护栏文件（`AGENTS.md`, `DESIGN.md`, `STATUS.md`, `CLAUDE.md`, `.gitattributes`, `.nvmrc`, `.env.example`, `.gitignore`, `LICENSE`）。

---

## 人工前置项与卡点 (Human Pre-flight / Blockers)
> 以下事项涉及账号与敏感凭据，由维护者本人操作，**严禁交给任何 AI Agent**：
- [ ] 在 InstantDB Dashboard 创建 `Blink` 应用，获取 `VITE_INSTANT_APP_ID`。
- [ ] 本地新建 `.env.local` 填入 `VITE_INSTANT_APP_ID`（已加入 `.gitignore`，切勿提交）。
- [ ] 在 Cloudflare Pages 或 Vercel 绑定本 GitHub 仓库，配置生产环境变量 `VITE_INSTANT_APP_ID` 与 `main` 分支自动部署。
- [ ] 后续 Phase 2 审查完 `instant.schema.ts` 与 `instant.perms.ts` 后，由本机手动执行 `npx instant-cli push`。

---

## 待办规划 (MVP Roadmap)

### Phase 1: 脚手架与门禁基线
- 初始化 Vite 6 + React 19 + TypeScript (strict) + Tailwind CSS v3.4 + `lucide-react` + `vite-plugin-pwa` + Vitest + ESLint。
- 配置 `npm run verify`（`tsc --noEmit` + `eslint` + `vitest run` + `vite build`）并验证全绿。
- 落地 PWA manifest（应用名 `Blink`、基础图标、静默 `autoUpdate`）。

### Phase 2: 数据同步层与登录隔离
- 编写 `instant.schema.ts` 与 `instant.perms.ts`（人工审查并本机推送）。
- 实现 `src/sync/`（`types.ts`、`instantClient.ts`、`syncAdapter.ts`），把 InstantDB SDK 完全隔离在适配层内。
- 实现 `AuthGate.tsx`（纯邮箱 + 6 位验证码登录，零 OAuth 跳转）。

### Phase 3: 核心交互与纯工具单测
- 实现纯函数模块及单元测试：`src/utils/`（`linkify.ts`、`timeFormat.ts`、`draftStorage.ts`、`exportData.ts`）。
- 实现核心组件：`TopBar.tsx`、`Composer.tsx`（含 IME 防误发与草稿持久化）、`ItemSections.tsx`（顶部待办 + 灵感流 + 底部折叠已完成 + 分区独立置顶）、`ItemRow.tsx`（500ms 延迟划掉沉底 + 就地编辑 + 无 Hover 触屏操作）、`UndoToast.tsx`。
- 在 `App.tsx` 完成桌面/移动端自适应布局与全局快捷键组装。

### Phase 4: 三端实机验收与上线
- 合并到 `main` 触发自动部署。
- 按 `DESIGN.md` §9 在 Windows、小米安卓、iPad（Slide Over）完成 5 组实机验收。

---

## 已完成 (Completed)
- [x] 完成 MVP 产品边界、数据模型、三端 PWA 避坑约束与高对比黑白灰视觉规范定稿（见 `DESIGN.md`）。
- [x] 锁定多 AI 协作纪律、包管理器/微版本、公开仓库安全红线与验证门禁规范（见 `AGENTS.md`）。
