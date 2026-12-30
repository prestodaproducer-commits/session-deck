// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace Sonus {
  internal sealed partial class Launcher {
    readonly List<string> transferQueue=new List<string>();
    static int CopyBatch(IEnumerable<string> paths,string folder,CancellationToken token){
      int count=0;
      foreach(string input in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
        token.ThrowIfCancellationRequested();
        string name=Path.GetFileNameWithoutExtension(input),extension=Path.GetExtension(input);
        for(int i=0;i<1000;i++){
          string output=Path.Combine(folder,name+(i==0?"":"-"+i)+extension);
          if(File.Exists(output)){if(i==999)throw new IOException("No free copy name for "+name);continue;}
          try{CopyAudio(input,output,token);count++;break;}
          catch(IOException){if(!File.Exists(output)||i==999)throw;}
        }
      }
      return count;
    }
    static DataObject FileDrop(IEnumerable<string> files){
      var values=new StringCollection();values.AddRange(files.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
      if(values.Count==0)throw new InvalidOperationException("There are no online files in the transfer queue.");
      var data=new DataObject();data.SetFileDropList(values);return data;
    }
    void QueueTransfer(IEnumerable<string> files){
      foreach(var path in files.Where(File.Exists)){

        if(!transferQueue.Contains(path,StringComparer.OrdinalIgnoreCase))transferQueue.Add(path);
      }
    }
    void SendSelection(LibraryItem selected){
      var paths=SelectedLibraryItems(selected).Where(i=>!i.Missing).Select(i=>i.Path).ToArray();
      if(paths.Length==0){message.Text="Mark one or more online samples first.";return;}
      QueueTransfer(paths);Navigate("Sample Transfer");
    }
    string TransferFolder {get{return prefs.TransferFolder??Path.Combine(Core.Projects,"Transfers");}}
    void TransferPage(){
      EnsureSampler();
      Heading("Send to the queue");
      Actions(Do("Selected samples",()=>SendSelection(librarySelection)),Do("Current kit",()=>{
        var path=Path.Combine(LabDir,"Exports","Kit-"+Guid.NewGuid().ToString("N")+".sonuskit");
        var kit=workingKit;var profile=padProfile;
        RunSampleJob("Collecting kit audio…",token=>{KitStore.WritePackage(kit,profile,sampleIndex,path,token);return path;},file=>{QueueTransfer(new[]{file});Navigate(current);});
      }),Do("Controller map",()=>{
        var path=Path.Combine(LabDir,"Exports","Mapping-"+Guid.NewGuid().ToString("N")+".sonuscontroller");
        SampleStore.SaveJson(path,padProfile,false);QueueTransfer(new[]{path});Navigate(current);
      }),Do("Project",()=>PackageProject(true)),Do("Host WAV / SFZ",ExportKit));
      Heading("Transfer queue");
      var list=Results("Queued files",184);
      var pager=new EntryPages(this,list,4);
      Action refresh=()=>pager.Set(transferQueue.Select(path=>new Entry(Path.GetFileName(path),File.Exists(path)?path:"Offline · "+path,path)));
      refresh();
      var drag=new TransferGrip{Width=Px(360),Height=Px(53),Text="Hold or drag files to a visible target",ForeColor=Ink,BackColor=Surface,FlatStyle=FlatStyle.Flat};
      drag.AccessibleName="Windows drag handle";
      drag.Payload=()=>FileDrop(transferQueue);
      drag.Status=notice=>message.Text=notice;
      drag.Tag=360;body.Controls.Add(drag);
      Actions(Do("Library",()=>Navigate("Sound Library")),Do("Copy Windows file payload",()=>{
        Clipboard.SetDataObject(FileDrop(transferQueue),true);message.Text="File references copied. Paste in Explorer or a compatible importer.";
      }),Do("Drop copies in transfer folder",()=>CopyTransfer(TransferFolder)),Do("Copy to project folder",()=>{
        var folder=ChooseFolder("Choose a DAW project or sample folder",prefs.ExportFolder);if(folder!=null)CopyTransfer(folder);
      }),Do("Open transfer folder",()=>{Core.CheckOutput(TransferFolder);Directory.CreateDirectory(TransferFolder);Core.Open(TransferFolder);}),Do("Configure folders",SetSampleFolders),
        Do("Remove selected",()=>{var entry=list.SelectedItem as Entry;if(entry!=null){transferQueue.Remove(entry.Path);refresh();}}),
        Do("Clear queue",()=>{transferQueue.Clear();refresh();}));
      Actions(Do("Import Windows file payload",()=>{
        if(!Clipboard.ContainsFileDropList()){message.Text="Copy files in Windows first.";return;}
        ImportAudio(Clipboard.GetFileDropList().Cast<string>().ToArray());
      }),Do("Choose destination",ChooseTransferDestination),Do("Workspace",()=>Navigate("Workspace")),
        Do("Cancel operation",()=>{if(activeSampleJob!=null)activeSampleJob.Cancel();}));
      Line("Drop only on a destination that accepts Windows file drops. A successful drop still needs playback verification in the destination.");
    }
    void CopyTransfer(string folder){
      var files=transferQueue.Where(File.Exists).ToArray();
      if(files.Length==0){message.Text="There are no online files in the transfer queue.";return;}
      RunSampleJob("Copying transfer files…",token=>CopyBatch(files,folder,token),count=>message.Text=count+" copied to "+folder);
    }
    void ChooseTransferDestination(){
      var available=apps.Where(a=>a.Installed&&new[]{"Ableton","FL Studio","Reason","Koala","Maschine","Audacity"}.Any(n=>a.Name.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
      var destinations=Options(new[]{"Transfer folder","Other project folder"}.Concat(available.Select(a=>a.Name+
        (String.IsNullOrEmpty(a.Version)?"":" "+a.Version)+" · open for manual import")).ToArray(),0);
      FormFields("Choose transfer destination",()=>{
        int selection=destinations.SelectedIndex;
        if(selection==0)CopyTransfer(TransferFolder);
        else if(selection==1){var folder=ChooseFolder("Choose import or project folder",prefs.ExportFolder);if(folder!=null)CopyTransfer(folder);}
        else{
          var app=available[selection-2];
          var files=transferQueue.Where(File.Exists).ToArray();
          if(files.Length==0){message.Text="There are no online files in the transfer queue.";return;}
          string folder=TransferFolder;
          RunSampleJob("Preparing manual import folder…",token=>CopyBatch(files,folder,token),count=>{
            LaunchApp(app);message.Text=count+" files copied. In "+app.Name+", browse to the Session Deck transfer folder and import.";
          });
        }
      },FieldOf("Destination",destinations));
    }
  }
  internal sealed class TransferGrip : Button {
    internal Func<DataObject> Payload;
    internal Action<string> Status;
    readonly Timer hold=new Timer{Interval=360};
    Point origin;
    bool armed,dragging;
    internal TransferGrip(){
      hold.Tick+=(s,e)=>{hold.Stop();if(armed)Text="Keep holding and move to drag";};
    }
    protected override void OnMouseDown(MouseEventArgs e){
      base.OnMouseDown(e);
      if(e.Button!=MouseButtons.Left)return;origin=e.Location;armed=true;Capture=true;hold.Start();
    }
    protected override void OnMouseMove(MouseEventArgs e){
      base.OnMouseMove(e);
      if(!armed||dragging||Math.Max(Math.Abs(e.X-origin.X),Math.Abs(e.Y-origin.Y))<12)return;
      armed=false;dragging=true;hold.Stop();Capture=false;
      try{
        var result=DoDragDrop(Payload(),DragDropEffects.Copy);
        Status(result==DragDropEffects.Copy?"Windows target accepted the file drop. Check its import and playback.":"Drag canceled or the target did not accept it.");
      }catch(Exception error){Core.Log(error);Status(error.Message);}
      finally{dragging=false;Reset();}
    }
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Reset();}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture&&!dragging)Reset();}
    void Reset(){armed=false;hold.Stop();Text="Hold or drag files to a visible target";}
    protected override void Dispose(bool disposing){if(disposing)hold.Dispose();base.Dispose(disposing);}
  }
}
