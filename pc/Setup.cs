using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PhoneCamera
{
    /// Installs to Program Files and registers the virtual camera (needs one Windows "Yes" prompt).
    static class Setup
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PhoneCamera";

        /// Runs un-elevated from the downloaded file: asks for admin, waits, then opens the installed app normally.
        public static int RunInstaller()
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(Program.Me, "--install") { UseShellExecute = true, Verb = "runas" });
                p.WaitForExit();
                if (p.ExitCode != 0) return p.ExitCode;
                Process.Start(new ProcessStartInfo(Program.InstalledExe) { UseShellExecute = true });
                return 0;
            }
            catch (Win32Exception)
            {
                MessageBox.Show("Windows needs your permission to add a camera.\n\nOpen the file again and click Yes.", Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 2;
            }
        }

        public static int Install()
        {
            try
            {
                StopRunning();
                Directory.CreateDirectory(Program.InstallDir);
                CleanOld();
                Put(Program.InstalledExe, d => File.Copy(Program.Me, d, true));
                foreach (var dll in new[] { "PhoneCamera64.dll", "PhoneCamera32.dll" })
                    Put(Path.Combine(Program.InstallDir, dll), d =>
                    {
                        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(dll))
                        using (var f = File.Create(d)) s.CopyTo(f);
                    });
                Register(true);
                Run("netsh.exe", "advfirewall firewall delete rule name=\"Phone Camera\"");
                Run("netsh.exe", "advfirewall firewall add rule name=\"Phone Camera\" dir=in action=allow program=\"" + Program.InstalledExe + "\" enable=yes profile=any");
                StartMenu(true);
                using (var k = Registry.LocalMachine.CreateSubKey(UninstallKey))
                {
                    k.SetValue("DisplayName", Program.Title);
                    k.SetValue("DisplayVersion", Program.Version);
                    k.SetValue("Publisher", "Edward Malongo");
                    k.SetValue("DisplayIcon", Program.InstalledExe);
                    k.SetValue("UninstallString", "\"" + Program.InstalledExe + "\" --uninstall");
                    k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
                }
                return 0;
            }
            catch (Exception ex)
            {
                Program.Log("install: " + ex);
                MessageBox.Show("Phone Camera couldn't be installed:\n\n" + ex.Message, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        public static int Uninstall(bool elevated)
        {
            if (!elevated)
            {
                if (MessageBox.Show("Remove Phone Camera from this PC?", Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
                try { Process.Start(new ProcessStartInfo(Program.Me, "--uninstall --elevated") { UseShellExecute = true, Verb = "runas" }); } catch (Win32Exception) { }
                return 0;
            }
            StopRunning();
            try { Register(false); } catch (Exception ex) { Program.Log("unregister: " + ex.Message); }
            Run("netsh.exe", "advfirewall firewall delete rule name=\"Phone Camera\"");
            StartMenu(false);
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false);
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + Program.InstallDir + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
            return 0;
        }

        /// Writes a file even if a program still has the old one open (Windows lets an in-use file be renamed).
        static void Put(string dest, Action<string> write)
        {
            if (File.Exists(dest))
            {
                try { File.Delete(dest); }
                catch { File.Move(dest, dest + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".old"); }
            }
            write(dest);
        }
        static void CleanOld()
        {
            foreach (var f in Directory.GetFiles(Program.InstallDir, "*.old")) try { File.Delete(f); } catch { }
        }

        static void StopRunning()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName("PhoneCamera"))
                try
                {
                    if (p.Id != me && string.Equals(p.MainModule.FileName, Program.InstalledExe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); }
                }
                catch { }
        }

        static void Register(bool on)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string u = on ? "" : "/u ";
            int a = Run(Path.Combine(win, "System32", "regsvr32.exe"), "/s " + u + "\"" + Path.Combine(Program.InstallDir, "PhoneCamera64.dll") + "\"");
            int b = Run(Path.Combine(win, "SysWOW64", "regsvr32.exe"), "/s " + u + "\"" + Path.Combine(Program.InstallDir, "PhoneCamera32.dll") + "\"");
            if (on && (a != 0 || b != 0)) throw new Exception("Windows didn't accept the camera (" + a + ", " + b + ").");
        }

        static int Run(string exe, string args)
        {
            using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; }
        }

        static void StartMenu(bool on)
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Phone Camera.lnk");
            try
            {
                if (!on) { File.Delete(lnk); return; }
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                sc.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { Program.InstalledExe });
                sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch (Exception ex) { Program.Log("shortcut: " + ex.Message); }
        }
    }
}
