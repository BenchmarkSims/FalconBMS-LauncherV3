#nullable disable
// Lists BMS installs: falcon_bms_locations.json first (rules: FALCLIB/AGENTS.md), then the legacy registry keys.
// Shared source: builds on .NET Framework 4.0+ and .NET 8; the BmsConfig and FalconBMS-LauncherV3 repos hold copies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Benchmarksims.Falcon
{
    public sealed class BmsInstall
    {
        public string Name;
        public string Path;
        public string UserRoot;  // holds Config\, Briefings\...
        public string CacheRoot; // holds Logs\, web_cache\
        public bool Listed;      // in a locations file (else legacy)

        /// <summary>Shipped config; same as ConfigDir for a legacy install.</summary>
        public string InstallConfigDir
        {
            get { return System.IO.Path.Combine(Path, "User", "Config"); }
        }

        /// <summary>
        /// The user's config files. Until the game's first new-mode start these are still the install's: the game
        /// then copies them, skipping any file a tool already created in the user root.
        /// </summary>
        public string ConfigDir
        {
            get
            {
                if (!Listed) return InstallConfigDir;
                string dir = System.IO.Path.Combine(UserRoot, "Config");
                try
                {
                    string state = System.IO.Path.Combine(dir, "state.ini");
                    if (File.Exists(state) && File.ReadAllText(state).Contains("migrated_from=")) return dir;
                }
                catch (IOException)
                {
                    return dir;
                }
                return InstallConfigDir;
            }
        }

        internal Version Version;
        public bool Internal;
        internal bool Active;
    }

    public static class BmsLocations
    {
        private const string RegistryRoot = @"Software\Benchmark Sims";

        // The first game version with user folders: an older one runs legacy whatever the locations file says.
        private static readonly Version FirstListedVersion = new Version(4, 40);

        /// <summary>All installs, best guess first. Never throws.</summary>
        public static List<BmsInstall> FindInstalls()
        {
            List<BmsInstall> result = FromLocationsFiles();
            foreach (BmsInstall legacy in FromRegistry())
            {
                if (Find(result, legacy.Path) == null) result.Add(legacy);
            }
            return result;
        }

        /// <summary>The install at this path; an unlisted path is treated as a legacy install.</summary>
        public static BmsInstall FromPath(string path)
        {
            return Find(FromLocationsFiles(), path) ?? Legacy(path, path);
        }

        private static BmsInstall Legacy(string name, string path)
        {
            BmsInstall install = new BmsInstall();
            install.Name = name;
            install.Path = path;
            install.UserRoot = path.TrimEnd('\\', '/') + @"\User";
            install.CacheRoot = install.UserRoot;
            return install;
        }

        private static BmsInstall Find(List<BmsInstall> installs, string path)
        {
            string wanted = Normalize(path);
            return installs.Find(i => string.Equals(Normalize(i.Path), wanted, StringComparison.OrdinalIgnoreCase));
        }

        private static string Normalize(string path)
        {
            try { return System.IO.Path.GetFullPath(path).TrimEnd('\\', '/'); }
            catch (Exception) { return path; }
        }

        private static List<BmsInstall> FromLocationsFiles()
        {
            List<BmsInstall> result = new List<BmsInstall>();
            string savedGames = SavedGames();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (savedGames.Length > 0 && local.Length > 0)
            {
                AddEdition(result, local, savedGames, "falcon_bms_internal", true);
                AddEdition(result, local, savedGames, "falcon_bms", false);
            }

            // The install holding this tool wins, then the newest version, internal before public, active first.
            string exe = Normalize(AppDomain.CurrentDomain.BaseDirectory) + @"\";
            Func<BmsInstall, bool> holdsTool = i => exe.StartsWith(Normalize(i.Path) + @"\", StringComparison.OrdinalIgnoreCase);
            result.Sort((a, b) =>
            {
                int c = holdsTool(b).CompareTo(holdsTool(a));
                if (c == 0) c = b.Version.CompareTo(a.Version);
                if (c == 0) c = b.Internal.CompareTo(a.Internal);
                if (c == 0) c = b.Active.CompareTo(a.Active);
                return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
            });
            return result;
        }

        private static void AddEdition(List<BmsInstall> result, string local, string savedGames, string edition, bool isInternal)
        {
            try
            {
                string root = System.IO.Path.Combine(local, "Benchmark_Sims", edition);
                string file = System.IO.Path.Combine(root, "falcon_bms_locations.json");
                if (!File.Exists(file)) return;

                IDictionary<string, object> versions = Child(Parse(File.ReadAllText(file)), "versions");
                if (versions == null) return;

                foreach (KeyValuePair<string, object> version in versions)
                {
                    // Other keys ("4.41-off") are switched off.
                    if (!Regex.IsMatch(version.Key, @"^[0-9]+\.[0-9]+$")) continue;
                    if (new Version(version.Key) < FirstListedVersion) continue;
                    IDictionary<string, object> entry = version.Value as IDictionary<string, object>;
                    IDictionary<string, object> installs = Child(entry, "installs");
                    if (installs == null) continue;

                    foreach (KeyValuePair<string, object> item in installs)
                    {
                        IDictionary<string, object> values = item.Value as IDictionary<string, object>;
                        string path = Text(values, "path");
                        if (path == null) continue;
                        path = Normalize(path);
                        if (!Directory.Exists(System.IO.Path.Combine(path, "Data"))) continue;

                        BmsInstall install = new BmsInstall();
                        install.Name = "Falcon BMS " + version.Key + (isInternal ? " (Internal)" : "") + " - " + item.Key;
                        install.Path = path;
                        install.Version = new Version(version.Key);
                        install.Internal = isInternal;
                        install.Listed = true;
                        install.Active = Text(entry, "active") == item.Key;

                        string userFolder = Text(values, "user_folder");
                        install.UserRoot = userFolder != null ? Normalize(userFolder) : System.IO.Path.Combine(savedGames, edition, version.Key);
                        // Same rule as UserFolders::ResolveCache.
                        install.CacheRoot = userFolder != null
                            ? install.UserRoot
                            : System.IO.Path.Combine(root, version.Key);
                        result.Add(install);
                    }
                }
            }
            catch (Exception)
            {
                // Unreadable or invalid file: treated as absent, like the game does.
            }
        }

        private static List<BmsInstall> FromRegistry()
        {
            List<BmsInstall> result = new List<BmsInstall>();
            try
            {
                using (RegistryKey hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (RegistryKey root = hive.OpenSubKey(RegistryRoot))
                {
                    if (root == null) return result;
                    string[] names = root.GetSubKeyNames();
                    Array.Sort(names);
                    Array.Reverse(names);
                    foreach (string name in names)
                    {
                        using (RegistryKey key = root.OpenSubKey(name))
                        {
                            string path = key == null ? null : key.GetValue("baseDir") as string;
                            if (!string.IsNullOrEmpty(path)) result.Add(Legacy(name, path.Trim()));
                        }
                    }
                }
            }
            catch (Exception)
            {
                // No access: no legacy installs.
            }
            return result;
        }

        private static IDictionary<string, object> Child(IDictionary<string, object> parent, string key)
        {
            object value;
            return parent != null && parent.TryGetValue(key, out value) ? value as IDictionary<string, object> : null;
        }

        private static string Text(IDictionary<string, object> parent, string key)
        {
            object value;
            string text = parent != null && parent.TryGetValue(key, out value) ? value as string : null;
            return string.IsNullOrEmpty(text) ? null : text;
        }

#if NET
        private static IDictionary<string, object> Parse(string json)
        {
            using (System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(json))
            {
                return Convert(doc.RootElement) as IDictionary<string, object>;
            }
        }

        private static object Convert(System.Text.Json.JsonElement element)
        {
            if (element.ValueKind == System.Text.Json.JsonValueKind.String) return element.GetString();
            if (element.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
            Dictionary<string, object> result = new Dictionary<string, object>();
            foreach (System.Text.Json.JsonProperty property in element.EnumerateObject()) result[property.Name] = Convert(property.Value);
            return result;
        }
#else
        private static IDictionary<string, object> Parse(string json)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
            using (System.Xml.XmlReader reader = System.Runtime.Serialization.Json.JsonReaderWriterFactory.CreateJsonReader(
                bytes, System.Xml.XmlDictionaryReaderQuotas.Max))
            {
                return Convert(System.Xml.Linq.XElement.Load(reader)) as IDictionary<string, object>;
            }
        }

        private static object Convert(System.Xml.Linq.XElement element)
        {
            string type = (string)element.Attribute("type");
            if (type == "string") return element.Value;
            if (type != "object") return null;
            Dictionary<string, object> result = new Dictionary<string, object>();
            foreach (System.Xml.Linq.XElement child in element.Elements())
            {
                // A key that is no XML name ("4.40") is in the "item" attribute.
                result[(string)child.Attribute("item") ?? child.Name.LocalName] = Convert(child);
            }
            return result;
        }
#endif

        private static string SavedGames()
        {
            IntPtr buffer = IntPtr.Zero;
            try
            {
                Guid id = new Guid("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4");
                return SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out buffer) == 0 ? Marshal.PtrToStringUni(buffer) : string.Empty;
            }
            finally
            {
                Marshal.FreeCoTaskMem(buffer);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
