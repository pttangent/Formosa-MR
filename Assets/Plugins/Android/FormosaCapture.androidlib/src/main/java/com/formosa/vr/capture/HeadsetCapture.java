package com.formosa.vr.capture;

import android.app.Activity;
import android.content.Intent;

/**
 * Entry points called from Unity (C# AndroidJavaClass). Frames are pulled, never pushed:
 * Unity polls frameId() and fetches frame() only when it changed.
 * Status: 0 idle, 1 waiting for the user's consent in the headset, 2 streaming, 3 consent denied, 4 stopped/error.
 */
public final class HeadsetCapture {
    public static final int IDLE = 0, REQUESTING = 1, RUNNING = 2, DENIED = 3, STOPPED = 4;

    static volatile int status = IDLE;
    static volatile String error = "";
    static int width = 1280, height = 720, fps = 10, quality = 60;

    private static final Object lock = new Object();
    private static byte[] latest;
    private static long latestId;

    private HeadsetCapture() {}

    public static void start(Activity activity, int w, int h, int framesPerSecond, int jpegQuality) {
        if (status == REQUESTING || status == RUNNING) return;
        width = w; height = h; fps = Math.max(1, Math.min(30, framesPerSecond)); quality = Math.max(20, Math.min(95, jpegQuality));
        status = REQUESTING; error = "";
        Intent i = new Intent(activity, CaptureRequestActivity.class);
        i.addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION);
        activity.startActivity(i);
    }

    public static void stop(Activity activity) {
        activity.stopService(new Intent(activity, CaptureService.class));
        if (status != DENIED) status = STOPPED;
    }

    public static int status() { return status; }
    public static String error() { return error; }

    public static long frameId() { synchronized (lock) { return latestId; } }

    public static byte[] frame() { synchronized (lock) { return latest; } }

    static void publish(byte[] jpeg) {
        synchronized (lock) { latest = jpeg; latestId++; }
    }

    static void fail(int newStatus, String message) { status = newStatus; error = message == null ? "" : message; }
}
