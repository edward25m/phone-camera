using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PhoneCamera
{
    /// Phone -> PC:  "PHCM" ver idLen id nameLen name, then repeated: len(4, big endian) type turns 0 0 payload
    ///               type 1 = JPEG, 2 = still here
    /// PC -> phone:  W = waiting for the click on the PC, Y = welcome, N = refused, B = another phone is in use,
    ///               then once a second C (a program is using the camera) or D (not in use)
    sealed class Server
    {
        public const int TcpPort = 47920, UdpPort = 47921;
        const int MaxFrame = 6 * 1024 * 1024;

        readonly VirtualCam cam;
        readonly Func<string, bool> ask;
        readonly object l = new object();
        TcpClient current;
        string currentId;
        int asking;
        public volatile string PhoneName;
        public volatile string Error;

        public Server(VirtualCam cam, Func<string, bool> ask) { this.cam = cam; this.ask = ask; }

        public void Start()
        {
            new Thread(Accept) { IsBackground = true, Name = "accept" }.Start();
            new Thread(Discover) { IsBackground = true, Name = "discover" }.Start();
        }

        void Accept()
        {
            while (true)
            {
                TcpListener srv = null;
                try
                {
                    srv = new TcpListener(IPAddress.Any, TcpPort);
                    srv.Start();
                    Error = null;
                    while (true)
                    {
                        var c = srv.AcceptTcpClient();
                        new Thread(() => Handle(c)) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "phone" }.Start();
                    }
                }
                catch (Exception ex)
                {
                    Error = "The connection port is busy. Restart this PC if this stays here.";
                    Program.Log("accept: " + ex.Message);
                    try { srv?.Stop(); } catch { }
                    Thread.Sleep(2000);
                }
            }
        }

        void Discover()
        {
            while (true)
            {
                try
                {
                    using (var u = new UdpClient(new IPEndPoint(IPAddress.Any, UdpPort)))
                    {
                        u.Client.IOControl(unchecked((int)0x9800000C), new byte[4], null); // ignore "port unreachable" resets
                        byte[] reply = Encoding.UTF8.GetBytes("PHCAM!1|" + TcpPort + "|" + Environment.MachineName);
                        while (true)
                        {
                            var from = new IPEndPoint(IPAddress.Any, 0);
                            var d = u.Receive(ref from);
                            if (Encoding.ASCII.GetString(d) == "PHCAM?1") u.Send(reply, reply.Length, from);
                        }
                    }
                }
                catch (Exception ex) { Program.Log("discover: " + ex.Message); Thread.Sleep(2000); }
            }
        }

        static void Fill(Stream s, byte[] b, int n)
        {
            for (int got = 0; got < n;)
            {
                int r = s.Read(b, got, n - got);
                if (r <= 0) throw new EndOfStreamException();
                got += r;
            }
        }
        static string Str(Stream s, int max)
        {
            var one = new byte[1]; Fill(s, one, 1);
            if (one[0] == 0 || one[0] > max) throw new IOException("bad greeting");
            var b = new byte[one[0]]; Fill(s, b, b.Length);
            var sb = new StringBuilder();
            foreach (char c in Encoding.UTF8.GetString(b)) if (!char.IsControl(c)) sb.Append(c);
            return sb.ToString();
        }

        void Handle(TcpClient c)
        {
            string name = null; bool mine = false;
            try
            {
                c.NoDelay = true;
                c.ReceiveBufferSize = 256 * 1024;
                c.ReceiveTimeout = 5000; c.SendTimeout = 5000;
                var s = c.GetStream();
                var h = new byte[8];
                Fill(s, h, 5);
                if (h[0] != 'P' || h[1] != 'H' || h[2] != 'C' || h[3] != 'M' || h[4] != 1) return;
                string id = Str(s, 64);
                name = Str(s, 80);
                if (id.Length < 16) return;

                bool busy;
                lock (l) busy = current != null && currentId != id;
                if (busy) { s.WriteByte((byte)'B'); return; } // never interrupts the phone already in use, not even with a question

                if (!Phones.Allowed(id))
                {
                    if (Interlocked.CompareExchange(ref asking, 1, 0) != 0) { s.WriteByte((byte)'B'); return; }
                    bool yes;
                    try { s.WriteByte((byte)'W'); yes = ask(name); if (yes) Phones.Allow(id, name); }
                    finally { asking = 0; }
                    if (!yes) { s.WriteByte((byte)'N'); return; }
                }
                TcpClient old;
                lock (l)
                {
                    if (current != null && currentId != id) { s.WriteByte((byte)'B'); return; }
                    old = current; current = c; currentId = id; mine = true;
                }
                try { old?.Close(); } catch { }
                s.WriteByte((byte)'Y');
                PhoneName = name;
                Program.Log("connected: " + name + " " + c.Client.RemoteEndPoint);

                new Thread(() =>
                {
                    try { while (Is(c)) { s.WriteByte((byte)(cam.InUse ? 'C' : 'D')); Thread.Sleep(1000); } } catch { }
                }) { IsBackground = true, Name = "status" }.Start();

                var buf = new byte[512 * 1024];
                int bad = 0;
                while (true)
                {
                    Fill(s, h, 8);
                    int n = (h[0] << 24) | (h[1] << 16) | (h[2] << 8) | h[3];
                    if (n < 0 || n > MaxFrame) throw new IOException("bad frame size");
                    if (n > buf.Length) buf = new byte[n + n / 2];
                    if (n > 0) Fill(s, buf, n);
                    if (h[4] != 1 || !Is(c)) continue;
                    try { cam.Show(buf, 0, n, h[5]); bad = 0; }
                    catch (Exception ex) { if (++bad == 1) Program.Log("picture: " + ex.Message); if (bad > 30) throw; }
                }
            }
            catch (Exception ex) { if (name != null) Program.Log("disconnected: " + name + ": " + ex.Message); }
            finally
            {
                try { c.Close(); } catch { }
                if (mine) lock (l) if (current == c) { current = null; currentId = null; PhoneName = null; }
            }
        }
        bool Is(TcpClient c) { lock (l) return current == c; }

        public void Drop() { lock (l) try { current?.Close(); } catch { } }

        public static List<string> Addresses()
        {
            var r = new List<string>();
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var p = n.GetIPProperties();
                    if (p.GatewayAddresses.Count == 0) continue;
                    foreach (var a in p.UnicastAddresses) if (a.Address.AddressFamily == AddressFamily.InterNetwork) r.Add(a.Address.ToString());
                }
            }
            catch { }
            return r;
        }
    }
}
