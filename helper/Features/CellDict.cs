using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Yiwei
{
    /// <summary>读取搜狗细胞词库（.scel）：纯本机解析，输出「词 拼音」行，供「我的词条」导入。</summary>
    static class CellDict
    {
        /// <summary>按内容自动识别：搜狗 .scel、QQ 拼音 .qpyd 或百度 .bdict。</summary>
        public static List<string> ParseAny(byte[] d)
        {
            if (d.Length > 0x48 && d[0] == 0x40 && d[1] == 0x15) return Parse(d);
            if (d.Length > 0x350 && IsBdict(d)) return ParseBdict(d);
            return ParseQpyd(d);
        }

        static readonly string[] BdSm = { "c", "d", "b", "f", "g", "h", "ch", "j", "k", "l", "m", "n", "", "p", "q", "r", "s", "t", "sh", "zh", "w", "x", "y", "z" };
        static readonly string[] BdYm = { "uang", "iang", "iong", "ang", "eng", "ian", "iao", "ing", "ong", "uai", "uan", "ai", "an", "ao", "ei", "en", "er", "ua", "ie", "in", "iu", "ou", "ia", "ue", "ui", "un", "uo", "a", "e", "i", "o", "u", "v" };

        /// <summary>百度分类词库头部在 0x70 记词条数；QQ .qpyd 在同位置不会是合理的词条数与 0x44 处词条数同时成立，这里靠 qpyd 的 zlib 头区分。</summary>
        static bool IsBdict(byte[] d)
        {
            uint zip = BitConverter.ToUInt32(d, 0x38);
            if (zip >= 0x48 && zip + 2 <= d.Length && d[zip] == 0x78) return false;
            uint n = BitConverter.ToUInt32(d, 0x70);
            return n > 0 && n < 5000000;
        }

        /// <summary>读取百度分类词库（.bdict）：0x350 起是词条，每条 拼音数、词频、声母/韵母索引对、UTF-16LE 词；只取纯中文多字词。</summary>
        public static List<string> ParseBdict(byte[] d)
        {
            var res = new List<string>();
            var seen = new HashSet<string>();
            if (d.Length < 0x354) throw new InvalidDataException("不是百度分类词库（.bdict）");
            int p = 0x350;
            while (d.Length - p > 4)
            {
                int pl = BitConverter.ToUInt16(d, p); p += 4;
                if (p + 2 > d.Length) break;
                int t0 = d[p], t1 = d[p + 1]; p += 2;
                if (t0 == 0 && t1 == 0)
                {   // 编码与词不等长，全按 UTF-16LE：外来写法，跳过
                    if (p + 2 > d.Length) break;
                    int wl = BitConverter.ToUInt16(d, p); p += 2;
                    p += pl * 2 + wl * 2;
                    continue;
                }
                if (t0 >= BdSm.Length && t0 != 0xff) { p += pl - 2; continue; } // 纯英文词
                p -= 2;
                if (p + pl * 4 > d.Length) break;
                var parts = new List<string>(); bool ok = true;
                for (int i = 0; i < pl; i++)
                {
                    int a = d[p], b = d[p + 1]; p += 2;
                    if (a >= BdSm.Length || b >= BdYm.Length) { ok = false; continue; }
                    parts.Add(BdSm[a] + BdYm[b]);
                }
                var w = Encoding.Unicode.GetString(d, p, pl * 2); p += pl * 2;
                if (ok && w.Length >= 2 && w.Length == parts.Count)
                {
                    var line = w + " " + string.Join(" ", parts);
                    if (seen.Add(line)) res.Add(line);
                }
            }
            if (res.Count == 0 && d.Length > 0x354 && BitConverter.ToUInt32(d, 0x70) == 0) throw new InvalidDataException("不是百度分类词库（.bdict）");
            return res;
        }

        /// <summary>读取 QQ 拼音词库（.qpyd，v6 以下）：0x38 处是 zlib 数据偏移，0x44 是词条数；解压后每 10 字节一条索引。</summary>
        public static List<string> ParseQpyd(byte[] d)
        {
            var res = new List<string>();
            if (d.Length < 0x60) throw new InvalidDataException("不是 QQ 拼音词库（.qpyd）");
            int zip = (int)BitConverter.ToUInt32(d, 0x38), count = (int)BitConverter.ToUInt32(d, 0x44);
            if (zip < 0x48 || zip + 2 > d.Length || count < 0 || count > 5000000) throw new InvalidDataException("不是 QQ 拼音词库（.qpyd）");
            byte[] u;
            try
            {
                using (var ms = new MemoryStream(d, zip + 2, d.Length - zip - 2))
                using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress))
                using (var o = new MemoryStream()) { z.CopyTo(o); u = o.ToArray(); }
            }
            catch (InvalidDataException) { throw new InvalidDataException("不是 QQ 拼音词库（.qpyd）"); }
            var seen = new HashSet<string>();
            for (int i = 0; i < count && 10 * i + 10 <= u.Length; i++)
            {
                int pl = u[10 * i], wl = u[10 * i + 1], idx = (int)BitConverter.ToUInt32(u, 10 * i + 6);
                if (idx < 0 || idx + pl + wl > u.Length || wl % 2 != 0) continue;
                var code = Encoding.ASCII.GetString(u, idx, pl);
                var w = Encoding.Unicode.GetString(u, idx + pl, wl);
                var parts = code.Split('\'');
                if (w.Length < 2 || parts.Length != w.Length || parts.Any(x => x.Length == 0 || !x.All(c => c >= 'a' && c <= 'z'))) continue;
                var line = w + " " + string.Join(" ", parts);
                if (seen.Add(line)) res.Add(line);
            }
            return res;
        }

        public static List<string> Parse(byte[] d)
        {
            var res = new List<string>();
            var seen = new HashSet<string>();
            if (d.Length < 0x2700 || d[0] != 0x40 || d[1] != 0x15) throw new InvalidDataException("不是搜狗细胞词库（.scel）");
            var py = new Dictionary<int, string>();
            int p = 0x1540 + 4;
            while (p + 4 <= 0x2628)
            {
                int idx = BitConverter.ToUInt16(d, p), len = BitConverter.ToUInt16(d, p + 2);
                p += 4;
                if (len <= 0 || p + len > d.Length) break;
                py[idx] = Encoding.Unicode.GetString(d, p, len);
                p += len;
            }
            p = 0x2628;
            while (p + 4 <= d.Length)
            {
                int same = BitConverter.ToUInt16(d, p), pyLen = BitConverter.ToUInt16(d, p + 2);
                p += 4;
                if (pyLen <= 0 || p + pyLen > d.Length) break;
                var parts = new List<string>();
                bool ok = true;
                for (int i = 0; i + 1 < pyLen; i += 2)
                {
                    if (py.TryGetValue(BitConverter.ToUInt16(d, p + i), out var s)) parts.Add(s); else ok = false;
                }
                p += pyLen;
                for (int k = 0; k < same; k++)
                {
                    if (p + 2 > d.Length) return res;
                    int wl = BitConverter.ToUInt16(d, p); p += 2;
                    if (p + wl > d.Length) return res;
                    var w = Encoding.Unicode.GetString(d, p, wl); p += wl;
                    if (p + 2 > d.Length) return res;
                    int el = BitConverter.ToUInt16(d, p); p += 2 + el;
                    if (ok && w.Length >= 2 && w.Length == parts.Count) { var line = w + " " + string.Join(" ", parts); if (seen.Add(line)) res.Add(line); }
                }
            }
            return res;
        }
    }
}
