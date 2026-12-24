package io.github.jayhavena.blink;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ActivityNotFoundException;
import android.content.ClipData;
import android.content.Intent;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.WindowInsets;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebMessage;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.Toast;

import org.json.JSONException;
import org.json.JSONObject;
import org.json.JSONTokener;

import java.io.IOException;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;

public final class MainActivity extends Activity {
    private static final String HOME = "https://cheerful-halva-5a1150.netlify.app/";
    private static final int SAVE = 1;
    private ApkUpdater updater;
    private WebView browser;
    private String pendingExport;
    private String pendingShare;
    private boolean pageReady;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        if (WebView.getCurrentWebViewPackage() == null) {
            showRecovery();
            return;
        }
        FrameLayout frame = new FrameLayout(this);
        if (Build.VERSION.SDK_INT >= 35) {
            // Android 15 draws under the system bars and the keyboard by default.
            frame.setOnApplyWindowInsetsListener((view, insets) -> {
                Insets safe = insets.getInsets(WindowInsets.Type.systemBars()
                    | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                view.setPadding(safe.left, safe.top, safe.right, safe.bottom);
                return WindowInsets.CONSUMED;
            });
        }
        updater = new ApkUpdater(this);
        browser = new WebView(this);
        browser.setBackgroundColor(getColor(R.color.canvas));
        WebSettings settings = browser.getSettings();
        try {
            String version = getPackageManager().getPackageInfo(getPackageName(), 0).versionName;
            settings.setUserAgentString(settings.getUserAgentString() + " BlinkAndroid/" + version + " BlinkApkUpdate/1");
        } catch (android.content.pm.PackageManager.NameNotFoundException impossible) {
            throw new IllegalStateException(impossible);
        }
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        browser.setWebViewClient(new BlinkClient());
        browser.setDownloadListener((url, agent, disposition, mime, size) -> saveBlob(url, mime));
        frame.addView(browser);
        setContentView(frame);
        if (state == null) receiveShare(getIntent());
        browser.loadUrl(HOME);
    }

    @Override protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        receiveShare(intent);
    }

    private void receiveShare(Intent intent) {
        if (!Intent.ACTION_SEND.equals(intent.getAction())
                || (intent.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0) return;
        // Never replay the original payload on a launcher resume or recreation.
        setIntent(new Intent(this, MainActivity.class).setAction(Intent.ACTION_MAIN));
        if (!"text/plain".equals(intent.getType()) || intent.hasExtra(Intent.EXTRA_STREAM)) {
            notice("仅支持分享文字或链接");
            return;
        }
        CharSequence text = intent.getCharSequenceExtra(Intent.EXTRA_TEXT);
        ClipData clip = intent.getClipData();
        if (text == null && clip != null && clip.getItemCount() == 1) {
            // Do not coerce URIs to text or open another app's content provider.
            text = clip.getItemAt(0).getText();
        }
        if (text == null || text.toString().trim().isEmpty()) {
            notice("没有可分享的文字");
            return;
        }
        if (pendingShare != null) {
            notice("请先处理上一条分享，再重新分享");
            return;
        }
        pendingShare = text.toString();
        deliverShare(0);
    }

    private void deliverShare(int attempt) {
        if (pendingShare == null || browser == null || !pageReady || !HOME.equals(browser.getUrl())) return;
        WebView page = browser;
        String text = pendingShare;
        // The script is constant. Shared text travels as data to the trusted origin only.
        page.evaluateJavascript("document.documentElement.dataset.blinkShare", state -> {
            if (page != browser || text != pendingShare || !pageReady || !HOME.equals(page.getUrl())) return;
            if ("\"ready\"".equals(state)) {
                page.postWebMessage(new WebMessage("blink-share:" + text), Uri.parse(HOME));
            } else if ("\"busy\"".equals(state)) {
                notice("请先处理上一条分享，再重新分享");
            } else if (attempt < 20) {
                page.postDelayed(() -> deliverShare(attempt + 1), 250);
                return;
            } else {
                notice("请先更新 Blink 网页至 1.3 或更高版本，再重新分享");
            }
            pendingShare = null;
        });
    }

    @Override public void onBackPressed() {
        if (browser == null || !HOME.equals(browser.getUrl())) {
            super.onBackPressed();
            return;
        }
        // Cancel the preview on Android Back, including predictive back on compatible hosts.
        browser.evaluateJavascript("(()=>{const d=document.querySelector('dialog[data-blink-share-dialog][open]');"
            + "if(!d)return false;if(d.dispatchEvent(new Event('cancel',{cancelable:true})))d.close();return true})()",
            handled -> { if (!"true".equals(handled) && !isFinishing()) super.onBackPressed(); });
    }

    private final class BlinkClient extends WebViewClient {
        @Override public void onPageStarted(WebView view, String url, android.graphics.Bitmap icon) {
            pageReady = false;
        }

        @Override public void onPageFinished(WebView view, String url) {
            pageReady = HOME.equals(url);
            deliverShare(0);
        }

        @Override public boolean onRenderProcessGone(WebView view, RenderProcessGoneDetail detail) {
            // A terminated WebView cannot be reused, even after a reload.
            releaseBrowser();
            if (!isFinishing() && !isDestroyed()) showRecovery();
            return true;
        }

        @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
            Uri uri = request.getUrl();
            if ((HOME + "__blink/check-apk").equals(uri.toString())) {
                if (request.isForMainFrame() && request.hasGesture() && pageReady && HOME.equals(view.getUrl()))
                    updater.check();
                return true;
            }
            if (HOME.equals(uri.toString())) return false;
            if (request.isForMainFrame() && request.hasGesture()
                    && ("https".equals(uri.getScheme()) || "http".equals(uri.getScheme()))) {
                openLink(uri);
            }
            return true;
        }

        @Override public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
            // Workbox serves deployed revisions once installed. Before it controls the
            // page, serve bundled files under the same HTTPS origin, even offline.
            String url = request.getUrl().toString();
            if (!url.startsWith(HOME) || !"GET".equals(request.getMethod())) return null;
            String path = url.substring(HOME.length());
            if (path.isEmpty()) path = "index.html";
            String type;
            if (path.equals("index.html")) type = "text/html";
            else if (path.equals("registerSW.js") || path.matches("assets/[a-zA-Z0-9_-]+[.]js"))
                type = "application/javascript";
            else if (path.matches("assets/[a-zA-Z0-9_-]+[.]css")) type = "text/css";
            else return null; // In particular, fetch sw.js from the actual deployment.
            try {
                return new WebResourceResponse(type, "UTF-8", getAssets().open(path));
            } catch (IOException missing) {
                return null;
            }
        }
    }

    private void openLink(Uri uri) {
        try {
            startActivity(new Intent(Intent.ACTION_VIEW, uri).addCategory(Intent.CATEGORY_BROWSABLE));
        } catch (ActivityNotFoundException e) {
            notice("没有可用的浏览器");
        }
    }

    private void showRecovery() {
        new AlertDialog.Builder(this)
            .setTitle("Blink 暂时无法显示")
            .setMessage("请重试，或更新 Android 系统 WebView 后重新打开。也可以在浏览器里使用 Blink。")
            .setPositiveButton("重试", (dialog, which) -> recreate())
            .setNegativeButton("在浏览器打开", (dialog, which) -> {
                openLink(Uri.parse(HOME));
                finish();
            })
            .setOnCancelListener(dialog -> finish())
            .show();
    }

    // WebView cannot pass a blob URL to Android's download manager. Read only
    // Blink's own text exports and let the user choose the destination.
    private void saveBlob(String url, String mime) {
        if (!HOME.equals(browser.getUrl()) || !url.startsWith("blob:" + HOME)) return;
        boolean json = mime != null && mime.startsWith("application/json");
        if (!json && (mime == null || !mime.startsWith("text/markdown"))) return;
        String script = "(()=>{const r=new XMLHttpRequest();r.open('GET',"
            + JSONObject.quote(url) + ",false);r.send();return r.responseText})()";
        browser.evaluateJavascript(script, value -> {
            try {
                Object text = new JSONTokener(value).nextValue();
                if (!(text instanceof String) || ((String) text).isEmpty()) {
                    notice("导出失败，请重试");
                    return;
                }
                pendingExport = (String) text;
                startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE)
                    .setType(json ? "application/json" : "text/markdown")
                    .putExtra(Intent.EXTRA_TITLE, json ? "Blink.json" : "Blink.md"), SAVE);
            } catch (JSONException | ActivityNotFoundException e) {
                pendingExport = null;
                notice("导出失败，请重试");
            }
        });
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        super.onActivityResult(request, result, data);
        if (request == ApkUpdater.PERMISSION && updater != null) {
            updater.permissionReturned();
            return;
        }
        if (request != SAVE) return;
        String text = pendingExport;
        pendingExport = null;
        if (result != RESULT_OK || data == null || data.getData() == null) return;
        if (text == null || !"content".equals(data.getData().getScheme())) {
            notice("请重新导出");
            return;
        }
        new Thread(() -> {
            try (OutputStream out = getContentResolver().openOutputStream(data.getData())) {
                if (out == null) throw new IOException();
                out.write(text.getBytes(StandardCharsets.UTF_8));
            } catch (IOException | SecurityException e) {
                runOnUiThread(() -> notice("保存失败，请重试"));
                return;
            }
            runOnUiThread(() -> notice("已保存"));
        }).start();
    }

    private void notice(String text) {
        Toast.makeText(this, text, Toast.LENGTH_SHORT).show();
    }

    private void releaseBrowser() {
        if (browser == null) return;
        ((FrameLayout) browser.getParent()).removeView(browser);
        browser.destroy();
        browser = null;
    }

    @Override protected void onResume() {
        super.onResume();
        if (updater != null) updater.resume();
    }

    @Override protected void onPause() {
        if (updater != null) updater.pause();
        super.onPause();
    }

    @Override protected void onDestroy() {
        if (updater != null) updater.destroy();
        releaseBrowser();
        super.onDestroy();
    }
}
