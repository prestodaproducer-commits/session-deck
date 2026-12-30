// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sonus {
  internal static class SliceExport {
    internal static Tuple<double,double>[] Sequence(SampleRecipe r){
      var b=SampleDsp.ChopBoundaries(r);
      return (r.Order??Enumerable.Range(0,b.Length-1).ToArray()).Select(i=>Tuple.Create(b[i],b[i+1])).ToArray();
    }
    internal static int Write(SourceSample source,SampleRecipe recipe,string destination,CancellationToken token,Action<int,int> progress=null) {
      recipe.Validate();
      destination=Path.GetFullPath(destination);
      Core.CheckOutput(destination);
      var parent=Path.GetDirectoryName(destination);
      if(String.IsNullOrEmpty(parent)||!Directory.Exists(parent)||Directory.Exists(destination)||File.Exists(destination))
        throw new IOException("Choose a new slice folder inside an existing destination.");
      var sequence=Sequence(recipe);
      var staged=Path.Combine(parent,".sonus-slices-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(staged);
      try {
        var slices=new object[sequence.Length];
        for(int i=0;i<slices.Length;i++) {
          token.ThrowIfCancellationRequested();
          var edit=ForRange(recipe,sequence[i].Item1,sequence[i].Item2);
          string name=String.Format("slice-{0:D2}.wav",i+1);
          var wave=SampleDsp.Render(source.Wave,edit,token);
          string output=Path.Combine(staged,name);
          SampleStore.Export(output,wave,edit,token);
          slices[i]=new {File=name,Sha256=SampleStore.HashFile(output,token),SourceStart=edit.Start,SourceEnd=edit.End,Frames=wave.Frames,SampleRate=wave.Rate};
          progress?.Invoke(i+1,slices.Length);
        }
        SampleStore.SaveJson(Path.Combine(staged,"slices.json"),new {Schema=1,SourceSha256=source.Hash,Slices=slices},false);
        token.ThrowIfCancellationRequested();
        Directory.Move(staged,destination);
        return slices.Length;
      } finally {
        if(Directory.Exists(staged)) {
          foreach(string file in Directory.GetFiles(staged)) File.Delete(file);
          Directory.Delete(staged);
        }
      }
    }
    internal static SampleRecipe ForRange(SampleRecipe recipe,double first,double last) {
      var result=recipe.Copy();result.Order=null;result.Start=Math.Max(recipe.Start,first);result.End=Math.Min(recipe.End,last);
      if(result.Start>=result.End)throw new InvalidOperationException("This slice is outside the crop.");
      result.LoopStart=0;result.LoopEnd=0;return result;
    }
  }
}
