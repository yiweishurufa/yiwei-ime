using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ui = Wpf.Ui.Controls;

namespace Yiwei
{
    sealed partial class SettingsWindow
    {
        static KeyValuePair<T, string> KV<T>(T k, string v) => new KeyValuePair<T, string>(k, v);

        static Border Danger(string title, string desc, string button, Action act)
        {
            var b = new Ui.Button { Content = button, Appearance = Ui.ControlAppearance.Danger, MinWidth = 96 };
            b.Click += (s, e) => act();
            return K.Card(title, desc, b, Ui.SymbolRegular.Delete24);
        }

        // ================= 常规 =================

        StackPanel PageGeneral()
        {
            var p = new StackPanel();
            p.Children.Add(K.PageTitle("常规"));
            p.Children.Add(K.Card("设置显示范围", "觉得设置太多？「极简」只留常规、输入方案、外观、词库、关于；「标准」再加快捷输入、快捷键、常用语、工具、统计；「全开」是全部。只收起左边的页，功能都还在，搜索照样能搜到",
                K.Segmented(new[] { new KeyValuePair<string, string>("simple", "极简"), new KeyValuePair<string, string>("standard", "标准"), new KeyValuePair<string, string>("full", "全开") },
                    S.SettingsLevel ?? "full", v => { S.SettingsLevel = v; Save(); ApplyLevel(); }), Ui.SymbolRegular.Filter24));
            p.Children.Add(K.Section("输入习惯", "打字时的小帮手，全部在本机完成"));
            p.Children.Add(K.Card("括号自动配对", "中文标点下输入（ 【 《 「 “ ‘ 时自动补上右半边，光标停在中间；终端、代码编辑器和游戏里不配对",
                K.Toggle(S.AutoPair, v => { S.AutoPair = v; }), Ui.SymbolRegular.Document24));
            p.Children.Add(K.Block("配对哪些括号", "取消勾选的那种只输入左半边，不自动补右半边（总开关打开时才生效）", AutoPairChoices(), Ui.SymbolRegular.Document24));
            p.Children.Add(K.Card("上屏后反悔重选", "刚上屏的词选错了？30 秒内按快捷键，删掉它并重新出现原来的拼音和候选，改选别的词（只在没有正在输入的拼音时生效）",
                K.Toggle(S.Regret, v => { S.Regret = v; }), Ui.SymbolRegular.ArrowUndo24));
            p.Children.Add(K.Card("反悔重选快捷键", "默认 Ctrl+Shift+Z；Ctrl+Backspace 是旧版的按法",
                K.Combo(new[] { new KeyValuePair<string, string>("shiftz", "Ctrl+Shift+Z"), new KeyValuePair<string, string>("backspace", "Ctrl+Backspace"), new KeyValuePair<string, string>("both", "两个都可以") },
                    S.RegretKey, v => { S.RegretKey = v; }, 160), Ui.SymbolRegular.KeyboardShift24));
            p.Children.Add(K.Card("中英之间自动加空格", "打「用 Windows 写代码」这类中英混排时，自动在中文和英文、数字之间留一个空格",
                K.Toggle(S.PanguSpacing, v => { S.PanguSpacing = v; }), Ui.SymbolRegular.TextGrammarWand24));
            p.Children.Add(K.Card("顺序号补全", "写完「1.买菜」按回车，下一行自动补上「2.」；方向键、退格会让它忘掉当前行。默认关闭",
                K.Toggle(S.ListNumber, v => { S.ListNumber = v; }), Ui.SymbolRegular.TextNumberListLtr24));
            p.Children.Add(K.Section("隐私", "在这些地方，一维不学词、不记录"));
            p.Children.Add(K.Card("密码框自动切英文", "光标进入密码框时自动切到英文，离开后切回中文（浏览器网页里的密码框也算）",
                K.Toggle(S.PasswordAscii, v => { S.PasswordAscii = v; Save(); }), Ui.SymbolRegular.Password24));
            p.Children.Add(K.Card("无痕窗口不学词、不统计", "浏览器无痕 / InPrivate 窗口里选的词不进用户词库，也不计入输入统计和剪贴板历史",
                K.Toggle(S.PrivateNoLearn, v => { S.PrivateNoLearn = v; Save(); }), Ui.SymbolRegular.EyeOff24));
            p.Children.Add(K.Section("提示", "切换中英文时的光标旁提示"));
            p.Children.Add(K.Card("中/英切换提示", "切换中英文时，在光标旁短暂显示一维的「中」或「A」（只弹这一个；关掉就都不弹）",
                K.Toggle(S.ImeToast, v => { S.ImeToast = v; Save(); }), Ui.SymbolRegular.Chat24));
            p.Children.Add(K.Card("从输入法状态检测切换（实验）", "部分应用里输入法不会主动通知时，靠轮询检测中英状态；可能有误报",
                K.Toggle(S.ImeToastPolling, v => { S.ImeToastPolling = v; Save(); }), Ui.SymbolRegular.Lightbulb24));
            p.Children.Add(K.Section("显示与输出", null));
            p.Children.Add(K.Card("默认输出繁体", "简繁转换由 OpenCC 在本机完成，不需要联网",
                K.Toggle(S.Traditional, v => { S.Traditional = v; Save(true); }), Ui.SymbolRegular.Translate24));
            p.Children.Add(K.Card("在输入框里显示拼音", "内嵌编码：拼音直接显示在光标处，而不是候选窗上方",
                K.Toggle(S.InlinePreedit, v => { S.InlinePreedit = v; Save(true); }), Ui.SymbolRegular.Document24));
            AddTaskbarSection(p);

            p.Children.Add(K.Section("其他"));
            p.Children.Add(K.Card("首次引导", "重新走一遍方案、外观、导入旧习惯和 AI 的设置向导",
                K.Btn("打开引导", () => Program.ShowWizard()), Ui.SymbolRegular.Home24));
            p.Children.Add(K.Card("重新部署", "手动修改 YAML 后让配置生效；平时修改设置会自动部署",
                K.Btn("重新部署", () => Rime.ApplySoon(50)), Ui.SymbolRegular.ArrowSync24));

            AddSyncSection(p);

            p.Children.Add(K.Section("危险操作", "操作前会再确认一次；常用语、统计和词库不受影响"));
            p.Children.Add(Danger("重置设置", "所有设置恢复默认（常用语、统计和词库不受影响）", "重置…", () =>
            {
                if (!Dialogs.Confirm("把一维输入法的所有设置恢复为默认值？\n\n常用语、输入统计和用户词库不会被删除。AI 密钥会被清除。")) return;
                Settings.Reset();
                Tray.SetVisible(Settings.Current.TrayIcon);
                Rime.ApplySoon(50);
                UiTheme.Apply();
                Close();
                Program.ShowSettings();
            }));
            return p;
        }

        /// <summary>括号自动配对逐类开关：未勾选的左半边写进 yiwei/autopair.skip。</summary>
        WrapPanel AutoPairChoices()
        {
            var wrap = new WrapPanel();
            foreach (var pair in new[] { "（）", "【】", "《》", "「」", "“”", "‘’" })
            {
                var left = pair.Substring(0, 1);
                var cb = new CheckBox { Content = pair, IsChecked = !S.AutoPairSkip.Contains(left), MinWidth = 72, Margin = new Thickness(0, 0, 12, 6) };
                cb.Checked += (s, e) => { S.AutoPairSkip = S.AutoPairSkip.Replace(left, ""); };
                cb.Unchecked += (s, e) => { if (!S.AutoPairSkip.Contains(left)) S.AutoPairSkip += left; };
                wrap.Children.Add(cb);
            }
            return wrap;
        }

        /// <summary>
        /// 任务栏图标：默认只有输入指示器旁的 中/英（小狼毫语言栏按钮，右键是一维的菜单）。
        /// 一维助手的托盘图标可以重新打开；装了其他键盘时 Windows 会多一个切换按钮，这里可以一键清理。
        /// </summary>
        void AddTaskbarSection(StackPanel p)
        {
            p.Children.Add(K.Section("任务栏图标", "默认只在输入指示器旁显示一个 中/英 图标"));
            p.Children.Add(K.Card("在通知区域显示一维图标", "默认不显示：任务栏输入指示器旁的 中/英 图标就是一维的状态图标，左键切中英，右键打开设置、手写、符号、截图识字等全部功能",
                K.Toggle(S.TrayIcon, v => { S.TrayIcon = v; Save(); Tray.SetVisible(v); }), Ui.SymbolRegular.Apps24));

            var gc = K.Text(GameCompat.CurrentName() == null ? "未找到系统注册信息（装好并添加一维输入法后可用）" : (GameCompat.Enabled ? "已开启：系统里显示为「拼音输入法」" : "未开启"), 13, true);
            gc.TextWrapping = TextWrapping.Wrap;
            var gcBtn = K.Btn("开启 / 关闭游戏兼容", () => { }, Ui.ControlAppearance.Secondary);
            gcBtn.Click += (s, e) =>
            {
                var want = !GameCompat.Enabled;
                if (!Dialogs.Confirm(want
                    ? "把一维输入法在系统里的显示名改成「拼音输入法」？需要管理员权限。\n\n只改名字，不改程序；之后可随时在这里关闭恢复。更新一维输入法后可能被还原，需要再开一次。"
                    : "恢复显示名「一维输入法」？需要管理员权限。")) return;
                gcBtn.IsEnabled = false;
                System.Threading.Tasks.Task.Run(() => GameCompat.Set(want)).ContinueWith(t =>
                {
                    gcBtn.IsEnabled = true;
                    if (t.Result != null) Dialogs.Error(t.Result);
                    else { gc.Text = GameCompat.Enabled ? "已开启：系统里显示为「拼音输入法」" : "未开启"; Toast(GameCompat.Enabled ? "游戏兼容已开启，重新打开游戏再试" : "已恢复原名"); }
                }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
            };
            var gcBody = new StackPanel();
            gcBody.Children.Add(gc);
            gcBtn.Margin = new Thickness(0, 10, 0, 0);
            gcBody.Children.Add(gcBtn);
            p.Children.Add(K.Block("游戏兼容（实验，默认关）",
                "CS2、Dota2 等游戏里只出现左上角的编码、候选列表不显示时可以试试：把系统里的显示名改成「拼音输入法」。方法来自上游小狼毫的一个未合并改动，尚未在游戏里验证；不影响日常使用",
                gcBody, Ui.SymbolRegular.Keyboard24));

            var status = K.Text("正在检查系统里装了哪些键盘…", 13, true);
            status.TextWrapping = TextWrapping.Wrap;
            var btn = K.Btn("只保留一维输入法…", () => { }, Ui.ControlAppearance.Secondary);
            btn.IsEnabled = false;
            var open = K.Btn("系统语言设置", () => Keyboards.OpenSystemSettings());
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            open.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(btn); buttons.Children.Add(open);
            var body = new StackPanel();
            body.Children.Add(status); body.Children.Add(buttons);
            p.Children.Add(K.Block("任务栏只留一个图标",
                "系统里还装着别的键盘（如微软拼音、英语键盘）时，Windows 会在 中/英 旁再显示一个键盘切换按钮（一维的「一」）。这个按钮输入法隐藏不了，删掉其他键盘它就消失",
                body, Ui.SymbolRegular.Keyboard24));

            List<Keyboards.Entry> others = null, kept = null;
            async void Refresh()
            {
                btn.IsEnabled = false;
                var all = await System.Threading.Tasks.Task.Run(() => Keyboards.List());
                if (all.Count == 0) { status.Text = "读不到系统的键盘列表，可以点「系统语言设置」自己查看。"; return; }
                if (!all.Any(e => e.Ours)) { status.Text = "系统的语言列表里还没有一维输入法。"; return; }
                others = Keyboards.Others(all); kept = Keyboards.Kept(all);
                var keptText = kept.Count == 0 ? "" : "\n" + string.Join("、", kept.Select(e => e.Name).Distinct()) + " 属于 Windows 显示语言，会保留（所以切换按钮仍会在）；想完全只剩一个，需要在系统语言设置里把显示语言改成中文后再删除它。";
                if (others.Count == 0)
                    status.Text = (kept.Count == 0 ? "只装了一维输入法，任务栏只有 中/英 一个图标。" : "除显示语言外没有其他键盘。") + keptText;
                else
                {
                    status.Text = "还装着：" + string.Join("、", others.Select(e => e.Name).Distinct()) + "。" + keptText;
                    btn.IsEnabled = true;
                }
            }
            btn.Click += (s, e) =>
            {
                if (others == null || others.Count == 0) return;
                var names = string.Join("\n", others.Select(x => "· " + x.Name).Distinct());
                if (!Dialogs.Confirm("从 Windows 的语言列表里删除这些键盘，只保留一维输入法？\n\n" + names +
                    "\n\n打英文用 Shift 切到一维的英文模式即可。以后想加回来，可以在 Windows 设置 → 时间和语言 → 语言和区域 里重新添加。")) return;
                btn.IsEnabled = false;
                status.Text = "正在修改…";
                System.Threading.Tasks.Task.Run(() => Keyboards.KeepOnlyOurs()).ContinueWith(t =>
                {
                    var err = t.Result;
                    if (err != null) Dialogs.Error(err);
                    else Toast("已只保留一维输入法；任务栏上多出来的切换按钮会在几秒内消失");
                    Refresh();
                }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
            };
            Refresh();
        }

        // ================= 输入方案 =================

        FrameworkElement BlockedEditor() => ListEditor(Paths.BlockedFile, "屏蔽词已保存", true);

        FrameworkElement ListEditor(string file, string okMsg, bool distinct)
        {
            var box = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            try { if (File.Exists(file)) box.Text = File.ReadAllText(file); } catch { }
            var save = K.Btn("保存", () =>
            {
                try
                {
                    var lines = box.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
                    if (File.Exists(file)) File.Copy(file, file + ".prev", true);
                    File.WriteAllText(file, string.Join("\n", lines) + "\n", new System.Text.UTF8Encoding(false));
                    Toast(okMsg + "（点「撤销上次保存」可恢复保存前的内容）");
                }
                catch (Exception ex) { Toast("保存失败：" + ex.Message); }
            });
            var undo = K.Btn("撤销上次保存", () =>
            {
                try
                {
                    var prev = file + ".prev";
                    if (!File.Exists(prev)) { Toast("还没有可撤销的保存"); return; }
                    var old = File.ReadAllText(prev);
                    File.Copy(file, prev, true);
                    File.WriteAllText(file, old, new System.Text.UTF8Encoding(false));
                    box.Text = old;
                    Toast("已恢复到上次保存之前的内容（再点一次可重做）");
                }
                catch (Exception ex) { Toast("撤销失败：" + ex.Message); }
            });
            var sp = new StackPanel();
            sp.Children.Add(box);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            undo.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(save); row.Children.Add(undo);
            sp.Children.Add(row);
            return sp;
        }

        StackPanel PageSchema()
        {
            var p = new StackPanel();
            p.Children.Add(K.PageTitle("输入方案"));
            p.Children.Add(K.Text("选一个默认方案。其他方案仍可在输入时按 Ctrl+` 切换。", 13, true));
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 0) };
            var cards = new List<Border>();
            foreach (var sc in Rime.Schemas)
            {
                var id = sc.Id;
                var card = SchemaCard(sc, S.Schema == id);
                card.MouseLeftButtonUp += (s, e) =>
                {
                    S.Schema = id; Save(true);
                    foreach (var c in cards) MarkSelected(c, (string)((FrameworkElement)c.Child).Tag == id);
                    Toast("已切换到「" + sc.Name + "」，正在部署…");
                };
                cards.Add(card); grid.Children.Add(card);
            }
            var wrap = K.Block("默认方案", "全拼或双拼；双拼卡片上是键位图", grid, Ui.SymbolRegular.Keyboard24);
            p.Children.Add(wrap);
            p.Children.Add(K.Block("屏蔽词", "一行一个词，这些词在任何拼音下都不再出现在候选里；改完点保存，几秒内生效", BlockedEditor(), Ui.SymbolRegular.Delete24));
            p.Children.Add(K.Block("个人纠错规则", "一行一条「错码 正码」，如 yinggua yingguo；打错的拼音会补出正确的词；改完点保存，几秒内生效", ListEditor(Paths.CorrectionsFile, "纠错规则已保存", true), Ui.SymbolRegular.TextEditStyle24));
            p.Children.Add(K.Card("方案选单", "打开小狼毫方案选单，启用更多方案（如五笔、仓颉，需要另行安装）",
                K.Btn("打开", () => Dialogs.Open(Paths.Deployer)), Ui.SymbolRegular.AppsList24));
            return p;
        }

        Border SchemaCard(SchemaInfo sc, bool selected)
        {
            var sp = new StackPanel { Tag = sc.Id };
            sp.Children.Add(K.Text(sc.Name, 15, false, FontWeights.SemiBold));
            sp.Children.Add(K.Text(sc.Desc, 12, true));
            if (sc.Id != "rime_ice")
            {
                var kb = new KeyboardDiagram(sc.Id) { Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                _themed.Add(kb);
                sp.Children.Add(kb);
            }
            else
            {
                var demo = K.Text("yi wei → 一维　　zhong wen → 中文", 12, true);
                demo.Margin = new Thickness(0, 10, 0, 0);
                sp.Children.Add(demo);
            }
            var b = K.CardBorder(sp, new Thickness(16));
            b.Margin = new Thickness(0, 0, 8, 8);
            b.Cursor = System.Windows.Input.Cursors.Hand;
            MarkSelected(b, selected);
            return b;
        }

        static void MarkSelected(Border b, bool on)
        {
            if (on) { b.BorderBrush = new SolidColorBrush(UiTheme.Accent); b.BorderThickness = new Thickness(2); }
            else { b.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush"); b.BorderThickness = new Thickness(1); }
        }

        // ================= 外观 =================

        CandidatePreview _preview;

        StackPanel PageAppearance()
        {
            var p = new StackPanel();
            p.Children.Add(K.PageTitle("外观"));

            _preview = new CandidatePreview { Margin = new Thickness(0, 12, 0, 0) };
            _themed.Add(_preview);
            void Preview()
            {
                _preview.Scheme = WeaselConfig.ActiveScheme(S);
                _preview.Horizontal = S.Horizontal;
                _preview.FontName = S.FontFace; _preview.FontPoint = S.FontPoint;
                _preview.Radius = S.CornerRadius; _preview.HRadius = WeaselConfig.HilitedRadius(S);
                _preview.Refresh();
            }
            p.Children.Add(K.Block("预览", "候选窗的样子会随下面的设置立即变化", _preview, Ui.SymbolRegular.Window24));

            // accent
            var swatches = new StackPanel { Orientation = Orientation.Horizontal };
            var swList = new List<Border>();
            foreach (var b in Brand.Accents)
            {
                var id = b.Id;
                var sw = new Border
                {
                    Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand,
                    Background = new SolidColorBrush(Color.FromRgb(b.R, b.G, b.B)), ToolTip = id == "v2" ? "跟随 Windows 强调色" : b.Name, Tag = id,
                    BorderThickness = new Thickness(S.Accent == id || (id == "moblue" && S.Accent == "pill") ? 3 : 0),
                };
                sw.SetResourceReference(Border.BorderBrushProperty, "TextFillColorPrimaryBrush");
                sw.MouseLeftButtonUp += (s, e) =>
                {
                    S.Accent = id; Save();
                    foreach (var x in swList) x.BorderThickness = new Thickness((string)x.Tag == id ? 3 : 0);
                    UiTheme.Apply();
                };
                swList.Add(sw); swatches.Children.Add(sw);
            }
            foreach (var x in swList) System.Windows.Automation.AutomationProperties.SetName(x, (string)x.Tag == "v2" ? "跟随 Windows 强调色" : (string)x.ToolTip);
            p.Children.Add(K.Card("强调色", "设置窗口、面板和提示气泡使用的颜色；第一个跟随 Windows 强调色（个性化 → 颜色）", swatches, Ui.SymbolRegular.Color24));

            // scheme cards
            var schemeGrid = new WrapPanel();
            var schemeCards = new List<Border>();
            ComboBox other = null;
            void SelectScheme(string id)
            {
                S.ColorScheme = id; Save(true); Preview();
                foreach (var c in schemeCards) MarkSelected(c, (string)c.Tag == id);
            }
            foreach (var b in Brand.Palette)
            {
                var id = Brand.SchemeId(b.Id, false);
                var colors = Brand.SchemeArgb(b, false);
                var card = MiniScheme("一维 · " + b.Name, colors);
                card.Tag = id;
                MarkSelected(card, S.ColorScheme == id);
                card.MouseLeftButtonUp += (s, e) => { SelectScheme(id); if (other != null) other.SelectedIndex = -1; };
                schemeCards.Add(card); schemeGrid.Children.Add(card);
            }
            var cardSchemes = new Border { Child = schemeGrid };
            p.Children.Add(K.Block("候选窗配色", "默认是 v2 澄澈（高亮跟随 Windows 强调色）；旧版的蓝色胶囊和五种墨线配色都还在。深色模式下自动换成对应的深色版", cardSchemes, Ui.SymbolRegular.PaintBrush24));

            // 传统色：18 个中国传统色（浅色卡片预览；深色模式自动换同名深色版）
            var tradGrid = new WrapPanel();
            foreach (var kv in WeaselConfig.BuiltinSchemes().Where(kv => WeaselConfig.IsTradLight(kv.Key)))
            {
                var id = kv.Key;
                var card = MiniScheme(kv.Value, WeaselConfig.SchemeColors(id));
                card.Tag = id;
                MarkSelected(card, S.ColorScheme == id);
                card.MouseLeftButtonUp += (s, e) => { SelectScheme(id); if (other != null) other.SelectedIndex = -1; };
                schemeCards.Add(card); tradGrid.Children.Add(card);
            }
            if (tradGrid.Children.Count > 0)
                p.Children.Add(K.Block("传统色", "月白、竹绿、海棠红、胭脂、黛蓝、竹青、玄青等 18 个中国传统色，色值取自「中国色」及公开色表；深色模式自动换成同名深色版", new Border { Child = tradGrid }, Ui.SymbolRegular.Color24));

            var others = WeaselConfig.BuiltinSchemes().Where(kv => Brand.FromScheme(kv.Key) == null && !WeaselConfig.IsTradLight(kv.Key) && !(kv.Key.StartsWith("trad_") && kv.Key.EndsWith("_dark"))).ToList();
            other = K.Combo(others, S.ColorScheme, id => { if (id != null) SelectScheme(id); });
            p.Children.Add(K.Card("更多配色", "经典主题、导入的主题和「我的配色」", other, Ui.SymbolRegular.Library24));

            var darkChoices = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(WeaselConfig.AutoChoice, "自动（按当前配色生成深色版）") };
            darkChoices.AddRange(WeaselConfig.BuiltinSchemes());
            var darkCombo = K.Combo(darkChoices, string.IsNullOrEmpty(S.ColorSchemeDark) ? WeaselConfig.AutoChoice : S.ColorSchemeDark, id => { S.ColorSchemeDark = id; Save(true); Preview(); });
            darkCombo.IsEnabled = !S.FollowSystemDark || Brand.FromScheme(S.ColorScheme) == null;
            p.Children.Add(K.Card("跟随系统深浅色", "Windows 切换到深色模式时，自动使用所选配色的深色版",
                K.Toggle(S.FollowSystemDark, v => { S.FollowSystemDark = v; darkCombo.IsEnabled = !v || Brand.FromScheme(S.ColorScheme) == null; Save(true); Preview(); }), Ui.SymbolRegular.Lightbulb24));
            p.Children.Add(K.Card("深色模式配色", "导入主题、经典配色或不跟随时，深色模式下使用的配色；选「自动」会按当前配色生成墨线风格的深色版", darkCombo));

            p.Children.Add(K.Section("排列与字体"));
            p.Children.Add(K.Card("候选排列", "横排一行，或竖排列表",
                K.Segmented(new[] { KV(true, "横排"), KV(false, "竖排") }, S.Horizontal, v => { S.Horizontal = v; S.VerticalText = false; Save(true); Preview(); }), Ui.SymbolRegular.Window24));
            p.Children.Add(K.Card("候选个数", "每页显示几个候选（5–10，第 10 个按 0 选）",
                K.Segmented(Enumerable.Range(5, 6).Select(n => KV(n, n.ToString())), S.CandidateCount, v => { S.CandidateCount = v; Save(true); })));

            var fonts = new ComboBox { MinWidth = 240, IsEditable = true, Text = S.FontFace };
            try
            {
                foreach (var f in Fonts.SystemFontFamilies.Select(f => f.FamilyNames.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage("zh-cn"), out var zh) ? zh : f.Source).OrderBy(x => x))
                    fonts.Items.Add(f);
            }
            catch { }
            fonts.Text = S.FontFace;
            fonts.SelectionChanged += (s, e) => { if (fonts.SelectedItem is string f) { S.FontFace = f; Save(true); Preview(); } };
            fonts.LostFocus += (s, e) => { if (!string.IsNullOrWhiteSpace(fonts.Text) && fonts.Text != S.FontFace) { S.FontFace = fonts.Text.Trim(); Save(true); Preview(); } };
            p.Children.Add(K.Card("字体", "候选窗使用的字体", fonts, Ui.SymbolRegular.TextGrammarWand24));
            p.Children.Add(K.Card("字号", "候选文字大小（磅）", Slider(10, 32, S.FontPoint, v => { S.FontPoint = v; Save(true); Preview(); })));
            p.Children.Add(K.Card("候选窗圆角", "窗口四角的圆角半径，默认 8", Slider(0, 20, S.CornerRadius, v => { S.CornerRadius = v; Save(true); Preview(); })));
            p.Children.Add(K.Card("高亮圆角", "选中候选背景的圆角半径（「蓝色胶囊」配色固定为胶囊形）", Slider(0, 16, S.HilitedCornerRadius, v => { S.HilitedCornerRadius = v; Save(true); Preview(); })));

            p.Children.Add(K.Section("主题"));
            p.Children.Add(K.Card("我的配色", "以当前配色为基础，逐项挑选背景、文字和高亮颜色",
                K.Btn("编辑…", () => { EditCustomTheme(); Preview(); }), Ui.SymbolRegular.Color24));
            var link = new Ui.TextBox { PlaceholderText = "粘贴 yiwei-ime://theme?… 链接", MinWidth = 320 };
            p.Children.Add(K.Card("导入主题链接", "与 AIME 主题包格式相同；aime-ime:// 链接也可以",
                K.Row(link, K.Btn("导入", () =>
                {
                    var t = link.Text.Trim(); if (t.StartsWith("aime-ime://")) t = "yiwei-ime://" + t.Substring(11);
                    if (t.Length > 0) { ThemeLinks.Handle(t); Toast("重新打开设置后，可在「更多配色」里找到导入的主题"); }
                })), Ui.SymbolRegular.ArrowDownload24));

            Loaded += (s, e) => Preview();
            UiTheme.Changed += Preview;
            Closed += (s, e) => UiTheme.Changed -= Preview;
            Preview();
            return p;
        }

        static Border MiniScheme(string name, Dictionary<string, uint> c)
        {
            Brush B(string k) => new SolidColorBrush(UiTheme.Rgb(c[k] | 0xFF000000));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            row.Children.Add(new Border { Background = B("hilited_candidate_back_color"), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 2, 6, 2), Child = new TextBlock { Text = "1 一维", Foreground = B("hilited_candidate_text_color"), FontSize = 12 } });
            row.Children.Add(new TextBlock { Text = "  2 依偎", Foreground = B("candidate_text_color"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            var inner = new StackPanel();
            inner.Children.Add(new TextBlock { Text = "yi'wei", Foreground = B("text_color"), FontSize = 11 });
            inner.Children.Add(row);
            var sample = new Border { Background = B("back_color"), BorderBrush = B("border_color"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Tok.RCard), Padding = new Thickness(10, 6, 10, 8), Child = inner };
            var sp = new StackPanel();
            sp.Children.Add(sample);
            var label = K.Text(name, 12); label.Margin = new Thickness(2, 6, 0, 0);
            sp.Children.Add(label);
            var card = K.CardBorder(sp, new Thickness(10));
            card.Margin = new Thickness(0, 0, 8, 8);
            card.Width = 156;
            card.Cursor = System.Windows.Input.Cursors.Hand;
            System.Windows.Automation.AutomationProperties.SetName(card, name);
            Motion.Pressable(card);
            return card;
        }

        static StackPanel Slider(int min, int max, int value, Action<int> changed)
        {
            var label = K.Text(value.ToString(), 13); label.Width = 28; label.TextAlignment = TextAlignment.Right; label.VerticalAlignment = VerticalAlignment.Center;
            var sl = new Slider { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)), Width = 200, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (s, e) => { timer.Stop(); changed((int)sl.Value); };
            sl.ValueChanged += (s, e) => { label.Text = ((int)sl.Value).ToString(); timer.Stop(); timer.Start(); };
            var row = K.Row(sl, label);
            return row;
        }

        void EditCustomTheme()
        {
            var baseColors = WeaselConfig.SchemeColors(WeaselConfig.ActiveScheme(S));
            uint Get(string k, uint d) => baseColors.TryGetValue(k, out var v) ? v : d;
            string Hex(uint v) => "0x" + v.ToString("X8");
            var pairs = new[] { ("back_color", "背景"), ("candidate_text_color", "候选文字"), ("hilited_candidate_back_color", "高亮背景"), ("hilited_candidate_text_color", "高亮文字"), ("comment_text_color", "注释") };
            var theme = S.CustomTheme != null ? new Dictionary<string, string>(S.CustomTheme) : new Dictionary<string, string>
            {
                ["name"] = "我的配色", ["author"] = Environment.UserName,
                ["back_color"] = Hex(Get("back_color", 0xFFFFFFFF)), ["border_color"] = Hex(Get("border_color", 0x14000000)),
                ["text_color"] = Hex(Get("text_color", 0xFF555555)), ["hilited_text_color"] = Hex(Get("hilited_text_color", 0xFF222222)),
                ["hilited_back_color"] = Hex(Get("hilited_back_color", 0x14000000)), ["candidate_text_color"] = Hex(Get("candidate_text_color", 0xFF222222)),
                ["comment_text_color"] = Hex(Get("comment_text_color", 0xFF777777)), ["label_color"] = Hex(Get("label_color", 0xFF888888)),
                ["hilited_candidate_back_color"] = Hex(Get("hilited_candidate_back_color", 0xFF0F9D8A)), ["hilited_candidate_text_color"] = Hex(Get("hilited_candidate_text_color", 0xFFFFFFFF)),
                ["hilited_comment_text_color"] = Hex(Get("hilited_comment_text_color", 0xE6FFFFFF)), ["hilited_label_color"] = Hex(Get("hilited_label_color", 0xE6FFFFFF)),
            };
            foreach (var (key, label) in pairs)
            {
                WeaselConfig.TryColor(theme.TryGetValue(key, out var cv) ? cv : "0xFF000000", out var cur);
                using (var dlg = new System.Windows.Forms.ColorDialog { Color = System.Drawing.Color.FromArgb(unchecked((int)(cur | 0xFF000000))), FullOpen = true })
                {
                    Toast("选择「" + label + "」的颜色");
                    if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    uint alpha = key == "back_color" ? 0xF5000000u : 0xFF000000u;
                    theme[key] = Hex(alpha | (uint)(dlg.Color.ToArgb() & 0xFFFFFF));
                }
            }
            S.CustomTheme = theme;
            S.ColorScheme = "yiwei_custom";
            Save(true);
            Toast("「我的配色」已启用，正在部署…");
        }

        // ================= 快捷键 =================

        StackPanel PageHotkeys()
        {
            var p = new StackPanel();
            p.Children.Add(K.PageTitle("快捷键"));
            p.Children.Add(K.Card("长按 Alt 手势", "总开关。关闭后长按 Alt 不会打开任何面板；Alt+Tab 等系统组合键始终不受影响",
                K.Toggle(S.AltHotkeys, v => { S.AltHotkeys = v; Save(); }), Ui.SymbolRegular.KeyboardShift24));
            p.Children.Add(K.Card("长按 Alt + 1–9 打开常用语", "数字对应分组；面板里按数字直接上屏",
                K.Toggle(S.SnippetsHotkey, v => { S.SnippetsHotkey = v; Save(); }), Ui.SymbolRegular.TextBulletListSquare24));
            p.Children.Add(K.Card("长按 Alt + 空格 打开 AI", "先选中文字；翻译、润色、粤语或自定义",
                K.Toggle(S.AiHotkey, v => { S.AiHotkey = v; Save(); }), Ui.SymbolRegular.Sparkle24));
            p.Children.Add(K.Card("长按 Alt + O 截图识字", "框选屏幕上的文字，用 Windows 自带的离线 OCR 识别后上屏或复制（也在托盘菜单里）",
                K.Toggle(S.OcrHotkey, v => { S.OcrHotkey = v; Save(); }), Ui.SymbolRegular.ScanText24));
            p.Children.Add(K.Card("长按 Alt + H 手写输入", "用鼠标或触控笔写字，Windows 自带离线手写识别；不会写的字可以打 uU 加部件拼音拆字",
                K.Toggle(S.HandwritingHotkey, v => { S.HandwritingHotkey = v; Save(); }), Ui.SymbolRegular.Pen24));
            p.Children.Add(K.Card("长按 Alt + A 选中文字加词", "把选中的词加进用户词库，自动注音（多音字可改），之后打拼音时排在前面",
                K.Toggle(S.AddWordHotkey, v => { S.AddWordHotkey = v; Save(); }), Ui.SymbolRegular.BookAdd24));
            p.Children.Add(K.Card("长按 Alt + E 符号与表情", "标点、数学、箭头、单位、序号、希腊字母、拼音声调、表情、颜文字，点一下上屏",
                K.Toggle(S.SymbolsHotkey, v => { S.SymbolsHotkey = v; Save(); }), Ui.SymbolRegular.Emoji24));
            p.Children.Add(K.Card("长按 Alt + Q 功能面板", "常用 / 词库 / 工具 / 文件 4 页、31 个功能（计算、剪贴板、常用语、加词、词库体检、截图翻译、用户文件夹…）；按数字直接打开，Tab 换页（也在托盘菜单里）",
                K.Toggle(S.QuickPanelHotkey, v => { S.QuickPanelHotkey = v; Save(); }), Ui.SymbolRegular.Grid24));
            var tapApps = new Ui.TextBox { PlaceholderText = "留空 = 所有程序；例如 code.exe, notepad.exe", MinWidth = 300, Text = string.Join(", ", S.AltTapApps ?? new List<string>()) };
            tapApps.LostFocus += (s, e) => { S.AltTapApps = AltTap.ParseApps(tapApps.Text); tapApps.Text = string.Join(", ", S.AltTapApps); Save(); };
            p.Children.Add(K.Card("单独按 Alt 切换中英", "轻按一下 Alt（不按别的键）就切换中/英，和按 Shift 一样；不会弹出程序的菜单栏。长按 Alt 手势照常可用",
                K.Combo(new[] { new KeyValuePair<string, string>("", "关闭"), new KeyValuePair<string, string>("left", "左 Alt"), new KeyValuePair<string, string>("right", "右 Alt"), new KeyValuePair<string, string>("any", "左右 Alt 都行") },
                    S.AltTapToggle ?? "", v => { S.AltTapToggle = v; Save(); }, 160), Ui.SymbolRegular.KeyboardShift24));
            p.Children.Add(K.Card("只在这些程序里用 Alt 切中英", "程序名（.exe），逗号分隔；留空则所有程序（下面「不响应 Alt 手势的应用」除外）", tapApps));
            p.Children.Add(K.Card("长按判定时间", "按住 Alt 多久之后再按数字或空格才算手势（毫秒）",
                Slider(150, 1000, S.HoldMs, v => { S.HoldMs = (v / 50) * 50; Save(); })));
            p.Children.Add(K.Card("游戏模式", "全屏游戏里自动切英文、Shift 直接交给游戏（不切换中英）、不弹候选框；退出全屏自动恢复。浏览器、播放器和演示文稿全屏不算",
                K.Toggle(S.GameMode, v => { S.GameMode = v; Save(); }), Ui.SymbolRegular.Keyboard24));
            p.Children.Add(K.Card("在全屏窗口里停用", "独占全屏的游戏和演示总是自动停用；开启后无边框全屏窗口也停用",
                K.Toggle(S.AltSkipBorderlessFullscreen, v => { S.AltSkipBorderlessFullscreen = v; Save(); }), Ui.SymbolRegular.Window24));

            var list = new ListBox { MinHeight = 120, MaxHeight = 240, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            void Fill()
            {
                list.Items.Clear();
                foreach (var exe in S.AltBlocklist.OrderBy(x => x))
                {
                    var name = exe;
                    var row = new DockPanel { LastChildFill = true, Width = 520 };
                    var del = new Ui.Button { Content = "移除", Appearance = Ui.ControlAppearance.Transparent, Padding = new Thickness(8, 2, 8, 2) };
                    del.Click += (s, e) => { S.AltBlocklist.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)); Save(); Fill(); };
                    DockPanel.SetDock(del, Dock.Right);
                    row.Children.Add(del);
                    row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
                    list.Items.Add(row);
                }
            }
            Fill();
            var add = new Ui.TextBox { PlaceholderText = "例如 game.exe", MinWidth = 220 };
            void AddExe()
            {
                var n = add.Text.Trim().ToLowerInvariant(); if (n.Length == 0) return; if (!n.EndsWith(".exe")) n += ".exe";
                if (!S.AltBlocklist.Any(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) S.AltBlocklist.Add(n);
                add.Text = ""; Save(); Fill();
            }
            add.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) AddExe(); };
            var body = new StackPanel();
            body.Children.Add(list);
            var addRow = K.Row(add, K.Btn("添加", AddExe), K.Btn("恢复默认", () => { S.AltBlocklist = Settings.DefaultBlocklist(); Save(); Fill(); }));
            addRow.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(addRow);
            p.Children.Add(K.Block("不响应 Alt 手势的应用", "远程桌面、虚拟机和游戏平台默认在内，避免抢走它们的 Alt 组合键", body, Ui.SymbolRegular.Shield24));

            p.Children.Add(K.Section("速查"));
            p.Children.Add(K.CardBorder(CheatSheet()));
            return p;
        }

        public static Grid CheatSheet()
        {
            var rows = new[]
            {
                ("Shift", "切换中 / 英文"),
                ("长按 Alt + 1–9", "常用语面板：数字上屏，Tab 换分组"),
                ("选中文字，长按 Alt + 空格", "AI：翻译 / 润色 / 粤语 / 自定义"),
                ("长按 Alt + H", "手写面板：写字识别，1–9 上屏；uU 拆字"),
                ("选中文字，长按 Alt + A", "加词：自动注音，加入用户词库"),
                ("候选高亮时 Ctrl + T / Ctrl + Delete", "置顶这个词 / 不再显示这个词"),
                ("长按 Alt + E", "符号与表情面板：点一下上屏"),
                ("长按 Alt + O", "截图识字：框选文字，离线识别后上屏"),
                ("长按 Alt + V", "剪贴板历史：最近 50 条，数字上屏"),
                ("按住右 Ctrl 说话", "离线语音输入，松开上屏（设置 → 语音 下载模型）"),
                ("Ctrl + `", "方案选单：简繁、全半角、双拼…"),
                ("- / =  或  , / .", "候选翻页"),
                ("rq · sj · xq", "日期 · 时间 · 星期"),
                ("V 开头", "计算器与符号"),
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < rows.Length; i++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var key = K.Text(rows[i].Item1, 13, false, FontWeights.SemiBold); key.Margin = new Thickness(0, 4, 0, 4);
                var val = K.Text(rows[i].Item2, 13, true); val.Margin = new Thickness(0, 4, 0, 4);
                Grid.SetRow(key, i); Grid.SetRow(val, i); Grid.SetColumn(val, 1);
                g.Children.Add(key); g.Children.Add(val);
            }
            return g;
        }

        // ================= 应用规则 =================

        StackPanel PageApps()
        {
            var p = new StackPanel();
            p.Children.Add(K.PageTitle("应用规则"));
            p.Children.Add(K.Card("所有应用共用中英文状态", "关闭时，每个应用各自记住自己的中英文状态",
                K.Toggle(S.GlobalAscii, v => { S.GlobalAscii = v; Save(true); }), Ui.SymbolRegular.Apps24));
            p.Children.Add(K.Card("按程序记住中英状态", "每个程序上次是中文还是英文，关掉重开、重启电脑后也照旧（「所有应用共用」打开时不起作用）",
                K.Toggle(S.RememberAppMode, v => { S.RememberAppMode = v; }), Ui.SymbolRegular.WindowApps24));

            p.Children.Add(AppModesBlock());
            return p;
        }

        // ================= 关于 =================

        /// <summary>内嵌 CHANGELOG.md 的最新一节，去掉 Markdown 记号（没有则 null）。</summary>
        static string LatestNotes()
        {
            try
            {
                using (var st = typeof(SettingsWindow).Assembly.GetManifestResourceStream("CHANGELOG.md"))
                {
                    if (st == null) return null;
                    var lines = new StreamReader(st, System.Text.Encoding.UTF8).ReadToEnd().Replace("\r", "").Split('\n');
                    var sb = new System.Text.StringBuilder();
                    int n = 0;
                    foreach (var raw in lines)
                    {
                        if (raw.StartsWith("## ")) { if (++n > 1) break; sb.AppendLine(raw.Substring(3).Trim()); continue; }
                        if (n != 1) continue;
                        var l = raw.Replace("**", "");
                        if (l.StartsWith("- ")) l = "· " + l.Substring(2);
                        else if (l.StartsWith("  ")) l = "  " + l.Trim();
                        sb.AppendLine(l);
                    }
                    var t = sb.ToString().Trim();
                    return t.Length == 0 ? null : t;
                }
            }
            catch (Exception e) { Log.Write("changelog: " + e.Message); return null; }
        }

        StackPanel PageAbout()
        {
            var p = new StackPanel();
            p.Children.Add(K.PageTitle("关于"));
            var ver = AppUpdate.Current;
            p.Children.Add(K.Card("一维输入法 " + ver, "中文常新，自在表达。开源，注重隐私，基于 RIME。", K.Btn("检查更新", CheckAppUpdate, Ui.ControlAppearance.Primary), Ui.SymbolRegular.Info24));
            var notes = LatestNotes();
            if (notes != null)
            {
                var body = K.Text(notes, Tok.Body); body.LineHeight = 22;
                p.Children.Add(K.Block("更新内容", "这一版改了什么", body, Ui.SymbolRegular.DocumentBulletList24));
            }
            p.Children.Add(K.Card("自动检查更新", "每天检查一次新版本，有更新时在托盘提示，点一下就能升级（只访问 GitHub）",
                K.Toggle(S.AppAutoUpdate, v => { S.AppAutoUpdate = v; Save(); }), Ui.SymbolRegular.ArrowSync24));
            p.Children.Add(K.Card("打开用户文件夹", Paths.UserDir, K.Btn("打开", () => { Directory.CreateDirectory(Paths.UserDir); Dialogs.Open(Paths.UserDir); }), Ui.SymbolRegular.FolderOpen24));
            p.Children.Add(K.Card("生成维护报告", "手动生成 yiwei-report zip 放到桌面：常用字词、日志错误、性能数据（不含原文句子，不自动上传），可发给维护者做针对性改进", K.Btn("生成", () => MaintReport.ConfirmAndBuild(Toast)), Ui.SymbolRegular.DocumentArrowRight24));
            p.Children.Add(K.Card("编辑 YAML", "用记事本打开 default.custom.yaml（高级；一维生成的文件会被设置覆盖）", K.Btn("编辑", EditYaml), Ui.SymbolRegular.DocumentEdit24));
            p.Children.Add(K.Card("项目主页", "源代码、问题反馈与更新日志", K.Row(
                K.Btn("主页", () => Dialogs.Open("https://github.com/yiweishurufa/yiwei-ime")),
                K.Btn("反馈", () => Dialogs.Open("https://github.com/yiweishurufa/yiwei-ime/issues"))), Ui.SymbolRegular.Home24));

            p.Children.Add(K.Section("开源许可"));
            var lic = new StackPanel();
            foreach (var (name, license, note) in new[]
            {
                ("小狼毫 Weasel", "GPL-3.0", "Windows 输入法前端，一维输入法在其基础上修改"),
                ("librime", "BSD-3-Clause", "RIME 输入法引擎"),
                ("雾凇拼音 rime-ice", "GPL-3.0", "默认方案与词库"),
                ("万象语法模型 rime-wanxiang-data（© amzxyz）", "CC BY 4.0", "可选下载的语法模型 wanxiang-lts-zh-hans.gram，原样使用、未修改；许可 creativecommons.org/licenses/by/4.0"),
                ("THUOCL 清华大学开放中文词库（© 2018 THUNLP）", "MIT", "分类词库的地名、成语、诗词、历史名人、医学、法律、财经、IT、饮食、动物、汽车词表与词频"),
                ("chinese-poetry", "MIT", "诗词名句与诗句联想（唐诗三百首、宋词三百首、千家诗、诗经）"),
                ("chinese-xinhua（© 2018 PWXCOO）", "MIT", "分类词库的成语"),
                ("Administrative-divisions-of-China（modood）", "WTFPL", "分类词库的省、市、县行政区划"),
                ("OpenCC", "Apache-2.0", "简繁转换"),
                ("AIME 艾么输入法", "MIT · © 2026 ZOOL LLC", "产品设计、配色与科技词库的来源"),
                ("WPF-UI (lepoco/wpfui)", "MIT", "设置界面控件"),
                ("Fluent System Icons（© Microsoft）", "MIT", "界面线性图标（随 WPF-UI 提供）"),
                ("Costura.Fody", "MIT", "把依赖合并进单个程序文件"),
            })
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var l = K.Text(license, 12, true); DockPanel.SetDock(l, Dock.Right);
                row.Children.Add(l);
                var t = new StackPanel(); t.Children.Add(K.Text(name, 13, false, FontWeights.SemiBold)); t.Children.Add(K.Text(note, 12, true));
                row.Children.Add(t);
                lic.Children.Add(row);
            }
            var footer = K.Text("一维输入法整体以 GPL-3.0 发布。", 12, true); footer.Margin = new Thickness(0, 8, 0, 0);
            lic.Children.Add(footer);
            var lb = K.CardBorder(lic);
            lb.Tag = "开源许可\nlicenses GPL BSD Apache MIT 许可证";
            p.Children.Add(lb);
            return p;
        }

        void EditYaml()
        {
            try
            {
                var path = Paths.DefaultCustom;
                if (!File.Exists(path)) Rime.WriteDefaultCustom(S);
                Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"") { UseShellExecute = true });
                Toast("改完保存后，在托盘菜单里点「重新部署」");
            }
            catch (Exception e) { Dialogs.Error(e.Message); }
        }

        async void CheckAppUpdate()
        {
            Toast("正在检查更新…");
            await AppUpdate.CheckAsync(true);
        }
    }
}
