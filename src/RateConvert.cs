// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Threading;

namespace Sonus {
  internal static class RateConvert {
    // 512 fractional phases with windowed sinc interpolation and a lower cutoff during decimation.
    internal static WaveFile Apply(WaveFile wave,int rate,CancellationToken token,int bits=16){
      if(rate==0||rate==wave.Rate)return wave;
      if(rate<8000||rate>192000)throw new InvalidDataException("Invalid target rate.");
      double factor=(double)rate/wave.Rate;
      int frames=Math.Max(1,(int)Math.Round(wave.Frames*factor)),ch=wave.Channels;
      if((long)frames*ch*(bits/8)>WaveFile.MaxBytes-112)throw new InvalidDataException("Shorten this render to fit a 32 MiB PCM WAV.");
      double cutoff=Math.Min(1,factor)*.95;
      int half=(int)Math.Ceiling(16/cutoff);
      var phases=new float[512][];
      for(int p=0;p<512;p++){
        var w=phases[p]=new float[half*2];
        double sum=0;
        for(int k=0;k<w.Length;k++){
          double x=k-half+1-p/512d,y=x*Math.PI*cutoff;
          sum+=w[k]=(float)((x==0?1:Math.Sin(y)/y)*(.5+.5*Math.Cos(Math.PI*x/half)));
        }
        for(int k=0;k<w.Length;k++)w[k]/=(float)sum;
      }
      var output=new float[frames*ch];
      for(int i=0;i<frames;i++){
        if((i&1023)==0)token.ThrowIfCancellationRequested();
        double t=i/factor;
        int first=(int)t-half+1;
        var w=phases[(int)((t-(int)t)*512)];
        for(int c=0;c<ch;c++){
          double sum=0;
          for(int j=0;j<w.Length;j++)sum+=wave.Samples[Math.Min(wave.Frames-1,Math.Max(0,first+j))*ch+c]*w[j];
          output[i*ch+c]=(float)Math.Max(-1,Math.Min(1,sum));
        }
      }
      return new WaveFile(output,rate,ch,bits);
    }
  }
}
