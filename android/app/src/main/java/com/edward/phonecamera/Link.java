package com.edward.phonecamera;

import android.content.Context;
import android.content.SharedPreferences;
import android.os.Build;
import android.provider.Settings;

import java.io.DataOutputStream;
import java.io.InputStream;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.security.SecureRandom;

/** Keeps the connection to the PC alive, sends only the newest picture, and reconnects by itself. */
final class Link extends Thread {
    static final int SEARCHING = 0, ASKING = 1, ON = 2, REFUSED = 3, BUSY = 4;

    private final Context c;
    private final SharedPreferences sp;
    private final Object l = new Object();
    private byte[] frame; private int turns;
    private volatile boolean stop;
    private volatile Socket sock;
    volatile int state = SEARCHING;
    volatile boolean inUse;
    volatile String pcName = "";
    volatile int quality = 80;

    Link(Context c) { super("link"); this.c = c; sp = prefs(c); }

    static SharedPreferences prefs(Context c) { return c.getSharedPreferences("phonecamera", Context.MODE_PRIVATE); }

    static synchronized String id(Context c) {
        String s = prefs(c).getString("id", null);
        if (s == null) {
            byte[] b = new byte[16]; new SecureRandom().nextBytes(b);
            StringBuilder sb = new StringBuilder(); for (byte x : b) sb.append(String.format("%02x", x));
            s = sb.toString(); prefs(c).edit().putString("id", s).apply();
        }
        return s;
    }

    void offer(byte[] jpeg, int quarterTurns) { synchronized (l) { frame = jpeg; turns = quarterTurns; l.notifyAll(); } }
    void end() { stop = true; reset(); interrupt(); }
    /** Drops the current connection so it searches again straight away. */
    void reset() { Socket s = sock; if (s != null) try { s.close(); } catch (Exception ignored) {} }

    @Override public void run() {
        while (!stop) {
            Socket s = null;
            try {
                String manual = sp.getString("manual", ""), last = sp.getString("ip", ""), name = sp.getString("pc", null);
                if (!manual.isEmpty()) { s = Finder.connect(c, manual, 1500); if (s != null) name = manual; }
                if (s == null && !last.isEmpty() && !last.equals(manual)) s = Finder.connect(c, last, 900);
                if (s == null) {
                    Finder.Pc p = Finder.find(c, name);
                    if (p != null) { s = Finder.connect(c, p.ip, 2500); name = p.name; }
                }
                if (s != null && !stop) { sock = s; talk(s, name == null ? "the PC" : name); }
            } catch (Exception ignored) {
            } finally {
                sock = null; inUse = false;
                if (s != null) try { s.close(); } catch (Exception ignored) {}
            }
            if (stop) break;
            boolean said = state == REFUSED || state == BUSY;
            if (!said) state = SEARCHING;
            try { sleep(said ? 4000 : 500); } catch (InterruptedException ignored) {}
        }
    }

    private static void str(DataOutputStream o, String s, int max) throws Exception {
        byte[] b = s.getBytes("UTF-8");
        if (b.length > max) b = java.util.Arrays.copyOf(b, max);
        o.writeByte(b.length); o.write(b);
    }

    private void talk(Socket s, String name) throws Exception {
        s.setSoTimeout(5000);
        DataOutputStream o = new DataOutputStream(s.getOutputStream());
        java.io.ByteArrayOutputStream hello = new java.io.ByteArrayOutputStream();
        DataOutputStream h = new DataOutputStream(hello);
        h.write(new byte[]{'P', 'H', 'C', 'M', 1});
        str(h, id(c), 64);
        String me = Settings.Global.getString(c.getContentResolver(), "device_name");
        str(h, me == null || me.isEmpty() ? Build.MODEL : me, 60);
        o.write(hello.toByteArray());

        InputStream in = s.getInputStream();
        int r = in.read();
        if (r == 'W') { pcName = name; state = ASKING; s.setSoTimeout(120000); r = in.read(); s.setSoTimeout(5000); }
        if (r == 'N') { state = REFUSED; return; }
        if (r == 'B') { state = BUSY; return; }
        if (r != 'Y') return;
        pcName = name;
        sp.edit().putString("ip", s.getInetAddress().getHostAddress()).putString("pc", name).apply();
        state = ON;

        Thread reader = new Thread(() -> {
            try { int x; while ((x = in.read()) >= 0) inUse = x == 'C'; }
            catch (Exception ignored) {}
            try { s.close(); } catch (Exception ignored) {}
            synchronized (l) { l.notifyAll(); }
        }, "link-read");
        reader.start();

        byte[] none = new byte[0];
        synchronized (l) { frame = null; }
        while (!stop && !s.isClosed()) {
            byte[] f; int t;
            synchronized (l) {
                if (frame == null) l.wait(1000);
                f = frame; t = turns; frame = null;
            }
            boolean pic = f != null;
            if (!pic) f = none;
            byte[] p = new byte[8 + f.length];
            p[0] = (byte) (f.length >> 24); p[1] = (byte) (f.length >> 16); p[2] = (byte) (f.length >> 8); p[3] = (byte) f.length;
            p[4] = (byte) (pic ? 1 : 2); p[5] = (byte) t;
            System.arraycopy(f, 0, p, 8, f.length);
            long t0 = System.nanoTime();
            o.write(p);
            if (pic) { // slower network -> smaller pictures, so the video stays smooth
                long ms = (System.nanoTime() - t0) / 1000000;
                if (ms > 34) quality = Math.max(35, quality - 6);
                else if (ms < 14 && quality < 85) quality++;
            }
        }
    }
}
