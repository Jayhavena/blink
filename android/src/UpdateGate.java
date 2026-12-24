package io.github.jayhavena.blink;

// Returning from Settings is never consent to start a download.
final class UpdateGate {
    enum Step { OPEN_SETTINGS, DOWNLOAD, DENIED, RECHECK, OFFER }
    private ApkRelease waiting;

    Step request(ApkRelease release, boolean allowed) {
        waiting = allowed ? null : release;
        return allowed ? Step.DOWNLOAD : Step.OPEN_SETTINGS;
    }

    Step returned(boolean allowed) {
        if (!allowed) return Step.DENIED;
        return waiting == null ? Step.RECHECK : Step.OFFER;
    }

    ApkRelease clear() {
        ApkRelease release = waiting;
        waiting = null;
        return release;
    }
}
