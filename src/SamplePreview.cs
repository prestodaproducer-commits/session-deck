// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;
using System.Windows.Forms;

namespace Sonus {
  internal sealed class WaveFile {
    internal const int MaxBytes=32*1024*1024;
    internal readonly float[] Samples;
    internal readonly int Rate, Channels, Bits;
    internal int Frames {get{return Samples.Length/Channels;}}
    internal double Seconds {get{return Frames/(double)Rate;}}
    internal WaveFile(float[] samples,int rate,int channels,int bits=16) {
      Samples=samples;Rate=rate;Channels=channels;Bits=bits;
    }
    internal static WaveFile Read(string path) {
      using(var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
      using(var reader=new BinaryReader(source))return Read(reader);
    }
    internal static WaveFile Read(BinaryReader file,CancellationToken token=default(CancellationToken)) {
      var source=file.BaseStream;
      if(source.Length>MaxBytes||source.Length<44)throw new InvalidDataException("Use a PCM WAV between 44 bytes and 32 MiB.");
      if(file.ReadUInt32()!=0x46464952)throw new InvalidDataException("Expected a PCM WAV file.");
      long end=8L+file.ReadUInt32();
      if(end>source.Length||end<44||file.ReadUInt32()!=0x45564157)throw new InvalidDataException("Invalid WAV header.");
      int channels=0,bits=0,rate=0,length=0;
      long start=0;
      while(source.Position+8<=end) {
        uint id=file.ReadUInt32(),size=file.ReadUInt32();
        long pos=source.Position;
        if(pos+size>end)throw new InvalidDataException("The WAV file is truncated.");
        if(id==0x20746D66&&size>=16){
          int format=file.ReadUInt16();channels=file.ReadUInt16();rate=file.ReadInt32();
          file.ReadUInt32();int alignment=file.ReadUInt16();bits=file.ReadUInt16();
          if(format==0xfffe&&size>=40){
            int extra=file.ReadUInt16(),valid=file.ReadUInt16();file.ReadUInt32();
            if(extra>=22&&valid==bits&&new Guid(file.ReadBytes(16))==new Guid("00000001-0000-0010-8000-00aa00389b71"))format=1;
          }
          if(format!=1||channels<1||channels>2||rate<8000||rate>192000||
            (bits!=8&&bits!=16&&bits!=24&&bits!=32)||alignment!=channels*(bits/8))
            throw new InvalidDataException("Use mono or stereo integer PCM WAV (8, 16, 24 or 32 bit).");
        }
        if(id==0x61746164&&start==0){start=pos;length=(int)size;}
        source.Position=pos+size+(size%2);
      }
      if(channels==0||start==0||length%(channels*(bits/8))!=0||length==0)
        throw new InvalidDataException("The WAV contains incomplete PCM frames.");
      source.Position=start;var bytes=file.ReadBytes(length);
      if(bytes.Length!=length)throw new EndOfStreamException();
      int step=bits/8;var pcm=new float[length/step];
      for(int i=0,j=0;i<pcm.Length;i++,j+=step) {
        if((i&16383)==0)token.ThrowIfCancellationRequested();
        switch(bits){
          case 8:pcm[i]=(bytes[j]-128)/128f;break;
          case 16:pcm[i]=(short)(bytes[j]|bytes[j+1]<<8)/32768f;break;
          case 24:pcm[i]=((bytes[j]|bytes[j+1]<<8|bytes[j+2]<<16)<<8>>8)/8388608f;break;
          default:pcm[i]=BitConverter.ToInt32(bytes,j)/2147483648f;break;
        }
      }
      return new WaveFile(pcm,rate,channels,bits);
    }
    internal float[] Peaks(double zoomStart=0,double zoomEnd=1,CancellationToken token=default(CancellationToken)) {
      var peaks=new float[128];int offset=Math.Max(0,Math.Min(Frames-1,(int)(zoomStart*Frames)));
      int count=Math.Max(1,Math.Min(Frames-offset,(int)((zoomEnd-zoomStart)*Frames)));
      for(int i=0;i<peaks.Length;i++){
        token.ThrowIfCancellationRequested();
        int first=(int)((long)i*count/peaks.Length),last=Math.Max(first+1,(int)((long)(i+1)*count/peaks.Length));
        for(int frame=first;frame<last&&frame<count;frame++)
          for(int ch=0;ch<Channels;ch++)peaks[i]=Math.Max(peaks[i],Math.Abs(Samples[(offset+frame)*Channels+ch]));
      }
      return peaks;
    }
    internal byte[] Pcm16(int first,int last,float gain,int stride=1,CancellationToken token=default(CancellationToken)){
      first=Math.Max(0,Math.Min(Frames-1,first));last=Math.Max(first+1,Math.Min(Frames,last));
      var bytes=new byte[(last-first+stride-1)/stride*Channels*2];int index=0;
      for(int frame=first;frame<last;frame+=stride){
        if((frame&16383)==0)token.ThrowIfCancellationRequested();
        for(int ch=0;ch<Channels;ch++){
          int sample=(int)Math.Round(Math.Max(-32768,Math.Min(32767,Samples[frame*Channels+ch]*gain*32768)));
          bytes[index++]=(byte)sample;bytes[index++]=(byte)(sample>>8);
        }
      }
      return bytes;
    }
    internal void Write(Stream stream,int loopFirst=-1,int loopLast=-1,CancellationToken token=default(CancellationToken)){
      WriteDepth(stream,16,loopFirst,loopLast,token);
    }
    internal void WriteDepth(Stream stream,int depth,int loopFirst=-1,int loopLast=-1,CancellationToken token=default(CancellationToken)){
      if(depth!=16&&depth!=24&&depth!=32)throw new InvalidDataException("Unsupported PCM depth.");
      int stride=depth/8;
      var pcm=depth==16?Pcm16(0,Frames,1,1,token):new byte[Samples.Length*stride];
      if(depth>16){
        double scale=Math.Pow(2,depth-1);
        for(int i=0;i<Samples.Length;i++){
          if((i&16383)==0)token.ThrowIfCancellationRequested();
          int sample=(int)Math.Max(-scale,Math.Min(scale-1,Math.Round(Samples[i]*scale)));
          for(int b=0;b<stride;b++)pcm[i*stride+b]=(byte)(sample>>(8*b));
        }
      }
      bool loop=loopFirst>=0&&loopLast>loopFirst&&loopLast<=Frames;
      using(var writer=new BinaryWriter(stream,System.Text.Encoding.ASCII,true)){
        writer.Write(0x46464952);writer.Write(36+pcm.Length+(pcm.Length&1)+(loop?68:0));writer.Write(0x45564157);
        writer.Write(0x20746D66);writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)Channels);
        writer.Write(Rate);writer.Write(Rate*Channels*stride);writer.Write((ushort)(Channels*stride));writer.Write((ushort)depth);
        if(loop){
          writer.Write(0x6c706d73);writer.Write(60);writer.Write(0);writer.Write(0);writer.Write(1000000000/Rate);
          writer.Write(60);writer.Write(0);writer.Write(0);writer.Write(0);writer.Write(1);writer.Write(0);
          writer.Write(0);writer.Write(0);writer.Write(loopFirst);writer.Write(loopLast-1);writer.Write(0);writer.Write(0);
        }
        writer.Write(0x61746164);writer.Write(pcm.Length);writer.Write(pcm);if((pcm.Length&1)!=0)writer.Write((byte)0);
      }
    }
    internal SoundPlayer Player(float gain){
      var stream=new MemoryStream();new WaveFile(Samples,Rate,Channels).Write(stream);
      if(gain!=1){var pcm=Pcm16(0,Frames,gain);stream.Position=44;stream.Write(pcm,0,pcm.Length);}
      stream.Position=0;return new SoundPlayer(stream);
    }
  }
  internal sealed class WaveStrip : Control {
    float[] peaks;
    double origin,selectionStart,selectionEnd;
    internal double Vertical=1,Position, ZoomStart, ZoomEnd=1;
    internal bool SelectRange;
    internal Action<double> Seek;
    internal Action<double,double> Range;
    internal double[] Markers=new double[0];
    internal double[] WarpMarkers=new double[0];
    internal bool WarpMode;
    internal Action<int,double> MoveMarker;
    int marker=-1;double dragged;
    internal void SetMarkers(double[] chop,double[] warp){Markers=chop;WarpMarkers=warp;Invalidate();}
    internal WaveStrip(){
      AccessibleName="Sample waveform";TabStop=true;
      SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
    }
    internal void Set(float[] data){peaks=data;Invalidate();}
    internal void Mark(double start,double end){selectionStart=start;selectionEnd=end;Invalidate();}
    double At(int x){return ZoomStart+Math.Max(0,Math.Min(1,(x-12)/(double)Math.Max(1,Width-24)))*(ZoomEnd-ZoomStart);}
    int Pixel(double x){return 12+(int)((x-ZoomStart)/(ZoomEnd-ZoomStart)*Math.Max(1,Width-24));}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left&&peaks!=null){Focus();origin=At(e.X);dragged=origin;marker=-1;
      var points=WarpMode?WarpMarkers:Markers;
      if(!SelectRange)for(int i=0;i<points.Length;i++)if(Math.Abs(Pixel(points[i])-e.X)<=12){marker=i;break;}
      Capture=true;}}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture&&marker>=0){dragged=At(e.X);Invalidate();}
      else if(Capture&&SelectRange)Mark(Math.Min(origin,At(e.X)),Math.Max(origin,At(e.X)));}
    protected override void OnMouseUp(MouseEventArgs e){
      base.OnMouseUp(e);if(!Capture||e.Button!=MouseButtons.Left)return;
      Capture=false;var end=At(e.X);
      int moved=marker;marker=-1;
      if(moved>=0&&MoveMarker!=null&&Math.Abs(Pixel(origin)-e.X)>3){MoveMarker(moved,end);Invalidate();return;}
      if(SelectRange&&Range!=null)Range(Math.Min(origin,end),Math.Max(origin,end));
      else if(Seek!=null)Seek(end);
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.Clear(Theme.Surface);
      if(peaks==null){Theme.Text(g,"Select a PCM WAV to view its waveform",Theme.Small,Theme.Muted,new Rectangle(12,0,Math.Max(0,Width-24),Height));return;}
      if(selectionEnd>selectionStart){
        int a=Math.Max(12,Pixel(selectionStart)),b=Math.Min(Width-12,Pixel(selectionEnd));
        if(b>a)using(var brush=new SolidBrush(Color.FromArgb(80,Theme.Violet)))g.FillRectangle(brush,a,0,b-a,Height);
      }
      using(var pen=new Pen(Theme.Cyan,1.4f)){
        for(int i=0;i<peaks.Length;i++){
          int x=12+i*(Width-24)/peaks.Length;float h=(float)Math.Min(1,peaks[i]*Vertical)*(Height/2-5);
          g.DrawLine(pen,x,Height/2-h,x,Height/2+h);
        }
        for(int group=0;group<2;group++){
          var points=group==0?Markers:WarpMarkers;pen.Color=group==0?Theme.Violet:Theme.Amber;
          for(int i=0;i<points.Length;i++){
            double p=marker==i&&Capture&&WarpMode==(group==1)?dragged:points[i];
            if(p<ZoomStart||p>ZoomEnd)continue;
            int x=Pixel(p);g.DrawLine(pen,x,group==0?0:Height/2,x,group==0?Height/2:Height);
            using(var tip=new SolidBrush(pen.Color))g.FillRectangle(tip,x-4,group==0?0:Height-8,9,8);
          }
        }
        if(Position>=ZoomStart&&Position<=ZoomEnd){pen.Color=Theme.Ink;int x=Pixel(Position);g.DrawLine(pen,x,0,x,Height);}
      }
    }
  }
}
