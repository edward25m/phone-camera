package com.edward.phonecamera;

import android.content.Context;
import android.graphics.drawable.GradientDrawable;
import android.view.Gravity;
import android.view.View;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

final class Ui {
    static final int BG = 0xFF1C1F22, CARD = 0xFF33383D, TEXT = 0xFFFFFFFF, MUTED = 0xFFAAB0B4, GOOD = 0xFF6FCF97, WARN = 0xFFF2C96B, STOP = 0xFFE58A7B;
    private Ui() {}

    static int dp(Context c, float v) { return Math.round(v * c.getResources().getDisplayMetrics().density); }
    static LinearLayout vbox(Context c) { LinearLayout l = new LinearLayout(c); l.setOrientation(LinearLayout.VERTICAL); return l; }
    static LinearLayout hbox(Context c) { return new LinearLayout(c); }
    static LinearLayout.LayoutParams lp(int w, int h) { return new LinearLayout.LayoutParams(w, h); }
    static TextView text(Context c, String s, float sp, int color) {
        TextView t = new TextView(c); t.setText(s); t.setTextSize(sp); t.setTextColor(color); return t;
    }
    static void bg(View v, int color) {
        GradientDrawable d = new GradientDrawable(); d.setColor(color); d.setCornerRadius(dp(v.getContext(), 14)); v.setBackground(d);
    }
    static TextView button(Context c, String s, int bg, int fg, View.OnClickListener l) {
        TextView t = text(c, s, 15, fg);
        t.setGravity(Gravity.CENTER); t.setMinHeight(dp(c, 50)); t.setPadding(dp(c, 8), 0, dp(c, 8), 0);
        t.setClickable(true); t.setFocusable(true); bg(t, bg); t.setOnClickListener(l);
        return t;
    }
    static void toast(Context c, String s) { Toast.makeText(c, s, Toast.LENGTH_LONG).show(); }
    static String size(long b) { return String.format(java.util.Locale.US, "%.1f MB", b / 1048576.0); }
}
