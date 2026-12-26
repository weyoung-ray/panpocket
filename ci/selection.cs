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
   var first=new Entry{Rel="set.part1.rar",Remote="/",Size=11,Fid="1",ShareId="1abcde",ProtectedCode="test-secret"};
   var second=new Entry{Rel="set.part2.rar",Remote="/",Size=13,Fid="2",ShareId="1abcde",ProtectedCode="test-secret"};
   Require(!Json.Write(first).Contains("test-secret"));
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
    Require(restored.direct&&restored.share=="1abcde"&&restored.secret=="test-secret"&&restored.cloudid=="s1abcde.2.0");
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
   File.WriteAllText(path2+".ppstate",Json.Write(new Offsets{Key=second.Identity()+":13:",Off=new long[]{5}}));
   long have;
   Require(Plan.Inspect(path2,second,out have)&&have==5);
   second.ShareId="1other";Require(!Plan.Inspect(path2,second,out have));
   Console.WriteLine("Selection, repair, resume and preference tests passed");
  }finally{Directory.Delete(folder,true);}
 }
}
