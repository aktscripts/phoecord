using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading;
using System.ComponentModel;

namespace PhoeCordLocal {
    static class Login {
        internal static readonly string Shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"PhoeCord Local.lnk");
        internal static bool Enabled { get { return File.Exists(Shortcut); } }
        internal static void Change(bool on) {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link=shell.CreateShortcut(Shortcut);
            if(Enabled && !String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
                throw new IOException("Another app owns the sign-in shortcut.");
            if(!on) { if(Enabled) File.Delete(Shortcut); return; }
            link.TargetPath=Application.ExecutablePath;
            link.Arguments="--tray";
            link.WorkingDirectory=Application.StartupPath;
            link.Description="PhoeCord Local client and plugin monitor";
            link.Save();
        }
    }

    static class Entry {
        [STAThread] static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args.Contains("--test")) return Tests.Run();
            if(args.Contains("--preview")) {
                using(var win = new Dashboard(false)) win.Preview();
                return 0;
            }
            if(args.Contains("--scan")) {
                foreach(var c in Discovery.Scan(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Discovery.RunningPaths()))
                    Console.WriteLine(c.Name+"   "+c.Status+"   "+c.Builds);
                var p=Profile.Sync(Profile.Source,Profile.Destination,false);
                Console.WriteLine("Matched "+p.Matched.Count+"    Missing "+String.Join(", ",p.Missing)+"    "+p.Error);
                return p.Error==""?0:1;
            }
            bool first;
            using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PhoeCordLocalUI.1",out first)) {
                if(!first) { if(!args.Contains("--tray")) ready.Set(); return 0; }
                using(var win=new Dashboard(true)) {
                    var wait=ThreadPool.RegisterWaitForSingleObject(ready,delegate {
                        try { win.BeginInvoke(new Action(win.OpenWindow)); } catch(InvalidOperationException) {}
                    },null,Timeout.Infinite,false);
                    if(!args.Contains("--tray")) win.OpenWindow();
                    Application.Run();
                    wait.Unregister(null);
                }
            }
            return 0;
        }
    }

    sealed class Dashboard : Form {
        static Color Hex(string s) { return ColorTranslator.FromHtml("#"+s); }
        static Color bg=Hex("10131C"), panel=Hex("1B202F"), text=Hex("F5F6FD"), dim=Hex("AAB4CA"),
                     mint=Hex("67E4BA"), purple=Hex("ABA6FF"), warn=Hex("FFBE84");
        static Font Face(float pt,bool bold=false) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI",pt,FontStyle.Regular,GraphicsUnit.Point); }
        Label headline,foot,status; Button matching,missing,refresh;
        CheckBox login; ListBox list; Panel clientPanel;
        Profile profile=new Profile(); List<Client> clients=new List<Client>();
        NotifyIcon tray; ContextMenuStrip menu;
        System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        BackgroundWorker worker=new BackgroundWorker();
        bool showMissing,exit,loaded;
        string stamp="",lastClients="";
        const int W=744;
        Label Caption(string label,int left,int top,int width,int height,float size,Color fg,bool strong=false) {
            var l=new Label { Left=left,Top=top,Width=width,Height=height,ForeColor=fg,Font=Face(size,strong),Text=label,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true };
            Controls.Add(l); return l;
        }
        Button ActionButton(string label,int left,int top,int width,Action action) {
            var b=new Button {Left=left,Top=top,Width=width,Height=35,Text=label,BackColor=panel,ForeColor=text,FlatStyle=FlatStyle.Flat,Font=Face(10,true),Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=Hex("353956");
            b.Click+=delegate{action();};
            Controls.Add(b); return b;
        }
        internal Dashboard(bool live) {
            Text="PhoeCord Local"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize=new Size(W,656); BackColor=bg; ForeColor=text; Font=Face(10); DoubleBuffered=true;
            FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
            Caption("PhoeCord Local",28,16,360,46,21,text,true);
            headline=Caption("Looking for Discord…",30,62,525,26,10,dim);
            refresh=ActionButton("Sync now",585,29,130,RefreshData);
            refresh.ForeColor=mint;
            Caption("DISCORD CLIENTS",30,100,320,24,9,purple,true);
            clientPanel=new Panel {Left=29,Top=130,Width=686,Height=110,AutoScroll=true,BackColor=panel};
            Controls.Add(clientPanel);
            Caption("VENCORD PROFILE",30,259,230,24,9,purple,true);
            status=Caption("Reading plugin preferences…",30,282,688,26,10,dim);
            matching=ActionButton("Matched",29,322,162,delegate { showMissing=false; Fill(); });
            missing=ActionButton("Unavailable",196,322,174,delegate { showMissing=true; Fill(); });
            list=new ListBox {Left=29,Top=366,Width=686,Height=180,BackColor=panel,ForeColor=text,BorderStyle=BorderStyle.None,
                IntegralHeight=false,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=36,Font=Face(10,true),AccessibleName="Vencord plugins"};
            list.DrawItem+=DrawPlugin;
            Controls.Add(list);
            foot=Caption("Preferences apply on the next launch through the local fork. Detection alone does not load plugins.",30,552,690,35,9,dim);
            login=new CheckBox {Left=30,Top=598,Width=365,Height=33,Text="Start in the system tray at sign-in",Checked=Login.Enabled,Font=Face(10)};
            login.Click+=delegate {
                try {Login.Change(login.Checked);}
                catch(Exception) { MessageBox.Show("Windows could not change the sign-in shortcut.","PhoeCord Local"); }
                login.Checked=Login.Enabled;
            };
            Controls.Add(login);
            ActionButton("Hide to tray",577,597,138,Hide);
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if(!exit && e.CloseReason==CloseReason.UserClosing) {e.Cancel=true; Hide();}
                else {exit=true; Application.ExitThread();}
            };
            Resize+=delegate { if(WindowState==FormWindowState.Minimized) Hide(); };
            var handle=Handle;
            if(!live) return;
            menu=new ContextMenuStrip();
            menu.Items.Add("Open PhoeCord Local",null,delegate {OpenWindow();});
            menu.Items.Add("Sync now",null,delegate {RefreshData();});
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit",null,delegate {exit=true;Application.ExitThread();});
            tray=new NotifyIcon {Icon=Icon,Text="PhoeCord Local",Visible=true,ContextMenuStrip=menu};
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left) OpenWindow(); };
            worker.DoWork+=delegate(object sender,DoWorkEventArgs e) {
                string key="";
                var info=new FileInfo(Profile.Source);
                if(info.Exists) key=info.Length+"-"+info.LastWriteTimeUtc.Ticks;
                bool read=(bool)e.Argument || key!=stamp || !loaded || !File.Exists(Profile.Destination);
                var all=Discovery.Scan(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Discovery.RunningPaths());
                e.Result=new object[]{all,read?Profile.Sync(Profile.Source,Profile.Destination,true):null,key};
            };
            worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e) {
                if(exit||IsDisposed) return;
                refresh.Enabled=true;
                if(e.Error!=null) { headline.Text="Scan interrupted. Retrying automatically."; loaded=false;return; }
                object[] result=(object[])e.Result;
                if(result[1]!=null) {
                    profile=(Profile)result[1]; stamp=(string)result[2]; loaded=profile.Error=="";
                    Fill();
                }
                ShowClients((List<Client>)result[0]);
            };
            timer.Interval=6000;
            timer.Tick+=delegate {if(!worker.IsBusy)worker.RunWorkerAsync(false);};
            timer.Start(); RefreshData();
        }
        internal void OpenWindow() {
            login.Checked=Login.Enabled; Show(); WindowState=FormWindowState.Normal;Activate();
            if(!worker.IsBusy) RefreshData();
        }
        void RefreshData() {
            if(worker.IsBusy)return;
            refresh.Enabled=false;
            worker.RunWorkerAsync(true);
        }
        void ShowClients(List<Client> all) {
            clients=all;
            string key=String.Join(";",clients.Select(c=>c.Name+c.Status+c.Builds));
            var active=clients.Where(c=>c.Running).ToList();
            headline.Text=active.Count==0 ? "Watching for Discord   ·   No client running" :
                String.Join("    /    ",active.Select(c=>c.Name+" running "+c.Status));
            if(tray!=null) {
                string tip="PhoeCord Local  ·  "+headline.Text;
                tip=tip.Substring(0,Math.Min(tip.Length,63));
                if(tray.Text!=tip)tray.Text=tip;
            }
            if(lastClients==key && clientPanel.Controls.Count>0) return;
            lastClients=key;clientPanel.SuspendLayout();
            while(clientPanel.Controls.Count!=0)clientPanel.Controls[0].Dispose();
            if(clients.Count==0) clientPanel.Controls.Add(RowText("No supported Discord installation found yet.",16,0,630,dim,10));
            for(int i=0;i<clients.Count;i++) {
                var c=clients[i];int y=i*54;
                clientPanel.Controls.Add(RowText(c.Name,16,y,148,text,11));
                clientPanel.Controls.Add(RowText(c.Builds,165,y,309,dim,9));
                var indicator=RowText(c.Status,476,y,181,c.Running?mint:dim,10);
                indicator.TextAlign=ContentAlignment.MiddleRight;clientPanel.Controls.Add(indicator);
            }
            clientPanel.ResumeLayout();
        }
        static Label RowText(string name,int x,int y,int width,Color fg,float pt) {
            return new Label {Text=name,Left=x,Top=y,Width=width,Height=53,ForeColor=fg,Font=Face(pt,true),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
        }
        void Fill() {
            matching.Text="Matched   "+profile.Matched.Count;
            missing.Text="Unavailable   "+profile.Missing.Count;
            matching.BackColor=showMissing?panel:Hex("3F3876"); missing.BackColor=showMissing?Hex("3F3876"):panel;
            status.Text=profile.Error!=""?profile.Error:"Matched "+profile.Matched.Count+" of "+(profile.Matched.Count+profile.Missing.Count)+" enabled plugins   ·   Classic keeps using Vencord.";
            status.ForeColor=profile.Error!=""?warn:dim;
            list.BeginUpdate();list.Items.Clear();
            foreach(string n in showMissing?profile.Missing:profile.Matched)list.Items.Add(n);
            list.EndUpdate();
            foot.Text=showMissing?"These plugins cannot be synced. Your Vencord settings are unchanged.":"Phoenix plugins require the separate PhoeCord runtime. This app only syncs preferences.";
        }
        void DrawPlugin(object sender,DrawItemEventArgs e) {
            if(e.Index<0||e.Index>=list.Items.Count)return;
            using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?Hex("333756"):panel))e.Graphics.FillRectangle(brush,e.Bounds);
            var box=e.Bounds;box.Inflate(-16,0);
            TextRenderer.DrawText(e.Graphics,list.Items[e.Index].ToString(),list.Font,box,text,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics,showMissing?"No match":"In profile",Font,box,showMissing?warn:mint,TextFormatFlags.VerticalCenter|TextFormatFlags.Right);
        }
        internal void Preview() {
            Opacity=0; ShowInTaskbar=false; Show();
            profile=Profile.Sync(Profile.Source,Profile.Destination,false); Fill();
            ShowClients(Discovery.Scan(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Discovery.RunningPaths()));
            using(var img=new Bitmap(Width,Height)) { DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("preview.png"); }
        }
        protected override void Dispose(bool disposing) {
            if(disposing) { exit=true;timer.Dispose(); if(tray!=null){tray.Visible=false;tray.Dispose();} if(menu!=null)menu.Dispose(); worker.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
