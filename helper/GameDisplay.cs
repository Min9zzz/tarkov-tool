using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TarkovQuestOpsHelper
{
    // Use the primary display's current mode as the template. Only change
    // width, height and frequency, never the user's permanent Windows mode.
    internal class DesktopModes
    {
        [StructLayout(LayoutKind.Explicit, Size=220)]
        private struct Mode
        {
            [FieldOffset(68)] public short size;
            [FieldOffset(72)] public uint fields;
            [FieldOffset(168)] public int bits;
            [FieldOffset(172)] public int width;
            [FieldOffset(176)] public int height;
            [FieldOffset(180)] public int flags;
            [FieldOffset(184)] public int hz;
            public override string ToString(){ return width+"x"+height+"@"+hz; }
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device,int index,ref Mode mode);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int ChangeDisplaySettings(ref Mode mode,int flags);
        static Mode Read()
        {
            var m=new Mode { size=220 };
            if(!EnumDisplaySettings(null,-1,ref m)) throw new IOException("无法读取主显示器模式");
            return m;
        }
        public virtual string Current(){return Read().ToString();}
        public virtual string Device(){return Screen.PrimaryScreen.DeviceName;}
        public virtual string[] Choices()
        {
            var current=Read();
            var set=new HashSet<string>();
            for(int i=0;i<10000;i++)
            {
                var m=new Mode {size=220};
                if(!EnumDisplaySettings(null,i,ref m))break;
                if(m.width>0 && m.height>0 && m.hz>1 && m.bits==current.bits && (m.flags&2)==0)
                    set.Add(m.ToString());
            }
            return set.ToArray();
        }
        public virtual bool Set(string key,bool test)
        {
            var parts=key.Split('x','@');
            var m=Read();
            if(parts.Length!=3 || !int.TryParse(parts[0],out m.width) ||
                !int.TryParse(parts[1],out m.height) || !int.TryParse(parts[2],out m.hz))return false;
            m.fields=0x00580000; // DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY
            return ChangeDisplaySettings(ref m,test?2:0)==0;
        }
        public virtual bool Running()
        {
            var games=Process.GetProcessesByName("EscapeFromTarkov");
            try
            {
                using(var self=Process.GetCurrentProcess())
                    foreach(var game in games)
                        try{if(game.SessionId==self.SessionId)return true;}catch(InvalidOperationException){}
                return false;
            }
            finally { foreach(var p in games)p.Dispose(); }
        }
    }

    internal sealed class GameDisplay
    {
        public sealed class Config
        {
            public bool enabled=false;
            public string target="";
            public string original="", applied="", device="";
        }
        readonly DesktopModes desktop;
        readonly string path;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        Config cfg;
        bool attempted, stopped;
        int absent;
        string note="";
        public double Scale {get;private set;}
        public Action Changed;
        public GameDisplay(DesktopModes api,string directory)
        {
            desktop=api;
            path=Path.Combine(directory,"display-mode.json");
            Scale=1;
            try { if(File.Exists(path))cfg=json.Deserialize<Config>(File.ReadAllText(path)); }
            catch(Exception e){ HelperLog.Write("Display settings: "+e.Message); }
            if(cfg==null)cfg=new Config();
        }
        void Save()
        {
            string temp=path+".tmp";
            File.WriteAllText(temp,json.Serialize(cfg));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        public object Info(bool includeModes,double scale)
        {
            string current="";
            string[] choices=null;
            try { current=desktop.Current(); if(includeModes)choices=desktop.Choices(); }
            catch(Exception e) {note=e.Message;}
            return new {enabled=cfg.enabled,target=cfg.target,current=current,choices=choices,
                original=cfg.original,scale=scale,note=note};
        }
        void Notice(string text)
        {
            if(note!=text)HelperLog.Write("Display: "+text);
            note=text;
        }
        void Layout(double scale)
        {
            Scale=scale;
            if(Changed!=null)Changed();
        }
        static double Aspect(string key)
        {
            var p=key.Split('x','@');
            return (double)int.Parse(p[0])/int.Parse(p[1]);
        }
        void Clear()
        {
            cfg.original=cfg.applied=cfg.device="";
            Save();
            Layout(1);
        }
        bool Restore()
        {
            if(string.IsNullOrEmpty(cfg.original))return true;
            string original=cfg.original;
            if(desktop.Device()!=cfg.device || desktop.Current()!=cfg.applied)
            {
                Clear();
                Notice("显示模式已改变，保留当前桌面设置");
                return true;
            }
            if(!desktop.Set(original,true) || !desktop.Set(original,false) || desktop.Current()!=original)
            {
                Notice("恢复桌面失败，请检查显示器连接或在 Windows 显示设置中恢复 "+original);
                return false;
            }
            Clear();
            Notice("已恢复桌面 "+original);
            return true;
        }
        void Enter()
        {
            string current=desktop.Current();
            if(current==cfg.target){ Notice("桌面已使用目标模式"); return; }
            if(!desktop.Choices().Contains(cfg.target) || !desktop.Set(cfg.target,true) || !desktop.Set(current,true))
            { Notice("显示器当前不支持已保存的模式，请重新选择");return; }
            cfg.original=current;cfg.applied=cfg.target;cfg.device=desktop.Device();
            Save(); // persist before touching the display, including for abnormal exits
            if(!desktop.Set(cfg.target,false) || desktop.Current()!=cfg.target)
            {
                Restore();
                Notice("切换失败，请重新选择支持的显示模式");
                return;
            }
            Layout(Math.Min(1,Aspect(cfg.target)/Aspect(current)));
            Notice("游戏运行中，退出后恢复 "+current);
        }
        public void Tick()
        {
            if(stopped || (!cfg.enabled && string.IsNullOrEmpty(cfg.original)))return;
            try
            {
                bool running=cfg.enabled && desktop.Running();
                if(!running)
                {
                    if(++absent<2)return;
                    if(absent==2 || absent%15==0)Restore();
                    attempted=false;
                    return;
                }
                absent=0;
                if(attempted)
                {
                    if(!string.IsNullOrEmpty(cfg.original) && (desktop.Device()!=cfg.device || desktop.Current()!=cfg.applied))
                    {
                        Clear();
                        Notice("已保留手动调整的显示模式");
                    }
                    return;
                }
                attempted=true;
                if(!string.IsNullOrEmpty(cfg.original))
                {
                    if(desktop.Device()==cfg.device && desktop.Current()==cfg.applied && cfg.target==cfg.applied)
                    {
                        Layout(Math.Min(1,Aspect(cfg.applied)/Aspect(cfg.original)));
                        Notice("游戏运行中，退出后恢复 "+cfg.original);
                        return;
                    }
                    if(!Restore())return;
                }
                Enter();
            }
            catch(Exception e){Notice("显示模式检查失败 · "+e.Message);}
        }
        public string Configure(bool enabled,string target)
        {
            if(stopped)return "工具正在退出";
            try
            {
                if(enabled && (!desktop.Choices().Contains(target) || !desktop.Set(target,true)))
                    return "当前显示器不支持此分辨率和刷新率";
                if(!enabled || target!=cfg.target)
                    if(!Restore())return note;
                var previous=cfg;
                cfg=new Config { enabled=enabled,target=enabled || desktop.Choices().Contains(target)?target:previous.target,
                    original=previous.original,applied=previous.applied,device=previous.device };
                try{Save();}catch{cfg=previous;throw;}
                if(!enabled || target!=previous.target || !previous.enabled)
                {
                    attempted=false;absent=0;
                    note=enabled?"等待游戏启动":"已关闭";
                    Tick();
                }
                return "";
            }
            catch(Exception e){return "无法保存显示设置 · "+e.Message;}
        }
        public void Stop()
        {
            stopped=true;
            try{Restore();}catch(Exception e){HelperLog.Write("Display restore: "+e.Message);}
        }
    }
}
