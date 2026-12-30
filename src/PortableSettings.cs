// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Sonus {
  internal static class PortableSettings {
    internal static string Read(string path,int limit) {
      using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
        var bytes=new byte[limit+1];
        int length=0;
        while(length<bytes.Length) {
          int read=stream.Read(bytes,length,bytes.Length-length);
          if(read==0)break;
          length+=read;
        }
        if(length>limit)throw new InvalidDataException("The Session Deck document exceeds its size limit.");
        return new UTF8Encoding(false,true).GetString(bytes,0,length).TrimStart('\uFEFF');
      }
    }

    internal static Dictionary<string,object> Document(string json,int limit,int maxVersion=1) {
      if(Encoding.UTF8.GetByteCount(json)>limit)throw new InvalidDataException("The Session Deck document exceeds its size limit.");
      var fields=Core.Json.DeserializeObject(json) as Dictionary<string,object>;
      object version;
      if(fields==null||!fields.TryGetValue("schemaVersion",out version)||!(version is int)||(int)version<1||(int)version>maxVersion||
        Regex.Matches(json,@"""(?:[^""\\]|\\.)*""(\s*:)?").Cast<Match>().Count(m=>m.Groups[1].Success)!=PropertyCount(fields))
        throw new InvalidDataException("Expected a supported Session Deck document version with unique JSON properties.");
      return fields;
    }

    static int PropertyCount(object value) {
      var fields=value as Dictionary<string,object>;
      if(fields!=null)return fields.Count+fields.Values.Sum(PropertyCount);
      var items=value as object[];
      return items==null?0:items.Sum(PropertyCount);
    }

    internal static Dictionary<string,object> Fields(object value,params string[] allowed) {
      var fields=value as Dictionary<string,object>;
      if(fields==null||fields.Keys.Except(allowed,StringComparer.Ordinal).Any())throw new InvalidDataException("Unsupported Session Deck document fields.");
      return fields;
    }

    internal static object Field(Dictionary<string,object> fields,string key) {
      object value;
      return fields.TryGetValue(key,out value)?value:null;
    }

    internal static string Label(object value,int limit,bool required=false) {
      string label=value as string;
      if(value==null&&!required)return null;
      if(String.IsNullOrWhiteSpace(label)||label.Length>limit||label.Any(Char.IsControl))
        throw new InvalidDataException("A Session Deck document label is missing or invalid.");
      return label;
    }
  }

}
