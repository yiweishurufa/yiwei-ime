using System;
using System.Diagnostics;
using System.Text;
using Microsoft.Win32;

namespace Yiwei
{
    /// <summary>
    /// 游戏兼容（默认关）：部分游戏（CS2、Dota2 等）只给「名叫拼音输入法」的 TSF 配置显示候选列表。
    /// 开启后把一维输入法在系统里的显示名改成「拼音输入法」，关闭恢复原名。思路来自上游小狼毫 PR #2009（未合并，未在游戏里复测）。
    /// 写 HKLM 要管理员权限，所以经 UAC 弹窗用 PowerShell 执行；只改显示名（Description），不动 DLL。
    /// </summary>
    static class GameCompat
    {
        const string Key = @"SOFTWARE\Microsoft\CTF\TIP\{54C92C2A-5FE9-43A0-A9EC-D05B42C996D4}\LanguageProfile\0x00000804\{B7D08A98-C73D-4BBF-8938-F1164EC9AC7F}";
        public const string CompatName = "拼音输入法";
        const string DefaultName = "一维输入法";
        const string OriginalValue = "YiweiGameCompatOriginalName";

        /// <summary>当前显示名；读不到（没安装/没注册）返回 null。</summary>
        public static string CurrentName()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(Key))
                    return (k?.GetValue("Description") as string) is string s && s.Length > 0 ? s : null;
            }
            catch { return null; }
        }

        public static bool Enabled => CurrentName() == CompatName;

        // 用户想开启的记号：安装/更新重新注册会把显示名还原，设置页靠它提示「需再开一次」。
        static string WishFile => System.IO.Path.Combine(Paths.UserDir, "yiwei", "game_compat_wanted");
        public static bool Wanted { get { try { return System.IO.File.Exists(WishFile); } catch { return false; } } }
        static void SetWanted(bool on)
        {
            try
            {
                if (on) { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(WishFile)); System.IO.File.WriteAllText(WishFile, "1"); }
                else if (System.IO.File.Exists(WishFile)) System.IO.File.Delete(WishFile);
            }
            catch { }
        }

        /// <summary>状态文字，设置页用。</summary>
        public static string StatusText()
        {
            if (CurrentName() == null) return "未找到系统注册信息（装好并添加一维输入法后可用）";
            if (Enabled) return "已开启：系统里显示为「拼音输入法」";
            return Wanted ? "之前开启过，但更新/重装后显示名被还原了：再点一次下面的按钮即可恢复（需管理员权限）" : "未开启";
        }

        /// <summary>弹 UAC 后改显示名；成功返回 null，否则返回错误说明。</summary>
        public static string Set(bool enable)
        {
            var cur = CurrentName();
            if (cur == null) return "没找到一维输入法的系统注册信息，请先安装并在语言列表里添加一维输入法。";
            if ((cur == CompatName) == enable) return null;
            var k = "HKLM:\\" + Key;
            string script;
            if (enable)
                script = $"$k='{k}'; $o=(Get-ItemProperty -LiteralPath $k).Description; Set-ItemProperty -LiteralPath $k -Name '{OriginalValue}' -Value $o; Set-ItemProperty -LiteralPath $k -Name Description -Value '{CompatName}'";
            else
                script = $"$k='{k}'; $o=(Get-ItemProperty -LiteralPath $k).'{OriginalValue}'; if (-not $o -or $o -eq '{CompatName}') {{ $o='{DefaultName}' }}; Set-ItemProperty -LiteralPath $k -Name Description -Value $o";
            var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            try
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -WindowStyle Hidden -EncodedCommand " + enc)
                { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(20000);
                }
            }
            catch (System.ComponentModel.Win32Exception) { return "已取消（没有允许管理员权限）。"; }
            catch (Exception ex) { return "修改失败：" + ex.Message; }
            if ((CurrentName() == CompatName) != enable) return "修改没有生效，请重试。";
            SetWanted(enable);
            return null;
        }
    }
}
