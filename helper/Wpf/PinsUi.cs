using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Ui = Wpf.Ui.Controls;

namespace Yiwei
{
    /// <summary>「词库」页：置顶与隐藏的候选（yiwei_pin.lua 写 yiwei/pins.tsv；这里改完写 pins.reload 让输入法重读）。</summary>
    sealed partial class SettingsWindow
    {
        static string PinsFile => Path.Combine(Paths.YiweiDir, "pins.tsv");

        void AddPinsCard(StackPanel p)
        {
            var list = new StackPanel();
            void Fill()
            {
                list.Children.Clear();
                var rows = File.Exists(PinsFile) ? File.ReadAllLines(PinsFile, Encoding.UTF8).Where(l => l.Length > 4).ToList() : new List<string>();
                if (rows.Count == 0) { list.Children.Add(K.Text("还没有。打字时选中候选按 Ctrl+T 置顶，按 Ctrl+Delete 隐藏。", 12, true)); return; }
                foreach (var row in rows.OrderBy(r => r.Split('\t')[1]))
                {
                    var parts = row.Split('\t');
                    if (parts.Length < 3) continue;
                    var line = row;
                    var dp = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                    var del = new Ui.Button { Content = "撤销", Appearance = Ui.ControlAppearance.Transparent, Padding = new Thickness(8, 2, 8, 2) };
                    del.Click += (s, e) =>
                    {
                        var keep = File.ReadAllLines(PinsFile, Encoding.UTF8).Where(l => l != line).ToArray();
                        File.WriteAllLines(PinsFile, keep, new UTF8Encoding(false));
                        File.WriteAllText(Path.Combine(Paths.YiweiDir, "pins.reload"), "1");
                        Fill();
                    };
                    DockPanel.SetDock(del, Dock.Right);
                    dp.Children.Add(del);
                    dp.Children.Add(new TextBlock { Text = (parts[0] == "P" ? "📌 置顶　" : "🚫 隐藏　") + parts[1] + "　→　" + parts[2], VerticalAlignment = VerticalAlignment.Center });
                    list.Children.Add(dp);
                }
            }
            Fill();
            void Save(IEnumerable<string> lines)
            {
                Directory.CreateDirectory(Paths.YiweiDir);
                File.WriteAllLines(PinsFile, lines.ToArray(), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(Paths.YiweiDir, "pins.reload"), "1");
                Fill();
            }
            // 手动添加：不用等打字时才想起按 Ctrl+T；同一个拼音只留一个置顶（和 Ctrl+T 一致）
            var codeBox = new TextBox { Width = 140, Margin = new Thickness(0, 0, 8, 0) };
            var wordBox = new TextBox { Width = 140, Margin = new Thickness(0, 0, 8, 0) };
            AutomationProperties.SetName(codeBox, "拼音"); AutomationProperties.SetName(wordBox, "要置顶的词");
            var addBtn = new Ui.Button { Content = "置顶", Appearance = Ui.ControlAppearance.Secondary, Margin = new Thickness(0, 0, 8, 0) };
            var clearBtn = new Ui.Button { Content = "全部撤销", Appearance = Ui.ControlAppearance.Transparent };
            addBtn.Click += (s, e) =>
            {
                var code = (codeBox.Text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
                var word = (wordBox.Text ?? "").Trim();
                if (code.Length == 0 || word.Length == 0 || word.Contains("\t") || !System.Text.RegularExpressions.Regex.IsMatch(code, "^[a-z']+$"))
                { Dialogs.Info("拼音只能是小写字母（可含 '），词不能为空。"); return; }
                var rows = File.Exists(PinsFile) ? File.ReadAllLines(PinsFile, Encoding.UTF8).Where(l => l.Length > 4 && !l.StartsWith("P\t" + code + "\t")).ToList() : new List<string>();
                rows.Add("P\t" + code + "\t" + word);
                Save(rows); codeBox.Text = ""; wordBox.Text = "";
            };
            clearBtn.Click += (s, e) =>
            {
                if (!File.Exists(PinsFile) || new FileInfo(PinsFile).Length == 0) return;
                if (Dialogs.Confirm("撤销全部置顶与隐藏？隐藏过的词会重新出现（从词库删掉的词不会恢复）。")) Save(new string[0]);
            };
            var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            addRow.Children.Add(K.Text("手动置顶　拼音", 12, true)); addRow.Children.Add(new FrameworkElement { Width = 6 });
            addRow.Children.Add(codeBox); addRow.Children.Add(K.Text("词", 12, true)); addRow.Children.Add(new FrameworkElement { Width = 6 });
            addRow.Children.Add(wordBox); addRow.Children.Add(addBtn); addRow.Children.Add(clearBtn);
            var body = new StackPanel();
            body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            body.Children.Add(addRow);
            p.Children.Add(K.Block("置顶与隐藏的候选", "打字时：Ctrl+T 把高亮的候选钉在第一位（再按取消），Ctrl+Delete 让它不再出现（学来的词同时从词库删除）；也可以在下面直接添加或全部撤销",
                body, Ui.SymbolRegular.Pin24));
        }
    }
}
