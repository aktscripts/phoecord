using System;
using System.IO;
using System.Linq;

namespace PhoeCordLocal {
    static class Tests {
        static void Check(bool condition,string message) {
            if(!condition) throw new InvalidOperationException(message);
            Console.WriteLine("PASS "+message);
        }
        static string Stub(string root,string ch,string dir) {
            var path=Directory.CreateDirectory(Path.Combine(root,ch,dir)).FullName;
            var file=Path.Combine(path,ch+".exe");
            File.WriteAllText(file,"");
            return file;
        }
        internal static int Run() {
            string root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"PhoeCordTest-"+Guid.NewGuid().ToString("N"))).FullName;
            try {
                string old=Stub(root,"Discord","app-1.0.9");
                Stub(root,"Discord","app-1.0.10");
                string phoenix=Stub(root,"Discord","phoenix-2.0.1");
                string canary=Stub(root,"DiscordCanary","phoenix-2.1.0");
                Stub(root,"DiscordPTB","app-1.0.2");
                File.WriteAllText(Path.Combine(root,"Discord","launcher_settings.toml"),"distribution = \"phoenix\"");
                var clients=Discovery.Scan(root,new[]{old,old,canary});
                Check(clients.Count==3 && clients[0].Status=="Classic" && clients[0].Classic.Build==10,"live process wins over launcher, duplicates and old versions");
                Check(clients[1].Status=="Phoenix" && !clients[2].Running,"simultaneous channels");
                Check(Discovery.Scan(root,new[]{old,phoenix})[0].Status=="Classic + Phoenix","both engines active");
                Check(Discovery.Scan(root,new string[0])[0].Status=="Closed   /   Phoenix selected","installed does not mean active");
                Check(Discovery.Scan(root,new[]{Path.Combine(root,"misc","Discord.exe")})[0].Status=="Unknown engine","ambiguous client");
                string source=Path.Combine(root,"source.json"),dest=Path.Combine(root,"sync.json");
                const string input=@"{""plugins"":{""MessageLogger"":{""enabled"":true,""deleteStyle"":""text"",""logDeletes"":false,""count"":42,""apiKey"":3,""ignoreUsers"":[],""note"":""private"",""id"":123456},""TestAPI"":{""enabled"":true},""Missing"":{""enabled"":true}}}";
                var choices=Profile.Parse(@"{""plugins"":{""CallTimer"":{""enabled"":true,""format"":""human""},""ServerListIndicators"":{""enabled"":true,""mode"":3},""ViewIcons"":{""enabled"":true,""format"":""webp"",""imgSize"":""512""}}}").Payload;
                Check(choices.Contains(@"""format"":1") && choices.Contains(@"""mode"":""both""") && choices.Contains(@"""imgSize"":""512""") && choices.Contains(@"""format"":""webp"""),"Vencord enum conversions");
                File.WriteAllText(source,input);
                var p=Profile.Sync(source,dest,true);
                Check(p.Matched.Single()=="MessageLogger" && p.Missing.Single()=="Missing","only user plugins counted");
                Check(File.ReadAllText(dest).Contains(@"""MessageLogger"":{""deleteStyle"":""text"",""enabled"":true,""keepDeleted"":false}"),"bounded settings only");
                Check(Profile.Parse(input.Replace("[]","[123]")).Matched.Count==0,"logger blocked when private exclusions cannot follow");
                File.WriteAllText(source,input.Replace("true","false"));
                p=Profile.Sync(source,dest,true);
                Check(p.Error=="" && File.ReadAllText(dest).Contains(@"""MessageLogger"":{""enabled"":false}"),"disable propagates");
                Check(Profile.Parse(@"{""plugins"":{""NoTrack"":{""enabled"":true}}}").Payload.Contains(@"""MessageLogger"":{""enabled"":false}"),"removed setting clears previous activation");
                File.WriteAllText(source,"{");
                Check(Profile.Sync(source,dest,true).Error!="" && File.ReadAllText(dest)==p.Payload,"last valid profile survives invalid input");
                return 0;
            } catch(Exception ex) { Console.Error.WriteLine(ex);return 1; }
            finally { Directory.Delete(root,true); }
        }
    }
}
