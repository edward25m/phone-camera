using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace PhoneCamera
{
    /// Feeds the Windows virtual camera a steady 1280x720 picture at 30 frames a second, whatever the network does.
    sealed class VirtualCam
    {
        public const int W = 1280, H = 720, Size = W * H * 3;

        [DllImport("PhoneCamera64.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr scCreateCamera(int w, int h, float fps);
        [DllImport("PhoneCamera64.dll", CallingConvention = CallingConvention.Cdecl)] static extern void scDeleteCamera(IntPtr cam);
        [DllImport("PhoneCamera64.dll", CallingConvention = CallingConvention.Cdecl)] static extern void scSendFrame(IntPtr cam, IntPtr bits);
        [DllImport("PhoneCamera64.dll", CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool scIsConnected(IntPtr cam);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr dst, IntPtr src, UIntPtr n);

        readonly object l = new object();
        readonly IntPtr live = Marshal.AllocHGlobal(Size), send = Marshal.AllocHGlobal(Size), waiting = Marshal.AllocHGlobal(Size);
        readonly Bitmap work = new Bitmap(W, H, PixelFormat.Format24bppRgb);
        IntPtr cam;
        int lastFrame, frames;
        bool have;
        volatile bool stop;
        public volatile bool InUse;

        public bool Ok => cam != IntPtr.Zero;
        public bool Live { get { lock (l) return have && unchecked(Environment.TickCount - lastFrame) < 2500; } }

        public void Start()
        {
            DrawWaiting();
            cam = scCreateCamera(W, H, 30f);
            if (cam == IntPtr.Zero) { Program.Log("the virtual camera could not start"); return; }
            new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "camera" }.Start();
        }

        void Loop()
        {
            int n = 0;
            while (!stop)
            {
                bool on = Live;
                if (on) lock (l) Copy(send, live, (UIntPtr)Size);
                scSendFrame(cam, on ? send : waiting); // paces itself to 30 fps
                if (++n % 15 == 0) InUse = scIsConnected(cam);
            }
            scDeleteCamera(cam);
        }
        public void Stop() { stop = true; }
        public void Clear() { lock (l) have = false; }
        public int TakeCount() => Interlocked.Exchange(ref frames, 0);

        /// Called from the network thread with one JPEG from the phone.
        public void Show(byte[] jpeg, int offset, int count, int quarterTurns)
        {
            using (var ms = new MemoryStream(jpeg, offset, count, false))
            using (var img = new Bitmap(ms))
            {
                switch (quarterTurns & 3)
                {
                    case 1: img.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 2: img.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 3: img.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
                using (var g = Graphics.FromImage(work))
                {
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    float s = Math.Min(W / (float)img.Width, H / (float)img.Height);
                    int w = (int)Math.Round(img.Width * s), h = (int)Math.Round(img.Height * s);
                    if (w < W || h < H) g.Clear(Color.Black);
                    g.InterpolationMode = s == 1f ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(img, new Rectangle((W - w) / 2, (H - h) / 2, w, h), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
                }
            }
            var d = work.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try { lock (l) { Copy(live, d.Scan0, (UIntPtr)Size); lastFrame = Environment.TickCount; have = true; } }
            finally { work.UnlockBits(d); }
            Interlocked.Increment(ref frames);
        }

        /// Copies what other programs are seeing right now into a small preview picture.
        public void Preview(Bitmap into)
        {
            bool on = Live;
            lock (l)
                using (var src = new Bitmap(W, H, W * 3, PixelFormat.Format24bppRgb, on ? live : waiting))
                using (var g = Graphics.FromImage(into))
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(src, new Rectangle(0, 0, into.Width, into.Height), 0, 0, W, H, GraphicsUnit.Pixel);
                }
        }

        void DrawWaiting()
        {
            using (var b = new Bitmap(W, H, W * 3, PixelFormat.Format24bppRgb, waiting))
            using (var g = Graphics.FromImage(b))
            using (var f1 = new Font("Segoe UI Semibold", 54, GraphicsUnit.Pixel))
            using (var f2 = new Font("Segoe UI", 30, GraphicsUnit.Pixel))
            using (var c = new StringFormat { Alignment = StringAlignment.Center })
            using (var grey = new SolidBrush(Color.FromArgb(170, 176, 180)))
            {
                g.Clear(Color.FromArgb(28, 31, 34));
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.DrawString("Waiting for the phone", f1, Brushes.White, new RectangleF(0, 285, W, 80), c);
                g.DrawString("Open Phone Camera on the phone and tap Start", f2, grey, new RectangleF(0, 375, W, 60), c);
            }
        }
    }
}
