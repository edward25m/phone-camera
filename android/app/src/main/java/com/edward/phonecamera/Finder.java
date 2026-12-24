package com.edward.phonecamera;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;

import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.net.Socket;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** Finds the PC on Wi-Fi, the phone's hotspot or USB tethering, and connects to it. */
final class Finder {
    static final int TCP = 47920, UDP = 47921;
    static final class Pc { String ip, name; }
    private Finder() {}

    /** Wi-Fi networks, so the PC is still reached when Android prefers mobile data (Wi-Fi without internet). */
    @SuppressWarnings("deprecation")
    private static List<Network> wifi(Context c) {
        List<Network> r = new ArrayList<>();
        ConnectivityManager cm = (ConnectivityManager) c.getSystemService(Context.CONNECTIVITY_SERVICE);
        for (Network n : cm.getAllNetworks()) {
            NetworkCapabilities k = cm.getNetworkCapabilities(n);
            if (k != null && !k.hasTransport(NetworkCapabilities.TRANSPORT_VPN)
                    && (k.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) || k.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET))) r.add(n);
        }
        return r;
    }

    static Socket connect(Context c, String ip, int timeoutMs) {
        List<Network> ways = new ArrayList<>(wifi(c));
        ways.add(null); // the normal route: covers the hotspot and USB tethering
        for (Network n : ways) {
            Socket s = new Socket();
            try {
                s.setSendBufferSize(96 * 1024); // small, so pictures never queue up and lag behind
                if (n != null) n.bindSocket(s);
                s.connect(new InetSocketAddress(ip, TCP), timeoutMs);
                s.setTcpNoDelay(true);
                return s;
            } catch (Exception e) { try { s.close(); } catch (Exception ignored) {} }
        }
        return null;
    }

    /** Asks every network "is a PC there?" for about a second. Prefers the PC used last time. */
    static Pc find(Context c, String lastName) {
        List<DatagramSocket> socks = new ArrayList<>();
        Pc first = null;
        try {
            List<Network> ways = new ArrayList<>(wifi(c));
            ways.add(null);
            for (Network n : ways) {
                try {
                    DatagramSocket s = new DatagramSocket();
                    s.setBroadcast(true);
                    if (n != null) n.bindSocket(s);
                    s.setSoTimeout(60);
                    socks.add(s);
                } catch (Exception ignored) {}
            }
            List<InetAddress> to = new ArrayList<>();
            try {
                for (NetworkInterface i : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                    if (!i.isUp() || i.isLoopback() || i.isPointToPoint()) continue;
                    for (InterfaceAddress a : i.getInterfaceAddresses()) if (a.getBroadcast() != null) to.add(a.getBroadcast());
                }
            } catch (Exception ignored) {}
            byte[] q = "PHCAM?1".getBytes();
            for (int round = 0; round < 4; round++) {
                for (DatagramSocket s : socks) for (InetAddress a : to)
                    try { s.send(new DatagramPacket(q, q.length, a, UDP)); } catch (Exception ignored) {}
                long until = System.currentTimeMillis() + 260;
                while (System.currentTimeMillis() < until) for (DatagramSocket s : socks) {
                    try {
                        DatagramPacket p = new DatagramPacket(new byte[256], 256);
                        s.receive(p);
                        String[] f = new String(p.getData(), 0, p.getLength(), "UTF-8").split("\\|", 3);
                        if (f.length < 3 || !f[0].equals("PHCAM!1")) continue;
                        Pc pc = new Pc(); pc.ip = p.getAddress().getHostAddress(); pc.name = f[2];
                        if (pc.name.equals(lastName)) return pc;
                        if (first == null) first = pc;
                    } catch (Exception ignored) {}
                }
                if (first != null && (lastName == null || round >= 2)) return first;
            }
        } finally { for (DatagramSocket s : socks) s.close(); }
        return first;
    }
}
