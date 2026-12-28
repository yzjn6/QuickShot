using System;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Threading;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class QuickShotContext : ApplicationContext
    {
        readonly Control dispatcher = new Control();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        readonly NamedPipeServerStream server;
        volatile bool stopping;
        readonly Func<CaptureForm> create;
        readonly CaptureKey key;
        readonly CaptureKey[] extraKeys;
        readonly HistoryStore history;
        readonly AutoArchive archive;
        HistoryWindow historyWindow;
        Form settings;
        readonly GestureService gestures;
        bool includePins;
        readonly PinWorkspace pins = new PinWorkspace();
        CaptureForm active;

        internal static void Start(bool capture)
        {
            SecurityIdentifier user;
            using (var identity = WindowsIdentity.GetCurrent()) user = identity.User;
            string name = "QuickShot." + user.Value + "." + System.Diagnostics.Process.GetCurrentProcess().SessionId+AppStorage.InstanceSuffix();
            bool first;
            using (var mutex = new Mutex(false, @"Local\" + name, out first))
            {
                if (!first)
                {
                    try
                    {
                        using (var client = new NamedPipeClientStream(".", name, PipeDirection.Out,
                            PipeOptions.None, TokenImpersonationLevel.Identification))
                        {
                            client.Connect(1500);
                            client.WriteByte(1);
                        }
                    }
                    catch (TimeoutException) { Environment.ExitCode = 75; }
                    catch (IOException) { Environment.ExitCode = 75; }
                    catch (UnauthorizedAccessException) { Environment.ExitCode = 77; }
                    return;
                }
                using (var host = new QuickShotContext(name, user))
                {
                    if (capture) host.dispatcher.BeginInvoke(new Action(host.Capture));
                    Application.Run(host);
                }
            }
        }

        internal QuickShotContext(string name, SecurityIdentifier user, Func<CaptureForm> factory = null)
        {
            create = factory ?? delegate { return Program.CreateCapture(Native.GetForegroundWindow(), false); };
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
            server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Message,
                PipeOptions.Asynchronous, 64, 64, acl);
            dispatcher.CreateControl();
            menu.Items.Add("截图", null, delegate { dispatcher.BeginInvoke(new Action(Capture)); });
            string folder = factory == null ? AppStorage.Root : Path.Combine(Path.GetTempPath(), name);
            history = new HistoryStore(folder);
            archive = new AutoArchive(folder,delegate(string message) {
                if (!stopping) dispatcher.BeginInvoke(new Action(delegate {
                    if (!stopping) tray.ShowBalloonTip(3000,"自动保存",message,ToolTipIcon.Warning);
                }));
            });
            var saveMenu=new ToolStripMenuItem("保存选项");
            saveMenu.DropDownItems.Add("保存设置…",null,delegate { using(var dialog=new SaveSettings(folder))dialog.ShowDialog(); });
            saveMenu.DropDownItems.Add("截图自动保存…",null,delegate { archive.Settings(); });
            AttachActions(folder);
            AttachRegions();
            RecordingDraft.Attach(menu,folder,delegate { return active==null || !active.Recording; },history);
            menu.Items.Add("历史记录", null, delegate {
                if (historyWindow == null || historyWindow.IsDisposed) historyWindow = new HistoryWindow(history, pins, Recapture);
                historyWindow.Show();
                if (historyWindow.WindowState == FormWindowState.Minimized) historyWindow.WindowState = FormWindowState.Normal;
                historyWindow.Activate();
            });
            var sensitive = new ToolStripMenuItem("敏感模式（本次运行不记录历史）") { CheckOnClick = true };
            sensitive.CheckedChanged += delegate { history.Sensitive = sensitive.Checked; };
            menu.Items.Add(sensitive);
            pins.IsSensitive = delegate { return history.Sensitive; };
            var pinMenu=new ToolStripMenuItem("贴图");
            menu.Items.Add(pinMenu);
            pins.AttachSources(pinMenu.DropDownItems);
            pinMenu.DropDownItems.Add(new ToolStripSeparator());
            pins.AttachManagement(pinMenu.DropDownItems);
            string captureOption = Path.Combine(folder, "include-pins.json");
            try { includePins = File.Exists(captureOption) && JsonFile.Read<bool>(captureOption); }
            catch { includePins = false; }
            var include = new ToolStripMenuItem("截图包含贴图") { Checked = includePins };
            include.Click += delegate {
                Directory.CreateDirectory(folder);
                JsonFile.Write(captureOption, !includePins);
                include.Checked = includePins = !includePins;
            };
            pinMenu.DropDownItems.Add(new ToolStripSeparator());
            pinMenu.DropDownItems.Add(include);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(saveMenu);
            key = new CaptureKey(folder, Capture);
            extraKeys = new[] {
                new CaptureKey(folder,pins.ImportClipboard,"pin","剪贴板贴图",Keys.Control|Keys.D2),
                new CaptureKey(folder,pins.Restore,"restore","恢复最近贴图",Keys.Control|Keys.D3),
                new CaptureKey(folder,delegate { CaptureArea(SystemInformation.VirtualScreen); },"desktop","全部屏幕",Keys.None),
                new CaptureKey(folder,delegate { CaptureArea(WindowTargets.ForegroundArea()); },"window","活动窗口",Keys.None),
                new CaptureKey(folder,delegate { Recapture(history.LastRegion()); },"last","上次区域",Keys.None)
            };
            string diagnostics=Path.Combine(folder,"settings-recovery.log");
            DateTime lastRecovery=File.GetLastWriteTimeUtc(diagnostics);
            gestures=new GestureService(folder,new Action[] {
                Capture,delegate { CaptureArea(SystemInformation.VirtualScreen); },
                delegate { CaptureArea(WindowTargets.ForegroundArea()); },
                delegate { Recapture(history.LastRegion()); },pins.ImportClipboard,pins.Restore
            },delegate { return !stopping && active==null && countdown==null; });
            menu.Items.Add("鼠标手势…",null,delegate { gestures.Settings(); });
            menu.Items.Add(gestures.Toggle);
            AttachFloating(folder);
            menu.Items.Add("设置", null, delegate {
                if (settings == null || settings.IsDisposed) settings = new SettingsWindow(folder,key,extraKeys,menu);
                if(settings.WindowState==FormWindowState.Minimized)settings.WindowState=FormWindowState.Normal;
                settings.Show();
                settings.Activate();
            });
            saveMenu.DropDownItems.Add("快速保存目录…", null, delegate {
                using (var picker = new FolderBrowserDialog { Description = "选择快速保存目录 (Ctrl+Shift+S)" })
                {
                    try
                    {
                        try { picker.SelectedPath = ImageFiles.QuickDirectory(folder); }
                        catch (IOException) { }
                        if (picker.ShowDialog() != DialogResult.OK) return;
                        Directory.CreateDirectory(folder);
                        File.WriteAllText(Path.Combine(folder, "quick-directory.txt"), picker.SelectedPath);
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "无法设置快速保存目录"); }
                }
            });
            var exit = new ToolStripMenuItem("退出");
            exit.Click += delegate {
                if (active != null && active.Recording)
                {
                    tray.ShowBalloonTip(3000, "录屏进行中", "请先停止录制并关闭预览。", ToolTipIcon.Info);
                    return;
                }
                if (active != null) active.Close();
                if (pins.RestoreEnabled)
                {
                    try { pins.SetRestore(true); }
                    catch (Exception ex)
                    {
                        if (MessageBox.Show("贴图保存失败，仍然退出？\n" + ex.Message, "QuickShot",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    }
                }
                ExitThread();
            };
            tray.Icon = icon;
            tray.Text = AppStorage.Portable ? "QuickShot 便携版 · 双击截图" : "QuickShot · 双击截图";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Capture(); };
            tray.Visible = true;
            pins.AttachSession(pinMenu.DropDownItems, folder, tray);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);


            string warning = key.Load();
            foreach (var binding in extraKeys)
            {
                string problem=binding.Load();
                if (problem!=null) warning=problem;
            }
            if(File.GetLastWriteTimeUtc(diagnostics)!=lastRecovery)
                tray.ShowBalloonTip(5000,"部分设置已恢复","详情见配置目录中的 settings-recovery.log。",ToolTipIcon.Warning);
            if (warning != null) tray.ShowBalloonTip(3000, "部分全局快捷键未启用", warning, ToolTipIcon.Warning);
            new Thread(Listen) { IsBackground = true }.Start();
        }

        void Listen()
        {
            while (!stopping)
            {
                try
                {
                    server.WaitForConnection();
                    // Only a single-byte capture message is supported.
                    byte[] command = new byte[2];
                    var read = server.BeginRead(command, 0, command.Length, null, null);
                    using (var ready = read.AsyncWaitHandle)
                    {
                        if (!ready.WaitOne(1000))
                        {
                            server.Disconnect();
                            server.EndRead(read);
                            continue;
                        }
                        if (server.EndRead(read) == 1 && server.IsMessageComplete && command[0] == 1 && !stopping)
                            dispatcher.BeginInvoke(new Action(Capture));
                    }
                }
                catch (IOException) { }
                catch (InvalidOperationException) { if (!stopping) return; }
                finally
                {
                    try { if (!stopping && server.IsConnected) server.Disconnect(); }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                }
            }
        }

        void Capture() { CaptureArea(Rectangle.Empty); }

        void CaptureArea(Rectangle area,CaptureRecipe recipe=null)
        {
            if (stopping) return;
            if (countdown != null) countdown.Close();
            if (active != null) { active.Activate(); return; }
            Floating.Hide();
            Action restore = includePins ? null : pins.HideForCapture();
            try
            {
                DwmFlush();
                active = create();
                active.Recipe=recipe==null?null:recipe.Snapshot();
                active.Pin = pins.Add;
                active.LivePin = pins.AddLive;
                active.History = history;
                active.Archive = archive;
                active.RecordingSaved=delegate(string path) {
                    if (!stopping) tray.ShowBalloonTip(3000,"录屏已保存",path,ToolTipIcon.Info);
                };
                active.HistoryFailed = delegate { tray.ShowBalloonTip(3000, "截图操作已完成", "无法写入历史记录。", ToolTipIcon.Warning); };
                active.FormClosed += delegate {
                    active = null;
                    if (!stopping && restore != null) restore();
                    RestoreFloating();
                };
                if (!area.IsEmpty) active.SelectRegion(area);
                active.Show();
            }
            catch (Exception ex)
            {
                if (active != null) active.Dispose();
                active = null;
                if (restore != null) restore();
                RestoreFloating();
                tray.ShowBalloonTip(3000, "无法截图", ex.Message, ToolTipIcon.Warning);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !stopping)
            {
                stopping = true;
                if (countdown != null) countdown.Close();
                server.Dispose();
                if (historyWindow != null) historyWindow.Dispose();
                if (settings != null) settings.Dispose();
                Floating.Dispose();
                gestures.Dispose();
                if (actionEditor!=null) actionEditor.Close();
                foreach (var actionKey in actionKeys) actionKey.Dispose();
                key.Dispose();
                foreach (var binding in extraKeys) binding.Dispose();
                if (active != null) active.Close();
                archive.Dispose();
                pins.Dispose();
                tray.Visible = false;
                tray.Dispose();
                icon.Dispose();
                menu.Dispose();
                dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
