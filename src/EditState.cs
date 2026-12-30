// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Threading;
using System.Linq;
using System.Collections.Generic;
namespace Sonus {
  public sealed class WarpSettings {
    public double From,To,Pitch,Strength,Swing,Step;
    public bool Repitch;
    public List<WarpAnchor> Anchors;
    internal void Apply(SampleRecipe p){
      if(!(Strength>=0&&Strength<=1&&Swing>=0&&Swing<=.48&&Step>0&&Step<=1))throw new System.IO.InvalidDataException("Invalid grid.");
      p.SourceBpm=From;p.TargetBpm=To;p.Pitch=Pitch;p.Repitch=Repitch;p.Anchors=Anchors;p.Validate();
    }
  }
  public sealed class EditState {
    public string Path,Hash,Variation="Default";
    public double Cursor,First,Last=1,ZoomA,ZoomB=1,Vertical=1,Minimum=40,Sensitivity=.6,Silence=70,Step=.5,Swing,Strength=1;
    public int Snap,Division=8;
    public bool Loop,Original;
    public Dictionary<string,SampleHistory> Versions=new Dictionary<string,SampleHistory>();
  }
  internal sealed partial class Launcher {
    Dictionary<string,EditState> edits=new Dictionary<string,EditState>(StringComparer.OrdinalIgnoreCase);
    Action rememberEdit;
    void SuggestKey(SourceSample sample,LibraryItem item){
      if(sample==null||item==null){message.Text="Open a PCM WAV first.";return;}
      RunSampleJob("Measuring tonal content…",token=>Tonal.Key(sample.Wave,token),estimate=>{
        if(estimate==null){message.Text="No reliable tonal center.";return;}
        message.Text="Estimated key · "+estimate;
        if(Confirm("Save "+estimate+" as the confirmed key for "+item.Name+"?")){
          item.Key=estimate;sampleIndex.Annotate(item);
        }
      });
    }
  }
  internal static class Tonal {
    // Accumulate pitch-class energy across nonadjacent tapered frames. Reject flat and silent spectra.
    internal static string Key(WaveFile w,CancellationToken token){
      int size=Math.Min(w.Frames,w.Rate/5);
      if(size<w.Rate/15)return null;
      int windows=Math.Min(20,Math.Max(1,w.Frames/size));
      var classes=new double[12];var frame=new double[size];
      for(int k=0;k<windows;k++){
        int at=(int)((long)(w.Frames-size)*k/Math.Max(1,windows-1));
        for(int j=0;j<size;j++)frame[j]=w.Samples[(at+j)*w.Channels]*(.5-.5*Math.Cos(2*Math.PI*j/size));
        for(int n=36;n<88;n++){
          token.ThrowIfCancellationRequested();
          double a=2*Math.Cos(2*Math.PI*440*Math.Pow(2,(n-69)/12d)/w.Rate),x=0,y=0;
          foreach(double value in frame){double next=value+a*x-y;y=x;x=next;}
          classes[n%12]+=Math.Sqrt(Math.Max(0,x*x+y*y-a*x*y))/size;
        }
      }
      double total=classes.Sum();
      if(total<.0001*windows||classes.Max()<total*.155)return null;
      var labels=new[]{"C","C#","D","D#","E","F","F#","G","G#","A","A#","B"};
      int root=Array.IndexOf(classes,classes.Max());
      if(classes[root]>.60*total)return labels[root];
      var scores=new double[24];
      for(int i=0;i<24;i++){
        int third=i<12?4:3;
        scores[i]=classes[i%12]+.88*classes[(i+third)%12]+.85*classes[(i+7)%12]-.5*classes[(i+6)%12];
      }
      int best=Array.IndexOf(scores,scores.Max());
      if(scores[best]<total*.45)return null;
      return labels[best%12]+(best<12?" major":" minor");
    }
  }
}
