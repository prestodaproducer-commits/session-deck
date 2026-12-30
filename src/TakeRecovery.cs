// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Sonus {
  internal static partial class Audio {
    internal sealed partial class Take {
      string destination,journal;
      bool cancelled,journalOwned;
      Task journalTask;
      internal void SetDestination(string subfolder,string prefix){
        string path=Path.Combine(SampleStore.Root,"Takes");
        if(!String.IsNullOrEmpty(subfolder))path=Path.Combine(path,SampleStore.ValidName(subfolder));
        destination=Path.Combine(path,SampleStore.ValidName(prefix)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".wav");
      }
      internal void Cancel(){
        lock(gate){if(!stop){cancelled=true;stop=true;}}
      }
      // Audio callbacks only append to the bounded sample array. A separate writer
      // persists complete frames, never holding the realtime lock during disk I/O.
      void BeginJournal(){
        if(destination==null)SetDestination("","Take");
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        if(File.Exists(destination))throw new IOException("A recording with this name already exists.");
        journal=Path.ChangeExtension(destination,".labtake");
        var stream=new FileStream(journal,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
        journalOwned=true;
        journalTask=Task.Run(()=>{
          try{
            using(stream)using(var output=new BinaryWriter(stream)){
              int saved=0;
              var buffer=new byte[65536];
              while(true){
                int count;
                bool done;
                lock(gate){count=written;done=stop;}
                if(count>saved){
                  if(saved==0){output.Write(0x314B544C);output.Write(hz);output.Write(channels);output.Write(rate);output.Write(bits);}
                  while(saved<count){
                    int n=Math.Min(count-saved,buffer.Length/4);
                    Buffer.BlockCopy(samples,saved*4,buffer,0,n*4);
                    output.Write(buffer,0,n*4);saved+=n;
                  }
                  stream.Flush(true);
                }
                if(done)break;
                Thread.Sleep(200);
              }
            }
          }catch(Exception ex){Fail("Recording checkpoint unavailable. "+ex.Message);}
        });
      }
      void EndJournal(){journalTask?.GetAwaiter().GetResult();}
      internal static string Recover(string path,CancellationToken token){
        using(var file=File.OpenRead(path))using(var input=new BinaryReader(file)){
          if(file.Length<24||file.Length>64000020||input.ReadInt32()!=0x314B544C)
            throw new InvalidDataException("Invalid or empty recording checkpoint.");
          int hz=input.ReadInt32(),channels=input.ReadInt32(),rate=input.ReadInt32(),bits=input.ReadInt32();
          if(hz<8000||hz>192000||channels<1||channels>2||rate<8000||rate>192000||bits!=16&&bits!=24&&bits!=32)
            throw new InvalidDataException("Unsupported recording checkpoint.");
          int size=(int)((file.Length-20)/(channels*4))*channels;
          if(size==0)throw new InvalidDataException("No complete frames.");
          var samples=new float[size];
          for(int i=0;i<size;i++){
            if(i%16384==0)token.ThrowIfCancellationRequested();
            float v=input.ReadSingle();if(!(v>=-1&&v<=1))throw new InvalidDataException("Invalid recording level.");
            samples[i]=v;
          }
          var wave=RateConvert.Apply(new WaveFile(samples,hz,channels),rate,token,bits);
          string target=Path.Combine(SampleStore.Root,"Takes","Recovered-"+Guid.NewGuid().ToString("N")+".wav");
          SampleStore.Atomic(target,s=>wave.WriteDepth(s,bits,-1,-1,token),false,token);
          return target;
        }
      }
    }
  }
}
