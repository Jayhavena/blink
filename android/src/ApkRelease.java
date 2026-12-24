package io.github.jayhavena.blink;

import java.io.*;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Arrays;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import javax.net.ssl.HttpsURLConnection;

final class ApkRelease {
    // Set only by a reviewed source change before building the bootstrap APK.
    static final String ORIGIN = "https://cheerful-halva-5a1150.netlify.app";
    static final String PACKAGE = "io.github.jayhavena.blink";
    static final int MAX_APK = 64 * 1024 * 1024;
    private static final Pattern RECORD = Pattern.compile(
        "blink-v1 ([1-9][0-9]{0,9}) ([0-9]{1,4}[.][0-9]{1,4}[.][0-9]{1,4}) ([1-9][0-9]{0,7}) ([0-9a-f]{64})\\n?");
    final int code, size;
    final String version;
    private final String digest;

    private ApkRelease(Matcher match) {
        code = Integer.parseInt(match.group(1));
        version = match.group(2);
        size = Integer.parseInt(match.group(3));
        digest = match.group(4);
    }

    static ApkRelease parse(String body) throws IOException {
        Matcher match = RECORD.matcher(body);
        if (!match.matches()) throw new IOException("invalid record");
        try {
            ApkRelease release = new ApkRelease(match);
            if (release.size > MAX_APK) throw new IOException("too large");
            return release;
        } catch (NumberFormatException bad) {
            throw new IOException(bad);
        }
    }

    static boolean enabled(String origin) {
        return origin.matches("https://(?:[a-z0-9][a-z0-9-]*[.])+[a-z]{2,63}");
    }

    private static HttpsURLConnection connect(String file) throws IOException {
        if (!enabled(ORIGIN)) throw new IOException("disabled");
        HttpsURLConnection c = (HttpsURLConnection) new URL(ORIGIN + "/blink/android/" + file).openConnection();
        c.setInstanceFollowRedirects(false);
        c.setUseCaches(false);
        c.setConnectTimeout(10000);
        c.setReadTimeout(15000);
        c.setRequestProperty("Accept-Encoding", "identity");
        return c;
    }

    static ApkRelease check() throws IOException {
        HttpsURLConnection c = connect("latest.txt");
        try {
            if (c.getResponseCode() != 200) throw new IOException();
            try (InputStream in = c.getInputStream()) {
                ByteArrayOutputStream body = new ByteArrayOutputStream();
                copy(in, body, 256, null);
                return parse(body.toString(StandardCharsets.US_ASCII.name()));
            }
        } finally { c.disconnect(); }
    }

    File downloadToCache(File directory) throws IOException {
        if (!directory.isDirectory() && !directory.mkdirs()) throw new IOException();
        File file = File.createTempFile("blink-", ".apk", directory);
        try {
            download(file);
            return file;
        } catch (IOException | RuntimeException failure) {
            file.delete();
            throw failure;
        }
    }

    private void download(File target) throws IOException {
        HttpsURLConnection c = connect("Blink-" + code + ".apk");
        try {
            if (c.getResponseCode() != 200) throw new IOException();
            long length = c.getContentLengthLong();
            if (length >= 0 && length != size) throw new IOException("size mismatch");
            try (InputStream in = c.getInputStream(); OutputStream out = new FileOutputStream(target)) {
                verify(in, out);
            }
        } finally { c.disconnect(); }
    }

    static int copy(InputStream in, OutputStream out, int limit, MessageDigest hash) throws IOException {
        byte[] buffer = new byte[32768];
        long deadline = System.nanoTime() + 120_000_000_000L;
        int total = 0;
        for (int n; (n = in.read(buffer)) != -1;) {
            if (Thread.currentThread().isInterrupted() || System.nanoTime() - deadline > 0)
                throw new InterruptedIOException();
            if (n > limit - total) throw new IOException("size exceeded");
            out.write(buffer, 0, n);
            if (hash != null) hash.update(buffer, 0, n);
            total += n;
        }
        return total;
    }

    void verify(InputStream in, OutputStream out) throws IOException {
        MessageDigest sha;
        try { sha = MessageDigest.getInstance("SHA-256"); }
        catch (NoSuchAlgorithmException impossible) { throw new IOException(impossible); }
        if (copy(in, out, size, sha) != size) throw new IOException("truncated");
        byte[] expected = new byte[32];
        for (int i = 0; i < expected.length; i++)
            expected[i] = (byte) Integer.parseInt(digest.substring(i * 2, i * 2 + 2), 16);
        if (!MessageDigest.isEqual(expected, sha.digest())) throw new IOException("digest mismatch");
    }

    boolean newer(long installed) { return code > installed; }

    void validate(long installed, String name, long candidate, String display,
                  byte[] currentSigner, byte[] candidateSigner) throws IOException {
        if (!newer(installed) || !PACKAGE.equals(name) || code != candidate || !version.equals(display)
                || currentSigner == null || currentSigner.length == 0 || !Arrays.equals(currentSigner, candidateSigner))
            throw new IOException("identity mismatch");
    }
}
