package io.github.jayhavena.blink;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.cert.Certificate;
import java.util.Arrays;
import javax.net.ssl.HttpsURLConnection;

public final class ReleaseTest {
    interface Attempt { void run() throws Exception; }
    static void check(boolean condition, String label) {
        if (!condition) throw new AssertionError(label);
        System.out.println("PASS " + label);
    }
    static void rejects(String label, Attempt attempt) throws Exception {
        try { attempt.run(); }
        catch (IOException expected) { check(true, label); return; }
        throw new AssertionError(label);
    }

    // No socket is opened. Production download code runs with deterministic HTTP responses.
    static byte[] response;
    static int status = 200;
    static String requested;
    static class Fixture extends HttpsURLConnection {
        Fixture(URL url) { super(url); requested = url.toString(); }
        public int getResponseCode() {
            if (getInstanceFollowRedirects() || getUseCaches() || getReadTimeout() == 0 || getConnectTimeout() == 0)
                throw new AssertionError("transport policy");
            return status;
        }
        public InputStream getInputStream() { return new ByteArrayInputStream(response); }
        public long getContentLengthLong() { return -1; }
        public void connect() {}
        public boolean usingProxy() { return false; }
        public void disconnect() {}
        public String getCipherSuite() { return ""; }
        public Certificate[] getLocalCertificates() { return null; }
        public Certificate[] getServerCertificates() { return null; }
    }

    public static void main(String[] args) throws Exception {
        URL.setURLStreamHandlerFactory(protocol -> protocol.equals("https") ? new URLStreamHandler() {
            protected URLConnection openConnection(URL url) { return new Fixture(url); }
        } : null);
        for (String origin : new String[]{"", "http://example.invalid", "https://host.invalid@other.invalid",
                "https://host.invalid/path", "https://host.invalid?apk=1"})
            if (ApkRelease.enabled(origin)) throw new AssertionError(origin);
        check(true, "disabled and unsafe channels");
        File directory = new File(args[0]);
        byte[] data = Files.readAllBytes(new File(args[1]).toPath());
        String record = Files.readString(new File(args[2]).toPath());
        response = record.getBytes(StandardCharsets.US_ASCII);
        ApkRelease r = ApkRelease.check();
        check(requested.equals("https://fixture.invalid/blink/android/latest.txt"), "fixed metadata URL");
        check(!r.newer(r.code) && !r.newer(r.code + 1) && r.newer(r.code - 1), "current and newer");
        UpdateGate gate = new UpdateGate();
        check(gate.request(r, false) == UpdateGate.Step.OPEN_SETTINGS &&
            gate.returned(false) == UpdateGate.Step.DENIED, "permission denial blocks download");
        gate.clear();
        check(gate.returned(true) == UpdateGate.Step.RECHECK, "recreation requires a new check");
        gate.request(r, false);
        check(gate.returned(true) == UpdateGate.Step.OFFER && gate.clear() == r &&
            gate.request(r, true) == UpdateGate.Step.DOWNLOAD, "permission return requires a fresh click");
        byte[] signer = {1,2};
        r.validate(r.code - 1, ApkRelease.PACKAGE, r.code, r.version, signer, signer);
        rejects("wrong signer", () -> r.validate(1, ApkRelease.PACKAGE, r.code, r.version, signer, new byte[]{3}));
        rejects("missing signer", () -> r.validate(1, ApkRelease.PACKAGE, r.code, r.version, null, null));
        rejects("wrong package", () -> r.validate(1, "other", r.code, r.version, signer, signer));
        rejects("wrong code", () -> r.validate(1, ApkRelease.PACKAGE, 1, r.version, signer, signer));
        rejects("wrong version", () -> r.validate(1, ApkRelease.PACKAGE, r.code, "0", signer, signer));
        rejects("downgrade", () -> r.validate(r.code + 1, ApkRelease.PACKAGE, r.code, r.version, signer, signer));
        rejects("arbitrary URL", () -> ApkRelease.parse(record + " https://other.invalid"));
        rejects("oversize APK", () -> ApkRelease.parse(record.replace(" " + r.size + " ", " 67108865 ")));
        response = new byte[257];
        rejects("oversize metadata", ApkRelease::check);
        status = 302;
        rejects("redirect", () -> r.downloadToCache(directory));
        status = 200;
        response = data;
        File target = r.downloadToCache(directory);
        check(requested.endsWith("/Blink-" + r.code + ".apk") && Arrays.equals(data, Files.readAllBytes(target.toPath())),
            "pinned path and verified APK bytes");
        Files.delete(target.toPath());
        response = Arrays.copyOf(data, data.length - 1);
        rejects("truncation", () -> r.downloadToCache(directory));
        response = Arrays.copyOf(data, data.length + 1);
        rejects("excess bytes", () -> r.downloadToCache(directory));
        response = data;
        data[0] ^= 1;
        rejects("damaged bytes", () -> r.downloadToCache(directory));
        Thread.currentThread().interrupt();
        rejects("interrupted", () -> r.downloadToCache(directory));
        Thread.interrupted();
        check(directory.list().length == 0, "failed downloads cleaned");
        data[0] ^= 1;
        check(r.downloadToCache(directory).length() == r.size, "fresh retry after cancellation");
    }
}
