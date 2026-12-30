// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sonus {
  internal static class SampleDsp {
    internal sealed class Timeline {
      readonly IList<WarpAnchor> anchors;
      readonly double start,end,lastFrame,targetStart,targetEnd;
      readonly bool reverse;
      internal Timeline(IList<WarpAnchor> anchors,int first,int last,int frames,bool reverse){
        this.anchors=anchors;this.reverse=reverse;
        start=first/(double)frames;end=last/(double)frames;lastFrame=(last-1)/(double)frames;
        targetStart=Map(anchors,start,false);targetEnd=Map(anchors,end,false);
      }
      internal double SourceAt(double fraction){
        double frame=Math.Max(start,Math.Min(lastFrame,Map(anchors,targetStart+(targetEnd-targetStart)*fraction,true)));
        return reverse?start+lastFrame-frame:frame;
      }
      internal double PlaybackAt(double source){
        double frame=Math.Max(start,Math.Min(lastFrame,source));
        if(reverse)frame=start+lastFrame-frame;
        return (Map(anchors,frame,false)-targetStart)/(targetEnd-targetStart);
      }
    }
    internal static WaveFile Render(WaveFile wave,SampleRecipe recipe,CancellationToken token){
      return Render(wave,recipe,token,out _);
    }
    internal static WaveFile Render(WaveFile wave,SampleRecipe recipe,CancellationToken token,out Timeline timeline){
      recipe.Validate();
      int first=Math.Min(wave.Frames-1,(int)Math.Round(wave.Frames*recipe.Start));
      int last=Math.Min(wave.Frames,Math.Max(first+1,(int)Math.Round(wave.Frames*recipe.End)));
      if(recipe.Silence>0){
        while(first+1<last&&Quiet(wave,first,recipe.Silence)){if((first&16383)==0)token.ThrowIfCancellationRequested();first++;}
        while(last>first+1&&Quiet(wave,last-1,recipe.Silence)){if((last&16383)==0)token.ThrowIfCancellationRequested();last--;}
      }
      int channels=recipe.Channels==0?wave.Channels:recipe.Channels;
      var anchors=new List<WarpAnchor>{new WarpAnchor()};
      anchors.AddRange(recipe.Anchors);anchors.Add(new WarpAnchor{Source=1,Target=1});
      timeline=new Timeline(anchors,first,last,wave.Frames,recipe.Reverse);
      double start=first/(double)wave.Frames,end=last/(double)wave.Frames;
      double targetStart=Map(anchors,start,false),targetEnd=Map(anchors,end,false);
      double ratio=recipe.TargetBpm>0&&recipe.SourceBpm>0?recipe.SourceBpm/recipe.TargetBpm:1;
      double pitch=Math.Pow(2,recipe.Pitch/12);
      double proposed=wave.Frames*(targetEnd-targetStart)*ratio/(recipe.Repitch?pitch:1);
      if(proposed*channels*2>WaveFile.MaxBytes-112)throw new InvalidDataException("Render exceeds the 32 MiB PCM limit. Shorten the region or reduce stretching.");
      int frames=Math.Max(1,(int)Math.Round(proposed));
      var samples=new float[frames*channels];
      bool granular=!recipe.Repitch&&(recipe.Anchors.Count>0||Math.Abs(ratio-1)>0.0001||recipe.Pitch!=0);
      // Two Hann-windowed grains overlap at 50%. Anchors position grain centers.
      int hop=Math.Max(16,wave.Rate/80);
      double gain=Math.Pow(10,recipe.Gain/20);
      float max=0;
      double grain=first,nextGrain=first;
      for(int frame=0;frame<frames;frame++){
        if((frame&4095)==0)token.ThrowIfCancellationRequested();
        double position=!granular&&recipe.Anchors.Count==0&&frames==last-first?first+frame:Input(anchors,targetStart,targetEnd,frames,frame,wave.Frames,first,last);
        int center=frame/hop*hop;
        double phase=(frame-center)/(double)hop;
        double blend=(1-Math.Cos(Math.PI*phase))*0.5;
        double a=position,b=position;
        if(granular){
          if(frame==center){
            grain=nextGrain;
            double target=Input(anchors,targetStart,targetEnd,frames,center+hop,wave.Frames,first,last);
            nextGrain=Align(wave,grain,target,hop,pitch,first,last,recipe.Reverse);
          }
          a=grain+(frame-center)*pitch;
          b=nextGrain+(frame-center-hop)*pitch;
        }
        for(int ch=0;ch<channels;ch++){
          float value=Read(wave,a,first,last,ch,channels,recipe.Reverse);
          if(granular)value=(float)(value*(1-blend)+Read(wave,b,first,last,ch,channels,recipe.Reverse)*blend);
          samples[frame*channels+ch]=value;max=Math.Max(max,Math.Abs(value));
        }
      }
      if(recipe.Normalize&&max>0)gain/=max;
      var fadeIn=recipe.FadeIn*frames;var fadeOut=recipe.FadeOut*frames;
      for(int frame=0;frame<frames;frame++){
        if((frame&4095)==0)token.ThrowIfCancellationRequested();
        double envelope=Math.Min(fadeIn==0?1:Math.Min(1,frame/fadeIn),fadeOut==0?1:Math.Min(1,(frames-1-frame)/fadeOut));
        for(int ch=0;ch<channels;ch++){
          int i=frame*channels+ch;samples[i]=(float)Math.Max(-1,Math.Min(1,samples[i]*gain*envelope));
        }
      }
      return RateConvert.Apply(new WaveFile(samples,wave.Rate,channels),recipe.OutputRate,token);
    }
    // Match the overlap near each target without changing the anchor timeline.
    // Both channels share one alignment. Silence and weak matches keep the nominal position.
    static double Align(WaveFile w,double prior,double target,int hop,double pitch,int first,int last,bool reverse){
      int stride=Math.Max(1,hop/39),radius=hop/2;
      if(last-first<hop||target>=last+radius)return target;
      Func<double,double> score=offset=>{
        double cross=0,a2=0,b2=0;
        for(int i=stride;i<hop;i+=stride){
          double a=prior+i*pitch,b=target+offset+(i-hop)*pitch;
          if(a<first||a>=last||b<first||b>=last)continue;
          for(int c=0;c<w.Channels;c++){
            double x=Read(w,a,first,last,c,w.Channels,reverse),y=Read(w,b,first,last,c,w.Channels,reverse);
            cross+=x*y;a2+=x*x;b2+=y*y;
          }
        }
        return a2*b2<1e-14?0:cross/Math.Sqrt(a2*b2);
      };
      int coarse=Math.Max(1,w.Rate/12000);
      int best=0;double value=score(0);
      for(int pass=0;pass<2;pass++){
        int start=pass==0?-radius:best-coarse,end=pass==0?radius:best+coarse;
        for(int j=start;j<=end;j+=pass==0?coarse:1){
          double match=score(j)-.001*Math.Abs(j)/(double)radius;
          if(match>value){value=match;best=j;}
        }
      }
      if(value<.65)return target;
      double l=score(best-1),m=score(best),r=score(best+1),curvature=2*m-l-r;
      double fraction=curvature>1e-9?Math.Max(-.5,Math.Min(.5,.5*(r-l)/curvature)):0;
      return target+best+fraction;
    }
    internal static double Map(IList<WarpAnchor> anchors,double value,bool inverse){
      int lo=0,hi=anchors.Count-1;
      while(hi-lo>1){int mid=(lo+hi)/2;if((inverse?anchors[mid].Target:anchors[mid].Source)<=value)lo=mid;else hi=mid;}
      var left=anchors[lo];var right=anchors[hi];
      double a=inverse?left.Target:left.Source,b=inverse?right.Target:right.Source;
      double c=inverse?left.Source:left.Target,d=inverse?right.Source:right.Target;
      return c+(value-a)/(b-a)*(d-c);
    }
    static double Input(IList<WarpAnchor> anchors,double start,double end,int frames,int position,int sourceFrames,int first,int last){
      if(position<0)return first+position;
      if(position>=frames)return last+position-frames;
      return sourceFrames*Map(anchors,start+(end-start)*position/frames,true);
    }
    static float Read(WaveFile wave,double at,int first,int last,int channel,int channels,bool reverse){
      at=Math.Max(first,Math.Min(last-1,at));
      if(reverse)at=first+last-1-at;
      int a=(int)at,b=Math.Min(last-1,a+1);
      return (float)(Frame(wave,a,channel,channels)*(1-at+a)+Frame(wave,b,channel,channels)*(at-a));
    }
    static float Frame(WaveFile wave,int frame,int channel,int channels){
      int i=frame*wave.Channels;
      if(channels==1&&wave.Channels==2)return (wave.Samples[i]+wave.Samples[i+1])*0.5f;
      return wave.Samples[i+Math.Min(channel,wave.Channels-1)];
    }
    static bool Quiet(WaveFile wave,int frame,double threshold){
      for(int ch=0;ch<wave.Channels;ch++)if(Math.Abs(wave.Samples[frame*wave.Channels+ch])>threshold)return false;
      return true;
    }
    internal static double[] ChopBoundaries(SampleRecipe recipe){
      return new[]{recipe.Start}.Concat(recipe.Chops.Where(x=>x>recipe.Start&&x<recipe.End)).Concat(new[]{recipe.End}).ToArray();
    }
    internal static List<double> Detect(WaveFile wave,bool silence,double sensitivity,double minimumMs,double silenceMs,CancellationToken token,double start=0,double finish=1){
      int window=Math.Max(1,wave.Rate/200),quietWindows=0;
      float previous=0,adaptive=0;
      var hits=new List<double>();
      int first=(int)Math.Ceiling(wave.Frames*start),stop=(int)Math.Floor(wave.Frames*finish);
      int gap=(int)(wave.Rate*minimumMs/1000),last=first;
      for(int frame=first;frame<stop;frame+=window){
        token.ThrowIfCancellationRequested();
        int end=Math.Min(stop,frame+window);
        float peak=0;
        for(int i=frame*wave.Channels;i<end*wave.Channels;i++)peak=Math.Max(peak,Math.Abs(wave.Samples[i]));
        bool hit;
        if(silence){
          bool quiet=peak<sensitivity;
          hit=!quiet&&quietWindows*5>=silenceMs;
          quietWindows=quiet?quietWindows+1:0;
        }else{
          float rise=Math.Max(0,peak-previous);
          hit=rise>Math.Max((1-sensitivity)*0.25+0.005,adaptive*(3-2*sensitivity));
          adaptive=adaptive*0.95f+rise*0.05f;previous=peak;
        }
        if(hit&&frame-last>=gap&&frame>first&&stop-frame>=gap){
          hits.Add(frame/(double)wave.Frames);last=frame;
          if(hits.Count==63)break;
        }
      }
      return hits;
    }
    internal static double EstimateBpm(WaveFile wave,CancellationToken token){
      int window=Math.Max(1,wave.Rate/100);
      int count=Math.Min(6000,wave.Frames/window);
      if(count<220)return 0;
      var flux=new double[count];
      double previous=0,total=0;
      for(int i=0;i<count;i++){
        token.ThrowIfCancellationRequested();
        double peak=0;
        for(int j=i*window*wave.Channels;j<(i+1)*window*wave.Channels;j++)peak=Math.Max(peak,Math.Abs(wave.Samples[j]));
        flux[i]=Math.Max(0,peak-previous);previous=peak;total+=flux[i]*flux[i];
      }
      if(total<0.0001)return 0;
      double best=0;int period=0;
      for(int lag=30;lag<=150;lag++){
        double correlation=0;
        for(int i=lag;i<count;i++)correlation+=flux[i]*flux[i-lag];
        if(correlation>best){best=correlation;period=lag;}
      }
      return best<total*0.10?0:Math.Round(60d*wave.Rate/(window*period),1);
    }
    internal static void SetLoop(WaveFile wave,SampleRecipe recipe,double left,double right){
      int first=(int)Math.Round(recipe.Start*wave.Frames),last=(int)Math.Round(recipe.End*wave.Frames);
      if(recipe.Silence>0){
        while(first+1<last&&Quiet(wave,first,recipe.Silence))first++;
        while(last>first+1&&Quiet(wave,last-1,recipe.Silence))last--;
      }
      int a=(int)Math.Round(left*wave.Frames),b=(int)Math.Round(right*wave.Frames);
      if(a<first||b>last||a>=b)throw new InvalidOperationException("Select at least one frame inside the trimmed region.");
      if(recipe.Reverse){int prior=a;a=first+last-b;b=first+last-prior;}
      var map=new List<WarpAnchor>{new WarpAnchor()};
      map.AddRange(recipe.Anchors);map.Add(new WarpAnchor{Source=1,Target=1});
      Func<int,double> target=i=>Map(map,i/(double)wave.Frames,false);
      double start=target(first),width=target(last)-start;
      recipe.LoopStart=(target(a)-start)/width;recipe.LoopEnd=(target(b)-start)/width;
    }
    internal static List<double> EqualCuts(SampleRecipe r,int division,double seconds,double minMs){
      if((r.End-r.Start)*seconds*1000+1e-9<division*minMs)
        throw new InvalidOperationException("Reduce the division count or minimum slice length.");
      return Enumerable.Range(1,division-1).Select(i=>r.Start+(r.End-r.Start)*i/division).ToList();
    }
    internal static double Grid(double value,double step,double swing){
      if(step<=0)return value;
      long n=(long)Math.Round(value/step);
      double best=value,distance=Double.PositiveInfinity;
      for(long i=Math.Max(0,n-1);i<=n+1;i++){
        double p=(i+((i&1)==1?swing:0))*step;
        if(Math.Abs(p-value)<distance){best=p;distance=Math.Abs(p-value);}
      }
      return Math.Max(0,Math.Min(1,best));
    }
    internal static double Zero(WaveFile wave,double point){
      int center=Math.Max(1,Math.Min(wave.Frames-1,(int)(point*wave.Frames)));
      for(int delta=0;delta<=wave.Rate/200;delta++){
        int a=center-delta,b=center+delta;
        if(Crosses(wave,a))return a/(double)wave.Frames;
        if(Crosses(wave,b))return b/(double)wave.Frames;
      }
      return point;
    }
    static bool Crosses(WaveFile wave,int at){
      if(at<1||at>=wave.Frames)return false;
      return Math.Sign(wave.Samples[at*wave.Channels])!=Math.Sign(wave.Samples[(at-1)*wave.Channels]);
    }
  }
}
