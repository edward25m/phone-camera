using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace PhoneCamera
{
    sealed class MainForm : Form
    {
        static readonly Color Bg = Color.FromArgb(28, 31, 34), Card = Color.FromArgb(41, 45, 49), Muted = Color.FromArgb(170, 176, 180),
            Good = Color.FromArgb(111, 207, 151), Warn = Color.FromArgb(242, 201, 107);

        readonly VirtualCam cam = new VirtualCam();
        readonly Server server;
        readonly PictureBox pic = new PictureBox();
        readonly Bitmap small = new Bitmap(640, 360);
        readonly Label state = new Label(), detail = new Label(), address = new Label();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 66 };
        bool exiting, toldTray;
        int tick, fps;

        public MainForm()
        {
            SuspendLayout();
            Text = "Phone Camera " + Program.Version;
            Icon = Program.AppIcon();
            BackColor = Bg; ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(680, 556);
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            pic.SetBounds(20, 20, 640, 360); pic.SizeMode = PictureBoxSizeMode.StretchImage; pic.Image = small; pic.BackColor = Color.Black;
            state.SetBounds(20, 394, 640, 32); state.Font = new Font("Segoe UI Semibold", 15f);
            detail.SetBounds(20, 428, 640, 26); detail.ForeColor = Muted;
            address.SetBounds(20, 454, 640, 26); address.ForeColor = Muted;
            Controls.AddRange(new Control[] { pic, state, detail, address });
            Controls.Add(Button("Check for updates", 20, (s, e) => Updater.Check(this)));
            Controls.Add(Button("Forget phones", 180, (s, e) =>
            {
                if (MessageBox.Show(this, "Phones will need your permission again to connect. Forget them?", Program.Title, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                Phones.ForgetAll(); server.Drop();
            }));
            Controls.Add(Button("Exit", 340, (s, e) => Quit()));

            var menu = new ContextMenuStrip();
            menu.Items.Add("Open", null, (s, e) => ShowWindow());
            menu.Items.Add("Exit", null, (s, e) => Quit());
            tray.Icon = Icon; tray.Text = Program.Title; tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.DoubleClick += (s, e) => ShowWindow();

            server = new Server(cam, Ask);
            timer.Tick += (s, e) => Tick_();
            ResumeLayout(false);
            PerformAutoScale();
        }

        Button Button(string text, int x, EventHandler click)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Color.White };
            b.FlatAppearance.BorderSize = 0;
            b.SetBounds(x, 500, 150, 38);
            b.Click += click;
            return b;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try { cam.Start(); } catch (Exception ex) { Program.Log("camera: " + ex); }
            server.Start();
            timer.Start(); Tick_();
        }

        void Tick_()
        {
            if (Visible && WindowState != FormWindowState.Minimized) { cam.Preview(small); pic.Invalidate(); }
            if (tick++ % 15 != 0) return;
            fps = cam.TakeCount();
            string phone = server.PhoneName;
            if (!cam.Ok) Set("The camera couldn't start", Warn, "Exit Phone Camera and open it again. If it stays, restart the PC.");
            else if (server.Error != null) Set("Phones can't connect", Warn, server.Error);
            else if (phone != null && cam.Live) Set("Connected to " + phone, Good, (cam.InUse ? "A program is using the camera now." : "Ready. Choose \"Phone Camera\" in your program.") + "   " + fps + " fps");
            else if (phone != null) Set("Connected, waiting for the picture", Warn, "Check that the camera is on in the phone app.");
            else Set("Waiting for the phone", Color.White, "Open Phone Camera on the phone and tap Start.");
            if (tick % 75 == 1)
            {
                var a = Server.Addresses();
                address.Text = a.Count == 0 ? "This PC isn't on Wi-Fi or USB tethering." : "This PC's address: " + string.Join("  or  ", a);
            }
        }
        void Set(string a, Color c, string b)
        {
            if (state.Text != a) state.Text = a;
            state.ForeColor = c;
            if (detail.Text != b) detail.Text = b;
        }

        bool Ask(string name)
        {
            bool yes = false;
            Invoke((Action)(() =>
            {
                ShowWindow();
                yes = MessageBox.Show(this, "\"" + name + "\" wants to be the camera for this PC.\n\nAllow it? You're only asked once per phone.",
                    Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            }));
            return yes;
        }

        public void ShowWindow()
        {
            Show(); WindowState = FormWindowState.Normal; Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; Hide();
                if (!toldTray) { toldTray = true; tray.ShowBalloonTip(4000, Program.Title, "Still running here, so the camera keeps working. Right-click for Exit.", ToolTipIcon.Info); }
                return;
            }
            timer.Stop(); tray.Visible = false; server.Drop(); cam.Stop(); Thread.Sleep(100);
            base.OnFormClosing(e);
        }
        public void Quit() { exiting = true; Close(); }
    }
}
