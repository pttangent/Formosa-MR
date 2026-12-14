package com.formosa.vr.capture;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.graphics.Bitmap;
import android.graphics.PixelFormat;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.IBinder;
import android.os.SystemClock;
import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;

/**
 * Foreground service owning the MediaProjection (required since Android 10/14). Renders the headset display into
 * an ImageReader on a background thread and publishes JPEG frames at the requested rate.
 */
public final class CaptureService extends Service {
    static final String EXTRA_RESULT_CODE = "resultCode", EXTRA_DATA = "data";
    private static final String CHANNEL = "formosa_capture";

    private MediaProjection projection;
    private VirtualDisplay display;
    private ImageReader reader;
    private HandlerThread thread;
    private long lastFrameMs;
    private Bitmap bitmap;
    private final ByteArrayOutputStream jpeg = new ByteArrayOutputStream(256 * 1024);

    @Override public IBinder onBind(Intent intent) { return null; }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        startAsForeground();
        if (intent == null) { stopSelf(); return START_NOT_STICKY; }
        int resultCode = intent.getIntExtra(EXTRA_RESULT_CODE, 0);
        Intent data = Build.VERSION.SDK_INT >= 33 ? intent.getParcelableExtra(EXTRA_DATA, Intent.class) : intent.getParcelableExtra(EXTRA_DATA);
        try {
            MediaProjectionManager mpm = (MediaProjectionManager) getSystemService(Context.MEDIA_PROJECTION_SERVICE);
            projection = mpm.getMediaProjection(resultCode, data);
            thread = new HandlerThread("FormosaCapture");
            thread.start();
            Handler handler = new Handler(thread.getLooper());
            projection.registerCallback(new MediaProjection.Callback() {
                @Override public void onStop() {   // revoked by the user or replaced by another cast
                    HeadsetCapture.fail(HeadsetCapture.STOPPED, "projection_stopped");
                    stopSelf();
                }
            }, handler);
            int w = HeadsetCapture.width, h = HeadsetCapture.height;
            reader = ImageReader.newInstance(w, h, PixelFormat.RGBA_8888, 2);
            reader.setOnImageAvailableListener(this::onImage, handler);
            display = projection.createVirtualDisplay("FormosaCapture", w, h, 160,
                    DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, reader.getSurface(), null, handler);
            HeadsetCapture.status = HeadsetCapture.RUNNING;
        } catch (Exception e) {
            HeadsetCapture.fail(HeadsetCapture.STOPPED, "start_failed: " + e.getMessage());
            stopSelf();
        }
        return START_NOT_STICKY;
    }

    private void startAsForeground() {
        NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
        nm.createNotificationChannel(new NotificationChannel(CHANNEL, "Headset view sharing", NotificationManager.IMPORTANCE_LOW));
        Notification n = new Notification.Builder(this, CHANNEL)
                .setContentTitle("Sharing headset view with the therapist")
                .setSmallIcon(android.R.drawable.ic_menu_camera)
                .setOngoing(true)
                .build();
        if (Build.VERSION.SDK_INT >= 29) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
        else startForeground(1, n);
    }

    private void onImage(ImageReader r) {
        Image image = null;
        try {
            image = r.acquireLatestImage();
            if (image == null) return;
            long now = SystemClock.uptimeMillis();
            if (now - lastFrameMs < 1000 / HeadsetCapture.fps) return;   // throttle
            lastFrameMs = now;
            Image.Plane plane = image.getPlanes()[0];
            int w = image.getWidth(), h = image.getHeight();
            int rowPixels = plane.getRowStride() / plane.getPixelStride();   // rows can be padded
            if (bitmap == null || bitmap.getWidth() != rowPixels || bitmap.getHeight() != h)
                bitmap = Bitmap.createBitmap(rowPixels, h, Bitmap.Config.ARGB_8888);
            ByteBuffer buf = plane.getBuffer();
            buf.rewind();
            bitmap.copyPixelsFromBuffer(buf);
            Bitmap frame = rowPixels == w ? bitmap : Bitmap.createBitmap(bitmap, 0, 0, w, h);
            jpeg.reset();
            frame.compress(Bitmap.CompressFormat.JPEG, HeadsetCapture.quality, jpeg);
            if (frame != bitmap) frame.recycle();
            HeadsetCapture.publish(jpeg.toByteArray());
        } catch (Exception e) {
            HeadsetCapture.error = "frame: " + e.getMessage();
        } finally {
            if (image != null) image.close();
        }
    }

    @Override public void onDestroy() {
        if (display != null) display.release();
        if (reader != null) reader.close();
        if (projection != null) projection.stop();
        if (thread != null) thread.quitSafely();
        if (HeadsetCapture.status == HeadsetCapture.RUNNING) HeadsetCapture.status = HeadsetCapture.STOPPED;
        super.onDestroy();
    }
}
