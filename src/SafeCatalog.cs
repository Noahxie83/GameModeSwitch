using System;
using System.Collections.Generic;

namespace GameModeSwitchApp
{
    internal static class SafeCatalog
    {
        public static string CanonicalKey(string key)
        {
            return string.Equals(key, "preset:parsec-ui", StringComparison.OrdinalIgnoreCase) ? "preset:parsec" : key;
        }

        public static List<AppEntry> Presets()
        {
            List<AppEntry> list = new List<AppEntry>();
            // Legitimate remote desktop clients
            list.Add(MakePreset("preset:todesk", "ToDesk", "remote", "ToDesk"));
            list.Add(MakePreset("preset:sunlogin", "向日葵 (Sunlogin)", "remote", "SunloginClient"));
            list.Add(MakePreset("preset:teamviewer", "TeamViewer", "remote", "TeamViewer"));
            list.Add(MakePreset("preset:anydesk", "AnyDesk", "remote", "AnyDesk"));
            list.Add(MakePreset("preset:rustdesk", "RustDesk", "remote", "rustdesk"));
            list.Add(MakePreset("preset:parsec", "Parsec", "remote", "parsecd", "parsec"));
            list.Add(MakePreset("preset:raylink", "RayLink", "remote", "RayLink"));
            list.Add(MakePreset("preset:gameviewer", "UU远程 (GameViewer)", "remote", "GameViewer"));
            list.Add(MakePreset("preset:vncviewer", "VNC Viewer", "remote", "vncviewer"));
            list.Add(MakePreset("preset:nomachine", "NoMachine", "remote", "nxplayer"));
            list.Add(MakePreset("preset:splashtop", "Splashtop", "remote", "strwinclt"));
            list.Add(MakePreset("preset:sunshine", "Sunshine", "remote", "sunshine", "sunshine-gui"));
            list.Add(MakePreset("preset:deskflow", "Deskflow", "remote", "deskflow"));

            // Legitimate proxy / tunnel GUI clients
            list.Add(MakePreset("preset:clash-verge", "Clash Verge", "proxy", "clash-verge", "Clash Verge", "ClashVerge", "clash-verge-rev", "Clash Verge Rev"));
            list.Add(MakePreset("preset:clash-win", "Clash for Windows", "proxy", "Clash for Windows"));
            list.Add(MakePreset("preset:flclash", "FlClash", "proxy", "FlClash"));
            list.Add(MakePreset("preset:clash-nyanpasu", "Clash Nyanpasu", "proxy", "clash-nyanpasu"));
            list.Add(MakePreset("preset:clash-mi", "Clash Mi", "proxy", "clashmi"));
            list.Add(MakePreset("preset:mihomo-party", "Mihomo Party", "proxy", "Mihomo Party", "mihomo-party", "MihomoParty"));
            list.Add(MakePreset("preset:v2rayn", "v2rayN", "proxy", "v2rayN"));
            list.Add(MakePreset("preset:v2rayw", "v2rayW", "proxy", "v2rayW"));
            list.Add(MakePreset("preset:shadowsocks", "Shadowsocks", "proxy", "Shadowsocks"));
            list.Add(MakePreset("preset:shadowsocksr", "ShadowsocksR", "proxy", "ShadowsocksR"));
            list.Add(MakePreset("preset:nekobox", "NekoBox", "proxy", "nekobox"));
            list.Add(MakePreset("preset:nekoray", "NekoRay", "proxy", "nekoray"));
            list.Add(MakePreset("preset:karing", "Karing", "proxy", "karing"));
            list.Add(MakePreset("preset:hiddify", "Hiddify", "proxy", "Hiddify"));
            list.Add(MakePreset("preset:sing-box", "sing-box", "proxy", "sing-box"));
            list.Add(MakePreset("preset:qv2ray", "Qv2ray", "proxy", "qv2ray"));
            list.Add(MakePreset("preset:proxifier", "Proxifier", "proxy", "Proxifier"));
            list.Add(MakePreset("preset:netch", "Netch", "proxy", "Netch"));
            list.Add(MakePreset("preset:sstap", "SSTap", "proxy", "SSTap"));
            return list;
        }

        private static AppEntry MakePreset(string key, string name, string type, string processName, params string[] aliases)
        {
            AppEntry e = new AppEntry();
            e.key = key;
            e.name = name;
            e.type = type;
            e.processName = processName;
            e.aliases = aliases;
            e.exePathContains = "";
            e.isCustom = false;
            return e;
        }

        internal static bool Matches(AppEntry entry, string name)
        {
            if (string.Equals(entry.processName, name, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string alias in entry.aliases)
                if (string.Equals(alias, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static bool IsApproved(string name, string path, AutoConfig config)
        {
            foreach (AppEntry preset in Presets())
                if (Matches(preset, name)) return true;
            if (config != null)
                foreach (AppEntry entry in config.customApps)
                    if (Matches(entry, name) && string.Equals(entry.exePathContains, path, StringComparison.OrdinalIgnoreCase))
                        return true;
            return false;
        }

        public static bool AddCustom(AutoConfig config, CandidateApp chosen)
        {
            if (!ProcessScanner.IsAppPath(chosen.processName, chosen.executablePath)) return false;
            foreach (AppEntry preset in Presets())
                if (Matches(preset, chosen.processName)) return false;
            foreach (AppEntry entry in config.customApps)
                if (string.Equals(entry.exePathContains, chosen.executablePath, StringComparison.OrdinalIgnoreCase))
                    return false;

            AppEntry added = new AppEntry();
            added.key = "custom:" + chosen.processName.ToLowerInvariant() + ":" + chosen.executablePath.ToLowerInvariant();
            added.name = added.processName = chosen.processName;
            added.type = "custom";
            added.exePathContains = chosen.executablePath;
            added.isCustom = true;
            config.customApps.Add(added);
            config.SetExcluded(added.key, false);
            return true;
        }
    }
}
