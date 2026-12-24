package com.edward.phonecamera;

import android.annotation.SuppressLint;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.graphics.ImageFormat;
import android.graphics.Rect;
import android.graphics.YuvImage;
import android.net.wifi.WifiManager;
import android.os.Build;
import android.os.PowerManager;
import android.util.Log;
import android.util.Size;
import android.view.OrientationEventListener;
import android.view.Surface;

import androidx.annotation.NonNull;
import androidx.camera.core.CameraSelector;
import androidx.camera.core.ImageAnalysis;
import androidx.camera.core.ImageProxy;
import androidx.camera.core.resolutionselector.AspectRatioStrategy;
import androidx.camera.core.resolutionselector.ResolutionSelector;
import androidx.camera.core.resolutionselector.ResolutionStrategy;
import androidx.camera.lifecycle.ProcessCameraProvider;
import androidx.lifecycle.LifecycleService;

import com.google.common.util.concurrent.ListenableFuture;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** Runs the camera. Keeps going with the screen off or while another app is open. */
public class CamService extends LifecycleService {
    static final String STOP = "stop";
    static volatile CamService now;

    /** The latest picture exactly as the PC gets it, for the on-screen preview. */
    static final class Shot { byte[] jpeg; int turns; }
    static volatile Shot shot;
    static volatile String problem;

    Link link;
    private ExecutorService work;
    private ProcessCameraProvider provider;
    private ImageAnalysis analysis;
    private OrientationEventListener tilt;
    private PowerManager.WakeLock wake;
    private WifiManager.WifiLock wifi;
    private byte[] nv21, uRow, vRow;

    static boolean running() { return now != null; }

    @SuppressLint("WakelockTimeout")
    @Override public void onCreate() {
        super.onCreate();
        now = this; shot = null; problem = null;
        notifyRunning();
        wake = ((PowerManager) getSystemService(POWER_SERVICE)).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "PhoneCamera:run");
        wake.acquire();
        wifi = ((WifiManager) getApplicationContext().getSystemService(WIFI_SERVICE)).createWifiLock(
                Build.VERSION.SDK_INT >= 29 ? WifiManager.WIFI_MODE_FULL_LOW_LATENCY : WifiManager.WIFI_MODE_FULL_HIGH_PERF, "PhoneCamera:wifi");
        wifi.acquire();
        work = Executors.newSingleThreadExecutor();
        link = new Link(getApplicationContext());
        link.start();
        tilt = new OrientationEventListener(this) {
            @Override public void onOrientationChanged(int d) {
                if (d == ORIENTATION_UNKNOWN || analysis == null) return; // lying flat: keep the last direction
                int near = Math.round(d / 90f) * 90;
                if (Math.abs(d - near) > 30) return;                      // in between: don't flip back and forth
                int r = near == 90 ? Surface.ROTATION_270 : near == 180 ? Surface.ROTATION_180 : near == 270 ? Surface.ROTATION_90 : Surface.ROTATION_0;
                if (analysis.getTargetRotation() != r) analysis.setTargetRotation(r);
            }
        };
        if (tilt.canDetectOrientation()) tilt.enable();
        openCamera();
    }

    @Override public int onStartCommand(Intent i, int flags, int id) {
        super.onStartCommand(i, flags, id);
        if (i != null && STOP.equals(i.getAction())) stopSelf();
        return START_NOT_STICKY;
    }

    void openCamera() {
        ListenableFuture<ProcessCameraProvider> f = ProcessCameraProvider.getInstance(this);
        f.addListener(() -> {
            if (now != this) return;
            try {
                provider = f.get();
                boolean front = Link.prefs(this).getBoolean("front", true);
                CameraSelector want = front ? CameraSelector.DEFAULT_FRONT_CAMERA : CameraSelector.DEFAULT_BACK_CAMERA;
                if (!provider.hasCamera(want)) want = front ? CameraSelector.DEFAULT_BACK_CAMERA : CameraSelector.DEFAULT_FRONT_CAMERA;
                int rot = analysis != null ? analysis.getTargetRotation() : Surface.ROTATION_0;
                provider.unbindAll();
                analysis = new ImageAnalysis.Builder()
                        .setResolutionSelector(new ResolutionSelector.Builder()
                                .setAspectRatioStrategy(AspectRatioStrategy.RATIO_16_9_FALLBACK_AUTO_STRATEGY)
                                .setResolutionStrategy(new ResolutionStrategy(new Size(1280, 720), ResolutionStrategy.FALLBACK_RULE_CLOSEST_LOWER_THEN_HIGHER))
                                .build())
                        .setTargetRotation(rot)
                        .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST)
                        .build();
                analysis.setAnalyzer(work, this::picture);
                provider.bindToLifecycle(this, want, analysis);
                problem = null;
            } catch (Exception e) {
                Log.e("PhoneCamera", "camera", e);
                problem = "The camera couldn't open. Close other camera apps, then tap Stop and Start.";
            }
        }, getMainExecutor());
    }

    void switchCamera() {
        boolean front = Link.prefs(this).getBoolean("front", true);
        Link.prefs(this).edit().putBoolean("front", !front).apply();
        openCamera();
    }

    private void picture(@NonNull ImageProxy im) {
        try {
            int w = im.getWidth(), h = im.getHeight();
            toNv21(im, w, h);
            ByteArrayOutputStream out = new ByteArrayOutputStream(160 * 1024);
            new YuvImage(nv21, ImageFormat.NV21, w, h, null).compressToJpeg(new Rect(0, 0, w, h), link.quality, out);
            Shot s = new Shot();
            s.jpeg = out.toByteArray();
            s.turns = im.getImageInfo().getRotationDegrees() / 90;
            shot = s;
            link.offer(s.jpeg, s.turns);
        } catch (Exception e) {
            Log.e("PhoneCamera", "picture", e);
        } finally { im.close(); }
    }

    private void toNv21(ImageProxy im, int w, int h) {
        int need = w * h + 2 * ((w + 1) / 2) * ((h + 1) / 2);
        if (nv21 == null || nv21.length != need) nv21 = new byte[need];
        ImageProxy.PlaneProxy yp = im.getPlanes()[0], up = im.getPlanes()[1], vp = im.getPlanes()[2];
        ByteBuffer y = yp.getBuffer(), u = up.getBuffer(), v = vp.getBuffer();
        int ys = yp.getRowStride();
        for (int r = 0; r < h; r++) { y.position(r * ys); y.get(nv21, r * w, w); }
        int cw = w / 2, ch = h / 2, us = up.getRowStride(), upx = up.getPixelStride(), vs = vp.getRowStride(), vpx = vp.getPixelStride();
        int ul = (cw - 1) * upx + 1, vl = (cw - 1) * vpx + 1;
        if (uRow == null || uRow.length < ul) uRow = new byte[ul];
        if (vRow == null || vRow.length < vl) vRow = new byte[vl];
        int o = w * h;
        for (int r = 0; r < ch; r++) {
            u.position(r * us); u.get(uRow, 0, ul);
            v.position(r * vs); v.get(vRow, 0, vl);
            for (int x = 0, a = 0, b = 0; x < cw; x++, a += upx, b += vpx) { nv21[o++] = vRow[b]; nv21[o++] = uRow[a]; }
        }
    }

    private void notifyRunning() {
        NotificationManager nm = (NotificationManager) getSystemService(NOTIFICATION_SERVICE);
        nm.createNotificationChannel(new NotificationChannel("run", "Camera running", NotificationManager.IMPORTANCE_LOW));
        PendingIntent open = PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE);
        PendingIntent stop = PendingIntent.getService(this, 1, new Intent(this, CamService.class).setAction(STOP), PendingIntent.FLAG_IMMUTABLE);
        Notification n = new Notification.Builder(this, "run")
                .setSmallIcon(android.R.drawable.ic_menu_camera)
                .setContentTitle("Phone Camera is on")
                .setContentText("Your PC can see this phone's camera.")
                .setContentIntent(open).setOngoing(true)
                .addAction(new Notification.Action.Builder(null, "Stop", stop).build())
                .build();
        if (Build.VERSION.SDK_INT >= 30) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA);
        else startForeground(1, n);
    }

    @Override public void onDestroy() {
        now = null; shot = null;
        tilt.disable();
        link.end();
        if (provider != null) provider.unbindAll();
        work.shutdown();
        if (wifi.isHeld()) wifi.release();
        if (wake.isHeld()) wake.release();
        super.onDestroy();
    }
}
