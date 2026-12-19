using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TarkovQuestOpsHelper
{
    internal static class ScreenshotDirLocator
    {
        public static string DefaultPath()
        {
            try
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escape from Tarkov", "Screenshots");
            }
            catch { return ""; }
        }

        public static string Detect(string configuredPath, IEnumerable<string> batchFiles, string logsPath)
        {
            List<string> candidates = new List<string>();
            Add(candidates, configuredPath);
            Add(candidates, DefaultPath());
            try { Add(candidates, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Escape from Tarkov", "Screenshots")); } catch { }
            try
            {
                string oneDrive = Environment.GetEnvironmentVariable("OneDrive");
                if (!string.IsNullOrEmpty(oneDrive))
                {
                    Add(candidates, Path.Combine(oneDrive, "Documents", "Escape from Tarkov", "Screenshots"));
                    Add(candidates, Path.Combine(oneDrive, "Pictures", "Escape from Tarkov", "Screenshots"));
                }
            }
            catch { }
            try
            {
                string logs = logsPath;
                for (int i = 0; i < 5 && !string.IsNullOrEmpty(logs) && logs.Length > 3; i++)
                {
                    Add(candidates, Path.Combine(logs, "Screenshots"));
                    Add(candidates, Path.Combine(logs, "Escape from Tarkov", "Screenshots"));
                    string parent = Path.GetDirectoryName(logs);
                    if (string.IsNullOrEmpty(parent) || parent == logs) break;
                    logs = parent;
                }
            }
            catch { }
            if (batchFiles != null)
            {
                foreach (string file in batchFiles)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(file) && File.Exists(file))
                        {
                            string dir = Path.GetDirectoryName(file);
                            Add(candidates, dir);
                        }
                    }
                    catch { }
                }
            }
            List<string> roots = new List<string>();
            try { AddRoot(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); } catch { }
            try { AddRoot(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)); } catch { }
            try
            {
                string oneDrive = Environment.GetEnvironmentVariable("OneDrive");
                if (!string.IsNullOrEmpty(oneDrive)) AddRoot(roots, Path.Combine(oneDrive, "Documents"));
            }
            catch { }
            foreach (string root in roots)
            {
                try
                {
                    foreach (string dir in Directory.GetDirectories(root))
                    {
                        string name = Path.GetFileName(dir).ToLowerInvariant();
                        if (name.IndexOf("tarkov", StringComparison.Ordinal) >= 0 || name.IndexOf("escape", StringComparison.Ordinal) >= 0)
                            Add(candidates, Path.Combine(dir, "Screenshots"));
                    }
                }
                catch { }
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                string full;
                try { full = Path.GetFullPath(candidate); } catch { continue; }
                if (!seen.Add(full)) continue;
                try { if (Directory.Exists(full)) return full; } catch { }
            }
            return "";
        }

        private static void Add(List<string> list, string path)
        {
            if (!string.IsNullOrEmpty(path)) list.Add(path.Trim());
        }

        private static void AddRoot(List<string> list, string path)
        {
            if (!string.IsNullOrEmpty(path) && Directory.Exists(path) && !list.Contains(path)) list.Add(path);
        }
    }

    internal sealed class ScreenshotDirectoryDialog : Form
    {
        private readonly TextBox _pathBox;
        private readonly Label _detectState;
        private readonly string _detectedPath;

        public string SelectedPath
        {
            get { return (_pathBox.Text ?? "").Trim().Trim('"'); }
        }

        public ScreenshotDirectoryDialog(string initialPath, string detectedPath, bool firstRun = true)
        {
            _detectedPath = detectedPath ?? "";
            Text = "塔科夫工具 · 截图目录";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(640, 304);
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(21, 26, 28);
            ForeColor = Color.FromArgb(235, 231, 218);

            Label heading = new Label();
            heading.AutoSize = true;
            heading.Text = firstRun ? "首次启动：选择塔科夫截图目录" : "更改塔科夫截图目录";
            heading.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold, GraphicsUnit.Point);
            heading.ForeColor = Color.FromArgb(243, 235, 217);
            heading.BackColor = Color.Transparent;
            heading.Location = new Point(24, 18);
            Controls.Add(heading);

            Label intro = new Label();
            intro.AutoSize = false;
            intro.Text = "助手需要读取你在游戏内用游戏设置的截图按键保存的本地截图。\r\n可以确认自动检测到的目录，也可以直接输入，或点“浏览…”选择。";
            intro.ForeColor = Color.FromArgb(190, 193, 183);
            intro.BackColor = Color.Transparent;
            intro.Location = new Point(26, 58);
            intro.Size = new Size(588, 44);
            Controls.Add(intro);

            _pathBox = new TextBox();
            _pathBox.Text = initialPath ?? "";
            _pathBox.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            _pathBox.BackColor = Color.FromArgb(244, 242, 234);
            _pathBox.ForeColor = Color.FromArgb(20, 24, 26);
            _pathBox.Location = new Point(26, 110);
            _pathBox.Size = new Size(588, 31);
            _pathBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_pathBox);

            Button detectButton = new Button();
            detectButton.Text = "自动检测";
            detectButton.Location = new Point(26, 153);
            detectButton.Size = new Size(96, 31);
            detectButton.FlatStyle = FlatStyle.Flat;
            detectButton.BackColor = Color.FromArgb(42, 49, 51);
            detectButton.ForeColor = Color.FromArgb(232, 227, 210);
            detectButton.FlatAppearance.BorderColor = Color.FromArgb(99, 87, 61);
            detectButton.Click += delegate { AutoDetect(); };
            Controls.Add(detectButton);

            Button browseButton = new Button();
            browseButton.Text = "浏览…";
            browseButton.Location = new Point(130, 153);
            browseButton.Size = new Size(92, 31);
            browseButton.FlatStyle = FlatStyle.Flat;
            browseButton.BackColor = Color.FromArgb(42, 49, 51);
            browseButton.ForeColor = Color.FromArgb(232, 227, 210);
            browseButton.FlatAppearance.BorderColor = Color.FromArgb(99, 87, 61);
            browseButton.Click += delegate { Browse(); };
            Controls.Add(browseButton);

            _detectState = new Label();
            _detectState.AutoSize = false;
            _detectState.ForeColor = Color.FromArgb(180, 184, 171);
            _detectState.BackColor = Color.Transparent;
            _detectState.Location = new Point(232, 158);
            _detectState.Size = new Size(384, 36);
            _detectState.AutoEllipsis = true;
            _detectState.Text = string.IsNullOrEmpty(_detectedPath)
                ? "未自动找到截图目录；可手动输入或浏览选择。"
                : "已自动检测到：" + _detectedPath;
            Controls.Add(_detectState);

            Button okButton = new Button();
            okButton.Text = firstRun ? "确定并启动" : "保存目录";
            okButton.Location = new Point(398, 249);
            okButton.Size = new Size(108, 34);
            okButton.FlatStyle = FlatStyle.Flat;
            okButton.BackColor = Color.FromArgb(110, 88, 42);
            okButton.ForeColor = Color.FromArgb(246, 238, 215);
            okButton.FlatAppearance.BorderColor = Color.FromArgb(188, 147, 71);
            okButton.Click += delegate { Confirm(); };
            Controls.Add(okButton);
            AcceptButton = okButton;

            Button exitButton = new Button();
            exitButton.Text = "退出";
            exitButton.Location = new Point(518, 249);
            exitButton.Size = new Size(96, 34);
            exitButton.DialogResult = DialogResult.Cancel;
            exitButton.FlatStyle = FlatStyle.Flat;
            exitButton.BackColor = Color.FromArgb(38, 44, 46);
            exitButton.ForeColor = Color.FromArgb(205, 203, 192);
            exitButton.FlatAppearance.BorderColor = Color.FromArgb(70, 76, 76);
            Controls.Add(exitButton);
            CancelButton = exitButton;

            Label tip = new Label();
            tip.AutoSize = true;
            tip.Text = "该目录会保存到助手配置，之后可在“档案 → 游戏截图目录”中随时更改。";
            tip.ForeColor = Color.FromArgb(141, 146, 136);
            tip.BackColor = Color.Transparent;
            tip.Location = new Point(27, 257);
            Controls.Add(tip);

            Shown += delegate { try { _pathBox.Focus(); _pathBox.SelectAll(); } catch { } };
        }

        private void AutoDetect()
        {
            if (string.IsNullOrEmpty(_detectedPath) || !Directory.Exists(_detectedPath))
            {
                _detectState.Text = "没有自动找到截图目录，请手动输入或点“浏览…”选择。";
                return;
            }
            _pathBox.Text = _detectedPath;
            _detectState.Text = "已自动检测到：" + _detectedPath;
        }

        private void Browse()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择 Escape from Tarkov 的 Screenshots 文件夹";
                dialog.ShowNewFolderButton = true;
                try { if (Directory.Exists(SelectedPath)) dialog.SelectedPath = SelectedPath; } catch { }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _pathBox.Text = dialog.SelectedPath;
                    _detectState.Text = "已选择手动目录。";
                }
            }
        }

        private void Confirm()
        {
            string path = SelectedPath;
            if (path.Length == 0)
            {
                MessageBox.Show(this, "请选择或输入塔科夫截图目录。", "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string full;
            try { full = Path.GetFullPath(path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "这个目录路径无效：\r\n" + ex.Message, "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!Directory.Exists(full))
            {
                DialogResult create = MessageBox.Show(this, "目录还不存在：\r\n" + full + "\r\n\r\n要创建这个目录吗？", "塔科夫工具", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (create != DialogResult.Yes) return;
                try { Directory.CreateDirectory(full); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "无法创建目录：\r\n" + ex.Message, "塔科夫工具", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            _pathBox.Text = full;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
