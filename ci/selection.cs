using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

class SelectionTest {
 static void Require(bool ok){ if(!ok)throw new Exception("Selection test failed"); }
 static void Main(){
  var prefs=new Preferences{revision=2,threads=12};
  prefs.Bound();Require(prefs.smart&&prefs.threads==16&&prefs.parallel==2);
  var custom=new Preferences{revision=2,threads=12,smart=false};
  custom.Bound();Require(!custom.smart&&custom.threads==12);
  var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
  try{
   var places=new Places{recent=new[]{new Recent{path="/PanPocket/sample (2)",names=new[]{"sample"}}}};
   foreach(var dir in new[]{"/PanPocket/sample (2)","/PanPocket/sample (2)/sample","/PanPocket/sample (2)/sample/sub"}){
    const string remote="/PanPocket/sample (2)/sample/sub/1.rar";
    var entry=new Entry{Fid="42",Rel=remote.Substring(dir.Length+1),Remote=remote,Size=5};
    entry.KeepFolder(dir,places);
    Require(entry.Rel=="sample/sub/1.rar"&&entry.Remote==remote);
   }
   foreach(var dir in new[]{"/","/sample"}){
    var entry=new Entry{Fid="42",Rel=dir=="/"?"sample/1.rar":"1.rar",Remote="/sample/1.rar",Size=5};
    entry.KeepFolder(dir,places);
    var plan=Plan.Build(folder,"folders",new[]{entry},new Job[0],CancellationToken.None,n=>{});
    var job=plan.Selected(new[]{0}).Apply(false,new List<Job>(),places,dir,out _,out _,out _)[0];
    Require(job.Target()==Path.Combine(folder,"sample","1.rar")&&job.remote==entry.Remote);
   }
   var active=new Job{root=folder,rel="folder with spaces/part.rar",state="active"};
   var dest=active.Target();
   Require(active.ExplorerArguments().Contains("folder with spaces")&&Directory.Exists(Path.GetDirectoryName(dest)));
   File.WriteAllText(dest+".partial","a");
   Require(active.ExplorerArguments()=="/select,\""+dest+".partial\"");
   File.Move(dest+".partial",dest);
   active.state="done";
   Require(active.ExplorerArguments()=="/select,\""+dest+"\"");
   Console.WriteLine("Original folder and Explorer target tests passed");
   var first=new Entry{Rel="set.part1.rar",Remote="/set.part1.rar",Size=11,Fid="1"};
   var second=new Entry{Rel="set.part2.rar",Remote="/set.part2.rar",Size=13,Fid="2"};
   foreach(var state in new[]{"active","queued","paused","error","done"}){
    var legacy=new Job{direct=true,state=state,remote="/old",share="1abcde",cloudid="s1abcde.2.0"};
    legacy.Restore();
    Require(legacy.state==(state=="done"?"done":"error")&&legacy.remote==""&&legacy.cloudid==""&&legacy.share=="1abcde");
   }
   var path=Path.Combine(folder,first.Rel);
   File.WriteAllText(path,"existing");
   var p=Plan.Build(folder,"preview",new[]{first,second},new Job[0],CancellationToken.None,n=>{});
   Require(p.CanRepair());
   foreach(var bad in new[]{new int[0],new[]{-1},new[]{2},new[]{0,0}}){
    try{p.Selected(bad);throw new Exception("Invalid selection accepted");}catch(IOException){}
   }
   var subset=p.Selected(new[]{1});
   Require(!subset.CanRepair()&&p.rows.Count==2);
   int skipped;long saved,need;
   foreach(var again in new[]{false,true}){
    var a=subset.Apply(again,new List<Job>(),new Places(),"/",out skipped,out saved,out need);
    Require(a.Count==1&&a[0].fid=="2"&&need==13&&saved==0&&skipped==0);
    var restored=Json.Read<Job>(Json.Write(a[0]));
    Require(!restored.direct&&restored.remote==second.Remote&&restored.cloudid=="2");
    if(!again)Require(restored.rel==second.Rel);
   }
   var path2=Path.Combine(folder,second.Rel);
   File.WriteAllText(path2,"another");
   p=Plan.Build(folder,"repair",new[]{first,second},new Job[0],CancellationToken.None,n=>{}).Selected(new[]{1});
   p.repair=true;
   p.Apply(false,new List<Job>(),new Places(),"/",out skipped,out saved,out need);
   p.Backup();
   Require(File.Exists(path)&&!File.Exists(path+".bak")&&File.Exists(path2+".bak"));
   p.Undo();
   File.Delete(path2);
   File.WriteAllBytes(path2+".partial",new byte[13]);
   File.WriteAllText(path2+".ppstate",Json.Write(new Offsets{Key=second.Fid+":13:",Off=new long[]{5}}));
   long have;
   Require(Plan.Inspect(path2,second,out have)&&have==5);
   second.Fid="3";Require(!Plan.Inspect(path2,second,out have));
   Console.WriteLine("Selection, repair, resume and preference tests passed");
  }finally{Directory.Delete(folder,true);}
 }
}
