using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace TarkovQuestOpsHelper
{
    internal static class TaskCatalog
    {
        public sealed class Row
        {
            public string id, tr, name, map;
            public bool core;
            public bool archived = false;
            public int level;
            public string[] goals;
        }
        public sealed class Index
        {
            public List<string> ids;
            public Dictionary<string, Row> extra;
            public long checkedAt;
        }
        static readonly object Gate = new object();
        static readonly Dictionary<string,Index> Lists = new Dictionary<string,Index>();
        static readonly string[] Modes = {"pve","pvp"};
        static int pending;
        static string FileName(string mode) { return Path.Combine(HelperPaths.DataDir,"tasks-"+mode+".json"); }
        static JavaScriptSerializer Codec() { return new JavaScriptSerializer { MaxJsonLength=8000000 }; }

        public static object Snapshot()
        {
            lock(Gate) return new { pending=pending>0, lists=Lists.ToDictionary(x=>x.Key,x=>x.Value.extra.Values.ToArray()) };
        }

        public static void Start()
        {
            lock(Gate)
            {
                if(Lists.Count!=0)return;
                using(var input=typeof(TaskCatalog).Assembly.GetManifestResourceStream("WikiTasks.json"))
                using(var reader=new StreamReader(input))
                {
                    var seed=Codec().Deserialize<Dictionary<string,Index>>(reader.ReadToEnd());
                    foreach(string m in Modes)
                    {
                        Index data=seed[m];
                        try
                        {
                            string file=FileName(m);
                            if(File.Exists(file))
                            {
                                var saved=Codec().Deserialize<Index>(File.ReadAllText(file));
                                if(saved.ids!=null && saved.ids.Count>=400 && saved.extra!=null)
                                {
                                    foreach(var row in data.extra) saved.extra[row.Key]=row.Value;
                                    data=saved;
                                }
                            }
                        }
                        catch(Exception e){HelperLog.Write("Task cache: "+e.Message);}
                        Lists[m]=data;
                        pending++;
                        ThreadPool.QueueUserWorkItem(delegate { Refresh(m,seed[m]); });
                    }
                }
            }
        }

        static string Read(string path)
        {
            var req=(HttpWebRequest)WebRequest.Create("https://www.eftarkov.com/task"+path);
            req.UserAgent="Mozilla/5.0 TarkovTool/1.13";
            req.Timeout=req.ReadWriteTimeout=9000;
            req.AllowAutoRedirect=false;
            req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var response=req.GetResponse())
            using(var stream=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
            {
                char[] buffer=new char[8192];
                var text=new StringBuilder();
                int n;
                while((n=stream.Read(buffer,0,buffer.Length))>0)
                {
                    if(text.Length+n>2000000)throw new IOException("Wiki page too large");
                    text.Append(buffer,0,n);
                }
                return text.ToString();
            }
        }
        static string Clean(string html)
        {
            return Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html,"<[^>]*>","")),@"\s+"," ").Trim();
        }
        static string Field(string s,string pattern){return Clean(Regex.Match(s,pattern,RegexOptions.Singleline).Groups[1].Value);}
        internal static IEnumerable<Row> Parse(string html)
        {
            foreach(string block in html.Split(new[]{"data-task-list-row data-task-id=\""},StringSplitOptions.None).Skip(1))
            {
                string s=block.Split(new[]{"</a>"},2,StringSplitOptions.None)[0];
                var row=new Row {id=Field(s,"^([a-f0-9]{24})\""),tr=Field(s,"/uploads/trader/([a-f0-9]{24})"),
                    name=Field(s,"task-list-title[^>]*>(.*?)</span>"),map=Field(s,"task-list-map[^>]*>(.*?)</span>"),
                    core=s.Contains("核心任务"),goals=new string[0]};
                int.TryParse(Field(s,@"等级\s*(\d+)"),out row.level);
                if(row.id==""||row.tr==""||row.name=="")throw new IOException("Incomplete task row");
                yield return row;
            }
        }
        static void Refresh(string mode,Index seed)
        {
            try
            {
                Index old;
                lock(Gate)old=Lists[mode];
                string path="?mode="+mode+"&page=";
                string first=Read(path+1);
                int count=int.Parse(Field(first,@"共\s*<span[^>]*>(\d+)</span>\s*个任务"));
                var rows=Parse(first).ToList();
                if(count<400 || count>3000 || rows.Count<10)throw new IOException("Unexpected task list size");
                long now=DateTime.UtcNow.Ticks;
                bool changed=count!=old.ids.Count || !rows.Select(r=>r.id).SequenceEqual(old.ids.Take(rows.Count));
                if(!changed && now>=old.checkedAt && now-old.checkedAt<TimeSpan.TicksPerDay && old.extra.Values.All(r=>r.goals!=null && r.goals.Length>0))return;
                int pages=(count+rows.Count-1)/rows.Count;
                for(int p=2;p<=pages;p++)rows.AddRange(Parse(Read(path+p)));
                if(rows.Count!=count || rows.Select(r=>r.id).Distinct().Count()!=count)throw new IOException("Partial task list");
                var next=new Index{ids=rows.Select(r=>r.id).ToList(),extra=new Dictionary<string,Row>(old.extra),checkedAt=now};
                var known=new HashSet<string>(seed.ids);
                foreach(Row r in rows)
                {
                    if(known.Contains(r.id))continue;
                    Row prior;
                    if(old.extra.TryGetValue(r.id,out prior) && prior.goals!=null && prior.goals.Length>0)r.goals=prior.goals;
                    else try
                    {
                        r.goals=Regex.Matches(Read("/"+r.id),"task-objective-index[^>]*>[^<]*</span>(.*?)</li>",RegexOptions.Singleline)
                            .Cast<Match>().Select(x=>Clean(x.Groups[1].Value)).Where(x=>x!="").ToArray();
                    }
                    catch(Exception ex){HelperLog.Write("Task detail "+r.id+" "+ex.Message);}
                    next.extra[r.id]=r;
                }
                lock(Gate)Lists[mode]=next;
                string file=FileName(mode),temp=file+".tmp";
                File.WriteAllText(temp,Codec().Serialize(next),new UTF8Encoding(false));
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
                HelperLog.Write("Wiki tasks "+mode+" checked "+count);
            }
            catch(Exception e){HelperLog.Write("Wiki tasks "+mode+" using local list: "+e.Message);}
            finally{lock(Gate)pending--;}
        }
    }
}
