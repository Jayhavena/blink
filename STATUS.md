# STATUS.md — Blink Progress Board

> **Update Policy**: `STATUS.md` is the single progress anchor on `main`. Feature-branch agents should NOT edit this file directly during parallel work; report a concise handoff summary and let the maintainer update `STATUS.md` after merging to `main`.

## 当前阶段 (Current Phase)

- `feat/capture-reading` 从 Supabase 版本 `c1e244f` 分出。基础功能与邮箱登录已在旧版 Netlify 站点试用，本次前端更新仅在本地提交，待审查与部署。
- 最新交互以本轮任务为准。Enter 换行，Ctrl/Cmd + Enter 或箭头发送。「待办」默认选中待办模式，「全部」「灵感」默认记录灵感，可手动切换。按账号恢复草稿，提交成功后清除对应草稿。
- 灵感超过四个显示行时默认收起，点卡片切换，长文从「… → 编辑」修改。搜索命中时展开并高亮。桌面鼠标悬停或键盘聚焦显示复制、置顶和更多操作，窄屏和触屏可用常驻菜单。复制包含完整原文。

### 本轮变更文件

- 输入与列表状态涉及 `src/App.tsx`、`src/components/Composer.tsx`。
- 卡片、搜索与操作反馈涉及 `src/components/ItemRow.tsx`、`src/components/ItemSections.tsx`、`src/components/ItemText.tsx`（新增）、`src/components/UndoToast.tsx`。
- 样式、测试与交接涉及 `src/index.css`、`src/components/ItemSections.test.tsx`、`STATUS.md`。同步层、数据结构和鉴权配置保持不变。

### 验收与待办

- [x] `npm run verify` 通过，TypeScript、ESLint、Vitest 8 个文件 39 项测试、Vite 生产构建与 PWA 预缓存均成功。
- [x] Chromium 使用模拟服务响应检查桌面与触屏交互，覆盖 360、390、639、640、768、1024 px，验证输入防误发、刷新恢复、四行折叠、搜索、复制和暗色滚动条。
- [ ] 在现有 Netlify 项目更新静态文件后，复核 Windows 中文输入法、小米软键盘、iPad 侧拉模式和剪贴板授权。真实跨端同步与断网恢复仍需实机验收。

---

## 原始 MVP 路线图（历史记录）

以下保留原阶段安排。当前版本已按维护者决定改用 Supabase，旧版 InstantDB 前置步骤不再适用。

### 旧版人工前置项（仅供追溯）
> 以下事项涉及账号与敏感凭据，由维护者本人操作，**严禁交给任何 AI Agent**：
- [ ] 在 InstantDB Dashboard 创建 `Blink` 应用，获取 `VITE_INSTANT_APP_ID`。
- [ ] 本地新建 `.env.local` 填入 `VITE_INSTANT_APP_ID`（已加入 `.gitignore`，切勿提交）。
- [ ] 在 Cloudflare Pages 或 Vercel 绑定本 GitHub 仓库，配置生产环境变量 `VITE_INSTANT_APP_ID` 与 `main` 分支自动部署。
- [ ] 后续 Phase 2 审查完 `instant.schema.ts` 与 `instant.perms.ts` 后，由本机手动执行 `npx instant-cli push`。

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
