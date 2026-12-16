using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace PhoeCordLocal {
    sealed class Client {
        internal string Name, Root, Preference;
        internal Version Classic, Phoenix;
        internal readonly HashSet<string> Active = new HashSet<string>();
        internal bool Running { get { return Active.Count > 0; } }
        internal string Status { get {
            if (Running) return String.Join(" + ", Active.OrderBy(x => x));
            return Preference == "" ? "Closed" : "Closed   /   " + Preference + " selected";
        }}
        internal string Builds { get {
            return String.Join("     ", new [] {
                Classic == null ? "" : "Classic " + Classic,
                Phoenix == null ? "" : "Phoenix " + Phoenix
            }.Where(x => x != ""));
        }}
    }

    static class Discovery {
        static readonly Dictionary<string,string> Channels = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {"Discord","Stable"}, {"DiscordCanary","Canary"}, {"DiscordPTB","PTB"},
            {"DiscordDevelopment","Development"}, {"DiscordPhoenix","Phoenix standalone"}
        };
        static readonly Regex Build = new Regex(@"^(app|phoenix)-(\d+(?:\.\d+){1,3})$", RegexOptions.IgnoreCase);
        static readonly Regex Selection = new Regex(@"^\s*distribution\s*=\s*[""'](app|phoenix)[""']\s*(?:#.*)?$", RegexOptions.IgnoreCase);
        internal static IEnumerable<string> RunningPaths() {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) using(p) {
                try {
                    if (!Channels.ContainsKey(p.ProcessName)) continue;
                    string path = p.MainModule.FileName;
                    if (Path.IsPathRooted(path)) seen.Add(path);
                } catch (Exception) { /* A client may close while it is inspected. */ }
            }
            return seen;
        }
        static string Preference(string dir) {
            string file = Path.Combine(dir, "launcher_settings.toml");
            if (!File.Exists(file) || new FileInfo(file).Length > 65536) return "";
            foreach (string line in File.ReadLines(file)) {
                if (line.TrimStart().StartsWith("[")) break;
                Match m = Selection.Match(line);
                if (m.Success) return m.Groups[1].Value.ToLowerInvariant()=="app" ? "Classic" : "Phoenix";
            }
            return "";
        }
        internal static List<Client> Scan(string local, IEnumerable<string> running) {
            var clients = new Dictionary<string, Client>(StringComparer.OrdinalIgnoreCase);
            var live = new HashSet<string>(running, StringComparer.OrdinalIgnoreCase);
            foreach (var ch in Channels) {
                var root = Path.Combine(local, ch.Key);
                if (!Directory.Exists(root)) continue;
                var c = new Client { Name=ch.Value, Root=root, Preference="" };
                try {
                    c.Preference = Preference(root);
                    foreach (var dir in Directory.GetDirectories(root)) {
                        bool standalone = ch.Key=="DiscordPhoenix" && Path.GetFileName(dir)=="app";
                        var m = Build.Match(Path.GetFileName(dir));
                        Version v;
                        if (standalone) v = new Version(0,0);
                        else if (!m.Success || !Version.TryParse(m.Groups[2].Value,out v)) continue;
                        bool phoenix = standalone || m.Groups[1].Value.Equals("phoenix",StringComparison.OrdinalIgnoreCase);
                        var names = standalone ? Channels.Keys.ToArray() : new[]{ch.Key};
                        foreach (string name in names) {
                            var exe = Path.Combine(dir,name+".exe");
                            if (!File.Exists(exe)) continue;
                            if (standalone) {
                                Version actual;
                                if (Version.TryParse(FileVersionInfo.GetVersionInfo(exe).FileVersion,out actual)) v=actual;
                            }
                            if (phoenix && (c.Phoenix==null || v>c.Phoenix)) c.Phoenix=v;
                            if (!phoenix && (c.Classic==null || v>c.Classic)) c.Classic=v;
                            if (live.Remove(exe)) c.Active.Add(phoenix ? "Phoenix" : "Classic");
                        }
                    }
                } catch (IOException) {} catch (UnauthorizedAccessException) {}
                if (c.Classic!=null || c.Phoenix!=null) clients[root]=c;
            }
            foreach (string path in live) {
                string ch;
                if (!Channels.TryGetValue(Path.GetFileNameWithoutExtension(path),out ch)) continue;
                var dir = Path.GetDirectoryName(path);
                var m = Build.Match(Path.GetFileName(dir));
                var c = new Client {Name=ch+" (custom)",Root=dir,Preference=""};
                c.Active.Add(m.Success ? (m.Groups[1].Value.Equals("phoenix",StringComparison.OrdinalIgnoreCase) ? "Phoenix":"Classic") : "Unknown engine");
                clients[dir]=c;
            }
            return clients.Values.OrderByDescending(x=>x.Running).ThenByDescending(x=>x.Name=="Stable").ThenBy(x=>x.Name).ToList();
        }
    }

    sealed class Profile {
        internal readonly List<string> Matched = new List<string>();
        internal readonly List<string> Missing = new List<string>();
        internal string Error="", Payload;
        internal static readonly Dictionary<string,HashSet<string>> Names = Catalog();
        static Dictionary<string,HashSet<string>> Catalog() {
            var result=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("plugins.tsv"))) {
                string line;
                while ((line=r.ReadLine())!=null) {
                    string[] pair=line.Trim().Split('\t');
                    if (pair.Length>=2) result.Add(pair[0],new HashSet<string>(pair.Skip(2),StringComparer.Ordinal));
                }
            }
            return result;
        }
        static bool Internal(string n) {
            return n.EndsWith("API",StringComparison.Ordinal) || new[]{"Settings","SupportHelper","CrashHandler","ConcatenatedComponentExtractor"}.Contains(n);
        }
        static bool HasExclusions(Dictionary<string,object> plugin) {
            foreach (var name in new[]{"ignoreUsers","ignoreChannels","ignoreGuilds"}) {
                object value;
                if (!plugin.TryGetValue(name,out value) || value==null) continue;
                if (value is string && String.IsNullOrWhiteSpace((string)value)) continue;
                var list=value as System.Collections.ICollection;
                if (list==null || list.Count>0) return true;
            }
            return false;
        }
        static string Setting(string plugin,string key) {
            if (plugin=="MessageLogger") {
                if(key=="logDeletes") return "keepDeleted";
                if(key=="logEdits") return "keepEdits";
                if(key=="logDeletedAttachments") return "keepAttachments";
            }
            return key;
        }
        internal static Profile Parse(string text) {
            var js=new JavaScriptSerializer { MaxJsonLength=4194304,RecursionLimit=48 };
            var root=js.DeserializeObject(text) as Dictionary<string,object>;
            if(root==null || !root.ContainsKey("plugins")) throw new InvalidDataException();
            var source=root["plugins"] as Dictionary<string,object>;
            if(source==null || source.Count==0) throw new InvalidDataException();
            var output=new SortedDictionary<string,object>(StringComparer.Ordinal);
            var p=new Profile();
            foreach (var field in source) {
                var plugin=field.Value as Dictionary<string,object>;
                object flag;
                if (plugin==null || !plugin.TryGetValue("enabled",out flag) || !(flag is bool)) continue;
                if (!Names.ContainsKey(field.Key)) {
                    if ((bool)flag && !Internal(field.Key) && Regex.IsMatch(field.Key,@"^[a-zA-Z0-9_-]{1,64}$")) p.Missing.Add(field.Key);
                    continue;
                }
                if ((bool)flag && field.Key=="MessageLogger" && HasExclusions(plugin)) {
                    p.Missing.Add("MessageLogger (private exclusions)"); flag=false;
                }
                if ((bool)flag) p.Matched.Add(field.Key);
                var copy=new SortedDictionary<string,object>(StringComparer.Ordinal);
                copy["enabled"]=flag;
                // Only simple preferences. No tokens, lists, free text, user IDs or account maps.
                if ((bool)flag) foreach(var kv in plugin) {
                    string key=Setting(field.Key,kv.Key);
                    if (!Names[field.Key].Contains(key)) continue;
                    var choice=kv.Value as string;
                    if (field.Key=="CallTimer" && key=="format" && (choice=="stopwatch" || choice=="human")) {
                        copy[key]=choice=="stopwatch" ? 0 : 1;
                        continue;
                    }
                    if (field.Key=="ServerListIndicators" && key=="mode") {
                        if(kv.Value is int && (int)kv.Value>=1 && (int)kv.Value<=3)
                            copy[key]=new[]{"","servers","friends","both"}[(int)kv.Value];
                        continue;
                    }
                    if (field.Key=="ViewIcons" && (key=="format" && new[]{"png","webp","jpg"}.Contains(choice)
                        || key=="imgSize" && new[]{"128","256","512","1024","2048","4096"}.Contains(choice))) {
                        copy[key]=choice;
                        continue;
                    }
                    if(kv.Value is bool) copy[key]=kv.Value;
                    if(kv.Value is int || kv.Value is decimal || kv.Value is double) {
                        double value=Convert.ToDouble(kv.Value);
                        if(value>=-10000 && value<=10000) copy[key]=kv.Value;
                    }
                    if(kv.Key=="deleteStyle" && new[]{"text","overlay"}.Contains(kv.Value as string)) copy[key]=kv.Value;
                }
                output.Add(field.Key,copy);
            }
            if(output.Count==0) throw new InvalidDataException();
            // A reset to defaults can remove an entry altogether.
            foreach(string name in Names.Keys) if(!output.ContainsKey(name)) output.Add(name,new {enabled=false});
            p.Matched.Sort(StringComparer.OrdinalIgnoreCase); p.Missing.Sort(StringComparer.OrdinalIgnoreCase);
            p.Payload=js.Serialize(new {plugins=output});
            return p;
        }
        internal static string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"PhoeCordLocal");
        internal static string Source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Vencord","settings","settings.json");
        internal static string Destination = Path.Combine(Data,"sync.json");
        internal static Profile Sync(string input, string output, bool write) {
            if (!File.Exists(input)) return new Profile { Error="Vencord settings not found. Previous profile kept." };
            try {
                if(new FileInfo(input).Length>4194304) throw new InvalidDataException();
                var profile=Parse(File.ReadAllText(input));
                if(Encoding.UTF8.GetByteCount(profile.Payload)>65536) throw new InvalidDataException();
                if(write && (!File.Exists(output) || File.ReadAllText(output)!=profile.Payload)) {
                    string dir=Path.GetDirectoryName(output);
                    Directory.CreateDirectory(dir);
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException();
                    string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
                    try {
                        File.WriteAllText(tmp,profile.Payload,new UTF8Encoding(false));
                        if(File.Exists(output)) File.Replace(tmp,output,null);
                        else File.Move(tmp,output);
                    } finally { if(File.Exists(tmp)) File.Delete(tmp); }
                }
                return profile;
            } catch(Exception) { return new Profile { Error="Could not sync. Previous profile kept. Retry after saving Vencord settings." }; }
        }
    }
}
