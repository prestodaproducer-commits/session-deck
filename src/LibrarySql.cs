// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Sonus {
  internal sealed class LibrarySql : IDisposable {
    IntPtr db;
    const string Dll="winsqlite3.dll";
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] filename,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int milliseconds);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int size,out IntPtr statement,IntPtr tail);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr statement,int index,byte[] value,int length,IntPtr destructor);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_reset(IntPtr statement);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr statement);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr statement);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr statement,int index);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_bytes(IntPtr statement,int index);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_backup_init(IntPtr destination,byte[] name,IntPtr source,byte[] sourceName);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_step(IntPtr backup,int pages);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_finish(IntPtr backup);
    static byte[] Utf8(string value){return Encoding.UTF8.GetBytes(value+"\0");}
    internal static void VerifyPath(string path){
      string full=Path.GetFullPath(path), installed=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SonusDeck")+Path.DirectorySeparatorChar;
      if(full.StartsWith(installed,StringComparison.OrdinalIgnoreCase)||full.StartsWith(@"C:\SONUS-DECK\",StringComparison.OrdinalIgnoreCase))
        throw new UnauthorizedAccessException("The installed database is protected. Use a private snapshot.");
    }
    internal LibrarySql(string path):this(path,false){}
    internal LibrarySql(string path,bool readOnly){
      VerifyPath(path);
      try{Check(sqlite3_open_v2(Utf8(path),out db,(readOnly?1:2|4)|0x10000,IntPtr.Zero));Check(sqlite3_busy_timeout(db,3000));}
      catch{Dispose();throw;}
    }
    void Check(int result){if(result!=0&&result!=100&&result!=101)throw new IOException("Library database ("+result+"): "+Marshal.PtrToStringAnsi(sqlite3_errmsg(db)));}
    internal Statement Prepare(string sql){return new Statement(this,sql);}
    internal void Run(string sql,params object[] args){using(var query=Prepare(sql))query.Execute(args);}
    internal List<string[]> Rows(string sql,params object[] args){using(var query=Prepare(sql))return query.Read(args);}
    internal string Scalar(string sql,params object[] args){var rows=Rows(sql,args);return rows.Count==0?"":rows[0][0];}
    internal void CopyTo(LibrarySql destination){
      var handle=sqlite3_backup_init(destination.db,Utf8("main"),db,Utf8("main"));
      if(handle==IntPtr.Zero)throw new IOException("Could not open a database snapshot.");
      try{destination.Check(sqlite3_backup_step(handle,-1));}
      finally{destination.Check(sqlite3_backup_finish(handle));}
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
    internal sealed class Statement : IDisposable{
      readonly LibrarySql owner;
      IntPtr statement;
      internal Statement(LibrarySql owner,string sql){
        this.owner=owner;
        owner.Check(sqlite3_prepare_v2(owner.db,Utf8(sql),-1,out statement,IntPtr.Zero));
      }
      void Bind(object[] args){
        for(int i=0;i<args.Length;i++){
          byte[] value=Utf8(Convert.ToString(args[i],CultureInfo.InvariantCulture));
          owner.Check(sqlite3_bind_text(statement,i+1,value,value.Length-1,new IntPtr(-1)));
        }
      }
      internal void Execute(params object[] args){
        try{Bind(args);int result;do{result=sqlite3_step(statement);owner.Check(result);}while(result==100);}
        finally{sqlite3_reset(statement);}
      }
      internal List<string[]> Read(params object[] args){
        var result=new List<string[]>();
        try{
          Bind(args);
          while(true){
            int status=sqlite3_step(statement);owner.Check(status);if(status==101)return result;
            var row=new string[sqlite3_column_count(statement)];
            for(int i=0;i<row.Length;i++){
              IntPtr pointer=sqlite3_column_text(statement,i);
              var bytes=new byte[sqlite3_column_bytes(statement,i)];
              if(bytes.Length>0)Marshal.Copy(pointer,bytes,0,bytes.Length);
              row[i]=Encoding.UTF8.GetString(bytes);
            }
            result.Add(row);
          }
        }finally{sqlite3_reset(statement);}
      }
      public void Dispose(){if(statement!=IntPtr.Zero){sqlite3_finalize(statement);statement=IntPtr.Zero;}}
    }
  }
}
