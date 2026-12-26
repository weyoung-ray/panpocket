using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Diagnostics;
using System.Web.Script.Serialization;

// Only program-defined events, numeric return codes and enum values are retained.
// Never append untrusted lines, exception messages, command lines or navigation URLs.
static class Journal {
 static readonly Queue<string> lines=new Queue<string>();
 public static void Event(string message){
  lock(lines){
   while(lines.Count>=500)lines.Dequeue();
   lines.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff")+"  "+message);
  }
 }
 public static void Fault(string stage,Exception error){
  var e=error.GetBaseException();
  Event(stage+" "+e.GetType().Name+" HRESULT=0x"+e.HResult.ToString("X8"));
 }
 public static string Text(){
  lock(lines)return "PanPocket 1.6.0 RC2 x64 | Pocket Engine 1.6.0 | OS "+Environment.OSVersion.Version+" | CLR "+Environment.Version+
    "\r\n"+String.Join("\r\n",lines.ToArray());
 }
}
class Share {
 public string BrowserUrl(){
  if(!Regex.IsMatch(Id,@"\A1[A-Za-z0-9_-]{4,22}\z")||!Regex.IsMatch(Code,@"\A(?:[a-zA-Z0-9]{4})?\z"))throw new Exception("無效的百度分享網址。");
  return Url+(Code==""?"":"?pwd="+Code);
 }
 public string Id,Code;
 public string Url {get{return "https://pan.baidu.com/s/"+Id;}}
 public static IEnumerable<Share> Parse(string s){
  var matches=Regex.Matches(s,@"(?<![\w./@:-])(?:https?://)?pan\.baidu\.com/(?:s/(?<id>1[a-z0-9_-]{4,22})(?![a-z0-9_/-])|share/init\?(?:[\w%+.-]+=[\w%+.-]*&)*surl=(?<short>[a-z0-9_-]{4,22})(?![a-z0-9_-]))",RegexOptions.IgnoreCase);
  for(int i=0;i<matches.Count;i++){
   var m=matches[i]; int start=m.Index+m.Length;
   var tail=s.Substring(start,(i+1<matches.Count?matches[i+1].Index:s.Length)-start);
   var pwd=Regex.Match(tail,@"(?:[?&]pwd=|(?:提取[码碼]|密[码碼]|驗證碼|访问码)\s*[:：]?\s*|^\s+)([A-Za-z0-9]{4})(?![A-Za-z0-9])",RegexOptions.IgnoreCase);
   yield return new Share{Id=m.Groups["id"].Success?m.Groups["id"].Value:"1"+m.Groups["short"].Value,Code=pwd.Groups[1].Value};
  }
 }
 public static string Decode(Bitmap b){
  var r=new ZXing.BarcodeReader{AutoRotate=true};
  r.Options.TryHarder=true;r.Options.PossibleFormats=new[]{ZXing.BarcodeFormat.QR_CODE};
  var v=r.Decode(b);if(v==null)throw new Exception("讀不到 QR Code，請保留四周白邊再截圖。");return v.Text;
 }
 public static string DecodeFile(string f){
  string tmp=null;
  try{
   if(Path.GetExtension(f).ToLowerInvariant()==".webp"){
    tmp=Path.Combine(Engine.RunDir,Guid.NewGuid().ToString("N")+".png");
    var exe=Engine.Binary("dwebp.exe","ee66951df0f868f0c41f49fcc2d0fc53072912b7357836317ca177cbae5eb343");
    using(var p=Process.Start(new ProcessStartInfo(exe,"-quiet \""+Path.GetFullPath(f)+"\" -o \""+tmp+"\""){WorkingDirectory=Engine.RunDir,UseShellExecute=false,CreateNoWindow=true})){
     if(!p.WaitForExit(15000)){p.Kill();throw new Exception("WebP 解碼逾時。");}
     if(p.ExitCode!=0)throw new Exception("無法讀取 WebP 圖片。");
    }f=tmp;
   }
   using(var b=new Bitmap(f))return Decode(b);
  }finally{if(tmp!=null)File.Delete(tmp);}
 }
}
class Engine {
 // Resolve against the executable, even if a shortcut supplies another working directory.
 public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
 public static readonly string Home=Path.Combine(Root,"Data");
 public static readonly string RunDir=Path.Combine(Home,"run");
 public static readonly string Config=Path.Combine(RunDir,"pcs_config.json");
 public static readonly string Profile=Path.Combine(Home,"WebView");
 public static readonly string Pref=Path.Combine(Home,"destination.txt");
 public static void Prepare(){
  Directory.CreateDirectory(RunDir);
  if(File.Exists(Config))File.Delete(Config);
  string probe=Path.Combine(RunDir,Guid.NewGuid().ToString("N")+".tmp");
  using(new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
  File.Delete(probe);
  foreach(string name in new[]{"zxing.dll","WebView2Loader.dll","Microsoft.Web.WebView2.Core.dll","Microsoft.Web.WebView2.WinForms.dll","BaiduPCS-Go.exe","dwebp.exe"})
    if(!File.Exists(Path.Combine(Root,name)))throw new FileNotFoundException("缺少 "+name+"，請完整解壓縮並與 PanPocket.exe 放在一起。");
 }
 public static string EncodeDestination(string path){
  string root=Path.GetFullPath(Root).TrimEnd(new char[]{Path.DirectorySeparatorChar})+Path.DirectorySeparatorChar;
  string full=Path.GetFullPath(path).TrimEnd(new char[]{Path.DirectorySeparatorChar})+Path.DirectorySeparatorChar;
  // External destinations stay where the user selected them.
  string stored=full.StartsWith(root,StringComparison.OrdinalIgnoreCase)
    ?"."+Path.DirectorySeparatorChar+full.Substring(root.Length):Path.GetFullPath(path);
  return stored;
 }
 public static void Remember(string path){
  string stored=EncodeDestination(path);
  string tmp=Path.Combine(Home,Guid.NewGuid().ToString("N")+".tmp");
  try{
   File.WriteAllText(tmp,stored,new UTF8Encoding(false));
   if(File.Exists(Pref)){
    try{File.Replace(tmp,Pref,null);}
    catch(PlatformNotSupportedException){File.Copy(tmp,Pref,true);}
    catch(IOException){File.Copy(tmp,Pref,true);}
   }else File.Move(tmp,Pref);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public static string Recall(){
  if(!File.Exists(Pref))return "";
  string value=File.ReadAllText(Pref).Trim();
  if(value.Length==0)return "";
  string path=Path.GetFullPath(Path.Combine(Root,value));
  return path;
 }
 public static string Binary(string name,string expected){
  var path=Path.Combine(Root,name);
  using(var hash=SHA256.Create())using(var f=File.OpenRead(path))
    if(BitConverter.ToString(hash.ComputeHash(f)).Replace("-","").ToLowerInvariant()!=expected)throw new Exception("下載元件與發行版不符，請重新解壓縮。");
  return path;
 }
 public static string Exe;
}
static class Json{
 public static JavaScriptSerializer New(){return new JavaScriptSerializer{MaxJsonLength=67108864};}
 public static string Write(object obj){return New().Serialize(obj);}
 public static T Read<T>(string text){return New().Deserialize<T>(text);}
}
static class Vault{
 public static string Protect(string text){
  return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text),null,DataProtectionScope.CurrentUser));
 }
 public static string Read(string text){
  if(String.IsNullOrEmpty(text))return "";
  try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(text),null,DataProtectionScope.CurrentUser));}catch{return "";}
 }
}
class Store:IDisposable{
 IntPtr db;
 string prefix="";
 public void Detach(){prefix="signedoutZ";}
 static string Scope(string id){
  if(String.IsNullOrWhiteSpace(id))throw new IOException("無法辨識帳號。");
  using(var h=SHA256.Create())return "acct"+BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-","")+"Z";
 }
 public bool Legacy(){var p=prefix;try{prefix="";return Get<Job>("task").Count>0||Get<Places>("places").Count>0;}finally{prefix=p;}}
 public void Attach(string id,bool import){
  var next=Scope(id);
  if(import){
   Batch(()=>{Exec("UPDATE state SET k='"+next+"'||k WHERE k GLOB 'task*' OR k='places'");});
  }
  prefix=next;
 }
 string Scoped(string k){return k=="places"||k.StartsWith("task",StringComparison.Ordinal)?prefix+k:k;}
 public void ClearProfile(){
  if(prefix.Length<10||prefix=="signedoutZ")throw new InvalidOperationException();
  Exec("DELETE FROM state WHERE k GLOB "+Key(prefix)+"||'*'");
 }

 const string Lib="winsqlite3.dll";
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)]string path,out IntPtr handle);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Call(IntPtr p,int n,IntPtr vals,IntPtr fields);
 [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,byte[] sql,Call cb,IntPtr ctx,IntPtr err);
 public Store(string file){
  if(sqlite3_open16(file,out db)!=0)throw new IOException("無法開啟任務資料庫。");
  Exec("PRAGMA busy_timeout=3500;PRAGMA synchronous=FULL;CREATE TABLE IF NOT EXISTS state(k TEXT PRIMARY KEY,v TEXT NOT NULL);");
 }
 void Exec(string sql,Call cb=null){
  int code=sqlite3_exec(db,Encoding.UTF8.GetBytes(sql+"\0"),cb,IntPtr.Zero,IntPtr.Zero);
  if(code!=0)throw new IOException("無法更新任務紀錄，SQLite "+code);
 }
 static string Key(string key){if(!Regex.IsMatch(key,"^[A-Za-z0-9]+$"))throw new InvalidDataException();return "'"+key+"'";}
 public void Put(string key,object value){Exec("INSERT OR REPLACE INTO state VALUES("+Key(Scoped(key))+",'"+Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Write(value)))+"')");}
 public void Batch(Action work){Exec("BEGIN IMMEDIATE");try{work();Exec("COMMIT");}catch{Exec("ROLLBACK");throw;}}
 public void Drop(string key){Exec("DELETE FROM state WHERE k="+Key(Scoped(key)));}
 public List<T> Get<T>(string prefix){
  var rows=new List<string>();
  Exec("SELECT v FROM state WHERE k GLOB "+Key(Scoped(prefix))+"||'*' ORDER BY rowid",(p,n,v,f)=>{rows.Add(Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(v)));return 0;});
  return rows.Select(s=>Json.Read<T>(Encoding.UTF8.GetString(Convert.FromBase64String(s)))).ToList();
 }
 public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
}
class Preferences{
 public bool startup=false,clipboard=false;public string language="zh-Hant";
 public int parallel=2,threads=12,limit=0,dpi=0,width,height;
 public bool resume=false,notify=true,tray=false,cleanup=false,remember=true;
 public bool smart=true;
 public int span=2,revision=0;
 public void Bound(){
  if(revision==0){
   if(threads==3&&parallel==2){smart=true;threads=12;}
   else if(threads!=12)smart=false;
   revision=1;
  }
  if(revision<3){
   if(smart&&parallel==2&&threads==12)threads=16;
   revision=3;
  }
  if(span!=1&&span!=2&&span!=4)span=2;
  parallel=Math.Max(1,Math.Min(5,parallel));threads=Math.Max(1,Math.Min(16,threads));limit=Math.Max(0,Math.Min(1000000,limit));}
}
class Recent{public string path="",when="",share="",secret="";public string[] names=new string[0];}
class Places{public string cloud="/PanPocket";public string[] pins=new string[0];public Recent[] recent=new Recent[0];}
class Entry{
 // Expand already supplies the path below the selected directory. Reattach
 // the original share root when browsing inside it, never the staging folder.
 public void KeepFolder(string dir,Places places){
  if(dir.TrimEnd('/')+"/"+Rel!=Remote)throw new IOException("網盤路徑已變更，請重新整理。");
  foreach(var recent in places.recent){
   var prefix=recent.path.TrimEnd('/')+"/";
   if(!Remote.StartsWith(prefix,StringComparison.Ordinal))continue;
   var relative=Remote.Substring(prefix.Length);
   var first=relative.Split('/')[0];
   if(recent.names.Contains(first,StringComparer.Ordinal)){
    Rel=relative;
    return;
   }
  }
  if(dir=="/"||dir=="/PanPocket"||dir==places.cloud)return;
  // Keep nested folders under the save location even after history expires.
  foreach(var root in new[]{places.cloud,"/PanPocket"}){
   if(root!="/"&&dir.StartsWith(root+"/",StringComparison.Ordinal)){
    Rel=Remote.Substring(root.Length+1);
    return;
   }
  }
  if(!Rel.Contains("/"))Rel=dir.Substring(dir.LastIndexOf('/')+1)+"/"+Rel;
 }
 public bool Folder=false;
 public string Digest="";
 public long Stamp=0;
 public string Rel="",Fid="",Remote="";
 public long Size=0;
}
class Job{
 public long created=0;
 public string localFrom="";
 public Job Copy(){return (Job)MemberwiseClone();}
 public bool adopt=false;public string localDigest="";
 public long applied=0;
 public int active=0,target=0,ceiling=0,nodes=0,retries=0,swaps=0,tuned=0,span=0;
 public string batch="",title="",digest="";
 public long stamp=0;
 public static bool Same(string file,Entry f,CancellationToken ct=default(CancellationToken)){
  try{
   using(var stream=File.OpenRead(file)){
    if(stream.Length!=f.Size)return false;
    if(f.Size==0)return true;
    if(!Regex.IsMatch(f.Digest,@"^[0-9a-fA-F]{32}$"))return false;
    using(var md=MD5.Create()){
     var buf=new byte[1048576];int n;
     while((n=stream.Read(buf,0,buf.Length))!=0){ct.ThrowIfCancellationRequested();md.TransformBlock(buf,0,n,buf,0);}
     md.TransformFinalBlock(new byte[0],0,0);
     return String.Equals(BitConverter.ToString(md.Hash).Replace("-",""),f.Digest,StringComparison.OrdinalIgnoreCase);}
   }
  }catch(OperationCanceledException){throw;}catch{return false;}
 }
 public string uid=Guid.NewGuid().ToString("N"),share="",source="",cloudid="",secret="",dir="",remote="",fid="",root="",rel="",state="queued",detail="";
 public long bytes,size,speed,order;
 public bool clean=false;
 // Read-only compatibility flag for jobs created by the short-lived preview.
 public bool direct=false;
 public string Target(){return Local(root,rel);}
 public string ExplorerArguments(){
  string file=Target(),parent=Path.GetDirectoryName(file);
  bool active=state=="active"||state=="pausing";
  if(!Directory.Exists(parent)){
   if(!active||!Directory.Exists(Path.Combine(Engine.Root,root)))throw new IOException("找不到這筆任務的儲存資料夾。");
   Directory.CreateDirectory(parent);
  }
  if(File.Exists(file))return "/select,\""+file+"\"";
  if(active&&File.Exists(file+".partial"))return "/select,\""+file+".partial\"";
  return "\""+parent.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar+".\"";
 }
 public static string Local(string root,string rel){
  if(String.IsNullOrWhiteSpace(root)||String.IsNullOrWhiteSpace(rel)||rel.Contains("\\"))throw new InvalidDataException("檔名或路徑無效。");
  var dir=Path.GetFullPath(Path.Combine(Engine.Root,root));
  foreach(var part in rel.Split('/')){
   if(part.Length==0||part.EndsWith(".")||part.EndsWith(" ")||Regex.IsMatch(part,@"[<>:""/\\|?*\x00-\x1F]|^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)",RegexOptions.IgnoreCase))throw new InvalidDataException("分享含有 Windows 不支援的檔名。");
   dir=Path.Combine(dir,part);
   if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("資料夾被重新導向，請換位置。");
  }
  return dir;
 }
 public object Public(){return new {uid,created,active,target,ceiling,nodes,retries,swaps,tuned,span,applied,rel,state,bytes,size,speed,detail,batch,title,link=share!="",needsTransfer=direct,available=!direct&&(remote!=""||clean),root=Path.Combine(Engine.Root,root)};}
 public void Restore(){
  speed=applied=0;active=target=ceiling=nodes=retries=swaps=tuned=span=0;
  if(direct){
   remote=dir=cloudid=localFrom="";clean=false;
   if(title=="分享直接下載")title="先前的分享";
   if(state!="done"){state="error";detail="請先轉存分享，再從網盤選檔。";}
   return;
  }
  if(state=="queued"||state=="active"||state=="pausing"||state=="retry"){state="paused";detail="上次未完成";}

 }
}
class Message{
 public bool repair=false,erase=false;public string local="",cloud="";
 public Entry[] items=new Entry[0];public string target="";public bool confirm=false;
 public bool again=false;
 public string dir="/",name="",batch="";
 public string[] keys=new string[0];
 public bool quota=false;
 public string cmd="",text="",id="",code="",uid="",data="";
 public int[] ids=new int[0];
 public Preferences prefs=new Preferences();
}
class Reply{
 public string owner="";
 public string receipt="";
 public long limit=0;public int active=0,target=0,ceiling=0,nodes=0,retries=0,swaps=0,tuned=0,span=0;
 public string[] names=new string[0];
 public long total=0,used=0;
 public string kind="",text="",remote="",cloudid="";
 public long bytes=0,speed=0;
 public bool ok=false;
 public Entry[] files=new Entry[0];
}
class Stopper{
 public bool stop;
 public TaskCompletionSource<bool> paused=new TaskCompletionSource<bool>();
 public Process process;
 public CancellationTokenSource copyStop=new CancellationTokenSource();public bool requeue,started;
 public int budget;
 string pending;
 void Line(string s){
  try{
   var b=Encoding.ASCII.GetBytes(s+"\n");
   var pipe=process.StandardInput.BaseStream;
   pipe.Write(b,0,b.Length);pipe.Flush();
  }catch{Journal.Event("control pipe unavailable");}
 }
 public void Started(){
  started=true;
  if(stop)Line("pause");else if(pending!=null)Line(pending);
  pending=null;
 }
 public void Tune(int threads,Preferences prefs){
  budget=threads;
  var msg=Json.Write(new{Threads=threads,Limit=(long)prefs.limit*1024,Smart=prefs.smart,Span=prefs.span});
  if(started)Line(msg);else pending=msg;
 }
 public void Pause(){
  if(stop)return;
  stop=true;copyStop.Cancel();paused.TrySetResult(true);
  if(started)Line("pause");
 }
}
static class Bridge{
 public static async Task Run(object args,Stopper control,Action<Reply> onEvent){
  if(control.stop)throw new OperationCanceledException();
  var enc=new UTF8Encoding(false);
  var info=new ProcessStartInfo(Engine.Exe){WorkingDirectory=Engine.RunDir,CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=enc,StandardErrorEncoding=enc};
  info.EnvironmentVariables.Remove("BAIDUPCS_GO_VERBOSE");
  using(var proc=Process.Start(info)){
   control.process=proc;
   var errors=proc.StandardError.ReadToEndAsync();
   try{
    byte[] line=enc.GetBytes(Json.Write(args)+"\n");
    await proc.StandardInput.BaseStream.WriteAsync(line,0,line.Length);
    await proc.StandardInput.BaseStream.FlushAsync();control.Started();
    bool done=false;
    while(true){
     var next=proc.StandardOutput.ReadLineAsync();
     using(var timer=new CancellationTokenSource()){
      var wait=await Task.WhenAny(next,Task.Delay(150000,timer.Token),control.paused.Task);
      if(wait==control.paused.Task){if(await Task.WhenAny(next,Task.Delay(7000))!=next)throw new OperationCanceledException();}
      else if(wait!=next)throw new TimeoutException("網盤連線逾時。");
      timer.Cancel();
     }
     string s=await next;if(s==null)break;
     if(!s.StartsWith("{"))continue;
     var r=Json.Read<Reply>(s);
     if(r.kind=="error"){if(control.stop)throw new OperationCanceledException();throw new IOException(r.text);}
     if(r.kind=="done"){done=true;break;}
     onEvent(r);
    }
    if(!done)throw new IOException("下載引擎未回傳完成狀態。");
   }finally{
    control.started=false;control.process=null;
    if(!proc.HasExited&&!proc.WaitForExit(200))proc.Kill();
    await errors;
   }
  }
 }
}

static class Upgrade{
 public static List<Job> Load(Store db,Preferences prefs,List<Job> resumeLater){
  var jobs=db.Get<Job>("task").OrderBy(j=>j.order).ToList();
  var legacy=new Dictionary<string,string>();
  var changes=new List<Job>();
  foreach(var j in jobs){
   bool old=String.IsNullOrEmpty(j.batch);
   if(old){
    string k=j.root+"|"+j.share;
    if(!legacy.ContainsKey(k))legacy[k]=Guid.NewGuid().ToString("N");
    j.batch=legacy[k];j.title="舊版任務";
   }
   var prior=j.state;j.Restore();
   if(!j.direct&&j.detail=="上次未完成"&&prefs.resume)resumeLater.Add(j);
   if(old||prior!=j.state)changes.Add(j);
  }
  if(changes.Count>0)db.Batch(()=>{foreach(var j in changes)db.Put("task"+j.uid,j);});
  return jobs;
 }
}

class Offsets{
 public string Key="";
 public long[] Off=null;
}
class Candidate{
 public string localFrom=""; public bool fixable=false;
 public Entry file;
 public Job old;
 public string rel="",status="",signature="";
 public long have;
 public object Public(){return new {rel,status,have,fixable,size=file.Size,canCopy=Regex.IsMatch(file.Digest??"","^[a-fA-F0-9]{32}$"),family=Plan.Family(rel)};}
}
class Plan{
 public string id=Guid.NewGuid().ToString("N"),root="",token="";
 public List<Candidate> rows=new List<Candidate>();
 static readonly StringComparer Ord=StringComparer.OrdinalIgnoreCase;
 public bool repair;
 public List<Job> completed=new List<Job>();
 public Dictionary<string,string> backups=new Dictionary<string,string>(Ord);
 public static string Family(string rel){
  var m=Regex.Match(rel,@"^(.+)\.part[0-9]+\.(?:exe|rar|7z|zip)$|^(.+\.(?:rar|zip|7z))\.[0-9]{3,}$",RegexOptions.IgnoreCase);
  return m.Success?(m.Groups[1].Success?m.Groups[1].Value:m.Groups[2].Value):"";
 }
 // Indices refer only to this immutable, token-bound preview. Keep the original
 // intact for re-analysis or retry. All downstream effects use this subset.
 public Plan Selected(int[] ids){
  if(ids==null||ids.Length==0)throw new IOException("請至少勾選一個檔案。");
  var selected=new HashSet<int>(ids);
  if(ids.Length>rows.Count||selected.Count!=ids.Length||selected.Any(i=>i<0||i>=rows.Count))
   throw new IOException("勾選清單有誤，請重新選取。");
  return new Plan{root=root,token=token,rows=rows.Where((r,i)=>selected.Contains(i)).ToList()};
 }
 public bool CanRepair(){
  var a=rows.Where(r=>r.status=="conflict").ToArray();
  return a.Length>0&&a.All(r=>r.fixable);
 }
 public void Backup(){
  foreach(var r in rows.Where(x=>x.status=="conflict"&&repair)){
   var p=Job.Local(root,r.rel);
   if(!r.fixable||Snapshot(p)!=r.signature||!CanMove(p))throw new IOException("原檔已變更，請重新檢查。");
   string dest=p+".bak";for(int i=2;Reserved(dest);i++)dest=p+".bak"+i;
   File.Move(p,dest);backups.Add(p,dest);
  }
 }
 public void Undo(){foreach(var x in backups)try{if(!File.Exists(x.Key))File.Move(x.Value,x.Key);}catch{}backups.Clear();}
 static bool CanMove(string p){
  return File.Exists(p)&&!File.Exists(p+".partial")&&!File.Exists(p+".ppstate")&&!File.Exists(p+".ppstate.tmp")&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
 }
 Dictionary<string,string> Folders(bool again,HashSet<string> reserved){
  var folders=new Dictionary<string,string>(Ord);
  if(repair&&!again)return folders;
  foreach(var g in rows.Where(x=>Family(x.rel)!="").GroupBy(x=>Family(x.rel),Ord)){
   if(!again&&!g.Any(x=>x.status=="conflict"))continue;
   string prefix=g.Key;string folder=prefix+" (2)";
   for(int i=3;Reserved(Job.Local(root,folder))||reserved.Any(n=>n.StartsWith(Job.Local(root,folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))||rows.Any(x=>x.rel.StartsWith(folder+"/",StringComparison.OrdinalIgnoreCase));i++)folder=prefix+" ("+i+")";
   folders[g.Key]=folder;
  }
  return folders;
 }
 public static bool Reserved(string file){
  return File.Exists(file)||Directory.Exists(file)||File.Exists(file+".partial")||File.Exists(file+".ppstate")||File.Exists(file+".ppstate.tmp");
 }
 static string[] Names(string s){return new[]{s,s+".partial",s+".ppstate",s+".ppstate.tmp"};}
 static string Stamp(string p){
  var f=new FileInfo(p);return f.Exists?f.Length+"-"+f.LastWriteTimeUtc.Ticks:"-";
 }
 public static string Snapshot(string p){return Stamp(p)+"|"+Stamp(p+".partial")+"|"+Stamp(p+".ppstate");}
 static bool ValidHash(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-fA-F]{32}\z");}
 public static bool Inspect(string file,Entry f,out long have){
  have=0;const long block=4L<<20;
  try{
   var partial=new FileInfo(file+".partial");var meta=new FileInfo(file+".ppstate");
   if(!partial.Exists||!meta.Exists||partial.Length!=f.Size||meta.Length>67108864||File.Exists(file)||(partial.Attributes&FileAttributes.ReparsePoint)!=0||(meta.Attributes&FileAttributes.ReparsePoint)!=0)return false;
   var m=Json.Read<Offsets>(File.ReadAllText(meta.FullName));var a=m.Key.Split(':');
   if(a.Length!=3||!Regex.IsMatch(a[0],"^[0-9]+$")||a[1]!=f.Size.ToString()||m.Off==null||m.Off.LongLength!=(f.Size+block-1)/block)return false;
   bool sameDigest=ValidHash(a[2])&&Ord.Equals(a[2],f.Digest);
   if(a[0]!=f.Fid&&!sameDigest)return false;
   if(ValidHash(f.Digest)&&!ValidHash(a[2]))return false;
   if(ValidHash(f.Digest)&&ValidHash(a[2])&&!sameDigest)return false;
   for(int i=0;i<m.Off.Length;i++){
    if(m.Off[i]<0||m.Off[i]>Math.Min(block,f.Size-i*block))return false;
    have+=m.Off[i];
   }
   return true;
  }catch{return false;}
 }
 public static Plan Build(string dest,string token,Entry[] files,Job[] jobs,CancellationToken cancel,Action<int> notify){
  var plan=new Plan{root=Engine.EncodeDestination(dest),token=token};
  var occupied=new HashSet<string>(Ord);
  var index=new Dictionary<string,Job>(Ord);
  var byId=new Dictionary<string,Job>(Ord);
  foreach(var j in jobs){
   if(j.direct)continue;
   try{
    string file=j.Target();
    if(j.state!="done")foreach(var x in Names(file))occupied.Add(x);
    if(!Ord.Equals(Path.GetFullPath(Path.Combine(Engine.Root,j.root)).TrimEnd('/','\\'),Path.GetFullPath(dest).TrimEnd('/','\\')))continue;
    if(j.state!="done"||!index.ContainsKey(file))index[file]=j;
    if(j.cloudid!=""&&(!byId.ContainsKey(j.cloudid)||j.state!="done"))byId[j.cloudid]=j;
   }catch{}
  }
  int k=0;
  foreach(var f in files){
   cancel.ThrowIfCancellationRequested();k++;
   if(f.Size<0||f.Folder||String.IsNullOrEmpty(f.Fid)||String.IsNullOrEmpty(f.Remote))throw new IOException("網盤清單已變更，請重新選取。");
   var row=new Candidate{file=f,rel=f.Rel};plan.rows.Add(row);
   string p=Job.Local(plan.root,f.Rel);
   Job j;index.TryGetValue(p,out j);
   Job known;
   if(j==null&&!Reserved(p)&&byId.TryGetValue(f.Fid,out known)&&known.size==f.Size&&known.state=="done"&&!Ord.Equals(known.Target(),p)&&File.Exists(known.Target())&&ValidHash(f.Digest)){
    notify(k);
    if(Job.Same(known.Target(),f,cancel)){row.signature=Snapshot(p);row.status="copy";row.localFrom=known.Target();row.have=f.Size;continue;}
   }
   bool identity=j!=null&&j.size==f.Size&&((j.cloudid==f.Fid&&!(ValidHash(j.digest)&&ValidHash(f.Digest)&&!Ord.Equals(j.digest,f.Digest)))||(ValidHash(f.Digest)&&Ord.Equals(f.Digest,j.digest)));
   if(identity&&j.state!="done")row.old=j;
   if(identity&&(j.state=="active"||j.state=="pausing"||j.state=="queued")){
    row.status="running";row.have=Math.Max(0,Math.Min(f.Size,j.bytes));continue;
   }
   row.signature=Snapshot(p);
   if(File.Exists(p)){
    if(new FileInfo(p).Length==f.Size){
     notify(k);
     bool receipt=identity&&j.state=="done"&&j.cloudid==f.Fid&&j.stamp==f.Stamp&&j.remote==f.Remote&&Ord.Equals(j.digest,f.Digest)&&ValidHash(j.localDigest)&&(f.Stamp>0||ValidHash(f.Digest));
     bool equal=Job.Same(p,receipt?new Entry{Size=f.Size,Digest=j.localDigest}:f,cancel);
     if(equal&&Snapshot(p)==row.signature){row.status="done";row.have=f.Size;continue;}
    }
    row.status="conflict";
    row.fixable=CanMove(p)&&!Names(p).Any(occupied.Contains);
   }else if(File.Exists(p+".partial")||File.Exists(p+".ppstate")){
    long have;
    if((!occupied.Contains(p)||row.old!=null)&&Inspect(p,f,out have)&&row.signature==Snapshot(p)){
     row.status="resume";row.have=have;continue;
    }
    row.status="conflict";
   }else if(row.old!=null&&row.old.bytes==0){row.status="queued";continue;}
   else if(Reserved(p)||Names(p).Any(occupied.Contains)){row.status="conflict";}
   else row.status="new";

  }
  return plan;
 }
 public List<Job> Apply(bool again,List<Job> jobs,Places places,string parent,out int skipped,out long saved,out long required){
  completed.Clear();skipped=0;saved=0;required=0;
  if(repair&&!CanRepair())throw new IOException("衝突檔案無法安全備份，請改用另存。");
  var pending=new List<Job>();
  string batch=Guid.NewGuid().ToString("N");
  string title=parent=="/"?"我的網盤":parent.Substring(parent.LastIndexOf('/')+1);
  var first=rows[0].file.Rel.Split('/')[0];
  if(rows[0].file.Rel.Contains("/")&&rows.All(x=>x.file.Rel.Split('/')[0]==first))title=first;
  long order=jobs.Count==0?0:jobs.Max(j=>j.order)+1;
  var taken=new HashSet<string>(Ord);
  foreach(var j in jobs.Where(x=>!x.direct&&x.state!="done")){try{foreach(var x in Names(j.Target()))taken.Add(x);}catch{}}
  var sets=Folders(again,taken);
  var lookup=new Dictionary<string,Recent>(StringComparer.Ordinal);
  foreach(var x in places.recent)foreach(var n in x.names){string p=x.path.TrimEnd('/')+"/"+n;if(!lookup.ContainsKey(p))lookup[p]=x;}
  foreach(var row in rows){
   var f=row.file;
   string target=Job.Local(root,row.rel);
   if(!again&&row.status!="running"&&Snapshot(target)!=row.signature)throw new IOException("本機檔案已變動，請重新分析。");
   string folder;bool separate=sets.TryGetValue(Family(row.rel),out folder);
   bool replace=repair&&row.status=="conflict"&&!again;
   if(!again&&row.status=="done"&&row.old!=null&&jobs.Contains(row.old)&&(row.old.state=="paused"||row.old.state=="error")){
    var done=row.old.Copy();done.state="done";done.bytes=f.Size;done.speed=0;done.detail="已驗證完成";done.localDigest=f.Digest;completed.Add(done);
   }
   if(!again&&!separate&&(row.status=="done"||row.status=="running")){
    if(row.status=="running"&&(row.old==null||!jobs.Contains(row.old)||row.old.state=="paused"||row.old.state=="error"))throw new IOException("任務狀態已變動，請重新分析。");
    skipped++;saved+=row.have;continue;
   }
   bool resume=!again&&!separate&&row.status=="resume";
   bool reuse=!again&&!separate&&(resume||row.status=="queued")&&row.old!=null;
   if(reuse&&(!jobs.Contains(row.old)||!(row.old.state=="paused"||row.old.state=="error")))throw new IOException("任務已更新，請重新分析。");
   if(resume){
    long count;
    if(!Inspect(target,f,out count)||count!=row.have)throw new IOException("續傳紀錄已變動，請重新分析。");
    saved+=row.have;
   }else required+=f.Size;
   Recent recent=null;string ancestor=f.Remote;
   while(ancestor.Length>0&&!lookup.TryGetValue(ancestor,out recent)){int pos=ancestor.LastIndexOf('/');if(pos<=0)break;ancestor=ancestor.Substring(0,pos);}
   var item=new Job{created=DateTime.UtcNow.Ticks,share=recent==null?"":recent.share,secret=recent==null?"":recent.secret,source=f.Rel,cloudid=f.Fid,fid=f.Fid,remote=f.Remote,dir=parent,root=root,rel=again?f.Rel:row.rel,size=f.Size,order=order++,batch=batch,title=title,stamp=f.Stamp,digest=f.Digest,adopt=resume,bytes=resume?row.have:0};
   if(separate)item.rel=folder+"/"+Path.GetFileName(row.rel);
   if(!again&&(row.status=="copy"||separate&&row.status=="done"&&ValidHash(f.Digest))){
    item.localFrom=row.status=="copy"?row.localFrom:target;saved+=f.Size;
   }
   if(reuse){
    item.uid=row.old.uid;
    if(item.share==""){item.secret=row.old.secret;item.share=row.old.share;}
   }
   string start=item.rel,path=item.Target();
   if((replace||separate||resume||reuse)&&(!reuse&&Names(path).Any(taken.Contains)||separate&&Reserved(path)))throw new IOException("目標已被使用，請重新選取。");
   if(!resume&&!reuse&&!replace&&!separate){
    for(int i=2;Reserved(path)||Names(path).Any(taken.Contains);i++){
     var ext=Path.GetExtension(start);item.rel=start.Substring(0,start.Length-ext.Length)+" ("+i+")"+ext;path=item.Target();
    }
   }
   foreach(var s in Names(path))taken.Add(s);
   pending.Add(item);
  }
  return pending;
 }
}

static class CloudEdit{
 public static bool IsEdit(string cmd){return cmd=="rename"||cmd=="relocate"||cmd=="duplicate"||cmd=="trash";}
 static bool Under(string path,string root){return path==root||path.StartsWith(root+"/",StringComparison.Ordinal);}
 public static void Check(Message m,List<Job> jobs){
  if(!IsEdit(m.cmd)||!m.confirm||m.items==null||m.items.Length==0||m.items.Length>100)throw new IOException("請選取 1 至 100 個項目並確認。");
  foreach(var f in m.items){
   if(f==null||String.IsNullOrEmpty(f.Rel)||f.Rel=="."||f.Rel==".."||f.Rel.Contains("/")||f.Rel.Contains("\\")||f.Remote!=m.dir.TrimEnd('/')+"/"+f.Rel)throw new IOException("選取的項目不在目前位置。");
   if(m.cmd!="duplicate"&&jobs.Any(j=>j.state!="done"&&(Under(j.remote,f.Remote)||Under(j.dir,f.Remote)||j.cloudid==f.Fid)))throw new IOException("選取項目含有尚未完成的下載。請等下載完成，或先從下載管理移除該任務。");
  }
 }
 public static string Map(string s,Message m){
  if(String.IsNullOrEmpty(s)||m.cmd=="duplicate")return s;
  foreach(var x in m.items)if(Under(s,x.Remote)){
   if(m.cmd=="trash")return "";
   string dest=m.cmd=="rename"?m.dir.TrimEnd('/')+"/"+m.name:m.target.TrimEnd('/')+"/"+x.Rel;
   return dest+s.Substring(x.Remote.Length);
  }
  return s;
 }
 public static void Reconcile(Message m,Places places,List<Job> jobs,Action<Job> persist){
  if(m.cmd=="duplicate")return;
  places.pins=places.pins.Select(x=>Map(x,m)).Where(x=>x!="").Distinct().ToArray();
  places.cloud=Map(places.cloud,m);if(places.cloud=="")places.cloud="/";
  var recent=new List<Recent>();
  foreach(var r in places.recent){
   var changed=r.names.Select(n=>Map(r.path.TrimEnd('/')+"/"+n,m)).Where(p=>p!="");
   foreach(var group in changed.GroupBy(p=>p.Substring(0,Math.Max(1,p.LastIndexOf('/'))))){
    recent.Add(new Recent{share=r.share,secret=r.secret,path=group.Key,when=r.when,names=group.Select(p=>p.Substring(p.LastIndexOf('/')+1)).ToArray()});
   }
  }
  places.recent=recent.Take(16).ToArray();
  foreach(var job in jobs.Where(j=>j.state=="done"&&j.remote!="")){
   string path=Map(job.remote,m);
   if(path==job.remote)continue;
   job.remote=path;
   if(path==""){job.cloudid="";job.clean=false;}
   else job.dir=path.Substring(0,Math.Max(1,path.LastIndexOf('/')));
   persist(job);
  }
 }
}
static class LocalReuse{
 public static bool Try(Job j,CancellationToken token,Action<long> progress){
  if(String.IsNullOrEmpty(j.localFrom))return false;
  string target=j.Target(),tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   if(Plan.Reserved(target))return false;
   Directory.CreateDirectory(Path.GetDirectoryName(target));
   using(var src=File.OpenRead(j.localFrom))
   using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,1048576))
   using(var h=MD5.Create()){
    if(src.Length!=j.size)return false;
    byte[] buf=new byte[1048576];int n;
    var watch=Stopwatch.StartNew();
    while((n=src.Read(buf,0,buf.Length))>0){
     token.ThrowIfCancellationRequested();
     dst.Write(buf,0,n);h.TransformBlock(buf,0,n,buf,0);
     if(progress!=null&&watch.ElapsedMilliseconds>400){progress(dst.Position);watch.Restart();}
    }
    h.TransformFinalBlock(new byte[0],0,0);
    if(dst.Length!=j.size||!String.Equals(BitConverter.ToString(h.Hash).Replace("-",""),j.digest,StringComparison.OrdinalIgnoreCase))return false;
    dst.Flush(true);
   }
   token.ThrowIfCancellationRequested();File.Move(tmp,target);return true;
  }catch(OperationCanceledException){throw;}catch{return false;}
  finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
 }
}
