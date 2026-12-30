using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace TarkovQuestOpsHelper
{
    public class LogEvent
    {
        public string id { get; set; }
        public string task { get; set; }
        public string mode { get; set; }
        public string status { get; set; }
        public long ts { get; set; }
    }

    public class ShotBatchInfo
    {
        public string id { get; set; }
        public string at { get; set; }
        public int count { get; set; }
    }

    public class ShotBatchRecord
    {
        public string id { get; set; }
        public string startedAt { get; set; }
        public string stoppedAt { get; set; }
        public List<string> files { get; set; }
    }

    public class ScreenshotFileResult
    {
        public string name { get; set; }
        public string kind { get; set; }
        public int? level { get; set; }
        public string faction { get; set; }
        public string rawText { get; set; }
        public string error { get; set; }
        public List<TraderLoyaltyResult> traderLevels { get; set; }
        public string llNote { get; set; }
        public List<TaskListRowResult> taskRows { get; set; }
        public string taskListNote { get; set; }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length > 0 && args[0].Equals("/apply-update", StringComparison.OrdinalIgnoreCase))
            {
                UpdateService.ApplyUpdate(args);
                return;
            }
            bool noBrowser = args.Any(a => a.Equals("/no-browser", StringComparison.OrdinalIgnoreCase));
            bool noTray = args.Any(a => a.Equals("/no-tray", StringComparison.OrdinalIgnoreCase));
            bool noGameFocus = args.Any(a => a.Equals("/no-game-focus", StringComparison.OrdinalIgnoreCase));
            bool created;
            HelperLog.Write("Main args=[" + string.Join(" ", args) + "]");
            using (Mutex mutex = new Mutex(true, "TarkovQuestOpsHelper_SingleInstance_v1", out created))
            {
                HelperLog.Write("Mutex created=" + created);
                if (!created)
                {
                    string activateError;
                    if (!ExistingInstanceHelper.TryActivate(out activateError))
                    {
                        HelperLog.Write("Existing instance activation failed: " + (activateError ?? ""));
                        MessageBox.Show(activateError ?? "助手已经在运行，但无法打开任务板窗口。请查看系统托盘里的“显示任务板”。", "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (HelperContext context = new HelperContext(noBrowser, noTray, noGameFocus))
                {
                    if (!context.Start()) return;
                    Application.Run(context);
                }
            }
        }
    }

    // Some locked-down Windows setups deny unsigned executables write access to
    // AppData. Keep settings and logs beside the exe in that case; the browser
    // profile stays in AppData so existing progress/localStorage is preserved.
    internal static class HelperPaths
    {
        private static readonly object Sync = new object();
        private static string _dataDir;

        public static string DataDir
        {
            get
            {
                lock (Sync)
                {
                    if (_dataDir == null) _dataDir = ChooseDataDir();
                    return _dataDir;
                }
            }
        }

        private static string ChooseDataDir()
        {
            string legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TarkovQuestOps");
            string portable = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TarkovQuestOpsData");
            string temp = Path.Combine(Path.GetTempPath(), "TarkovQuestOps");
            string[] candidates = new string[] { legacy, portable, temp };
            foreach (string candidate in candidates)
            {
                if (!IsWritable(candidate)) continue;
                if (!string.Equals(candidate, legacy, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        CopyIfMissing(Path.Combine(legacy, "config.ini"), Path.Combine(candidate, "config.ini"));
                        CopyIfMissing(Path.Combine(legacy, "shot-batches.json"), Path.Combine(candidate, "shot-batches.json"));
                    }
                    catch { }
                }
                return candidate;
            }
            return legacy;
        }

        private static bool IsWritable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                using (FileStream fs = File.Create(probe)) { }
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static void CopyIfMissing(string source, string destination)
        {
            try
            {
                if (File.Exists(source) && !File.Exists(destination)) File.Copy(source, destination, false);
            }
            catch { }
        }
    }

    internal class HelperConfig
    {
        public bool ReadLogs = true;
        public string LogsPath = "";
        public uint HotkeyModifiers = HotkeyWindow.DefaultModifiers;
        public int HotkeyKey = HotkeyWindow.DefaultKey;
        public uint MapOnlyHotkeyModifiers = HotkeyWindow.DefaultMapOnlyModifiers;
        public int MapOnlyHotkeyKey = HotkeyWindow.DefaultMapOnlyKey;
        public uint StashHotkeyModifiers = HotkeyWindow.MOD_CONTROL | HotkeyWindow.MOD_ALT;
        public int StashHotkeyKey = 0x50;
        public bool StashTimed;
        public int StashSeconds = 10;
        public bool RaidAuto;
        public string CircleBounds = "";
        public int CircleDiameter;
        public string CloseMode = "ask";
        public static bool ValidCloseMode(string mode) { return mode == "ask" || mode == "tray" || mode == "exit"; }
        public bool RecoveryEnabled = true;
        public string MapMouseButtons = "1,0,0";
        public static bool ValidMapButtons(string value)
        {
            return value != null && value.Length == 5 && value[1] == ',' && value[3] == ',' &&
                value[0] != value[2] && "012".Contains(value[0].ToString()) &&
                "012".Contains(value[2].ToString()) && "012".Contains(value[4].ToString());
        }
        public string StashTraderColor = "#1759B6";
        public string StashFleaColor = "#BD293A";
        public static bool ValidColor(string value)
        {
            return value != null && Regex.IsMatch(value, @"\A#[0-9a-fA-F]{6}\z");
        }
        public int NormalWindowWidth = OverlayLayout.ExpandedWidth;
        public int NormalWindowHeight = OverlayLayout.ExpandedHeight;
        public int NormalWindowX = int.MinValue;
        public int NormalWindowY = int.MinValue;
        public bool NormalWindowMaximized;
        public int CompactWindowWidth = OverlayLayout.Width;
        public int CompactWindowHeight = OverlayLayout.Height;
        public int CompactWindowX = int.MinValue;
        public int CompactWindowY = int.MinValue;
        public bool CompactWindowMaximized;
        public int WindowOpacity = 100;
        public string ScreenshotDir = "";
        public bool AutoCleanScreenshots = false;
        public int AutoCleanIntervalSeconds = 3600;
        public long AutoCleanLastRunUtc = 0;
        public int PriceDisplayMilliseconds = 1000;

        public static int NormalizeAutoCleanInterval(int seconds)
        {
            if (seconds == 3600 || seconds == 21600 || seconds == 86400 || seconds == 259200) return seconds;
            return 3600;
        }

        public static int NormalizePriceDisplayMilliseconds(int milliseconds)
        {
            if (milliseconds <= 0) return 1000;
            if (milliseconds < 500) milliseconds = 500;
            if (milliseconds > 10000) milliseconds = 10000;
            return (int)(Math.Round(milliseconds / 100.0, MidpointRounding.AwayFromZero) * 100);
        }
    }

    internal static class HelperLog
    {
        private static readonly string LogDir = HelperPaths.DataDir;
        public static readonly string LogFile = Path.Combine(LogDir, "helper.log");
        public static string LastError = "";

        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(LogDir);
                File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine, Encoding.UTF8);
                LastError = "";
            }
            catch (Exception ex) { LastError = ex.GetType().Name + ": " + ex.Message; }
        }
    }

    internal static class ConfigStore
    {
        private static readonly string Dir = HelperPaths.DataDir;
        private static readonly string FilePath = Path.Combine(Dir, "config.ini");

        public static HelperConfig Load()
        {
            HelperConfig cfg = new HelperConfig();
            try
            {
                if (!File.Exists(FilePath)) return cfg;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string key = line.Substring(0, i).Trim().ToLowerInvariant();
                    string val = line.Substring(i + 1).Trim();
                    if (key == "logsPath".ToLowerInvariant()) cfg.LogsPath = val;
                    else if (key == "readLogs".ToLowerInvariant()) cfg.ReadLogs = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key == "hotkeymodifiers")
                    {
                        uint parsedMods;
                        if (uint.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMods)) cfg.HotkeyModifiers = parsedMods;
                    }
                    else if (key == "hotkeykey")
                    {
                        int parsedKey;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedKey)) cfg.HotkeyKey = parsedKey;
                    }
                    else if (key == "stashtimed") cfg.StashTimed = val=="1";
                    else if (key == "stashseconds") { int n; if(int.TryParse(val,out n) && n>=1 && n<=600) cfg.StashSeconds=n; }
                    else if (key == "raidauto") cfg.RaidAuto = val == "1";
                    else if (key == "circlediameter") { int d; if(int.TryParse(val,out d) && d>=160 && d<=16384) cfg.CircleDiameter=d; }
                    else if (key == "circlebounds") cfg.CircleBounds = val;
                    else if (key == "closemode" && HelperConfig.ValidCloseMode(val)) cfg.CloseMode = val;
                    else if (key == "recoveryenabled") cfg.RecoveryEnabled = val != "0";
                    else if (key == "mapmousebuttons" && HelperConfig.ValidMapButtons(val)) cfg.MapMouseButtons = val;
                    else if (key == "stashtradercolor" && HelperConfig.ValidColor(val)) cfg.StashTraderColor = val;
                    else if (key == "stashfleacolor" && HelperConfig.ValidColor(val)) cfg.StashFleaColor = val;
                    else if (key == "stashhotkeymodifiers") { uint m; if (uint.TryParse(val, out m)) cfg.StashHotkeyModifiers = m; }
                    else if (key == "stashhotkeykey") { int k; if (int.TryParse(val, out k)) cfg.StashHotkeyKey = k; }
                    else if (key == "maponlyhotkeymodifiers")
                    {
                        uint parsedMapMods;
                        if (uint.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMapMods)) cfg.MapOnlyHotkeyModifiers = parsedMapMods;
                    }
                    else if (key == "maponlyhotkeykey")
                    {
                        int parsedMapKey;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedMapKey)) cfg.MapOnlyHotkeyKey = parsedMapKey;
                    }
                    else if (key == "normalwindowwidth")
                    {
                        int parsedWidth;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedWidth)) cfg.NormalWindowWidth = parsedWidth;
                    }
                    else if (key == "normalwindowheight")
                    {
                        int parsedHeight;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedHeight)) cfg.NormalWindowHeight = parsedHeight;
                    }
                    else if (key == "normalwindowx")
                    {
                        int parsedX;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedX)) cfg.NormalWindowX = parsedX;
                    }
                    else if (key == "normalwindowy")
                    {
                        int parsedY;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedY)) cfg.NormalWindowY = parsedY;
                    }
                    else if (key == "normalwindowmaximized") cfg.NormalWindowMaximized = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key == "compactwindowwidth")
                    {
                        int parsedWidth;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedWidth)) cfg.CompactWindowWidth = parsedWidth;
                    }
                    else if (key == "compactwindowheight")
                    {
                        int parsedHeight;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedHeight)) cfg.CompactWindowHeight = parsedHeight;
                    }
                    else if (key == "compactwindowx")
                    {
                        int parsedX;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedX)) cfg.CompactWindowX = parsedX;
                    }
                    else if (key == "compactwindowy")
                    {
                        int parsedY;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedY)) cfg.CompactWindowY = parsedY;
                    }
                    else if (key == "compactwindowmaximized") cfg.CompactWindowMaximized = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key == "windowopacity")
                    {
                        int parsedOpacity;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedOpacity))
                            cfg.WindowOpacity = Math.Max(20, Math.Min(100, parsedOpacity));
                    }
                    else if (key == "screenshotdir") cfg.ScreenshotDir = val;
                    else if (key == "autocleanscreenshots") cfg.AutoCleanScreenshots = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key == "autocleanintervalseconds")
                    {
                        int parsedInterval;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedInterval)) cfg.AutoCleanIntervalSeconds = HelperConfig.NormalizeAutoCleanInterval(parsedInterval);
                    }
                    else if (key == "autocleanlastrunutc")
                    {
                        long parsedLastRun;
                        if (long.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedLastRun)) cfg.AutoCleanLastRunUtc = parsedLastRun;
                    }
                    else if (key == "pricedisplaymilliseconds")
                    {
                        int parsedPriceDisplay;
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedPriceDisplay))
                            cfg.PriceDisplayMilliseconds = HelperConfig.NormalizePriceDisplayMilliseconds(parsedPriceDisplay);
                    }
                }
                if (!HotkeyWindow.IsValidGesture(cfg.HotkeyModifiers, cfg.HotkeyKey))
                {
                    cfg.HotkeyModifiers = HotkeyWindow.DefaultModifiers;
                    cfg.HotkeyKey = HotkeyWindow.DefaultKey;
                }
                if (!HotkeyWindow.IsValidGesture(cfg.MapOnlyHotkeyModifiers, cfg.MapOnlyHotkeyKey))
                {
                    cfg.MapOnlyHotkeyModifiers = HotkeyWindow.DefaultMapOnlyModifiers;
                    cfg.MapOnlyHotkeyKey = HotkeyWindow.DefaultMapOnlyKey;
                }
                if (cfg.MapOnlyHotkeyModifiers == cfg.HotkeyModifiers && cfg.MapOnlyHotkeyKey == cfg.HotkeyKey)
                {
                    cfg.MapOnlyHotkeyModifiers = HotkeyWindow.DefaultMapOnlyModifiers | HotkeyWindow.MOD_SHIFT;
                    cfg.MapOnlyHotkeyKey = HotkeyWindow.DefaultMapOnlyKey;
                }
            }
            catch { }
            if (!HotkeyWindow.IsValidGesture(cfg.StashHotkeyModifiers, cfg.StashHotkeyKey))
            {
                cfg.StashHotkeyModifiers = HotkeyWindow.MOD_CONTROL | HotkeyWindow.MOD_ALT;
                cfg.StashHotkeyKey = 0x50;
            }
            return cfg;
        }

        public static bool Save(HelperConfig cfg)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("readLogs=" + (cfg.ReadLogs ? "1" : "0"));
                sb.AppendLine("hotkeyModifiers=" + cfg.HotkeyModifiers.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("hotkeyKey=" + cfg.HotkeyKey.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("stashHotkeyModifiers=" + cfg.StashHotkeyModifiers);
                sb.AppendLine("stashHotkeyKey=" + cfg.StashHotkeyKey);
                sb.AppendLine("stashTimed="+(cfg.StashTimed?"1":"0"));
                sb.AppendLine("stashSeconds="+cfg.StashSeconds);
                sb.AppendLine("raidAuto=" + (cfg.RaidAuto ? "1" : "0"));
                sb.AppendLine("circleDiameter="+cfg.CircleDiameter);
                sb.AppendLine("circleBounds=" + cfg.CircleBounds);
                sb.AppendLine("closeMode=" + cfg.CloseMode);
                sb.AppendLine("recoveryEnabled=" + (cfg.RecoveryEnabled ? "1" : "0"));
                sb.AppendLine("mapMouseButtons=" + cfg.MapMouseButtons);
                sb.AppendLine("stashTraderColor=" + cfg.StashTraderColor);
                sb.AppendLine("stashFleaColor=" + cfg.StashFleaColor);
                sb.AppendLine("mapOnlyHotkeyModifiers=" + cfg.MapOnlyHotkeyModifiers.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("mapOnlyHotkeyKey=" + cfg.MapOnlyHotkeyKey.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("normalWindowWidth=" + cfg.NormalWindowWidth.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("normalWindowHeight=" + cfg.NormalWindowHeight.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("normalWindowX=" + cfg.NormalWindowX.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("normalWindowY=" + cfg.NormalWindowY.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("normalWindowMaximized=" + (cfg.NormalWindowMaximized ? "1" : "0"));
                sb.AppendLine("compactWindowWidth=" + cfg.CompactWindowWidth.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("compactWindowHeight=" + cfg.CompactWindowHeight.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("compactWindowX=" + cfg.CompactWindowX.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("compactWindowY=" + cfg.CompactWindowY.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("compactWindowMaximized=" + (cfg.CompactWindowMaximized ? "1" : "0"));
                sb.AppendLine("windowOpacity=" + cfg.WindowOpacity.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("screenshotDir=" + (cfg.ScreenshotDir ?? ""));
                sb.AppendLine("autoCleanScreenshots=" + (cfg.AutoCleanScreenshots ? "1" : "0"));
                sb.AppendLine("autoCleanIntervalSeconds=" + HelperConfig.NormalizeAutoCleanInterval(cfg.AutoCleanIntervalSeconds).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("autoCleanLastRunUtc=" + Math.Max(0L, cfg.AutoCleanLastRunUtc).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("priceDisplayMilliseconds=" + HelperConfig.NormalizePriceDisplayMilliseconds(cfg.PriceDisplayMilliseconds).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("logsPath=" + (cfg.LogsPath ?? ""));
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch { return false; }
        }
    }

    internal class ModeSegment
    {
        public DateTime Time;
        public string Mode;
    }

    internal class ModeTimeline
    {
        public List<ModeSegment> Segments = new List<ModeSegment>();
        public string FallbackMode = "";

        public string ModeAt(DateTime localTime)
        {
            if (Segments.Count == 0) return FallbackMode;
            string mode = Segments[0].Mode;
            foreach (ModeSegment s in Segments)
            {
                if (s.Time <= localTime) mode = s.Mode; else break;
            }
            return mode;
        }
    }

    internal class PushCacheEntry
    {
        public string Stamp;
        public List<LogEvent> Events;
    }

    internal class ScreenshotPositionInfo
    {
        public string file = "";
        public double x, y, z, qx, qy, qz, qw, heading;
        private static readonly Regex PositionRegex = new Regex(@"(?:_|^)\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)_\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)(?:_|\s|$)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static ScreenshotPositionInfo TryParse(string fileName)
        {
            try
            {
                string name = Path.GetFileName(fileName ?? "");
                Match m = PositionRegex.Match(name);
                if (!m.Success) return null;
                double[] values = new double[7];
                for (int i = 0; i < values.Length; i++)
                {
                    if (!double.TryParse(m.Groups[i + 1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
                    if (double.IsNaN(values[i]) || double.IsInfinity(values[i])) return null;
                }
                ScreenshotPositionInfo p = new ScreenshotPositionInfo();
                p.file = name;
                p.x = values[0]; p.y = values[1]; p.z = values[2];
                p.qx = values[3]; p.qy = values[4]; p.qz = values[5]; p.qw = values[6];
                p.heading = Math.Atan2(2 * (p.qw * p.qy + p.qx * p.qz), 1 - 2 * (p.qy * p.qy + p.qz * p.qz)) * 180 / Math.PI;
                return p;
            }
            catch { return null; }
        }
    }

    internal static class RaidMapDetector
    {
        private const string GroundZero = "653e6760052c01c1c805532f";
        private const string Factory = "55f2d3fd4bdc2d5f408b4567";
        private const string Customs = "56f40101d2720b2a4d8b45d6";
        private const string Woods = "5704e3c2d2720bac5b8b4567";
        private const string Lighthouse = "5704e4dad2720bb55b8b4567";
        private const string Shoreline = "5704e554d2720bac5b8b456e";
        private const string Interchange = "5714dbc024597771384a510d";
        private const string Reserve = "5704e5fad2720bc05b8b4567";
        private const string Streets = "5714dc692459777137212e12";
        private const string Laboratory = "5b0fc42d86f7744a585f9105";
        private const string Icebreaker = "69af492a4819ea4ba10a69c5";
        private const string Labyrinth = "6733700029c367a3d40b02af";
        private const string Terminal = "65cc8f81a9aac3e77d0cfd3e";

        private static readonly Dictionary<string, string> MapByToken = BuildTokenMap();
        private static readonly Regex PresetRegex = new Regex(@"scene preset path:maps/([^\s""']+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex LocationRegex = new Regex(@"(?:PVE transit hop[^\r\n]*?location:|TRACE-NetworkGameCreate profileStatus:[^\r\n]*?Location:)\s*([A-Za-z0-9_]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex RaidEndRegex = new Regex(@"(?:StartLoadHideoutBundles|SessionEndUIScene|client/match/(?:local/)?end(?:[\.\s""']|$)|maps/[^\s""']+_preset\.bundle['""]?\s+has been unloaded successfully)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static Dictionary<string, string> BuildTokenMap()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Action<string[], string> add = delegate(string[] tokens, string id) { foreach (string t in tokens) map[t] = id; };
            add(new string[] { "city", "tarkovstreets", "streets", "streets_of_tarkov" }, Streets);
            add(new string[] { "sandbox", "sandbox_high", "sandbox_start", "ground_zero", "groundzero" }, GroundZero);
            add(new string[] { "shopping_mall", "shoppingmall", "interchange" }, Interchange);
            add(new string[] { "factory", "factory4", "factory_day", "factory_night", "factory4_day", "factory4_night" }, Factory);
            add(new string[] { "customs", "bigmap" }, Customs);
            add(new string[] { "woods" }, Woods);
            add(new string[] { "shoreline" }, Shoreline);
            add(new string[] { "lighthouse" }, Lighthouse);
            add(new string[] { "rezerv_base", "rezervbase", "reserve" }, Reserve);
            add(new string[] { "laboratory", "lab", "the_lab" }, Laboratory);
            add(new string[] { "labyrinth", "the_labyrinth" }, Labyrinth);
            add(new string[] { "terminal" }, Terminal);
            add(new string[] { "icebreaker", "ice_breaker", "ice_breaker_ship" }, Icebreaker);
            return map;
        }

        private static string NormalizeToken(string token)
        {
            return (token ?? "").Trim().TrimEnd(';', ',', '"', '\'').ToLowerInvariant().Replace('-', '_');
        }

        public static string MapIdFromPresetToken(string rawToken)
        {
            string token = NormalizeToken(rawToken);
            if (token.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)) token = token.Substring(0, token.Length - 7);
            if (token.EndsWith("_preset", StringComparison.OrdinalIgnoreCase)) token = token.Substring(0, token.Length - 7);
            string mapId;
            return MapByToken.TryGetValue(token, out mapId) ? mapId : null;
        }

        public static string MapIdFromLocation(string location)
        {
            string mapId;
            return MapByToken.TryGetValue(NormalizeToken(location), out mapId) ? mapId : null;
        }

        private static string ReadTextShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                return sr.ReadToEnd();
            }
        }

        public static string FindLatestOutputFile(string logsRoot)
        {
            if (string.IsNullOrWhiteSpace(logsRoot) || !Directory.Exists(logsRoot)) return null;
            try
            {
                string newestFile = null;
                DateTime newestTime = DateTime.MinValue;
                List<string> dirs = new List<string>();
                dirs.Add(logsRoot);
                dirs.AddRange(Directory.GetDirectories(logsRoot, "log_*"));
                foreach (string dir in dirs)
                {
                    foreach (string path in Directory.GetFiles(dir, "*output*.log", SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(path);
                            if (newestFile == null || fi.LastWriteTimeUtc > newestTime)
                            {
                                newestTime = fi.LastWriteTimeUtc;
                                newestFile = path;
                            }
                        }
                        catch { }
                    }
                }
                return newestFile;
            }
            catch { return null; }
        }

        public static bool ContainsRaidEndMarker(string text)
        {
            return !string.IsNullOrEmpty(text) && RaidEndRegex.IsMatch(text);
        }

        public static RaidLifecycleEvent FindLastLifecycleEvent(string text)
        {
            RaidLifecycleEvent best = new RaidLifecycleEvent();
            if (string.IsNullOrEmpty(text)) return best;
            foreach (Match m in PresetRegex.Matches(text))
            {
                string id = MapIdFromPresetToken(m.Groups[1].Value);
                if (id != null && m.Index > best.index) { best.kind = "map"; best.mapId = id; best.index = m.Index; }
            }
            foreach (Match m in LocationRegex.Matches(text))
            {
                string id = MapIdFromLocation(m.Groups[1].Value);
                if (id != null && m.Index > best.index) { best.kind = "map"; best.mapId = id; best.index = m.Index; }
            }
            foreach (Match m in RaidEndRegex.Matches(text))
            {
                if (m.Index > best.index) { best.kind = "end"; best.mapId = ""; best.index = m.Index; }
            }
            return best;
        }

        public static DateTime? LastRaidStartUtc(string logsRoot)
        {
            string newestFile = FindLatestOutputFile(logsRoot);
            if (newestFile == null) return null;
            string text;
            try { text = ReadTextShared(newestFile); }
            catch { return null; }
            RaidLifecycleEvent ev = FindLastLifecycleEvent(text);
            if (ev.kind != "map" || ev.index < 0) return null;
            int lineStart = text.LastIndexOf('\n', Math.Max(0, ev.index - 1));
            lineStart = lineStart < 0 ? 0 : lineStart + 1;
            int lineEnd = text.IndexOf('\n', ev.index);
            if (lineEnd < 0) lineEnd = text.Length;
            if (lineEnd - lineStart < 23) return null;
            DateTime localTime;
            if (!DateTime.TryParseExact(text.Substring(lineStart, 23), "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out localTime)) return null;
            return localTime.ToUniversalTime();
        }

        public static string DetectLatest(string logsRoot, out string presetToken)
        {
            presetToken = null;
            string newestFile = FindLatestOutputFile(logsRoot);
            if (newestFile == null) return null;
            string text;
            try { text = ReadTextShared(newestFile); }
            catch { return null; }

            string lastPreset = null;
            string lastMap = null;
            int latestEvent = -1;
            foreach (Match m in PresetRegex.Matches(text))
            {
                if (m.Index <= latestEvent) continue;
                latestEvent = m.Index;
                lastPreset = m.Groups[1].Value;
                lastMap = MapIdFromPresetToken(lastPreset);
            }
            foreach (Match m in LocationRegex.Matches(text))
            {
                if (m.Index <= latestEvent) continue;
                string id = MapIdFromLocation(m.Groups[1].Value);
                if (id != null) { latestEvent = m.Index; lastMap = id; }
            }
            foreach (Match m in RaidEndRegex.Matches(text))
            {
                if (m.Index <= latestEvent) continue;
                latestEvent = m.Index;
                lastMap = null;
                lastPreset = null;
            }
            presetToken = lastPreset;
            return lastMap;
        }
    }

    internal class RaidLifecycleEvent
    {
        public string kind = "";
        public string mapId = "";
        public int index = -1;
    }

    internal class LiveMapSnapshot
    {
        public long sequence;
        public bool hasFix;
        public string reason = "";
        public string file = "";
        public string capturedAt = "";
        public string mapId = "";
        public string raidId = "";
        public double x, y, z, heading;
        public string error = "";
    }

    internal class LogWatcher : IDisposable
    {
        private readonly object _lock = new object();
        private readonly object _scanSync = new object();
        private readonly Dictionary<string, PushCacheEntry> _cache = new Dictionary<string, PushCacheEntry>(StringComparer.OrdinalIgnoreCase);
        private Thread _thread;
        private volatile bool _stop;
        private volatile bool _readLogs = true;
        private volatile string _logsPath = "";
        private string _logError = "";
        private List<LogEvent> _events = new List<LogEvent>();
        private DateTime _lastDetect = DateTime.MinValue;

        public bool ReadLogs
        {
            get { return _readLogs; }
            set { _readLogs = value; }
        }
        public string LogsPath
        {
            get { return _logsPath; }
        }
        public string LogError
        {
            get { lock (_lock) { return _logError; } }
        }

        public void SetLogsPath(string path)
        {
            lock (_lock)
            {
                _logsPath = path ?? "";
                _cache.Clear();
                _events = new List<LogEvent>();
                _logError = "";
            }
        }

        public List<LogEvent> GetEventsSnapshot()
        {
            if (!_readLogs) return new List<LogEvent>();
            lock (_lock) { return new List<LogEvent>(_events); }
        }

        public static string DetectLogsPath()
        {
            // 1. Running game executable -> sibling Logs directory
            try
            {
                foreach (Process p in Process.GetProcessesByName("EscapeFromTarkov"))
                {
                    try
                    {
                        string exe = p.MainModule.FileName;
                        string dir = Path.GetDirectoryName(exe);
                        string logs = Path.Combine(dir, "Logs");
                        if (Directory.Exists(logs)) return logs;
                        string parentLogs = Path.Combine(Path.GetDirectoryName(dir) ?? "", "Logs");
                        if (Directory.Exists(parentLogs)) return parentLogs;
                    }
                    catch { }
                }
            }
            catch { }

            // 2. Steam libraries
            try
            {
                string steam = "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null) steam = k.GetValue("SteamPath") as string ?? "";
                }
                if (!string.IsNullOrEmpty(steam))
                {
                    List<string> libraries = new List<string>();
                    libraries.Add(steam);
                    string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        string text = File.ReadAllText(vdf, Encoding.UTF8);
                        foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                        {
                            string p = m.Groups[1].Value.Replace("\\\\", "\\");
                            if (!libraries.Contains(p, StringComparer.OrdinalIgnoreCase)) libraries.Add(p);
                        }
                    }
                    foreach (string lib in libraries)
                    {
                        foreach (string suffix in new string[] { @"steamapps\common\Escape from Tarkov\build\Logs", @"steamapps\common\Escape from Tarkov\Logs" })
                        {
                            string candidate = Path.Combine(lib, suffix);
                            if (Directory.Exists(candidate)) return candidate;
                        }
                    }
                }
            }
            catch { }

            // 3. Common standalone / BSG locations and fixed drives
            List<string> common = new List<string>();
            common.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow\Battlestate Games\EscapeFromTarkov\Logs"));
            common.Add(@"C:\Battlestate Games\Escape From Tarkov\Logs");
            common.Add(@"C:\Battlestate Games\EscapeFromTarkov\Logs");
            foreach (string drive in Environment.GetLogicalDrives())
            {
                try
                {
                    common.Add(Path.Combine(drive, @"SteamLibrary\steamapps\common\Escape from Tarkov\build\Logs"));
                    common.Add(Path.Combine(drive, @"SteamLibrary\steamapps\common\Escape from Tarkov\Logs"));
                    common.Add(Path.Combine(drive, @"Steam\steamapps\common\Escape from Tarkov\build\Logs"));
                    common.Add(Path.Combine(drive, @"Steam\steamapps\common\Escape from Tarkov\Logs"));
                    common.Add(Path.Combine(drive, @"Battlestate Games\Escape From Tarkov\Logs"));
                    common.Add(Path.Combine(drive, @"Games\Escape from Tarkov\build\Logs"));
                }
                catch { }
            }
            foreach (string candidate in common)
            {
                try { if (Directory.Exists(candidate)) return candidate; } catch { }
            }
            return "";
        }

        public void Start()
        {
            _thread = new Thread(ScanLoop);
            _thread.IsBackground = true;
            _thread.Start();
        }

        private void ScanLoop()
        {
            while (!_stop)
            {
                try
                {
                    if (_readLogs)
                    {
                        string path = _logsPath;
                        if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                        {
                            if (DateTime.Now - _lastDetect > TimeSpan.FromSeconds(10))
                            {
                                _lastDetect = DateTime.Now;
                                string detected = DetectLogsPath();
                                if (!string.IsNullOrEmpty(detected))
                                {
                                    lock (_lock) { _logsPath = detected; _cache.Clear(); _logError = ""; }
                                }
                                else
                                {
                                    lock (_lock) { _logError = "未找到游戏日志目录。可先启动一次游戏，或由托盘菜单选择日志目录。"; }
                                }
                            }
                        }
                        else
                        {
                            Rescan();
                        }
                    }
                }
                catch (Exception e)
                {
                    lock (_lock) { _logError = "读取日志出错：" + e.Message; }
                }
                for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(100);
            }
        }

        private void Rescan()
        {
            lock (_scanSync) { RescanCore(false); }
        }

        private void RescanCore(bool force)
        {
            string root = _logsPath;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            string[] files;
            try
            {
                files = Directory.GetFiles(root, "*push-notifications*.log", SearchOption.AllDirectories);
            }
            catch (Exception e)
            {
                lock (_lock) { _logError = "无法枚举日志：" + e.Message; }
                return;
            }
            HashSet<string> seen = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            bool changed = false;
            List<string> removed = new List<string>();
            foreach (string file in files)
            {
                try
                {
                    FileInfo fi = new FileInfo(file);
                    string stamp = fi.LastWriteTimeUtc.Ticks.ToString() + ":" + fi.Length.ToString();
                    PushCacheEntry existing;
                    bool known = false;
                    lock (_lock) { known = _cache.TryGetValue(file, out existing); }
                    if (!force && known && existing.Stamp == stamp) continue;
                    List<LogEvent> parsed = ParsePushFile(file);
                    lock (_lock) { _cache[file] = new PushCacheEntry { Stamp = stamp, Events = parsed }; }
                    changed = true;
                }
                catch { }
            }
            lock (_lock)
            {
                foreach (string key in _cache.Keys)
                {
                    if (!seen.Contains(key)) removed.Add(key);
                }
                foreach (string key in removed) _cache.Remove(key);
                if (changed || removed.Count > 0)
                {
                    Dictionary<string, LogEvent> unique = new Dictionary<string, LogEvent>();
                    foreach (PushCacheEntry entry in _cache.Values)
                    {
                        foreach (LogEvent ev in entry.Events)
                        {
                            if (!unique.ContainsKey(ev.id)) unique[ev.id] = ev;
                        }
                    }
                    _events = unique.Values.OrderBy(e => e.ts).ToList();
                }
                _logError = "";
            }
        }

        public List<LogEvent> RefreshNow(out string error)
        {
            error = null;
            string root = _logsPath;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                error = "未找到可用的游戏日志目录，请先在设置里识别或更改路径。";
                lock (_lock) { _logError = error; }
                return new List<LogEvent>();
            }
            try
            {
                lock (_scanSync) { RescanCore(true); }
                lock (_lock)
                {
                    if (!string.IsNullOrEmpty(_logError)) { error = _logError; return new List<LogEvent>(); }
                    return new List<LogEvent>(_events);
                }
            }
            catch (Exception ex)
            {
                error = "重新读取日志失败：" + ex.Message;
                lock (_lock) { _logError = error; }
                return new List<LogEvent>();
            }
        }

        private static DateTime EpochToLocal(long seconds)
        {
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds).ToLocalTime();
        }

        private static string ReadTextShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                return sr.ReadToEnd();
            }
        }

        private static ModeTimeline ParseModeTimeline(string runDir)
        {
            ModeTimeline timeline = new ModeTimeline();
            string[] backends = Directory.GetFiles(runDir, "*backend*.log");
            if (backends.Length == 0) return timeline;
            string text = "";
            try { text = ReadTextShared(backends[0]); }
            catch { return timeline; }
            Regex startRe = new Regex(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\.\d+\|[^\r\n]*?URL: https://gw-(pve|pvp)\.escapefromtarkov\.com/client/game/start\.", RegexOptions.Multiline);
            foreach (Match m in startRe.Matches(text))
            {
                DateTime t;
                if (DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
                {
                    timeline.Segments.Add(new ModeSegment { Time = t, Mode = m.Groups[2].Value });
                }
            }
            timeline.Segments = timeline.Segments.OrderBy(s => s.Time).ToList();
            if (timeline.Segments.Count == 0)
            {
                Dictionary<string, int> counts = new Dictionary<string, int>();
                foreach (Match m in Regex.Matches(text, "gw-(pve|pvp)\\.escapefromtarkov\\.com"))
                {
                    string mode = m.Groups[1].Value;
                    if (!counts.ContainsKey(mode)) counts[mode] = 0;
                    counts[mode]++;
                }
                string best = "";
                int bestCount = 0;
                foreach (KeyValuePair<string, int> kv in counts)
                {
                    if (kv.Value > bestCount) { best = kv.Key; bestCount = kv.Value; }
                }
                timeline.FallbackMode = best;
            }
            return timeline;
        }

        private static List<LogEvent> ParsePushFile(string file)
        {
            List<LogEvent> result = new List<LogEvent>();
            string text;
            try { text = ReadTextShared(file); }
            catch { return result; }
            string runDir = Path.GetDirectoryName(file);
            ModeTimeline timeline = ParseModeTimeline(runDir);
            Regex msgRe = new Regex("\"message\"\\s*:\\s*\\{\\s*\"_id\"\\s*:\\s*\"([^\"]+)\"(.*?)\"templateId\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Singleline);
            Regex tplRe = new Regex("^([0-9a-f]{24})\\s+(.+)$", RegexOptions.Singleline);
            Regex dtRe = new Regex("\"dt\"\\s*:\\s*(\\d+)");
            foreach (Match m in msgRe.Matches(text))
            {
                try
                {
                    string msgId = m.Groups[1].Value;
                    string middle = m.Groups[2].Value;
                    string templateId = m.Groups[3].Value.Trim();
                    Match tm = tplRe.Match(templateId);
                    if (!tm.Success) continue;
                    string kind = tm.Groups[2].Value.Trim();
                    string status = "";
                    if (kind.IndexOf("successMessageText", StringComparison.Ordinal) >= 0) status = "done";
                    else if (kind.Equals("description", StringComparison.Ordinal)) status = "tracked";
                    else if (kind.IndexOf("failMessageText", StringComparison.Ordinal) >= 0) status = "failed";
                    else continue;
                    Match dm = dtRe.Match(middle);
                    if (!dm.Success) continue;
                    long ts = long.Parse(dm.Groups[1].Value, CultureInfo.InvariantCulture);
                    string mode = timeline.ModeAt(EpochToLocal(ts));
                    if (mode != "pvp" && mode != "pve") continue;
                    result.Add(new LogEvent { id = msgId, task = tm.Groups[1].Value, mode = mode, status = status, ts = ts });
                }
                catch { }
            }
            return result;
        }

        public void Dispose()
        {
            _stop = true;
            if (_thread != null)
            {
                try { _thread.Join(1200); } catch { }
            }
        }
    }

    // A failed poll or a partial outage cannot establish an offline period.
    internal sealed class RecoveryWatch
    {
        private bool offline;
        public bool Observe(int status)
        {
            if (status == 1 || status == 3) offline = true;
            if (status != 0 || !offline) return false;
            offline = false;
            return true;
        }
    }

    // Own the notification key so an Explorer restart or lost registration
    // can be detected without relying on private WinForms fields.
    internal sealed class BoardTray : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        private struct Data
        {
            public int size;
            public IntPtr hwnd;
            public int id, flags, message;
            public IntPtr icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string tip;
            public int state, mask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=256)] public string info;
            public int timeout;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string title;
            public int kind;
            public Guid guid;
            public IntPtr balloon;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Key { public int size; public IntPtr hwnd; public int id; public Guid guid; }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool Shell_NotifyIcon(int op,ref Data data);
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref Key key,out Rectangle bounds);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        private readonly int recreated = RegisterWindowMessage("TaskbarCreated");
        private const int Callback = 0x8001;
        private readonly ContextMenuStrip menu;
        private readonly Action restore;
        private Data data;
        private bool disposed, skipUp;
        private volatile bool unavailable;
        public bool Available { get { return !unavailable; } }

        public BoardTray(ContextMenuStrip menu, Action restore)
        {
            this.menu = menu;
            this.restore = restore;
            CreateHandle(new CreateParams { Caption = "塔科夫工具通知区域" });
            data = new Data { size=Marshal.SizeOf(typeof(Data)), hwnd=Handle, id=1,
                flags=7, message=Callback, tip="塔科夫工具 · 单击恢复，右键打开菜单" };
            using (var bmp = new Bitmap(32,32))
            using (var g = Graphics.FromImage(bmp))
            using (var pen = new Pen(Color.FromArgb(29,26,19),3))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.Gold,0,0,31,31);
                g.DrawEllipse(pen,6,6,19,19);
                g.DrawLine(pen,16,2,16,10);
                g.DrawLine(pen,16,21,16,29);
                g.DrawLine(pen,2,16,10,16);
                g.DrawLine(pen,21,16,29,16);
                g.FillEllipse(Brushes.Black,13,13,5,5);
                data.icon = bmp.GetHicon();
            }
            Ensure();
        }
        public bool Ensure()
        {
            if (disposed || data.icon==IntPtr.Zero) return false;
            Key key = new Key { size=Marshal.SizeOf(typeof(Key)), hwnd=Handle, id=1 };
            Rectangle bounds;
            // S_FALSE also means registered (in the overflow area).
            try { if (Shell_NotifyIconGetRect(ref key,out bounds)>=0) return RecordStatus(true); }
            catch (EntryPointNotFoundException) {}
            return RecordStatus(Shell_NotifyIcon(1,ref data) || Shell_NotifyIcon(0,ref data));
        }
        private bool RecordStatus(bool ok)
        {
            bool failed = !ok;
            if (unavailable != failed)
            {
                int error = Marshal.GetLastWin32Error();
                unavailable = failed;
                HelperLog.Write(ok ? "Tray registration restored" : "Tray registration failed, Win32=" + error);
            }
            return ok;
        }
        public void ShowBalloonTip(int timeout,string title,string text,ToolTipIcon kind)
        {
            if (!Ensure()) return;
            Data d=data;
            d.flags=16;
            d.title=title;
            d.info=text;
            d.timeout=timeout;
            d.kind=(int)kind;
            Shell_NotifyIcon(1,ref d);
        }
        protected override void WndProc(ref Message m)
        {
            if (!disposed && m.Msg==recreated && recreated!=0) Ensure();
            if (!disposed && m.Msg==Callback && m.WParam.ToInt64()==1)
            {
                switch (m.LParam.ToInt64())
                {
                    case 0x201: skipUp=false; break;
                    case 0x203: skipUp=true; break;
                    case 0x202: if (!skipUp) restore(); skipUp=false; break;
                    case 0x205:
                        SetForegroundWindow(Handle);
                        menu.Show(Cursor.Position,ToolStripDropDownDirection.AboveLeft);
                        break;
                }
                return;
            }
            base.WndProc(ref m);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            Shell_NotifyIcon(2,ref data);
            DestroyIcon(data.icon);
            DestroyHandle();
            menu.Dispose();
        }
    }

    internal sealed class RecoveryPopup : Form
    {
        private readonly Timer dismiss = new Timer { Interval = 12000 };
        private readonly Font heading = new Font("Microsoft YaHei UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font detail = new Font("Microsoft YaHei UI", 13, FontStyle.Regular, GraphicsUnit.Pixel);

        public RecoveryPopup()
        {
            Text = "塔科夫服务器恢复提醒";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(22, 29, 31);
            ClientSize = new Size(352, 106);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - 18, work.Bottom - Height - 18);
            Cursor = Cursors.Hand;
            dismiss.Tick += delegate { Close(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return cp;
            }
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); dismiss.Start(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Close(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Color green = Color.FromArgb(166, 212, 140);
            using (var edge = new Pen(Color.FromArgb(72, 89, 76))) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
            using (var ink = new SolidBrush(green)) g.FillEllipse(ink, 20, 23, 10, 10);
            TextRenderer.DrawText(g, "塔科夫服务器已恢复在线", heading, new Point(37, 15), Color.WhiteSmoke);
            TextRenderer.DrawText(g, "BSG 官方状态已从离线变为在线", detail, new Point(17, 47), green);
            TextRenderer.DrawText(g, "点击关闭  ·  12 秒后自动消失", detail, new Point(17, 74), Color.Silver);
            TextRenderer.DrawText(g, "×", heading, new Point(316, 12), Color.Silver);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { dismiss.Dispose(); heading.Dispose(); detail.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class CloseChoice : Form
    {
        internal string Choice = "ask";
        private readonly Font titleFont = new Font("Microsoft YaHei UI",19,FontStyle.Bold,GraphicsUnit.Pixel);
        private readonly Font bodyFont = new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel);
        public CloseChoice(Rectangle area)
        {
            Text = "关闭塔科夫工具";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(422, 244);
            Location = new Point(area.Left + (area.Width-Width)/2, area.Top + (area.Height-Height)/2);
            BackColor = Color.FromArgb(20,26,29);
            ForeColor = Color.FromArgb(234,235,225);
            Font = bodyFont;
            Controls.Add(new Label { Text="关闭窗口后怎么做？", Font=titleFont, AutoSize=true, Location=new Point(19,17) });
            Controls.Add(new Label { Text="将记住本次选择。可在“设置 → 关闭窗口时”中修改。", AutoSize=true, ForeColor=Color.Silver, Location=new Point(20,52) });
            AddOption("tray", "最小化到系统托盘", "后台继续提醒，恢复时加载已保存进度", 84);
            AddOption("exit", "直接退出", "关闭窗口并停止后台助手", 142);
            var cancel = new Button { Text="取消", Bounds=new Rectangle(321,202,80,31), FlatStyle=FlatStyle.Flat, DialogResult=DialogResult.Cancel, Cursor=Cursors.Hand };
            cancel.FlatAppearance.BorderSize=0;
            Controls.Add(cancel);
            CancelButton=cancel;
        }
        private void AddOption(string mode,string label,string note,int y)
        {
            var btn=new Button { Name=mode, Text=label, AccessibleDescription=note, FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand,
                TextAlign=ContentAlignment.MiddleLeft, Padding=new Padding(9,0,0,0), Bounds=new Rectangle(20,y,382,48),
                ForeColor=mode=="tray"?Color.FromArgb(251,196,96):ForeColor, BackColor=Color.FromArgb(31,39,42) };
            btn.FlatAppearance.BorderColor=Color.FromArgb(71,82,83);
            btn.FlatAppearance.MouseOverBackColor=Color.FromArgb(49,59,60);
            btn.Paint+=delegate(object sender, PaintEventArgs e) {
                TextRenderer.DrawText(e.Graphics,note,bodyFont,new Rectangle(145,0,225,48),Color.FromArgb(192,201,200),
                    TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            };
            btn.Click+=delegate { Choice=mode; DialogResult=DialogResult.OK; };
            Controls.Add(btn);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using(var p=new Pen(Color.FromArgb(79,88,88))) e.Graphics.DrawRectangle(p,0,0,Width-1,Height-1);
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { titleFont.Dispose(); bodyFont.Dispose(); }
        }
    }

    internal class HelperContext : ApplicationContext
    {
        private readonly bool _noBrowser;
        private readonly bool _noTray;
        private readonly bool _noGameFocus;
        private readonly object _sync = new object();
        private readonly string _baseDir;
        private Control _ui;
        private BoardTray _tray;
        private ContextMenuStrip _menu;
        private ToolStripMenuItem _miShow;
        private ToolStripMenuItem _miLock;
        private ToolStripMenuItem _miReadLogs;
        private ToolStripMenuItem _miSelectLogs;
        private HotkeyWindow _hotkey;
        private HotkeyWindow _mapOnlyHotkey;
        private long _mapOnlyHotkeySeq;
        private Timer _timer;
        private HttpServer _server;
        private LogWatcher _watcher;
        private HelperConfig _config;
        private IntPtr _targetHwnd = IntPtr.Zero;
        private IntPtr _lockedHwnd = IntPtr.Zero;
        private IntPtr _originalExStyle = IntPtr.Zero;
        private bool _locked;
        private bool _hotkeyOk;
        private bool _mapOnlyHotkeyOk;
        private bool _compactWindow = false;
        private int _normalWindowWidth = OverlayLayout.ExpandedWidth;
        private int _normalWindowHeight = OverlayLayout.ExpandedHeight;
        private int _normalWindowX = int.MinValue;
        private int _normalWindowY = int.MinValue;
        private bool _normalWindowMaximized;
        private int _compactWindowWidth = OverlayLayout.Width;
        private int _compactWindowHeight = OverlayLayout.Height;
        private int _compactWindowX = int.MinValue;
        private int _compactWindowY = int.MinValue;
        private bool _compactWindowMaximized;
        private bool _compactGeometryInitialized;
        private bool _geometryApplying;
        private int _positioningClipTop;
        private bool _positioningRegionApplied;
        private IntPtr _focusRegionWindow;
        private Timer _geometryWatchTimer;
        private int _windowOpacity = 100;
        private bool _focusOpacityActive;
        private bool _pureMapMode;
        private string _opacityApplyDebug = "not-called";
        private long _timerTickCount;
        private bool _exiting;
        private readonly object _shotSync = new object();
        private string _shotDir;
        private bool _shotDirFromEnv;
        private bool _shotActive;
        private bool _autoCleanRunning;
        private string _autoCleanLastSummary = "";
        private HashSet<string> _shotBaseline = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private DateTime _shotStartedAt;
        private readonly List<ShotBatchRecord> _shotBatches = new List<ShotBatchRecord>();
        private readonly JavaScriptSerializer _shotBatchJson = new JavaScriptSerializer();
        private static readonly string ShotBatchFile = Path.Combine(HelperPaths.DataDir, "shot-batches.json");
        private Timer _liveMapTimer;
        private Timer _compactWatchTimer;
        private HashSet<string> _liveMapSeen;
        private readonly object _liveMapSync = new object();
        private readonly string _liveMapSession = Guid.NewGuid().ToString("N");
        private long _liveMapSeq;
        private string _activeRaid = "", _activeMap = "";
        private bool _autoEntry;
        private LiveMapSnapshot _liveMapSnapshot = new LiveMapSnapshot();
        private string _raidEndLogFile = "";
        private long _raidEndLogOffset;
        private string _raidEndLogPending = "";
        private string _liveReplayFile = "";
        private long _priceLookupSeq;
        private WikiPriceOverlayForm _priceOverlay;
        private Timer _priceAutoHideTimer;
        private HotkeyWindow _stashHotkey;
        private bool _stashHotkeyOk;
        private long _stashScanSeq;
        private StashPriceOverlayForm _stashOverlay;
        private string _stashLastSummary = "";

        public HelperContext(bool noBrowser, bool noTray, bool noGameFocus)
        {
            _noBrowser = noBrowser;
            _noTray = noTray;
            _noGameFocus = noGameFocus;
            _baseDir = Path.GetDirectoryName(Application.ExecutablePath) ?? AppDomain.CurrentDomain.BaseDirectory;
            _shotDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escape from Tarkov", "Screenshots");
            string shotOverride = Environment.GetEnvironmentVariable("TARKOV_QUEST_OPS_SCREENSHOT_DIR");
            if (!string.IsNullOrEmpty(shotOverride) && Directory.Exists(shotOverride))
            {
                _shotDir = shotOverride;
                _shotDirFromEnv = true;
            }
            LoadShotBatches();
            _ui = new Control();
            IntPtr unused = _ui.Handle;
        }

        private string DetectScreenshotDirectoryFallback()
        {
            List<string> batchHints = new List<string>();
            foreach (ShotBatchRecord batch in _shotBatches)
            {
                if (batch != null && batch.files != null) batchHints.AddRange(batch.files);
            }
            string logs = _config != null ? (_config.LogsPath ?? "") : "";
            if (string.IsNullOrEmpty(logs) || !Directory.Exists(logs))
            {
                try { logs = LogWatcher.DetectLogsPath(); } catch { logs = ""; }
            }
            return ScreenshotDirLocator.Detect("", batchHints, logs);
        }

        private bool EnsureScreenshotDirectory()
        {
            if (_shotDirFromEnv && Directory.Exists(_shotDir)) return true;
            string configured = (_config != null && _config.ScreenshotDir != null) ? _config.ScreenshotDir.Trim().Trim('"') : "";
            if (!string.IsNullOrEmpty(configured))
            {
                try
                {
                    if (Directory.Exists(configured))
                    {
                        _shotDir = Path.GetFullPath(configured);
                        return true;
                    }
                }
                catch { }
            }

            string detected = DetectScreenshotDirectoryFallback();
            string initial = !string.IsNullOrEmpty(configured)
                ? configured
                : (!string.IsNullOrEmpty(detected) ? detected : ScreenshotDirLocator.DefaultPath());
            using (ScreenshotDirectoryDialog dialog = new ScreenshotDirectoryDialog(initial, detected))
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    HelperLog.Write("Screenshot directory setup cancelled");
                    return false;
                }
                string chosen = dialog.SelectedPath;
                _shotDir = chosen;
                _config.ScreenshotDir = chosen;
                ConfigStore.Save(_config);
                HelperLog.Write("Screenshot directory configured, dir=" + chosen);
            }
            return true;
        }

        private static long UnixNowSeconds()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        public bool ScreenshotDirExists
        {
            get
            {
                try { string dir = _shotDir; return !string.IsNullOrEmpty(dir) && Directory.Exists(dir); }
                catch { return false; }
            }
        }

        public string ScreenshotDirProblem
        {
            get
            {
                string dir = _shotDir;
                if (string.IsNullOrWhiteSpace(dir)) return "尚未设置游戏截图目录";
                try
                {
                    if (!Directory.Exists(dir)) return "目录不存在或不可用：" + dir;
                }
                catch (Exception ex) { return "无法访问截图目录：" + ex.Message; }
                return "";
            }
        }

        public bool ScreenshotDirValid { get { return string.IsNullOrEmpty(ScreenshotDirProblem); } }

        private static string DescribeLogsDirectoryProblem(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "尚未识别到游戏日志目录";
            string full;
            try { full = Path.GetFullPath(path.Trim().Trim('"')); }
            catch (Exception ex) { return "日志路径无效：" + ex.Message; }
            try
            {
                if (!Directory.Exists(full)) return "目录不存在：" + full;
            }
            catch (Exception ex) { return "无法访问日志目录：" + ex.Message; }
            try
            {
                bool hasBackend = false, hasPush = false;
                foreach (string file in Directory.EnumerateFiles(full, "*.log", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileName(file);
                    if (name.IndexOf("backend", StringComparison.OrdinalIgnoreCase) >= 0) hasBackend = true;
                    if (name.IndexOf("push-notifications", StringComparison.OrdinalIgnoreCase) >= 0) hasPush = true;
                    if (hasBackend && hasPush) break;
                }
                if (!hasBackend && !hasPush) return "目录里没有找到 EFT 日志文件（backend / push-notifications）";
                if (!hasBackend) return "目录里没有找到 backend 日志";
                if (!hasPush) return "目录里没有找到 push-notifications 日志";
                return "";
            }
            catch (Exception ex) { return "无法读取日志目录：" + ex.Message; }
        }

        public string LogsPathProblem { get { return DescribeLogsDirectoryProblem(LogsPath); } }
        public bool LogsPathValid { get { return string.IsNullOrEmpty(LogsPathProblem); } }

        private static string NormalizeSelectedLogsPath(string path, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(path)) { error = "请选择或输入游戏日志目录。"; return ""; }
            string full;
            try { full = Path.GetFullPath(path.Trim().Trim('"')); }
            catch (Exception ex) { error = "日志目录路径无效：" + ex.Message; return ""; }
            try
            {
                if (!Directory.Exists(full)) { error = "选择的日志目录不存在：" + full; return ""; }
                string[] nested = new string[]
                {
                    Path.Combine(full, "build", "Logs"),
                    Path.Combine(full, "Logs"),
                    Path.Combine(full, "Escape from Tarkov", "build", "Logs"),
                    Path.Combine(full, "Escape from Tarkov", "Logs")
                };
                foreach (string candidate in nested)
                {
                    try { if (Directory.Exists(candidate)) { full = Path.GetFullPath(candidate); break; } }
                    catch { }
                }
            }
            catch (Exception ex) { error = "日志目录路径无效：" + ex.Message; return ""; }
            string problem = DescribeLogsDirectoryProblem(full);
            if (!string.IsNullOrEmpty(problem)) { error = problem; return ""; }
            return full;
        }

        private bool SetLogsDirectory(string full, string source, out string error)
        {
            error = null;
            if (_watcher == null) { error = "日志监视器尚未启动。"; return false; }
            if (_config == null) { error = "配置尚未加载。"; return false; }
            string problem = DescribeLogsDirectoryProblem(full);
            if (!string.IsNullOrEmpty(problem)) { error = problem; return false; }
            string previous = _watcher.LogsPath;
            _watcher.SetLogsPath(full);
            _config.LogsPath = full;
            ConfigStore.Save(_config);
            HelperLog.Write("Logs directory changed from=" + (previous ?? "") + " to=" + full + ", source=" + source);
            return true;
        }

        public bool AutoDetectLogsFolder(out string error)
        {
            error = null;
            string detected;
            try { detected = LogWatcher.DetectLogsPath(); }
            catch (Exception ex) { error = "自动识别日志目录失败：" + ex.Message; return false; }
            if (string.IsNullOrWhiteSpace(detected))
            {
                error = "未自动识别到游戏日志目录，请点“更改路径”选择 Escape from Tarkov 的 build\\Logs 或 Logs 目录。";
                return false;
            }
            string localError;
            string full = NormalizeSelectedLogsPath(detected, out localError);
            if (!string.IsNullOrEmpty(localError)) { error = "自动识别到的日志目录不可用：" + localError; return false; }
            return SetLogsDirectory(full, "auto-detect", out error);
        }

        public bool AutoDetectScreenshotDirectory(out string error)
        {
            error = null;
            try
            {
                lock (_shotSync)
                {
                    if (_shotActive) { error = "正在监听截图，请先停止截图。"; return false; }
                }
                string detected = DetectScreenshotDirectoryFallback();
                string full = "";
                if (!string.IsNullOrWhiteSpace(detected))
                {
                    try { full = Path.GetFullPath(detected.Trim().Trim('"')); }
                    catch { full = ""; }
                }
                if (string.IsNullOrEmpty(full) || !Directory.Exists(full))
                {
                    error = "未自动识别到游戏截图目录，请点“更改路径”选择 Screenshots 目录。";
                    return false;
                }
                lock (_shotSync)
                {
                    if (_shotActive) { error = "正在监听截图，请先停止截图。"; return false; }
                    string previous = _shotDir ?? "";
                    _shotDir = full;
                    _shotDirFromEnv = false;
                    _shotBaseline = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    _config.ScreenshotDir = full;
                    ConfigStore.Save(_config);
                    HelperLog.Write("Screenshot directory auto-detected from=" + previous + " to=" + full);
                }
                return true;
            }
            catch (Exception ex) { error = "自动识别截图目录失败：" + ex.Message; return false; }
        }

        public bool AutoCleanScreenshots
        {
            get { lock (_shotSync) { return _config != null && _config.AutoCleanScreenshots; } }
        }

        public int AutoCleanIntervalSeconds
        {
            get { lock (_shotSync) { return _config == null ? 3600 : HelperConfig.NormalizeAutoCleanInterval(_config.AutoCleanIntervalSeconds); } }
        }

        public int PriceDisplayMilliseconds
        {
            get { lock (_shotSync) { return _config == null ? 1000 : HelperConfig.NormalizePriceDisplayMilliseconds(_config.PriceDisplayMilliseconds); } }
        }

        public bool StashHotkeyOk { get { return _stashHotkeyOk; } }
        public string StashPriceSummary { get { return _stashLastSummary ?? ""; } }
        public bool StashPriceActive { get { return _stashOverlay != null && !_stashOverlay.IsDisposed && _stashOverlay.Visible; } }

        public bool SetPriceDisplayMilliseconds(int milliseconds, out string error)
        {
            error = null;
            if (milliseconds < 500 || milliseconds > 10000)
            {
                error = "价格浮窗显示时间需在 0.5 到 10 秒之间。";
                return false;
            }
            int normalized = HelperConfig.NormalizePriceDisplayMilliseconds(milliseconds);
            try
            {
                lock (_shotSync)
                {
                    if (_config == null) { error = "配置尚未加载。"; return false; }
                    _config.PriceDisplayMilliseconds = normalized;
                    ConfigStore.Save(_config);
                }
                HelperLog.Write("Price display duration changed, milliseconds=" + normalized.ToString(CultureInfo.InvariantCulture));
                return true;
            }
            catch (Exception ex)
            {
                error = "保存价格浮窗显示时间失败：" + ex.Message;
                return false;
            }
        }

        public long AutoCleanLastRunUtc
        {
            get { lock (_shotSync) { return _config == null ? 0L : Math.Max(0L, _config.AutoCleanLastRunUtc); } }
        }

        public long AutoCleanNextRunUtc
        {
            get
            {
                lock (_shotSync)
                {
                    if (_config == null || !_config.AutoCleanScreenshots) return 0L;
                    long last = _config.AutoCleanLastRunUtc;
                    if (last <= 0) return 0L;
                    return last + HelperConfig.NormalizeAutoCleanInterval(_config.AutoCleanIntervalSeconds);
                }
            }
        }

        public string AutoCleanLastSummary
        {
            get { lock (_shotSync) { return _autoCleanLastSummary ?? ""; } }
        }

        public bool SelectScreenshotDirectoryFromSettings(out string error)
        {
            error = null;
            string localError = null;
            try
            {
                if (_ui == null || _ui.IsDisposed)
                {
                    error = "助手界面不可用，无法打开目录选择窗口。";
                    return false;
                }
                _ui.Invoke((Action)delegate
                {
                    try
                    {
                        lock (_shotSync)
                        {
                            if (_shotActive)
                            {
                                localError = "正在监听截图。请先点“停止截图”，再更改截图目录。";
                                return;
                            }
                        }
                        string detected = DetectScreenshotDirectoryFallback();
                        using (ScreenshotDirectoryDialog dialog = new ScreenshotDirectoryDialog(_shotDir, detected, false))
                        {
                            if (dialog.ShowDialog() != DialogResult.OK) return;
                            string chosen = dialog.SelectedPath;
                            if (string.IsNullOrEmpty(chosen)) { localError = "没有选择截图目录。"; return; }
                            string full;
                            try { full = Path.GetFullPath(chosen); }
                            catch (Exception ex) { localError = "截图目录路径无效：" + ex.Message; return; }
                            if (!Directory.Exists(full)) { localError = "选择的截图目录不存在：" + full; return; }
                            lock (_shotSync)
                            {
                                if (_shotActive)
                                {
                                    localError = "正在监听截图。请先点“停止截图”，再更改截图目录。";
                                    return;
                                }
                                string previous = _shotDir ?? "";
                                _shotDir = full;
                                _shotDirFromEnv = false;
                                _shotBaseline = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                _config.ScreenshotDir = full;
                                ConfigStore.Save(_config);
                                HelperLog.Write("Screenshot directory changed from=" + previous + " to=" + full);
                            }
                        }
                    }
                    catch (Exception ex) { localError = "更改截图目录失败：" + ex.Message; }
                });
                error = localError;
            }
            catch (Exception ex)
            {
                error = "无法更改截图目录：" + ex.Message;
                return false;
            }
            return string.IsNullOrEmpty(error);
        }

        public bool SelectLogsFolderFromSettings(out string error)
        {
            error = null;
            string localError = null;
            try
            {
                if (_ui == null || _ui.IsDisposed)
                {
                    error = "助手界面不可用，无法打开目录选择窗口。";
                    return false;
                }
                _ui.Invoke((Action)delegate
                {
                    try
                    {
                        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                        {
                            dialog.Description = "选择 Escape from Tarkov 的 Logs 目录（通常为 ...\\build\\Logs 或 ...\\Escape From Tarkov\\Logs）";
                            dialog.ShowNewFolderButton = false;
                            try
                            {
                                string current = LogsPath;
                                if (!string.IsNullOrEmpty(current) && Directory.Exists(current)) dialog.SelectedPath = current;
                            }
                            catch { }
                            if (dialog.ShowDialog() != DialogResult.OK) return;
                            string full = NormalizeSelectedLogsPath(dialog.SelectedPath, out localError);
                            if (!string.IsNullOrEmpty(localError)) return;
                            SetLogsDirectory(full, "dialog", out localError);
                        }
                    }
                    catch (Exception ex) { localError = "更改日志目录失败：" + ex.Message; }
                });
                error = localError;
            }
            catch (Exception ex)
            {
                error = "无法更改日志目录：" + ex.Message;
                return false;
            }
            return string.IsNullOrEmpty(error);
        }

        public bool SetAutoCleanScreenshots(bool enabled, int intervalSeconds, out string error)
        {
            error = null;
            int interval = HelperConfig.NormalizeAutoCleanInterval(intervalSeconds);
            lock (_shotSync)
            {
                if (_config == null) { error = "配置尚未加载。"; return false; }
                bool wasEnabled = _config.AutoCleanScreenshots;
                int previousInterval = HelperConfig.NormalizeAutoCleanInterval(_config.AutoCleanIntervalSeconds);
                if (enabled)
                {
                    if (!wasEnabled || previousInterval != interval || _config.AutoCleanLastRunUtc <= 0)
                    {
                        _config.AutoCleanLastRunUtc = UnixNowSeconds();
                        _autoCleanLastSummary = "";
                    }
                    _config.AutoCleanScreenshots = true;
                    _config.AutoCleanIntervalSeconds = interval;
                }
                else
                {
                    _config.AutoCleanScreenshots = false;
                    _config.AutoCleanIntervalSeconds = interval;
                    _autoCleanLastSummary = "";
                }
                ConfigStore.Save(_config);
                HelperLog.Write("Auto screenshot cleanup setting: enabled=" + _config.AutoCleanScreenshots + ", intervalSeconds=" + interval + ", lastRunUtc=" + _config.AutoCleanLastRunUtc);
            }
            return true;
        }

        private void CheckAutoCleanSchedule()
        {
            if (_config == null) return;
            long now = UnixNowSeconds();
            lock (_shotSync)
            {
                if (!_config.AutoCleanScreenshots) return;
                int interval = HelperConfig.NormalizeAutoCleanInterval(_config.AutoCleanIntervalSeconds);
                if (_config.AutoCleanLastRunUtc <= 0)
                {
                    _config.AutoCleanLastRunUtc = now;
                    ConfigStore.Save(_config);
                    return;
                }
                if (_config.AutoCleanLastRunUtc + interval > now) return;
                // Do not discard an active batch. Restart the interval instead of
                // deleting the batch as soon as the user clicks Stop.
                if (_shotActive)
                {
                    _config.AutoCleanLastRunUtc = now;
                    _autoCleanLastSummary = "正在采集截图，本轮已跳过";
                    ConfigStore.Save(_config);
                    return;
                }
                if (_autoCleanRunning) return;
                _autoCleanRunning = true;
                _config.AutoCleanLastRunUtc = now;
                ConfigStore.Save(_config);
            }
            ThreadPool.QueueUserWorkItem(delegate { RunAutoCleanWorker(); });
        }

        private void RunAutoCleanWorker()
        {
            int deleted = 0;
            int failed = 0;
            long bytes = 0;
            string error = "";
            bool ok = false;
            try { ok = ClearScreenshotsCore(out deleted, out bytes, out failed, out error); }
            catch (Exception ex) { error = ex.Message; }
            string summary = ok ? "已清理 " + deleted + " 张截图" : "清理失败：" + (string.IsNullOrEmpty(error) ? "未知错误" : error);
            lock (_shotSync)
            {
                _autoCleanRunning = false;
                _autoCleanLastSummary = DateTime.Now.ToString("MM-dd HH:mm") + " " + summary;
            }
            HelperLog.Write("Auto screenshot cleanup finished, ok=" + ok + ", deleted=" + deleted + ", bytes=" + bytes + ", failed=" + failed + ", error=" + (error ?? ""));
        }

        public bool Start()
        {
            _config = ConfigStore.Load();
            _display = new GameDisplay(new DesktopModes(),HelperPaths.DataDir);
            _display.Changed=FitAfterDisplayChange;
            _windowOpacity = Math.Max(20, Math.Min(100, _config.WindowOpacity));
            UpdateService.InstallReady -= OnUpdateInstallReady;
            UpdateService.InstallReady += OnUpdateInstallReady;
            if (!EnsureScreenshotDirectory()) return false;
            try
            {
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                _normalWindowWidth = _config.NormalWindowWidth >= 220 ? _config.NormalWindowWidth : OverlayLayout.ExpandedWidth;
                _normalWindowHeight = _config.NormalWindowHeight >= 160 ? _config.NormalWindowHeight : OverlayLayout.ExpandedHeight;
                _normalWindowX = _config.NormalWindowX == int.MinValue ? work.Left + OverlayLayout.MarginLeft : _config.NormalWindowX;
                _normalWindowY = _config.NormalWindowY == int.MinValue ? work.Top + OverlayLayout.MarginTop : _config.NormalWindowY;
                Rectangle normalRect = FitWindowRectangle(_normalWindowX, _normalWindowY, _normalWindowWidth, _normalWindowHeight);
                _normalWindowX = normalRect.X;
                _normalWindowY = normalRect.Y;
                _normalWindowWidth = normalRect.Width;
                _normalWindowHeight = normalRect.Height;
                _normalWindowMaximized = _config.NormalWindowMaximized;

                _compactWindowWidth = _config.CompactWindowWidth >= 220 ? _config.CompactWindowWidth : OverlayLayout.Width;
                _compactWindowHeight = _config.CompactWindowHeight >= 160 ? _config.CompactWindowHeight : OverlayLayout.Height;
                _compactGeometryInitialized = _config.CompactWindowX != int.MinValue && _config.CompactWindowY != int.MinValue;
                _compactWindowX = _compactGeometryInitialized ? _config.CompactWindowX : _normalWindowX;
                _compactWindowY = _compactGeometryInitialized ? _config.CompactWindowY : _normalWindowY;
                Rectangle compactRect = FitWindowRectangle(_compactWindowX, _compactWindowY, _compactWindowWidth, _compactWindowHeight);
                _compactWindowX = compactRect.X;
                _compactWindowY = compactRect.Y;
                _compactWindowWidth = compactRect.Width;
                _compactWindowHeight = compactRect.Height;
                _compactWindowMaximized = _compactGeometryInitialized && _config.CompactWindowMaximized;
            }
            catch { }
            _watcher = new LogWatcher();
            _watcher.ReadLogs = _config.ReadLogs;
            string logs = "";
            try { if (!string.IsNullOrEmpty(_config.LogsPath) && Directory.Exists(_config.LogsPath)) logs = _config.LogsPath; } catch { }
            if (string.IsNullOrEmpty(logs)) logs = LogWatcher.DetectLogsPath();
            _watcher.SetLogsPath(logs);
            if (!string.IsNullOrEmpty(logs) && logs != _config.LogsPath)
            {
                _config.LogsPath = logs;
                ConfigStore.Save(_config);
            }
            _watcher.Start();

            _server = new HttpServer(this);
            if (!_server.Start())
            {
                MessageBox.Show("无法启动本地悬浮窗服务（端口 31777-31786 都被占用）。", "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Error);
                ExitThread();
                return false;
            }

            TaskCatalog.Start();
            SetupHotkey();

            if (!_noTray) SetupTray();

            _timer = new Timer();
            _timer.Interval = 500;
            _timer.Tick += TimerTick;
            _timer.Start();
            StartLiveMapWatcher();
            StartGeometryWatch();
            try
            {
                string priceLogsRoot = _watcher != null ? _watcher.LogsPath : "";
                ThreadPool.QueueUserWorkItem(delegate { ItemPriceService.Warmup(priceLogsRoot); });
            }
            catch { }

            HelperLog.Write("Start ready, port=" + _server.Port + ", noBrowser=" + _noBrowser + ", noTray=" + _noTray + ", dataDir=" + HelperPaths.DataDir + ", cwd=" + Environment.CurrentDirectory);
            if (!_noBrowser) LaunchBrowser();
            HelperLog.Write("Start LaunchBrowser returned");

            return true;
        }

        private IntPtr _boardWindow;
        private bool _choosingClose;
        private CloseChoice _choiceDialog;
        public bool TrayAvailable { get { return _tray != null && _tray.Available; } }
        public string CloseMode { get { return _config.CloseMode; } }
        public bool StashTimed { get { return _config.StashTimed; } }
        public int StashSeconds { get { return _config.StashSeconds; } }
        private System.Windows.Forms.Timer _stashTimer;
        private void StopStashTimer()
        {
            var old = _stashTimer;
            _stashTimer = null;
            if (old != null) { old.Stop(); old.Dispose(); }
        }
        private void RestartStashTimer()
        {
            StopStashTimer();
            if (!StashTimed || !StashPriceActive) return;
            var timer = new System.Windows.Forms.Timer { Interval = StashSeconds * 1000 };
            _stashTimer = timer;
            timer.Tick += delegate {
                if (_stashTimer == timer) CloseStashOverlayForm("timeout");
            };
            timer.Start();
        }
        public bool SaveStashTime(bool timed,int seconds)
        {
            if(seconds<1 || seconds>600) return false;
            if(_ui.InvokeRequired) return (bool)_ui.Invoke(new Func<bool,int,bool>(SaveStashTime),timed,seconds);
            bool oldMode=StashTimed;
            int oldSeconds=StashSeconds;
            _config.StashTimed=timed;
            _config.StashSeconds=seconds;
            if(ConfigStore.Save(_config)) { RestartStashTimer(); return true; }
            _config.StashTimed=oldMode;
            _config.StashSeconds=oldSeconds;
            return false;
        }
        private GameDisplay _display;
        private double FocusScale
        {
            get
            {
                if (_display==null || _display.Scale==1 || _targetHwnd==IntPtr.Zero) return 1;
                return Screen.FromHandle(_targetHwnd).Primary ? _display.Scale : 1;
            }
        }
        public object DisplayStatus(bool choices)
        {
            if(choices && _ui.InvokeRequired)
                return _ui.Invoke((Func<object>)(()=>DisplayStatus(true)));
            return _display.Info(choices,FocusScale);
        }
        public string SetDisplayMode(string target)
        {
            if(_ui.InvokeRequired)return (string)_ui.Invoke((Func<string>)(()=>SetDisplayMode(target)));
            return target.StartsWith("off:",StringComparison.Ordinal) ? _display.Configure(false,target.Substring(4)) : _display.Configure(target!="off",target);
        }
        private void FitAfterDisplayChange()
        {
            if(_exiting)return;
            _pendingGeometry=true;
            if(_targetHwnd!=IntPtr.Zero) ApplyPendingLayout(_targetHwnd);
        }

        public bool RaidAuto { get { return _config.RaidAuto; } }
        public bool SaveRaidAuto(bool enabled)
        {
            if (_ui.InvokeRequired) return (bool)_ui.Invoke(new Func<bool,bool>(SaveRaidAuto),enabled);
            bool old = _config.RaidAuto;
            _config.RaidAuto = enabled;
            if (ConfigStore.Save(_config)) return true;
            _config.RaidAuto = old;
            return false;
        }
        public bool SaveCloseMode(string mode)
        {
            if (!HelperConfig.ValidCloseMode(mode)) return false;
            if (_ui.InvokeRequired) return (bool)_ui.Invoke(new Func<string,bool>(SaveCloseMode),mode);
            string old = _config.CloseMode;
            _config.CloseMode = mode;
            if (ConfigStore.Save(_config)) return true;
            _config.CloseMode = old;
            return false;
        }
        public void RequestShow()
        {
            if (!_exiting && !_ui.IsDisposed) _ui.BeginInvoke((Action)ShowOverlay);
        }
        private static bool IsBoard(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            var name = new StringBuilder(128);
            GetClassName(hwnd, name, name.Capacity);
            if (name.ToString() != "Chrome_WidgetWin_1") return false;
            GetWindowText(hwnd, name, name.Capacity);
            return name.ToString().Trim() == "塔科夫工具";
        }
        private void OnBoardClosed()
        {
            if (_choosingClose || _exiting) return;
            _choosingClose = true;
            try
            {
                string mode = CloseMode;
                if (mode == "ask")
                {
                    Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
                    using (var dialog = new CloseChoice(work))
                    {
                        _choiceDialog = dialog;
                        var result = dialog.ShowDialog();
                        _choiceDialog = null;
                        if (_exiting) return;
                        if (result != DialogResult.OK) { ShowOverlay(); return; }
                        mode = dialog.Choice;
                        if (!SaveCloseMode(mode))
                        {
                            MessageBox.Show("未能保存关闭偏好，下次关闭时会再次询问。","塔科夫工具");
                        }
                    }
                }
                if (mode == "exit") { ExitApplication(); return; }
                CheckTray();
            }
            finally { _choiceDialog = null; _choosingClose = false; }
        }

        private void SetupTray()
        {
            _menu = new ContextMenuStrip();
            _miShow = new ToolStripMenuItem("显示任务板");
            _miShow.Click += delegate { ShowOverlay(); };
            _miLock = new ToolStripMenuItem("锁定鼠标 (" + HotkeyText + ")");
            _miLock.Click += delegate { ToggleLockFromUi(); };
            _miReadLogs = new ToolStripMenuItem("读取游戏日志 - 自动同步");
            _miReadLogs.Checked = _config.ReadLogs;
            _miReadLogs.Click += delegate { ToggleReadLogsFromUi(); };
            _miSelectLogs = new ToolStripMenuItem("选择游戏日志目录...");
            _miSelectLogs.Click += delegate { SelectLogsFolderFromUi(); };
            ToolStripMenuItem miExit = new ToolStripMenuItem("退出助手");
            miExit.Click += delegate { ExitApplication(); };
            _menu.Items.Add(_miShow);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miLock);
            _menu.Items.Add(_miReadLogs);
            _menu.Items.Add(_miSelectLogs);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(miExit);
            _tray = new BoardTray(_menu, RequestShow);
        }

        private void CheckTray()
        {
            if (_tray == null || _exiting) return;
            _tray.Ensure();
        }

        private void SetupHotkey()
        {
            try
            {
                _hotkey = new HotkeyWindow();
                _hotkey.HotkeyPressed += delegate { ToggleLockFromUi(); };
                uint modifiers = _config != null ? _config.HotkeyModifiers : HotkeyWindow.DefaultModifiers;
                int key = _config != null ? _config.HotkeyKey : HotkeyWindow.DefaultKey;
                if (!HotkeyWindow.IsValidGesture(modifiers, key))
                {
                    modifiers = HotkeyWindow.DefaultModifiers;
                    key = HotkeyWindow.DefaultKey;
                }
                _hotkeyOk = _hotkey.Register(modifiers, key);
                HelperLog.Write("Hotkey lock=" + HotkeyWindow.Format(modifiers, key) + " registered=" + _hotkeyOk);
                _mapOnlyHotkey = new HotkeyWindow();
                _mapOnlyHotkey.HotkeyPressed += delegate { Interlocked.Increment(ref _mapOnlyHotkeySeq); };
                uint mapModifiers = _config != null ? _config.MapOnlyHotkeyModifiers : HotkeyWindow.DefaultMapOnlyModifiers;
                int mapKey = _config != null ? _config.MapOnlyHotkeyKey : HotkeyWindow.DefaultMapOnlyKey;
                if (!HotkeyWindow.IsValidGesture(mapModifiers, mapKey))
                {
                    mapModifiers = HotkeyWindow.DefaultMapOnlyModifiers;
                    mapKey = HotkeyWindow.DefaultMapOnlyKey;
                }
                if (mapModifiers == modifiers && mapKey == key) mapModifiers |= HotkeyWindow.MOD_SHIFT;
                _mapOnlyHotkeyOk = _mapOnlyHotkey.Register(mapModifiers, mapKey);
                HelperLog.Write("Hotkey mapOnly=" + HotkeyWindow.Format(mapModifiers, mapKey) + " registered=" + _mapOnlyHotkeyOk);
                _stashHotkey = new HotkeyWindow();
                _stashHotkey.HotkeyPressed += delegate { HideStashPriceOverlayUi("hotkey"); };
                _stashHotkeyOk = _stashHotkey.Register(StashHotkeyModifiers, StashHotkeyKey);
                HelperLog.Write("Hotkey stashPrices=" + StashHotkeyText + " registered=" + _stashHotkeyOk);
            }
            catch (Exception ex)
            {
                _hotkeyOk = false;
                HelperLog.Write("Hotkey setup failed: " + ex.Message);
            }
        }

        public uint StashHotkeyModifiers { get { return _config.StashHotkeyModifiers; } }
        public int StashHotkeyKey { get { return _config.StashHotkeyKey; } }
        public string StashHotkeyText { get { return HotkeyWindow.Format(StashHotkeyModifiers, StashHotkeyKey); } }
        private readonly RecoveryWatch _recovery = new RecoveryWatch();
        private RecoveryPopup _recoveryPopup;
        public bool RecoveryEnabled { get { return _config.RecoveryEnabled; } }
        public bool SetRecoveryEnabled(bool enabled)
        {
            bool saved = false;
            _ui.Invoke((Action)delegate {
                bool before = RecoveryEnabled;
                _config.RecoveryEnabled = enabled;
                saved = ConfigStore.Save(_config);
                if (!saved) { _config.RecoveryEnabled = before; return; }
                if (!enabled && _recoveryPopup != null) _recoveryPopup.Close();
            });
            return saved;
        }

        private void CheckRecovery(int status)
        {
            if (!_recovery.Observe(status) || !RecoveryEnabled || _exiting) return;
            try
            {
                if (_recoveryPopup != null) _recoveryPopup.Close();
                _recoveryPopup = new RecoveryPopup();
                _recoveryPopup.FormClosed += delegate { _recoveryPopup = null; };
                _recoveryPopup.Show();
            }
            catch (Exception ex) { HelperLog.Write("Recovery popup: " + ex.Message); }
            try { System.Media.SystemSounds.Asterisk.Play(); }
            catch (Exception ex) { HelperLog.Write("Recovery sound: " + ex.Message); }
        }

        public string MapMouseButtons { get { return _config.MapMouseButtons; } }
        public void SetMapButtons(string buttons)
        {
            _ui.Invoke((Action)delegate {
                _config.MapMouseButtons = buttons;
                ConfigStore.Save(_config);
            });
        }
        public string StashTraderColor { get { return _config.StashTraderColor; } }
        public string StashFleaColor { get { return _config.StashFleaColor; } }

        public void SetStashColors(string trader, string flea)
        {
            if (!HelperConfig.ValidColor(trader) || !HelperConfig.ValidColor(flea))
                throw new ArgumentException("请选择有效的颜色。");
            _ui.Invoke((Action)delegate {
                _config.StashTraderColor = trader;
                _config.StashFleaColor = flea;
                ConfigStore.Save(_config);
                if (_stashOverlay != null && !_stashOverlay.IsDisposed) _stashOverlay.SetColors(trader, flea);
            });
        }

        public bool SetHotkey(uint modifiers, int key, out string error)
        {
            error = null;
            HotkeyWindow target = _hotkey;
            if (target == null) { error = "快捷键模块尚未就绪。"; return false; }
            if (_config == null) { error = "配置尚未就绪。"; return false; }
            if (!HotkeyWindow.IsValidGesture(modifiers, key))
            {
                error = "快捷键至少需要 Ctrl、Alt 或 Win 之一，再搭配一个主键；F1–F12 可以单独使用。";
                return false;
            }
            if (modifiers == MapOnlyHotkeyModifiers && key == MapOnlyHotkeyKey)
            {
                error = "不能与“定位模式：切换专注模式”的快捷键相同。";
                return false;
            }
            if (modifiers == StashHotkeyModifiers && key == StashHotkeyKey)
            {
                error = "不能与关闭仓库标价的快捷键相同。";
                return false;
            }
            bool registerOk = false;
            try
            {
                _ui.Invoke((Action)delegate { registerOk = target.Register(modifiers, key); });
            }
            catch (Exception ex)
            {
                _hotkeyOk = target.Registered;
                error = "设置快捷键失败：" + ex.Message;
                return false;
            }
            _hotkeyOk = target.Registered;
            if (!registerOk)
            {
                error = "这个快捷键无法注册，可能已被其他程序或 Windows 占用。当前仍使用：" + HotkeyText + "。";
                if (!_hotkeyOk) error = error + " 旧快捷键恢复失败，请重新设置或使用托盘菜单手动锁定/解锁。";
                HelperLog.Write("Hotkey change failed, requested=" + HotkeyWindow.Format(modifiers, key) + ", current=" + HotkeyText + ", registered=" + _hotkeyOk);
                return false;
            }
            _config.HotkeyModifiers = modifiers;
            _config.HotkeyKey = key;
            ConfigStore.Save(_config);
            UpdateTrayTextOnUi();
            HelperLog.Write("Hotkey changed, shortcut=" + HotkeyWindow.Format(modifiers, key));
            return true;
        }

        public bool SetMapOnlyHotkey(uint modifiers, int key, out string error)
        {
            error = null;
            HotkeyWindow target = _mapOnlyHotkey;
            if (target == null) { error = "快捷键模块尚未就绪。"; return false; }
            if (_config == null) { error = "配置尚未就绪。"; return false; }
            if (!HotkeyWindow.IsValidGesture(modifiers, key))
            {
                error = "快捷键至少需要 Ctrl、Alt 或 Win 之一，再搭配一个主键；F1–F12 可以单独使用。";
                return false;
            }
            if (modifiers == HotkeyModifiers && key == HotkeyKey)
            {
                error = "不能与“鼠标锁定 / 解锁”的快捷键相同。";
                return false;
            }
            if (modifiers == StashHotkeyModifiers && key == StashHotkeyKey)
            {
                error = "不能与关闭仓库标价的快捷键相同。";
                return false;
            }
            bool registerOk = false;
            try
            {
                _ui.Invoke((Action)delegate { registerOk = target.Register(modifiers, key); });
            }
            catch (Exception ex)
            {
                _mapOnlyHotkeyOk = target.Registered;
                error = "设置快捷键失败：" + ex.Message;
                return false;
            }
            _mapOnlyHotkeyOk = target.Registered;
            if (!registerOk)
            {
                error = "这个快捷键无法注册，可能已被其他程序或 Windows 占用。当前仍使用：" + MapOnlyHotkeyText + "。";
                if (!_mapOnlyHotkeyOk) error = error + " 旧快捷键恢复失败，请重新设置。";
                HelperLog.Write("Hotkey mapOnly change failed, requested=" + HotkeyWindow.Format(modifiers, key) + ", current=" + MapOnlyHotkeyText + ", registered=" + _mapOnlyHotkeyOk);
                return false;
            }
            _config.MapOnlyHotkeyModifiers = modifiers;
            _config.MapOnlyHotkeyKey = key;
            ConfigStore.Save(_config);
            HelperLog.Write("Hotkey mapOnly changed, shortcut=" + HotkeyWindow.Format(modifiers, key));
            return true;
        }

        public bool SetStashHotkey(uint modifiers, int key, out string error)
        {
            error = null;
            if (!HotkeyWindow.IsValidGesture(modifiers, key)) { error = "快捷键组合无效。"; return false; }
            if (modifiers == HotkeyModifiers && key == HotkeyKey)
            { error = "关闭仓库标价与鼠标锁定快捷键冲突。"; return false; }
            if (modifiers == MapOnlyHotkeyModifiers && key == MapOnlyHotkeyKey)
            { error = "关闭仓库标价与专注模式快捷键冲突。"; return false; }
            bool ok = false;
            _ui.Invoke((Action)delegate {
                ok = _stashHotkey.Register(modifiers, key);
                _stashHotkeyOk = _stashHotkey.Registered;
                if (!ok) return;
                _config.StashHotkeyModifiers = modifiers;
                _config.StashHotkeyKey = key;
                ConfigStore.Save(_config);
            });
            if (!ok) error = "快捷键可能已被占用。" + (_stashHotkeyOk ? "仍使用 " + StashHotkeyText : "请重新设置。");
            return ok;
        }

        private void LaunchBrowser()
        {
            string error;
            int launchWidth = _compactWindow ? _compactWindowWidth : _normalWindowWidth;
            int launchHeight = _compactWindow ? _compactWindowHeight : _normalWindowHeight;
            int launchX = _compactWindow ? _compactWindowX : _normalWindowX;
            int launchY = _compactWindow ? _compactWindowY : _normalWindowY;
            bool launchMaximized = _compactWindow ? _compactWindowMaximized : _normalWindowMaximized;
            if (!BrowserLauncher.Launch(_server.Port, out error, _compactWindow, launchWidth, launchHeight, launchX, launchY, launchMaximized))
            {
                MessageBox.Show(error, "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public bool TargetFound { get { lock (_sync) { return _targetHwnd != IntPtr.Zero; } } }
        public bool Locked { get { lock (_sync) { return _locked; } } }
        public int WindowOpacity { get { lock (_sync) { return _windowOpacity; } } }
        public bool WindowOpacityActive { get { lock (_sync) { return _focusOpacityActive; } } }
        public bool PureMapMode { get { lock (_sync) { return _pureMapMode; } } }
        public string WindowOpacityDebug { get { lock (_sync) { return _opacityApplyDebug; } } }
        public long TimerTickCount { get { return _timerTickCount; } }
        public bool HotkeyOk { get { return _hotkeyOk; } }
        public uint HotkeyModifiers { get { return _config != null ? _config.HotkeyModifiers : HotkeyWindow.DefaultModifiers; } }
        public int HotkeyKey { get { return _config != null ? _config.HotkeyKey : HotkeyWindow.DefaultKey; } }
        public string HotkeyText
        {
            get
            {
                try
                {
                    uint modifiers = _config != null ? _config.HotkeyModifiers : HotkeyWindow.DefaultModifiers;
                    int key = _config != null ? _config.HotkeyKey : HotkeyWindow.DefaultKey;
                    return HotkeyWindow.IsValidGesture(modifiers, key) ? HotkeyWindow.Format(modifiers, key) : "Ctrl+Alt+L";
                }
                catch { return "Ctrl+Alt+L"; }
            }
        }
        public bool MapOnlyHotkeyOk { get { return _mapOnlyHotkeyOk; } }
        public uint MapOnlyHotkeyModifiers { get { return _config != null ? _config.MapOnlyHotkeyModifiers : HotkeyWindow.DefaultMapOnlyModifiers; } }
        public int MapOnlyHotkeyKey { get { return _config != null ? _config.MapOnlyHotkeyKey : HotkeyWindow.DefaultMapOnlyKey; } }
        public string MapOnlyHotkeyText
        {
            get
            {
                try
                {
                    uint modifiers = _config != null ? _config.MapOnlyHotkeyModifiers : HotkeyWindow.DefaultMapOnlyModifiers;
                    int key = _config != null ? _config.MapOnlyHotkeyKey : HotkeyWindow.DefaultMapOnlyKey;
                    return HotkeyWindow.IsValidGesture(modifiers, key) ? HotkeyWindow.Format(modifiers, key) : "Ctrl+Alt+M";
                }
                catch { return "Ctrl+Alt+M"; }
            }
        }
        public long MapOnlyHotkeySequence { get { return Interlocked.Read(ref _mapOnlyHotkeySeq); } }
        public bool CompactWindow { get { return _compactWindow; } }
        public string ScreenshotDir { get { return _shotDir; } }
        public bool ScreenshotCaptureActive { get { lock (_shotSync) { return _shotActive; } } }
        public int ScreenshotNewCount
        {
            get
            {
                lock (_shotSync)
                {
                    if (!_shotActive) return 0;
                    return GetNewScreenshotPathsLocked().Count;
                }
            }
        }
        public bool ReadLogs { get { return _watcher != null && _watcher.ReadLogs; } }
        public string LogsPath { get { return _watcher != null ? _watcher.LogsPath : ""; } }
        public string LogsError { get { return _watcher != null ? _watcher.LogError : ""; } }
        public List<LogEvent> EventsSnapshot { get { return _watcher != null ? _watcher.GetEventsSnapshot() : new List<LogEvent>(); } }
        public List<LogEvent> RefreshLogEventsNow(out string error)
        {
            if (_watcher == null)
            {
                error = "日志读取器尚未启动。";
                return new List<LogEvent>();
            }
            return _watcher.RefreshNow(out error);
        }
        public int Port { get { return _server != null ? _server.Port : 0; } }

        private Timer _stackTimer;
        private IntPtr _pinnedBoard;
        private const uint StackFlags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | 0x0200; // NOOWNERZORDER

        private static IntPtr VisibleOverlay(Form form)
        {
            return form != null && !form.IsDisposed && form.IsHandleCreated && form.Visible &&
                !IsIconic(form.Handle) ? form.Handle : IntPtr.Zero;
        }

        // A game returning from Alt+Tab can move ahead of another TOPMOST
        // window without clearing that window's style. Check actual Z order.
        private void RefreshOverlayStack()
        {
            if (_exiting) return;
            if (_ui.InvokeRequired)
            {
                _ui.BeginInvoke((Action)RefreshOverlayStack);
                return;
            }
            lock (_sync)
            {
                IntPtr board = _locked ? _lockedHwnd : (_circleLayout ? _targetHwnd : IntPtr.Zero);
                if (_pinnedBoard != IntPtr.Zero && _pinnedBoard != board && IsBoard(_pinnedBoard))
                    SetWindowPos(_pinnedBoard, HWND_NOTOPMOST, 0, 0, 0, 0, StackFlags);
                _pinnedBoard = board;
                if (board != IntPtr.Zero && (!IsWindowVisible(board) || IsIconic(board))) board = IntPtr.Zero;
                IntPtr price = VisibleOverlay(_priceOverlay), stash = VisibleOverlay(_stashOverlay);
                if (board == IntPtr.Zero && price == IntPtr.Zero && stash == IntPtr.Zero)
                {
                    if (_stackTimer != null) _stackTimer.Stop();
                    return;
                }
                if (_stackTimer == null)
                {
                    _stackTimer = new Timer { Interval = 150 };
                    _stackTimer.Tick += delegate { RefreshOverlayStack(); };
                }
                if (!_stackTimer.Enabled) _stackTimer.Start();

                // Expected order, front to back. Ignore unrelated windows,
                // especially menus and other applications' own topmost tools.
                var layers = new[] {price, stash, board}.Where(h => h != IntPtr.Zero).ToArray();
                bool repair = layers.Any(h => (GetWindowLongPtr(h,GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) == 0);
                if (!repair)
                {
                    int next = 0;
                    var name = new StringBuilder(128);
                    EnumWindows(delegate(IntPtr h, IntPtr unused)
                    {
                        if (h == layers[next]) return ++next < layers.Length;
                        if (Array.IndexOf(layers,h) >= 0) { repair = true; return false; }
                        if (!IsWindowVisible(h) || IsIconic(h)) return true;
                        GetClassName(h,name,name.Capacity);
                        if (name.ToString() != "UnityWndClass") return true;
                        GetWindowText(h,name,name.Capacity);
                        if (name.ToString().Replace(" ","").IndexOf("EscapeFromTarkov",StringComparison.OrdinalIgnoreCase) < 0)
                            return true;
                        repair = true;
                        return false;
                    }, IntPtr.Zero);
                }
                if (repair)
                    for (int i=layers.Length-1; i>=0; i--)
                        SetWindowPos(layers[i], HWND_TOPMOST, 0, 0, 0, 0, StackFlags);
            }
        }


        private void TimerTick(object sender, EventArgs e)
        {
            _timerTickCount++;
            if(_timerTickCount%2==1 && !_exiting)_display.Tick();
            if (_timerTickCount % 10 == 0) CheckTray();
            // Keep observing even when Chromium throttles background pages.
            CheckRecovery(BsgServerStatus.Poll());
            IntPtr found = FindOverlayWindow();
            if (!_noTray && !_noBrowser && !_exiting)
            {
                // Let the native window close. Minimize and hide keep the HWND alive.
                if (IsBoard(found) && found != _boardWindow)
                {
                    _boardWindow = found;
                    // Chromium may have restored a previous transparent surface.
                    _pendingGeometry = true;
                }
                else if (_boardWindow != IntPtr.Zero && !IsWindow(_boardWindow))
                {
                    _boardWindow = IntPtr.Zero;
                    _pureMapMode=false; _focusOpacityActive=false; _circleLayout=false;
                    _pendingGeometry=true;
                    if (!_choosingClose && found == IntPtr.Zero) OnBoardClosed();
                    if (_exiting) return;
                }
            }
            lock (_sync)
            {
                if (_locked && _lockedHwnd != found)
                {
                    // A hidden or minimized board may return with the same HWND.
                    ReleaseMouseLock();
                    UpdateTrayTextOnUi();
                }
                if (found != _targetHwnd)
                {
                    _targetHwnd = found;
                    UpdateTrayTextOnUi();
                }
                if (found != IntPtr.Zero)
                {
                    // Keep the normal positioning titlebar. Hide it only while
                    // the pure-map (Ctrl+Alt+M) mode is actually active.
                    ApplyPendingLayout(found);
                    ApplyPositioningWindowChrome(found, _focusOpacityActive && _pureMapMode);
                    ApplyWindowOpacityLocked(found);
                }
            }
            RefreshOverlayStack();
            CheckAutoCleanSchedule();
        }

        private static Rectangle FitWindowRectangle(int x, int y, int width, int height)
        {
            Rectangle virtualBounds = SystemInformation.VirtualScreen;
            int w = Math.Min(Math.Max(220, width), Math.Max(220, virtualBounds.Width));
            int h = Math.Min(Math.Max(160, height), Math.Max(160, virtualBounds.Height));
            Rectangle candidate = new Rectangle(x, y, w, h);
            Rectangle work = Screen.FromRectangle(candidate).WorkingArea;
            if (w > work.Width) w = Math.Max(1, work.Width);
            if (h > work.Height) h = Math.Max(1, work.Height);
            int fitX = Math.Min(Math.Max(x, work.Left), Math.Max(work.Left, work.Right - w));
            int fitY = Math.Min(Math.Max(y, work.Top), Math.Max(work.Top, work.Bottom - h));
            return new Rectangle(fitX, fitY, w, h);
        }

        private void SaveGeometryConfig()
        {
            if (_config == null) return;
            _config.NormalWindowX = _normalWindowX;
            _config.NormalWindowY = _normalWindowY;
            _config.NormalWindowWidth = _normalWindowWidth;
            _config.NormalWindowHeight = _normalWindowHeight;
            _config.NormalWindowMaximized = _normalWindowMaximized;
            _config.CompactWindowX = _compactWindowX;
            _config.CompactWindowY = _compactWindowY;
            _config.CompactWindowWidth = _compactWindowWidth;
            _config.CompactWindowHeight = _compactWindowHeight;
            _config.CompactWindowMaximized = _compactWindowMaximized;
            ConfigStore.Save(_config);
        }

        // Reserve a transparent surface once on entry. Dragging the circle must
        // never resize Chromium or expose an unpainted window frame.
        private int _focusPadX, _focusPadY;
        private void ReserveFocusSurface(IntPtr hwnd)
        {
            RECT r;
            if (IsZoomed(hwnd) || !GetWindowRect(hwnd, out r)) return;
            Rectangle screen = Screen.FromHandle(hwnd).Bounds;
            int side = Math.Min(screen.Width, screen.Height);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            int x = Math.Max(0, (side - w) / 2), y = Math.Max(0, (side - h) / 2);
            if (x == 0 && y == 0) return;
            if (SetWindowPos(hwnd, IntPtr.Zero, r.Left - x, r.Top - y, w + 2*x, h + 2*y,
                SWP_NOZORDER | SWP_NOACTIVATE))
            {
                _focusPadX = x;
                _focusPadY = y;
            }
        }

        private bool ReadLogicalBounds(IntPtr hwnd, out RECT r)
        {
            if (!GetWindowRect(hwnd, out r)) return false;
            if (hwnd == _focusRegionWindow)
            {
                r.Left += _focusPadX; r.Right -= _focusPadX;
                r.Top += _focusPadY; r.Bottom -= _focusPadY;
            }
            return true;
        }

        public int CircleDiameter { get { return _config.CircleDiameter; } }
        public bool SaveCircleDiameter(int diameter)
        {
            if(diameter<160 || diameter>16384)return false;
            if(_ui.InvokeRequired)return (bool)_ui.Invoke(new Func<int,bool>(SaveCircleDiameter),diameter);
            _config.CircleDiameter=diameter;
            return ConfigStore.Save(_config);
        }

        // The physical transparent surface is larger than the visible circle.
        // Never persist that surface as a normal or positioning window.
        private bool _circleLayout, _pendingGeometry;
        private void RememberCircle(IntPtr hwnd)
        {
            RECT r;
            if (!_circleLayout || _pendingGeometry || hwnd == IntPtr.Zero || IsIconic(hwnd) || !IsWindowVisible(hwnd)
                || !ReadLogicalBounds(hwnd, out r) || r.Right-r.Left < 120 || r.Bottom-r.Top < 100) return;
            string rect = string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4}",r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top,IsZoomed(hwnd)?1:0);
            if (_config.CircleBounds == rect) return;
            _config.CircleBounds = rect;
            ConfigStore.Save(_config);
        }
        private bool RestoreCircle(IntPtr hwnd)
        {
            string[] fields = _config.CircleBounds.Split(',');
            int x,y,w,h;
            if (fields.Length != 5 || !int.TryParse(fields[0],out x) || !int.TryParse(fields[1],out y)
                || !int.TryParse(fields[2],out w) || !int.TryParse(fields[3],out h)
                || w<120 || h<100 || w>32768 || h>32768 || Math.Abs((long)x)>100000 || Math.Abs((long)y)>100000) return false;
            // A small circle can sit at a screen edge while much of its invisible
            // backing window is offscreen. Fit the visible center, not that window.
            var center=new Point(x+w/2,y+h/2);
            var work=Screen.FromPoint(center).WorkingArea;
            int margin=Math.Min(Math.Min(work.Width,work.Height)/2,Math.Max(40,CircleDiameter/2));
            x=Math.Max(work.Left+margin,Math.Min(work.Right-margin,center.X))-w/2;
            y=Math.Max(work.Top+margin,Math.Min(work.Bottom-margin,center.Y))-h/2;
            if(IsZoomed(hwnd))ShowWindow(hwnd,SW_RESTORE);
            bool moved=SetWindowPos(hwnd,IntPtr.Zero,x,y,w,h,SWP_NOZORDER|SWP_NOACTIVATE);
            if(fields[4]=="1")ShowWindow(hwnd,SW_MAXIMIZE);
            return moved;
        }

        private void ApplyPendingLayout(IntPtr h)
        {
            if(!_pendingGeometry || _geometryApplying || h==IntPtr.Zero || !IsWindow(h) || IsIconic(h) || !IsWindowVisible(h))return;
            _geometryApplying=true;
            try
            {
                ApplyPositioningWindowChrome(h,false);
                if(!_circleLayout || !RestoreCircle(h))ApplyWindowGeometry(h,_compactWindow);
                ApplyPositioningWindowChrome(h,_circleLayout);
                ApplyWindowOpacityLocked(h);
                _pendingGeometry=false;
            }
            finally { _geometryApplying=false; }
        }

        private void SwitchLayout(bool compact,bool circle)
        {
            IntPtr h=_targetHwnd;
            if(h==IntPtr.Zero || !IsWindow(h)) h=IsBoard(_boardWindow)?_boardWindow:FindOverlayWindow();
            if(h!=IntPtr.Zero && !IsIconic(h))_targetHwnd=h;
            if(_compactWindow!=compact || _circleLayout!=circle)
            {
                if(!_pendingGeometry)CaptureWindowGeometry(h);
                _compactWindow=compact;
                _circleLayout=circle;
                _pendingGeometry=true;
            }
            ApplyPendingLayout(h);
            RefreshOverlayStack();
        }

        private void CaptureWindowGeometry(IntPtr hwnd)
        {
            if (_geometryApplying || hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return;
            if (_pendingGeometry) { ApplyPendingLayout(hwnd); return; }
            if (_circleLayout) { RememberCircle(hwnd); return; }
            bool zoomed = IsZoomed(hwnd);
            bool changed = false;
            if (_compactWindow)
            {
                if (!_compactGeometryInitialized) { _compactGeometryInitialized = true; changed = true; }
                if (zoomed)
                {
                    if (!_compactWindowMaximized) { _compactWindowMaximized = true; changed = true; }
                }
                else
                {
                    RECT r;
                    if (!ReadLogicalBounds(hwnd, out r)) return;
                    int w = r.Right - r.Left;
                    int h = r.Bottom - r.Top;
                    if (w < 120 || h < 100) return;
                    if (w != _compactWindowWidth || h != _compactWindowHeight || r.Left != _compactWindowX || r.Top != _compactWindowY || _compactWindowMaximized)
                    {
                        _compactWindowWidth = w;
                        _compactWindowHeight = h;
                        _compactWindowX = r.Left;
                        _compactWindowY = r.Top;
                        _compactWindowMaximized = false;
                        changed = true;
                    }
                }
                if (changed) SaveGeometryConfig();
                return;
            }
            if (zoomed)
            {
                if (!_normalWindowMaximized)
                {
                    _normalWindowMaximized = true;
                    SaveGeometryConfig();
                }
                return;
            }
            RECT normalRect;
            if (!ReadLogicalBounds(hwnd, out normalRect)) return;
            int nw = normalRect.Right - normalRect.Left;
            int nh = normalRect.Bottom - normalRect.Top;
            if (nw < 120 || nh < 100) return;
            if (nw != _normalWindowWidth || nh != _normalWindowHeight || normalRect.Left != _normalWindowX || normalRect.Top != _normalWindowY || _normalWindowMaximized)
            {
                _normalWindowWidth = nw;
                _normalWindowHeight = nh;
                _normalWindowX = normalRect.Left;
                _normalWindowY = normalRect.Top;
                _normalWindowMaximized = false;
                changed = true;
            }
            if (changed) SaveGeometryConfig();
        }

        private void ApplyWindowGeometry(IntPtr hwnd, bool compact)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            _geometryApplying = true;
            try
            {
                int w = compact ? _compactWindowWidth : _normalWindowWidth;
                int h = compact ? _compactWindowHeight : _normalWindowHeight;
                int x = compact ? _compactWindowX : _normalWindowX;
                int y = compact ? _compactWindowY : _normalWindowY;
                Rectangle fitted = FitWindowRectangle(x, y, w, h);
                if (compact)
                {
                    _compactWindowX = fitted.X; _compactWindowY = fitted.Y;
                    _compactWindowWidth = fitted.Width; _compactWindowHeight = fitted.Height;
                }
                else
                {
                    _normalWindowX = fitted.X; _normalWindowY = fitted.Y;
                    _normalWindowWidth = fitted.Width; _normalWindowHeight = fitted.Height;
                }
                if (IsZoomed(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                SetWindowPos(hwnd, IntPtr.Zero, fitted.X, fitted.Y, fitted.Width, fitted.Height, SWP_NOZORDER | SWP_NOACTIVATE);
                bool maximize = compact ? _compactWindowMaximized : _normalWindowMaximized;
                if (maximize) ShowWindow(hwnd, SW_MAXIMIZE);
            }
            finally { _geometryApplying = false; }
        }

        private void StartGeometryWatch()
        {
            if (_geometryWatchTimer != null) return;
            _geometryWatchTimer = new Timer();
            _geometryWatchTimer.Interval = 350;
            _geometryWatchTimer.Tick += delegate
            {
                if (_exiting) return;
                try
                {
                    IntPtr hwnd = _targetHwnd;
                    if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return;
                    CaptureWindowGeometry(hwnd);
                }
                catch { }
            };
            _geometryWatchTimer.Start();
        }

        // The overlay is a small fixed panel. Remove the resizable frame and the
        // maximize box (WS_THICKFRAME / WS_MAXIMIZEBOX), then re-apply the exact
        // outer size if Windows/browser snaps it to something else.
        // A user's explicit Maximize click is respected: while the window is
        // maximized we never restore or resize it. Manual Restore resumes the
        // normal compact-frame enforcement. Ctrl+Alt+L still toggles click-through.
        private static void EnforceFixedOverlayFrame(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            try
            {
                if (IsZoomed(hwnd)) return;
                long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
                long fixedStyle = style & ~(WS_THICKFRAME | WS_MAXIMIZEBOX);
                if (fixedStyle != style)
                {
                    SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(fixedStyle));
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                }
                RECT rect;
                if (GetWindowRect(hwnd, out rect))
                {
                    int w = rect.Right - rect.Left;
                    int h = rect.Bottom - rect.Top;
                    if (w != OverlayLayout.Width || h != OverlayLayout.Height)
                    {
                        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, OverlayLayout.Width, OverlayLayout.Height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
                    }
                }
            }
            catch { }
        }

        private void UpdateTrayTextOnUi()
        {
            try
            {
                if (_ui == null || _ui.IsDisposed) return;
                _ui.BeginInvoke((Action)(delegate
                {
                    try
                    {
                        if (_miLock != null) _miLock.Text = (_locked ? "解锁鼠标 (" : "锁定鼠标 (") + HotkeyText + (_hotkeyOk ? ")" : "，未注册)");
                        if (_miReadLogs != null) _miReadLogs.Checked = _watcher.ReadLogs;
                    }
                    catch { }
                }));
            }
            catch { }
        }

        private static byte WindowOpacityAlpha(int opacity)
        {
            int clamped = Math.Max(20, Math.Min(100, opacity));
            return (byte)Math.Max(1, Math.Min(255, (int)Math.Round(clamped * 255.0 / 100.0)));
        }

        // CSS fills the pure-map background with rgb(1,2,3). COLORREF is 0x00BBGGRR.
        private const uint PureMapColorKey = 0x00030201;

        // Caller must hold _sync. LWA_COLORKEY punches the map-surrounding area
        // through to the desktop/game; LWA_ALPHA keeps the existing opacity
        // slider working for the map and markers themselves.
        private bool ApplyLayeredAttributesLocked(IntPtr hwnd)
        {
            int opacity = _focusOpacityActive ? _windowOpacity : 100;
            bool colorKey = _focusOpacityActive && _pureMapMode;
            uint flags = 0x00000002 | (colorKey ? 0x00000001U : 0U);
            bool ok = SetLayeredWindowAttributes(hwnd, colorKey ? PureMapColorKey : 0, WindowOpacityAlpha(opacity), flags);
            _opacityApplyDebug = DateTime.Now.ToString("HH:mm:ss.fff") + " apply active=" + _focusOpacityActive + " pureMap=" + colorKey + " compact=" + _compactWindow + " opacity=" + opacity + " attrOk=" + ok + " err=" + Marshal.GetLastWin32Error() + " hwnd=" + hwnd.ToInt64();
            return ok;
        }

        // Page “background transparency” is applied to the actual overlay window
        // so the game remains visible behind it in both normal and positioning
        // modes. Caller must hold _sync.
        private void ApplyWindowOpacityLocked(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            int opacity = _focusOpacityActive ? _windowOpacity : 100;
            bool colorKey = _focusOpacityActive && _pureMapMode;
            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if (opacity >= 100 && !colorKey && (ex & WS_EX_LAYERED) == 0)
            {
                _opacityApplyDebug = DateTime.Now.ToString("HH:mm:ss.fff") + " early-return active=" + _focusOpacityActive + " compact=" + _compactWindow + " opacity=" + opacity + " ex=0x" + ex.ToString("X") + " hwnd=" + hwnd.ToInt64();
                return;
            }
            if ((ex & WS_EX_LAYERED) == 0)
            {
                SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_LAYERED));
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            ApplyLayeredAttributesLocked(hwnd);
        }

        public bool SetPureMapMode(bool active, out string error)
        {
            if(_ui.InvokeRequired)
            {
                string issue=null;
                bool ok=(bool)_ui.Invoke(new Func<bool>(delegate {return SetPureMapMode(active,out issue);}));
                error=issue;return ok;
            }
            lock(_sync)
            {
                _pureMapMode=active;
                if(_focusOpacityActive)SwitchLayout(true,active);
                if(_targetHwnd!=IntPtr.Zero)ApplyWindowOpacityLocked(_targetHwnd);
            }
            error=null;
            return true;
        }

        public bool SetWindowOpacity(int opacity, out string error)
        {
            int clamped = Math.Max(20, Math.Min(100, opacity));
            lock (_sync)
            {
                _windowOpacity = clamped;
                if (_config != null)
                {
                    _config.WindowOpacity = clamped;
                    ConfigStore.Save(_config);
                }
                IntPtr hwnd = _targetHwnd != IntPtr.Zero && IsWindow(_targetHwnd) ? _targetHwnd : FindOverlayWindow();
                if (hwnd != IntPtr.Zero)
                {
                    _targetHwnd = hwnd;
                    ApplyWindowOpacityLocked(hwnd);
                }
            }
            error = null;
            return true;
        }

        public void SetFocusOpacityActive(bool active, int titlebarHeightPx, out string error)
        {
            if(_ui.InvokeRequired)
            {
                string issue=null;
                _ui.Invoke((Action)delegate {SetFocusOpacityActive(active,titlebarHeightPx,out issue);});
                error=issue;return;
            }
            lock(_sync)
            {
                if(active && titlebarHeightPx>0)_positioningClipTop=Math.Min(120,titlebarHeightPx);
                if(!active){_pureMapMode=false;_positioningClipTop=0;}
                _focusOpacityActive=active;
                SwitchLayout(active,active && _pureMapMode);
                if(_targetHwnd!=IntPtr.Zero && !IsIconic(_targetHwnd)){
                    ApplyPositioningWindowChrome(_targetHwnd,_circleLayout);
                    ApplyWindowOpacityLocked(_targetHwnd);
                }
            }
            error=null;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref uint value, int size);

        private static void SetFocusBorder(IntPtr hwnd, bool hide)
        {
            // A window region clips the page, but DWM can still draw a rectangular
            // shadow around the original frame. Restore style-based rendering on exit.
            const int DWMWA_NCRENDERING_POLICY = 2, DWMWA_BORDER_COLOR = 34;
            uint policy = hide ? 1u : 0u; // DWMNCRP_DISABLED / DWMNCRP_USEWINDOWSTYLE
            uint color = hide ? 0xfffffffeu : 0xffffffffu;
            try
            {
                DwmSetWindowAttribute(hwnd, DWMWA_NCRENDERING_POLICY, ref policy, sizeof(uint));
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref color, sizeof(uint));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        private void ApplyPositioningWindowChrome(IntPtr hwnd, bool active)
        {
            // The region is in window coordinates. Leave the outer rectangle in
            // place so switching modes cannot change saved window geometry.
            if (_focusRegionWindow != IntPtr.Zero && (!active || _focusRegionWindow != hwnd))
            {
                if (IsWindow(_focusRegionWindow))
                {
                    RECT original;
                    if ((_focusPadX != 0 || _focusPadY != 0) && !IsIconic(_focusRegionWindow) && !IsZoomed(_focusRegionWindow) &&
                        ReadLogicalBounds(_focusRegionWindow, out original))
                        SetWindowPos(_focusRegionWindow, IntPtr.Zero, original.Left, original.Top,
                            original.Right - original.Left, original.Bottom - original.Top, SWP_NOZORDER | SWP_NOACTIVATE);
                    SetFocusBorder(_focusRegionWindow, false);
                    SetWindowRgn(_focusRegionWindow, IntPtr.Zero, true);
                }
                _focusPadX = _focusPadY = 0;
                _focusRegionWindow = IntPtr.Zero;
                _positioningRegionApplied = false;
            }
            if (!active || hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd)) return;

            // Changing non-client rendering can invalidate Chromium's region.
            // Set the policy once before clipping, never after applying the ellipse.
            if (_focusRegionWindow != hwnd)
            {
                SetFocusBorder(hwnd, true);
                _focusRegionWindow = hwnd;
                ReserveFocusSurface(hwnd);
            }
            RECT outer, client;
            POINT origin = new POINT();
            if (!GetWindowRect(hwnd, out outer) || !GetClientRect(hwnd, out client) ||
                !ClientToScreen(hwnd, ref origin)) return;
            int width = outer.Right - outer.Left, height = outer.Bottom - outer.Top;
            int left = Math.Max(0, origin.X - outer.Left);
            int top = Math.Max(0, origin.Y - outer.Top);
            int right = Math.Min(width, left + client.Right);
            int bottom = Math.Min(height, top + client.Bottom);
            // Chromium sometimes draws its caption inside the native client area.
            // In that case the page supplies the measured top inset.
            int caption = _positioningClipTop > 0 ? _positioningClipTop :
                SystemInformation.CaptionHeight + SystemInformation.FrameBorderSize.Height;
            top = Math.Max(top, caption);
            int diameter = Math.Min(right - left, bottom - top);
            if (diameter < 16) return;
            int horizontal=(int)Math.Round(diameter*FocusScale);
            int x = left + (right - left - horizontal) / 2;
            int y = top + (bottom - top - diameter) / 2;
            IntPtr circle = CreateEllipticRgn(x, y, x + horizontal, y + diameter);
            if (circle == IntPtr.Zero) return;
            try
            {
                // A resize or Chromium frame update can reset the region. Compare
                // the actual shape, not just whether any region is present.
                if (_positioningRegionApplied)
                {
                    IntPtr current = CreateRectRgn(0, 0, 0, 0);
                    if (current != IntPtr.Zero)
                    {
                        try { if (GetWindowRgn(hwnd, current) > 0 && EqualRgn(current, circle)) return; }
                        finally { DeleteObject(current); }
                    }
                }
                if (SetWindowRgn(hwnd, circle, true) == 0) return;
                circle = IntPtr.Zero; // Windows owns the region after success.
                _positioningRegionApplied = true;
            }
            finally { if (circle != IntPtr.Zero) DeleteObject(circle); }
        }

        public bool MoveOverlayWindow(int dx, int dy, int outerWidth, out string error)
        {
            bool ok = false;
            string message = null;
            _ui.Invoke((Action)delegate {
                ok = AdjustOverlayWindow(dx, dy, outerWidth, out message);
            });
            error = message;
            return ok;
        }

        private bool AdjustOverlayWindow(int dx, int dy, int outerWidth, out string error)
        {
            IntPtr hwnd;
            lock (_sync)
            {
                if (_targetHwnd == IntPtr.Zero) _targetHwnd = FindOverlayWindow();
                hwnd = _targetHwnd;
            }
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd))
            {
                error = "没有找到任务板窗口。";
                return false;
            }
            try
            {
                if (_locked || !_focusOpacityActive)
                { error = "当前模式无法拖动。"; return false; }
                if (IsZoomed(hwnd)) { error = "请先还原最大化窗口。"; return false; }
                if (dx == 0 && dy == 0) { error = null; return true; }
                RECT rect;
                if (!GetWindowRect(hwnd, out rect))
                {
                    error = "无法读取任务板窗口位置。";
                    return false;
                }
                int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
                double ratio = outerWidth > 0 ? Math.Min(4, Math.Max(0.5, (double)w / outerWidth)) : 1;
                dx = (int)Math.Round(Math.Max(-16384, Math.Min(16384, dx)) * ratio);
                dy = (int)Math.Round(Math.Max(-16384, Math.Min(16384, dy)) * ratio);
                if (!SetWindowPos(hwnd, IntPtr.Zero, rect.Left + dx, rect.Top + dy, 0, 0,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSIZE))
                {
                    error = "移动任务板窗口失败，Win32 错误码 " + Marshal.GetLastWin32Error() + "。";
                    return false;
                }
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = "不能移动任务板窗口：" + ex.Message;
                return false;
            }
        }

        public bool WindowBorderless { get { lock (_sync) { return _positioningRegionApplied; } } }

        public bool LockOverlay(out string error)
        {
            IntPtr hwnd;
            lock (_sync)
            {
                if (_targetHwnd == IntPtr.Zero) _targetHwnd = FindOverlayWindow();
                hwnd = _targetHwnd;
                if (hwnd == IntPtr.Zero) { error = "没有找到任务板窗口，请先点托盘菜单“显示任务板”。"; return false; }
                if (!_locked)
                {
                    long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
                    _originalExStyle = new IntPtr(ex & ~WS_EX_TOPMOST);
                    _lockedHwnd = hwnd;
                    _locked = true;
                    SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE));
                    ApplyLayeredAttributesLocked(hwnd);
                    if (!SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_FRAMECHANGED)
                        || (GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64() & WS_EX_TRANSPARENT) == 0)
                    {
                        ReleaseMouseLock();
                        error = "窗口未能置顶或启用鼠标穿透，已取消锁定。";
                        return false;
                    }
                }
            }
            if (!_noGameFocus) FocusGame();
            RefreshOverlayStack();
            UpdateTrayTextOnUi();
            error = null;
            return true;
        }

        // Caller holds _sync. Restore the original style even when it was zero.
        private void ReleaseMouseLock()
        {
            IntPtr hwnd = _lockedHwnd;
            _locked = false;
            _lockedHwnd = IntPtr.Zero;
            if (hwnd != IntPtr.Zero && IsWindow(hwnd))
            {
                SetWindowLongPtr(hwnd, GWL_EXSTYLE, _originalExStyle);
                SetWindowPos(hwnd, _circleLayout && !_exiting ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, StackFlags | SWP_FRAMECHANGED);
                _pinnedBoard = _circleLayout && !_exiting ? hwnd : IntPtr.Zero;
                ApplyWindowOpacityLocked(hwnd);
            }
            _originalExStyle = IntPtr.Zero;
        }

        public bool UnlockOverlay(out string error)
        {
            lock (_sync) { ReleaseMouseLock(); }
            UpdateTrayTextOnUi();
            error = null;
            return true;
        }

        private void ToggleLockFromUi()
        {
            string err;
            bool lockedNow = Locked;
            bool ok = lockedNow ? UnlockOverlay(out err) : LockOverlay(out err);
            if (!ok && _tray != null)
            {
                try { _tray.ShowBalloonTip(2600, "塔科夫工具", err, ToolTipIcon.Warning); } catch { }
            }
        }

        private void SetCompactWindowForRaid(bool compact, string reason)
        {
            lock(_sync)
            {
                if(compact && _autoEntry && IsBoard(_boardWindow) && IsIconic(_boardWindow))
                {
                    ShowWindow(_boardWindow,SW_RESTORE);
                    _targetHwnd=_boardWindow;
                }
                if(!compact){_focusOpacityActive=false;_pureMapMode=false;}
                SwitchLayout(compact,compact && _pureMapMode && _focusOpacityActive);
                if(compact)StartCompactWatch();else StopCompactWatch();
            }
            UpdateTrayTextOnUi();
            HelperLog.Write("Window mode "+reason+", pending="+_pendingGeometry+", normal="+_normalWindowX+","+_normalWindowY+","+_normalWindowWidth+"x"+_normalWindowHeight+", circle="+_config.CircleBounds+", diameter="+CircleDiameter);
        }

        private void StartCompactWatch()
        {
            if (_compactWatchTimer == null)
            {
                _compactWatchTimer = new Timer();
                _compactWatchTimer.Interval = 150;
                _compactWatchTimer.Tick += delegate
                {
                    if (!_compactWindow || _exiting) return;
                    try
                    {
                        IntPtr hwnd = _targetHwnd;
                        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
                        {
                            hwnd = FindOverlayWindow();
                            lock (_sync) { if (hwnd != IntPtr.Zero) _targetHwnd = hwnd; }
                        }
                        if (hwnd != IntPtr.Zero) CaptureWindowGeometry(hwnd);
                    }
                    catch { }
                };
                _compactWatchTimer.Start();
                HelperLog.Write("Compact watchdog started, intervalMs=150");
            }
            else if (!_compactWatchTimer.Enabled) _compactWatchTimer.Start();
        }

        private void StopCompactWatch()
        {
            try { if (_compactWatchTimer != null) _compactWatchTimer.Stop(); } catch { }
        }

        private void ExpandOverlayWindow(IntPtr hwnd)
        {
            try
            {
                long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
                long resizableStyle = style | WS_THICKFRAME | WS_MAXIMIZEBOX;
                if (resizableStyle != style)
                {
                    SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(resizableStyle));
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                }
                Rectangle work = Screen.FromHandle(hwnd).WorkingArea;
                int w = Math.Min(Math.Max(OverlayLayout.Width, _normalWindowWidth), Math.Max(OverlayLayout.Width, work.Width));
                int h = Math.Min(Math.Max(OverlayLayout.Height, _normalWindowHeight), Math.Max(OverlayLayout.Height, work.Height));
                RECT rect;
                int x = work.Left, y = work.Top;
                if (GetWindowRect(hwnd, out rect)) { x = rect.Left; y = rect.Top; }
                x = Math.Min(Math.Max(x, work.Left), Math.Max(work.Left, work.Right - w));
                y = Math.Min(Math.Max(y, work.Top), Math.Max(work.Top, work.Bottom - h));
                SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            catch { }
        }

        private void ShowOverlay()
        {
            if (_exiting) return;
            if (_choiceDialog != null) { _choiceDialog.Activate(); return; }
            CheckTray();
            IntPtr hwnd = IsBoard(_boardWindow) ? _boardWindow : FindOverlayWindow();
            if (hwnd == IntPtr.Zero)
            {
                LaunchBrowser();
                return;
            }
            lock (_sync) { _targetHwnd = hwnd; }
            string err;
            if (Locked) UnlockOverlay(out err);
            SetWindowPos(hwnd, _circleLayout ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, StackFlags | SWP_SHOWWINDOW);
            ShowWindow(hwnd, IsIconic(hwnd) ? SW_RESTORE : 5);
            SetForegroundWindow(hwnd);
        }

        private static bool IsScreenshotFile(string path)
        {
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".bmp", StringComparison.OrdinalIgnoreCase);
        }

        private List<string> _storyBatch = new List<string>();
        private readonly HashSet<string> _storyExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int StoryBatchCount { get { lock (_shotSync) return _storyBatch.Count; } }
        public byte[] ReadStoryImage(int index)
        {
            string path;
            lock (_shotSync) {
                if(index<0 || index>=_storyBatch.Count) return null;
                path=_storyBatch[index];
            }
            try { if(new FileInfo(path).Length<=24*1024*1024) return File.ReadAllBytes(path); }
            catch(IOException) {} catch(UnauthorizedAccessException) {}
            return null;
        }
        public byte[] LatestStoryImage()
        {
            try
            {
                string path;
                lock (_shotSync) path = ListScreenshotPathsLocked().LastOrDefault(p => ScreenshotPositionInfo.TryParse(p)==null);
                if (path != null && new FileInfo(path).Length <= 24*1024*1024) return File.ReadAllBytes(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        private List<string> ListScreenshotPathsLocked()
        {
            try
            {
                if (!Directory.Exists(_shotDir)) return new List<string>();
                DirectoryInfo dir = new DirectoryInfo(_shotDir);
                return dir.GetFiles()
                    .Where(delegate(FileInfo f) { return IsScreenshotFile(f.FullName); })
                    .OrderBy(delegate(FileInfo f) { return f.LastWriteTimeUtc; })
                    .ThenBy(delegate(FileInfo f) { return f.Name; }, StringComparer.OrdinalIgnoreCase)
                    .Select(delegate(FileInfo f) { return f.FullName; })
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        private List<string> GetNewScreenshotPathsLocked()
        {
            List<string> all = ListScreenshotPathsLocked();
            return all.Where(delegate(string p) { return !_shotBaseline.Contains(p); }).ToList();
        }

        private void LoadShotBatches()
        {
            try
            {
                _shotBatches.Clear();
                if (!File.Exists(ShotBatchFile)) return;
                List<ShotBatchRecord> loaded = _shotBatchJson.Deserialize<List<ShotBatchRecord>>(File.ReadAllText(ShotBatchFile, Encoding.UTF8));
                if (loaded == null) return;
                foreach (ShotBatchRecord b in loaded)
                {
                    if (b == null || string.IsNullOrEmpty(b.id) || b.files == null) continue;
                    _shotBatches.Add(b);
                }
                _shotBatches.Sort(delegate(ShotBatchRecord a, ShotBatchRecord b) { return string.CompareOrdinal(b.stoppedAt, a.stoppedAt); });
                if (_shotBatches.Count > 3) _shotBatches.RemoveRange(3, _shotBatches.Count - 3);
            }
            catch (Exception ex)
            {
                _shotBatches.Clear();
                HelperLog.Write("Shot batch history load failed: " + ex.Message);
            }
        }

        public void RememberShotBatch(List<string> files)
        {
            lock (_shotSync)
            {
                if (files == null) return;
                List<string> cleaned = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    if (string.IsNullOrEmpty(file) || !seen.Add(file)) continue;
                    cleaned.Add(file);
                }
                if (cleaned.Count == 0) return;

                DateTime now = DateTime.Now;
                ShotBatchRecord record = new ShotBatchRecord();
                record.id = "b" + Guid.NewGuid().ToString("N");
                record.startedAt = _shotStartedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                record.stoppedAt = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                record.files = cleaned;
                _shotBatches.Insert(0, record);
                if (_shotBatches.Count > 3) _shotBatches.RemoveRange(3, _shotBatches.Count - 3);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(ShotBatchFile));
                    File.WriteAllText(ShotBatchFile, _shotBatchJson.Serialize(_shotBatches), new UTF8Encoding(false));
                }
                catch (Exception ex) { HelperLog.Write("Shot batch history save failed: " + ex.Message); }
                HelperLog.Write("Screenshot batch remembered, id=" + record.id + ", count=" + cleaned.Count + ", kept=" + _shotBatches.Count + ", started=" + record.startedAt + ", stopped=" + record.stoppedAt);
            }
        }

        public List<ShotBatchInfo> GetShotBatches()
        {
            lock (_shotSync)
            {
                List<ShotBatchInfo> list = new List<ShotBatchInfo>();
                foreach (ShotBatchRecord b in _shotBatches)
                {
                    list.Add(new ShotBatchInfo { id = b.id, at = b.stoppedAt ?? "", count = b.files == null ? 0 : b.files.Count });
                }
                return list;
            }
        }

        public List<string> GetShotBatchFiles(string id, out string error)
        {
            lock (_shotSync)
            {
                ShotBatchRecord record = null;
                if (!string.IsNullOrEmpty(id))
                {
                    foreach (ShotBatchRecord b in _shotBatches)
                    {
                        if (string.Equals(b.id, id, StringComparison.OrdinalIgnoreCase)) { record = b; break; }
                    }
                }
                if (record == null)
                {
                    error = "找不到这个截图批次（可能已被新的批次替换）。";
                    return new List<string>();
                }
                List<string> existing = new List<string>();
                int missing = 0;
                foreach (string file in record.files)
                {
                    if (!string.IsNullOrEmpty(file) && File.Exists(file)) existing.Add(file);
                    else missing++;
                }
                if (existing.Count == 0)
                {
                    error = "这一批的截图已经不在截图目录里了。";
                    return existing;
                }
                error = missing > 0 ? "这一批有 " + missing + " 张截图找不到，将只重读剩余的 " + existing.Count + " 张。" : null;
                return existing;
            }
        }

        public void GetScreenshotSummary(out int count, out long bytes)
        {
            lock (_shotSync)
            {
                List<string> files = ListScreenshotPathsLocked();
                count = files.Count;
                bytes = 0;
                foreach (string file in files)
                {
                    try
                    {
                        FileInfo info = new FileInfo(file);
                        if (info.Exists) bytes += info.Length;
                    }
                    catch { }
                }
            }
        }

        public bool ClearScreenshots(out int deleted, out long freedBytes, out int failed, out string error)
        {
            return ClearScreenshotsCore(out deleted, out freedBytes, out failed, out error);
        }

        private bool ClearScreenshotsCore(out int deleted, out long freedBytes, out int failed, out string error)
        {
            deleted = 0;
            freedBytes = 0;
            failed = 0;
            error = null;
            lock (_shotSync)
            {
                if (_shotActive)
                {
                    error = "截图监听还在进行中。请先点“停止截图”，再清空截图。";
                    return false;
                }
                if (!Directory.Exists(_shotDir))
                {
                    error = "没有找到游戏截图目录：" + _shotDir;
                    return false;
                }
                foreach (string file in ListScreenshotPathsLocked())
                {
                    try
                    {
                        long length = 0;
                        try
                        {
                            FileInfo info = new FileInfo(file);
                            if (info.Exists) length = info.Length;
                        }
                        catch { }
                        File.Delete(file);
                        deleted++;
                        freedBytes += length;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        if (error == null) error = "有截图无法删除（可能正被游戏占用）：" + Path.GetFileName(file) + " · " + ex.Message;
                    }
                }
                _shotBatches.Clear();
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(ShotBatchFile));
                    File.WriteAllText(ShotBatchFile, _shotBatchJson.Serialize(_shotBatches), new UTF8Encoding(false));
                }
                catch (Exception ex) { HelperLog.Write("Shot batch history clear failed: " + ex.Message); }
                _shotBaseline = new HashSet<string>(ListScreenshotPathsLocked(), StringComparer.OrdinalIgnoreCase);
                if (failed == 0 && _config != null && _config.AutoCleanScreenshots)
                {
                    _config.AutoCleanLastRunUtc = UnixNowSeconds();
                    ConfigStore.Save(_config);
                }
                HelperLog.Write("Screenshots cleared, dir=" + _shotDir + ", deleted=" + deleted + ", bytes=" + freedBytes + ", failed=" + failed);
                if (failed > 0 && string.IsNullOrEmpty(error)) error = "有 " + failed + " 张截图无法删除。";
                return failed == 0;
            }
        }

        public List<string> GetRecentScreenshotPaths(int maxCount)
        {
            lock (_shotSync)
            {
                List<string> all = ListScreenshotPathsLocked();
                if (maxCount <= 0 || all.Count == 0) return new List<string>();
                int start = Math.Max(0, all.Count - maxCount);
                return all.GetRange(start, all.Count - start);
            }
        }

        public bool StartScreenshotCapture(out string error)
        {
            lock (_shotSync)
            {
                if (!Directory.Exists(_shotDir))
                {
                    error = "没有找到游戏截图目录：" + _shotDir + "。请在“档案 → 游戏截图目录”中重新选择目录。";
                    return false;
                }
                if (_autoCleanRunning)
                {
                    error = "正在清理截图，请稍后再开始采集。";
                    return false;
                }
                if (_shotActive)
                {
                    error = "截图监听已经在进行中。";
                    return false;
                }
                _shotBaseline = new HashSet<string>(ListScreenshotPathsLocked(), StringComparer.OrdinalIgnoreCase);
                _storyBatch.Clear();
                _shotActive = true;
                _shotStartedAt = DateTime.Now;
                error = null;
                HelperLog.Write("Screenshot capture started, dir=" + _shotDir + ", baseline=" + _shotBaseline.Count);
                return true;
            }
        }

        public bool StopScreenshotCapture(out string error)
        {
            lock (_shotSync)
            {
                if (!_shotActive)
                {
                    error = "当前没有在监听截图，请先点“开始截图”。";
                    return false;
                }
                _storyBatch = GetNewScreenshotPathsLocked().Where(p => ScreenshotPositionInfo.TryParse(p)==null).ToList();
                _storyExcluded.UnionWith(_storyBatch);
                _shotActive = false;
                error = null;
                HelperLog.Write("Screenshot capture stopped, new=" + GetNewScreenshotPathsLocked().Count);
                return true;
            }
        }

        public List<string> GetNewScreenshotPaths()
        {
            lock (_shotSync) { return GetNewScreenshotPathsLocked(); }
        }

        private void StartLiveMapWatcher()
        {
            try
            {
                bool replayRecent = false;
                lock (_shotSync)
                {
                    List<string> existing = ListScreenshotPathsLocked();
                    _liveMapSeen = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                    string recent = FindLiveReplayScreenshot(existing);
                    if (recent != null)
                    {
                        _liveMapSeen.Remove(recent);
                        _liveReplayFile = recent;
                        replayRecent = true;
                        HelperLog.Write("Live map watcher will replay recent in-raid screenshot, file=" + Path.GetFileName(recent));
                    }
                }
                try
                {
                    string logsRoot = _watcher != null ? _watcher.LogsPath : "";
                    _raidEndLogFile = RaidMapDetector.FindLatestOutputFile(logsRoot) ?? "";
                    if (!string.IsNullOrEmpty(_raidEndLogFile)) _raidEndLogOffset = new FileInfo(_raidEndLogFile).Length;
                    HelperLog.Write("Live raid-end log baseline=" + (string.IsNullOrEmpty(_raidEndLogFile) ? "(none)" : Path.GetFileName(_raidEndLogFile)) + ", offset=" + _raidEndLogOffset);
                }
                catch { }
                try
                {
                    if (Process.GetProcessesByName("EscapeFromTarkov").Length > 0)
                    {
                        string startupLogs = _watcher != null ? _watcher.LogsPath : "";
                        string startupToken = null;
                        string startupMap = RaidMapDetector.DetectLatest(startupLogs, out startupToken);
                        if (!string.IsNullOrEmpty(startupMap)) MarkRaidStartedFromLog(startupMap, "startup");
                    }
                }
                catch { }
                _liveMapTimer = new Timer();
                _liveMapTimer.Interval = 350;
                _liveMapTimer.Tick += delegate
                {
                    try { LiveMapScreenshotTick(); }
                    catch (Exception ex) { HelperLog.Write("Live map watcher tick failed: " + ex.Message); }
                };
                _liveMapTimer.Start();
                HelperLog.Write("Live map watcher started, baseline=" + (_liveMapSeen == null ? 0 : _liveMapSeen.Count) + ", replayRecent=" + replayRecent);
            }
            catch (Exception ex) { HelperLog.Write("Live map watcher start failed: " + ex.Message); }
        }

        private string FindLiveReplayScreenshot(List<string> existing)
        {
            try
            {
                if (existing == null || existing.Count == 0) return null;
                string latest = existing[existing.Count - 1];
                if (ScreenshotPositionInfo.TryParse(latest) == null) return null;
                DateTime captured = File.GetLastWriteTimeUtc(latest);
                TimeSpan age = DateTime.UtcNow - captured;
                if (age < TimeSpan.Zero || age > TimeSpan.FromMinutes(30)) return null;
                if (Process.GetProcessesByName("EscapeFromTarkov").Length == 0) return null;
                string logs = _watcher != null ? _watcher.LogsPath : "";
                string token = null;
                if (string.IsNullOrEmpty(logs) || string.IsNullOrEmpty(RaidMapDetector.DetectLatest(logs, out token))) return null;
                DateTime? raidStartUtc = RaidMapDetector.LastRaidStartUtc(logs);
                if (!raidStartUtc.HasValue || captured < raidStartUtc.Value.AddSeconds(-2)) return null;
                return latest;
            }
            catch { return null; }
        }

        private void SetLiveMapSnapshot(LiveMapSnapshot snapshot)
        {
            lock (_liveMapSync)
            {
                _liveMapSeq++;
                snapshot.sequence = _liveMapSeq;
                _liveMapSnapshot = snapshot ?? new LiveMapSnapshot();
            }
        }

        private void PollRaidLifecycleLog()
        {
            try
            {
                string logsRoot = _watcher != null ? _watcher.LogsPath : "";
                if (string.IsNullOrEmpty(logsRoot)) return;
                string latest = RaidMapDetector.FindLatestOutputFile(logsRoot);
                if (string.IsNullOrEmpty(latest)) return;
                if (!string.Equals(latest, _raidEndLogFile, StringComparison.OrdinalIgnoreCase))
                {
                    bool hadFile = !string.IsNullOrEmpty(_raidEndLogFile);
                    _raidEndLogFile = latest;
                    _raidEndLogPending = "";
                    _raidEndLogOffset = new FileInfo(latest).Length;
                    if (hadFile) MarkRaidEndedFromLog("output-log-changed");
                    return;
                }
                long length = new FileInfo(latest).Length;
                if (length < _raidEndLogOffset) _raidEndLogOffset = 0;
                if (length == _raidEndLogOffset) return;
                int toRead = (int)Math.Min(length - _raidEndLogOffset, 4 * 1024 * 1024);
                byte[] buffer = new byte[toRead];
                int read;
                using (FileStream fs = new FileStream(latest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(_raidEndLogOffset, SeekOrigin.Begin);
                    read = fs.Read(buffer, 0, toRead);
                }
                if (read <= 0) return;
                _raidEndLogOffset += read;
                string chunk = Encoding.UTF8.GetString(buffer, 0, read);
                string combined = _raidEndLogPending + chunk;
                int keep = Math.Min(combined.Length, 512);
                _raidEndLogPending = keep > 0 ? combined.Substring(combined.Length - keep) : "";
                RaidLifecycleEvent ev = RaidMapDetector.FindLastLifecycleEvent(combined);
                if (ev.kind.Length > 0)
                {
                    _raidEndLogPending = "";
                    if (ev.kind == "end") MarkRaidEndedFromLog("output-log-marker");
                    else if (ev.kind == "map") MarkRaidStartedFromLog(ev.mapId, "output-log-map");
                }
            }
            catch { }
        }

        private void MarkRaidStartedFromLog(string mapId, string source)
        {
            if (string.IsNullOrEmpty(mapId)) return;
            lock (_liveMapSync)
            {
                if (_activeMap == mapId && _activeRaid.Length > 0) return;
                string logsRoot = _watcher != null ? _watcher.LogsPath : "";
                _activeRaid = CurrentRaidId(logsRoot, mapId);
                if (_activeRaid.Length == 0) _activeRaid = Guid.NewGuid().ToString("N");
                _activeMap = mapId;
                _autoEntry = RaidAuto && source != "startup";
                SetLiveMapSnapshot(new LiveMapSnapshot { hasFix=false, reason="raid-started", mapId=mapId, raidId=_activeRaid });
            }
            HelperLog.Write("Live raid started, map=" + mapId + ", source=" + source);
            SetCompactWindowForRaid(true, "raid-start");
            if (_autoEntry && _hotkeyOk && !Locked && IsBoard(_targetHwnd) && !IsIconic(_targetHwnd))
            {
                string error;
                if (!LockOverlay(out error)) HelperLog.Write("Raid lock skipped: "+error);
            }
        }

        private string CurrentRaidId(string logsRoot, string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return "";
            try
            {
                DateTime? start = RaidMapDetector.LastRaidStartUtc(logsRoot);
                if (start.HasValue) return "raid:" + start.Value.Ticks.ToString(CultureInfo.InvariantCulture) + ":" + mapId;
            }
            catch { }
            return "";
        }

        private void MarkRaidEndedFromLog(string source)
        {
            bool release;
            lock (_liveMapSync)
            {
                if (_activeRaid.Length == 0 && !_liveMapSnapshot.hasFix) return;
                release = RaidAuto || _autoEntry;
                _activeRaid = ""; _activeMap = ""; _autoEntry = false;
                SetLiveMapSnapshot(new LiveMapSnapshot { hasFix = false, reason = "raid-ended" });
            }
            if (release && Locked) { string ignored; UnlockOverlay(out ignored); }
            HelperLog.Write("Live raid ended, source=" + source);
            SetCompactWindowForRaid(false, "raid-end");
        }

        private void LiveMapScreenshotTick()
        {
            if (_exiting) return;
            PollRaidLifecycleLog();
            List<string> all;
            lock (_shotSync) { all = ListScreenshotPathsLocked(); }
            if (all.Count == 0)
            {
                if (_liveMapSeen != null) _liveMapSeen.Clear();
                _liveReplayFile = "";
                return;
            }
            if (_liveMapSeen == null)
            {
                _liveMapSeen = new HashSet<string>(all, StringComparer.OrdinalIgnoreCase);
                return;
            }
            HashSet<string> present = new HashSet<string>(all, StringComparer.OrdinalIgnoreCase);
            _liveMapSeen.RemoveWhere(delegate(string p) { return !present.Contains(p); });
            List<string> added = new List<string>();
            foreach (string file in all)
            {
                if (_liveMapSeen.Add(file)) added.Add(file);
            }
            if (added.Count == 0) return;
            added.Sort(delegate(string a, string b)
            {
                DateTime ta = File.GetLastWriteTimeUtc(a);
                DateTime tb = File.GetLastWriteTimeUtc(b);
                return tb.CompareTo(ta);
            });
            lock (_shotSync)
            {
                // Stop may arrive before this tick. Keep the stopped batch excluded too.
                added.RemoveAll(p => (_shotActive && !_shotBaseline.Contains(p)) || _storyExcluded.Contains(p));
                _storyExcluded.IntersectWith(present);
            }
            if (added.Count == 0) return;
            string replayFile = _liveReplayFile;
            _liveReplayFile = "";
            foreach (string candidateFile in added)
            {
                if (!string.Equals(candidateFile, replayFile, StringComparison.OrdinalIgnoreCase))
                {
                    QueuePriceLookup(candidateFile);
                    break;
                }
            }
            string selected = null;
            ScreenshotPositionInfo pos = null;
            foreach (string file in added)
            {
                ScreenshotPositionInfo candidate = ScreenshotPositionInfo.TryParse(file);
                if (candidate != null) { selected = file; pos = candidate; break; }
            }
            if (pos == null)
            {
                // Menu/stash screenshots have no raid coordinates. The same
                // screenshot watcher now sends the newest one through the offline
                // stash icon matcher and paints its price overlay.
                if (added.Count > 0) QueueStashScan(added[0]);
                SetLiveMapSnapshot(new LiveMapSnapshot { hasFix = false, reason = "no-coordinates" });
                return;
            }
            // A real raid screenshot supersedes any menu price labels.
            HideStashPriceOverlayUi("raid-screenshot");

            string logsRoot = _watcher != null ? _watcher.LogsPath : "";
            string presetToken = null;
            string mapId = null;
            string mapError = null;
            try
            {
                if (string.IsNullOrEmpty(logsRoot)) logsRoot = LogWatcher.DetectLogsPath();
                mapId = RaidMapDetector.DetectLatest(logsRoot, out presetToken);
            }
            catch (Exception ex) { mapError = ex.Message; }

            LiveMapSnapshot snap = new LiveMapSnapshot();
            snap.file = pos.file;
            snap.capturedAt = File.GetLastWriteTime(selected).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            snap.x = pos.x; snap.y = pos.y; snap.z = pos.z; snap.heading = pos.heading;
            if (!string.IsNullOrEmpty(mapId))
            {
                snap.hasFix = true;
                snap.mapId = mapId;
                snap.reason = "screenshot";
                snap.raidId = CurrentRaidId(logsRoot, mapId);
            }
            else
            {
                snap.hasFix = false;
                snap.reason = "no-map";
                snap.error = "已读取截图坐标，但没能从游戏日志识别当前地图。请确认游戏日志目录有效，或使用托盘菜单选择正确的 Logs 目录。";
                if (!string.IsNullOrEmpty(mapError)) snap.error += " " + mapError;
            }
            SetLiveMapSnapshot(snap);
            HelperLog.Write("Live screenshot=" + pos.file + ", map=" + (mapId ?? "?") + ", preset=" + (presetToken ?? "?")
                + ", world=" + pos.x.ToString("0.###", CultureInfo.InvariantCulture) + "," + pos.y.ToString("0.###", CultureInfo.InvariantCulture) + "," + pos.z.ToString("0.###", CultureInfo.InvariantCulture)
                + ", heading=" + pos.heading.ToString("0.#", CultureInfo.InvariantCulture));
        }

        private void QueuePriceLookup(string file)
        {
            if (_exiting || string.IsNullOrEmpty(file)) return;
            long seq = Interlocked.Increment(ref _priceLookupSeq);
            // A newer screenshot supersedes any previous price window immediately.
            // This hide must not increment the lookup sequence again (seq already
            // identifies the new lookup); "replaced" is therefore non-cancelling.
            if (_ui != null && !_ui.IsDisposed)
            {
                try
                {
                    _ui.BeginInvoke((Action)delegate
                    {
                        if (seq == Interlocked.Read(ref _priceLookupSeq)) HidePriceOverlayUi("replaced");
                    });
                }
                catch { }
            }
            int anchorX = int.MinValue, anchorY = int.MinValue;
            try
            {
                Point anchor = System.Windows.Forms.Cursor.Position;
                anchorX = anchor.X; anchorY = anchor.Y;
            }
            catch { }
            ThreadPool.QueueUserWorkItem(delegate { RunPriceLookup(file, seq, anchorX, anchorY); });
        }

        private void RunPriceLookup(string file, long seq, int anchorX, int anchorY)
        {
            try
            {
                if (_exiting || !File.Exists(file)) return;
                byte[] bytes = File.ReadAllBytes(file);
                if (seq != Interlocked.Read(ref _priceLookupSeq)) return;
                // ItemTooltipDetector works in screenshot pixels, while the cursor is
                // captured in desktop coordinates. Convert by the monitor bounds so a
                // task-board window on another part of the screen (or a game screenshot
                // at a different resolution / DPI) cannot poison the anchor with
                // negative or offset coordinates.
                int shotAnchorX = int.MinValue, shotAnchorY = int.MinValue;
                try
                {
                    if (anchorX != int.MinValue && anchorY != int.MinValue)
                    {
                        using (MemoryStream imageStream = new MemoryStream(bytes))
                        using (Bitmap shot = new Bitmap(imageStream))
                        {
                            Rectangle screen = Screen.FromPoint(new Point(anchorX, anchorY)).Bounds;
                            if (screen.Width > 0 && screen.Height > 0)
                            {
                                int mappedX = (int)Math.Round((anchorX - screen.Left) * (double)shot.Width / screen.Width);
                                int mappedY = (int)Math.Round((anchorY - screen.Top) * (double)shot.Height / screen.Height);
                                if (mappedX >= 0 && mappedY >= 0 && mappedX < shot.Width && mappedY < shot.Height)
                                {
                                    shotAnchorX = mappedX;
                                    shotAnchorY = mappedY;
                                }
                            }
                        }
                    }
                }
                catch { }
                ItemTooltipMatch match = ItemTooltipDetector.Detect(bytes, shotAnchorX, shotAnchorY);
                if (seq != Interlocked.Read(ref _priceLookupSeq)) return;
                if (match == null)
                {
                    HelperLog.Write("Price tooltip not found, file=" + Path.GetFileName(file)
                        + ", cursorScreen=" + anchorX.ToString(CultureInfo.InvariantCulture) + "," + anchorY.ToString(CultureInfo.InvariantCulture)
                        + ", cursorImage=" + shotAnchorX.ToString(CultureInfo.InvariantCulture) + "," + shotAnchorY.ToString(CultureInfo.InvariantCulture));
                    return;
                }
                string logsRoot = _watcher != null ? _watcher.LogsPath : "";
                string mode = ItemPriceService.DetectMode(logsRoot);
                if (seq != Interlocked.Read(ref _priceLookupSeq)) return;
                if (string.IsNullOrEmpty(match.ItemId))
                {
                    ItemPriceQuote missing = new ItemPriceQuote
                    {
                        ItemName = string.IsNullOrEmpty(match.ItemName) ? "未识别到物品名称" : match.ItemName,
                        Mode = mode,
                        Error = "从截图识别到“" + match.RawText + "”，但没有匹配到 Wiki 物品条目。",
                        AnchorX = anchorX,
                        AnchorY = anchorY
                    };
                    PostPriceOverlay(seq, missing);
                    HelperLog.Write("Price lookup unmatched OCR=" + match.RawText + ", score=" + match.Score.ToString("0.000", CultureInfo.InvariantCulture));
                    return;
                }
                ItemPriceQuote loading = new ItemPriceQuote
                {
                    ItemId = match.ItemId,
                    ItemName = match.ItemName,
                    Mode = mode,
                    Loading = true,
                    AnchorX = anchorX,
                    AnchorY = anchorY
                };
                PostPriceOverlay(seq, loading);
                ItemPriceQuote quote = ItemPriceService.Lookup(match, logsRoot);
                if (seq != Interlocked.Read(ref _priceLookupSeq)) return;
                quote.AnchorX = anchorX;
                quote.AnchorY = anchorY;
                PostPriceOverlay(seq, quote);
                HelperLog.Write("Price lookup item=" + quote.ItemName + ", mode=" + quote.Mode + ", winner=" + quote.Winner
                    + ", flea=" + quote.FleaPrice.ToString("0", CultureInfo.InvariantCulture)
                    + ", trader=" + quote.TraderName + ":" + quote.TraderPrice.ToString("0", CultureInfo.InvariantCulture)
                    + ", detection=" + (match != null ? match.DetectionKind : "")
                    + ", score=" + (match != null ? match.Score.ToString("0.000", CultureInfo.InvariantCulture) : "")
                    + ", cursorScreen=" + anchorX.ToString(CultureInfo.InvariantCulture) + "," + anchorY.ToString(CultureInfo.InvariantCulture)
                    + ", cursorImage=" + shotAnchorX.ToString(CultureInfo.InvariantCulture) + "," + shotAnchorY.ToString(CultureInfo.InvariantCulture)
                    + ", box=" + (match != null ? match.BoxLeft.ToString(CultureInfo.InvariantCulture) + "," + match.BoxTop.ToString(CultureInfo.InvariantCulture) + "-" + match.BoxRight.ToString(CultureInfo.InvariantCulture) + "," + match.BoxBottom.ToString(CultureInfo.InvariantCulture) : "")
                    + ", error=" + quote.Error);
            }
            catch (Exception ex)
            {
                HelperLog.Write("Price lookup failed: " + ex.Message);
                if (seq == Interlocked.Read(ref _priceLookupSeq))
                {
                    ItemPriceQuote error = new ItemPriceQuote { ItemName = "Wiki 物品价格", Error = "查询价格失败：" + ex.Message, AnchorX = anchorX, AnchorY = anchorY };
                    PostPriceOverlay(seq, error);
                }
            }
        }

        private void PostPriceOverlay(long seq, ItemPriceQuote quote)
        {
            try
            {
                if (_ui == null || _ui.IsDisposed) return;
                _ui.BeginInvoke((Action)delegate
                {
                    if (_exiting || seq != Interlocked.Read(ref _priceLookupSeq)) return;
                    ShowPriceOverlayUi(quote);
                });
            }
            catch { }
        }

        private void ShowPriceOverlayUi(ItemPriceQuote quote)
        {
            try
            {
                if (_priceOverlay == null || _priceOverlay.IsDisposed)
                {
                    _priceOverlay = new WikiPriceOverlayForm();
                    _priceOverlay.FormClosed += delegate(object sender, FormClosedEventArgs args)
                    {
                        if (!ReferenceEquals(_priceOverlay, sender)) return;
                        _priceOverlay = null;
                        StopPriceAutoHide();
                    };
                }
                _priceOverlay.SetQuote(quote);
                if (!_priceOverlay.Visible)
                {
                    _priceOverlay.Show();
                    _priceOverlay.SetQuote(quote);
                }
                _priceOverlay.TopMost = true;
                RefreshOverlayStack();
                if (quote.Loading) StopPriceAutoHide();
                else ArmPriceAutoHide();
                HelperLog.Write("Price overlay shown, item=" + quote.ItemName + ", loading=" + quote.Loading + ", winner=" + quote.Winner);
            }
            catch (Exception ex) { HelperLog.Write("Price overlay show failed: " + ex.Message); }
        }

        private void ArmPriceAutoHide()
        {
            if (_priceAutoHideTimer == null)
            {
                _priceAutoHideTimer = new Timer();
                _priceAutoHideTimer.Interval = PriceDisplayMilliseconds;
                _priceAutoHideTimer.Tick += delegate
                {
                    _priceAutoHideTimer.Stop();
                    HidePriceOverlayUi("auto-hide");
                };
            }
            _priceAutoHideTimer.Stop();
            _priceAutoHideTimer.Start();
        }

        private void StopPriceAutoHide()
        {
            try { if (_priceAutoHideTimer != null) _priceAutoHideTimer.Stop(); } catch { }
        }

        private void HidePriceOverlayUi(string reason)
        {
            WikiPriceOverlayForm overlay = _priceOverlay;
            _priceOverlay = null;
            StopPriceAutoHide();
            if (overlay != null)
            {
                // Explicit closes (for example exit) cancel any in-flight lookup too;
                // the automatic timeout must not cancel a newer screenshot's lookup.
                if (!string.Equals(reason, "auto-hide", StringComparison.Ordinal)
                    && !string.Equals(reason, "replaced", StringComparison.Ordinal))
                    Interlocked.Increment(ref _priceLookupSeq);
                try { overlay.Close(); } catch { }
                try { overlay.Dispose(); } catch { }
            }
            if (overlay == null) return;
            HelperLog.Write("Price overlay hidden, reason=" + reason);
        }

        private void HideStashPriceOverlayUi(string reason)
        {
            Interlocked.Increment(ref _stashScanSeq);
            Action close = delegate { CloseStashOverlayForm(reason); };
            try
            {
                if (_ui != null && !_ui.IsDisposed && _ui.InvokeRequired) _ui.BeginInvoke(close);
                else close();
            }
            catch { }
        }

        private void CloseStashOverlayForm(string reason)
        {
            StashPriceOverlayForm overlay = _stashOverlay;
            StopStashTimer(); _stashOverlay = null;
            if (overlay != null)
            {
                try { overlay.Close(); } catch { }
                try { overlay.Dispose(); } catch { }
                HelperLog.Write("Stash price overlay hidden, reason=" + reason);
            }
        }

        private void QueueStashScan(string file)
        {
            if (_exiting || string.IsNullOrEmpty(file)) return;
            long seq = Interlocked.Increment(ref _stashScanSeq);
            Action hideOld = delegate
            {
                if (seq == Interlocked.Read(ref _stashScanSeq)) CloseStashOverlayForm("replaced");
            };
            try
            {
                if (_ui != null && !_ui.IsDisposed)
                {
                    if (_ui.InvokeRequired) _ui.BeginInvoke(hideOld); else hideOld();
                }
            }
            catch { }
            HelperLog.Write("Stash price scan queued, file=" + Path.GetFileName(file));
            ThreadPool.QueueUserWorkItem(delegate { RunStashScan(file, seq); });
        }

        private Rectangle GetStashScreenshotScreenRect(int shotWidth, int shotHeight)
        {
            try
            {
                IntPtr game = FindGameWindow();
                if (game != IntPtr.Zero && IsWindow(game) && !IsIconic(game))
                {
                    RECT rc;
                    POINT origin = new POINT();
                    if (GetClientRect(game, out rc) && rc.Right > 100 && rc.Bottom > 100 && ClientToScreen(game, ref origin))
                        return new Rectangle(origin.X, origin.Y, rc.Right, rc.Bottom);
                }
            }
            catch { }
            Screen best = Screen.PrimaryScreen;
            double target = (double)shotWidth / Math.Max(1, shotHeight), bestDelta = double.MaxValue;
            foreach (Screen screen in Screen.AllScreens)
            {
                double delta = Math.Abs((double)screen.Bounds.Width / Math.Max(1, screen.Bounds.Height) - target);
                if (delta < bestDelta - 0.001) { best = screen; bestDelta = delta; }
            }
            return best.Bounds;
        }

        private void RunStashScan(string file, long seq)
        {
            try
            {
                if (_exiting || !File.Exists(file) || seq != Interlocked.Read(ref _stashScanSeq)) return;
                byte[] bytes = File.ReadAllBytes(file);
                DateTime scanStarted = DateTime.UtcNow;
                string ocrError;
                List<StashFoundItem> ocrItems = StashLabelDetector.Detect(bytes, out ocrError);
                bool ocrMode = ocrItems.Count > 0;
                StashScanResult scan;
                if (ocrMode)
                {
                    scan = new StashScanResult { Items = ocrItems };
                    using (MemoryStream picStream = new MemoryStream(bytes))
                    using (Bitmap pic = new Bitmap(picStream)) { scan.ImageWidth = pic.Width; scan.ImageHeight = pic.Height; }
                }
                else
                {
                    // Fallback for screenshots where the game did not render readable
                    // short labels: the bundled artwork templates are still used.
                    scan = StashScanner.Scan(bytes);
                }
                if (seq != Interlocked.Read(ref _stashScanSeq)) return;
                if (!string.IsNullOrEmpty(scan.Error))
                {
                    _stashLastSummary = "仓库截图识别失败：" + scan.Error;
                    HelperLog.Write("Stash price scan failed: " + scan.Error + ", file=" + Path.GetFileName(file));
                    return;
                }
                string logsRoot = _watcher != null ? _watcher.LogsPath : "";
                string mode = ItemPriceService.DetectMode(logsRoot);
                Rectangle desktop = GetStashScreenshotScreenRect(scan.ImageWidth, scan.ImageHeight);
                List<StashPriceLabel> labels = new List<StashPriceLabel>();
                Dictionary<string, ItemPriceQuote> priced = new Dictionary<string, ItemPriceQuote>(StringComparer.OrdinalIgnoreCase);
                Func<ItemTooltipMatch, ItemPriceQuote> lookup = scan.Items.Count > 0 ? ItemPriceService.BeginStashLookup(mode) : null;
                int missingPrice = 0, lowConfidence = 0;
                foreach (StashFoundItem item in scan.Items)
                {
                    if (seq != Interlocked.Read(ref _stashScanSeq)) return;
                    // The scanner already applied the contrast/quality threshold.
                    // Similar icons are still shown with the best match so the stash
                    // is not mostly left blank; the ambiguity count stays in logs.
                    if (item.Ambiguous > 1) lowConfidence++;
                    ItemPriceQuote quote;
                    if (!priced.TryGetValue(item.ItemId, out quote))
                    {
                        quote = lookup(new ItemTooltipMatch { ItemId = item.ItemId, ItemName = item.ItemName });
                        priced[item.ItemId] = quote;
                    }
                    double value = quote.Winner == "trader" ? quote.TraderPrice : quote.FleaPrice;
                    string priceText = value > 0 ? ((long)Math.Round(value)).ToString("N0", CultureInfo.InvariantCulture) + " ₽" : "";
                    if (priceText.Length > 0 && StashScanner.IsConfigurable(item.ItemId)) priceText = "≈" + priceText;
                    if (priceText.Length == 0) { missingPrice++; priceText = "无报价"; }
                    // For multi-cell items the price always belongs to the item's
                    // own bottom-right cell, not across the whole footprint.
                    float cell = item.CellSize;
                    RectangleF b = new RectangleF(item.Bounds.X + (item.CellsW - 1) * cell, item.Bounds.Y + (item.CellsH - 1) * cell, cell, cell);
                    Rectangle scr = new Rectangle(
                        desktop.Left + (int)Math.Round(b.X * desktop.Width / scan.ImageWidth),
                        desktop.Top + (int)Math.Round(b.Y * desktop.Height / scan.ImageHeight),
                        (int)Math.Round(b.Width * desktop.Width / scan.ImageWidth),
                        (int)Math.Round(b.Height * desktop.Height / scan.ImageHeight));
                    labels.Add(new StashPriceLabel { ItemId = item.ItemId, ItemName = item.ItemName, PriceText = priceText, Winner = quote.Winner, TraderName = quote.TraderName, ScreenBounds = scr });
                }
                _stashLastSummary = "仓库截图识别到 " + scan.Items.Count + " 件物品，标注 " + (labels.Count - missingPrice) + " 个价格" + (missingPrice > 0 ? "，无价格 " + missingPrice + " 件" : "") + (lowConfidence > 0 ? "，模糊匹配 " + lowConfidence + " 件" : "") + "（" + (ocrMode ? "OCR+图标" : "图标模板") + " · " + mode.ToUpperInvariant() + "）";
                HelperLog.Write("Stash price scan: mode=" + (ocrMode ? "ocr" : "icons") + ", elapsedMs=" + (DateTime.UtcNow - scanStarted).TotalMilliseconds.ToString("0") + ", ocrLinesMatched=" + ocrItems.Count + ", ocrError=" + ocrError + ", items=" + scan.Items.Count + ", priced=" + (labels.Count - missingPrice) + ", missing=" + missingPrice + ", lowConfidence=" + lowConfidence
                    + ", grid=" + scan.GridX.ToString("0.##", CultureInfo.InvariantCulture) + "," + scan.GridY.ToString("0.##", CultureInfo.InvariantCulture)
                    + " cell=" + scan.CellSize.ToString("0.##", CultureInfo.InvariantCulture) + ", cols=" + scan.Cols + ", rows=" + scan.Rows
                    + ", screen=" + desktop.X + "," + desktop.Y + "," + desktop.Width + "x" + desktop.Height + ", file=" + Path.GetFileName(file));
                foreach (StashFoundItem item in scan.Items)
                    HelperLog.Write("Stash item id=" + item.ItemId + ", name=" + item.ItemName + ", cell=" + item.Col + "," + item.Row + " " + item.CellsW + "x" + item.CellsH
                        + ", score=" + item.Score.ToString("0.0", CultureInfo.InvariantCulture) + ", amb=" + item.Ambiguous);
                if (labels.Count > 0) PostStashPriceOverlay(seq, labels);
            }
            catch (Exception ex)
            {
                _stashLastSummary = "仓库价格识别失败：" + ex.Message;
                HelperLog.Write("Stash price scan exception: " + ex);
            }
        }

        private void PostStashPriceOverlay(long seq, List<StashPriceLabel> labels)
        {
            try
            {
                if (_ui == null || _ui.IsDisposed) return;
                _ui.BeginInvoke((Action)delegate
                {
                    if (_exiting || seq != Interlocked.Read(ref _stashScanSeq)) return;
                    if (_stashOverlay == null || _stashOverlay.IsDisposed)
                    {
                        _stashOverlay = new StashPriceOverlayForm();
                        _stashOverlay.FormClosed += delegate(object sender, FormClosedEventArgs args)
                        {
                            if (!ReferenceEquals(_stashOverlay, sender)) return;
                            StopStashTimer(); _stashOverlay = null;
                        };
                    }
                    _stashOverlay.SetColors(StashTraderColor, StashFleaColor);
                    _stashOverlay.SetLabels(labels);
                    if (!_stashOverlay.Visible)
                    {
                        _stashOverlay.Show();
                        _stashOverlay.SetLabels(labels);
                    }
                    _stashOverlay.TopMost = true;
                    RefreshOverlayStack();
                    RestartStashTimer();
                    HelperLog.Write("Stash price overlay shown, labels=" + labels.Count);
                });
            }
            catch (Exception ex) { HelperLog.Write("Stash price overlay show failed: " + ex.Message); }
        }

        public Dictionary<string, object> GetLiveMapStatus()
        {
            lock (_liveMapSync)
            {
                LiveMapSnapshot snap = _liveMapSnapshot ?? new LiveMapSnapshot();
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["activeRaid"] = _activeRaid;
                d["activeMap"] = _activeMap;
                d["autoFocus"] = _autoEntry;
                d["session"] = _liveMapSession;
                d["sequence"] = _liveMapSeq;
                d["hasFix"] = snap.hasFix;
                d["reason"] = snap.reason ?? "";
                d["error"] = snap.error ?? "";
                if (!string.IsNullOrEmpty(snap.mapId)) d["mapId"] = snap.mapId;
                if (!string.IsNullOrEmpty(snap.raidId)) d["raidId"] = snap.raidId;
                if (!string.IsNullOrEmpty(snap.file))
                {
                    d["file"] = snap.file;
                    d["capturedAt"] = snap.capturedAt ?? "";
                    d["x"] = snap.x;
                    d["y"] = snap.y;
                    d["z"] = snap.z;
                    d["heading"] = snap.heading;
                }
                return d;
            }
        }

        public List<ScreenshotFileResult> AnalyzeScreenshots(List<string> files)
        {
            List<ScreenshotFileResult> results = new List<ScreenshotFileResult>();
            foreach (string file in files)
            {
                ScreenshotFileResult item = new ScreenshotFileResult();
                item.name = Path.GetFileName(file);
                item.kind = "other";
                item.faction = "";
                item.rawText = "";
                item.error = "";
                item.traderLevels = new List<TraderLoyaltyResult>();
                item.llNote = "";
                item.taskRows = new List<TaskListRowResult>();
                item.taskListNote = "";
                try
                {
                    byte[] bytes = File.ReadAllBytes(file);
                    ScreenOcrResult ocr = ScreenOcr.Read(bytes);
                    item.level = ocr.Level;
                    item.faction = ocr.Faction ?? "";
                    item.rawText = ocr.RawText ?? "";
                    item.error = ocr.Error ?? "";
                    item.kind = ClassifyScreenshot(ocr);
                    if (item.kind == "merchant")
                    {
                        string llError;
                        item.traderLevels = MerchantLoyaltyDetector.Detect(bytes, out llError);
                        item.llNote = llError ?? "";
                        HelperLog.Write("Merchant LL analyzed " + item.name + " count=" + item.traderLevels.Count + " note=" + item.llNote);
                    }
                    else if (item.kind == "task")
                    {
                        string llError;
                        item.traderLevels = MerchantLoyaltyDetector.DetectTaskStrip(bytes, out llError);
                        item.llNote = llError ?? "";
                        string taskError;
                        bool preferEnglish = !Regex.IsMatch(ocr.RawText ?? "", "[\u4e00-\u9fff]");
                        item.taskRows = TaskListDetector.Detect(bytes, out taskError, preferEnglish);
                        item.taskListNote = taskError ?? "";
                        HelperLog.Write("Task page analyzed " + item.name + " ll=" + item.traderLevels.Count + " rows=" + item.taskRows.Count
                            + " llNote=" + item.llNote + " taskNote=" + item.taskListNote);
                    }
                    HelperLog.Write("Screenshot analyzed " + item.name + " kind=" + item.kind + " level=" + (item.level.HasValue ? item.level.Value.ToString() : "?") + " faction=" + item.faction + " error=" + item.error);
                }
                catch (Exception ex)
                {
                    item.kind = "other";
                    item.rawText = "";
                    item.error = "识别截图失败：" + ex.Message;
                    HelperLog.Write("Screenshot analyze exception " + item.name + ": " + ex.Message);
                }
                results.Add(item);
            }
            return results;
        }

        private static string ClassifyScreenshot(ScreenOcrResult ocr)
        {
            string raw = ocr.RawText ?? "";
            string s = Regex.Replace(raw, @"\s+", "");
            if (s.Length == 0) return "other";
            if (s.Contains("总览") || s.Contains("战局数") || s.Contains("生存率") || s.Contains("存活率")
                || s.IndexOf("OVERALL", StringComparison.OrdinalIgnoreCase) >= 0
                || (s.IndexOf("PMC", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf("SCAV", StringComparison.OrdinalIgnoreCase) >= 0))
                return "overview";
            if (s.Contains("进行中") || (s.Contains("目标") && s.Contains("奖励"))) return "task";
            if (s.Contains("已补货") || s.Contains("己补货")) return "merchant";
            return "other";
        }

        internal static IntPtr FindGameWindow()
        {
            try
            {
                HashSet<int> pids = new HashSet<int>();
                try
                {
                    foreach (Process p in Process.GetProcessesByName("EscapeFromTarkov"))
                    {
                        try { pids.Add(p.Id); } catch { }
                    }
                }
                catch { }
                IntPtr best = IntPtr.Zero;
                int bestArea = 0;
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    if (!IsWindowVisible(h) || IsIconic(h)) return true;
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    bool candidate = pids.Contains((int)pid);
                    if (!candidate)
                    {
                        // Some game/elevation combinations hide the process from Process.GetProcessesByName.
                        // The EFT Unity window is still identifiable by its window class and title.
                        StringBuilder cls = new StringBuilder(128);
                        GetClassName(h, cls, cls.Capacity);
                        if (cls.ToString() == "UnityWndClass")
                        {
                            StringBuilder title = new StringBuilder(512);
                            GetWindowText(h, title, title.Capacity);
                            if (title.ToString().IndexOf("EscapeFromTarkov", StringComparison.OrdinalIgnoreCase) >= 0) candidate = true;
                        }
                    }
                    if (!candidate) return true;
                    RECT r;
                    if (!GetWindowRect(h, out r)) return true;
                    int area = Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
                    if (area > bestArea) { best = h; bestArea = area; }
                    return true;
                }, IntPtr.Zero);
                return best;
            }
            catch { return IntPtr.Zero; }
        }

        public void SetReadLogs(bool enabled)
        {
            if (_watcher != null) _watcher.ReadLogs = enabled;
            _config.ReadLogs = enabled;
            ConfigStore.Save(_config);
            UpdateTrayTextOnUi();
        }

        public void SelectLogsFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择 Escape from Tarkov 的 Logs 目录（通常为 ...\\build\\Logs 或 ...\\Escape From Tarkov\\Logs）";
                dlg.ShowNewFolderButton = false;
                try
                {
                    string current = _watcher.LogsPath;
                    if (!string.IsNullOrEmpty(current) && Directory.Exists(current)) dlg.SelectedPath = current;
                }
                catch { }
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    string path = dlg.SelectedPath;
                    try
                    {
                        if (Directory.Exists(Path.Combine(path, "Logs"))) path = Path.Combine(path, "Logs");
                        else if (File.Exists(Path.Combine(path, "build", "EscapeFromTarkov.exe")))
                        {
                            string candidate = Path.Combine(path, "build", "Logs");
                            if (Directory.Exists(candidate)) path = candidate;
                        }
                    }
                    catch { }
                    _watcher.SetLogsPath(path);
                    _config.LogsPath = path;
                    ConfigStore.Save(_config);
                    if (_tray != null)
                    {
                        try { _tray.ShowBalloonTip(2500, "塔科夫工具", "已设置游戏日志目录：" + path, ToolTipIcon.Info); } catch { }
                    }
                }
            }
        }

        public void SelectLogsFolderFromUi()
        {
            if (_ui == null || _ui.IsDisposed) return;
            try { _ui.BeginInvoke((Action)(delegate { SelectLogsFolder(); })); } catch { }
        }

        private void ToggleReadLogsFromUi()
        {
            SetReadLogs(!_watcher.ReadLogs);
        }

        public void SelectLogsFolderFromHttp()
        {
            // Called from HTTP worker thread; UI dialog must run on UI thread.
            try
            {
                if (_ui != null && !_ui.IsDisposed)
                {
                    _ui.Invoke((Action)(delegate { SelectLogsFolder(); }));
                }
            }
            catch { }
        }

        private void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            if(_display!=null)_display.Stop();
            if (_choiceDialog != null) _choiceDialog.Close();
            try
            {
                if (_locked)
                {
                    IntPtr h = _lockedHwnd;
                    string err;
                    UnlockOverlay(out err);
                    if (h != IntPtr.Zero && IsWindow(h)) PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
                }
                else
                {
                    IntPtr h = IsBoard(_boardWindow) ? _boardWindow : FindOverlayWindow();
                    if (h != IntPtr.Zero && IsWindow(h)) PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch { }
            try { if (_timer != null) _timer.Stop(); } catch { }
            try { if (_geometryWatchTimer != null) _geometryWatchTimer.Stop(); } catch { }
            try { if (_liveMapTimer != null) { _liveMapTimer.Stop(); _liveMapTimer.Dispose(); } } catch { }
            try { if (_hotkey != null) _hotkey.Dispose(); } catch { }
                try { if (_mapOnlyHotkey != null) _mapOnlyHotkey.Dispose(); } catch { }
            try { if (_stashHotkey != null) _stashHotkey.Dispose(); } catch { }
            try { if (_server != null) _server.Stop(); } catch { }
            try { if (_watcher != null) _watcher.Dispose(); } catch { }
            try { if (_tray != null) _tray.Dispose(); } catch { }
            try { if (_ui != null) _ui.Dispose(); } catch { }
            ExitThread();
        }

        public bool BeginUpdateInstall(string channel, out string error)
        {
            if (_exiting) { error = "助手正在退出。"; return false; }
            return UpdateService.BeginInstall(channel, out error);
        }

        private void OnUpdateInstallReady()
        {
            try
            {
                if (_ui == null || _ui.IsDisposed) return;
                _ui.BeginInvoke((Action)BeginApplyDownloadedUpdate);
            }
            catch { }
        }

        private void BeginApplyDownloadedUpdate()
        {
            if (_exiting) return;
            string installer = UpdateService.GetReadyInstaller();
            if (string.IsNullOrEmpty(installer) || !File.Exists(installer))
            {
                UpdateService.SetError("更新安装包不存在。");
                return;
            }
            try
            {
                string target = Application.ExecutablePath;
                string arguments = "/apply-update " + Process.GetCurrentProcess().Id.ToString() + " \"" + target + "\"";
                ProcessStartInfo psi = new ProcessStartInfo(installer, arguments);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(target);
                Process.Start(psi);
                UpdateService.MarkRestarting();
                HelperLog.Write("Update installer started, target=" + target);
                ExitApplication();
            }
            catch (Exception ex)
            {
                try { HelperLog.Write("Update apply start failed: " + ex.Message); } catch { }
                UpdateService.SetError("无法启动更新程序：" + ex.Message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { lock (_sync) { if (_locked) ReleaseMouseLock(); } } catch { }
                if(_display!=null)_display.Stop();
                if (_stackTimer != null) { _stackTimer.Dispose(); _stackTimer=null; }
                if (IsBoard(_pinnedBoard)) SetWindowPos(_pinnedBoard, HWND_NOTOPMOST, 0, 0, 0, 0, StackFlags);
                try { if (_recoveryPopup != null) _recoveryPopup.Close(); } catch { }
                try { UpdateService.InstallReady -= OnUpdateInstallReady; } catch { }
                try { ApplyPositioningWindowChrome(_targetHwnd, false); } catch { }
                try { HidePriceOverlayUi("dispose"); } catch { }
                try { if (_geometryWatchTimer != null) { _geometryWatchTimer.Stop(); _geometryWatchTimer.Dispose(); } } catch { }
                try { if (_targetHwnd != IntPtr.Zero && IsWindow(_targetHwnd)) CaptureWindowGeometry(_targetHwnd); } catch { }
                try { if (_compactWatchTimer != null) { _compactWatchTimer.Stop(); _compactWatchTimer.Dispose(); } } catch { }
                try { if (_liveMapTimer != null) { _liveMapTimer.Stop(); _liveMapTimer.Dispose(); } } catch { }
                try { if (_hotkey != null) _hotkey.Dispose(); } catch { }
                try { if (_mapOnlyHotkey != null) _mapOnlyHotkey.Dispose(); } catch { }
                try { HideStashPriceOverlayUi("dispose"); } catch { }
                try { if (_stashHotkey != null) _stashHotkey.Dispose(); } catch { }
                try { if (_server != null) _server.Stop(); } catch { }
                try { if (_watcher != null) _watcher.Dispose(); } catch { }
                try { if (_tray != null) _tray.Dispose(); } catch { }
                try { if (_ui != null) _ui.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        // ---------- window helpers ----------
        private static IntPtr FindOverlayWindow()
        {
            IntPtr best = IntPtr.Zero;
            int bestArea = 0;
            bool bestIsHelperTitle = false;
            bool bestIsTopmost = false;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                StringBuilder cls = new StringBuilder(128);
                GetClassName(h, cls, cls.Capacity);
                if (cls.ToString() != "Chrome_WidgetWin_1") return true;
                StringBuilder title = new StringBuilder(512);
                GetWindowText(h, title, title.Capacity);
                string t = title.ToString();
                if (t.Trim() != "塔科夫工具") return true;
                bool helperTitle = t.IndexOf("塔科夫工具", StringComparison.Ordinal) >= 0;
                bool topmost = (GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0;
                RECT r;
                if (!GetWindowRect(h, out r)) return true;
                int area = Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
                bool better = best == IntPtr.Zero;
                if (!better)
                {
                    if (helperTitle != bestIsHelperTitle) better = helperTitle;
                    else if (topmost != bestIsTopmost) better = topmost;
                    else if (area > bestArea) better = true;
                }
                if (better) { best = h; bestArea = area; bestIsHelperTitle = helperTitle; bestIsTopmost = topmost; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        private static void FocusGame()
        {
            try
            {
                IntPtr game = FindGameWindow();
                if (game == IntPtr.Zero) return;
                if (GetForegroundWindow() == game) return;
                uint fgPid;
                uint targetPid;
                uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out fgPid);
                uint targetThread = GetWindowThreadProcessId(game, out targetPid);
                uint cur = GetCurrentThreadId();
                AttachThreadInput(cur, fgThread, true);
                AttachThreadInput(cur, targetThread, true);
                SetForegroundWindow(game);
                AttachThreadInput(cur, targetThread, false);
                AttachThreadInput(cur, fgThread, false);
            }
            catch { }
        }

        private const int GWL_EXSTYLE = -20;
        private const int GWL_STYLE = -16;
        private const long WS_THICKFRAME = 0x00040000L;
        private const long WS_MAXIMIZEBOX = 0x00010000L;
        private const long WS_EX_LAYERED = 0x80000L;
        private const long WS_EX_TRANSPARENT = 0x20L;
        private const long WS_EX_TOPMOST = 0x00000008L;
        private const long WS_EX_NOACTIVATE = 0x08000000L;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int SW_SHOWNOACTIVATE = 4;
        private const int SW_RESTORE = 9;
        private const int SW_MAXIMIZE = 3;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
        private struct POINT { public int X, Y; }
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
        [DllImport("user32.dll")] private static extern int GetWindowRgn(IntPtr hWnd, IntPtr hRgn);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateEllipticRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern bool EqualRgn(IntPtr a, IntPtr b);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
    }

    internal static class OverlayLayout
    {
        // The small fixed-size overlays requested by the user: the red-box area
        // at the upper-left of a 2560x1440 desktop.
        public const int Width = 380;
        public const int Height = 367;
        public const int MarginLeft = 4;
        public const int MarginTop = 8;
        public const int ExpandedWidth = 570;
        public const int ExpandedHeight = 980;
    }

    internal static class BrowserLocator
    {
        public static string Find()
        {
            List<string> candidates = new List<string>();
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
                {
                    if (k != null) candidates.Add((k.GetValue("") as string) ?? "");
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
                {
                    if (k != null) candidates.Add((k.GetValue("") as string) ?? "");
                }
            }
            catch { }
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            candidates.Add(Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"));
            candidates.Add(Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"));
            candidates.Add(Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"));
            candidates.Add(Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"));
            candidates.Add(Path.Combine(local, @"Google\Chrome\Application\chrome.exe"));
            foreach (string c in candidates)
            {
                try { if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c; } catch { }
            }
            return "";
        }
    }

    internal static class BrowserLauncher
    {
        public static bool DiagCalled;
        public static bool DiagProcessStarted;
        public static int DiagPid;
        public static int DiagEdgeCount = -1;
        public static string DiagBrowser = "";
        public static string DiagProfile = "";
        public static string DiagArgs = "";
        public static string DiagError = "";
        public static string DiagException = "";
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;

        public static bool Launch(int port, out string error)
        {
            return Launch(port, out error, false, OverlayLayout.ExpandedWidth, OverlayLayout.ExpandedHeight);
        }

        public static bool Launch(int port, out string error, bool compact)
        {
            return Launch(port, out error, compact,
                compact ? OverlayLayout.Width : OverlayLayout.ExpandedWidth,
                compact ? OverlayLayout.Height : OverlayLayout.ExpandedHeight);
        }

        public static bool Launch(int port, out string error, bool compact, int windowWidth, int windowHeight,
            int windowX = int.MinValue, int windowY = int.MinValue, bool startMaximized = false)
        {
            error = null;
            DiagCalled = true;
            try
            {
                string browser = BrowserLocator.Find();
                DiagBrowser = browser ?? "";
                if (string.IsNullOrEmpty(browser))
                {
                    error = "没有找到 Microsoft Edge 或 Google Chrome。请安装其中之一后重试。";
                    DiagError = error;
                    return false;
                }
                bool isEdge = Path.GetFileName(browser).IndexOf("msedge", StringComparison.OrdinalIgnoreCase) >= 0;
                string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TarkovQuestOps", isEdge ? "EdgeProfile" : "ChromeProfile");
                DiagProfile = profile;
                Directory.CreateDirectory(profile);
                Rectangle work = Screen.PrimaryScreen.WorkingArea;
                int w = Math.Max(220, windowWidth);
                int h = Math.Max(160, windowHeight);
                int x = windowX == int.MinValue ? Math.Max(work.Left, work.Left + OverlayLayout.MarginLeft) : windowX;
                int y = windowY == int.MinValue ? Math.Max(work.Top, work.Top + OverlayLayout.MarginTop) : windowY;
                string url = "http://127.0.0.1:" + port + "/";
                // Use a dedicated browser profile. With the user's default Edge profile,
                // Edge may restore the previous session instead of opening the --app window.
                string args = "--app=" + url
                    + " --user-data-dir=\"" + profile + "\""
                    + " --no-first-run --no-default-browser-check --disable-sync"
                    // Software compositing keeps the native layered color-key
                    // transparency working in pure-map mode (GPU/DirectComposition
                    // surfaces ignore LWA_COLORKEY).
                    + " --disable-gpu"
                    + " --disable-features=msEdgeFirstRunExperience,msEdgeSyncPromo,msEdgeOnRamp"
                    // Edge intercepts right drags before the page can cancel them.
                    // Keep native gestures out of this dedicated app process only.
                    + (isEdge ? ",msEdgeMouseGestureSupported,msEdgeMouseGestureDefaultEnabled" : "")
                    + " --disable-session-crashed-bubble --hide-crash-restore-bubble"
                    + " --window-size=" + w + "," + h
                    + " --window-position=" + x + "," + y
                    + (startMaximized ? " --start-maximized" : "");
                DiagArgs = args;
                ProcessStartInfo psi = new ProcessStartInfo(browser, args);
                // Launch through the Windows shell. Direct Process.Start of
                // msedge can exit immediately on locked-down setups where the
                // helper has restricted AppData access; ShellExecute works.
                psi.UseShellExecute = true;
                HelperLog.Write("Browser launch browser=" + browser + " profile=" + profile + " args=" + args);
                Process launched = Process.Start(psi);
                DiagProcessStarted = true;
                DiagPid = launched == null ? 0 : launched.Id;
                HelperLog.Write("Browser Process.Start returned pid=" + (launched == null ? "(null)" : launched.Id.ToString()));
                if (launched != null)
                {
                    int launchedPid = launched.Id;
                    Thread monitor = new Thread(delegate()
                    {
                        try
                        {
                            Thread.Sleep(3500);
                            bool alive = false;
                            try { Process.GetProcessById(launchedPid); alive = true; } catch { }
                            DiagEdgeCount = Process.GetProcessesByName("msedge").Length;
                            HelperLog.Write("Browser monitor pid=" + launchedPid + " alive=" + alive + " msedge_count=" + DiagEdgeCount);
                        }
                        catch { }
                    });
                    monitor.IsBackground = true;
                    monitor.Start();
                }
                return true;
            }
            catch (Exception ex)
            {
                DiagException = ex.GetType().Name + ": " + ex.Message;
                DiagError = "启动任务板窗口失败：" + ex.Message;
                HelperLog.Write("Browser launch exception: " + ex);
                error = "启动任务板窗口失败：" + ex.Message;
                return false;
            }
        }

        public static bool ActivateExistingWindow()
        {
            IntPtr best = IntPtr.Zero;
            int bestArea = 0;
            bool bestHelperTitle = false;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                StringBuilder cls = new StringBuilder(128);
                GetClassName(h, cls, cls.Capacity);
                if (cls.ToString() != "Chrome_WidgetWin_1") return true;
                StringBuilder title = new StringBuilder(512);
                GetWindowText(h, title, title.Capacity);
                string t = title.ToString();
                if (t.IndexOf("塔科夫工具", StringComparison.Ordinal) < 0) return true;
                bool helperTitle = t.IndexOf("塔科夫工具", StringComparison.Ordinal) >= 0;
                RECT r;
                if (!GetWindowRect(h, out r)) return true;
                int area = Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
                if (helperTitle && !bestHelperTitle) { best = h; bestArea = area; bestHelperTitle = true; }
                else if (helperTitle == bestHelperTitle && area > bestArea) { best = h; bestArea = area; bestHelperTitle = helperTitle; }
                return true;
            }, IntPtr.Zero);
            if (best == IntPtr.Zero) return false;
            if (IsIconic(best)) ShowWindow(best, SW_RESTORE);
            ShowWindow(best, SW_SHOW);
            SetForegroundWindow(best);
            return true;
        }

        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
    }

    internal static class ExistingInstanceHelper
    {
        public static bool TryActivate(out string error)
        {
            error = null;
            for (int port = 31777; port <= 31786; port++)
            {
                string status = GetStatus(port);
                if (string.IsNullOrEmpty(status) || status.IndexOf("\"helper\":true", StringComparison.Ordinal) < 0) continue;
                if (status.Contains("\"closeMode\""))
                {
                    try
                    {
                        string origin = "http://127.0.0.1:" + port;
                        var req = (HttpWebRequest)WebRequest.Create(origin + "/api/show-board");
                        req.Proxy = null;
                        req.Timeout = 1500;
                        req.Method = "POST";
                        req.Headers["Origin"] = origin;
                        req.ContentLength = 0;
                        using (var response = req.GetResponse()) return true;
                    }
                    catch { }
                }
                bool targetFound = status.IndexOf("\"targetFound\":true", StringComparison.Ordinal) >= 0;
                if (targetFound && BrowserLauncher.ActivateExistingWindow()) return true;
                string launchError;
                bool compact = status.IndexOf("\"compactWindow\":true", StringComparison.Ordinal) >= 0;
                HelperConfig geometry = ConfigStore.Load();
                int launchWidth = compact ? geometry.CompactWindowWidth : geometry.NormalWindowWidth;
                int launchHeight = compact ? geometry.CompactWindowHeight : geometry.NormalWindowHeight;
                int launchX = compact ? geometry.CompactWindowX : geometry.NormalWindowX;
                int launchY = compact ? geometry.CompactWindowY : geometry.NormalWindowY;
                bool launchMaximized = compact ? geometry.CompactWindowMaximized : geometry.NormalWindowMaximized;
                if (BrowserLauncher.Launch(port, out launchError, compact, launchWidth, launchHeight, launchX, launchY, launchMaximized)) return true;
                error = launchError;
                return false;
            }
            error = "助手已经在运行，但没有找到任务板服务。请从系统托盘的“显示任务板”重新打开窗口。";
            return false;
        }

        private static string GetStatus(int port)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/status");
                req.Method = "GET";
                req.Proxy = null;
                req.Timeout = 700;
                req.ReadWriteTimeout = 700;
                using (WebResponse resp = req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch { return null; }
        }
    }

    internal class HotkeyWindow : NativeWindow, IDisposable
    {
        public event Action HotkeyPressed;
        private bool _registered;
        private uint _modifiers = DefaultModifiers;
        private uint _vk = (uint)DefaultKey;
        private const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;
        public const uint DefaultModifiers = MOD_CONTROL | MOD_ALT;
        public const int DefaultKey = 0x4C; // L
        public const uint DefaultMapOnlyModifiers = MOD_CONTROL | MOD_ALT;
        public const int DefaultMapOnlyKey = 0x4D; // M
        private const uint AllowedModifierMask = MOD_ALT | MOD_CONTROL | MOD_SHIFT | MOD_WIN;

        public bool Registered { get { return _registered; } }

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        public static bool IsFunctionKey(int vk) { return vk >= 0x70 && vk <= 0x87; } // F1-F24

        public static bool IsSupportedKey(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return true; // A-Z
            if (vk >= 0x30 && vk <= 0x39) return true; // 0-9
            if (IsFunctionKey(vk)) return true;
            switch (vk)
            {
                case 0x20: case 0x09: case 0x0D: case 0x2D: case 0x2E:
                case 0x24: case 0x23: case 0x21: case 0x22:
                case 0x25: case 0x26: case 0x27: case 0x28:
                    return true;
            }
            return false;
        }

        public static bool IsValidGesture(uint modifiers, int vk)
        {
            if ((modifiers & ~AllowedModifierMask) != 0) return false;
            if (!IsSupportedKey(vk)) return false;
            bool hasStrongModifier = (modifiers & (MOD_CONTROL | MOD_ALT | MOD_WIN)) != 0;
            // A bare letter/digit/Shift+letter would hijack typing; F1-F24 may be used alone.
            return hasStrongModifier || IsFunctionKey(vk);
        }

        public static string KeyName(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (IsFunctionKey(vk)) return "F" + (vk - 0x70 + 1);
            switch (vk)
            {
                case 0x20: return "Space";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x24: return "Home";
                case 0x23: return "End";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
            }
            return null;
        }

        public static string Format(uint modifiers, int vk)
        {
            List<string> parts = new List<string>();
            if ((modifiers & MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((modifiers & MOD_ALT) != 0) parts.Add("Alt");
            if ((modifiers & MOD_SHIFT) != 0) parts.Add("Shift");
            if ((modifiers & MOD_WIN) != 0) parts.Add("Win");
            string keyName = KeyName(vk);
            if (keyName == null) return "(未知快捷键)";
            parts.Add(keyName);
            return string.Join("+", parts.ToArray());
        }

        public bool Register(uint modifiers, int key)
        {
            if (_registered && modifiers == _modifiers && (uint)key == _vk) return true;
            uint oldModifiers = _modifiers;
            uint oldVk = _vk;
            bool hadOld = _registered;
            try
            {
                if (hadOld) UnregisterHotKey(this.Handle, 1);
                _registered = false;
                bool ok = RegisterHotKey(this.Handle, 1, modifiers | MOD_NOREPEAT, (uint)key);
                if (ok)
                {
                    _registered = true;
                    _modifiers = modifiers;
                    _vk = (uint)key;
                    return true;
                }
                if (hadOld)
                {
                    _registered = RegisterHotKey(this.Handle, 1, oldModifiers | MOD_NOREPEAT, oldVk);
                    _modifiers = oldModifiers;
                    _vk = oldVk;
                }
                return false;
            }
            catch
            {
                _registered = false;
                return false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                Action handler = HotkeyPressed;
                if (handler != null) handler();
                return;
            }
            base.WndProc(ref m);
        }
        public void Dispose()
        {
            try { if (_registered) UnregisterHotKey(this.Handle, 1); } catch { }
            try { DestroyHandle(); } catch { }
            _registered = false;
        }
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }

    // Read the same global status as the public EFT status banner. Never wait
    // for the external network on a local UI request or the window thread.
    internal static class BsgServerStatus
    {
        private const string Endpoint = "https://status.escapefromtarkov.com/api/global/status";
        private static readonly object Gate = new object();
        private static DateTime checkedUtc = DateTime.MinValue;
        private static bool busy;
        private static int code = -2;

        static BsgServerStatus()
        {
            // Also work when the price service has not initialized networking yet.
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch (NotSupportedException) { }
        }

        public static int Poll()
        {
            lock (Gate)
            {
                double age = (DateTime.UtcNow - checkedUtc).TotalSeconds;
                if (!busy && (age < 0 || age >= (code < 0 ? 30 : 60)))
                {
                    busy = true;
                    ThreadPool.QueueUserWorkItem(Refresh);
                }
                return age > 90 || age < 0 ? -2 : code;
            }
        }

        public static object Snapshot()
        {
            lock (Gate)
            {
                return new {
                    code = Poll(),
                    time = checkedUtc == DateTime.MinValue ? "" : checkedUtc.ToLocalTime().ToString("HH:mm:ss")
                };
            }
        }

        internal static int Parse(string body)
        {
            var obj = new JavaScriptSerializer { MaxJsonLength = 16384 }.DeserializeObject(body) as Dictionary<string, object>;
            object raw;
            if (obj == null || !obj.TryGetValue("status", out raw) || !(raw is int)) return -1;
            int value = (int)raw;
            return value >= 0 && value <= 3 ? value : -1;
        }

        private static void Refresh(object unused)
        {
            int result = -1;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(Endpoint);
                request.Timeout = 7000;
                request.ReadWriteTimeout = 7000;
                request.UserAgent = "TarkovTool/" + UpdateService.CurrentVersion;
                request.AllowAutoRedirect = false;
                request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                request.Accept = "application/json";
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        char[] buffer = new char[16385];
                        int length = reader.ReadBlock(buffer, 0, buffer.Length);
                        if (length < buffer.Length) result = Parse(new string(buffer, 0, length));
                    }
                }
            }
            catch (Exception ex) { HelperLog.Write("BSG status unavailable: " + ex.GetType().Name); }
            finally
            {
                lock (Gate)
                {
                    code = result;
                    checkedUtc = DateTime.UtcNow;
                    busy = false;
                }
            }
        }
    }


    internal class HttpServer : IDisposable
    {
        private readonly HelperContext _ctx;
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _stop;
        public int Port { get; private set; }
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public HttpServer(HelperContext context)
        {
            _ctx = context;
        }

        public bool Start()
        {
            for (int p = 31777; p <= 31786; p++)
            {
                try
                {
                    TcpListener listener = new TcpListener(IPAddress.Loopback, p);
                    listener.Start();
                    _listener = listener;
                    Port = p;
                    _thread = new Thread(AcceptLoop);
                    _thread.IsBackground = true;
                    _thread.Start();
                    return true;
                }
                catch { }
            }
            return false;
        }

        private void AcceptLoop()
        {
            while (!_stop)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(HandleClient, client);
                }
                catch (SocketException)
                {
                    if (_stop) break;
                }
                catch { if (_stop) break; }
            }
        }

        private void HandleClient(object state)
        {
            TcpClient client = (TcpClient)state;
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 15000;
                    client.SendTimeout = 15000;
                    NetworkStream stream = client.GetStream();
                    string header;
                    byte[] body;
                    if (!ReadRequest(stream, out header, out body)) return;
                    string[] lines = header.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] first = lines[0].Split(' ');
                    if (first.Length < 2) return;
                    string method = first[0].ToUpperInvariant();
                    string path = first[1];
                    int q = path.IndexOf('?');
                    if (q >= 0) path = path.Substring(0, q);
                    Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int c = lines[i].IndexOf(':');
                        if (c > 0) headers[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
                    }
                    string origin = "";
                    if (headers.ContainsKey("Origin")) origin = headers["Origin"];
                    bool sameOrigin = origin == "http://127.0.0.1:" + Port || origin == "http://localhost:" + Port;

                    if (path == "/" || path == "/index.html")
                    {
                        ServePage(stream);
                        return;
                    }
                    if (path == "/favicon.ico") { SendResponse(stream, 204, "No Content", "text/plain", new byte[0]); return; }
                    if (path == "/api/task-catalog" && method == "GET")
                    {
                        TaskCatalog.Start();
                        SendJson(stream, 200, TaskCatalog.Snapshot());
                        return;
                    }
                    if (path == "/api/status" && method == "GET")
                    {
                        Dictionary<string, object> st = new Dictionary<string, object>();
                        st["helper"] = true;
                    st["version"] = UpdateService.CurrentVersion;
                        st["stashTimed"] = _ctx.StashTimed;
                        st["stashSeconds"] = _ctx.StashSeconds;
                        st["circleDiameter"] = _ctx.CircleDiameter;
                        st["display"] = _ctx.DisplayStatus(false);
                        st["raidAuto"] = _ctx.RaidAuto;
                        st["closeMode"] = _ctx.CloseMode;
                        st["trayAvailable"] = _ctx.TrayAvailable;
                        st["recoveryEnabled"] = _ctx.RecoveryEnabled;
                        st["bsgStatus"] = BsgServerStatus.Snapshot();
                        st["port"] = Port;
                        st["locked"] = _ctx.Locked;
                        st["targetFound"] = _ctx.TargetFound;
                        st["readLogs"] = _ctx.ReadLogs;
                        st["logPath"] = _ctx.LogsPath;
                        st["logError"] = _ctx.LogsError;
                        st["logPathValid"] = _ctx.LogsPathValid;
                        st["logPathProblem"] = _ctx.LogsPathProblem;
                        st["hotkeyOk"] = _ctx.HotkeyOk;
                        st["hotkey"] = _ctx.HotkeyText;
                        st["hotkeyModifiers"] = _ctx.HotkeyModifiers;
                        st["hotkeyKey"] = _ctx.HotkeyKey;
                        st["mapOnlyHotkeyOk"] = _ctx.MapOnlyHotkeyOk;
                        st["mapOnlyHotkey"] = _ctx.MapOnlyHotkeyText;
                        st["mapOnlyHotkeyModifiers"] = _ctx.MapOnlyHotkeyModifiers;
                        st["mapOnlyHotkeyKey"] = _ctx.MapOnlyHotkeyKey;
                        st["mapOnlyHotkeySequence"] = _ctx.MapOnlyHotkeySequence;
                        st["compactWindow"] = _ctx.CompactWindow;
                        st["liveMap"] = _ctx.GetLiveMapStatus();
                        st["keepTopmost"] = _ctx.Locked;
                        st["windowOpacity"] = _ctx.WindowOpacity;
                    st["windowOpacityActive"] = _ctx.WindowOpacityActive;
                    st["pureMapMode"] = _ctx.PureMapMode;
                    st["windowBorderless"] = _ctx.WindowBorderless;
                        st["windowOpacityDebug"] = _ctx.WindowOpacityDebug;
                        st["timerTickCount"] = _ctx.TimerTickCount;
                        st["gameFound"] = HelperContext.FindGameWindow() != IntPtr.Zero;
                        st["screenshotDir"] = _ctx.ScreenshotDir;
                        st["screenshotDirExists"] = _ctx.ScreenshotDirExists;
                        st["screenshotDirValid"] = _ctx.ScreenshotDirValid;
                        st["screenshotDirProblem"] = _ctx.ScreenshotDirProblem;
                        st["autoCleanScreenshots"] = _ctx.AutoCleanScreenshots;
                        st["autoCleanIntervalSeconds"] = _ctx.AutoCleanIntervalSeconds;
                        st["priceDisplayMilliseconds"] = _ctx.PriceDisplayMilliseconds;
                        st["stashPriceHotkey"] = _ctx.StashHotkeyText;
                        st["stashPriceHotkeyModifiers"] = _ctx.StashHotkeyModifiers;
                        st["stashPriceHotkeyKey"] = _ctx.StashHotkeyKey;
                        st["mapMouseButtons"] = _ctx.MapMouseButtons;
                        st["stashTraderColor"] = _ctx.StashTraderColor;
                        st["stashFleaColor"] = _ctx.StashFleaColor;
                        st["stashPriceHotkeyOk"] = _ctx.StashHotkeyOk;
                        st["stashPriceSummary"] = _ctx.StashPriceSummary;
                        st["stashPriceActive"] = _ctx.StashPriceActive;
                        st["autoCleanNextRunUtc"] = _ctx.AutoCleanNextRunUtc;
                        st["autoCleanLastRunUtc"] = _ctx.AutoCleanLastRunUtc;
                        st["autoCleanLastSummary"] = _ctx.AutoCleanLastSummary;
                        st["storyBatchCount"] = _ctx.StoryBatchCount;
                        st["screenshotActive"] = _ctx.ScreenshotCaptureActive;
                        st["screenshotCount"] = _ctx.ScreenshotNewCount;
                        int screenshotTotal;
                        long screenshotBytes;
                        _ctx.GetScreenshotSummary(out screenshotTotal, out screenshotBytes);
                        st["screenshotTotal"] = screenshotTotal;
                        st["screenshotBytes"] = screenshotBytes;
                        st["shotBatches"] = _ctx.GetShotBatches();
                        st["logFile"] = HelperLog.LogFile;
                        st["logWriteError"] = HelperLog.LastError;
                        st["browserCalled"] = BrowserLauncher.DiagCalled;
                        st["browserProcessStarted"] = BrowserLauncher.DiagProcessStarted;
                        st["browserPid"] = BrowserLauncher.DiagPid;
                        st["browserEdgeCount"] = BrowserLauncher.DiagEdgeCount;
                        st["browserPath"] = BrowserLauncher.DiagBrowser;
                        st["browserProfile"] = BrowserLauncher.DiagProfile;
                        st["browserArgs"] = BrowserLauncher.DiagArgs;
                        st["browserError"] = BrowserLauncher.DiagError;
                        st["browserException"] = BrowserLauncher.DiagException;
                        string lastMode = "";
                        long lastTs = -1;
                        List<LogEvent> evsForMode = _ctx.EventsSnapshot;
                        foreach (LogEvent lv in evsForMode)
                        {
                            if (lv.ts >= lastTs) { lastTs = lv.ts; lastMode = lv.mode; }
                        }
                        st["lastMode"] = lastMode;
                        SendJson(stream, 200, st);
                        return;
                    }
                    if (path == "/api/log-progress" && method == "GET")
                    {
                        Dictionary<string, object> obj = new Dictionary<string, object>();
                        List<LogEvent> evs = _ctx.EventsSnapshot;
                        obj["events"] = evs;
                        obj["logPath"] = _ctx.LogsPath;
                        obj["logError"] = _ctx.LogsError;
                        obj["readLogs"] = _ctx.ReadLogs;
                        string lastMode = "";
                        long lastTs = -1;
                        foreach (LogEvent lv in evs)
                        {
                            if (lv.ts >= lastTs) { lastTs = lv.ts; lastMode = lv.mode; }
                        }
                        obj["lastMode"] = lastMode;
                        SendJson(stream, 200, obj);
                        return;
                    }
                    if (path == "/api/log-progress/refresh" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string refreshError;
                        List<LogEvent> refreshed = _ctx.RefreshLogEventsNow(out refreshError);
                        string refreshLastMode = "";
                        long refreshLastTs = -1;
                        foreach (LogEvent lv in refreshed)
                        {
                            if (lv.ts >= refreshLastTs) { refreshLastTs = lv.ts; refreshLastMode = lv.mode; }
                        }
                        Dictionary<string, object> refreshResp = new Dictionary<string, object>();
                        refreshResp["ok"] = string.IsNullOrEmpty(refreshError);
                        refreshResp["error"] = refreshError ?? "";
                        refreshResp["events"] = refreshed;
                        refreshResp["logPath"] = _ctx.LogsPath;
                        refreshResp["logError"] = _ctx.LogsError;
                        refreshResp["readLogs"] = _ctx.ReadLogs;
                        refreshResp["lastMode"] = refreshLastMode;
                        SendJson(stream, 200, refreshResp);
                        return;
                    }
                    if (path == "/api/screenshot/start" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string startError;
                        bool startOk = _ctx.StartScreenshotCapture(out startError);
                        Dictionary<string, object> startResp = new Dictionary<string, object>();
                        startResp["ok"] = startOk;
                        startResp["error"] = startError ?? "";
                        startResp["dir"] = _ctx.ScreenshotDir;
                        SendJson(stream, 200, startResp);
                        return;
                    }
                    if (path == "/api/screenshot/stop" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string stopError;
                        bool stopOk = _ctx.StopScreenshotCapture(out stopError);
                        if (Encoding.UTF8.GetString(body ?? new byte[0])=="story")
                        {
                            SendJson(stream,200,new {ok=stopOk,error=stopError,count=_ctx.StoryBatchCount});
                            return;
                        }
                        Dictionary<string, object> stopResp = new Dictionary<string, object>();
                        stopResp["dir"] = _ctx.ScreenshotDir;
                        if (!stopOk)
                        {
                            stopResp["ok"] = false;
                            stopResp["error"] = stopError ?? "";
                            SendJson(stream, 200, stopResp);
                            return;
                        }
                        Thread.Sleep(350);
                        List<string> newFiles = _ctx.GetNewScreenshotPaths();
                        if (newFiles.Count == 0)
                        {
                            stopResp["ok"] = false;
                        stopResp["error"] = "没有检测到新的游戏截图。请先点“开始截图”，在游戏内用游戏设置的截图按键截图，再点“停止截图”。";
                            stopResp["count"] = 0;
                            SendJson(stream, 200, stopResp);
                            return;
                        }
                        _ctx.RememberShotBatch(newFiles);
                        List<ScreenshotFileResult> results = _ctx.AnalyzeScreenshots(newFiles);
                        stopResp["ok"] = true;
                        stopResp["count"] = results.Count;
                        stopResp["screens"] = results;
                        SendJson(stream, 200, stopResp);
                        return;
                    }
                    if (path == "/api/screenshot/reread" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        Dictionary<string, object> rereadResp = new Dictionary<string, object>();
                        rereadResp["dir"] = _ctx.ScreenshotDir;
                        if (_ctx.ScreenshotCaptureActive)
                        {
                            rereadResp["ok"] = false;
                            rereadResp["error"] = "截图监听还在进行中。请先点“停止截图”，再重新识别。";
                            SendJson(stream, 200, rereadResp);
                            return;
                        }
                        List<string> recentFiles = _ctx.GetRecentScreenshotPaths(20);
                        HelperLog.Write("Screenshot reread requested, recent=" + recentFiles.Count);
                        if (recentFiles.Count == 0)
                        {
                            rereadResp["ok"] = false;
                            rereadResp["error"] = "截图目录里没有可识别的图片。";
                            rereadResp["count"] = 0;
                            SendJson(stream, 200, rereadResp);
                            return;
                        }
                        List<ScreenshotFileResult> rereadResults = _ctx.AnalyzeScreenshots(recentFiles);
                        rereadResp["ok"] = true;
                        rereadResp["count"] = rereadResults.Count;
                        rereadResp["screens"] = rereadResults;
                        SendJson(stream, 200, rereadResp);
                        return;
                    }
                    if (path == "/api/screenshot/reread-batch" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        Dictionary<string, object> batchResp = new Dictionary<string, object>();
                        batchResp["dir"] = _ctx.ScreenshotDir;
                        if (_ctx.ScreenshotCaptureActive)
                        {
                            batchResp["ok"] = false;
                            batchResp["error"] = "截图监听还在进行中。请先点“停止截图”，再重读截图批次。";
                            SendJson(stream, 200, batchResp);
                            return;
                        }
                        string batchId = "";
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data != null && data.ContainsKey("id")) batchId = Convert.ToString(data["id"]);
                        }
                        catch { }
                        string batchNote;
                        List<string> batchFiles = _ctx.GetShotBatchFiles(batchId, out batchNote);
                        HelperLog.Write("Screenshot batch reread requested, id=" + batchId + ", files=" + batchFiles.Count + ", note=" + (batchNote ?? ""));
                        if (batchFiles.Count == 0)
                        {
                            batchResp["ok"] = false;
                            batchResp["error"] = batchNote ?? "找不到这个截图批次。";
                            batchResp["count"] = 0;
                            SendJson(stream, 200, batchResp);
                            return;
                        }
                        List<ScreenshotFileResult> batchResults = _ctx.AnalyzeScreenshots(batchFiles);
                        batchResp["ok"] = true;
                        batchResp["count"] = batchResults.Count;
                        batchResp["screens"] = batchResults;
                        if (!string.IsNullOrEmpty(batchNote)) batchResp["note"] = batchNote;
                        SendJson(stream, 200, batchResp);
                        return;
                    }
                    if (path == "/api/screenshot/clear" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        Dictionary<string, object> clearResp = new Dictionary<string, object>();
                        clearResp["dir"] = _ctx.ScreenshotDir;
                        int clearedCount;
                        long clearedBytes;
                        int failedCount;
                        string clearError;
                        bool clearedOk = _ctx.ClearScreenshots(out clearedCount, out clearedBytes, out failedCount, out clearError);
                        clearResp["ok"] = clearedOk;
                        clearResp["deleted"] = clearedCount;
                        clearResp["bytes"] = clearedBytes;
                        clearResp["failed"] = failedCount;
                        clearResp["error"] = clearError ?? "";
                        HelperLog.Write("Screenshot clear requested, ok=" + clearedOk + ", deleted=" + clearedCount + ", failed=" + failedCount);
                        SendJson(stream, 200, clearResp);
                        return;
                    }
                    if (path == "/api/screenshot/select-dir" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string before = _ctx.ScreenshotDir ?? "";
                        string selectError;
                        bool selectedOk = _ctx.SelectScreenshotDirectoryFromSettings(out selectError);
                        string after = _ctx.ScreenshotDir ?? "";
                        bool changed = selectedOk && !string.Equals(before.TrimEnd('\\'), after.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", selectedOk }, { "changed", changed }, { "dir", after },
                            { "dirExists", _ctx.ScreenshotDirExists }, { "error", selectError ?? "" }
                        });
                        return;
                    }
                    if (path == "/api/screenshot/auto-detect" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string before = _ctx.ScreenshotDir ?? "";
                        string detectError;
                        bool detectedOk = _ctx.AutoDetectScreenshotDirectory(out detectError);
                        string after = _ctx.ScreenshotDir ?? "";
                        bool changed = detectedOk && !string.Equals(before.TrimEnd('\\'), after.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", detectedOk }, { "changed", changed }, { "dir", after },
                            { "dirExists", _ctx.ScreenshotDirExists }, { "dirValid", _ctx.ScreenshotDirValid },
                            { "problem", _ctx.ScreenshotDirProblem }, { "error", detectError ?? "" }
                        });
                        return;
                    }
                    if (path == "/api/price-display" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        int milliseconds = 0;
                        string priceDisplayError = "";
                        bool priceDisplayOk = false;
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data == null || !data.ContainsKey("milliseconds")) throw new Exception("缺少显示时间");
                            milliseconds = Convert.ToInt32(data["milliseconds"], CultureInfo.InvariantCulture);
                            priceDisplayOk = _ctx.SetPriceDisplayMilliseconds(milliseconds, out priceDisplayError);
                        }
                        catch (Exception ex) { priceDisplayError = "无效的显示时间：" + ex.Message; }
                        SendJson(stream, priceDisplayOk ? 200 : 400, new Dictionary<string, object> {
                            { "ok", priceDisplayOk }, { "error", priceDisplayError ?? "" },
                            { "priceDisplayMilliseconds", _ctx.PriceDisplayMilliseconds }
                        });
                        return;
                    }
                    if (path == "/api/logs/select-dir" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string before = _ctx.LogsPath ?? "";
                        string selectError;
                        bool selectedOk = _ctx.SelectLogsFolderFromSettings(out selectError);
                        string after = _ctx.LogsPath ?? "";
                        bool changed = selectedOk && !string.Equals(before.TrimEnd('\\'), after.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", selectedOk }, { "changed", changed }, { "logPath", after },
                            { "logPathValid", _ctx.LogsPathValid }, { "logPathProblem", _ctx.LogsPathProblem }, { "error", selectError ?? "" }
                        });
                        return;
                    }
                    if (path == "/api/logs/auto-detect" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string before = _ctx.LogsPath ?? "";
                        string detectError;
                        bool detectedOk = _ctx.AutoDetectLogsFolder(out detectError);
                        string after = _ctx.LogsPath ?? "";
                        bool changed = detectedOk && !string.Equals(before.TrimEnd('\\'), after.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", detectedOk }, { "changed", changed }, { "logPath", after },
                            { "logPathValid", _ctx.LogsPathValid }, { "logPathProblem", _ctx.LogsPathProblem }, { "error", detectError ?? "" }
                        });
                        return;
                    }
                    if (path == "/api/screenshot/auto-clean" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        bool autoCleanEnabled = false;
                        int autoCleanInterval = 3600;
                        string autoCleanError = "";
                        bool autoCleanOk = false;
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data == null) throw new Exception("缺少设置数据");
                            autoCleanEnabled = data.ContainsKey("enabled") && Convert.ToBoolean(data["enabled"], CultureInfo.InvariantCulture);
                            if (data.ContainsKey("intervalSeconds")) autoCleanInterval = Convert.ToInt32(data["intervalSeconds"], CultureInfo.InvariantCulture);
                            autoCleanOk = _ctx.SetAutoCleanScreenshots(autoCleanEnabled, autoCleanInterval, out autoCleanError);
                        }
                        catch (Exception ex) { autoCleanError = "无效的自动清理设置：" + ex.Message; }
                        Dictionary<string, object> autoCleanResp = new Dictionary<string, object> {
                            { "ok", autoCleanOk }, { "error", autoCleanError ?? "" },
                            { "autoCleanScreenshots", _ctx.AutoCleanScreenshots },
                            { "autoCleanIntervalSeconds", _ctx.AutoCleanIntervalSeconds },
                            { "autoCleanNextRunUtc", _ctx.AutoCleanNextRunUtc },
                            { "autoCleanLastRunUtc", _ctx.AutoCleanLastRunUtc },
                            { "autoCleanLastSummary", _ctx.AutoCleanLastSummary }
                        };
                        SendJson(stream, autoCleanOk ? 200 : 400, autoCleanResp);
                        return;
                    }
                    if (path == "/api/window-move" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        int moveDx = 0, moveDy = 0, outerWidth = 0;
                        string moveError = "";
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data != null && data.ContainsKey("dx")) moveDx = Convert.ToInt32(data["dx"]);
                            if (data != null && data.ContainsKey("dy")) moveDy = Convert.ToInt32(data["dy"]);
                            if (data != null && data.ContainsKey("outerWidth")) outerWidth = Convert.ToInt32(data["outerWidth"]);
                        }
                        catch (Exception ex) { moveError = ex.Message; }
                        bool moveOk = string.IsNullOrEmpty(moveError);
                        if (moveOk) moveOk = _ctx.MoveOverlayWindow(moveDx, moveDy, outerWidth, out moveError);
                        SendJson(stream, moveOk ? 200 : 409, new Dictionary<string, object> { { "ok", moveOk }, { "error", moveError ?? "" } });
                        return;
                    }
                    if (path == "/api/lock" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string error;
                        bool ok = _ctx.LockOverlay(out error);
                        SendJson(stream, ok ? 200 : 409, new Dictionary<string, object> { { "ok", ok }, { "error", error ?? "" }, { "locked", _ctx.Locked } });
                        return;
                    }
                    if (path == "/api/unlock" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string error;
                        bool ok = _ctx.UnlockOverlay(out error);
                        SendJson(stream, 200, new Dictionary<string, object> { { "ok", ok }, { "locked", _ctx.Locked } });
                        return;
                    }
                    if (path == "/api/show-board" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new { ok = false }); return; }
                        _ctx.RequestShow();
                        SendJson(stream, 200, new { ok = true });
                        return;
                    }
                    if (path == "/api/stash-time" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream,403,new {ok=false}); return; }
                        var pair=Encoding.UTF8.GetString(body ?? new byte[0]).Split(',');
                        int seconds;
                        bool ok=pair.Length==2 && (pair[0]=="1" || pair[0]=="0") && int.TryParse(pair[1],out seconds) && _ctx.SaveStashTime(pair[0]=="1",seconds);
                        SendJson(stream,ok?200:400,new {ok=ok});
                        return;
                    }
                    if(path=="/api/circle-diameter" && method=="POST")
                    {
                        if(!sameOrigin){ SendJson(stream,403,new {ok=false});return; }
                        int d;
                        bool ok=int.TryParse(Encoding.UTF8.GetString(body??new byte[0]),out d) && _ctx.SaveCircleDiameter(d);
                        SendJson(stream,ok?200:400,new {ok=ok});return;
                    }
                    if(path=="/api/display-mode" && (method=="GET" || method=="POST"))
                    {
                        if(method=="POST" && (!sameOrigin || body==null || body.Length>48))
                        { SendJson(stream,403,new {ok=false});return; }
                        string issue=method=="POST"?_ctx.SetDisplayMode(Encoding.ASCII.GetString(body)):"";
                        SendJson(stream,issue==""?200:400,new {ok=issue=="",error=issue,display=_ctx.DisplayStatus(true)});
                        return;
                    }
                    if (path == "/api/raid-auto" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream,403,new {ok=false}); return; }
                        string value=Encoding.UTF8.GetString(body);
                        bool ok=(value=="1" || value=="0") && _ctx.SaveRaidAuto(value=="1");
                        SendJson(stream,ok?200:400,new {ok=ok, raidAuto=_ctx.RaidAuto});
                        return;
                    }
                    if (path == "/api/story-ocr" && method == "POST")
                    {
                        if (!sameOrigin || body.Length > 24*1024*1024) { SendJson(stream,403,new {ok=false}); return; }
                        if (body.Length == 0) body=_ctx.LatestStoryImage();
                        else if (body.Length<32)
                        {
                            int index;
                            string selector=Encoding.ASCII.GetString(body);
                            body=selector.StartsWith("batch:") && int.TryParse(selector.Substring(6),out index) ? _ctx.ReadStoryImage(index) : null;
                        }
                        if (body == null) { SendJson(stream,200,new {ok=false,error="没有找到菜单截图，请点击选择截图。"}); return; }
                        string error;
                        var storyLines=ScreenOcr.ReadLines(body,out error);
                        if (!string.IsNullOrEmpty(error)) { SendJson(stream,200,new {ok=false,error=error}); return; }
                        using(var ms=new MemoryStream(body))
                        using(var image=new Bitmap(ms))
                            SendJson(stream,200,new {ok=true,width=image.Width,height=image.Height,lines=storyLines.Select(l=>new {text=l.Text,x=l.Left,y=l.Top,box=StoryBox(image,l)}).ToArray()});
                        return;
                    }
                    if (path == "/api/close-mode" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new { ok = false }); return; }
                        string mode = Encoding.UTF8.GetString(body ?? new byte[0]);
                        if (!HelperConfig.ValidCloseMode(mode)) { SendJson(stream, 400, new { ok = false }); return; }
                        bool saved = _ctx.SaveCloseMode(mode);
                        SendJson(stream, saved ? 200 : 500, new { ok = saved, closeMode = _ctx.CloseMode });
                        return;
                    }
                    if (path == "/api/recovery-alert" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new { ok = false }); return; }
                        string enabled = Encoding.UTF8.GetString(body ?? new byte[0]);
                        if (enabled != "1" && enabled != "0") { SendJson(stream, 400, new { ok = false }); return; }
                        bool saved = _ctx.SetRecoveryEnabled(enabled == "1");
                        SendJson(stream, saved ? 200 : 500, new { ok = saved, recoveryEnabled = _ctx.RecoveryEnabled });
                        return;
                    }
                    if (path == "/api/map-mouse" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new { ok = false }); return; }
                        string buttons = Encoding.UTF8.GetString(body ?? new byte[0]);
                        if (!HelperConfig.ValidMapButtons(buttons))
                        {
                            SendJson(stream, 400, new { ok = false, error = "平移地图与移动窗口必须使用不同的鼠标键。" });
                            return;
                        }
                        _ctx.SetMapButtons(buttons);
                        SendJson(stream, 200, new { ok = true, mapMouseButtons = _ctx.MapMouseButtons });
                        return;
                    }
                    if (path == "/api/stash-colors" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new { ok = false }); return; }
                        try
                        {
                            var data = _json.DeserializeObject(Encoding.UTF8.GetString(body)) as Dictionary<string, object>;
                            _ctx.SetStashColors(data["trader"] as string, data["flea"] as string);
                        }
                        catch { SendJson(stream, 400, new { ok = false, error = "无法保存标价颜色，请检查颜色值。" }); return; }
                        SendJson(stream, 200, new { ok = true, stashTraderColor = _ctx.StashTraderColor, stashFleaColor = _ctx.StashFleaColor });
                        return;
                    }
                    if (path == "/api/hotkey" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        Dictionary<string, object> keyResp = new Dictionary<string, object>();
                        bool keyOk = false;
                        string keyError = null;
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data == null || !data.ContainsKey("modifiers") || !data.ContainsKey("vk"))
                            {
                                keyError = "无效的快捷键数据。";
                            }
                            else
                            {
                                uint modifiers = Convert.ToUInt32(data["modifiers"], CultureInfo.InvariantCulture);
                                int vk = Convert.ToInt32(data["vk"], CultureInfo.InvariantCulture);
                                string keyAction = data.ContainsKey("action") ? Convert.ToString(data["action"]) : "lock";
                                keyOk = keyAction == "stashPrice"
                                    ? _ctx.SetStashHotkey(modifiers, vk, out keyError)
                                    : keyAction == "mapOnly"
                                    ? _ctx.SetMapOnlyHotkey(modifiers, vk, out keyError)
                                    : _ctx.SetHotkey(modifiers, vk, out keyError);
                            }
                        }
                        catch (Exception ex)
                        {
                            keyError = "无效的快捷键数据：" + ex.Message;
                        }
                        keyResp["ok"] = keyOk;
                        keyResp["error"] = keyError ?? "";
                        keyResp["hotkey"] = _ctx.HotkeyText;
                        keyResp["hotkeyModifiers"] = _ctx.HotkeyModifiers;
                        keyResp["hotkeyKey"] = _ctx.HotkeyKey;
                        keyResp["hotkeyOk"] = _ctx.HotkeyOk;
                        keyResp["mapOnlyHotkey"] = _ctx.MapOnlyHotkeyText;
                        keyResp["mapOnlyHotkeyModifiers"] = _ctx.MapOnlyHotkeyModifiers;
                        keyResp["mapOnlyHotkeyKey"] = _ctx.MapOnlyHotkeyKey;
                        keyResp["mapOnlyHotkeyOk"] = _ctx.MapOnlyHotkeyOk;
                        keyResp["stashPriceHotkey"] = _ctx.StashHotkeyText;
                        keyResp["stashPriceHotkeyModifiers"] = _ctx.StashHotkeyModifiers;
                        keyResp["stashPriceHotkeyKey"] = _ctx.StashHotkeyKey;
                        keyResp["stashPriceHotkeyOk"] = _ctx.StashHotkeyOk;
                        keyResp["compactWindow"] = _ctx.CompactWindow;
                        SendJson(stream, 200, keyResp);
                        return;
                    }
                    if (path == "/api/open-url" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string openError = null;
                        bool openOk = false;
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            string url = data != null && data.ContainsKey("url") ? Convert.ToString(data["url"]) : "";
                            Uri uri;
                            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, "www.eftarkov.com", StringComparison.OrdinalIgnoreCase))
                            {
                                openError = "只能打开 Wiki 链接。";
                            }
                            else
                            {
                                Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
                                openOk = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            openError = "打开默认浏览器失败：" + ex.Message;
                        }
                        SendJson(stream, openOk ? 200 : 400, new Dictionary<string, object> { { "ok", openOk }, { "error", openError ?? "" } });
                        return;
                    }
                    if (path == "/api/window-opacity" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        bool opacityOk = true;
                        string opacityError = "";
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            object rawOpacity;
                            if (data != null && data.TryGetValue("opacity", out rawOpacity))
                            {
                                int requested = Convert.ToInt32(rawOpacity);
                                opacityOk = _ctx.SetWindowOpacity(requested, out opacityError);
                            }
                            object rawActive;
                            if (data != null && data.TryGetValue("active", out rawActive))
                            {
                                int clipTop = 0;
                                object rawClipTop;
                                if (data.TryGetValue("clipTop", out rawClipTop)) clipTop = Convert.ToInt32(rawClipTop);
                                _ctx.SetFocusOpacityActive(Convert.ToBoolean(rawActive), clipTop, out opacityError);
                            }
                            if (data == null || (!data.ContainsKey("opacity") && !data.ContainsKey("active")))
                            {
                                opacityOk = false;
                                opacityError = "缺少 opacity 或 active";
                            }
                        }
                        catch (Exception ex) { opacityError = ex.Message; }
                        SendJson(stream, 200, new Dictionary<string, object> {
                            { "ok", opacityOk }, { "windowOpacity", _ctx.WindowOpacity },
                            { "windowOpacityActive", _ctx.WindowOpacityActive }, { "windowBorderless", _ctx.WindowBorderless }, { "pureMapMode", _ctx.PureMapMode }, { "error", opacityError ?? "" }
                        });
                        return;
                    }
                    if (path == "/api/window-pure-map" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        bool pureOk = true;
                        string pureError = "";
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data == null || !data.ContainsKey("active")) throw new Exception("缺少 active");
                            pureOk = _ctx.SetPureMapMode(Convert.ToBoolean(data["active"]), out pureError);
                        }
                        catch (Exception ex) { pureOk = false; pureError = ex.Message; }
                        SendJson(stream, pureOk ? 200 : 400, new Dictionary<string, object> {
                            { "ok", pureOk }, { "pureMapMode", _ctx.PureMapMode },
                            { "windowOpacity", _ctx.WindowOpacity }, { "windowOpacityActive", _ctx.WindowOpacityActive },
                            { "windowBorderless", _ctx.WindowBorderless }, { "error", pureError ?? "" }
                        });
                        return;
                    }
                    if (path == "/api/update/check" && method == "GET")
                    {
                        SendJson(stream, 200, UpdateService.CheckForUpdates());
                        return;
                    }
                    if (path == "/api/update/status" && method == "GET")
                    {
                        SendJson(stream, 200, UpdateService.GetStatus());
                        return;
                    }
                    if (path == "/api/update/install" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        string installError;
                        string installChannel = "auto";
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            if (!string.IsNullOrEmpty(bodyText))
                            {
                                Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                                object rawChannel;
                                if (data != null && data.TryGetValue("channel", out rawChannel) && rawChannel != null) installChannel = Convert.ToString(rawChannel);
                            }
                        }
                        catch { }
                        bool installOk = _ctx.BeginUpdateInstall(installChannel, out installError);
                        Dictionary<string, object> installStatus = UpdateService.GetStatus();
                        installStatus["ok"] = installOk;
                        if (!string.IsNullOrEmpty(installError)) installStatus["error"] = installError;
                        SendJson(stream, 200, installStatus);
                        return;
                    }
                    if (path == "/api/config" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        try
                        {
                            string bodyText = Encoding.UTF8.GetString(body ?? new byte[0]);
                            Dictionary<string, object> data = _json.DeserializeObject(bodyText) as Dictionary<string, object>;
                            if (data != null && data.ContainsKey("readLogs"))
                            {
                                bool enabled = Convert.ToBoolean(data["readLogs"]);
                                _ctx.SetReadLogs(enabled);
                            }
                        }
                        catch { }
                        SendJson(stream, 200, new Dictionary<string, object> { { "ok", true }, { "readLogs", _ctx.ReadLogs } });
                        return;
                    }
                    if (path == "/api/select-logs" && method == "POST")
                    {
                        if (!sameOrigin) { SendJson(stream, 403, new Dictionary<string, object> { { "ok", false }, { "error", "forbidden" } }); return; }
                        _ctx.SelectLogsFolderFromHttp();
                        SendJson(stream, 200, new Dictionary<string, object> { { "ok", true }, { "logPath", _ctx.LogsPath } });
                        return;
                    }
                    SendResponse(stream, 404, "Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Not found"));
                }
            }
            catch { }
        }

        private static byte[] ReadEmbeddedPage()
        {
            using (Stream resource = typeof(HttpServer).Assembly.GetManifestResourceStream("TarkovQuestOpsPage.html"))
            {
                if (resource == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    resource.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        private void ServePage(NetworkStream stream)
        {
            byte[] page = ReadEmbeddedPage();
            if (page == null || page.Length == 0)
            {
                string msg = "助手 exe 缺少内嵌页面资源，请重新下载完整的“塔科夫工具.exe”。";
                SendResponse(stream, 500, "Internal Server Error", "text/html; charset=utf-8", Encoding.UTF8.GetBytes("<html><body><h2>" + msg + "</h2></body></html>"));
                return;
            }
            string html = Encoding.UTF8.GetString(page);
            // Only the helper-served copy gets the identifiable window title.
            html = Regex.Replace(html, "<title>.*?</title>", "<title>塔科夫工具</title>", RegexOptions.Singleline);
            SendResponse(stream, 200, "OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
        }

        private void SendJson(NetworkStream stream, int status, object obj)
        {
            string text = _json.Serialize(obj);
            SendResponse(stream, status, status == 200 ? "OK" : "Error", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(text));
        }

        private static void SendResponse(NetworkStream stream, int status, string reason, string contentType, byte[] body)
        {
            try
            {
                StringBuilder head = new StringBuilder();
                head.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
                head.Append("Content-Type: ").Append(contentType).Append("\r\n");
                head.Append("Content-Length: ").Append(body.Length).Append("\r\n");
                head.Append("Cache-Control: no-store\r\n");
                head.Append("X-Content-Type-Options: nosniff\r\n");
                head.Append("Connection: close\r\n\r\n");
                byte[] hb = Encoding.ASCII.GetBytes(head.ToString());
                stream.Write(hb, 0, hb.Length);
                if (body.Length > 0) stream.Write(body, 0, body.Length);
                stream.Flush();
            }
            catch { }
        }

        private static string StoryBox(Bitmap image, ScreenOcrLine line)
        {
            int size = (int)Math.Round(image.Height * 26.0 / 1440);
            if (size < 8 || line.Top < image.Height/4 || line.Left > image.Width/2) return "";
            int cy = (line.Top+line.Bottom)/2;
            foreach (int cx in new[]{line.Left+size/2, line.Left-size})
            {
                if (cx<size || cx+size>=image.Width || cy+size>=image.Height) continue;
                Func<int,int,bool> lit = (x,y) => {
                    Color p=image.GetPixel(cx+x,cy+y);
                    return p.G>120 && (p.R>115 || p.B>145);
                };
                int rim=0, fill=0, total=0, mid=size/4;
                for(int i=-mid;i<=mid;i++)
                {
                    for(int d=size*3/8;d<=size*5/8;d++)
                        if (lit(i,d)&&lit(i,-d) || lit(d,i)&&lit(-d,i)) { rim++; break; }
                    for(int j=-mid;j<=mid;j++) { total++; if(lit(i,j)) fill++; }
                }
                if(rim < (2*mid+1)*.7) continue;
                if(fill==0) return "empty";
                if(fill>total*.09 && fill<total*.80) return "marked";
            }
            return "";
        }

        private static bool ReadRequest(NetworkStream stream, out string header, out byte[] body)
        {
            header = "";
            body = new byte[0];
            MemoryStream ms = new MemoryStream();
            byte[] buf = new byte[4096];
            int headerEnd = -1;
            int total = 0;
            while (headerEnd < 0)
            {
                int n = stream.Read(buf, 0, buf.Length);
                if (n <= 0) break;
                ms.Write(buf, 0, n);
                total += n;
                byte[] arr = ms.ToArray();
                headerEnd = FindHeaderEnd(arr);
                if (total > 1024 * 1024) break;
            }
            if (headerEnd < 0) return false;
            byte[] all = ms.ToArray();
            header = Encoding.UTF8.GetString(all, 0, headerEnd);
            int bodyStart = headerEnd + 4;
            int contentLength = 0;
            string[] lines = header.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(lines[i].Substring(15).Trim(), out contentLength);
                    break;
                }
            }
            if (contentLength < 0 || contentLength > 24*1024*1024) return false;
            using (MemoryStream bm = new MemoryStream())
            {
                int already = all.Length - bodyStart;
                if (already > 0) bm.Write(all, bodyStart, already);
                while (bm.Length < contentLength)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    bm.Write(buf, 0, n);
                }
                body = bm.ToArray();
            }
            return true;
        }

        private static int FindHeaderEnd(byte[] data)
        {
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10) return i;
            }
            return -1;
        }

        public void Stop()
        {
            _stop = true;
            try { if (_listener != null) _listener.Stop(); } catch { }
            try { if (_thread != null) _thread.Join(800); } catch { }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
