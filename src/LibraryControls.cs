// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

namespace Sonus {
  internal sealed partial class Launcher {
    static readonly string[] SortLabels={"Name A–Z","Name Z–A","Recently added","Recently used","Favorites first","Category","Most used","Highest rating","Recently auditioned","Recently edited","Recently exported"};
    ComboBox SortPicker(string scope,int count=6){
      var picker=Picker("Sort "+scope);
      picker.Items.AddRange(SortLabels.Take(count).Cast<object>().ToArray());
      int sort; prefs.Sorts.TryGetValue(scope,out sort);
      picker.SelectedIndex=Math.Max(0,Math.Min(count-1,sort));
      picker.SelectedIndexChanged+=(s,e)=>Safe(()=>{prefs.Sorts[scope]=picker.SelectedIndex;Core.Save(prefs);});
      return picker;
    }
    static bool Matches(Entry e,string query){
      return String.IsNullOrEmpty(query)||e.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||e.Detail.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
    }
    static IEnumerable<Entry> SortEntries(IEnumerable<Entry> values,int sort,Func<Entry,bool> favorite,Func<Entry,int> recent){
      switch(sort){
        case 1:return values.OrderByDescending(e=>e.Name,StringComparer.CurrentCultureIgnoreCase);
        case 2:return values.OrderByDescending(e=>File.Exists(e.Path)?File.GetCreationTimeUtc(e.Path):DateTime.MinValue);
        case 3:return values.OrderBy(e=>recent(e)<0?Int32.MaxValue:recent(e));
        case 4:return values.OrderByDescending(favorite).ThenBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase);
        case 5:return values.OrderBy(e=>e.Category).ThenBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase);
        default:return values.OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase);
      }
    }
    sealed class EntryPages {
      readonly Launcher owner;
      readonly ListBox list;
      readonly int size;
      Entry[] entries=new Entry[0];
      int page;
      readonly Label count;
      internal EntryPages(Launcher owner,ListBox list,int size){
        this.owner=owner;this.list=list;this.size=size;
        count=owner.Line("");
        owner.Actions(Do("Previous results",()=>Show(page-1)),Do("Next results",()=>Show(page+1)));
      }
      internal void Set(IEnumerable<Entry> source){
        entries=source.ToArray();Show(page);
      }
      void Show(int index){
        page=Math.Max(0,Math.Min(Math.Max(0,(entries.Length-1)/size),index));
        owner.Filter(list,entries.Skip(page*size).Take(size),"");
        count.Text=entries.Length==0?"0 results":String.Format("{0}–{1} of {2}",page*size+1,Math.Min(entries.Length,(page+1)*size),entries.Length);
      }
    }
    void EntryMenu(ListBox results,Action refresh,Action<Entry> favorite){
      var menu=new SessionMenu {BackColor=Theme.Surface,ForeColor=Ink,Font=Theme.Body};
      menu.Items.Add("Toggle favorite",null,(s,e)=>Safe(()=>{
        var entry=results.SelectedItem as Entry;if(entry==null)return;favorite(entry);refresh();
      }));
      menu.Items.Add("Information",null,(s,e)=>{var entry=results.SelectedItem as Entry;if(entry!=null)message.Text=entry.Detail;});
      menu.Opening+=(s,e)=>e.Cancel=results.SelectedItem==null;
      results.ContextMenuStrip=menu;results.Disposed+=(s,e)=>menu.Dispose();
    }
    string ChooseFolder(string description,string initial=null){
      using(var picker=new FolderBrowserDialog{Description=description,ShowNewFolderButton=!Core.Isolated}){
        if(!String.IsNullOrEmpty(initial)&&Directory.Exists(initial))picker.SelectedPath=initial;
        return picker.ShowDialog(this)==DialogResult.OK?picker.SelectedPath:null;
      }
    }
    string ChooseFile(string title,string filter,string initial=null){
      using(var picker=new OpenFileDialog{Title=title,Filter=filter,CheckFileExists=true,RestoreDirectory=true}){if(Directory.Exists(initial))picker.InitialDirectory=initial;return picker.ShowDialog(this)==DialogResult.OK?picker.FileName:null;}
    }
    string OutputPath(string title,string filter,string filename,string initial=null){
      using(var picker=new SaveFileDialog{Title=title,Filter=filter,FileName=filename,OverwritePrompt=false,AddExtension=true,RestoreDirectory=true}){
        if(Directory.Exists(initial))picker.InitialDirectory=initial;
        return picker.ShowDialog(this)==DialogResult.OK?picker.FileName:null;
      }
    }
    static NumericUpDown Number(decimal minimum,decimal maximum,decimal value,int decimals=0){
      return new NumericUpDown{Minimum=minimum,Maximum=maximum,DecimalPlaces=decimals,Value=Math.Min(maximum,Math.Max(minimum,value)),
        Increment=decimals>0?0.1m:1m,Height=36,BackColor=Surface,ForeColor=Ink,Font=Theme.Body};
    }
    static TextBox Field(string text){return new TextBox{Text=text??"",BackColor=Surface,ForeColor=Ink,Font=Theme.Medium,BorderStyle=BorderStyle.FixedSingle};}
    static ComboBox Options(string[] strings,int selected){
      var box=new ConsolePicker{Font=Theme.Body,ItemHeight=48};box.Items.AddRange(strings);
      if(strings.Length>0)box.SelectedIndex=Math.Max(0,Math.Min(strings.Length-1,selected));return box;
    }
    bool FormFields(string title,Action apply,params Tuple<string,Control>[] fields){
      using(var dialog=new Form{Icon=Icon,Text=title,BackColor=Dark,ForeColor=Ink,Font=Theme.Body,FormBorderStyle=FormBorderStyle.FixedDialog,
        StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(Px(500),Math.Min(Px(575),Px(100+fields.Length*59))),MinimizeBox=false,MaximizeBox=false}){
        var rows=Grid(2,2);rows.Padding=new Padding(Px(12));rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        rows.RowStyles.Add(new RowStyle(SizeType.Percent,100));rows.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(66)));
        var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
        var table=new TableLayoutPanel{ColumnCount=2,Dock=DockStyle.Top,AutoSize=true,Margin=Padding.Empty};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,54));
        for(int i=0;i<fields.Length;i++){
          var item=fields[i];table.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(58)));
          table.Controls.Add(new Label{Text=item.Item1,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,i);
          item.Item2.Dock=DockStyle.Fill;item.Item2.AccessibleName=item.Item1;table.Controls.Add(item.Item2,1,i);
        }
        scroll.Controls.Add(table);rows.Controls.Add(scroll,0,0);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        var ok=MakeButton("Apply",()=>dialog.DialogResult=DialogResult.OK,130);
        var cancel=MakeButton("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,130);
        actions.Controls.Add(ok);actions.Controls.Add(cancel);actions.Controls.Add(KeyboardButton(dialog));
        rows.Controls.Add(actions,0,1);dialog.Controls.Add(rows);dialog.AcceptButton=ok;dialog.CancelButton=cancel;
        if(ShowHandheldDialog(dialog)!=DialogResult.OK)return false;
        Safe(apply);return true;
      }
    }
    static Tuple<string,Control> FieldOf(string label,Control field){return Tuple.Create(label,field);}
    Audio.SampleMixer sampleAudio;
    Audio.SampleMixer SampleAudio {get{return sampleAudio??(sampleAudio=new Audio.SampleMixer(prefs.NativeAudioVolume,prefs.NativeAudioMuted){Backend=prefs.LabBackend??"Shared",Driver=prefs.LabDriver,Pair=prefs.LabPair,Device=prefs.LabOutput,QueueMs=Math.Max(10,Math.Min(40,prefs.LabBuffer))});}}
    void StopPreview(){if(sampleAudio!=null)sampleAudio.StopAll();}
    CancellationTokenSource pageJobs;
    CancellationTokenSource activeSampleJob;
    async void RunSampleJob<T>(string description,Func<CancellationToken,T> action,Action<T> complete,bool indexing=false){
      if(activeSampleJob!=null){message.Text="A sample operation is already running. Use Cancel operation first.";return;}
      var page=pageJobs;
      var operation=CancellationTokenSource.CreateLinkedTokenSource(page==null?CancellationToken.None:page.Token);
      activeSampleJob=operation;message.Text=description;
      try{
        var result=await SampleJobs.Process(action,operation.Token,indexing);
        if(!IsDisposed&&pageJobs==page&&!operation.IsCancellationRequested){message.Text="";complete(result);}
      }catch(OperationCanceledException){if(!IsDisposed&&pageJobs==page)message.Text="Canceled.";}
      catch(Exception error){Core.Log(error);if(!IsDisposed&&pageJobs==page)message.Text=error.Message;}
      finally{if(activeSampleJob==operation)activeSampleJob=null;operation.Dispose();}
    }
    static void CopyAudio(string source,string output,CancellationToken token){
      SampleStore.Atomic(output,stream=>{
        using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read)){
          var buffer=new byte[65536];int count;
          while((count=input.Read(buffer,0,buffer.Length))!=0){token.ThrowIfCancellationRequested();stream.Write(buffer,0,count);}
        }
      },false,token);
    }
  }
}
