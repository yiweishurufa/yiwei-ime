using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Yiwei
{
    /// <summary>
    /// 用户词库体检（#10）：检查屏蔽词、个人纠错规则两个文本文件里的问题行——
    /// 重复、格式不对（纠错规则要「错码 正码」）、错码含非小写字母、错码等于正码、屏蔽词过长。只读，不改文件。
    /// </summary>
    static class DictHealth
    {
        public static List<string> Check(string blockedText, string correctionsText)
        {
            var issues = new List<string>();
            var seen = new HashSet<string>();
            int ln = 0;
            foreach (var raw in (blockedText ?? "").Split('\n'))
            {
                ln++;
                var s = raw.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                if (!seen.Add(s)) issues.Add("屏蔽词第 " + ln + " 行「" + s + "」重复");
                else if (s.Length > 20) issues.Add("屏蔽词第 " + ln + " 行过长（" + s.Length + " 字），可能是误粘贴");
            }
            seen.Clear(); ln = 0;
            foreach (var raw in (correctionsText ?? "").Split('\n'))
            {
                ln++;
                var s = raw.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                var p = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length != 2) { issues.Add("纠错规则第 " + ln + " 行格式不对，应为「错码 正码」"); continue; }
                if (p[0].Any(c => c < 'a' || c > 'z')) issues.Add("纠错规则第 " + ln + " 行：错码「" + p[0] + "」只能是小写字母");
                else if (p[0] == p[1]) issues.Add("纠错规则第 " + ln + " 行：错码和正码相同");
                else if (!seen.Add(p[0] + " " + p[1])) issues.Add("纠错规则第 " + ln + " 行「" + s + "」重复");
            }
            return issues;
        }

        /// <summary>「我的词条」体检：格式问题，以及同时出现在屏蔽词里的词（屏蔽会让它永远不出现）。</summary>
        public static List<string> CheckMine(IEnumerable<CustomWords.Entry> entries, string blockedText)
        {
            var issues = new List<string>();
            var errs = new List<string>();
            CustomWords.Parse(CustomWords.ToText(entries), errs);
            foreach (var e in errs) issues.Add("我的词条" + e);
            var blocked = new HashSet<string>((blockedText ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("#")));
            foreach (var w in entries.Select(x => x.Word).Distinct())
                if (blocked.Contains(w)) issues.Add("我的词条「" + w + "」同时在屏蔽词里，不会出现");
            // 同一个词、同一拼音写了多次：多余的一行没有作用
            foreach (var g in entries.GroupBy(x => x.Word + "\t" + x.Pinyin).Where(g => g.Count() > 1))
                issues.Add("我的词条「" + g.First().Word + "」拼音「" + g.First().Pinyin + "」重复了 " + g.Count() + " 次，留一行即可");
            // 拼音和自动注音不一致：可能打错（多音字、方言读音也会提示，仅供核对）
            foreach (var e in entries)
            {
                if (!AddWord.Cjk.IsMatch(e.Word)) continue;
                // 纯汉字词条的拼音音节数和字数对不上：多半漏打或多打了音节
                if (e.Word.All(c => c >= '\u4e00' && c <= '\u9fff') && e.Pinyin.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length != e.Word.Length)
                { issues.Add("我的词条「" + e.Word + "」有 " + e.Word.Length + " 个字，拼音「" + e.Pinyin + "」却不是 " + e.Word.Length + " 个音节，可能漏打或多打"); continue; }
                string g;
                try { g = AddWord.Guess(e.Word); } catch { continue; }
                if (g.Length > 0 && g != e.Pinyin && e.Pinyin.Split(' ').Length == e.Word.Length)
                    issues.Add("我的词条「" + e.Word + "」拼音「" + e.Pinyin + "」和自动注音「" + g + "」不同，可能打错（多音字可忽略）");
            }
            return issues;
        }

        /// <summary>一键清理：删掉屏蔽词、纠错规则、我的词条里的重复行和「错码=正码」的无效规则，先备份为 .bak。返回清理条数。</summary>
        public static int Clean()
        {
            int n = 0;
            n += CleanFile(Paths.BlockedFile, s => s);
            n += CleanFile(Paths.CorrectionsFile, s =>
            {
                var p = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 2 && p[0] == p[1]) return null;
                return p.Length == 2 ? p[0] + " " + p[1] : s;
            });
            n += CleanMine();
            return n;
        }

        /// <summary>「我的词条」里同词同拼音的重复行只留一条（留权重最大的），先备份为 .bak，需要时重新部署。</summary>
        static int CleanMine()
        {
            try
            {
                var all = CustomWords.Load();
                var kept = new List<CustomWords.Entry>(); var idx = new Dictionary<string, int>();
                foreach (var e in all)
                {
                    var k = e.Word + "\t" + e.Pinyin;
                    if (idx.TryGetValue(k, out var i)) { if (e.Weight > kept[i].Weight) kept[i].Weight = e.Weight; }
                    else { idx[k] = kept.Count; kept.Add(e); }
                }
                int removed = all.Count - kept.Count;
                if (removed == 0) return 0;
                File.Copy(CustomWords.FilePath, CustomWords.FilePath + ".bak", true);
                CustomWords.Save(kept);
                Rime.ApplySoon(100);
                return removed;
            }
            catch (Exception e) { Log.Write("DictHealth.CleanMine: " + e.Message); return 0; }
        }

        static int CleanFile(string path, Func<string, string> norm)
        {
            try
            {
                if (!File.Exists(path)) return 0;
                var lines = File.ReadAllText(path, Encoding.UTF8).Replace("\r", "").Split('\n');
                var seen = new HashSet<string>(); var keep = new List<string>(); int removed = 0;
                foreach (var raw in lines)
                {
                    var s = raw.Trim();
                    if (s.Length == 0 || s.StartsWith("#")) { keep.Add(raw); continue; }
                    var k = norm(s);
                    if (k == null || !seen.Add(k)) { removed++; continue; }
                    keep.Add(raw);
                }
                if (removed == 0) return 0;
                File.Copy(path, path + ".bak", true);
                File.WriteAllText(path, string.Join("\n", keep), new UTF8Encoding(false));
                return removed;
            }
            catch (Exception e) { Log.Write("DictHealth.Clean: " + e.Message); return 0; }
        }

        public static string Run()
        {
            string Read(string f) { try { return File.Exists(f) ? File.ReadAllText(f, Encoding.UTF8) : ""; } catch { return ""; } }
            var issues = Check(Read(Paths.BlockedFile), Read(Paths.CorrectionsFile));
            try { issues.AddRange(CheckMine(CustomWords.Load(), Read(Paths.BlockedFile))); } catch { }
            try
            {
                var build = Path.Combine(Paths.UserDir, "build");
                if (Directory.Exists(build))
                    foreach (var f in Directory.GetFiles(build, "*.bin"))
                        if (DeployTimes.IsBrokenBin(f))
                            issues.Add("编译词库 " + Path.GetFileName(f) + " 已损坏（空文件、被截断或格式不对，可能造成无候选框；助手下次启动也会自动清理）：删掉 build 文件夹里的它，再右键语言栏「重新部署」");
            }
            catch { }
            return issues.Count == 0 ? "屏蔽词、纠错规则、我的词条和编译词库没有发现问题 👍"
                : "发现 " + issues.Count + " 处问题：\n· " + string.Join("\n· ", issues.Take(30));
        }
    }
}
