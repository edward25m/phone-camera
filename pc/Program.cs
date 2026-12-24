using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PhoneCamera
{
    static class Program
    {
        public const string Title = "Phone Camera";
        public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Phone Camera");
        public static string InstalledExe => Path.Combine(InstallDir, "PhoneCamera.exe");
        public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhoneCamera");
        public static string Me => Assembly.GetExecutingAssembly().Location;
        public static string Version => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        [STAThread]
        static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            bool Has(string a) => Array.IndexOf(args, a) >= 0;
            if (Has("--install")) return Setup.Install();
            if (Has("--uninstall")) return Setup.Uninstall(Has("--elevated"));

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (!string.Equals(Path.GetFullPath(Me), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase))
                return Setup.RunInstaller();

            bool created;
            using (var mutex = new Mutex(true, "EdwardPhoneCamera_App", out created))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "EdwardPhoneCamera_Show"))
            {
                if (!created) { show.Set(); return 0; }
                Application.ThreadException += (s, e) => Log("ui: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("fatal: " + e.ExceptionObject);
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
                var form = new MainForm();
                var t = new Thread(() =>
                {
                    while (true) { show.WaitOne(); try { form.BeginInvoke((Action)form.ShowWindow); } catch { } }
                }) { IsBackground = true };
                t.Start();
                Application.Run(form);
            }
            return 0;
        }

        public static Icon AppIcon()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico")) return new Icon(s);
        }

        static readonly object logLock = new object();
        public static void Log(string msg)
        {
            lock (logLock) try
            {
                Directory.CreateDirectory(DataDir);
                string path = Path.Combine(DataDir, "log.txt");
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + msg + Environment.NewLine);
            }
            catch { }
        }
    }

    /// Phones the user has clicked "Yes" for. One "id<TAB>name" per line.
    static class Phones
    {
        static string File_ => Path.Combine(Program.DataDir, "phones.txt");
        static readonly object l = new object();

        public static bool Allowed(string id)
        {
            lock (l)
            {
                try
                {
                    if (!File.Exists(File_)) return false;
                    foreach (var line in File.ReadAllLines(File_)) if (line.Split('\t')[0] == id) return true;
                }
                catch (Exception ex) { Program.Log("phones: " + ex.Message); }
                return false;
            }
        }
        public static void Allow(string id, string name)
        {
            lock (l) { Directory.CreateDirectory(Program.DataDir); File.AppendAllText(File_, id + "\t" + name + Environment.NewLine); }
        }
        public static void ForgetAll() { lock (l) try { File.Delete(File_); } catch { } }
    }
}
