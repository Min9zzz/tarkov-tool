using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

// Distribution helper. Keep installation separate from the portable app and updater.
internal static class UserSetup
{
    const string Title = "塔科夫工具";
    const string Instance = "TarkovQuestOpsHelper_SingleInstance_v1";
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        try
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (String.IsNullOrEmpty(local) || String.IsNullOrEmpty(desktop))
                throw new IOException("未找到当前用户的应用目录或桌面。可改用单文件版。");
            string dir = Path.Combine(local, "Programs", Title);
            if (MessageBox.Show("安装到当前用户的程序目录并创建桌面快捷方式？\n\n" + dir +
                "\n\n如已安装，将更新程序文件并保留设置和进度。", Title, MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question) != DialogResult.OK) return;
            bool created;
            using (var gate = new Mutex(true, Instance, out created))
            {
                if (!created) throw new IOException("请先右键托盘图标选择“退出助手”。若没有图标，可重新打开工具，在设置中选择“直接退出”后关闭。");
                Install(dir, desktop);
            }
            MessageBox.Show("安装完成。请从桌面打开塔科夫工具。", Title);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    static void Install(string dir, string desktop)
    {
        Directory.CreateDirectory(dir);
        string target = Path.Combine(dir, Title + ".exe");
        string temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
        string backup = temp + ".previous";
        try
        {
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("TarkovTool.exe"))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                source.CopyTo(output);
            var version = AssemblyName.GetAssemblyName(temp);
            if (File.Exists(target))
            {
                var old = AssemblyName.GetAssemblyName(target);
                if (old.Name != version.Name && old.Name != Title)
                    throw new IOException("目标目录已有其他同名文件，安装已取消。");
                if (old.Version > version.Version) throw new IOException("已安装更新版本，无需降级。");
                File.Replace(temp, target, backup);
            }
            else File.Move(temp, target);

            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                for (int i = 0; ; ++i)
                {
                    if (i >= 100) throw new IOException("无法创建桌面快捷方式，安装已取消。");
                    string name = i == 0 ? Title : Title + " (" + i + ")";
                    string path = Path.Combine(desktop, name + ".lnk");
                    dynamic link = shell.CreateShortcut(path);
                    if (File.Exists(path))
                    {
                        if (String.Equals((string)link.TargetPath, target, StringComparison.OrdinalIgnoreCase)
                            && String.IsNullOrEmpty((string)link.Arguments)) break;
                        continue;
                    }
                    link.TargetPath = target;
                    link.WorkingDirectory = dir;
                    link.IconLocation = target + ",0";
                    link.Save();
                    break;
                }
            }
            catch
            {
                if (File.Exists(backup)) File.Replace(backup, target, null);
                else File.Delete(target);
                throw;
            }
            if (File.Exists(backup)) File.Delete(backup);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
