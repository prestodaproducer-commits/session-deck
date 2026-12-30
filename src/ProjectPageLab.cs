// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;
namespace Sonus {
  internal sealed partial class Launcher {
    string projectPath,projectName="Untitled",lastRecovery;
    bool projectStarted;
    string recoveryNotice;
    ControllerProfile projectController;
    void SaveProjectController(){
      EnsureSampler();
      projectController=Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(padProfile));
    }
    static string LabDir {get{return Path.Combine(SampleStore.Root,"Projects");}}
    static string RecoveryPath {get{return Path.Combine(LabDir,"Recovery.labproject");}}
    static string RecentPath {get{return Path.Combine(LabDir,"Recent.json");}}
    readonly Timer recoverTimer=new Timer{Interval=5000};
    LabProject CaptureProject(){
      rememberEdit?.Invoke();EnsureSampler();
      var list=edits.Values.Where(v=>v.Hash!=null&&v.Versions.Count>0).ToList();
      var p=new LabProject{Name=projectName,Session=sessionContext,Controller=projectController??padProfile,Kit=workingKit,Pad=padSelected,Queue=transferQueue.ToArray(),Sources=list,
        Active=list.Any(v=>v.Path==labSelection?.Path)?labSelection.Path:null};
      p.Validate();return p;
    }
    void SaveRecovery(){
      if(!projectStarted||!InLab(current))return;
      var p=CaptureProject();string json=Core.Json.Serialize(p);
      if(json==lastRecovery)return;
      // Keep the previous valid graph even after an interrupted replacement.
      if(File.Exists(RecoveryPath)&&lastRecovery!=null){
        var previous=Core.Json.Deserialize<LabProject>(lastRecovery);
        previous.Validate();SampleStore.SaveJson(RecoveryPath+".previous",previous);
      }
      SampleStore.SaveJson(RecoveryPath,p);lastRecovery=json;
    }
    void StartProject(){
      if(projectStarted)return;
      projectStarted=true;
      recoverTimer.Tick+=(s,e)=>Safe(SaveRecovery);recoverTimer.Start();
      if(File.Exists(RecoveryPath))try{
        var restored=SampleStore.ReadJson<LabProject>(RecoveryPath);RestoreProject(restored,null);lastRecovery=Core.Json.Serialize(restored);
      }catch(Exception ex){
        Core.Log(ex);
        File.Copy(RecoveryPath,RecoveryPath+"."+Guid.NewGuid().ToString("N")+".saved");
        if(File.Exists(RecoveryPath+".previous")){
          try{
          var prior=SampleStore.ReadJson<LabProject>(RecoveryPath+".previous");
          RestoreProject(prior,null);SampleStore.SaveJson(RecoveryPath,prior);lastRecovery=Core.Json.Serialize(prior);
          recoveryNotice="Recovery file damaged. Previous valid project restored. Verify audio before continuing.";
          }catch(Exception priorError){
            Core.Log(priorError);
            File.Copy(RecoveryPath+".previous",RecoveryPath+"."+Guid.NewGuid().ToString("N")+".saved");
            recoveryNotice="Both recovery files were damaged. Copies were retained. Open a snapshot from Projects.";
          }
        }else recoveryNotice="Recovery file damaged. A copy was retained. Open a snapshot from Projects.";
      }
    }
    void SelectSource(EditState edit){
      labSelection=edit==null?null:new LibraryItem{Id="",Name=Path.GetFileName(edit.Path),Path=edit.Path,Hash=edit.Hash,Format=".wav",ReadOnly=true};
    }
    void RestoreProject(LabProject p,string path){
      p.Validate();
      var next=p.Sources.ToDictionary(x=>x.Path,StringComparer.OrdinalIgnoreCase);
      projectName=p.Name;projectPath=path;workingKit=p.Kit;padSelected=p.Pad;
      projectController=p.Controller;sessionContext=p.Session;
      edits=next;incomingLabRecipe=null;SelectSource(p.Active==null?null:next[p.Active]);
      transferQueue.Clear();transferQueue.AddRange(p.Queue);
      labScroll.Clear();trail.Clear();lastRecovery=null;
    }
    List<string> RecentLab(){
      if(File.Exists(RecentPath))try{return SampleStore.ReadJson<List<string>>(RecentPath)??new List<string>();}
      catch(Exception ex){Core.Log(ex);File.Copy(RecentPath,RecentPath+"."+Guid.NewGuid().ToString("N")+".saved");}
      return new List<string>();
    }
    void Remember(string path){
      var paths=RecentLab();paths.RemoveAll(x=>String.Equals(x,path,StringComparison.OrdinalIgnoreCase));paths.Insert(0,path);
      SampleStore.SaveJson(RecentPath,paths.Take(16).ToArray());
    }
    string Snapshot(){
      string path=Path.Combine(LabDir,"Snapshots",DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".labproject");
      SampleStore.SaveJson(path,CaptureProject(),false);return path;
    }
    void LoadProject(string path,bool snapshot){
      if(path==null||!Confirm("Replace the open work with this trusted Lab project? A snapshot will be kept."))return;
      bool packed=Path.GetExtension(path).Equals(".labpack",StringComparison.OrdinalIgnoreCase);
      Snapshot();
      RunSampleJob("Opening project…",token=>{
        var p=packed?LabProject.Unpack(path,token):SampleStore.ReadJson<LabProject>(path);p.Validate();return p;
      },p=>{
        RestoreProject(p,packed||snapshot?null:path);SaveRecovery();if(!snapshot)Remember(path);Navigate("Lab Projects");
      });
    }
    void SaveProject(bool saveAs){
      var p=CaptureProject();string target=projectPath;
      bool create=saveAs||target==null||(Core.Isolated&&!Core.PrivatePath(target));
      if(create){
        target=OutputPath("Save new Lab project","Lab project|*.labproject",projectName+".labproject",LabDir);
        if(target==null)return;

      }else if(!Confirm("Replace the saved project "+projectName+"?"))return;
      CommitProject(p,target,create);
    }
    void CommitProject(LabProject p,string target,bool create){
      if(!target.EndsWith(".labproject",StringComparison.OrdinalIgnoreCase))throw new IOException("Use .labproject");
      if(create)p.Name=SampleStore.ValidName(Path.GetFileNameWithoutExtension(target));
      p.Validate();SampleStore.SaveJson(target,p,!create);
      projectPath=target;projectName=p.Name;Remember(target);SaveRecovery();Navigate("Lab Projects");
    }
    void NewLabProject(string name){
      var next=new LabProject{Name=SampleStore.ValidName(name)};
      Snapshot();RestoreProject(next,null);SaveRecovery();Navigate(current);
    }
    void LabProjects(){
      Heading(projectName+"   ·   "+(projectPath??"Recovery copy"));
      Line("Automatic recovery every five seconds. Snapshots retain references. Portable packages include the edited sources and pad audio. Transfer queues stay local.");
      Actions(Do("New",()=>{
        var name=Ask("New Lab project","Name","Untitled");if(name==null||!Confirm("Start a new project? The current work will be saved as a snapshot."))return;
        NewLabProject(name);
      }),Do("Open",()=>LoadProject(ChooseFile("Open trusted project","Sample Lab|*.labproject;*.labpack",LabDir),false)),Do("Save",()=>SaveProject(false)),Do("Save As",()=>SaveProject(true)),
      Do("Snapshot",()=>message.Text="Saved "+Snapshot()),Do("Recall snapshot",()=>LoadProject(ChooseFile("Recall snapshot","Snapshot|*.labproject",Path.Combine(LabDir,"Snapshots")),true)),
      Do("Portable project",()=>PackageProject(false)));
      var p=CaptureProject();
      Line("Project controller · "+p.Controller.Name+"   ·   "+p.Controller.BankSize+" pads per bank");
      Actions(Do("Store current mapping",()=>{
        if(projectController!=null&&!Confirm("Replace this project’s controller mapping with the current one?"))return;
        SaveProjectController();SaveRecovery();Navigate(current);
      }),Do("Use project mapping",()=>{
        if(!Confirm("Replace the active private mapping with the project mapping?"))return;
        SaveController(Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(p.Controller)));
        Navigate(current);
      }));
      var refs=p.Assets().Distinct().ToArray();
      if(refs.Length>0){
        Heading("Audio references");
        var pick=Picker("Source reference");pick.Items.AddRange(refs.Select(a=>a.Item1).ToArray());pick.SelectedIndex=0;
        Actions(Do("Edit source",()=>{
          string path=refs[pick.SelectedIndex].Item1;
          if(!edits.ContainsKey(path))edits[path]=new EditState{Path=path,Hash=refs[pick.SelectedIndex].Item2};
          SelectSource(edits[path]);Navigate("Sample Lab");
        }),Do("Verify audio",()=>RunSampleJob("Checking hashes…",token=>{
          var bad=new List<string>();foreach(var a in refs)if(!File.Exists(a.Item1)||SampleStore.HashFile(a.Item1,token)!=a.Item2)bad.Add(a.Item1);return bad;
        },bad=>message.Text=bad.Count==0?"All "+refs.Length+" references verified.":bad.Count+" missing or changed · "+bad[0])),
        Do("Relink source",()=>{
          var pair=refs[pick.SelectedIndex];var file=ChooseFile("Locate identical source","WAV|*.wav");if(file==null)return;
          var copy=Core.Json.Deserialize<LabProject>(Core.Json.Serialize(p));copy.Relink(pair.Item1,pair.Item2,file);
          RestoreProject(copy,projectPath);SaveRecovery();Navigate(current);
        }));
      }
      SessionActions();
      Heading("Recent projects");
      foreach(string entry in RecentLab())ActionRow(Path.GetFileName(entry),()=>LoadProject(entry,false),560);
    }
    void PackageProject(bool queue){
      var p=Core.Json.Deserialize<LabProject>(Core.Json.Serialize(CaptureProject()));
      var target=queue?Path.Combine(LabDir,"Exports",Guid.NewGuid().ToString("N")+".labpack"):
        OutputPath("Portable Lab project","Portable Lab project|*.labpack",projectName+".labpack",LabDir);
      if(target==null)return;
      RunSampleJob("Packing verified audio…",token=>{p.Pack(target,token);return target;},path=>{
        if(queue){QueueTransfer(new[]{path});Navigate("Sample Transfer");}message.Text="Saved "+path;
      });
    }
  }
}
