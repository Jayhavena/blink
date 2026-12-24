# Blink Android 应用内更新（I07）

## 用户路径

更多操作 → 版本与更新 → 检查网页更新 / 检查 Android 安装包更新。

- 网页通过原有 Service Worker 更新。旧版 APK 无法通过网页新增系统安装权限或原生代码。先由维护者提供一次与现有安装签名一致、已经配置可信渠道的 APK，直接覆盖安装。不要卸载或清数据。
- 当前候选版本为 1.2.0（versionCode 4），正式源尚待发布。只有维护者签名并发布后才可以用来覆盖现有正式版。
- 有新版本时先显示版本和大小。点击「下载并安装」，首次按提示到系统设置允许 Blink 安装应用。返回后再点一次「下载并安装」，校验成功后由用户在系统安装器确认。拒绝、取消或断网可重新检查。不要在更新过程中清除应用数据。
- 应用不会静默更新。覆盖安装会结束当前进程。安装前先处理尚未确认的分享，未提交的分享仅在内存中。普通速记草稿继续沿用原有恢复逻辑。

## 在原签名机准备正式候选包

已获准使用现有 Blink 网站。这里只准备文件，后续发布需单独授权。此流程用于直接分发的 APK。不要上传密钥、密码、.env 或测试签名包，不要公开私有仓库。

1. 在打出原版 Blink 的可信环境中使用 I07 补丁，保留正式签名和正常网页构建配置。Windows 可用原有 WSL 构建环境，路径要用该环境能访问的绝对路径。工具为 Bash、Node 22、JDK 17+、Android SDK 35、Build Tools 35.0.0、zip、sha256sum 和 Python 3.9+。
2. 沿用原有 ANDROID_HOME、BLINK_KEYSTORE、BLINK_PASSWORD_FILE 和正式网页配置。两个签名相关变量只指向仓库之外的本机文件。另将 TRUSTED_PREVIOUS_APK 指向来源已独立核实的上一版正式 APK（本轮为 1.1.0，versionCode 3）。没有可信旧包或原签名就停下，不用重新生成的密钥。脚本核对签名一致性，无法自己认定旧包是否正式。
3. 在仓库根目录执行一条命令。缺少 node_modules 时脚本会先运行 npm ci。

```bash
bash android/prepare-site.sh
```

脚本调用 android/build.sh、SDK 验签工具和本地回归测试。它检查包名 io.github.jayhavena.blink、同一当前签名、递增 versionCode、网页和 APK 内置资源一致、完整性与静态文件路径。输出 android/dist/Blink.apk 和唯一命名的 android/dist/Blink-site-4-*.zip。只用本次成功输出的路径。ZIP 根目录含完整网页、_headers、blink/android/latest.txt 和 blink/android/Blink-4.apk。不要部署 android/dist 目录、仅含 APK 的子目录或普通网页 dist 替代完整候选站点。

## Netlify 静态路由与后续更新

- 固定来源为 `https://cheerful-halva-5a1150.netlify.app`。本次预留路径为 `/blink/android/Blink-4.apk` 和 `/blink/android/latest.txt`。这些是计划路径，不代表文件已上线。每版只增加 versionCode 并更新三段 versionName，发布脚本自动生成文件名。旧链接不保证跨版本长期可用。
- 网页由 Vite 输出到 dist，netlify.toml 明确指定该目录。public/_headers 经 Vite 复制到发布根目录。元数据使用 Cache-Control 和 Netlify-CDN-Cache-Control 两个 no-store 指令。静态内容更新时发布完整新版本，不依赖缩短缓存寿命。Workbox 仅对 /blink/android/ 排除导航回退，其他离线导航和网页更新保持不变。旧浏览器如仍显示首页，先更新网页并重新打开，或从干净的浏览器访问。
- **正式发布另行批准后**，先协调暂停并发网页部署，核对 Netlify 项目、生产分支、现有构建命令及站点设置。生产上下文改为 npm run verify 后执行 android/retain-release.mjs。Git 自动构建本身不会生成首次 APK。审核正式签名、版本和网页内容后，使用同一次完整站点部署切换网页、元数据、安装包。不要单独上传元数据，不要用测试签名站点做正式部署。
- 经批准的预览或正式发布必须检查两个文件分别直达 HTTP 200、无 Location、无登录页或 HTML 回退。核对 latest.txt 的 Cache-Control、字节数、SHA-256 和线上 APK 的 apksigner 验签结果。网页 /、/sw.js、/version.json 和 /version.json?latest 同样要可用。在手机上验收后再恢复自动发布。
- **恢复自动发布前**，将已核实的线上 latest.txt 完整一行（去除末尾换行）设为 Netlify 生产构建环境变量 BLINK_ANDROID_RELEASE，勿使用 VITE_ 前缀。以后每次仅发网页时，脚本只从批准来源读取与这行完全匹配的当前 APK，核对大小和摘要后将其放回 dist。未配置时不会访问该站点，构建只包含网页，会移除已有下载文件。配置后，来源中断、重定向、摘要不符或版本变化会阻止该次构建。每次新增 APK 都要协调整站切换并更新此变量。回滚时整体恢复上一个可信站点和对应变量。已经装上新版的用户需要更高版本的修复包。
- 本地校验模拟静态文件和 _headers 的行为，不能确认正式 Netlify 项目的控制台配置、CDN 响应或真实小米系统安装器。参考 [Netlify 文件配置](https://docs.netlify.com/build/configure-builds/file-based-configuration/)、[静态响应头](https://docs.netlify.com/manage/routing/headers/)、[缓存说明](https://docs.netlify.com/build/caching/caching-overview/)。

## 发布契约

latest.txt 只含一行 ASCII，以单空格分隔，末尾可有一个 LF。四个变量依次为版本号、显示版本、字节数和文件 SHA-256 小写十六进制。真实内容由发布脚本生成。

```text
blink-v1 {versionCode} {versionName} {bytes} {sha256}
```

元数据上限 256 字节，APK 上限 64 MiB。固定来源和摘要用于传输检查，Android 当前安装包的签名才是更新身份依据。下载在私有缓存内，系统会话写入时再次计算摘要。未完成的缓存和未提交会话在下次启动尝试清理。网络读取超时 15 秒，取消后阻塞读取可能需要等到超时。只在前台交给系统确认。

## 小米真机验收（未执行）

1. 使用隔离测试项目、隔离发布域名和独立测试设备。准备同包名同测试签名的 A、B 两版，B 的 versionCode 更高。不要覆盖正式用户数据。测试旧壳只提示手动升级，网页检查仍可点击。
2. 安装 A，登录测试账号，输入多行草稿。服务先指向 A，点击检查 APK 应显示最新。切换到 B，核对显示版本与大小。
3. 第一次拒绝权限并返回，确认没有安装。第二次允许权限，返回后仍需再点下载。切断网络、取消下载、杀进程重启后逐次重试。确认不出现错误安装请求，缓存可清理。
4. 分别提供摘要错误、包名不符、错签、版本不符、低版本、跳转和截断样本，均不应进入确认安装。调试用异常文件只放在隔离测试源。
5. 下载正确 B，在系统安装器取消，核对 A 仍能使用。重试并确认覆盖，重新打开核对 B、原登录、已有记录、未同步记录与草稿。检查网页更新，分享一段文字后取消，核对原草稿不变。
6. 使用维护者核准的渠道和正式同签名包，在专用测试设备重复最后一次覆盖验证。记录小米机型、HyperOS 与系统 WebView 版本、旧新 versionCode、权限和安装器反馈。

## Android 官方接口

- [安装权限检查](https://developer.android.com/reference/android/content/pm/PackageManager#canRequestPackageInstalls())
- [安装来源设置](https://developer.android.com/reference/android/provider/Settings#ACTION_MANAGE_UNKNOWN_APP_SOURCES)
- [签名证书](https://developer.android.com/reference/android/content/pm/SigningInfo#getApkContentsSigners())
- [要求用户确认](https://developer.android.com/reference/android/content/pm/PackageInstaller.SessionParams#setRequireUserAction(int))
- [安装会话与回调](https://developer.android.com/reference/android/content/pm/PackageInstaller.Session#commit(android.content.IntentSender))
