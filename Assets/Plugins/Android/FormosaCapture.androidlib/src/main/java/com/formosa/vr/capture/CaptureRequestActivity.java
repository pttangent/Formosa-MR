package com.formosa.vr.capture;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.media.projection.MediaProjectionManager;
import android.os.Bundle;

/** Invisible activity that shows the system "start recording / casting?" consent and hands the grant to the service. */
public final class CaptureRequestActivity extends Activity {
    private static final int REQUEST = 7301;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        MediaProjectionManager mpm = (MediaProjectionManager) getSystemService(Context.MEDIA_PROJECTION_SERVICE);
        try {
            startActivityForResult(mpm.createScreenCaptureIntent(), REQUEST);
        } catch (Exception e) {
            HeadsetCapture.fail(HeadsetCapture.STOPPED, "consent_unavailable: " + e.getMessage());
            finish();
        }
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == REQUEST) {
            if (resultCode == RESULT_OK && data != null) {
                Intent svc = new Intent(this, CaptureService.class);
                svc.putExtra(CaptureService.EXTRA_RESULT_CODE, resultCode);
                svc.putExtra(CaptureService.EXTRA_DATA, data);
                startForegroundService(svc);
            } else {
                HeadsetCapture.fail(HeadsetCapture.DENIED, "denied");
            }
        }
        finish();
        overridePendingTransition(0, 0);
    }
}
