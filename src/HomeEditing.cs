// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  internal sealed partial class Launcher {
    Form HomeDialog(string name,int height){
      return new Form{Icon=Icon,Text=name,StartPosition=FormStartPosition.CenterParent,Width=580,Height=height,
        FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,
        BackColor=Theme.Canvas,ForeColor=Ink,Font=Theme.Body,AutoScaleMode=AutoScaleMode.Dpi};
    }
    FlowLayoutPanel DialogActions(Form dialog){
      var buttons=new FlowLayoutPanel {Height=60,Dock=DockStyle.Bottom,Padding=new Padding(8,3,8,4),WrapContents=false};
      dialog.Controls.Add(buttons);
      return buttons;
    }
    void EditHome(){
      var draft=Core.Json.Deserialize<HomeLayout>(Core.Json.Serialize(HomePrefs));
      using(var dialog=HomeDialog("Edit Home",610)){
        var buttons=DialogActions(dialog);
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,Padding=new Padding(14),RowCount=6};
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,50));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,20));
        var choices=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,BackColor=Theme.Surface,ForeColor=Ink,AccessibleName="Home section order and visibility"};
        var landing=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Default landing section"};
        var size=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Home tile size"};
        landing.Items.AddRange(sections);
        size.Items.AddRange(new object[]{"Compact","Standard","Large"});
        Action populate=()=>{
          choices.Items.Clear();
          foreach(string row in draft.Sections)choices.Items.Add(row,!draft.Hidden.Contains(row));
          if(choices.Items.Count>0)choices.SelectedIndex=0;
          landing.SelectedItem=sections.Contains(draft.Landing)?draft.Landing:"Home";
          size.SelectedItem=draft.TileSize;
        };
        populate();
        var arrows=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
        Action<int> move=by=>{
          int index=choices.SelectedIndex,to=index+by;
          if(index<0||to<0||to>=choices.Items.Count)return;
          string row=(string)choices.Items[index];bool shown=choices.GetItemChecked(index);
          choices.Items.RemoveAt(index);choices.Items.Insert(to,row);choices.SetItemChecked(to,shown);choices.SelectedIndex=to;
        };
        arrows.Controls.Add(MakeButton("Move up",()=>move(-1),155));
        arrows.Controls.Add(MakeButton("Move down",()=>move(1),155));
        panel.Controls.Add(new Label{Text="Arrange and show sections",AutoSize=true},0,0);
        panel.Controls.Add(choices,0,1);panel.Controls.Add(arrows,0,2);
        panel.Controls.Add(HomeField("Default landing section",landing),0,3);
        panel.Controls.Add(HomeField("Tile size",size),0,4);
        dialog.Controls.Add(panel);panel.BringToFront();
        buttons.Controls.Add(MakeButton("Save",()=>{
          draft.Sections=choices.Items.Cast<string>().ToList();
          draft.Hidden=draft.Sections.Where((name,index)=>!choices.GetItemChecked(index)).ToList();
          draft.Landing=(string)landing.SelectedItem;draft.TileSize=(string)size.SelectedItem;
          draft.Validate();prefs.Home=draft;SaveHome();dialog.DialogResult=DialogResult.OK;
        },100));
        buttons.Controls.Add(MakeButton("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,105));
        buttons.Controls.Add(MakeButton("Reset to Defaults",()=>{
          var initial=new HomeLayout();
          draft.Sections=initial.Sections;draft.Hidden=initial.Hidden;draft.Landing=initial.Landing;draft.TileSize=initial.TileSize;populate();
        },175));
        if(ShowHandheldDialog(dialog)==DialogResult.OK){movingFavorites=false;Navigate("Home");}
      }
    }
    Control HomeField(string label,Control input){
      var row=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
      row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,165));
      row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      row.Controls.Add(new Label {Text=label,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,0);
      input.Dock=DockStyle.Fill;row.Controls.Add(input,1,0);
      return row;
    }
    TextBox HomeValue(string value){
      return new TextBox {Text=value??"",BackColor=Theme.Surface,ForeColor=Ink,MaxLength=1024,Margin=new Padding(4,9,4,4)};
    }
    void EditTile(HomeTile item){
      HomeTileStyle initial;HomePrefs.Styles.TryGetValue(item.Key,out initial);
      var rename=HomeValue(initial==null?item.Name:initial.Name);
      var icon=HomeValue(initial==null?null:initial.Icon);
      var collection=HomeValue(initial==null?null:initial.Collection);
      EditHomeFields("Customize tile",new[]{"Display name","PNG or JPEG icon","Collection"},new Control[]{rename,icon,collection},()=>{
        string path=icon.Text.Trim();
        if(path!=""&&!File.Exists(path))throw new FileNotFoundException("Choose an existing image file.");
        HomePrefs.Styles[item.Key]=new HomeTileStyle{Name=rename.Text.Trim(),Icon=path,Collection=collection.Text.Trim()};
        if(!String.IsNullOrWhiteSpace(collection.Text)&&!Favorite(item.Key))prefs.Favorites.Add(item.Key);
        SaveHome();
      },()=>BrowseHomeFile("Images|*.png;*.jpg;*.jpeg",icon));
    }
    void EditShortcut(HomeShortcut prior){
      var name=HomeValue(prior==null?null:prior.Name);
      var destination=HomeValue(prior==null?null:prior.Target);
      var arguments=HomeValue(prior==null?null:prior.Arguments);
      var folder=HomeValue(prior==null?null:prior.Folder);
      var icon=HomeValue(prior==null?null:prior.Icon);
      var category=HomeValue(prior==null?null:prior.Category);
      string id=prior==null?Guid.NewGuid().ToString("N"):prior.Id;
      var pin=new CheckBox{Text="Pin to Favorites",ForeColor=Ink,Checked=prior==null||Favorite(FavoriteKey("shortcut",id))};
      EditHomeFields(prior==null?"Add shortcut":"Edit shortcut",new[]{"Display name","File or folder","Launch arguments","Working folder","PNG or JPEG icon","Category","Favorite"},
       new Control[]{name,destination,arguments,folder,icon,category,pin},()=>{
        string target=destination.Text.Trim();
        string work=folder.Text.Trim(),img=icon.Text.Trim();
        if(String.IsNullOrWhiteSpace(name.Text))throw new IOException("Enter a display name.");
        if(!Path.IsPathRooted(target)||(!Directory.Exists(target)&&!Core.IsExecutable(target)&&
          !(File.Exists(target)&&(ProjectTypes.ContainsKey(Path.GetExtension(target))||new[]{".carxp",".fwsc"}.Contains(Path.GetExtension(target),StringComparer.OrdinalIgnoreCase)))))
            throw new IOException("Choose an existing executable, local folder, DAW project, Carla project, or firmware file.");
        if(work!=""&&!Directory.Exists(work))throw new DirectoryNotFoundException("The working folder does not exist.");
        if(img!=""&&!File.Exists(img))throw new FileNotFoundException("The icon file does not exist.");
        if(!Core.IsExecutable(target)&&(work!=""||arguments.TextLength>0))throw new IOException("Arguments and working folder apply to executables.");
        var item=new HomeShortcut{Id=id,Name=name.Text.Trim(),Target=target,Arguments=arguments.Text,Folder=work,Icon=img,Category=category.Text.Trim()};
        ApplyShortcut(item,pin.Checked);
      },()=>BrowseHomeFile("Applications and projects|*.exe;*.als;*.flp;*.reason;*.rns;*.carxp;*.fwsc",destination));
    }
    void ApplyShortcut(HomeShortcut item,bool pin){
      var previous=HomePrefs.Shortcuts.FindIndex(shortcut=>shortcut.Id==item.Id);
      if(previous>=0)HomePrefs.Shortcuts[previous]=item;
      else HomePrefs.Shortcuts.Add(item);
      string key=FavoriteKey("shortcut",item.Id);
      if(pin&&!Favorite(key))prefs.Favorites.Add(key);
      if(!pin)prefs.Favorites.Remove(key);
      SaveHome();
    }
    void EditHomeFields(string caption,string[] labels,Control[] values,Action save,Action browse){
      using(var dialog=HomeDialog(caption,labels.Length*57+138)){
        var buttons=DialogActions(dialog);
        var form=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=labels.Length+1,Padding=new Padding(12)};
        for(int i=0;i<labels.Length;i++){
          form.RowStyles.Add(new RowStyle(SizeType.Percent,100));
          if(values[i] is TextBox)values[i].AccessibleName=labels[i];
          form.Controls.Add(HomeField(labels[i],values[i]),0,i);
        }
        var error=new Label {AutoSize=true,ForeColor=Theme.Violet};
        form.Controls.Add(error,0,labels.Length);
        dialog.Controls.Add(form);form.BringToFront();
        buttons.Controls.Add(MakeButton("Save",()=>{
          try{save();dialog.DialogResult=DialogResult.OK;}
          catch(Exception issue){error.Text=issue.Message;}
        },100));
        buttons.Controls.Add(MakeButton("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,100));
        buttons.Controls.Add(MakeButton("Browse…",browse,118));
        buttons.Controls.Add(KeyboardButton(dialog));
        if(ShowHandheldDialog(dialog)==DialogResult.OK)Navigate("Home");
      }
    }
    void BrowseHomeFile(string filter,TextBox target){
      using(var picker=new OpenFileDialog {Filter=filter,CheckFileExists=true})
        if(picker.ShowDialog(this)==DialogResult.OK)target.Text=picker.FileName;
    }
  }
}
