using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.2.1")]

namespace TarkovQuestOpsHelper
{
    internal static class UpdateService
    {
        // Filled with the real public repository before the first release build.
        public const string RepositoryOwner = "Min9zzz";
        public const string RepositoryName = "tarkov-tool";
        public const string CurrentVersion = "1.2.1";

        private static readonly object Sync = new object();
        private static readonly object CheckGate = new object();
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static UpdateRelease _latest;
        private static string _state = "idle";
        private static string _error = "";
        private static long _receivedBytes;
        private static long _totalBytes;
        private static string _downloadedFile = "";

        public static event Action InstallReady;

        private sealed class UpdateRelease
        {
            public bool Available;
            public bool CanInstall;
            public string Version = "";
            public string Name = "";
            public string Notes = "";
            public string Url = "";
            public string PublishedAt = "";
            public string AssetName = "";
            public string AssetUrl = "";
            public string Digest = "";
            public long AssetSize;
        }

        public static Dictionary<string, object> CheckForUpdates()
        {
            lock (CheckGate)
            {
                try
                {
                    if (RepositoryOwner == "REPLACE_OWNER")
                        throw new Exception("更新仓库尚未配置");

                    string body = ApiGet("https://api.github.com/repos/" + RepositoryOwner + "/" + RepositoryName + "/releases/latest", 15000);
                    Dictionary<string, object> root = Json.DeserializeObject(body) as Dictionary<string, object>;
                    if (root == null) throw new Exception("GitHub 返回的数据格式无法识别");

                    string tag = Value(root, "tag_name");
                    string version = NormalizeVersion(tag);
                    UpdateRelease release = new UpdateRelease();
                    release.Version = version;
                    release.Name = Value(root, "name");
                    release.Notes = Value(root, "body");
                    release.Url = Value(root, "html_url");
                    release.PublishedAt = Value(root, "published_at");
                    release.Available = CompareVersions(version, CurrentVersion) > 0;

                    object[] assets = root.ContainsKey("assets") ? root["assets"] as object[] : null;
                    Dictionary<string, object> bestAsset = null;
                    if (assets != null)
                    {
                        foreach (object obj in assets)
                        {
                            Dictionary<string, object> asset = obj as Dictionary<string, object>;
                            if (asset == null) continue;
                            string name = Value(asset, "name");
                            if (name.Equals("塔科夫工具.exe", StringComparison.OrdinalIgnoreCase)) { bestAsset = asset; break; }
                            if (bestAsset == null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) bestAsset = asset;
                        }
                    }
                    if (bestAsset != null)
                    {
                        release.AssetName = Value(bestAsset, "name");
                        release.AssetUrl = Value(bestAsset, "url");
                        release.Digest = Value(bestAsset, "digest");
                        long size;
                        if (bestAsset.ContainsKey("size") && long.TryParse(Convert.ToString(bestAsset["size"]), out size)) release.AssetSize = size;
                        release.CanInstall = release.AssetUrl.Length > 0 && release.AssetSize > 0 && release.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase);
                    }

                    lock (Sync)
                    {
                        _latest = release;
                        if (_state != "downloading" && _state != "ready" && _state != "restarting")
                        {
                            _state = release.Available ? "available" : "upToDate";
                            _error = release.Available && !release.CanInstall ? "最新版本没有可校验的更新安装包。" : "";
                        }
                    }
                    return BuildStatus(true, "");
                }
                catch (Exception ex)
                {
                    lock (Sync)
                    {
                        if (_state != "downloading" && _state != "ready" && _state != "restarting") _state = "checkFailed";
                        _error = ex.Message;
                    }
                    return BuildStatus(false, ex.Message);
                }
            }
        }

        public static Dictionary<string, object> GetStatus()
        {
            return BuildStatus(true, "");
        }

        public static bool BeginInstall(out string error)
        {
            UpdateRelease release;
            lock (Sync)
            {
                if (_state == "downloading" || _state == "ready" || _state == "restarting")
                {
                    error = null;
                    return true;
                }
                release = _latest;
                if (release == null || !release.Available)
                {
                    error = "当前没有可用更新，请重新检查更新。";
                    return false;
                }
                if (!release.CanInstall)
                {
                    error = "最新版本没有可校验的更新安装包。";
                    return false;
                }
                _state = "downloading";
                _error = "";
                _receivedBytes = 0;
                _totalBytes = release.AssetSize;
                _downloadedFile = "";
            }
            ThreadPool.QueueUserWorkItem(delegate { DownloadRelease(release); });
            error = null;
            return true;
        }

        public static void SetError(string message)
        {
            lock (Sync) { _state = "error"; _error = message ?? "更新失败"; }
        }

        public static void MarkRestarting()
        {
            lock (Sync) { _state = "restarting"; }
        }

        public static string GetReadyInstaller()
        {
            lock (Sync) { return _downloadedFile; }
        }

        private static void DownloadRelease(UpdateRelease release)
        {
            string destination = "";
            try
            {
                string dir = Path.Combine(HelperPaths.DataDir, "update");
                Directory.CreateDirectory(dir);
                destination = Path.Combine(dir, "TarkovTool-" + SafeVersion(release.Version) + ".exe");
                if (File.Exists(destination)) File.Delete(destination);

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(release.AssetUrl);
                request.Method = "GET";
                request.Accept = "application/octet-stream";
                request.UserAgent = "TarkovTool-UpdateChecker";
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                request.AllowAutoRedirect = true;
                try { request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; } catch { }
                using (WebResponse response = request.GetResponse())
                using (Stream input = response.GetResponseStream())
                using (FileStream output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[65536];
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        lock (Sync) { _receivedBytes += read; }
                    }
                }

                long length = new FileInfo(destination).Length;
                if (release.AssetSize > 0 && length != release.AssetSize)
                    throw new Exception("更新包大小不符（" + length + " / " + release.AssetSize + "）");
                string expected = release.Digest.Substring(release.Digest.IndexOf(':') + 1).Trim().ToLowerInvariant();
                string actual = Sha256File(destination);
                if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new Exception("更新包 SHA-256 校验失败");

                lock (Sync)
                {
                    _downloadedFile = destination;
                    _receivedBytes = length;
                    _totalBytes = length;
                    _state = "ready";
                }
                Action handler = InstallReady;
                if (handler != null) handler();
            }
            catch (Exception ex)
            {
                try { if (!string.IsNullOrEmpty(destination) && File.Exists(destination)) File.Delete(destination); } catch { }
                lock (Sync)
                {
                    _state = "error";
                    _error = "更新下载失败：" + ex.Message;
                }
            }
        }

        // Runs in the freshly downloaded exe (before the single-instance mutex):
        // wait for the old helper to exit, replace the exe atomically enough for
        // this local updater, then start the new version normally.
        public static void ApplyUpdate(string[] args)
        {
            string backup = null;
            string target = args.Length > 2 ? args[2] : "";
            try
            {
                int oldPid;
                if (args.Length < 3 || !int.TryParse(args[1], out oldPid) || string.IsNullOrEmpty(target)) return;
                try
                {
                    Process old = Process.GetProcessById(oldPid);
                    if (!old.WaitForExit(25000)) throw new Exception("旧版本还没有退出");
                }
                catch (ArgumentException) { }
                Thread.Sleep(600);

                string source = Application.ExecutablePath;
                string dir = Path.GetDirectoryName(target);
                Directory.CreateDirectory(dir);
                backup = Path.Combine(dir, "塔科夫工具.old.exe");
                try { if (File.Exists(backup)) File.Delete(backup); } catch { }
                if (File.Exists(target)) File.Move(target, backup);
                File.Copy(source, target, false);
                if (new FileInfo(source).Length != new FileInfo(target).Length) throw new Exception("写入的新版本大小不符");

                ProcessStartInfo start = new ProcessStartInfo(target);
                start.WorkingDirectory = dir;
                start.UseShellExecute = true;
                Process.Start(start);
                try { File.Delete(backup); } catch { }
            }
            catch (Exception ex)
            {
                try
                {
                    if (!string.IsNullOrEmpty(target) && !File.Exists(target) && !string.IsNullOrEmpty(backup) && File.Exists(backup))
                        File.Move(backup, target);
                }
                catch { }
                MessageBox.Show("自动更新失败：" + ex.Message + "\r\n请重新下载最新版本的 塔科夫工具.exe。", "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string ApiGet(string url, int timeoutMs)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Accept = "application/vnd.github+json";
            request.UserAgent = "TarkovTool-UpdateChecker";
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AllowAutoRedirect = true;
            try { request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; } catch { }
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string NormalizeVersion(string tag)
        {
            string s = (tag ?? "").Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s.Substring(0, dash);
            Version parsed;
            if (!Version.TryParse(s, out parsed)) throw new Exception("无法识别最新版本号：" + tag);
            return s;
        }

        private static int CompareVersions(string a, string b)
        {
            int[] pa = ParseVersionParts(a);
            int[] pb = ParseVersionParts(b);
            for (int i = 0; i < 4; i++)
            {
                if (pa[i] != pb[i]) return pa[i] < pb[i] ? -1 : 1;
            }
            return 0;
        }

        private static int[] ParseVersionParts(string s)
        {
            string[] tokens = (s ?? "").Split('.');
            int[] parts = new int[4];
            for (int i = 0; i < 4 && i < tokens.Length; i++)
            {
                int n;
                int.TryParse(tokens[i], out n);
                parts[i] = n;
            }
            return parts;
        }

        private static string SafeVersion(string v)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in v ?? "") { if (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-') sb.Append(c); }
            return sb.Length > 0 ? sb.ToString() : "latest";
        }

        private static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static string Value(Dictionary<string, object> data, string key)
        {
            if (data == null || !data.ContainsKey(key) || data[key] == null) return "";
            return Convert.ToString(data[key], System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }

        private static Dictionary<string, object> BuildStatus(bool ok, string error)
        {
            lock (Sync)
            {
                UpdateRelease r = _latest;
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["ok"] = ok;
                d["currentVersion"] = CurrentVersion;
                d["latestVersion"] = r == null ? "" : r.Version;
                d["updateAvailable"] = r != null && r.Available;
                d["canInstall"] = r != null && r.CanInstall;
                d["releaseName"] = r == null ? "" : r.Name;
                d["releaseNotes"] = r == null ? "" : r.Notes;
                d["releaseUrl"] = r == null ? "" : r.Url;
                d["publishedAt"] = r == null ? "" : r.PublishedAt;
                d["assetName"] = r == null ? "" : r.AssetName;
                d["assetSize"] = r == null ? 0L : r.AssetSize;
                d["repository"] = RepositoryOwner + "/" + RepositoryName;
                d["repositoryUrl"] = "https://github.com/" + RepositoryOwner + "/" + RepositoryName;
                d["state"] = _state;
                d["error"] = !string.IsNullOrEmpty(error) ? error : _error;
                d["receivedBytes"] = _receivedBytes;
                d["totalBytes"] = _totalBytes;
                return d;
            }
        }
    }
}
