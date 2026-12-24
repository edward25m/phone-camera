package com.edward.phonecamera;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Matrix;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.provider.Settings;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.PopupMenu;
import android.widget.TextView;

public class MainActivity extends Activity {
    private ImageView view;
    private TextView hint, state, start, flip, dim;
    private View black;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private HandlerThread bg;
    private Handler draw;
    private CamService.Shot drawn;
    private boolean visible;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        FrameLayout root = new FrameLayout(this);
        LinearLayout col = Ui.vbox(this);
        col.setBackgroundColor(Ui.BG);
        col.setFitsSystemWindows(true);
        int p = Ui.dp(this, 14);

        FrameLayout box = new FrameLayout(this);
        box.setBackgroundColor(0xFF000000);
        view = new ImageView(this);
        view.setScaleType(ImageView.ScaleType.FIT_CENTER);
        view.setContentDescription("What the PC sees");
        hint = Ui.text(this, "", 16, Ui.MUTED);
        hint.setGravity(Gravity.CENTER); hint.setPadding(p * 2, 0, p * 2, 0);
        box.addView(view, new FrameLayout.LayoutParams(-1, -1));
        box.addView(hint, new FrameLayout.LayoutParams(-1, -1));
        LinearLayout.LayoutParams fill = Ui.lp(-1, 0); fill.weight = 1;
        col.addView(box, fill);

        state = Ui.text(this, "", 17, Ui.TEXT);
        state.setPadding(p, Ui.dp(this, 10), p, Ui.dp(this, 10));
        col.addView(state, Ui.lp(-1, -2));

        LinearLayout row = Ui.hbox(this);
        row.setPadding(p, 0, p, p);
        start = Ui.button(this, "Start", Ui.GOOD, 0xFF10201A, v -> toggle());
        flip = Ui.button(this, "Flip camera", Ui.CARD, Ui.TEXT, v -> { CamService s = CamService.now; if (s != null) s.switchCamera(); });
        dim = Ui.button(this, "Dim screen", Ui.CARD, Ui.TEXT, v -> dim(true));
        TextView more = Ui.button(this, "⋮", Ui.CARD, Ui.TEXT, this::menu);
        more.setContentDescription("More");
        float[] ws = {1.3f, 1.2f, 1.2f, 0.5f};
        TextView[] bs = {start, flip, dim, more};
        for (int i = 0; i < 4; i++) {
            LinearLayout.LayoutParams l = Ui.lp(0, -2); l.weight = ws[i]; if (i > 0) l.leftMargin = Ui.dp(this, 8);
            bs[i].setTextSize(14); row.addView(bs[i], l);
        }
        col.addView(row, Ui.lp(-1, -2));

        root.addView(col, new FrameLayout.LayoutParams(-1, -1));
        TextView bl = Ui.text(this, "Camera still on. Tap to light up the screen.", 14, 0xFF3A3A3A);
        bl.setGravity(Gravity.CENTER); bl.setBackgroundColor(0xFF000000); bl.setVisibility(View.GONE);
        bl.setOnClickListener(v -> dim(false));
        black = bl;
        root.addView(black, new FrameLayout.LayoutParams(-1, -1));
        setContentView(root);
        if (b == null) Updater.check(this, true);
    }

    @Override protected void onStart() {
        super.onStart();
        visible = true;
        bg = new HandlerThread("preview"); bg.start(); draw = new Handler(bg.getLooper());
        tick(); draw.post(this::preview);
    }
    @Override protected void onStop() { visible = false; ui.removeCallbacksAndMessages(null); bg.quitSafely(); super.onStop(); }

    private void tick() {
        if (!visible) return;
        CamService s = CamService.now;
        boolean on = s != null;
        String b = on ? "Stop" : "Start";
        if (!b.contentEquals(start.getText())) { start.setText(b); Ui.bg(start, on ? Ui.STOP : Ui.GOOD); }
        flip.setAlpha(on ? 1 : .4f); flip.setEnabled(on);
        dim.setAlpha(on ? 1 : .4f); dim.setEnabled(on);
        String t; int c = Ui.TEXT, k = on ? s.link.state : -1;
        if (!on) t = "Camera is off";
        else if (CamService.problem != null) { t = CamService.problem; c = Ui.WARN; }
        else if (k == Link.ON) { t = "Connected to " + s.link.pcName + (s.link.inUse ? "\nA program on the PC is using the camera" : "\nReady. Choose \"Phone Camera\" on the PC"); c = Ui.GOOD; }
        else if (k == Link.ASKING) { t = "Click Yes on the PC"; c = Ui.WARN; }
        else if (k == Link.REFUSED) { t = "The PC said No. Trying again…"; c = Ui.WARN; }
        else if (k == Link.BUSY) { t = "Another phone is connected to the PC"; c = Ui.WARN; }
        else { t = "Looking for your PC…\nOpen Phone Camera on the PC, on the same Wi-Fi or USB tethering"; c = Ui.WARN; }
        if (!t.contentEquals(state.getText())) state.setText(t);
        state.setTextColor(c);
        if (!on && view.getDrawable() != null) { view.setImageDrawable(null); drawn = null; }
        String h = on ? (CamService.shot == null ? "Opening the camera…" : "") : "Tap Start to use this phone as your PC's camera";
        if (!h.contentEquals(hint.getText())) hint.setText(h);
        ui.postDelayed(this::tick, 300);
    }

    private void preview() {
        if (!visible) return;
        long t0 = System.currentTimeMillis();
        CamService.Shot s = CamService.shot;
        if (s != null && s != drawn && black.getVisibility() != View.VISIBLE) {
            BitmapFactory.Options o = new BitmapFactory.Options(); o.inSampleSize = 2;
            Bitmap m = BitmapFactory.decodeByteArray(s.jpeg, 0, s.jpeg.length, o);
            if (m != null && s.turns != 0) {
                Matrix r = new Matrix(); r.postRotate(s.turns * 90);
                m = Bitmap.createBitmap(m, 0, 0, m.getWidth(), m.getHeight(), r, true);
            }
            final Bitmap f = m;
            if (f != null) ui.post(() -> { if (CamService.running()) { view.setImageBitmap(f); drawn = s; } });
        }
        draw.postDelayed(this::preview, Math.max(10, 66 - (System.currentTimeMillis() - t0)));
    }

    private void toggle() {
        if (CamService.running()) { stopService(new Intent(this, CamService.class)); return; }
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
            requestPermissions(Build.VERSION.SDK_INT >= 33
                    ? new String[]{Manifest.permission.CAMERA, Manifest.permission.POST_NOTIFICATIONS} : new String[]{Manifest.permission.CAMERA}, 1);
            return;
        }
        startForegroundService(new Intent(this, CamService.class));
    }

    @Override public void onRequestPermissionsResult(int q, String[] p, int[] r) {
        if (r.length == 0) return;
        if (r[0] == PackageManager.PERMISSION_GRANTED) { toggle(); return; }
        new AlertDialog.Builder(this).setTitle("Camera permission needed")
                .setMessage("Allow the camera for Phone Camera in Settings, then tap Start again.")
                .setPositiveButton("Open settings", (d, w) -> startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))))
                .setNegativeButton("Cancel", null).show();
    }

    private void dim(boolean on) {
        black.setVisibility(on ? View.VISIBLE : View.GONE);
        WindowManager.LayoutParams a = getWindow().getAttributes();
        a.screenBrightness = on ? 0.01f : WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE;
        getWindow().setAttributes(a);
        getWindow().getDecorView().setSystemUiVisibility(on ? View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY : 0);
    }

    private void menu(View v) {
        PopupMenu m = new PopupMenu(this, v);
        m.getMenu().add("Type PC address").setOnMenuItemClickListener(i -> { address(); return true; });
        m.getMenu().add("Update this app (" + Updater.currentVersion(this) + ")").setOnMenuItemClickListener(i -> { Updater.check(this, false); return true; });
        m.show();
    }

    private void address() {
        EditText e = new EditText(this);
        e.setInputType(InputType.TYPE_CLASS_PHONE); e.setSingleLine(true); e.setHint("192.168.1.20");
        e.setText(Link.prefs(this).getString("manual", ""));
        FrameLayout f = new FrameLayout(this); int p = Ui.dp(this, 22); f.setPadding(p, 0, p, 0); f.addView(e);
        new AlertDialog.Builder(this).setTitle("PC address")
                .setMessage("Only needed if the PC isn't found by itself. The address is shown in the PC program. Leave empty to search automatically.")
                .setView(f)
                .setPositiveButton("Save", (d, w) -> {
                    Link.prefs(this).edit().putString("manual", e.getText().toString().trim()).apply();
                    CamService s = CamService.now; if (s != null) s.link.reset();
                })
                .setNegativeButton("Cancel", null).show();
    }
}
