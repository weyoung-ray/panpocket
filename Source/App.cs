using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Runtime.InteropServices;
[assembly:System.Reflection.AssemblyVersion("1.6.0.2")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:System.Reflection.AssemblyProduct("PanPocket")]
static class LogUI {
 public static bool Copy(){
  try{Clipboard.SetDataObject(Journal.Text(),true,5,80);return true;}
  catch(Exception e){Journal.Fault("clipboard",e);return false;}
 }
 public static void Inspect(Form owner){
  using(var f=new Form{Text="執行紀錄   /   僅保留本次開啟期間的最近 500 行",StartPosition=FormStartPosition.CenterParent,Font=owner.Font,Size=new Size(Math.Min(owner.Width,1250),Math.Min(owner.Height,780))}){
   var box=new TextBox{Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,WordWrap=false,ScrollBars=ScrollBars.Both,BackColor=Color.White,Text=Journal.Text()};
   var copy=new Button{Text="複製全部紀錄",Dock=DockStyle.Bottom,Height=owner.Font.Height*2+12};
   copy.Click+=(o,e)=>{if(Copy())copy.Text="已複製";else{box.SelectAll();box.Focus();copy.Text="請按 Ctrl + C";}};
   f.Controls.Add(box);f.Controls.Add(copy);f.Shown+=(o,e)=>{box.SelectionStart=box.TextLength;box.ScrollToCaret();};f.ShowDialog(owner);
  }
 }
}
class Login:Form {
 const string Home="https://pan.baidu.com/",Disk="https://pan.baidu.com/disk/main";
 readonly Panel host=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};
 readonly Label note=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Text="準備百度登入頁面…"};
 readonly Label loading=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.Teal,BackColor=Color.White,Text="正在啟動安全登入視窗…"};
 readonly System.Windows.Forms.Timer watchdog=new System.Windows.Forms.Timer{Interval=20000};
 Button ok,again,disk;
 WebView2 web;
 bool show,clear,finished;
 int generation;
 public string[] Result;
 public bool Cleared;
 public Login(Form owner,bool manual,bool logout){
  show=manual;clear=logout;
  Icon=owner.Icon;Text="PanPocket   /   百度網盤登入";Font=new Font("Microsoft JhengHei UI",10);
  AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;
  int h;using(var g=owner.CreateGraphics())h=(int)Math.Ceiling(Font.GetHeight(g));var bounds=Screen.FromControl(owner).WorkingArea;
  Size=new Size(Math.Min(bounds.Width-32,Math.Max(1050,h*66)),Math.Min(bounds.Height-36,Math.Max(740,h*46)));
  MinimumSize=new Size(Math.Min(Width,h*38+80),Math.Min(Height,h*14+110));
  var header=new TableLayoutPanel{Dock=DockStyle.Top,Height=h*4+22,RowCount=2,ColumnCount=4,Padding=new Padding(6),BackColor=Color.FromArgb(242,247,249)};
  for(int i=0;i<4;i++)header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
  header.RowStyles.Add(new RowStyle(SizeType.Percent,43));header.RowStyles.Add(new RowStyle(SizeType.Percent,57));
  header.Controls.Add(note,0,0);header.SetColumnSpan(note,4);
  Func<string,int,Button> btn=(label,col)=>{var b=new Button{Dock=DockStyle.Fill,Text=label,BackColor=Color.White,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};b.FlatAppearance.BorderColor=Color.LightGray;header.Controls.Add(b,col,1);return b;};
  again=btn("重新載入",0);disk=btn("網盤首頁",1);var copy=btn("複製紀錄",2);ok=btn("已登入，繼續",3);
  ok.ForeColor=Color.White;ok.BackColor=Color.Teal;ok.Enabled=false;disk.Enabled=false;
  host.Controls.Add(loading);Controls.Add(host);Controls.Add(header);
  copy.Click+=(o,e)=>{if(LogUI.Copy())note.Text="紀錄已複製，可直接貼到對話。";else LogUI.Inspect(this);};
  again.Click+=(o,e)=>{Journal.Event("login retry");show=true;Boot();};
  disk.Click+=(o,e)=>Navigate(Disk);
  ok.Click+=async(o,e)=>{int g=generation;ok.Enabled=false;
   try{var r=await Read();if(!Live(g))return;
    if(r!=null){Accept(r);return;}
    note.Text="尚未取得完整登入狀態。請登入後按「網盤首頁」，再按繼續。";
   }catch(Exception ex){Journal.Fault("login check",ex);if(Live(g))note.Text="驗證時發生錯誤，請重新載入。";}
   finally{if(Live(g))ok.Enabled=true;}
  };
  watchdog.Tick+=(o,e)=>{watchdog.Stop();Journal.Event("login timeout 20s");note.Text="載入超過 20 秒，可重新載入、切換網盤首頁，或複製紀錄。";again.Enabled=true;};
  Shown+=(o,e)=>BeginInvoke(new Action(Boot));
  FormClosing+=(o,e)=>{finished=true;watchdog.Stop();};
  FormClosed+=(o,e)=>watchdog.Dispose();
 }
 bool Live(int g){return g==generation&&!finished&&!IsDisposed&&!Disposing;}
 void Accept(string[] r){Result=r;Journal.Event("login session available");DialogResult=DialogResult.OK;}
 static bool Allowed(string s){
  Uri u;return Uri.TryCreate(s,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&(u.Host=="baidu.com"||u.Host.EndsWith(".baidu.com",StringComparison.OrdinalIgnoreCase));
 }
 static string SiteLabel(string s){
  Uri u;if(!Uri.TryCreate(s,UriKind.Absolute,out u))return "unknown";
  if(u.Host=="pan.baidu.com"&&(u.AbsolutePath.StartsWith("/buy")||u.AbsolutePath.StartsWith("/vip")||u.AbsolutePath.StartsWith("/membership")))return "membership";
  return u.Host=="pan.baidu.com"?"pan":u.Host=="passport.baidu.com"?"passport":Allowed(s)?"baidu":"other";
 }
 void Navigate(string url){
  try{note.Text="正在開啟百度網盤…";web.CoreWebView2.Navigate(url);}
  catch(Exception e){Journal.Fault("navigation",e);note.Text="無法開啟頁面，請重新載入。";}
 }
 async void Boot(){
  if(finished||IsDisposed)return;
  int g=++generation;
  try{
   watchdog.Stop();watchdog.Start();again.Enabled=ok.Enabled=disk.Enabled=false;
   note.Text=clear?"正在清除工具內的登入狀態…":"正在載入百度網盤…";
   if(web!=null){host.Controls.Remove(web);web.Dispose();}
   loading.Text="正在載入登入元件…";loading.Visible=true;
   var view=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Color.White,BackColor=Color.White};
   web=view;host.Controls.Add(view);loading.BringToFront();host.PerformLayout();
   Journal.Event("login visible="+Visible+" viewport="+view.Width+"x"+view.Height+" rendering=software");
   var options=new CoreWebView2EnvironmentOptions("--disable-gpu");
   var env=await CoreWebView2Environment.CreateAsync(null,Engine.Profile,options);
   if(!Live(g))return;
   Journal.Event("WebView2 "+Regex.Match(env.BrowserVersionString,@"^\d+(?:\.\d+){1,3}").Value);
   await view.EnsureCoreWebView2Async(env);
   if(!Live(g))return;
   var core=view.CoreWebView2;
   using(var dg=view.CreateGraphics()){
    double logical=view.Width*96.0/dg.DpiX;
    if(logical<1120)view.ZoomFactor=Math.Max(0.65,logical/1120);
   }
   core.Settings.IsPasswordAutosaveEnabled=false;core.Settings.IsGeneralAutofillEnabled=false;
   core.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Light;
   core.NavigationStarting+=(o,e)=>{
    if(!Live(g))return;
    if(e.Uri=="about:blank")return;
    if(!Allowed(e.Uri)){e.Cancel=true;Journal.Event("navigation blocked outside Baidu");return;}
    Journal.Event("navigation start "+SiteLabel(e.Uri));watchdog.Stop();watchdog.Start();
   };
   core.NavigationCompleted+=async(o,e)=>{
    if(!Live(g)||core.Source=="about:blank")return;
    Journal.Event("navigation "+SiteLabel(core.Source)+" HTTP="+e.HttpStatusCode+" status="+e.WebErrorStatus+" success="+e.IsSuccess);
    if(e.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled&&!e.IsSuccess)return;
    watchdog.Stop();
    if(!e.IsSuccess||e.HttpStatusCode>=400){note.Text="載入失敗 "+e.HttpStatusCode+" "+e.WebErrorStatus+"，請按「網盤首頁」或複製紀錄。";return;}
    note.Text=SiteLabel(core.Source)=="membership"?"這是會員方案頁，請按「網盤首頁」回到檔案頁。":"請在百度頁面登入，完成後按「已登入，繼續」。";
    try{
     await Task.Delay(2200);if(!Live(g))return;
     var empty=await core.ExecuteScriptAsync("!document.body || document.body.childElementCount===0 || document.documentElement.clientHeight===0");
     if(!Live(g))return;
     Journal.Event("page layout="+(empty=="true"?"empty":empty=="false"?"present":"unknown"));
     if(empty=="true")note.Text="頁面空白，請按「網盤首頁」或「重新載入」。";
    }catch(Exception ex){if(Live(g))Journal.Fault("layout check",ex);}
   };
   core.ProcessFailed+=(o,e)=>{if(!Live(g))return;Journal.Event("WebView2 process="+e.ProcessFailedKind);note.Text="網頁程序中斷，請按「重新載入」。";again.Enabled=true;};
   core.NewWindowRequested+=(o,e)=>{e.Handled=true;if(!Live(g))return;string url=e.Uri;if(SiteLabel(url)=="membership"){Journal.Event("membership popup skipped");return;}if(Allowed(url))BeginInvoke(new Action(()=>{if(Live(g))Navigate(url);}));};
   core.DownloadStarting+=(o,e)=>e.Cancel=true;
   if(clear){core.CookieManager.DeleteAllCookies();Cleared=true;Journal.Event("login cleared");DialogResult=DialogResult.OK;return;}
   if(!show){var saved=await Read();if(!Live(g))return;if(saved!=null){Accept(saved);return;}}
   loading.Visible=false;view.BringToFront();view.Visible=true;view.Focus();
   again.Enabled=ok.Enabled=disk.Enabled=true;Navigate(Home);
  }catch(Exception ex){
   if(!Live(g))return;
   Journal.Fault("WebView2 init",ex);watchdog.Stop();again.Enabled=true;
   loading.Visible=true;loading.BringToFront();loading.Text="登入元件無法啟動。請確認已安裝 Edge WebView2 Runtime。";
   note.Text="啟動失敗，請按「複製紀錄」取得錯誤碼。";
  }
 }
 public async Task<string[]> Read(){
  return await ReadProfile(web.CoreWebView2);
 }
 public static async Task<string[]> ReadProfile(CoreWebView2 core){
  var jar=await core.CookieManager.GetCookiesAsync("https://pan.baidu.com/");
  var bd=jar.FirstOrDefault(c=>c.Name=="BDUSS");
  Journal.Event("login check account="+(bd!=null)+" drive="+jar.Any(c=>c.Name=="STOKEN"&&c.Value.Length>0));
  if(bd==null||String.IsNullOrEmpty(bd.Value)||!jar.Any(c=>c.Name=="STOKEN"&&c.Value.Length>0))return null;
  return new[]{String.Join("; ",jar.Where(c=>new[]{"BDUSS","BDUSS_BFESS","STOKEN","BAIDUID","BAIDUID_BFESS","PANPSC","PANWEB","SBOXTKN","csrfToken"}.Contains(c.Name)).Select(c=>c.Name+"="+c.Value)),bd.Value};
 }
}
static class Program { public static readonly EventWaitHandle Wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PanPocketWake140");
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr context);
 [STAThread]static int Main(string[] args){
  bool check=args.Length==1 && args[0]=="--check-paths";
  bool first;
  using(var m=new Mutex(true,@"Local\PanPocketApp1",out first)){
   if(!first){if(!check)Wake.Set();return 2;}
   string phase="準備可攜資料夾";
   try{
    Engine.Prepare();
    Engine.Exe=Engine.Binary("BaiduPCS-Go.exe","06c945fc1a0f7d02ea0b6fc383e73916933480ff3fb9ddd24fe87141055418cc");
    phase="載入執行紀錄與路徑元件";
    StartupCheck();
    phase="檢查相依檔案";
    if(check){
     Engine.Binary("BaiduPCS-Go.exe","06c945fc1a0f7d02ea0b6fc383e73916933480ff3fb9ddd24fe87141055418cc");
     Engine.Binary("dwebp.exe","ee66951df0f868f0c41f49fcc2d0fc53072912b7357836317ca177cbae5eb343");
     Console.WriteLine("OK "+Engine.RunDir);Console.WriteLine(Engine.Recall());return 0;
    }
    phase="初始化 Windows 介面";ShowWindow();return 0;
   }catch(Exception e){
    if(check)Console.Error.WriteLine(e.Message);
    else{
     var cause=e.GetBaseException();
     string hint="請用 Ctrl+C 複製此視窗的診斷資訊。";
     if(cause is UnauthorizedAccessException)hint="目前資料夾無法寫入，請移至可寫入的私人資料夾。";
     else if(cause is TypeLoadException||cause is MissingMethodException)hint="執行階段無法解析程式元件。請用 Ctrl+C 複製此診斷資訊。";
     else if(cause is System.IO.FileNotFoundException||cause is DllNotFoundException)hint="找不到必要元件，請確認發行檔已完整解壓縮。";
     string details=(cause is TypeLoadException||cause is MissingMethodException)?cause.Message:
      cause is System.IO.FileNotFoundException&&cause.Message.StartsWith("缺少 ")?cause.Message:"";
     MessageBox.Show("無法啟動，階段為「"+phase+"」。\n"+hint+"\n\n"+cause.GetType().Name+
       "   0x"+cause.HResult.ToString("X8")+"\n"+details,"PanPocket 1.6.0 RC2");
    }
    return 1;
   }
  }
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static void StartupCheck(){
  Journal.Event("startup check");
  if(!Journal.Text().Contains("startup check")||Engine.EncodeDestination(Engine.Root).Length==0)
   throw new InvalidOperationException();
 }
 static void ShowWindow(){
  try{if(!SetProcessDpiAwarenessContext(new IntPtr(-4)))SetProcessDPIAware();}catch(EntryPointNotFoundException){SetProcessDPIAware();}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  CoreWebView2Environment.SetLoaderDllFolderPath(Engine.Root);
  Application.Run(new Pocket());
 }
}
class Pocket:Form{
 Store db;
 readonly List<Job> jobs=new List<Job>();
 Preferences prefs;
 readonly Dictionary<string,Stopper> running=new Dictionary<string,Stopper>();
 readonly WebView2 ui=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Color.White};
 readonly NotifyIcon tray=new NotifyIcon();
 string dest="",session="",account="尚未登入",catalogId="",catalogDir="";
 Entry[] catalog;
 readonly List<Job> resumeLater=new List<Job>();
 bool ready,closing,allowClose,checking;
 Stopper scanning;
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=850};
 int ticks;
 bool simplified;
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int LCMapStringEx(string name,uint flags,string src,int n,System.Text.StringBuilder dst,int len,IntPtr vers,IntPtr reserved,IntPtr handle);
 string Zh(string src){
  if(!simplified||String.IsNullOrEmpty(src))return src;
  var dst=new System.Text.StringBuilder(src.Length*2+1);
  int len=LCMapStringEx("zh-CN",0x02000000,src,src.Length,dst,dst.Capacity,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
  return len>0?dst.ToString():src;
 }
 public Pocket(){
  Text="PanPocket   ·   1.6.0 RC2";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  Font=new Font("Microsoft JhengHei UI",10);StartPosition=FormStartPosition.Manual;
  AutoScaleMode=AutoScaleMode.None;BackColor=Color.White;
  db=new Store(Path.Combine(Engine.Home,"tasks.sqlite"));
  db.Detach();places=new Places();
  prefs=db.Get<Preferences>("settings").FirstOrDefault()??new Preferences();prefs.Bound();simplified=prefs.language=="zh-Hans";

  dest=Engine.Recall();
  // Create the handle on the launch monitor so the DPI and working area agree.
  var bounds=Screen.FromPoint(Cursor.Position).WorkingArea;float dpi;
  Location=bounds.Location;
  using(var g=CreateGraphics())dpi=g.DpiX/96f;
  float ratio=prefs.dpi>0?dpi*96f/prefs.dpi:1f;
  MinimumSize=new Size(Math.Min(bounds.Width,(int)(720*dpi)),Math.Min(bounds.Height,(int)(480*dpi)));
  Size=new Size(Math.Min(bounds.Width-20,prefs.width>0?(int)(prefs.width*ratio):(int)(1140*dpi)),Math.Min(bounds.Height-30,prefs.height>0?(int)(prefs.height*ratio):(int)(770*dpi)));
  // CreateGraphics creates the handle before sizing. Center the final outer bounds once.
  Location=new Point(bounds.Left+(bounds.Width-Width)/2,bounds.Top+(bounds.Height-Height)/2);
  DpiChanged+=(o,e)=>{
   var a=Screen.FromRectangle(e.SuggestedRectangle).WorkingArea;
   MinimumSize=new Size(Math.Min(a.Width,720*e.DeviceDpiNew/96),Math.Min(a.Height,480*e.DeviceDpiNew/96));
   if(WindowState==FormWindowState.Normal)Bounds=Rectangle.Intersect(a,e.SuggestedRectangle);
   Journal.Event("dpi="+e.DeviceDpiNew);
  };
  Controls.Add(ui);
  tray.Icon=Icon;tray.Text="PanPocket";tray.MouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left)Reveal();};tray.BalloonTipClicked+=(o,e)=>Reveal();
  var menu=new ContextMenuStrip();menu.Items.Add("開啟 PanPocket",null,(o,e)=>Reveal());var pauseAll=menu.Items.Add("全部暫停",null,(o,e)=>ControlJobs(new Message{cmd="pause"}));
  var startAll=menu.Items.Add("全部繼續",null,(o,e)=>ControlJobs(new Message{cmd="start"}));
  menu.Opening+=(o,e)=>{pauseAll.Enabled=Enabled&&Auth()&&jobs.Any(j=>j.state=="active"||j.state=="queued");startAll.Enabled=Enabled&&Auth()&&jobs.Any(j=>j.state=="paused"||j.state=="error");};
  menu.Items.Add(new ToolStripSeparator());menu.Items.Add("結束 PanPocket",null,(o,e)=>{if(!closing){exitRequested=true;Close();}});tray.ContextMenuStrip=menu;
  Resize+=(o,e)=>{if(WindowState==FormWindowState.Minimized&&prefs.tray&&!closing){ToTray();}else if(Visible&&WindowState!=FormWindowState.Minimized)previous=WindowState;};
  FormClosing+=ClosingApp;
  FormClosed+=(o,e)=>{timer.Dispose();tray.Visible=false;tray.Dispose();menu.Dispose();db.Dispose();};
  timer.Tick+=(o,e)=>{try{
   ClipboardHint();
   if(!closing)tray.Text=running.Count==0?"PanPocket · 待命":"PanPocket · "+running.Count+" 筆下載中 · "+(jobs.Sum(j=>j.speed)/1000000.0).ToString("F2")+" MB/s";
   if(++ticks%5==0)foreach(var j in jobs.Where(v=>running.ContainsKey(v.uid)))Save(j);
   if(Program.Wake.WaitOne(0)&&!closing&&Enabled)Reveal();
   if(running.Count>0){TuneAll(false);ReportStats();Publish(true);}
   if(ticks%10==0)LocationInfo();
  }catch(Exception ex){Error(ex);}};
  Shown+=async(o,e)=>{
   try{
    var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Engine.Home,"Interface"),new CoreWebView2EnvironmentOptions("--disable-gpu"));
    await ui.EnsureCoreWebView2Async(env);
    var engine=ui.CoreWebView2;
    engine.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Light;
    ui.ZoomFactor=1.0;
    engine.Settings.AreDefaultContextMenusEnabled=false;engine.Settings.AreDevToolsEnabled=false;engine.Settings.IsZoomControlEnabled=false;
    engine.Settings.IsStatusBarEnabled=false;engine.Settings.AreBrowserAcceleratorKeysEnabled=false;
    bool initial=true;
    engine.NavigationStarting+=(s,a)=>{if(initial&&(a.Uri=="about:blank"||a.Uri.StartsWith("data:text/html"))){initial=false;return;}a.Cancel=true;};
    engine.ProcessFailed+=(s,a)=>{if(!closing)MessageBox.Show(this,"介面程序中斷，請重新開啟 PanPocket。下載進度會保留。","PanPocket");};
    engine.NewWindowRequested+=(s,a)=>a.Handled=true;engine.DownloadStarting+=(s,a)=>a.Cancel=true;
    engine.WebMessageReceived+=(s,a)=>{
     if(closing||a.Source!="about:blank"&&!(a.Source==engine.Source&&a.Source.StartsWith("data:text/html")))return;
     string str=a.WebMessageAsJson;
     BeginInvoke(new Action(()=>HandleMessage(str)));
    };
    using(var sr=new StreamReader(typeof(Pocket).Assembly.GetManifestResourceStream("ui.html")))engine.NavigateToString(Zh(sr.ReadToEnd()));
    await Task.Delay(15000);
    if(!closing&&!ready&&!IsDisposed){MessageBox.Show(this,"無法載入操作介面，請更新 Microsoft Edge WebView2 Runtime 並重新啟動。","PanPocket");exitRequested=true;Close();}
   }catch(Exception ex){Journal.Fault("ui startup",ex);MessageBox.Show("介面無法啟動。請確認已安裝 Microsoft Edge WebView2 Runtime，並完整解壓縮。\n"+ex.GetType().Name+" 0x"+ex.HResult.ToString("X8"));exitRequested=true;Close();}
  };
 }
 bool exitRequested,tip;
 FormWindowState previous=FormWindowState.Normal;
 void ToTray(){
  if(WindowState!=FormWindowState.Minimized)previous=WindowState;
  tray.Visible=true;Hide();
  if(!tip){
   tip=true;tray.ShowBalloonTip(3500,"PanPocket 仍在背景執行","點一下圖示可開啟視窗，右鍵選「結束 PanPocket」可完全關閉。",ToolTipIcon.Info);
  }
 }
 void Reveal(){if(closing)return;if(!Visible||WindowState==FormWindowState.Minimized){Show();WindowState=previous;}Activate();BringToFront();}
 void Send(string type,object value){
  if(ready&&!closing&&!IsDisposed&&!ui.IsDisposed&&ui.CoreWebView2!=null)ui.CoreWebView2.PostWebMessageAsJson(Json.Write(new{type,value}));
 }
 void Toast(string msg){Send("toast",Zh(msg));}
 void Error(Exception e){Journal.Fault("action",e);Toast(e.Message);}
 void Publish(bool delta=false){
  if(delta)Send("progress",jobs.Where(j=>running.ContainsKey(j.uid)).Select(j=>j.Public()).ToArray());
  else Send("tasks",jobs.Select(j=>j.Public()).ToArray());
  try{
   if(bar==null){bar=(IProgressBar)new Taskbar();bar.HrInit();}
   var set=jobs.Where(j=>j.state!="done").ToList();
   if(set.Count==0){bar.SetProgressState(Handle,0);return;}
   long size=set.Sum(j=>j.size);
   if(size>0)bar.SetProgressValue(Handle,(ulong)set.Sum(j=>j.bytes),(ulong)size);
   bar.SetProgressState(Handle,running.Count!=0?2u:set.Any(j=>j.state=="error")?4u:8u);
  }catch{bar=null;}
 }
 IProgressBar bar;
 [ComImport,Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]class Taskbar{}
 [ComImport,Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEA84"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IProgressBar{
  void HrInit();void AddTab(IntPtr window);void DeleteTab(IntPtr window);void ActivateTab(IntPtr window);void SetActiveAlt(IntPtr window);
  void MarkFullscreenWindow(IntPtr window,[MarshalAs(UnmanagedType.Bool)]bool full);
  void SetProgressValue(IntPtr window,ulong complete,ulong total);void SetProgressState(IntPtr window,uint flag);
 }
 void ChooseDraft(string current){
  using(var d=new FolderBrowserDialog{Description="選擇本機下載位置，按「儲存設定」後套用",SelectedPath=Directory.Exists(current)?current:"",ShowNewFolderButton=true})
   if(d.ShowDialog(this)==DialogResult.OK)Send("draftPath",d.SelectedPath);
 }
 void StartOption(bool enabled){
  using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
   if(enabled)key.SetValue("PanPocket","\""+Application.ExecutablePath+"\"");
   else key.DeleteValue("PanPocket",false);
  }
 }
 void SaveOptions(Message m){
  var p=m.prefs;p.Bound();
  bool local=m.local!=dest,cloud=m.cloud!=places.cloud;
  if(local){
   if(!Directory.Exists(m.local)||!Path.IsPathRooted(m.local))throw new IOException("下載資料夾無法使用。");
   using(var test=new FileStream(Path.Combine(m.local,Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,8,FileOptions.DeleteOnClose)){}
  }
  if(cloud&&(!Auth()||!m.cloud.StartsWith("/")))throw new IOException("請先登入後再選取網盤位置。");
  var before=prefs;var old=places.cloud;
  try{
   if(before.startup!=p.startup)StartOption(p.startup);
   prefs=p;places.cloud=m.cloud;
   db.Batch(()=>{
    if(cloud)db.Put("places",places);
    if(!p.remember){db.Drop("session");db.Drop("identity");db.Put("signedout",true);}
    else if(session!=""){db.Put("session",Vault.Protect(session));db.Put("identity",Vault.Protect(activeOwner));db.Drop("signedout");}
    StorePrefs();if(local)Engine.Remember(m.local);
   });
  }catch{
   prefs=before;places.cloud=old;
   if(before.startup!=p.startup)try{StartOption(before.startup);}catch{}
   if(local&&Engine.Recall()!=dest){if(dest!="")Engine.Remember(dest);else File.Delete(Engine.Pref);}
   throw;
  }
  if(local)dest=m.local;
  Send("saved",true);Send("settings",prefs);Send("places",places);LocationInfo();ApplySettings();
 }
 void MoveQueue(Message m){
  var a=jobs.Find(x=>x.uid==m.uid&&x.state=="queued");var b=jobs.Find(x=>x.uid==m.target&&x.state=="queued");
  if(a==null||b==null||a==b)return;
  var order=jobs.IndexOf(b);jobs.Remove(a);jobs.Insert(order,a);
  db.Batch(()=>{for(int i=0;i<jobs.Count;i++){jobs[i].order=i;Save(jobs[i]);}});Publish();
 }
 const string Repo="https://github.com/weyoung-ray/panpocket";
 async Task CheckUpdates(){
  try{
   using(var client=new System.Net.Http.HttpClient()){
    client.Timeout=TimeSpan.FromSeconds(12);client.DefaultRequestHeaders.UserAgent.ParseAdd("PanPocket/1.6.0-rc.2");
    var res=await client.GetAsync("https://api.github.com/repos/weyoung-ray/panpocket/releases/latest");
    if((int)res.StatusCode==404){Send("update","目前沒有可取得的正式版本。");return;}
    res.EnsureSuccessStatusCode();
    var data=Json.Read<Dictionary<string,object>>(await res.Content.ReadAsStringAsync());
    var v=Convert.ToString(data["tag_name"]).TrimStart('v','V');Version ver;
    if(!Version.TryParse(v,out ver))throw new InvalidDataException();
    Send("update",ver>=new Version(1,6,0)?"已有正式版 v"+ver+"，可前往下載。":"目前已是最新測試版本。");
   }
  }catch{Send("update","暫時無法取得版本資訊，可直接查看 GitHub Releases。");}
 }
 [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
 uint clip;
 void ClipboardHint(){
  if(!prefs.clipboard||!ContainsFocus||!Visible||!ready)return;
  uint value=GetClipboardSequenceNumber();if(value==clip)return;clip=value;
  try{if(Clipboard.ContainsText()&&Share.Parse(Clipboard.GetText()).Any())Send("clipHint",true);}catch{}
 }
 void Save(Job j){db.Put("task"+j.uid,j);}
 void SetAccount(string s){account=s;Send("account",Zh(s));}
 void StorePrefs(){
  if(WindowState==FormWindowState.Normal){prefs.width=Width;prefs.height=Height;prefs.dpi=DeviceDpi;}
  db.Put("settings",prefs);
 }
 void LocationInfo(){
  long free=-1;
  try{if(Directory.Exists(dest))free=new DriveInfo(Path.GetPathRoot(dest)).AvailableFreeSpace;}catch{}
  Send("location",new{path=dest,free});
 }
 bool Choose(){
  using(var d=new FolderBrowserDialog{Description="請選擇下載位置，PanPocket 會記住這個資料夾。",SelectedPath=Directory.Exists(dest)?dest:"",ShowNewFolderButton=true}){
   if(d.ShowDialog(this)!=DialogResult.OK)return false;
   Engine.Remember(d.SelectedPath);dest=d.SelectedPath;LocationInfo();Toast("已記住下載位置");return true;
  }
 }
 bool Destination(){
  if(Directory.Exists(dest)){
   try{using(var probe=new FileStream(Path.Combine(dest,Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,8,FileOptions.DeleteOnClose)){}return true;}
   catch{MessageBox.Show(this,"無法寫入目前位置，請改選其他資料夾。","PanPocket");return Choose()&&Destination();}
  }
  MessageBox.Show(this,dest==""?"開始下載前，請先選擇檔案要存放的資料夾。":"上次的下載位置無法使用，請重新選擇。","設定下載位置",MessageBoxButtons.OK,MessageBoxIcon.Information);
  return Choose()&&Destination();
 }
 async Task RestoreSession(){
  if(!prefs.remember)return;
  var saved=Vault.Read(db.Get<string>("session").FirstOrDefault());
  if(saved.Length==0){
   if(!Directory.Exists(Engine.Profile)||db.Get<bool>("signedout").FirstOrDefault())return;
   checking=true;SetAccount("確認登入中");
   try{
    using(var legacy=new WebView2{Visible=false,Width=4,Height=4}){
     Controls.Add(legacy);
     var env=await CoreWebView2Environment.CreateAsync(null,Engine.Profile,new CoreWebView2EnvironmentOptions("--disable-gpu"));
     await legacy.EnsureCoreWebView2Async(env);
     var r=await Login.ReadProfile(legacy.CoreWebView2);
     if(r!=null)saved=r[0];
    }
   }catch(Exception e){Journal.Fault("profile restore",e);}
   finally{checking=false;}
   if(closing)return;
   if(saved.Length==0){SetAccount("尚未登入");return;}
  }
  await AttachSession(saved,true);
 }
 async Task<bool> AttachSession(string saved,bool restoring){
  if(checking||closing)return false;
  checking=true;string prior=account;SetAccount("確認登入中");
  try{
   string owner="";Reply quota=null;
   await Bridge.Run(new{Op="check",Session=saved},new Stopper(),r=>{if(r.kind=="quota"){owner=r.owner;quota=r;}});
   if(closing)return false;
   bool known=Vault.Read(db.Get<string>("session").FirstOrDefault())==saved;
   var last=known?Vault.Read(db.Get<string>("identity").FirstOrDefault()):"";
   if(String.IsNullOrEmpty(owner)&&known)owner=last;
   if(String.IsNullOrEmpty(owner))throw new IOException("無法確認網盤帳號，請重新驗證。");
   bool legacy=db.Legacy();
   bool deferred=db.Get<bool>("legacyDeferred").FirstOrDefault();
   bool import=legacy&&(restoring&&known&&!deferred||(!restoring||!deferred)&&MessageBox.Show(this,"舊版任務沒有帳號標記。請確認目前是原本使用的百度帳號，再匯入舊任務與收藏。選「否」會保留舊資料，稍後可重新登入匯入。","匯入舊版紀錄",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
   bool changed=session!=""&&activeOwner!=owner;
   if(legacy&&!import)db.Put("legacyDeferred",true);
   db.Attach(owner,import);
   if(import)db.Drop("legacyDeferred");
   var later=new List<Job>();var loaded=Upgrade.Load(db,prefs,later);
   places=db.Get<Places>("places").FirstOrDefault()??new Places();
   jobs.Clear();jobs.AddRange(loaded);resumeLater.Clear();resumeLater.AddRange(later);
   session=saved;activeOwner=owner;catalog=null;plan=null;
   if(changed){peak=0;avoided=0;Send("reset",true);}
   db.Drop("signedout");
   if(prefs.remember){db.Put("session",Vault.Protect(saved));db.Put("identity",Vault.Protect(owner));}
   else{db.Drop("session");db.Drop("identity");}
   Send("places",places);SetAccount("已登入百度");if(quota!=null)Quota(quota);
   Journal.Event("account verified");
   foreach(var j in resumeLater.Where(x=>x.state=="paused"&&x.detail=="上次未完成")){j.state="queued";j.detail="";Save(j);}
   resumeLater.Clear();Pump();return true;
  }catch(Exception e){
   Journal.Fault("account validation",e);
   if(session!=""){db.Attach(activeOwner,false);SetAccount(prior);}else{db.Detach();SetAccount("請重新驗證");}
   Toast("無法確認百度帳號。請檢查網路或重新登入，原任務仍保留。");return false;
  }finally{checking=false;}
 }
 string activeOwner="";
 bool Auth(){return !checking&&session!="";}
 async Task<bool> SignIn(bool manual=false,bool clear=false,bool erase=false){
  if(checking||closing)return false;
  if(!manual&&!clear&&session!="")return true;
  if(running.Count>0||scanning!=null||analysis!=null||adding){Toast("請先暫停下載並等待網盤操作結束。");return false;}
  if(clear){
   if(erase&&Auth())db.ClearProfile();
   session="";activeOwner="";db.Put("signedout",true);db.Drop("session");db.Drop("identity");db.Detach();
   jobs.Clear();resumeLater.Clear();catalog=null;plan=null;peak=0;avoided=0;places=new Places();SetAccount("尚未登入");Send("reset",true);Send("places",places);Publish();
  }
  using(var dialog=new Login(this,manual||!prefs.remember||account=="請重新驗證"||db.Get<bool>("signedout").FirstOrDefault(),clear)){
   dialog.ShowDialog(this);
   if(clear){Toast(dialog.Cleared?"已登出":"本機登入紀錄已清除，請再確認網盤登入狀態");return false;}
   if(dialog.Result==null){Toast("尚未完成百度登入");return false;}
   return await AttachSession(dialog.Result[0],false);
  }
 }
 void Add(string text){
  var found=Share.Parse(text).Select(x=>new{id=x.Id,code=x.Code}).ToArray();
  if(found.Length==0)throw new Exception("找不到百度分享連結，請確認網址或圖片。");
  Journal.Event("links parsed="+found.Length);Send("add",found);
 }
 void Paste(){
  if(Clipboard.ContainsFileDropList()){foreach(string f in Clipboard.GetFileDropList())Add(Share.DecodeFile(f));return;}
  if(Clipboard.ContainsImage()){using(var img=Clipboard.GetImage())using(var bm=new Bitmap(img))Add(Share.Decode(bm));return;}
  Add(Clipboard.GetText());
 }
 void Chrome(string id,string code){
  var link=new Share{Id=id,Code=code}.BrowserUrl();
  var exe=new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.LocalApplicationData}.Select(f=>Path.Combine(Environment.GetFolderPath(f),@"Google\Chrome\Application\chrome.exe")).FirstOrDefault(p=>Path.IsPathRooted(p)&&File.Exists(p));
  if(exe==null)throw new Exception("找不到 Chrome，請自行貼上分享網址。");
  Process.Start(new ProcessStartInfo(exe,link){UseShellExecute=false});Toast("已交給 Chrome，請在分頁手動操作");
 }
 Places places;
 void PlacesChanged(){db.Put("places",places);Send("places",places);}
 void Quota(Reply r){if(r.kind=="quota")Send("quota",new{total=r.total,used=r.used});}
 async Task Edit(Message m){
  if(scanning!=null||checking||analysis!=null||adding){Send("result",new{ok=false,error="請等目前操作完成再試。"});return;}
  bool sent=false,verified=false;string error="";
  scanning=new Stopper();
  try{
   if(session.Length==0)throw new IOException("請先登入並重新整理網盤。");
   CloudEdit.Check(m,jobs);
   catalog=null;plan=null;
   Journal.Event("edit "+m.cmd+" count="+m.items.Length);
   await Bridge.Run(new{Op=m.cmd,Session=session,Dir=m.dir,Target=m.target,Name=m.name,Items=m.items,Confirm=m.confirm},scanning,r=>{
    if(r.kind=="editing")sent=true;
    if(r.kind=="edited")verified=true;
   });
   if(!verified)throw new IOException("未收到完整的確認結果。");
   db.Batch(()=>{CloudEdit.Reconcile(m,places,jobs,Save);db.Put("places",places);});
   Send("places",places);Publish();
   Journal.Event("edit "+m.cmd+" verified");
  }catch(Exception e){
   Journal.Fault("edit "+m.cmd+" "+JournalReason(e.Message),e);
   error=(verified?"網盤操作已完成，本機紀錄更新失敗。":sent?"可能已有部分變更，請先重新整理確認。":"")+e.Message;
  }finally{
   scanning=null;
   Send("result",new{ok=error=="",error,cmd=m.cmd});
  }
 }
 async Task Cloud(Message m){
  if(scanning!=null){Send("result",new{ok=false,error="網盤仍在處理上一個要求。"});return;}
  string dir=m.dir,token="",error="";
  Entry[] files=new Entry[0];string[] names=new string[0];
  bool confirmed=false,submitted=false,saving=false;
  try{
   while(checking&&!closing)await Task.Delay(100);
   if(closing)return;
   if(!await SignIn())throw new Exception("尚未完成百度登入，請登入後再試。");
   if(m.cmd=="saveall"){
    new Share{Id=m.id,Code=m.code}.BrowserUrl();
    if(m.code.Length!=4)throw new Exception("請確認四位提取碼。");
   }
   scanning=new Stopper();Journal.Event("cloud "+m.cmd);
   await Bridge.Run(new{Op=m.cmd,Session=session,Id=m.id,Code=m.code,Name=m.name,Dir=m.dir,IDs=m.keys,Quota=m.quota},scanning,r=>{
    Quota(r);
    if(r.kind=="count")Send("count",r.bytes);
    if(r.kind=="files")files=r.files;
    if(r.kind=="saving"){saving=true;dir=r.remote;Send("saving",dir);}
    if(r.kind=="submitted"){
     submitted=true;dir=r.remote;names=r.names;
     places.cloud=m.dir;
     places.recent=new[]{new Recent{path=dir,names=names,when=DateTime.Now.ToString("MM/dd HH:mm"),share=m.id,secret=Vault.Protect(m.code)}}.Concat(places.recent.Where(x=>x.share!=m.id||x.path!=dir)).Take(16).ToArray();
     PlacesChanged();Journal.Event("cloud submitted roots="+names.Length);
    }
    if(r.kind=="confirmed")confirmed=true;
   });
   if(scanning.stop&&!submitted)throw new OperationCanceledException();
   if(m.cmd=="expand"){
    if(files.Length==0)throw new IOException("沒有可下載的項目。");
    foreach(var f in files)f.KeepFolder(m.dir,places);
    plan=null;catalog=files;catalogDir=m.dir;catalogId=token=Guid.NewGuid().ToString("N");
   }
   if(m.cmd=="saveall"&&!submitted)throw new IOException("沒有收到轉存結果。");
  }catch(Exception e){
   Journal.Fault("cloud "+m.cmd+" "+JournalReason(e.Message),e);
   if(!submitted)error=saving?"未能確認轉存，請先到目標資料夾查看，避免重複轉存。"+e.Message:e is OperationCanceledException?"已取消":e.Message;
  }finally{
   scanning=null;
   Send("result",new{ok=error=="",error,dir,files,names,confirmed,token,cmd=m.cmd});
  }
 }
 static bool Taken(string p){return File.Exists(p)||Directory.Exists(p)||File.Exists(p+".partial")||File.Exists(p+".ppstate")||File.Exists(p+".ppstate.tmp");}
 bool adding;
 Plan plan;
 CancellationTokenSource analysis;
 long avoided;
 int peak;
 DateTime lastStat=DateTime.MinValue;
 void ReportStats(){
  var a=jobs.Where(j=>running.ContainsKey(j.uid)).ToList();
  long rate=a.Sum(j=>j.speed);
  peak=(int)Math.Min(int.MaxValue,Math.Max(peak,rate));
  if((DateTime.UtcNow-lastStat).TotalSeconds>=10){
   Journal.Event("speed KiB/s="+rate/1024+" peak="+peak/1024+" files="+a.Count+" active="+a.Sum(j=>j.active)+" target="+a.Sum(j=>j.target)+" nodes="+a.Sum(j=>j.nodes)+" retries="+a.Sum(j=>j.retries)+" reassign="+a.Sum(j=>j.swaps));
   lastStat=DateTime.UtcNow;
  }
 }
 async Task Analyse(Message m){
  if(analysis!=null||adding||catalog==null||catalogId!=m.id){Send("planError","清單已過期，請重新選取。");return;}
  if(!Directory.Exists(dest)){Send("planError","請先選擇有效的本機資料夾。");return;}
  var source=catalog;var folder=dest;
  var snapshot=jobs.Select(j=>j.Copy()).ToArray();
  plan=null;
  using(var c=new CancellationTokenSource()){
   analysis=c;
   try{
    var progress=new Progress<int>(n=>{if(analysis==c)Send("matching",n);});
    var value=await Task.Run(()=>Plan.Build(folder,m.id,source,snapshot,c.Token,i=>((IProgress<int>)progress).Report(i)));
    if(c.IsCancellationRequested||closing||folder!=dest||source!=catalog){Send("planError","分析已取消");return;}
    var map=jobs.ToDictionary(j=>j.uid);
    foreach(var row in value.rows)if(row.old!=null){Job current;map.TryGetValue(row.old.uid,out current);row.old=current;}
    bool synced=false;
    foreach(var r in value.rows.Where(r=>r.status=="done"&&r.old!=null)){
     var j=r.old;
     if((j.state=="paused"||j.state=="error")&&Plan.Snapshot(j.Target())==r.signature){
      j.state="done";j.bytes=r.file.Size;j.localDigest=r.file.Digest;j.speed=0;j.detail="已驗證完成";Save(j);resumeLater.Remove(j);synced=true;
     }
    }
    if(synced)Publish();
    plan=value;
    Journal.Event("analysis "+String.Join(" ",plan.rows.GroupBy(r=>r.status).Select(g=>g.Key+"="+g.Count())));
    Send("plan",new{id=plan.id,rows=plan.rows.Select(r=>r.Public()).ToArray()});
   }catch(OperationCanceledException){Send("planError","分析已取消");}
   catch(Exception e){Journal.Fault("analysis",e);Send("planError",e.Message);}
   finally{analysis=null;}
  }
 }
 void Enqueue(Message m){
  if(adding)return;
  if(plan==null||plan.id!=m.id||plan.token!=catalogId||catalog==null||!String.Equals(Engine.EncodeDestination(dest),plan.root,StringComparison.OrdinalIgnoreCase))throw new Exception("請重新分析下載位置。");
  if(!Auth()||!Destination())return;
  if(catalog==null||plan.token!=catalogId)throw new Exception("帳號或位置變動，請重新選取。");
  if(!String.Equals(Engine.EncodeDestination(dest),plan.root,StringComparison.OrdinalIgnoreCase))throw new Exception("位置已變動，請重新分析。");
  adding=true;
  try{
   int skipped;long saved,need;
   var selected=plan.Selected(m.ids);
   selected.repair=m.repair&&!m.again;
   var pending=selected.Apply(m.again,jobs,places,catalogDir,out skipped,out saved,out need);
   long available=-1;try{available=new DriveInfo(Path.GetPathRoot(dest)).AvailableFreeSpace;}catch{}
   if(available>=0&&need>available)throw new IOException("空間不足，請減少勾選或更換資料夾。");
   var changes=pending.Concat(selected.completed).ToList();
   var ids=new HashSet<string>(changes.Select(x=>x.uid));
   try{selected.Backup();db.Batch(()=>{foreach(var j in changes)Save(j);});}catch{selected.Undo();throw;}

   jobs.RemoveAll(j=>ids.Contains(j.uid));resumeLater.RemoveAll(j=>ids.Contains(j.uid));
   jobs.AddRange(changes);jobs.Sort((a,b)=>a.order.CompareTo(b.order));avoided+=saved;plan=null;catalog=null;
   Journal.Event("queued="+pending.Count+" skipped="+skipped+" reused="+saved);
   Send("enqueued",new{count=pending.Count,skipped,saved});Pump();
  }finally{adding=false;}
 }
 const int SmartConnections=32;
 int Budget(Job j){
  if(!prefs.smart)return prefs.threads;
  var group=jobs.Where(x=>running.ContainsKey(x.uid)&&!running[x.uid].stop).ToList();
  if(group.Count==0)return prefs.threads;
  int v=Math.Min(prefs.threads,SmartConnections/group.Count);
  if(group.Count>1&&prefs.limit==0){
   var busy=group.Where(x=>x.size-x.bytes>64L*1024*1024).ToList();
   if(busy.Count>0&&busy.Count<group.Count){
    if(!busy.Contains(j))return Math.Min(v,2);
    v=Math.Min(prefs.threads,(SmartConnections-2*(group.Count-busy.Count))/busy.Count);
   }
  }
  return Math.Max(1,v);
 }
 void TuneAll(bool force){
  foreach(var j in jobs.Where(x=>running.ContainsKey(x.uid))){
   var c=running[j.uid];if(c.stop)continue;
   int threads=Budget(j);
   if(force||c.budget!=threads)c.Tune(threads,prefs);
  }
 }
 void ApplySettings(){
  var a=jobs.Where(j=>running.ContainsKey(j.uid)&&!running[j.uid].stop).ToArray();
  foreach(var j in a.Skip(prefs.parallel)){
   var c=running[j.uid];c.requeue=true;c.Pause();j.state="pausing";j.detail="儲存進度，準備排隊";
  }
  Journal.Event("settings live mode="+(prefs.smart?"auto":"fixed")+" files="+prefs.parallel+" threads="+prefs.threads+" KiB/s="+prefs.limit+" span="+prefs.span);
  TuneAll(true);Pump();Toast(running.Count>0?"已送出新設定，實際連線數請看「效能」":"已儲存下載設定");
 }
 void Pump(){
  if(closing||session.Length==0)return;
  while(running.Count<prefs.parallel){
   var j=jobs.FirstOrDefault(x=>!x.direct&&x.state=="queued"&&!running.ContainsKey(x.uid));
   if(j==null)break;
   var c=new Stopper();running.Add(j.uid,c);j.state="active";j.detail="正在連線";j.tuned=j.active=j.target=j.ceiling=j.nodes=j.retries=j.swaps=0;RunOne(j,c);
  }
  TuneAll(false);Publish();
 }
 async void RunOne(Job j,Stopper c){
  await Task.Yield();
  string tag="file #"+(jobs.IndexOf(j)+1);
  try{
   Save(j);Journal.Event(tag+" begin");
   if(j.localFrom!=""){
    j.detail="正在複製本機檔案";
    var progress=new Progress<long>(n=>{if(j.localFrom!=""&&!c.stop)j.bytes=n;});
    bool copied=await Task.Run(()=>LocalReuse.Try(j,c.copyStop.Token,n=>((IProgress<long>)progress).Report(n)));
    j.localFrom="";
    if(copied){j.localDigest=j.digest;j.bytes=j.size;j.state="done";j.detail="";Journal.Event(tag+" local copy verified");return;}
    j.bytes=0;j.detail="本機來源已變動，改由網盤下載";Save(j);
   }
   var code=Vault.Read(j.secret);if(j.remote==""&&code.Length!=4)throw new IOException("無法讀取提取碼，請移除此任務並重新加入。");
   for(int attempt=0;attempt<4;attempt++){
    if(c.stop)throw new OperationCanceledException();
    try{
     if(!Directory.Exists(Path.Combine(Engine.Root,j.root)))throw new IOException("原下載位置離線，請接回後繼續。");
     string target=j.Target();
     await Bridge.Run(new{Op="fetch",Name=j.source,CloudID=j.cloudid,Session=session,Id=j.share,Code=code,Dir=j.dir,Remote=j.remote,Fid=j.fid,Size=j.size,Dest=target,Threads=Budget(j),Smart=prefs.smart,Adopt=j.adopt,Span=prefs.span,Limit=(long)prefs.limit*1024, Stamp=j.stamp,Digest=j.digest},c,r=>{
      if(r.kind=="stored"){j.remote=r.remote;j.cloudid=r.cloudid;Save(j);Journal.Event(tag+" stored");}
      if(r.kind=="receipt")j.localDigest=r.receipt;
      if(r.kind=="phase"){j.detail=r.text;Journal.Event(tag+" "+r.text);}
      if(r.kind=="cleanup")Journal.Event(tag+" cloud cleanup="+r.ok);
      if(r.kind=="progress"){j.bytes=r.bytes;
       if(j.tuned!=r.tuned)Journal.Event(tag+" applied="+r.tuned+" threads="+r.ceiling+" KiB/s="+r.limit/1024+" span="+r.span);
       j.active=r.active;j.target=r.target;j.ceiling=r.ceiling;j.nodes=r.nodes;j.retries=r.retries;j.swaps=r.swaps;j.tuned=r.tuned;j.span=r.span;j.applied=r.limit;
       if(!c.stop){j.speed=r.speed;j.detail="下載中";}}
     });
     if(!File.Exists(target)||new FileInfo(target).Length!=j.size)throw new IOException("本機檔案不完整。");
     j.state="done";j.detail="";j.bytes=j.size;Journal.Event(tag+" verified");break;
    }catch(Exception ex){
     if(c.stop)throw new OperationCanceledException();
     if(attempt==3||j.remote==""||!Regex.IsMatch(ex.Message,"逾時|中斷|連線|HTTP 5|HTTP 403|HTTP 410"))throw;
     Journal.Event(tag+" retry="+(attempt+1));j.active=0;j.speed=0;j.detail="重試 "+(attempt+1)+" / 3";
     for(int w=0;w<10*(attempt+1)&&!c.stop;w++)await Task.Delay(200);
    }
   }
  }catch(OperationCanceledException){j.state=c.requeue&&!closing?"queued":"paused";j.detail="";Journal.Event(tag+" paused");}
  catch(Exception e){j.state="error";j.detail=e.Message;Journal.Fault(tag+" failed "+JournalReason(e.Message),e);}
  finally{
   j.active=0;j.speed=0;running.Remove(j.uid);
   try{Save(j);}catch(Exception e){Error(e);}
   Pump();
   if(!closing&&prefs.notify&&running.Count==0&&j.state!="paused"&&!jobs.Any(x=>x.state=="queued")){
    tray.Visible=true;tray.ShowBalloonTip(3000,"PanPocket",jobs.Any(x=>x.state=="error")?"下載結束，部分任務需要處理。":"所有排程下載均已完成。",ToolTipIcon.Info);
   }
  }
 }
 string JournalReason(string s){
  var m=Regex.Match(s,@"(?:HTTP |百度錯誤 |內容 \()(-?[0-9]{1,8})");
  if(m.Success)return "code="+m.Groups[1].Value;
  foreach(var x in new[]{"轉存","提取碼","登入","連線","儲存","下載","雲端","檔案","硬碟","目錄","空間","離線","校驗","區段"})if(s.Contains(x))return x;
  return "unknown";
 }
 void Pause(Job j){
  Stopper c;
  if(running.TryGetValue(j.uid,out c)){c.requeue=false;c.Pause();j.state="pausing";j.detail="保存進度中";j.speed=0;}
  else if(j.state=="queued"){j.state="paused";j.detail="";Save(j);}
 }
 void ControlJobs(Message m){
  if(!Auth()||closing)return;
  if(m.cmd=="moveQueue"){MoveQueue(m);return;}
  if(m.cmd=="show"){
   var item=jobs.FirstOrDefault(j=>j.uid==m.uid);
   if(item!=null&&(item.state=="active"||item.state=="pausing"||item.state=="done"))
    Process.Start(new ProcessStartInfo("explorer.exe",item.ExplorerArguments()){UseShellExecute=false});
   return;
  }
  if(m.uid==""&&m.keys.Length==0&&m.cmd!="pause"&&m.cmd!="start")return;
  if(m.cmd=="again"||m.cmd=="copyLink"||m.cmd=="resave"){
   var job=jobs.First(x=>x.uid==m.uid);
   string code=Vault.Read(job.secret);
   if(m.cmd=="copyLink"){Clipboard.SetText(new Share{Id=job.share,Code=code}.BrowserUrl());Toast("已複製分享連結"+(code==""?"":"與提取碼"));return;}
   if(m.cmd=="resave"&&job.direct){Add(new Share{Id=job.share,Code=code}.BrowserUrl());return;}
   if(job.direct||m.cmd=="resave")return;
   if(job.state!="done"||!Destination()||!Auth())return;
   if(!job.clean&&job.remote=="")throw new IOException("請重新加入分享。");
   var copy=new Job{created=DateTime.UtcNow.Ticks,share=job.share,secret=job.secret,source=job.source,fid=job.fid,dir=job.clean?"/PanPocket/"+Guid.NewGuid().ToString("N"):job.dir,remote=job.clean?"":job.remote,cloudid=job.clean?"":job.cloudid,root=Engine.EncodeDestination(dest),rel=job.source,size=job.size,order=jobs.Max(x=>x.order)+1,stamp=job.stamp,digest=job.digest,title=job.title,batch=Guid.NewGuid().ToString("N")};
   string family=Plan.Family(copy.rel);
   if(family!=""){
    string folder=family+" (2)";
    for(int n=3;Plan.Reserved(Job.Local(copy.root,folder))||jobs.Any(x=>x.Target().StartsWith(Job.Local(copy.root,folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));n++)folder=family+" ("+n+")";
    copy.rel=folder+"/"+Path.GetFileName(copy.rel);
   }
   string ext=Path.GetExtension(copy.rel);
   for(int i=2;Taken(copy.Target())||jobs.Any(x=>String.Equals(x.Target(),copy.Target(),StringComparison.OrdinalIgnoreCase)&&x.state!="done");i++)
    copy.rel=copy.source.Substring(0,copy.source.Length-ext.Length)+" ("+i+")"+ext;
   Save(copy);jobs.Add(copy);Toast("已加入重新下載");Pump();return;
  }
  var ids=new HashSet<string>(m.keys);
  var group=jobs.Where(x=>(ids.Count==0||ids.Contains(x.uid))&&(m.uid==""||x.uid==m.uid)&&(m.batch==""||x.batch==m.batch)).ToList();
  if(m.cmd=="start"&&group.Any(j=>j.state=="paused"||j.state=="error")&&!Auth())return;
  if(m.cmd=="remove"&&group.Any(j=>running.ContainsKey(j.uid))){Toast("請先暫停所選任務再移除。");return;}
  db.Batch(()=>{foreach(var j in group){
   if(m.cmd=="pause"){resumeLater.Remove(j);Pause(j);if(j.state=="paused"){j.detail="";Save(j);}}
   else if(m.cmd=="start"&&!j.direct&&(j.state=="paused"||j.state=="error")){j.state="queued";j.detail="";Save(j);}
   else if(m.cmd=="front"&&j.state=="queued"){jobs.Remove(j);j.order=jobs.Min(x=>(long?)x.order)??1;j.order--;jobs.Insert(0,j);Save(j);}
   else if(m.cmd=="remove"&&!running.ContainsKey(j.uid)){db.Drop("task"+j.uid);jobs.Remove(j);}
   else if(m.cmd=="open"){
    string f=j.Target();if(!File.Exists(f))throw new IOException("找不到此檔案。");
    if(Regex.IsMatch(f,@"\.(pdf|txt|jpg|png|jpeg|webp|mp4|mkv|avi|mp3|flac|wav|epub)$",RegexOptions.IgnoreCase))Process.Start(new ProcessStartInfo(f){UseShellExecute=true});
    else Process.Start("explorer.exe","/select,\""+f+"\"");
   }
  }});
  Pump();Publish();
 }
 async void HandleMessage(string raw){
  try{
   if(closing)return;
   var m=Json.Read<Message>(raw);
   switch(m.cmd){
    case "ready":ready=true;Send("places",places);timer.Start();Send("settings",prefs);LocationInfo();Publish();SetAccount(account);Journal.Event("interface ready");await RestoreSession();break;
    case "login":await SignIn(true);break;
    case "logout":await SignIn(true,true,m.erase);if(m.again&&session=="")await SignIn(true);break;
    case "licenses":Process.Start(new ProcessStartInfo(Path.Combine(Engine.Root,"Licenses")){UseShellExecute=true});break;
    case "paste":Paste();break;
    case "add":Add(m.text);break;
    case "image":
     using(var ms=new MemoryStream(Convert.FromBase64String(m.data)))using(var bmp=new Bitmap(ms))Add(Share.Decode(bmp));break;
    case "images":using(var f=new OpenFileDialog{Filter="QR Code 圖片|*.png;*.jpg;*.jpeg;*.webp;*.bmp",Multiselect=true})if(f.ShowDialog(this)==DialogResult.OK)foreach(var path in f.FileNames)try{Add(Share.DecodeFile(path));}catch(Exception e){Error(e);}break;
    case "choose":Choose();break;
    case "folder":if(Directory.Exists(dest))Process.Start(new ProcessStartInfo(dest){UseShellExecute=true});else Choose();break;
    case "copyPath":if(dest!=""){Clipboard.SetText(dest);Toast("已複製完整路徑");}break;
    case "chrome":Chrome(m.id,m.code);break;
    case "rename":case "relocate":case "duplicate":case "trash":await Edit(m);break;
    case "browse":case "mkdir":case "saveall":case "expand":await Cloud(m);break;
    case "pin":if(!Auth())return;places.pins=places.pins.Contains(m.dir)?places.pins.Where(v=>v!=m.dir).ToArray():new[]{m.dir}.Concat(places.pins).ToArray();PlacesChanged();break;
    case "default":if(!Auth())return;places.cloud=m.dir;PlacesChanged();break;
    case "cancel":if(scanning!=null)scanning.Pause();catalog=null;break;
    case "analyse":await Analyse(m);break;
    case "cancelScan":if(analysis!=null)analysis.Cancel();break;
    case "enqueue":try{Enqueue(m);}catch(Exception x){Journal.Fault("enqueue",x);Send("queueError",x.Message);}finally{Send("unlock",true);}break;
    case "logs":LogUI.Inspect(this);break;
    case "copy":if(LogUI.Copy())Toast("已複製執行紀錄");else LogUI.Inspect(this);break;
    case "chooseDraft":ChooseDraft(m.local);break;
    case "update":await CheckUpdates();break;
    case "project":Process.Start(new ProcessStartInfo(Repo+(m.id=="issues"?"/issues":m.id=="releases"?"/releases":"")){UseShellExecute=true});break;
    case "save":try{SaveOptions(m);}catch(Exception x){Journal.Fault("save settings",x);Send("saveFailed","無法儲存，請確認路徑可寫入及開機啟動權限。");}break;
    case "moveQueue":
    case "again":case "resave":case "copyLink":case "pause":case "start":case "front":case "remove":case "open":case "show":ControlJobs(m);break;
   }
  }catch(Exception e){Error(e);}
 }
 async void ClosingApp(object sender,FormClosingEventArgs e){
  if(allowClose)return;
  if(e.CloseReason==CloseReason.UserClosing&&!exitRequested&&!closing){
   e.Cancel=true;ToTray();return;
  }
  if(e.CloseReason==CloseReason.WindowsShutDown||e.CloseReason==CloseReason.TaskManagerClosing){
   closing=true;timer.Stop();
   if(analysis!=null)analysis.Cancel();if(scanning!=null)scanning.Pause();
   foreach(var c in running.Values)c.Pause();
   try{StorePrefs();db.Batch(()=>{foreach(var j in jobs)Save(j);});}catch(Exception x){Journal.Fault("shutdown",x);}
   return;
  }
  if(closing){e.Cancel=true;return;}
  if(running.Count>0||scanning!=null||analysis!=null){
   e.Cancel=true;
   tray.Text="PanPocket · 正在儲存進度";Text="PanPocket · 正在儲存進度，請稍候";
   if(analysis!=null)analysis.Cancel();
   closing=true;timer.Stop();if(scanning!=null)scanning.Pause();
   foreach(var j in jobs){if(j.state=="active"||j.state=="queued")resumeLater.Add(j);Pause(j);}Publish();
   while(running.Count>0||scanning!=null||analysis!=null)await Task.Delay(120);
   if(prefs.resume)foreach(var j in resumeLater.Where(x=>x.state=="paused")){j.detail="上次未完成";Save(j);}
   StorePrefs();allowClose=true;BeginInvoke(new Action(Close));
  }else{closing=true;StorePrefs();}
 }
}
