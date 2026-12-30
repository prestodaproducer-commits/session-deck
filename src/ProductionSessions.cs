// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using CancellationToken = System.Threading.CancellationToken;

namespace Sonus {
  public sealed class ProductionSession {
    public string Name {get;set;}
    public bool Favorite {get;set;}
    public string Notes {get;set;}
    public string Daw {get;set;}
    public string Project {get;set;}
    public string Instrument {get;set;}
    public string FirmwareProfile {get;set;}
    public string Routing {get;set;}
    public string[] LibraryRoots {get;set;}
    public string[] PreferredApplications {get;set;}
    public string Kit {get;set;}
    public string Controller {get;set;}
    public WorkspacePreset Split {get;set;}
    public long LastRestored {get;set;}

    internal const string Filter="Session Deck production session|*.sonussession";
    static readonly string[] ProjectExtensions={".als",".flp",".reason",".rns",".mmp",".mmpz",".rpp"};
    const int Limit=32768;
    internal ProductionSession Copy(){return Core.Json.Deserialize<ProductionSession>(Core.Json.Serialize(this));}

    static void LocalPath(string path,params string[] extensions) {
      if(path==null)return;
      if(!Regex.IsMatch(path,@"\A[A-Za-z]:\\[^""<>|?*:\x00-\x1f]+\z")||
        !String.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase)||
        !extensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase))
        throw new InvalidDataException("Choose a local file with a supported extension.");
    }
    internal void Validate() {
      PortableSettings.Label(Name,80,true);
      foreach(var label in new[]{Daw,Instrument,FirmwareProfile,Routing})
        PortableSettings.Label(label,260);
      ValidateList(LibraryRoots,32);
      ValidateList(PreferredApplications,8);
      if(Notes!=null&&(Notes.Length>2000||Notes.Any(c=>Char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t')))
        throw new InvalidDataException("Session notes support up to 2,000 characters.");
      if(Project!=null&&Daw==null)throw new InvalidDataException("Choose a DAW for the project.");
      LocalPath(Project,ProjectExtensions);
      LocalPath(Kit,".json",".sonuskit");
      LocalPath(Controller,".json",".sonuscontroller");
      if(Split!=null) {
        if(Split.Schema!=1||Split.Percent<25||Split.Percent>75||!Launcher.WorkspacePages.Contains(Split.SonusPage)||
          Split.Left==null||Split.Right==null||String.Equals(Split.Left,Split.Right,StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException("Choose a valid Split View configuration.");
        foreach(string pane in new[]{Split.Left,Split.Right})
          if(pane!="@SONUS")LocalPath(pane,".exe");
      }
    }
    static void ValidateList(string[] values,int limit) {
      if(values==null)return;
      if(values.Length>limit||values.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=values.Length)
        throw new InvalidDataException("This session contains too many or duplicate selections.");
      foreach(string value in values)PortableSettings.Label(value,260,true);
    }
    internal static bool IsDaw(MusicApp app) {
      return AppExtensions(app).Any(extension=>ProjectExtensions.Contains(extension,StringComparer.OrdinalIgnoreCase));
    }
    internal static bool AcceptsProject(MusicApp app,string path) {
      if(path==null)return false;
      string extension=Path.GetExtension(path);
      return ProjectExtensions.Contains(extension,StringComparer.OrdinalIgnoreCase)&&
        AppExtensions(app).Contains(extension,StringComparer.OrdinalIgnoreCase);
    }
    static IEnumerable<string> AppExtensions(MusicApp app) {
      return (app.Extensions??"").Split(',').Select(extension=>"."+extension.Trim().TrimStart('.'));
    }
    internal static ProductionSession Parse(string json) {
      var envelope=PortableSettings.Fields(PortableSettings.Document(json,Limit),"schemaVersion","session");
      var keys=typeof(ProductionSession).GetProperties().Select(property=>property.Name).ToArray();
      var values=PortableSettings.Fields(PortableSettings.Field(envelope,"session"),keys);
      foreach(var value in values) {
        if(value.Key=="Split") {
          if(value.Value!=null) {
            var split=PortableSettings.Fields(value.Value,"Schema","Left","Right","SonusPage","Percent","Vertical");
            if(split.Count!=6||split.Any(item=>item.Key=="Vertical"?!(item.Value is bool):
              item.Key=="Schema"||item.Key=="Percent"?!(item.Value is int):!(item.Value is string)))
              throw new InvalidDataException("A Split View field has the wrong type.");
          }
        } else if(value.Key=="LibraryRoots"||value.Key=="PreferredApplications") {
          var items=value.Value as object[];
          if(value.Value!=null&&(items==null||items.Any(item=>!(item is string))))
            throw new InvalidDataException("Session selections must be an array of names.");
        } else if(value.Key=="Favorite"?!(value.Value is bool):
          value.Key=="LastRestored"?!(value.Value is int)&&!(value.Value is long):
          value.Value!=null&&!(value.Value is string))throw new InvalidDataException("A production session field has the wrong type.");
      }
      var session=Core.Json.ConvertToType<ProductionSession>(values);
      session.LastRestored=0;
      session.Validate();
      return session;
    }
    internal void Export(string path) {
      var copy=Copy();
      copy.LastRestored=0;
      var document=new {schemaVersion=1,session=copy};
      Parse(Core.Json.Serialize(document));
      SampleStore.SaveJson(path,document,false);
    }

    internal static ProductionSession Import(string path){return Parse(PortableSettings.Read(path,Limit));}
  }

  // ProductionSession schema and parser from Session Deck. Recall Lab resources here
  // without launching a host, opening a DAW project or changing Windows routing.
  internal sealed partial class Launcher {
    ProductionSession sessionContext;
    void SessionActions(){
      Heading("Production Sessions");
      Actions(Do("Open session",()=>{
        string file=ChooseFile("Open trusted production session",ProductionSession.Filter,LabDir);
        if(file==null)return;
        var session=ProductionSession.Import(file);
        if(!Confirm("Recall "+session.Name+" in the private workspace? The current project will be snapshotted. External applications stay closed."))return;
        Snapshot();
        var project=Core.Json.Deserialize<LabProject>(Core.Json.Serialize(CaptureProject()));
        RunSampleJob("Verifying session references…",token=>{
          project.Session=session;
          if(session.Kit!=null){
            project.Kit=Path.GetExtension(session.Kit).Equals(".sonuskit",StringComparison.OrdinalIgnoreCase)?
              KitStore.ReadPackage(session.Kit,token):SampleStore.ReadJson<SonusKit>(session.Kit);
            project.Pad=0;
            if(project.Kit==null)throw new InvalidDataException("Invalid session kit.");
            project.Kit.Validate();
            foreach(var sound in project.Samples())KitStore.Source(sound,sampleIndex,token);
          }
          if(session.Controller!=null){
            project.Controller=SampleStore.ReadJson<ControllerProfile>(session.Controller);
            if(project.Controller==null)throw new InvalidDataException("Invalid session mapping.");
          }
          project.Validate();
          var ids=sampleIndex.Locations().Where(x=>x.Enabled&&session.LibraryRoots!=null&&session.LibraryRoots.Contains(x.Id)&&x.Resolve()!=null).Select(x=>x.Id).ToArray();
          return ids;
        },ids=>RecallSession(project,ids));
      }),Do("Save session",()=>{
        var file=OutputPath("Save new production session",ProductionSession.Filter,projectName+".sonussession",LabDir);
        if(file==null)return;
        SaveSessionReferences(file);
        message.Text="Saved session references. Keep its kit and controller files beside it.";
      }),Do("Apply saved split",()=>{
        if(sessionContext?.Split==null)throw new InvalidOperationException("No split saved in this session.");
        ApplyWorkspace(sessionContext.Split);
      }));
      if(sessionContext!=null){
        Line(String.Join(" · ",new[]{sessionContext.Name,sessionContext.Daw,sessionContext.Project,sessionContext.Instrument,sessionContext.FirmwareProfile,sessionContext.Routing}.Concat(sessionContext.PreferredApplications??new string[0]).Where(x=>!String.IsNullOrEmpty(x))));
        if(!String.IsNullOrEmpty(sessionContext.Notes))Line(sessionContext.Notes);
      }
    }
    void RecallSession(LabProject project,string[] ids){
      project.Validate();
      var session=project.Session;
      var notices=new List<string>();
      var route=(prefs.AudioMidi??new List<AudioMidiProfile>()).FirstOrDefault(x=>x.Name==session.Routing);
      if(session.Routing!=null&&route==null)notices.Add("Routing profile unavailable");
      if(ids.Length<(session.LibraryRoots?.Length??0))notices.Add("Some indexed folders are offline");
      if(session.Project!=null&&!File.Exists(session.Project))notices.Add("DAW project offline");
      if(ids.Length>0)prefs.LibraryView=new LibraryQuery{Locations=ids};
      if(route!=null)prefs.SelectedAudioMidi=route.Name;
      Core.Save(prefs);
      RestoreProject(project,null);
      if(session.Controller!=null)SaveController(Core.Json.Deserialize<ControllerProfile>(Core.Json.Serialize(project.Controller)));
      SaveRecovery();Navigate("Lab Projects");
      message.Text="Session recalled privately. "+String.Join(" · ",notices);
    }
    void SaveSessionReferences(string file){
      var session=sessionContext?.Copy()??new ProductionSession();
      session.Name=SampleStore.ValidName(Path.GetFileNameWithoutExtension(file));
      session.Routing=prefs.SelectedAudioMidi;
      var query=prefs.LibraryView;
      session.LibraryRoots=query.Locations??(query.Location==null?null:new[]{query.Location});
      if(workspace.Right!=""&&workspace.Left!=workspace.Right)session.Split=workspace;
      session.Kit=Path.ChangeExtension(file,"kit.json");
      session.Controller=Path.ChangeExtension(file,"sonuscontroller");
      session.Validate();EnsureSampler();
      if(new[]{file,session.Kit,session.Controller}.Any(p=>File.Exists(p)||Directory.Exists(p)))
        throw new IOException("Choose a new session name. Existing files are protected.");
      if(!String.Equals(Path.GetExtension(file),".sonussession",StringComparison.OrdinalIgnoreCase))
        throw new IOException("Use .sonussession for the session document.");
      workingKit.Validate();(projectController??padProfile).Validate();
      bool wroteKit=false,wroteMap=false;
      try{
        SampleStore.SaveJson(session.Kit,workingKit,false);wroteKit=true;
        SampleStore.SaveJson(session.Controller,projectController??padProfile,false);wroteMap=true;
        session.Export(file);
      }catch{
        if(wroteMap)File.Delete(session.Controller);
        if(wroteKit)File.Delete(session.Kit);
        throw;
      }
      sessionContext=session;SaveRecovery();
    }
  }
}
