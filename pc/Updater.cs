using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace PhoneCamera
{
    static class Updater
    {
        const string Api = "https://api.github.com/repos/edward25m/phone-camera/releases/latest";

        public static async void Check(MainForm f)
        {
            try
            {
                string ver = null, url = null; long size = 0;
                await Task.Run(() =>
                {
                    using (var wc = Client())
                    {
                        var j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(wc.DownloadString(Api));
                        ver = ((string)j["tag_name"]).TrimStart('v');
                        foreach (Dictionary<string, object> a in (System.Collections.IEnumerable)j["assets"])
                            if ((string)a["name"] == "PhoneCamera.exe") { url = (string)a["browser_download_url"]; size = Convert.ToInt64(a["size"]); }
                    }
                });
                Version n, me;
                if (url == null || !Version.TryParse(ver, out n) || !Version.TryParse(Program.Version, out me) || n <= me)
                {
                    MessageBox.Show(f, "You have the latest version (" + Program.Version + ").", Program.Title); return;
                }
                if (MessageBox.Show(f, "Version " + ver + " is available (" + (size / 1048576.0).ToString("0.0") + " MB).\n\nInstall it now? The camera stops for a moment.", Program.Title, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                string dir = Path.Combine(Path.GetTempPath(), "PhoneCamera_" + Guid.NewGuid().ToString("N"));
                string exe = Path.Combine(dir, "PhoneCamera.exe");
                await Task.Run(() => { Directory.CreateDirectory(dir); using (var wc = Client()) wc.DownloadFile(url, exe); });
                if (new FileInfo(exe).Length != size) throw new Exception("The download was incomplete.");
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); // installs itself, then reopens the app
            }
            catch (Exception ex) { MessageBox.Show(f, "Couldn't update. Is this PC online?\n\n" + ex.Message, Program.Title); }
        }
        static WebClient Client() { var w = new WebClient(); w.Headers[HttpRequestHeader.UserAgent] = "PhoneCamera/" + Program.Version; return w; }
    }
}
