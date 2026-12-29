using System;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Yiwei
{
    /// <summary>
    /// 一维助手: tray icon, Alt-hold panels, settings, first-run wizard and the command pipe.
    /// Command line: (none) or /settings [页面] · /wizard · /background · /deploy · /quit · toast:中 · toast:A · mode:中 · mode:A · yiwei-ime://theme?…
    /// A second launch forwards its command to the running instance over the named pipe.
    /// </summary>
    static class Program
    {
        const string MutexName = @"Local\YiweiHelper.Instance";
        public const string PipeName = "YiweiHelper.Commands";

        public static Control Ui;            // marshals work onto the UI thread
        public static Icon AppIcon;
        static SnippetPanel _snippets;
        static AiPanel _ai;
        static ImeToast _toast;
        static VoiceInput _voice;
        static SymbolPanel _symbols;
        static QuickPanel _quick;
        static HandwritingPanel _hand;
        static DeployProgress _deployProgress;
        static KeyHook _hook;
        static SettingsWindow _settings;
        static WizardWindow _wizard;
        static System.Windows.Application _app;

        [STAThread]
        static void Main(string[] args)
        {
            var command = string.Join(" ", args).Trim();
            // 开发自检：--celldict-count <文件> 输出细胞词库（.scel/.qpyd/.bdict）解析出的条数与前 3 条，不启动助手。
            if ((args.Length == 2 || args.Length == 3) && args[0] == "--celldict-count")
            {
                var items = CellDict.ParseAny(File.ReadAllBytes(args[1]));
                var line = items.Count + " " + string.Join("|", items.Take(3));
                if (args.Length == 3) File.WriteAllText(args[2], line, new System.Text.UTF8Encoding(false)); // WinExe 的标准输出在 CI 里不可靠，可改写文件
                else Console.WriteLine(line);
                return;
            }
            if (command.StartsWith("/")) Log.Write("start: " + command + " il=" + ProcessTrust.Describe());
            Mutex mutex;
            bool first;
            try { mutex = new Mutex(true, MutexName, out first); }
            catch (UnauthorizedAccessException e)
            {
                // 常驻助手已在运行，但这个进程权限更低（如从低完整性/沙箱程序的语言栏菜单启动），打不开它的互斥体。
                // 以前这里直接抛异常退出，菜单「检查更新/设置」就「点了没反应」；现在当作已有实例，照常转发。
                Log.Write("start: mutex denied (" + e.Message + "), forwarding");
                Send(command.Length == 0 ? "/settings" : command);
                return;
            }
            using (mutex)
            {
                if (!first) { Send(command.Length == 0 ? "/settings" : command); return; }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("fatal: " + e.ExceptionObject);

                _app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
                _app.DispatcherUnhandledException += (s, e) => { Log.Write("ui: " + e.Exception); e.Handled = true; };
                // An invisible main window, so WPF-UI's theme manager never restyles the floating panels.
                _app.MainWindow = new System.Windows.Window { ShowInTaskbar = false, WindowStyle = System.Windows.WindowStyle.None, Width = 0, Height = 0 };

                using (var st = typeof(Program).Assembly.GetManifestResourceStream("yiwei.ico"))
                    AppIcon = st != null ? new Icon(st) : SystemIcons.Application;

                Ui = new Control(); Ui.CreateControl();
                SystemTheme.StartWatching();
                UiTheme.Init(_app);

                DeployTimes.RemoveStaleBuildFiles();
                DeployTimes.RemoveEmptyBuildFiles();
                _snippets = new SnippetPanel();
                _ai = new AiPanel();
                _toast = new ImeToast();
                _voice = new VoiceInput();
                _symbols = new SymbolPanel();
                _quick = new QuickPanel();
                _hand = new HandwritingPanel();
                _deployProgress = new DeployProgress();
                _hook = new KeyHook
                {
                    PanelOpen = () => _snippets.IsOpen || _symbols.IsOpen || _quick.IsOpen || _ai.WantsKeys || _hand.IsOpen,
                    PanelKey = (k, alt) => _snippets.IsOpen ? _snippets.HandleKey(k, alt) : _quick.IsOpen ? _quick.HandleKey(k) : _symbols.IsOpen ? _symbols.HandleKey(k) : _hand.IsOpen ? _hand.HandleKey(k) : _ai.HandleKey(k, alt),
                    ClosePanel = () => { _snippets.Close2(); _ai.Close2(); _symbols.Close2(); _hand.Close2(); _quick.Close2(); },
                    OnSnippets = c => { _ai.Close2(); _quick.Close2(); _snippets.Open(c); },
                    OnAi = () => { _snippets.Close2(); _quick.Close2(); _ai.Open(); },
                    OnVoiceStart = () => { _snippets.Close2(); _ai.Close2(); _voice.Begin(); },
                    OnVoiceEnd = () => _voice.End(),
                    OnVoiceCancel = () => _voice.Cancel(),
                };
                _hook.Install();
                Tray.Setup();
                SystemTheme.Changed += dark =>
                {
                    // 小狼毫自己按 color_scheme / color_scheme_dark 切换候选框配色，不用重新部署。
                    // 只有旧版本写的文件（把深色配色写进了 color_scheme）才需要重写一次。
                    if (!WeaselConfig.UpToDateForDarkMode(Settings.Current)) Rime.ApplySoon(1500);
                };
                SystemTheme.AccentChanged += () =>
                {
                    // v2 澄澈跟随 Windows 强调色：设置窗口、面板、托盘「中」立即换色；候选窗配色在空闲时重写并后台部署
                    UiTheme.Apply();
                    Tray.Repaint();
                    if (Brand.IsV2(Settings.Current.ColorScheme) || Settings.Current.Accent == "v2") Rime.ApplyWhenIdle();
                };
                Stats.StartAppTracking();
                ClipHistory.Start();
                GameMode.Start();
                PrivacyGuard.Start();
                DictUpdater.StartDaily();
                Grammar.ApplyPending(); // 语法模型更新时旧文件被占用、留到这次启动再换
                if (DomainDicts.Apply()) Rime.ApplySoon(5000); // 一维分类词库：补 import、按设置放/删空词典
                AppUpdate.StartDaily();
                Sync.StartScheduler();
                AppModes.UpgradeIfNeeded();
                FirstRun();
                StartPipeServer();
                ImeModeWatcher.Start(chinese => { Tray.SetMode(chinese); _toast.Flash(chinese); });
                Keyboards.HintOnceLater();
                ToolsHub.Start(); // 工具组（Features/ToolsHub.cs）：文字工具、截图翻译、同步备份、自定义快捷键

                if (command.Length > 0 && command != "/background") Ui.BeginInvoke(new Action(() => Execute(command)));
                else if (!Settings.Current.FirstRunDone) Ui.BeginInvoke(new Action(() => Execute("/wizard")));

                _app.Run();
                _hook.Dispose();
                Tray.Hide();
            }
        }

        public static void Quit()
        {
            try { _hook?.Dispose(); } catch { }
            Tray.Hide();
            _app?.Shutdown();
        }

        static void FirstRun()
        {
            try
            {
                var s = Settings.Current;
                if (!File.Exists(Paths.SettingsFile))
                {
                    s.Save();
                    WeaselConfig.Write(s);
                    if (!File.Exists(Paths.DefaultCustom)) Rime.WriteDefaultCustom(s);
                    SnippetBook.Current.Save();
                }
                else if (File.Exists(Paths.WeaselCustom))
                {
                    // Upgrade from 0.1: add the brand colour schemes to the generated file.
                    var y = File.ReadAllText(Paths.WeaselCustom, Encoding.UTF8);
                    if (y.Contains("由「一维输入法设置」生成") && (!y.Contains("yiwei_qingbi") || !WeaselConfig.UpToDateForDarkMode(Settings.Current) || !WeaselConfig.HasShowNotifications(y) || WeaselConfig.AccentStale(Settings.Current, y))) Rime.ApplyWhenIdle();
                }
            }
            catch (Exception e) { Log.Write("first run: " + e.Message); }
        }

        public static void Execute(string command)
        {
            command = (command ?? "").Trim();
            try
            {
                if (command.StartsWith("yiwei-ime://", StringComparison.OrdinalIgnoreCase) || command.StartsWith("\"yiwei-ime://", StringComparison.OrdinalIgnoreCase))
                {
                    ThemeLinks.Handle(command.Trim('"'));
                    return;
                }
                if (command.StartsWith("pair:"))
                {
                    // yiwei_autopair.lua: "pair:（）" → wrap the selection when there is one, else type the pair and step back.
                    var pair = command.Substring(5);
                    if (pair.Length == 2) AutoPair.Type(pair[0].ToString(), pair[1].ToString());
                    return;
                }
                if (command.StartsWith("search:"))
                {
                    // yiwei_search.lua（W28）：sS + 拼音选中的词 → 浏览器搜索
                    WebSearch.Open(command.Substring(7));
                    return;
                }
                if (command == "caret:left")
                {
                    // yiwei_autopair.lua just committed a pair such as （）; put the caret between the halves.
                    TextOut.Pump(40);
                    TextOut.Left();
                    return;
                }
                if (command.StartsWith("regret:"))
                {
                    // yiwei_regret.lua: "regret:<字数>:<拼音>" → delete what was just committed and retype the pinyin.
                    var parts = command.Split(new[] { ':' }, 3);
                    if (parts.Length == 3 && int.TryParse(parts[1], out var n) && n > 0 && n <= 200) TextOut.Regret(n, parts[2]);
                    return;
                }
                if (command.StartsWith("mode:", StringComparison.OrdinalIgnoreCase))
                {
                    // yiwei_toast.lua: 程序自动切换中英（切到设了自动英文的程序、恢复上次状态、游戏模式等）——只同步状态，不弹「中/A」
                    var m = command.Substring(5).Trim();
                    bool zh = m == "中" || m.Equals("zh", StringComparison.OrdinalIgnoreCase) || m.Equals("cn", StringComparison.OrdinalIgnoreCase);
                    Tray.SetMode(zh);
                    PrivacyGuard.ModeChanged(zh);
                    return;
                }
                if (command.StartsWith("toast:", StringComparison.OrdinalIgnoreCase))
                {
                    var m = command.Substring(6).Trim();
                    bool zh = m == "中" || m.Equals("zh", StringComparison.OrdinalIgnoreCase) || m.Equals("cn", StringComparison.OrdinalIgnoreCase);
                    Tray.SetMode(zh);
                    PrivacyGuard.ModeChanged(zh);
                    _toast.Flash(zh);
                    return;
                }
                if (command.StartsWith("/tray"))
                {
                    // 语言栏右键菜单「显示/隐藏通知区域的一维图标」→ "/tray toggle"；也接受 /tray on、/tray off
                    var arg = command.Substring(5).Trim().ToLowerInvariant();
                    bool show = arg == "on" ? true : arg == "off" ? false : !Settings.Current.TrayIcon;
                    Settings.Current.TrayIcon = show;
                    Settings.Current.Save();
                    Tray.SetVisible(show);
                    return;
                }
                if (command.StartsWith("/style "))
                {
                    // 部署程序的「界面风格设定」对话框（后备）确定后交过来："/style 配色id|字号|字体"，空字段表示不改。
                    // 写进同一份设置，设置 → 外观 显示的就是这个选择。
                    var a = command.Substring(7).Split(new[] { '|' }, 3);
                    var s = Settings.Current;
                    if (a[0].Trim().Length > 0) s.ColorScheme = a[0].Trim();
                    if (a.Length > 1 && int.TryParse(a[1].Trim(), out var pt) && pt >= 8 && pt <= 48) s.FontPoint = pt;
                    if (a.Length > 2 && a[2].Trim().Length > 0) s.FontFace = a[2].Trim();
                    Rime.ApplySoon(100);
                    if (_settings != null) { _settings.Close(); ShowSettings("外观"); }
                    return;
                }
                if (ToolsHub.TryExecute(command)) return; // /tool <id>、/tools
                switch (command)
                {
                    case "/quit": Quit(); return;
                    case "/background": return;
                    case "/deploy": Rime.ApplySoon(100); return;
                    case "/diagnostics": Diagnostics.ExportAndShow(); return;
                    case "/update": _ = AppUpdate.CheckAsync(true); return;
                    case "/wizard": ShowWizard(); return;
                    case "/share": ShowLanShare(); return;
                    case "/ocr": OcrCapture.Start(); return;
                    case "/symbols": ShowSymbols(); return;
                    case "/quick": ShowQuick(); return;
                    case "/addword": AddWordWindow.ShowFor(""); return;
                    case "/handwrite": ShowHandwriting(); return;
                    case "/perfcheck": PerfCheck.RunToFile(); return;
                }
                if (command.StartsWith("/settings") || command.Length == 0)
                {
                    var page = command.Length > 9 ? command.Substring(9).Trim() : null;
                    ShowSettings(page);
                }
            }
            catch (Exception e) { Log.Write("execute " + command + ": " + e); }
        }

        public static void ShowSettings(string page = null)
        {
            if (_settings == null)
            {
                _settings = new SettingsWindow();
                _settings.Closed += (s, e) => _settings = null;
                _settings.Show();
            }
            if (!string.IsNullOrEmpty(page)) _settings.GoTo(page);
            if (_settings.WindowState == System.Windows.WindowState.Minimized) _settings.WindowState = System.Windows.WindowState.Normal;
            _settings.Activate();
        }

        public static void ShowHandwriting()
        {
            _snippets.Close2(); _ai.Close2(); _quick.Close2();
            _hand.Open();
        }

        /// <summary>Hold Alt + A: copy the selection and open the 加词 window with it (auto pinyin).</summary>
        public static void AddSelectedWord()
        {
            string sel = "";
            try { sel = TextOut.CopySelection(); } catch { }
            AddWordWindow.ShowFor(sel);
        }

        public static void ShowSymbols()
        {
            _snippets.Close2(); _ai.Close2(); _quick.Close2();
            _symbols.Open();
        }

        /// <summary>功能面板（Alt+Q / 托盘 / /quick）：常用 / 词库 / 工具 / 文件 4 页数字格子，一处进入全部本机功能。</summary>
        public static void ShowQuick()
        {
            _snippets.Close2(); _ai.Close2(); _symbols.Close2(); _hand.Close2();
            _quick.Open();
        }

        public static void ShowClipboard() { _ai.Close2(); _snippets.Open(SnippetPanel.ClipTab); }
        public static void ShowSnippets(int category) { _ai.Close2(); _snippets.Open(category); }
        public static void ShowAi() { _snippets.Close2(); _ai.Open(); }

        static LanShareWindow _lan;

        public static void ShowLanShare()
        {
            if (_lan == null)
            {
                _lan = new LanShareWindow();
                _lan.Closed += (s, e) => _lan = null;
                _lan.Show();
            }
            if (_lan.WindowState == System.Windows.WindowState.Minimized) _lan.WindowState = System.Windows.WindowState.Normal;
            _lan.Activate();
        }

        public static void ShowWizard()
        {
            if (_wizard == null)
            {
                _wizard = new WizardWindow();
                _wizard.Closed += (s, e) => _wizard = null;
                _wizard.Show();
            }
            if (_wizard.WindowState == System.Windows.WindowState.Minimized) _wizard.WindowState = System.Windows.WindowState.Normal;
            _wizard.Activate();
        }

        // ---------- single instance: later launches forward their command ----------

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int dwProcessId);

        static void Send(string command)
        {
            // 菜单点出来的这个进程有前台权限，转交给常驻助手，让它弹的对话框（检查更新等）能出现在最前面
            try { AllowSetForegroundWindow(-1 /* ASFW_ANY */); } catch { }
            // 常驻助手的管道只有一个实例，上一条命令还没处理完时会短暂「忙」；重试几次再放弃，并把每次结果写进日志
            for (int attempt = 1; attempt <= SendAttempts; attempt++)
            {
                try
                {
                    using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                    {
                        c.Connect(SendTimeoutMs);
                        var b = Encoding.UTF8.GetBytes(command);
                        c.Write(b, 0, b.Length);
                        c.Flush();
                    }
                    Log.Write("send: ok " + command + (attempt > 1 ? " (第 " + attempt + " 次)" : ""));
                    return;
                }
                catch (Exception e)
                {
                    Log.Write("send: 第 " + attempt + " 次失败 " + e.GetType().Name + ": " + e.Message);
                    if (attempt < SendAttempts) Thread.Sleep(400);
                }
            }
            // 三次都连不上：至少给用户一个看得见的提示，而不是什么都不发生
            try
            {
                MessageBox.Show("一维助手没有响应这次操作（" + command + "）。\n\n请从开始菜单重新打开「一维输入法助手」后再试；如果还不行，" +
                    "请把 %TEMP%\\yiwei-helper.log 发给维护者。", "一维输入法", MessageBoxButtons.OK, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly);
            }
            catch { }
        }

        const int SendAttempts = 3;
        const int SendTimeoutMs = 2000;

        static bool _lowLabelFailed;

        /// <summary>
        /// 命名管道：允许同一用户、不同权限（管理员助手 vs 普通菜单进程）连入；
        /// 再加「低完整性」强制标签，否则从低完整性进程（浏览器沙箱等）启动的转发进程写不进来（默认标签禁止向上写）。
        /// 加标签失败（老系统/策略限制）就退回只有 ACL 的版本，并记一次日志。
        /// </summary>
        static NamedPipeServerStream CreatePipeServer()
        {
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            if (!_lowLabelFailed)
            {
                try
                {
                    var ps = new PipeSecurity();
                    ps.SetSecurityDescriptorSddlForm("D:(A;;GRGW;;;AU)(A;;GA;;;" + me.Value + ")S:(ML;;NW;;;LW)", System.Security.AccessControl.AccessControlSections.All);
                    return new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, ps);
                }
                catch (Exception e) { _lowLabelFailed = true; Log.Write("pipe: low-IL label unavailable, " + e.Message); }
            }
            var ps2 = new PipeSecurity();
            ps2.AddAccessRule(new PipeAccessRule(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, System.Security.AccessControl.AccessControlType.Allow));
            ps2.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            return new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, ps2);
        }

        static void StartPipeServer()
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        // 允许同一会话里权限不同的进程（如以管理员运行的助手 vs 普通权限的语言栏菜单）连管道，否则 Connect 会被拒绝而「点了没反应」
                        using (var s = CreatePipeServer())
                        {
                            s.WaitForConnection();
                            using (var r = new StreamReader(s, Encoding.UTF8))
                            {
                                var cmd = r.ReadToEnd().Trim();
                                Log.Write("pipe: got " + cmd);
                                if (cmd.Length > 4096) cmd = cmd.Substring(0, 4096);
                                Ui.BeginInvoke(new Action(() => Execute(cmd)));
                            }
                        }
                    }
                    catch (Exception e) { Log.Write("pipe: " + e.Message); Thread.Sleep(1000); }
                }
            }) { IsBackground = true };
            t.Start();
        }
    }

    /// <summary>Tray icon: 切换方案 ▸ · 换主题 ▸ · 重新部署 · 设置 · 首次引导 · 退出.</summary>
    static class Tray
    {
        static NotifyIcon _icon;

        public static void Setup()
        {
            // v2（DESIGN-v2 §7.6）：分组 + 「工具」「帮助」子菜单，自绘圆角高亮、深浅色跟随系统；原有每一项都在
            var menu = new ContextMenuStrip { Renderer = new TrayMenuRenderer(), Font = TrayMenuRenderer.MenuFont, ShowImageMargin = true, Padding = new Padding(4) };
            var schemas = new ToolStripMenuItem("切换方案");
            var themes = new ToolStripMenuItem("换主题");
            schemas.DropDownItems.Add("…"); themes.DropDownItems.Add("…");
            menu.Items.Add(schemas);
            menu.Items.Add(themes);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("功能面板", null, (s, e) => Program.ShowQuick());
            menu.Items.Add("手写输入", null, (s, e) => Program.ShowHandwriting());
            menu.Items.Add("符号与表情", null, (s, e) => Program.ShowSymbols());
            menu.Items.Add("截图识字", null, (s, e) => OcrCapture.Start());
            menu.Items.Add("加词…", null, (s, e) => AddWordWindow.ShowFor(""));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("设置", null, (s, e) => Program.ShowSettings());
            menu.Items.Add("用户文件夹", null, (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.UserDir + "\""); } catch { } });
            var tools = new ToolStripMenuItem("工具");
            tools.DropDownItems.Add("重新部署", null, (s, e) => Rime.ApplySoon(50));
            tools.DropDownItems.Add("同步用户数据", null, (s, e) => System.Threading.Tasks.Task.Run(() => Deploy.Run("/sync", false)));
            tools.DropDownItems.Add("局域网互传", null, (s, e) => Program.ShowLanShare());
            menu.Items.Add(tools);
            var help = new ToolStripMenuItem("帮助");
            help.DropDownItems.Add("检查更新", null, (s, e) => { _ = AppUpdate.CheckAsync(true); });
            help.DropDownItems.Add("导出诊断信息", null, (s, e) => Diagnostics.ExportAndShow());
            help.DropDownItems.Add("首次引导", null, (s, e) => Program.ShowWizard());
            menu.Items.Add(help);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => Program.Quit());
            foreach (var sub in new[] { schemas, themes, tools, help }) TrayMenuRenderer.Style(sub.DropDown);
            menu.Opened += (s, e) => TrayMenuRenderer.RoundCorners(menu.Handle);
            menu.Opening += (s, e) =>
            {
                ((TrayMenuRenderer)menu.Renderer).Refresh();
                var st = Settings.Current;
                schemas.DropDownItems.Clear();
                foreach (var sc in Rime.Schemas)
                {
                    var id = sc.Id;
                    schemas.DropDownItems.Add(new ToolStripMenuItem(sc.Name, null, (a, b) => Rime.UseSchema(id)) { Checked = st.Schema == id });
                }
                themes.DropDownItems.Clear();
                foreach (var b in Brand.Palette)
                {
                    var id = Brand.SchemeId(b.Id, false);
                    themes.DropDownItems.Add(new ToolStripMenuItem("一维 · " + b.Name, Swatch(b.Rgb), (x, y) => UseTheme(id)) { Checked = st.ColorScheme == id });
                }
                themes.DropDownItems.Add(new ToolStripSeparator());
                foreach (var kv in WeaselConfig.BuiltinSchemes().Where(kv => Brand.FromScheme(kv.Key) == null && !WeaselConfig.IsTradLight(kv.Key) && !kv.Key.StartsWith("trad_")))
                {
                    var id = kv.Key;
                    themes.DropDownItems.Add(new ToolStripMenuItem(kv.Value, null, (x, y) => UseTheme(id)) { Checked = st.ColorScheme == id });
                }
                // 传统色放进二级菜单，托盘菜单不会被 18 个色名撑长；深色模式自动换同名深色版
                var trad = new ToolStripMenuItem("传统色");
                foreach (var kv in WeaselConfig.BuiltinSchemes().Where(kv => WeaselConfig.IsTradLight(kv.Key)))
                {
                    var id = kv.Key;
                    trad.DropDownItems.Add(new ToolStripMenuItem(kv.Value.Replace("传统色·", ""), null, (x, y) => UseTheme(id)) { Checked = st.ColorScheme == id });
                }
                if (trad.DropDownItems.Count > 0) themes.DropDownItems.Add(trad);
            };
            // 默认隐藏（设置 → 常规 → 在通知区域显示一维图标）：任务栏只留输入指示器旁的 中/英 一个图标
            _icon = new NotifyIcon { Icon = ModeIcon(true), Text = "一维输入法 · 中文", ContextMenuStrip = menu, Visible = Settings.Current.TrayIcon };
            _icon.DoubleClick += (s, e) => Program.ShowSettings();
            _icon.BalloonTipClicked += (s, e) => { var a = _balloonClick; _balloonClick = null; if (a != null) a(); else AppUpdate.OnBalloonClicked(); };
            _icon.BalloonTipClosed += (s, e) => _balloonClick = null;
        }

        static Action _balloonClick;
        static System.Windows.Forms.Timer _balloonHide;

        /// <summary>Show or hide the notification-area icon (setting 托盘图标 / pipe command /tray).</summary>
        public static void SetVisible(bool show)
        {
            if (_icon == null) return;
            _balloonHide?.Stop();
            _icon.Visible = show;
        }

        static bool? _zh;
        static IntPtr _hicon;

        /// <summary>
        /// The one tray icon for the whole IME (like 搜狗 / 微信输入法): a brand-colour tile
        /// showing 中 or 英. Weasel's own tray icon is turned off (style/display_tray_icon: false).
        /// </summary>
        public static void SetMode(bool chinese)
        {
            if (_icon == null || _zh == chinese) return;
            try
            {
                _icon.Icon = ModeIcon(chinese);
                _icon.Text = chinese ? "一维输入法 · 中文" : "一维输入法 · 英文";
            }
            catch (Exception e) { Log.Write("tray icon: " + e.Message); }
        }

        /// <summary>Repaint after a theme change so the tile follows the accent colour.</summary>
        public static void Repaint() { var z = _zh ?? true; _zh = null; SetMode(z); }

        static Icon ModeIcon(bool chinese)
        {
            _zh = chinese;
            int size = Math.Max(16, System.Windows.Forms.SystemInformation.SmallIconSize.Width * 2);
            // v2（与 assets/zh.ico、en.ico 同一造型，scripts/design/win_icons_v2.py）：中 = 实心强调色方块 + 强调色上的字色；
            // 英 = 白底、灰蓝描边、灰蓝字。实心 vs 空心，不靠颜色也能分清。强调色跟随当前配色（v2 = Windows 强调色）。
            uint rgb = Brand.Current.Rgb;
            var accent = Color.FromArgb((int)(0xFF000000 | rgb));
            var slate = Color.FromArgb(0x3E, 0x4C, 0x66);
            uint on = Brand.OnAccent(0xFF000000 | rgb);
            using (var bmp = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var path = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    float stroke = chinese ? 0 : Math.Max(1.5f, size * 0.09f);
                    float inset = stroke / 2, w = size - 1 - stroke, r = size * 0.45f;
                    path.AddArc(inset, inset, r, r, 180, 90); path.AddArc(inset + w - r, inset, r, r, 270, 90);
                    path.AddArc(inset + w - r, inset + w - r, r, r, 0, 90); path.AddArc(inset, inset + w - r, r, r, 90, 90);
                    path.CloseFigure();
                    if (chinese)
                    {
                        // 竖向渐变：上亮下沉，与应用图标的「玻璃方块」呼应
                        var top = Color.FromArgb(Math.Min(255, accent.R + 24), Math.Min(255, accent.G + 24), Math.Min(255, accent.B + 24));
                        using (var fill = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(0, 0, size, size), top, accent, 90f)) g.FillPath(fill, path);
                    }
                    else
                    {
                        using (var fill = new SolidBrush(Color.White)) g.FillPath(fill, path);
                        using (var pen = new Pen(slate, stroke)) g.DrawPath(pen, path);
                    }
                    using (var font = new Font("Microsoft YaHei UI", size * (chinese ? 0.6f : 0.56f), FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var ink = new SolidBrush(chinese ? Color.FromArgb((int)on) : slate))
                        g.DrawString(chinese ? "中" : "英", font, ink, new RectangleF(0, -size * 0.03f, size, size), sf);
                }
                var h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                if (_hicon != IntPtr.Zero) DestroyIcon(_hicon);
                _hicon = h;
                return icon;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        static void UseTheme(string id)
        {
            var s = Settings.Current;
            s.ColorScheme = id;
            var b = Brand.FromScheme(id);
            if (b != null) s.Accent = b.Id;
            Rime.ApplySoon(100);
            Repaint();
        }

        static Bitmap Swatch(uint rgb)
        {
            var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            using (var br = new SolidBrush(Color.FromArgb((int)(0xFF000000 | rgb))))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(br, 2, 2, 12, 12);
            }
            return bmp;
        }

        public static void Hide() { if (_icon != null) _icon.Visible = false; }

        /// <summary>
        /// A system notification. With the tray icon hidden (the default) the icon is shown just long enough
        /// to carry the notification, then hidden again.
        /// </summary>
        public static void Balloon(string title, string text, Action onClick = null)
        {
            if (_icon == null) return;
            if (Program.Ui != null && Program.Ui.InvokeRequired) { Program.Ui.BeginInvoke(new Action(() => Balloon(title, text, onClick))); return; }
            try
            {
                _balloonClick = onClick;
                if (!Settings.Current.TrayIcon)
                {
                    _icon.Visible = true;
                    if (_balloonHide == null)
                    {
                        _balloonHide = new System.Windows.Forms.Timer { Interval = 12000 };
                        _balloonHide.Tick += (s, e) => { _balloonHide.Stop(); if (!Settings.Current.TrayIcon) _icon.Visible = false; };
                    }
                    _balloonHide.Stop(); _balloonHide.Start();
                }
                _icon.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
            }
            catch { }
        }
    }

    /// <summary>
    /// 托盘菜单 v2 渲染：深浅色跟随系统、28px 行高、圆角高亮、细分隔线；Windows 11 上菜单窗口本身也是圆角（DWM）。
    /// </summary>
    sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        public static readonly Font MenuFont = new Font("Microsoft YaHei UI", 9f);
        bool _dark;
        Color Back => _dark ? Color.FromArgb(0x2B, 0x2D, 0x33) : Color.FromArgb(0xF9, 0xFA, 0xFC);
        Color Hover => _dark ? Color.FromArgb(0x3A, 0x3E, 0x47) : Color.FromArgb(0xEA, 0xEE, 0xF4);
        Color Fore => _dark ? Color.FromArgb(0xEE, 0xF1, 0xF6) : Color.FromArgb(0x16, 0x1B, 0x26);
        Color Dim => _dark ? Color.FromArgb(0x7C, 0x85, 0x98) : Color.FromArgb(0x7A, 0x83, 0x98);
        Color Line => _dark ? Color.FromArgb(0x3A, 0x41, 0x50) : Color.FromArgb(0xE2, 0xE7, 0xEF);

        public TrayMenuRenderer() : base(new ProfessionalColorTable { UseSystemColors = false }) { RoundedEdges = true; Refresh(); }

        public void Refresh() { _dark = SystemTheme.IsDark; }

        /// <summary>子菜单用同一个渲染器、同样的字体和留白。</summary>
        public static void Style(ToolStripDropDown d)
        {
            d.Font = MenuFont; d.Padding = new Padding(4);
            d.Opened += (s, e) => { if (s is ToolStripDropDown dd) RoundCorners(dd.Handle); };
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Windows 11：菜单窗口圆角（DWMWA_WINDOW_CORNER_PREFERENCE = 33，DWMWCP_ROUNDSMALL = 3）；Windows 10 忽略。</summary>
        public static void RoundCorners(IntPtr hwnd)
        {
            try { int pref = 3; DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int)); } catch { }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Back)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var p = new Pen(Line)) e.Graphics.DrawRectangle(p, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var r = new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                float d = 8;
                path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                using (var b = new SolidBrush(Hover)) g.FillPath(b, path);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Fore : Dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Dim;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // 勾选：强调色小圆点 + 勾（不只靠颜色）
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var r = e.ImageRectangle; if (r.Width <= 0) r = new Rectangle(6, (e.Item.Height - 16) / 2, 16, 16);
            if (e.Item.Image != null)
            {
                // 带色块的项（换主题）：色块外加一圈描边表示选中
                using (var ring = new Pen(Fore, 1.6f)) g.DrawEllipse(ring, r.X - 1, r.Y - 1, r.Width + 1, r.Height + 1);
                return;
            }
            using (var p = new Pen(Fore, 1.6f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                g.DrawLines(p, new[] { new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f), new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f), new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.3f) });
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(Line)) e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }
    }
}
