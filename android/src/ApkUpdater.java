package io.github.jayhavena.blink;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.PendingIntent;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageInstaller;
import android.content.pm.PackageManager;
import android.content.pm.Signature;
import android.net.Uri;
import android.os.Build;
import android.provider.Settings;
import java.io.*;
import java.lang.ref.WeakReference;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;

final class ApkUpdater {
    static final int PERMISSION = 17;
    private static final ExecutorService WORKER = Executors.newSingleThreadExecutor();
    private final Activity activity;
    private final PackageManager pm;
    private AlertDialog dialog;
    private Future<?> job;
    private int generation;
    private boolean destroyed;
    private final UpdateGate gate = new UpdateGate();
    private final File directory;

    ApkUpdater(Activity activity) {
        this.activity = activity;
        pm = activity.getPackageManager();
        directory = new File(activity.getCacheDir(), "apk-update");
        // Serial with downloads, including work from a previous Activity.
        WORKER.execute(() -> {
            File[] files = directory.listFiles();
            if (files != null) for (File f : files) f.delete();
            // Process death can leave an unfinished write in the system installer.
            // Do not touch sealed sessions awaiting the user's decision.
            try {
                for (PackageInstaller.SessionInfo info : pm.getPackageInstaller().getMySessions()) {
                    if (!info.isSealed() && ApkRelease.PACKAGE.equals(info.getAppPackageName()))
                        abandon(info.getSessionId());
                }
            } catch (RuntimeException ignored) { /* system handles expiry */ }
        });
    }

    void resume() { InstallResult.foreground = new WeakReference<>(this); }
    void pause() { if (InstallResult.foreground.get() == this) InstallResult.foreground.clear(); }

    void destroy() {
        destroyed = true;
        pause();
        cancel();
        if (dialog != null) dialog.dismiss();
    }

    private void cancel() {
        generation++;
        gate.clear();
        if (job != null) job.cancel(true);
    }

    private void show(String message, String action, Runnable next) {
        if (destroyed || activity.isFinishing()) return;
        if (dialog != null) dialog.dismiss();
        AlertDialog.Builder builder = new AlertDialog.Builder(activity)
            .setTitle("Android 安装包更新").setMessage(message)
            .setNegativeButton(next == null ? "关闭" : "取消", (d,w) -> cancel())
            .setOnCancelListener(d -> cancel());
        if (next != null) builder.setPositiveButton(action, (d,w) -> next.run());
        dialog = builder.show();
    }

    void retry(String message) { show(message, "重新检查", this::check); }

    private PackageInfo installed() throws PackageManager.NameNotFoundException {
        return pm.getPackageInfo(ApkRelease.PACKAGE, PackageManager.GET_SIGNING_CERTIFICATES);
    }

    void check() {
        cancel();
        if (!ApkRelease.enabled(ApkRelease.ORIGIN)) {
            show("尚未配置可信的 APK 发布渠道。网页更新仍可单独检查。", null, null);
            return;
        }
        int id = generation;
        show("正在检查 Android 版本…", null, null);
        job = WORKER.submit(() -> {
            try {
                ApkRelease release = ApkRelease.check();
                long current = installed().getLongVersionCode();
                post(id, () -> {
                    if (!release.newer(current)) show("当前 APK 已是最新版本。", null, null);
                    else offer(release);
                });
            } catch (Exception e) { post(id, () -> retry("无法检查 APK，请检查网络或稍后重试。")); }
        });
    }

    private void post(int id, Runnable action) {
        activity.runOnUiThread(() -> {
            if (!destroyed && !activity.isFinishing() && id == generation) action.run();
        });
    }

    private void offer(ApkRelease release) {
        show("发现 Blink " + release.version + "（" + ((release.size + 1023) / 1024)
            + " KB）。校验后将打开系统安装器，由你确认覆盖安装。",
            "下载并安装", () -> authorize(release));
    }

    private boolean allowed() {
        try { return pm.canRequestPackageInstalls(); }
        catch (SecurityException denied) { return false; }
    }

    private void authorize(ApkRelease release) {
        if (gate.request(release, allowed()) == UpdateGate.Step.DOWNLOAD) {
            download(release);
            return;
        }
        show("首次更新需在系统设置中允许 Blink 安装应用。返回后仍需确认下载和安装。",
            "前往设置", () -> {
                try {
                    activity.startActivityForResult(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                        Uri.parse("package:" + ApkRelease.PACKAGE)), PERMISSION);
                } catch (RuntimeException failure) {
                    gate.clear();
                    retry("无法打开安装权限设置，请在系统设置中检查 Blink 的权限。");
                }
            });
    }

    void permissionReturned() {
        UpdateGate.Step result = gate.returned(allowed());
        ApkRelease release = gate.clear();
        if (result == UpdateGate.Step.DENIED) retry("未允许 Blink 安装应用，未下载或安装更新。");
        else if (result == UpdateGate.Step.RECHECK) retry("已允许安装，请重新检查版本。");
        else offer(release);
    }

    private static byte[] signer(PackageInfo info) throws IOException {
        if (info == null || info.signingInfo == null) throw new IOException();
        Signature[] signatures = info.signingInfo.getApkContentsSigners();
        if (signatures == null || signatures.length != 1) throw new IOException();
        return signatures[0].toByteArray();
    }

    private void download(ApkRelease release) {
        cancel();
        int id = generation;
        show("正在下载并验证 Blink " + release.version + "…", null, null);
        job = WORKER.submit(() -> {
            int session = -1;
            try {
                File file = release.downloadToCache(directory);
                try {
                    PackageInfo current = installed();
                    PackageInfo candidate = pm.getPackageArchiveInfo(file.getAbsolutePath(),
                        PackageManager.GET_SIGNING_CERTIFICATES);
                    if (candidate == null) throw new IOException();
                    release.validate(current.getLongVersionCode(), candidate.packageName,
                        candidate.getLongVersionCode(), candidate.versionName, signer(current), signer(candidate));
                    session = stage(release, file);
                } finally { file.delete(); }
                int prepared = session;
                activity.runOnUiThread(() -> commit(id, prepared));
            } catch (Exception failure) {
                if (session >= 0) abandon(session);
                post(id, () -> retry("下载、校验或准备安装失败。请检查网络、存储空间和安装包，当前版本未改变。"));
            }
        });
    }

    private int stage(ApkRelease release, File file) throws IOException {
        PackageInstaller installer = pm.getPackageInstaller();
        PackageInstaller.SessionParams params = new PackageInstaller.SessionParams(
            PackageInstaller.SessionParams.MODE_FULL_INSTALL);
        params.setAppPackageName(ApkRelease.PACKAGE);
        params.setSize(release.size);
        if (Build.VERSION.SDK_INT >= 31)
            params.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_REQUIRED);
        int session = installer.createSession(params);
        try (PackageInstaller.Session open = installer.openSession(session);
             InputStream input = new FileInputStream(file);
             OutputStream output = open.openWrite("base.apk", 0, release.size)) {
            release.verify(input, output);
            open.fsync(output);
            return session;
        } catch (IOException | RuntimeException failure) {
            abandon(session);
            throw failure;
        }
    }

    private void abandon(int session) {
        try { pm.getPackageInstaller().abandonSession(session); }
        catch (RuntimeException ignored) { /* already closed */ }
    }

    private void commit(int id, int session) {
        if (id != generation || destroyed || InstallResult.foreground.get() != this || activity.isFinishing()) {
            abandon(session);
            post(id, () -> retry("已中断安装，请在前台重试。"));
            return;
        }
        try (PackageInstaller.Session open = pm.getPackageInstaller().openSession(session)) {
            if (!pm.canRequestPackageInstalls()) throw new SecurityException();
            Intent callback = new Intent(activity, InstallResult.class).setAction("blink.install." + session);
            int flags = PendingIntent.FLAG_UPDATE_CURRENT;
            if (Build.VERSION.SDK_INT >= 31) flags |= PendingIntent.FLAG_MUTABLE;
            PendingIntent result = PendingIntent.getBroadcast(activity, session, callback, flags);
            InstallResult.prefs(activity).edit().putInt("session", session).apply();
            open.commit(result.getIntentSender());
            dialog.dismiss();
        } catch (IOException | RuntimeException failure) {
            InstallResult.prefs(activity).edit().remove("session").apply();
            abandon(session);
            retry("系统未能启动安装，请检查安装权限。");
        }
    }

    boolean confirm(Intent intent) {
        if (destroyed || activity.isFinishing()) return false;
        try { activity.startActivity(intent); return true; }
        catch (RuntimeException failure) { return false; }
    }
}
