// Adds / removes "Ravenfield VR" as an item of its own in the Steam library (a non-Steam shortcut that starts the launcher with
// -vr, listed in SteamVR's library too). The "Ravenfield VR" entry in Ravenfield's Play list (SteamPlayEntry) lives in Steam's
// app cache, which Steam replaces whenever it refreshes Ravenfield's app info from Valve, so it kept vanishing after Steam
// restarts (the user, 2026-12-02: "the button in steam is always disappearing"). Shortcuts are the account's own data in
// userdata\<account>\config\shortcuts.vdf, which Steam keeps. Binary KeyValues: 0x00 block, 0x01 string, 0x02 int32, 0x08 end.
// Written only while Steam is closed: Steam holds the file in memory and writes it back on exit.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RavenfieldVR.Setup
{
    internal static class SteamLibraryShortcut
    {
        public const string AppName = "Ravenfield VR";
        private const string LauncherFile = "RavenfieldVR-Launcher.exe";

        /// <summary>The shortcuts.vdf of every Steam account on this PC (made for an account that has a config folder but none yet).</summary>
        private static IEnumerable<string> Files()
        {
            string userdata = Path.Combine(Installer.SteamDir(), "userdata");
            if (!Directory.Exists(userdata))
            {
                yield break;
            }
            foreach (string account in Directory.GetDirectories(userdata))
            {
                string config = Path.Combine(account, "config");
                if (Directory.Exists(config) && File.Exists(Path.Combine(config, "localconfig.vdf")))
                {
                    yield return Path.Combine(config, "shortcuts.vdf");
                }
            }
        }

        /// <summary>Adds (or refreshes) the library item starting <paramref name="launcher"/> with -vr in every account.</summary>
        public static void Apply(string launcher, Action<string> log)
        {
            ApplyArt(log); // (the picture files: Steam reads them, it does not keep them, so they are written with it running too)
            if (SteamLaunchOption.SteamRunning())
            {
                // (Steam holds the file and writes it back when it exits: written now, the item was lost at Steam's next exit.)
                log(IsCurrent(launcher) ? "\"" + AppName + "\" is in the Steam library." : "Steam is running: \"" + AppName + "\" is added to the Steam library at the next install with Steam closed.");
                return;
            }
            int changed = 0;
            foreach (string file in Files())
            {
                try
                {
                    changed += ApplyToFile(file, launcher) ? 1 : 0;
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                {
                    log("Could not add \"Ravenfield VR\" to " + file + ": " + e.Message); // (the other accounts still get it; installer scout)
                }
            }
            ApplyArt(log); // (the id exists only once the item is in its file: the pictures are named by it, so they are written after the write)
            log(changed > 0 ? "Added \"Ravenfield VR\" to the Steam library (an item of its own, in SteamVR's library too: it stays when Steam restarts)."
                            : "\"Ravenfield VR\" is in the Steam library.");
        }

        /// <summary>Takes the library item out of every account.</summary>
        public static void Remove(Action<string> log)
        {
            RemoveArt(log);
            if (SteamLaunchOption.SteamRunning())
            {
                log("Steam is running: \"" + AppName + "\" stays in the Steam library (run the uninstall with Steam closed to take it out).");
                return;
            }
            int changed = 0;
            foreach (string file in Files())
            {
                try
                {
                    changed += RemoveFromFile(file) ? 1 : 0;
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                {
                    log("Could not take \"Ravenfield VR\" out of " + file + ": " + e.Message);
                }
            }
            if (changed > 0)
            {
                log("Took \"Ravenfield VR\" out of the Steam library.");
            }
        }

        /// <summary>The library item's pictures (setup resources) and the names Steam's grid folder gives them for a non-Steam item's id.</summary>
        private static readonly string[][] Art =
        {
            new[] { "hero.png", "{0}_hero.png" },     // the banner over the item's page
            new[] { "logo.png", "{0}_logo.png" },     // the name laid over the banner
            new[] { "portrait.png", "{0}p.png" },     // the library grid's tall capsule
            new[] { "capsule.png", "{0}.png" },       // the wide capsule (recent games, big picture)
        };

        /// <summary>
        /// The pictures written into every account's grid folder that has the item (Steam/userdata/&lt;id&gt;/config/grid, named by the
        /// item's id): its page showed a grey banner and no picture in the library. Kept as they are where already the same.
        /// </summary>
        public static void ApplyArt(Action<string> log)
        {
            int written = 0;
            foreach (string file in Files())
            {
                try
                {
                    uint? id = OurId(file);
                    if (id == null)
                    {
                        continue;
                    }
                    string grid = Path.Combine(Path.GetDirectoryName(file), "grid");
                    Directory.CreateDirectory(grid);
                    foreach (string[] a in Art)
                    {
                        byte[] data = Resource(a[0]);
                        if (data == null)
                        {
                            continue;
                        }
                        string target = Path.Combine(grid, string.Format(a[1], id.Value));
                        if (File.Exists(target) && new FileInfo(target).Length == data.Length && File.ReadAllBytes(target).SequenceEqual(data))
                        {
                            continue;
                        }
                        File.WriteAllBytes(target + ".rfvr-tmp", data);
                        if (File.Exists(target))
                        {
                            File.Delete(target);
                        }
                        File.Move(target + ".rfvr-tmp", target);
                        written++;
                    }
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                {
                    log("The \"" + AppName + "\" library pictures were not written for " + file + ": " + e.Message);
                }
            }
            if (written > 0)
            {
                log("The \"" + AppName + "\" library pictures written (banner, logo, capsules): Steam shows them after its next start.");
            }
        }

        /// <summary>The pictures taken out again with the item.</summary>
        public static void RemoveArt(Action<string> log)
        {
            foreach (string file in Files())
            {
                try
                {
                    uint? id = OurId(file);
                    if (id == null)
                    {
                        continue;
                    }
                    string grid = Path.Combine(Path.GetDirectoryName(file), "grid");
                    foreach (string[] a in Art)
                    {
                        string target = Path.Combine(grid, string.Format(a[1], id.Value));
                        if (File.Exists(target))
                        {
                            File.Delete(target);
                        }
                    }
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                {
                    log("The \"" + AppName + "\" library pictures were not taken out for " + file + ": " + e.Message);
                }
            }
        }

        /// <summary>The item's id in one account's shortcuts.vdf (as Steam names its pictures), or null where it has none.</summary>
        internal static uint? OurId(string file)
        {
            if (!File.Exists(file))
            {
                return null;
            }
            Node mine = Read(File.ReadAllBytes(file)).Child("shortcuts")?.Children.FirstOrDefault(IsOurs);
            Node id = mine?.Child("appid");
            return id != null ? unchecked((uint)id.Number) : (uint?)null;
        }

        private static byte[] Resource(string name)
        {
            using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("RavenfieldVR.Setup.art." + name))
            {
                if (s == null)
                {
                    return null;
                }
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        /// <summary>Whether every account has the item as Setup would write it (nothing to change: Steam need not close).</summary>
        public static bool IsCurrent(string launcher)
        {
            try
            {
                return Files().All(f => !ApplyToFile(f, launcher, dryRun: true));
            }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>One file: the item added or brought up to date. Returns whether the file changed (would change, dry run).</summary>
        internal static bool ApplyToFile(string file, string launcher, bool dryRun = false)
        {
            Node root = File.Exists(file) ? Read(File.ReadAllBytes(file)) : NewRoot();
            Node list = root.Child("shortcuts");
            if (list == null)
            {
                list = new Node { Name = "shortcuts", Children = new List<Node>() };
                root.Children.Add(list);
            }
            Node wanted = Entry(launcher, 0);
            Node mine = list.Children.FirstOrDefault(IsOurs);
            if (mine != null && mine.Child("appid") != null)
            {
                wanted.Child("appid").Number = mine.Child("appid").Number; // (compared as kept: the id is Steam's once made)
            }
            // (Two of ours, an older install's or one added by hand with -vr: the first kept and brought up to date, the others taken out;
            // only the first was looked at and both stayed in the library; shortcut scout.)
            bool doubled = list.Children.Count(IsOurs) > 1;
            if (mine != null && !doubled && SameAs(mine, wanted))
            {
                return false;
            }
            if (dryRun)
            {
                return true;
            }
            if (mine != null)
            {
                // Its play time and the user's own tags kept; the rest as the setup writes it.
                // (Its name too, where the user renamed it in Steam, and its id: a new id lost its art and category; installer scout.)
                foreach (string kept in new[] { "LastPlayTime", "tags", "AppName", "appid" })
                {
                    Node old = mine.Child(kept), fresh = wanted.Child(kept);
                    if (old != null && fresh != null)
                    {
                        wanted.Children[wanted.Children.IndexOf(fresh)] = old;
                    }
                }
                list.Children[list.Children.IndexOf(mine)] = wanted;
                list.Children.RemoveAll(n => !ReferenceEquals(n, wanted) && IsOurs(n));
            }
            else
            {
                list.Children.Add(wanted);
            }
            // Numbered again from 0, as Steam writes them (a gap, "0" and "2", gave the new one a key already taken; shortcut scout).
            for (int i = 0; i < list.Children.Count; i++)
            {
                list.Children[i].Name = i.ToString();
            }
            Write(file, root);
            return true;
        }

        /// <summary>One file: the item taken out, the others numbered again from 0. Returns whether the file changed.</summary>
        internal static bool RemoveFromFile(string file)
        {
            if (!File.Exists(file))
            {
                return false;
            }
            Node root = Read(File.ReadAllBytes(file));
            Node list = root.Child("shortcuts");
            if (list == null || list.Children.RemoveAll(IsOurs) == 0)
            {
                return false;
            }
            for (int i = 0; i < list.Children.Count; i++)
            {
                list.Children[i].Name = i.ToString();
            }
            Write(file, root);
            return true;
        }

        /// <summary>Whether any account has the item (an uninstall with nothing to take out need not close Steam). True when unsure.</summary>
        public static bool AnyPresent()
        {
            try
            {
                return Files().Any(IsPresent);
            }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
            {
                return true;
            }
        }

        /// <summary>Whether a shortcut is this one: named so and starting a Ravenfield VR launcher.</summary>
        internal static bool IsPresent(string file)
        {
            return File.Exists(file) && (Read(File.ReadAllBytes(file)).Child("shortcuts")?.Children.Any(IsOurs) ?? false);
        }

        private static bool IsOurs(Node n)
        {
            // Its launcher, named so or started with -vr (the user may rename it in Steam: matched by name alone, a renamed one was added again).
            return n.Children != null && (n.Child("Exe")?.Text ?? "").IndexOf(LauncherFile, StringComparison.OrdinalIgnoreCase) >= 0
                   && (n.Child("AppName")?.Text == AppName || (n.Child("LaunchOptions")?.Text ?? "").IndexOf("-vr", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool SameAs(Node a, Node b)
        {
            foreach (string key in new[] { "Exe", "StartDir", "icon", "LaunchOptions", "OpenVR", "IsHidden", "appid" })
            {
                Node x = a.Child(key), y = b.Child(key);
                if (x == null || y == null || !string.Equals(x.Text, y.Text, StringComparison.OrdinalIgnoreCase) || x.Number != y.Number)
                {
                    return false;
                }
            }
            return true;
        }

        private static Node Entry(string launcher, int index)
        {
            string exe = "\"" + launcher + "\"";
            string dir = "\"" + Path.GetDirectoryName(launcher) + Path.DirectorySeparatorChar + "\"";
            var e = new Node { Name = index.ToString(), Children = new List<Node>() };
            e.Children.Add(Int("appid", ShortcutId(exe, AppName)));
            e.Children.Add(Str("AppName", AppName));
            e.Children.Add(Str("Exe", exe));
            e.Children.Add(Str("StartDir", dir));
            e.Children.Add(Str("icon", launcher));
            e.Children.Add(Str("ShortcutPath", ""));
            e.Children.Add(Str("LaunchOptions", "-vr"));
            e.Children.Add(Int("IsHidden", 0));
            e.Children.Add(Int("AllowDesktopConfig", 1));
            e.Children.Add(Int("AllowOverlay", 1));
            e.Children.Add(Int("OpenVR", 1)); // (listed in SteamVR's own library: started from the headset)
            e.Children.Add(Int("Devkit", 0));
            e.Children.Add(Str("DevkitGameID", ""));
            e.Children.Add(Int("DevkitOverrideAppID", 0));
            e.Children.Add(Int("LastPlayTime", 0));
            e.Children.Add(Str("FlatpakAppID", ""));
            e.Children.Add(Str("sortas", ""));
            e.Children.Add(new Node { Name = "tags", Children = new List<Node>() });
            return e;
        }

        /// <summary>The id Steam gives a non-Steam shortcut: CRC-32 of its quoted exe and its name, top bit set.</summary>
        internal static int ShortcutId(string exe, string name)
        {
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in Encoding.UTF8.GetBytes(exe + name))
            {
                crc ^= b;
                for (int k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
                }
            }
            return unchecked((int)((~crc) | 0x80000000u));
        }

        // ---- binary KeyValues -------------------------------------------------------------------------------------

        internal sealed class Node
        {
            public string Name;
            public byte Type; // 0 block, 1 string, 2 int32, 7 uint64
            public string Text;
            public long Number;
            public List<Node> Children; // a block's
            public byte[] Raw; // a value of another type (float, pointer, colour, wide string, int64), kept as it was

            public Node Child(string name) => Children?.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static Node Str(string name, string value) => new Node { Name = name, Type = 1, Text = value };

        private static Node Int(string name, int value) => new Node { Name = name, Type = 2, Number = value };

        private static Node NewRoot() => new Node { Name = "", Children = new List<Node>() };

        internal static Node Read(byte[] data)
        {
            int at = 0;
            var root = NewRoot();
            ReadBlock(data, ref at, root, 0);
            return root;
        }

        private static void ReadBlock(byte[] data, ref int at, Node into, int depth)
        {
            if (depth > 64)
            {
                throw new InvalidDataException("shortcuts.vdf nests too deep.");
            }
            while (true)
            {
                if (at >= data.Length)
                {
                    if (depth == 0)
                    {
                        return; // (the top level may end with the file)
                    }
                    throw new InvalidDataException("shortcuts.vdf ends inside a block.");
                }
                byte type = data[at++];
                if (type == 8)
                {
                    return;
                }
                var n = new Node { Type = type, Name = CString(data, ref at) };
                switch (type)
                {
                    case 0:
                        n.Children = new List<Node>();
                        ReadBlock(data, ref at, n, depth + 1);
                        break;
                    case 1:
                        n.Text = CString(data, ref at);
                        break;
                    case 2:
                        Need(data, at, 4);
                        n.Number = BitConverter.ToInt32(data, at);
                        at += 4;
                        break;
                    case 7:
                        Need(data, at, 8);
                        n.Number = BitConverter.ToInt64(data, at);
                        at += 8;
                        break;
                    case 3: // float
                    case 4: // pointer
                    case 6: // colour
                        Need(data, at, 4);
                        n.Raw = new byte[4];
                        Array.Copy(data, at, n.Raw, 0, 4);
                        at += 4;
                        break;
                    case 10: // int64
                        Need(data, at, 8);
                        n.Raw = new byte[8];
                        Array.Copy(data, at, n.Raw, 0, 8);
                        at += 8;
                        break;
                    case 5: // wide string, two zero bytes at its end
                    {
                        int start = at;
                        while (true)
                        {
                            Need(data, at, 2);
                            bool end = data[at] == 0 && data[at + 1] == 0;
                            at += 2;
                            if (end)
                            {
                                break;
                            }
                        }
                        n.Raw = new byte[at - start];
                        Array.Copy(data, start, n.Raw, 0, n.Raw.Length);
                        break;
                    }
                    default:
                        throw new InvalidDataException("shortcuts.vdf has a value of type " + type + ", not known here; left as it is."); // (Steam's own types are all read)
                }
                into.Children.Add(n);
            }
        }

        private static void Need(byte[] data, int at, int count)
        {
            if (at + count > data.Length)
            {
                throw new InvalidDataException("shortcuts.vdf ends inside a value.");
            }
        }

        private static string CString(byte[] data, ref int at)
        {
            int end = Array.IndexOf(data, (byte)0, at);
            if (end < 0)
            {
                throw new InvalidDataException("shortcuts.vdf ends inside a name.");
            }
            string s = Encoding.UTF8.GetString(data, at, end - at);
            at = end + 1;
            return s;
        }

        internal static void WriteForTest(string file, Node root) => Write(file, root);

        private static void Write(string file, Node root)
        {
            var ms = new MemoryStream();
            foreach (Node n in root.Children)
            {
                WriteNode(ms, n);
            }
            ms.WriteByte(8);
            // Beside it and moved in, the old one kept as .bak once (Steam's own data: a cut write must not lose the user's shortcuts).
            string tmp = file + ".rfvr-tmp";
            File.WriteAllBytes(tmp, ms.ToArray());
            try
            {
                if (File.Exists(file))
                {
                    string bak = file + ".rfvr-bak";
                    if (!File.Exists(bak))
                    {
                        File.Copy(file, bak);
                    }
                    WithRetry(() => File.Replace(tmp, file, null));
                }
                else
                {
                    WithRetry(() => File.Move(tmp, file));
                }
            }
            finally
            {
                if (File.Exists(tmp))
                {
                    File.Delete(tmp); // (a failed replace left it beside Steam's file; shortcut scout)
                }
            }
        }

        /// <summary>
        /// A file a virus scanner (or anything) holds for a moment, as one just written is: tried again twice, 150 ms apart. It failed the
        /// offline suite once (the made shortcuts.vdf "used by another process"), and the setup then left a user's library without the item.
        /// </summary>
        private static void WithRetry(Action write)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    write();
                    return;
                }
                catch (IOException) when (attempt < 3)
                {
                    System.Threading.Thread.Sleep(150);
                }
            }
        }

        private static void WriteNode(Stream s, Node n)
        {
            s.WriteByte(n.Type);
            WriteCString(s, n.Name);
            switch (n.Type)
            {
                case 0:
                    foreach (Node c in n.Children)
                    {
                        WriteNode(s, c);
                    }
                    s.WriteByte(8);
                    break;
                case 1:
                    WriteCString(s, n.Text ?? "");
                    break;
                case 2:
                    s.Write(BitConverter.GetBytes((int)n.Number), 0, 4);
                    break;
                case 7:
                    s.Write(BitConverter.GetBytes(n.Number), 0, 8);
                    break;
                default:
                    if (n.Raw != null)
                    {
                        s.Write(n.Raw, 0, n.Raw.Length);
                    }
                    break;
            }
        }

        private static void WriteCString(Stream s, string text)
        {
            byte[] b = Encoding.UTF8.GetBytes(text);
            s.Write(b, 0, b.Length);
            s.WriteByte(0);
        }
    }
}
