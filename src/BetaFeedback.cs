// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  internal static class BetaFeedback {
    internal static readonly string[] Severities={"Low","Medium","High","Release blocker"};

    internal static string Save(string directory,string mode,string application,string severity,string description,
      string expected,string actual,bool fullscreen,Size viewport,string screenshot) {
      if(!Severities.Contains(severity)||new[]{description,expected,actual}.Any(String.IsNullOrWhiteSpace))
        throw new InvalidDataException("Enter a description, expected behavior and actual behavior.");
      var now=DateTimeOffset.UtcNow;
      string id=now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N");
      string target=Path.Combine(directory,id+".zip");
      string pending=target+".partial";
      Directory.CreateDirectory(directory);
      try {
        using(var file=new FileStream(pending,FileMode.CreateNew))
        using(var archive=new ZipArchive(file,ZipArchiveMode.Create)) {
          using(var writer=new StreamWriter(archive.CreateEntry("report.json").Open())) {
            writer.Write(Core.Json.Serialize(new {
              Schema=1, Id=id, TimeUtc=now.ToString("o"), Build=BuildIdentity.Version,
              Mode=mode, Application=application.Trim(), Severity=severity, Description=description.Trim(),
              Expected=expected.Trim(), Actual=actual.Trim(),
              Diagnostics=new { Fullscreen=fullscreen, Width=viewport.Width, Height=viewport.Height, OsVersion=Environment.OSVersion.Version.ToString() }
            }));
          }
          if(!String.IsNullOrEmpty(screenshot)) {
            using(var image=ReadScreenshot(screenshot))
            using(var pixels=new MemoryStream()) {
              image.Save(pixels,ImageFormat.Png);
              pixels.Position=0;
              using(var entry=archive.CreateEntry("screenshot.png").Open())pixels.CopyTo(entry);
            }
          }
        }
        File.Move(pending,target);
        return target;
      } finally {
        if(File.Exists(pending))File.Delete(pending);
      }
    }

    static Bitmap ReadScreenshot(string path) {
      using(var file=File.OpenRead(path)) {
        if(file.Length>12*1024*1024)throw new InvalidDataException("Choose a PNG screenshot under 12 MiB.");
        using(var reader=new BinaryReader(file)) {
          if(file.Length<33||reader.ReadUInt64()!=0x0a1a0a0d474e5089UL||
            reader.ReadUInt32()!=0x0d000000U||reader.ReadUInt32()!=0x52444849U)
            throw new InvalidDataException("Choose a valid PNG screenshot.");
          uint width=ReadPngDimension(reader), height=ReadPngDimension(reader);
          if(width==0||height==0||width>4096||height>4096)
            throw new InvalidDataException("Choose a PNG screenshot up to 4096 × 4096.");
          file.Position=0;
          try {
            using(var source=Image.FromStream(file,false,true))return new Bitmap(source);
          } catch(ArgumentException) {
            throw new InvalidDataException("Windows could not read this PNG screenshot.");
          }
        }
      }
    }

    static uint ReadPngDimension(BinaryReader reader) {
      return ((uint)reader.ReadByte()<<24)|((uint)reader.ReadByte()<<16)|((uint)reader.ReadByte()<<8)|reader.ReadByte();
    }

    internal static void Test(string output) {
      string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)),Guid.NewGuid().ToString("N"));
      try {
        Directory.CreateDirectory(folder);
        string image=Path.Combine(folder,"source.png");
        using(var bitmap=new Bitmap(32,16))bitmap.Save(image,ImageFormat.Png);
        string summary=Save(folder,"Home","",Severities[1],"Fixture","Expected","Actual",true,new Size(1280,800),null);
        string attached=Save(folder,"Home","DAW",Severities[2],"Fixture","Expected","Actual",true,new Size(1280,800),image);
        using(var archive=new ZipArchive(File.OpenRead(summary),ZipArchiveMode.Read)) {
          if(archive.Entries.Count!=1)throw new InvalidDataException("Unexpected feedback attachments.");
          using(var report=new StreamReader(archive.GetEntry("report.json").Open())) {
            var fields=Core.Json.DeserializeObject(report.ReadToEnd()) as System.Collections.Generic.Dictionary<string,object>;
            if(fields==null||fields.Count!=11||!Equals(fields["Build"],BuildIdentity.Version)||!Equals(fields["Actual"],"Actual"))
              throw new InvalidDataException("Unexpected feedback report fields.");
          }
        }
        using(var archive=new ZipArchive(File.OpenRead(attached),ZipArchiveMode.Read)) {
          if(archive.Entries.Count!=2||archive.GetEntry("screenshot.png")==null)
            throw new InvalidDataException("Screenshot attachment missing.");
        }
        string invalid=Path.Combine(folder,"invalid.png");
        File.WriteAllText(invalid,"invalid");
        try {
          Save(folder,"Home","",Severities[0],"Fixture","Expected","Actual",true,new Size(1280,800),invalid);
          throw new InvalidOperationException("Invalid screenshot was accepted.");
        } catch(InvalidDataException) { }
        if(Directory.GetFiles(folder).Length!=4)throw new InvalidOperationException("Failed export left files behind.");
        File.WriteAllText(output,"PASS local feedback bundle, build and report fields, explicit screenshot, and failed export cleanup.");
      } finally {
        if(Directory.Exists(folder)) {
          foreach(string file in Directory.GetFiles(folder))File.Delete(file);
          Directory.Delete(folder);
        }
      }
    }
  }

  internal sealed partial class Launcher {
    void ShowBetaFeedback() {
      string mode=SectionLabel(current);
      bool fullscreen=FormBorderStyle==FormBorderStyle.None;
      Size viewport=ClientSize;
      string screenshot=null;
      using(var dialog=HomeDialog("Beta Feedback & Diagnostics",650)) {
        var buttons=DialogActions(dialog);
        var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=9,Padding=new Padding(12)};
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int height in new[]{32,44,44})panel.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
        for(int i=0;i<3;i++)panel.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
        foreach(int height in new[]{46,48,44})panel.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
        var app=HomeValue("");app.MaxLength=120;app.AccessibleName="External application, optional";
        var severity=new ConsolePicker{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Severity"};
        severity.Items.AddRange(BetaFeedback.Severities);severity.SelectedIndex=1;
        var description=FeedbackText("Description");
        var expected=FeedbackText("Expected behavior");
        var actual=FeedbackText("Actual behavior");
        var status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Muted};
        var attach=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        attach.Controls.Add(MakeButton("Attach PNG…",()=>{
          using(var picker=new OpenFileDialog{Filter="PNG screenshot|*.png",Title="Select a reviewed screenshot",RestoreDirectory=true}) {
            if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
            screenshot=picker.FileName;status.Text="Screenshot selected. Remove it if it contains private information.";
          }
        },150));
        attach.Controls.Add(MakeButton("Remove screenshot",()=>{
          screenshot=null;status.Text="Screenshot removed.";
        },182));
        panel.Controls.Add(new Label{Text=mode+" · "+BuildIdentity.Version,Dock=DockStyle.Fill},0,0);
        panel.Controls.Add(HomeField("Application (optional)",app),0,1);
        panel.Controls.Add(HomeField("Severity",severity),0,2);
        panel.Controls.Add(HomeField("Description",description),0,3);
        panel.Controls.Add(HomeField("Expected behavior",expected),0,4);
        panel.Controls.Add(HomeField("Actual behavior",actual),0,5);
        panel.Controls.Add(attach,0,6);
        panel.Controls.Add(new Label{Text="Saved on this device. Review all text and any screenshot for private information before sharing.",Dock=DockStyle.Fill},0,7);
        panel.Controls.Add(status,0,8);
        dialog.Controls.Add(panel);panel.BringToFront();
        buttons.Controls.Add(KeyboardButton(dialog));
        buttons.Controls.Add(MakeButton("Save locally",()=>{
          try {
            string file=BetaFeedback.Save(Path.Combine(Core.UserData,"BetaFeedback"),mode,app.Text,
              (string)severity.SelectedItem,description.Text,expected.Text,actual.Text,fullscreen,viewport,screenshot);
            message.Text="Saved in SonusDeck BetaFeedback: "+Path.GetFileName(file);
            dialog.DialogResult=DialogResult.OK;
          } catch(InvalidDataException error) { status.Text=error.Message; }
            catch(IOException) { status.Text="Could not save the report. Check the selected screenshot and available storage."; }
            catch(UnauthorizedAccessException) { status.Text="Windows denied access to the report folder or screenshot."; }
        },150));
        buttons.Controls.Add(MakeButton("Cancel",()=>dialog.DialogResult=DialogResult.Cancel,105));
        ShowHandheldDialog(dialog);
      }
    }

    TextBox FeedbackText(string label) {
      var box=HomeValue("");box.AccessibleName=label;box.MaxLength=2000;
      box.Multiline=true;box.ScrollBars=ScrollBars.Vertical;
      return box;
    }
  }
}
