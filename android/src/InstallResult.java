package io.github.jayhavena.blink;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageInstaller;
import android.widget.Toast;
import java.lang.ref.WeakReference;

// Only the explicit, app-private PackageInstaller PendingIntent reaches this receiver.
public final class InstallResult extends BroadcastReceiver {
    static WeakReference<ApkUpdater> foreground = new WeakReference<>(null);

    static SharedPreferences prefs(Context context) {
        return context.getSharedPreferences("apk-update", Context.MODE_PRIVATE);
    }

    @Override public void onReceive(Context context, Intent intent) {
        int id = intent.getIntExtra(PackageInstaller.EXTRA_SESSION_ID, -1);
        if (id < 0 || id != prefs(context).getInt("session", -1)
                || !("blink.install." + id).equals(intent.getAction())) return;
        int status = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
        ApkUpdater updater = foreground.get();
        if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
            Intent confirm = intent.getParcelableExtra(Intent.EXTRA_INTENT);
            if (updater != null && confirm != null && updater.confirm(confirm)) return;
            try { context.getPackageManager().getPackageInstaller().abandonSession(id); }
            catch (RuntimeException ignored) { /* already closed */ }
        }
        prefs(context).edit().remove("session").apply();
        if (status == PackageInstaller.STATUS_SUCCESS) return;
        String message = status == PackageInstaller.STATUS_FAILURE_ABORTED
            ? "已取消安装，原版本仍可使用。" : "未安装更新。请返回 Blink，重新检查并确认安装。";
        if (updater != null) updater.retry(message);
        else Toast.makeText(context, message, Toast.LENGTH_LONG).show();
    }
}
