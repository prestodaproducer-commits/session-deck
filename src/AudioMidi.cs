// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Sonus {
  public sealed class AudioMidiProfile {
    public string Name {get;set;}
    public string Driver {get;set;}
    public string AudioOutput {get;set;}
    public string MidiInput {get;set;}
    public string MidiOutput {get;set;}
    public string Alias {get;set;}
    public string Rate {get;set;}
    public string Buffer {get;set;}
    public int Channel {get;set;}
    public bool Favorite {get;set;}
    public int? LearnedControl {get;set;}
    public int? TargetControl {get;set;}
  }

  internal sealed partial class Launcher {
    Midi.Route midiRoute;
    Timer midiActivity;
    static readonly string[] AudioMidiTemplates={"Portable Speakers","Headphones","USB Audio Interface","Wireless MIDI","Network MIDI","Docked Studio","Performance"};

    void AudioMidiControls() {
      Heading("Audio and MIDI profiles");
      string[] drivers=new[]{"WASAPI Shared","WASAPI Exclusive"}.Concat(Audio.Asio()).Distinct().ToArray();
      var profiles=prefs.AudioMidi??(prefs.AudioMidi=new List<AudioMidiProfile>());
      var profileList=new ConsolePicker {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Audio and MIDI profile"};
      var ordered=profiles.OrderByDescending(p=>p.Favorite).ThenBy(p=>p.Name).ToArray();
      var names=ordered.Select(p=>p.Name).Concat(AudioMidiTemplates.Where(n=>!profiles.Any(p=>p.Name==n))).ToArray();
      profileList.Items.AddRange(names);
      profileList.SelectedIndex=Math.Max(0,Array.IndexOf(names,prefs.SelectedAudioMidi));
      Cards(320,48).Controls.Add(profileList);
      Line("Profiles remember host settings and MIDI selections. Set the audio driver, output and buffer in the host before playing or recording.");
      var cards=Cards(224,48);
      Func<string,IEnumerable<string>,ConsolePicker> picker=(label,options)=>{
        var control=new ConsolePicker {DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=label};
        control.Items.Add(label);
        control.Items.AddRange(options.Where(n=>!String.IsNullOrWhiteSpace(n)).Distinct().ToArray());
        control.SelectedIndex=0;
        cards.Controls.Add(control);
        return control;
      };
      var driver=picker("Audio driver",drivers);
      var outputs=Audio.Endpoints(0);
      var audioOut=picker("Audio output",outputs);
      var rate=picker("Sample rate",new[]{"44100","48000"});
      var buffer=picker("Buffer samples",new[]{"128","256","512","1024"});
      var midiIn=picker("MIDI input",Midi.Inputs());
      var midiOut=picker("MIDI output",Midi.Outputs());
      var channel=picker("All MIDI channels",Enumerable.Range(1,16).Select(x=>x.ToString()));
      string alias="";
      int? learned=null,target=null;
      Action load=()=>{
        var p=profiles.FirstOrDefault(x=>x.Name==profileList.Text);
        alias=p==null?"":p.Alias;
        learned=p==null?null:p.LearnedControl;
        target=p==null?null:p.TargetControl;
        var focusriteOutput=outputs.FirstOrDefault(IsFocusrite);
        var focusriteDriver=drivers.FirstOrDefault(d=>IsFocusrite(d)&&d.IndexOf("ASIO",StringComparison.OrdinalIgnoreCase)>=0);
        bool external=profileList.Text=="USB Audio Interface";
        string suggestedDriver=external&&focusriteOutput!=null&&focusriteDriver!=null?focusriteDriver:"WASAPI Shared";
        ProfileChoice(driver,p==null?suggestedDriver:p.Driver);
        ProfileChoice(audioOut,p==null?(external?focusriteOutput:Audio.Default(false)):p.AudioOutput);
        ProfileChoice(rate,p==null?null:p.Rate);
        ProfileChoice(buffer,p==null?null:p.Buffer);
        ProfileChoice(midiIn,p==null?null:p.MidiInput);
        ProfileChoice(midiOut,p==null?null:p.MidiOutput);
        ProfileChoice(channel,p==null?null:p.Channel.ToString());
        if(p!=null&&!String.IsNullOrWhiteSpace(alias)) message.Text="MIDI alias  "+alias;
      };
      profileList.SelectedIndexChanged+=(s,e)=>load();
      load();
      Func<ConsolePicker,string> value=p=>p.SelectedIndex>0?p.Text:null;
      Func<string,bool,AudioMidiProfile> snapshot=(name,favorite)=>new AudioMidiProfile {
        Name=name,Favorite=favorite,Driver=value(driver),AudioOutput=value(audioOut),Rate=value(rate),Buffer=value(buffer),
        MidiInput=value(midiIn),MidiOutput=value(midiOut),Channel=channel.SelectedIndex,Alias=alias,
        LearnedControl=learned,TargetControl=target
      };
      Action<AudioMidiProfile> save=p=>{
        profiles.RemoveAll(x=>String.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase));
        profiles.Add(p);prefs.SelectedAudioMidi=p.Name;Core.Save(prefs);Navigate("Audio");
      };
      Actions(Do("Save profile",()=>{
        var prior=profiles.FirstOrDefault(x=>x.Name==profileList.Text);
        save(snapshot(profileList.Text,prior!=null&&prior.Favorite));
      }),Do("Rename or save copy",()=>{
        string name=Ask("Audio and MIDI profile","Profile name",profileList.Text);
        if(String.IsNullOrWhiteSpace(name))return;
        name=name.Trim();
        var previous=profiles.FirstOrDefault(x=>x.Name==profileList.Text);
        if(profiles.Any(x=>x!=previous&&String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))
          throw new InvalidOperationException("Choose a unique profile name.");
        if(previous!=null)profiles.Remove(previous);
        save(snapshot(name,previous!=null&&previous.Favorite));
      }),Do("Toggle favorite",()=>{
        var previous=profiles.FirstOrDefault(x=>x.Name==profileList.Text);
        save(snapshot(profileList.Text,previous==null||!previous.Favorite));
      }),Do("MIDI alias",()=>{
        var chosen=Ask("MIDI alias","Optional profile label for your controller",alias??"");
        if(chosen!=null){alias=chosen.Trim();message.Text=alias.Length==0?"Alias cleared. Save the profile.":"Alias set. Save the profile.";}
      }));
      Heading("MIDI monitor and routing");
      var statusPanel=Cards(640,64);
      var status=Metric(statusPanel,"MIDI activity",Theme.Cyan);
      status.Size=new Size(Px(630),Px(55));
      status.Read("No route active");
      var rt=FindMidiTool("rtpMIDI");
      var loop=FindMidiTool("loopMIDI");
      Line("Network MIDI  ·  "+(rt==null?"rtpMIDI unavailable":"rtpMIDI installed")+"  /  virtual MIDI  ·  "+(loop==null?"loopMIDI unavailable":"loopMIDI installed"));
      Actions(Do("Monitor input",()=>StartMidiRoute(value(midiIn),null,channel.SelectedIndex,status)),
        Do("Start MIDI route",()=>StartMidiRoute(value(midiIn),value(midiOut),channel.SelectedIndex,status,true,learned,target)),
        Do("Stop MIDI route",()=>{StopMidiRoute();status.Read("No route active");}),
        Do("MIDI panic",()=>{
          if(midiRoute!=null&&midiRoute.Forwarding){midiRoute.Panic();return;}
          if(value(midiOut)==null)throw new InvalidOperationException("Select the MIDI output to silence.");
          Midi.Panic(value(midiOut));
        }));
      Actions(Do("Learn last MIDI CC",()=>{
        if(midiRoute==null||!midiRoute.LastControl.HasValue)
          throw new InvalidOperationException("Monitor a MIDI input and move a controller before learning it.");
        var control=midiRoute.LastControl.Value;
        string chosen=Ask("Map MIDI CC "+control,"Destination CC from 0 to 119",(target??control).ToString());
        if(chosen==null)return;
        int number;
        if(!int.TryParse(chosen,out number)||number<0||number>119)
          throw new InvalidOperationException("Enter a destination CC between 0 and 119.");
        learned=control;target=number;
        message.Text="CC "+control+" will map to "+number+" on the next route. Save the profile to keep it.";
      }),Do("Clear CC mapping",()=>{
        learned=null;target=null;message.Text="Mapping cleared for the next route. Save the profile to keep the change.";
      }));
      Actions(Do("rtpMIDI setup",()=>OpenMidiTool(rt,"https://www.tobias-erichsen.de/software/rtpmidi.html")),
        Do("loopMIDI setup",()=>OpenMidiTool(loop,"https://www.tobias-erichsen.de/software/loopmidi.html")),
        Do("Bluetooth LE pairing",()=>Core.Open("ms-settings:bluetooth")),
        Do("Driver and MIDI guide",()=>Core.Open(Path.Combine(Core.Root,"docs","AUDIO-MIDI.md"))));
      Line("One route at a time. Select distinct endpoints and remove any return route in the host. Pair BLE devices in Windows, then refresh MIDI ports.");
      AttachMidiStatus(statusPanel,status);
    }
    static bool IsFocusrite(string name) {
      return new[]{"Focusrite","Scarlett","Clarett","Vocaster"}.Any(v=>name.IndexOf(v,StringComparison.OrdinalIgnoreCase)>=0);
    }
    static string FindMidiTool(string name) {
      foreach(var folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}) {
        var path=Path.Combine(folder,"Tobias Erichsen",name,name+".exe");
        if(File.Exists(path))return path;
      }
      return null;
    }
    static void OpenMidiTool(string file,string source) { Core.Open(file??source); }
    static void ProfileChoice(ConsolePicker control,string text) {
      int index=String.IsNullOrEmpty(text)?-1:control.Items.IndexOf(text);
      if(index<0&&!String.IsNullOrEmpty(text)) {
        // Keep disconnected devices in the saved recipe. Opening a route checks Windows again.
        index=control.Items.Add(text);
      }
      control.SelectedIndex=Math.Max(0,index);
    }
    void StartMidiRoute(string input,string output,int channel,MetricCard status,bool forward=false,int? learned=null,int? target=null) {
      if(input==null||(forward&&output==null))throw new InvalidOperationException("Select the MIDI ports before starting.");
      StopMidiRoute();
      midiRoute=new Midi.Route(input,output,channel,learned,target);
      if(midiActivity==null) {
        midiActivity=new Timer {Interval=15};
        midiActivity.Tick+=(s,e)=>{
          try {if(midiRoute!=null)midiRoute.Drain();}
          catch(Exception error){StopMidiRoute();message.Text=error.Message;Core.Log(error);}
        };
        FormClosed+=(s,e)=>{StopMidiRoute();midiActivity.Dispose();};
      }
      midiActivity.Start();
      status.Read(output==null?"Monitoring MIDI input":"Forwarding channel messages");
    }
    void AttachMidiStatus(Control parent,MetricCard status) {
      var display=new Timer {Interval=250};
      display.Tick+=(s,e)=>{
        if(midiRoute==null)return;
        uint word=midiRoute.Last;
        status.Read(String.Format("Received {0}  /  sent {1}  /  dropped {2}  /  last {3:X2} {4:X2} {5:X2}",
          midiRoute.Received,midiRoute.Sent,midiRoute.Dropped,word&255,(word>>8)&255,(word>>16)&255));
      };
      parent.Disposed+=(s,e)=>display.Dispose();
      display.Start();
    }
    void StopMidiRoute() {
      if(midiActivity!=null)midiActivity.Stop();
      if(midiRoute!=null){midiRoute.Dispose();midiRoute=null;}
    }
  }
}
