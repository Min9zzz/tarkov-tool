using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace TarkovQuestOpsHelper
{
    internal class ItemPriceQuote
    {
        public string ItemId = "";
        public string ItemName = "";
        public string ShortName = "";
        public string Mode = "pve";
        public string Winner = "none"; // flea, trader, none
        public string TraderName = "";
        public string UpdatedLabel = "";
        public string Error = "";
        public bool Loading;
        public int AnchorX = int.MinValue;
        public int AnchorY = int.MinValue;
        public bool HasFlea;
        public bool HasTrader;
        public double FleaPrice;
        public double TraderPrice;
        public long OfferCount;
    }

    internal static class ItemPriceService
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly object CacheSync = new object();
        private static readonly Dictionary<string, CachedItems> Cache = new Dictionary<string, CachedItems>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, object> CacheGates = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> RefreshingModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> RefreshAttemptUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan MaxDiskCacheAge = TimeSpan.FromDays(7);
        private static readonly TimeSpan RefreshRetryDelay = TimeSpan.FromSeconds(60);
        private const string ApiBase = "https://json.tarkov.dev/";
        private const string TraderNicknameSuffix = " Nickname";

        private sealed class CachedItems
        {
            public string Json = "";
            // Keep only offsets, not a deserialized copy of the entire market.
            // Each cache replacement carries its own independent index.
            private volatile Dictionary<string, int> offsets;
            public int FindItem(string id)
            {
                if (offsets == null)
                {
                    lock (this)
                    {
                        if (offsets == null)
                        {
                            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
                            const string marker = "\":{\"id\":\"";
                            int pos = 0;
                            while ((pos = Json.IndexOf(marker, pos, StringComparison.Ordinal)) >= 0)
                            {
                                int start = pos - 24;
                                if (start > 0 && Json[start - 1] == '"' && pos + marker.Length + 24 < Json.Length
                                    && Json[pos + marker.Length + 24] == '"'
                                    && string.CompareOrdinal(Json, start, Json, pos + marker.Length, 24) == 0)
                                {
                                    string key = Json.Substring(start, 24);
                                    if (!map.ContainsKey(key)) map.Add(key, pos + 2);
                                }
                                pos += marker.Length;
                            }
                            offsets = map;
                        }
                    }
                }
                int offset;
                return offsets.TryGetValue(id, out offset) ? offset : -1;
            }
            public DateTime FetchedUtc;
            public Dictionary<string, string> TraderNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class DiskCachedItems
        {
            public string ItemsJson = "";
            public long FetchedUtcTicks;
            public Dictionary<string, string> TraderNames = new Dictionary<string, string>();
        }

        static ItemPriceService()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            Json.MaxJsonLength = 64 * 1024 * 1024;
        }

        public static ItemPriceQuote Lookup(ItemTooltipMatch match, string logsRoot)
        {
            return LookupCore(match, DetectMode(logsRoot), null);
        }

        // Freeze mode and prices for one screenshot even if a refresh finishes mid-scan.
        internal static Func<ItemTooltipMatch, ItemPriceQuote> BeginStashLookup(string mode)
        {
            CachedItems snapshot = GetCache(mode == "pve" ? "pve" : "regular");
            return match => LookupCore(match, mode, snapshot);
        }

        private static ItemPriceQuote LookupCore(ItemTooltipMatch match, string mode, CachedItems snapshot)
        {
            ItemPriceQuote quote = new ItemPriceQuote();
            if (match == null || string.IsNullOrEmpty(match.ItemId))
            {
                quote.Error = "没有匹配到 Wiki 物品条目。";
                return quote;
            }
            quote.ItemId = match.ItemId;
            quote.ItemName = match.ItemName ?? "";
            quote.Mode = mode;
            try
            {
                // json.tarkov.dev calls PVP "regular"; PVE is "pve".
                string apiMode = string.Equals(quote.Mode, "pve", StringComparison.OrdinalIgnoreCase) ? "pve" : "regular";
                CachedItems cache = snapshot ?? GetCache(apiMode);
                Dictionary<string, object> item = ExtractItem(cache.Json, match.ItemId, snapshot == null ? -1 : cache.FindItem(match.ItemId));
                if (item == null)
                {
                    quote.Error = "Wiki 没有返回该物品的价格。";
                    return quote;
                }

                double flea;
                if (TryNumber(item, "lastLowPrice", out flea) && flea > 0)
                {
                    quote.HasFlea = true;
                    quote.FleaPrice = flea;
                }
                double offer;
                if (TryNumber(item, "lastOfferCount", out offer) && offer > 0)
                    quote.OfferCount = (long)Math.Round(offer);

                object[] traderPrices = item.ContainsKey("sellToTrader") ? item["sellToTrader"] as object[] : null;
                double bestTraderPrice = 0;
                string bestTraderId = "";
                if (traderPrices != null)
                {
                    foreach (object obj in traderPrices)
                    {
                        Dictionary<string, object> trader = obj as Dictionary<string, object>;
                        if (trader == null) continue;
                        double priceRub;
                        if (!TryNumber(trader, "priceRUB", out priceRub) || priceRub <= bestTraderPrice) continue;
                        bestTraderPrice = priceRub;
                        bestTraderId = StringValue(trader, "trader");
                    }
                }
                if (bestTraderPrice > 0)
                {
                    quote.HasTrader = true;
                    quote.TraderPrice = bestTraderPrice;
                    string traderName;
                    if (!string.IsNullOrEmpty(bestTraderId)
                        && cache.TraderNames.TryGetValue(bestTraderId, out traderName)
                        && !string.IsNullOrEmpty(traderName))
                    {
                        quote.TraderName = traderName;
                    }
                    else
                    {
                        quote.TraderName = bestTraderId;
                    }
                }

                if (quote.HasFlea && (!quote.HasTrader || quote.FleaPrice >= quote.TraderPrice))
                    quote.Winner = "flea";
                else if (quote.HasTrader)
                    quote.Winner = "trader";
                else
                    quote.Winner = "none";
                return quote;
            }
            catch (Exception ex)
            {
                quote.Error = "查询价格失败：" + ex.Message;
                return quote;
            }
        }

        // Start a background cache warmup with the current account mode so the
        // first screenshot-key price lookup does not have to wait for the full items JSON.
        public static void Warmup(string logsRoot)
        {
            try
            {
                string mode = DetectMode(logsRoot);
                string apiMode = string.Equals(mode, "pve", StringComparison.OrdinalIgnoreCase) ? "pve" : "regular";
                string otherMode = apiMode == "pve" ? "regular" : "pve";
                ThreadPool.QueueUserWorkItem(delegate { try { GetCache(apiMode); } catch { } });
                ThreadPool.QueueUserWorkItem(delegate { try { GetCache(otherMode); } catch { } });
            }
            catch { }
        }

        private static object GateFor(string apiMode)
        {
            lock (CacheSync)
            {
                object gate;
                if (!CacheGates.TryGetValue(apiMode, out gate))
                {
                    gate = new object();
                    CacheGates[apiMode] = gate;
                }
                return gate;
            }
        }

        private static CachedItems GetCache(string apiMode)
        {
            CachedItems cached = null;
            lock (CacheSync) { Cache.TryGetValue(apiMode, out cached); }
            if (cached == null)
            {
                CachedItems fromDisk = LoadDiskCache(apiMode);
                if (fromDisk != null)
                {
                    lock (CacheSync)
                    {
                        if (!Cache.TryGetValue(apiMode, out cached))
                        {
                            Cache[apiMode] = fromDisk;
                            cached = fromDisk;
                        }
                    }
                }
            }
            if (cached != null)
            {
                // Expired data is returned immediately. A background refresh updates
                // the cache when it finishes, so a user lookup never waits for a
                // full items download just because the TTL elapsed.
                if ((DateTime.UtcNow - cached.FetchedUtc) >= CacheTtl) ScheduleRefresh(apiMode);
                return cached;
            }

            object gate = GateFor(apiMode);
            lock (gate)
            {
                lock (CacheSync) { Cache.TryGetValue(apiMode, out cached); }
                if (cached != null) return cached;
                try
                {
                    CachedItems fresh = DownloadCache(apiMode);
                    lock (CacheSync) { Cache[apiMode] = fresh; }
                    return fresh;
                }
                catch
                {
                    // Another thread may have populated the cache while this one was
                    // waiting on the gate. Return it rather than failing needlessly.
                    lock (CacheSync) { Cache.TryGetValue(apiMode, out cached); }
                    if (cached != null) return cached;
                    throw;
                }
            }
        }

        private static void ScheduleRefresh(string apiMode)
        {
            lock (CacheSync)
            {
                if (RefreshingModes.Contains(apiMode)) return;
                DateTime lastAttempt;
                if (RefreshAttemptUtc.TryGetValue(apiMode, out lastAttempt)
                    && (DateTime.UtcNow - lastAttempt) < RefreshRetryDelay) return;
                RefreshingModes.Add(apiMode);
                RefreshAttemptUtc[apiMode] = DateTime.UtcNow;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    CachedItems fresh = DownloadCache(apiMode);
                    lock (CacheSync) { Cache[apiMode] = fresh; }
                }
                catch { }
                finally
                {
                    lock (CacheSync) { RefreshingModes.Remove(apiMode); }
                }
            });
        }

        private static string DiskCachePath(string apiMode)
        {
            return Path.Combine(HelperPaths.DataDir, "price-cache-" + apiMode + ".json");
        }

        private static CachedItems LoadDiskCache(string apiMode)
        {
            try
            {
                string path = DiskCachePath(apiMode);
                if (!File.Exists(path)) return null;
                DateTime writeUtc = File.GetLastWriteTimeUtc(path);
                if ((DateTime.UtcNow - writeUtc) > MaxDiskCacheAge) return null;
                DiskCachedItems disk = Json.Deserialize<DiskCachedItems>(File.ReadAllText(path, Encoding.UTF8));
                if (disk == null || string.IsNullOrEmpty(disk.ItemsJson) || disk.FetchedUtcTicks <= 0) return null;
                DateTime fetchedUtc = new DateTime(disk.FetchedUtcTicks, DateTimeKind.Utc);
                if ((DateTime.UtcNow - fetchedUtc) > MaxDiskCacheAge) return null;
                Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (disk.TraderNames != null)
                {
                    foreach (KeyValuePair<string, string> pair in disk.TraderNames) names[pair.Key] = pair.Value;
                }
                CachedItems result = new CachedItems();
                result.Json = disk.ItemsJson;
                result.FetchedUtc = fetchedUtc;
                result.TraderNames = names;
                return result;
            }
            catch { return null; }
        }

        private static void SaveDiskCache(string apiMode, CachedItems items)
        {
            try
            {
                string path = DiskCachePath(apiMode);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                DiskCachedItems disk = new DiskCachedItems();
                disk.ItemsJson = items.Json;
                disk.FetchedUtcTicks = items.FetchedUtc.Ticks;
                disk.TraderNames = items.TraderNames;
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, Json.Serialize(disk), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch { }
        }

        private static CachedItems DownloadCache(string apiMode)
        {
            string itemsJson = null, tradersJson = null;
            Exception itemsError = null;
            using (ManualResetEvent done = new ManualResetEvent(false))
            {
                int remaining = 2;
                WaitCallback worker = delegate(object state)
                {
                    string part = Convert.ToString(state, CultureInfo.InvariantCulture);
                    try
                    {
                        if (part == "items") itemsJson = Get(ApiBase + apiMode + "/items", 15000, "https://tarkov.dev/items/");
                        else tradersJson = Get(ApiBase + apiMode + "/traders_zh", 8000, "https://tarkov.dev/traders/");
                    }
                    catch (Exception ex)
                    {
                        if (part == "items") itemsError = ex;
                    }
                    finally
                    {
                        if (Interlocked.Decrement(ref remaining) == 0) done.Set();
                    }
                };
                ThreadPool.QueueUserWorkItem(worker, "items");
                ThreadPool.QueueUserWorkItem(worker, "traders");
                done.WaitOne();
            }
            if (itemsError != null) throw itemsError;
            if (string.IsNullOrEmpty(itemsJson) || itemsJson.IndexOf("\"items\"", StringComparison.Ordinal) < 0)
                throw new Exception("tarkov.dev 返回的数据格式无法识别");

            Dictionary<string, string> traderNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Dictionary<string, object> tradersRoot = Json.DeserializeObject(tradersJson) as Dictionary<string, object>;
                object traderData;
                if (tradersRoot != null && tradersRoot.TryGetValue("data", out traderData))
                {
                    Dictionary<string, object> translations = traderData as Dictionary<string, object>;
                    if (translations != null)
                    {
                        foreach (KeyValuePair<string, object> pair in translations)
                        {
                            if (string.IsNullOrEmpty(pair.Key) || !pair.Key.EndsWith(TraderNicknameSuffix, StringComparison.Ordinal)) continue;
                            string traderId = pair.Key.Substring(0, pair.Key.Length - TraderNicknameSuffix.Length);
                            string name = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? "";
                            if (traderId.Length > 0 && name.Length > 0) traderNames[traderId] = name;
                        }
                    }
                }
            }
            catch { }

            CachedItems result = new CachedItems();
            result.Json = itemsJson;
            result.FetchedUtc = DateTime.UtcNow;
            result.TraderNames = traderNames;
            SaveDiskCache(apiMode, result);
            return result;
        }

        // Pull one top-level item object out of the large items JSON. This avoids
        // deserializing the whole 17 MB payload and keeps lookups after the cached
        // download instant.
        private static Dictionary<string, object> ExtractItem(string json, string itemId, int start)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(itemId)) return null;
            if (start < 0)
            {
                string needle = "\"" + itemId + "\":{";
                int index = json.IndexOf(needle, StringComparison.Ordinal);
                if (index < 0) return null;
                start = index + needle.Length - 1;
            }
            int end = FindJsonObjectEnd(json, start);
            if (end < 0) return null;
            try
            {
                return Json.DeserializeObject(json.Substring(start, end - start + 1)) as Dictionary<string, object>;
            }
            catch { return null; }
        }

        private static int FindJsonObjectEnd(string json, int start)
        {
            int depth = 0;
            bool inString = false;
            bool escaped = false;
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        public static string DetectMode(string logsRoot)
        {
            try
            {
                if (string.IsNullOrEmpty(logsRoot)) return "pve";
                string newestFile = FindLatestOutputFile(logsRoot);
                if (string.IsNullOrEmpty(newestFile)) return "pve";
                string text;
                using (FileStream fs = new FileStream(newestFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader reader = new StreamReader(fs, Encoding.UTF8, true))
                {
                    text = reader.ReadToEnd();
                }
                MatchCollection matches = Regex.Matches(text, @"gw-(pve|pvp)\.escapefromtarkov\.com", RegexOptions.IgnoreCase);
                if (matches.Count > 0) return matches[matches.Count - 1].Groups[1].Value.ToLowerInvariant();
            }
            catch { }
            return "pve";
        }

        private static string FindLatestOutputFile(string logsRoot)
        {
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
                            if (newestFile == null || fi.LastWriteTimeUtc > newestTime) { newestTime = fi.LastWriteTimeUtc; newestFile = path; }
                        }
                        catch { }
                    }
                }
                return newestFile;
            }
            catch { return null; }
        }

        private static string Get(string url, int timeoutMs, string referer)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Accept = "application/json";
            request.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) TarkovQuestOpsPriceViewer";
            request.Referer = referer;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.AllowAutoRedirect = true;
            try { request.Headers[HttpRequestHeader.AcceptEncoding] = "gzip, deflate"; } catch { }
            try { request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; } catch { }
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string StringValue(Dictionary<string, object> data, string key)
        {
            if (data == null || !data.ContainsKey(key) || data[key] == null) return "";
            return Convert.ToString(data[key], CultureInfo.InvariantCulture) ?? "";
        }

        private static bool TryNumber(Dictionary<string, object> data, string key, out double value)
        {
            value = 0;
            if (data == null || !data.ContainsKey(key) || data[key] == null) return false;
            try
            {
                value = Convert.ToDouble(data[key], CultureInfo.InvariantCulture);
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }
            catch { return false; }
        }
    }
}
