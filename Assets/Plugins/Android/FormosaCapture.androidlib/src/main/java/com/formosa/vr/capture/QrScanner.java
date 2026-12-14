package com.formosa.vr.capture;

import android.app.Activity;
import android.content.Context;
import android.graphics.ImageFormat;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.media.Image;
import android.media.ImageReader;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.SystemClock;
import android.util.Log;
import android.util.Size;
import android.hardware.camera2.params.StreamConfigurationMap;
import com.google.zxing.BarcodeFormat;
import com.google.zxing.BinaryBitmap;
import com.google.zxing.DecodeHintType;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.Result;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.nio.ByteBuffer;
import java.util.Collections;
import java.util.EnumMap;
import java.util.Map;

/**
 * Scans a QR code with a Quest 3 passthrough camera (Camera2; needs horizonos.permission.HEADSET_CAMERA, granted from
 * Unity before start()). Frames are decoded at most every 150 ms on a background thread; Unity polls result().
 * Status: 0 idle, 1 scanning, 2 found, 3 no camera / permission, 4 error.
 */
public final class QrScanner {
    static volatile int status = 0;
    static volatile String result = "";
    static volatile String error = "";
    static volatile int frames = 0, attempts = 0;
    private static final String TAG = "FormosaQr";

    private static CameraDevice camera;
    private static CameraCaptureSession session;
    private static ImageReader reader;
    private static HandlerThread thread;
    private static long lastDecode;
    private static final QRCodeReader qr = new QRCodeReader();
    private static final Map<DecodeHintType, Object> hints = new EnumMap<>(DecodeHintType.class);
    static {
        hints.put(DecodeHintType.TRY_HARDER, Boolean.TRUE);
        hints.put(DecodeHintType.POSSIBLE_FORMATS, Collections.singletonList(BarcodeFormat.QR_CODE));
    }

    private QrScanner() {}

    public static int status() { return status; }
    public static String result() { return result; }
    public static String error() { return error; }
    public static int frames() { return frames; }

    /** Picks a passthrough camera: Meta tags them with com.meta.extra_metadata.camera_source == 0; falls back to any. */
    static String pickCamera(CameraManager cm) throws CameraAccessException {
        String fallback = null;
        for (String id : cm.getCameraIdList()) {
            CameraCharacteristics c = cm.getCameraCharacteristics(id);
            if (fallback == null) fallback = id;
            for (CameraCharacteristics.Key<?> k : c.getKeys()) {
                if ("com.meta.extra_metadata.camera_source".equals(k.getName())) {
                    Object v = c.get(k);
                    // Horizon OS reports the tag as a byte array: {0} = passthrough (front RGB) camera.
                    int source = v instanceof byte[] && ((byte[]) v).length > 0 ? ((byte[]) v)[0]
                        : v instanceof Byte ? (Byte) v : v instanceof Integer ? (Integer) v : -1;
                    Log.i(TAG, "camera " + id + " source=" + source);
                    if (source == 0) return id;
                }
            }
        }
        return fallback;
    }

    public static synchronized void start(Activity activity) {
        if (status == 1) return;
        stop();
        result = ""; error = ""; status = 1; frames = 0; attempts = 0;
        try {
            CameraManager cm = (CameraManager) activity.getSystemService(Context.CAMERA_SERVICE);
            String id = pickCamera(cm);
            if (id == null) { status = 3; error = "no_camera"; Log.w(TAG, "no camera"); return; }
            StreamConfigurationMap map = cm.getCameraCharacteristics(id).get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
            Size size = new Size(1280, 960);
            if (map != null) {
                Size best = null;
                for (Size s : map.getOutputSizes(ImageFormat.YUV_420_888))
                    if (s.getWidth() <= 1280 && (best == null || s.getWidth() * s.getHeight() > best.getWidth() * best.getHeight())) best = s;
                if (best != null) size = best;
            }
            Log.i(TAG, "open camera " + id + " " + size);
            thread = new HandlerThread("FormosaQr"); thread.start();
            Handler h = new Handler(thread.getLooper());
            reader = ImageReader.newInstance(size.getWidth(), size.getHeight(), ImageFormat.YUV_420_888, 2);
            reader.setOnImageAvailableListener(QrScanner::onImage, h);
            cm.openCamera(id, new CameraDevice.StateCallback() {
                @Override public void onOpened(CameraDevice d) {
                    camera = d;
                    try {
                        final CaptureRequest.Builder req = d.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
                        req.addTarget(reader.getSurface());
                        d.createCaptureSession(Collections.singletonList(reader.getSurface()), new CameraCaptureSession.StateCallback() {
                            @Override public void onConfigured(CameraCaptureSession s) {
                                session = s;
                                try { s.setRepeatingRequest(req.build(), null, h); } catch (Exception e) { fail(e); }
                            }
                            @Override public void onConfigureFailed(CameraCaptureSession s) { status = 4; error = "configure_failed"; }
                        }, h);
                    } catch (Exception e) { fail(e); }
                }
                @Override public void onDisconnected(CameraDevice d) { d.close(); if (status == 1) { status = 4; error = "disconnected"; } }
                @Override public void onError(CameraDevice d, int code) { d.close(); status = 4; error = "camera_error_" + code; Log.w(TAG, error); }
            }, h);
        } catch (SecurityException e) {
            status = 3; error = "permission";
        } catch (Exception e) { fail(e); }
    }

    private static void fail(Exception e) { status = 4; error = String.valueOf(e.getMessage()); Log.e(TAG, "scanner failed", e); }

    private static void onImage(ImageReader r) {
        Image img = null;
        try {
            img = r.acquireLatestImage();
            if (img == null || status != 1) return;
            frames++;
            long now = SystemClock.uptimeMillis();
            if (now - lastDecode < 150) return;
            lastDecode = now;
            if (++attempts % 20 == 1) Log.i(TAG, "frames=" + frames + " attempts=" + attempts + " " + img.getWidth() + "x" + img.getHeight());
            Image.Plane y = img.getPlanes()[0];
            int w = img.getWidth(), h = img.getHeight(), stride = y.getRowStride();
            ByteBuffer buf = y.getBuffer();
            byte[] data = new byte[stride * h];
            buf.get(data, 0, Math.min(data.length, buf.remaining()));
            PlanarYUVLuminanceSource src = new PlanarYUVLuminanceSource(data, stride, h, 0, 0, w, h, false);
            try {
                Result res = qr.decode(new BinaryBitmap(new HybridBinarizer(src)), hints);
                result = res.getText(); status = 2;
            } catch (Exception notFound) {
                // no QR in this frame; also try the inverted image (dark-mode pages)
                try {
                    Result res = qr.decode(new BinaryBitmap(new HybridBinarizer(src.invert())), hints);
                    result = res.getText(); status = 2;
                } catch (Exception ignored) {
                    // a small code far away: the central half, where the user frames it
                    try {
                        PlanarYUVLuminanceSource mid = new PlanarYUVLuminanceSource(data, stride, h, w / 4, h / 4, w / 2, h / 2, false);
                        Result res = qr.decode(new BinaryBitmap(new HybridBinarizer(mid)), hints);
                        result = res.getText(); status = 2;
                    } catch (Exception none) { }
                }
            } finally { qr.reset(); }
            if (status == 2) Log.i(TAG, "decoded after " + attempts + " attempts");
        } catch (Exception e) {
            error = "frame: " + e.getMessage();
        } finally {
            if (img != null) img.close();
            if (status == 2) new Thread(QrScanner::stop).start();
        }
    }

    public static synchronized void stop() {
        try { if (session != null) session.close(); } catch (Exception ignored) { }
        try { if (camera != null) camera.close(); } catch (Exception ignored) { }
        try { if (reader != null) reader.close(); } catch (Exception ignored) { }
        if (thread != null) thread.quitSafely();
        session = null; camera = null; reader = null; thread = null;
        if (status == 1) status = 0;
    }
}
