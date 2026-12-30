// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sonus {
  public sealed class LibraryLocation {
    public string Id {get;set;}
    public string Path {get;set;}
    public string Volume {get;set;}
    public string Relative {get;set;}
    public bool Enabled {get;set;}
    public bool Recursive {get;set;}
    public bool ReadOnly {get;set;}
    public bool Pinned {get;set;}
    public string Exclusions {get;set;}
    public LibraryLocation(){Enabled=Recursive=ReadOnly=true;Exclusions="";}
    internal static LibraryLocation From(string folder){
      folder=System.IO.Path.GetFullPath(folder);
      string root=System.IO.Path.GetPathRoot(folder);
      if(folder.Length>root.Length)folder=folder.TrimEnd('\\');
      string volume=root.StartsWith(@"\\")?null:Core.VolumeIdentity(root);
      return new LibraryLocation{Id=Guid.NewGuid().ToString("N"),Path=folder,Volume=volume??"",Relative=folder.Substring(root.Length)};
    }
    internal string Resolve(){
      if(String.IsNullOrEmpty(Volume)){
        if(!Path.StartsWith(@"\\")&&new DriveInfo(System.IO.Path.GetPathRoot(Path)).DriveType==DriveType.Removable)return null;
        return Directory.Exists(Path)?Path:null;
      }
      if(Relative==null||System.IO.Path.IsPathRooted(Relative)||Relative.Split('\\','/').Contains(".."))return null;
      foreach(var drive in DriveInfo.GetDrives()){
        if(String.Equals(Volume,Core.VolumeIdentity(drive.Name),StringComparison.OrdinalIgnoreCase)){
          string path=System.IO.Path.Combine(drive.Name,Relative);
          if(Directory.Exists(path))return path;
        }
      }
      return null;
    }
  }
  public sealed class LibraryQuery {
    public string Text {get;set;}
    public string Folder {get;set;}
    public string Location {get;set;}
    public string[] Locations {get;set;}
    public string Format {get;set;}
    public string Category {get;set;}
    public string Tag {get;set;}
    public string Key {get;set;}
    public double MinimumBpm {get;set;}
    public double MaximumBpm {get;set;}
    public double MinimumLength {get;set;}
    public double MaximumLength {get;set;}
    public int Rating {get;set;}
    public int Sort {get;set;}
    public bool Favorites {get;set;}
    public bool Missing {get;set;}
    public bool Duplicates {get;set;}
    public string ContentHash {get;set;}
    public string Collection {get;set;}
    public bool Pinned {get;set;}
    public int AddedDays {get;set;}
    public int UsedDays {get;set;}
    internal LibraryQuery Copy(){return Core.Json.Deserialize<LibraryQuery>(Core.Json.Serialize(this));}
  }
  internal sealed class LibraryItem {
    internal string Id,Location,Path,Name,Format,Category,Tags,Color,Key,Hash,Collection;
    internal long Size;
    internal double Duration,Bpm,Estimate;
    internal int Rate,Bits,Channels,Rating,Uses;
    internal bool Missing,Favorite,ReadOnly;
    internal string Detail {
      get{return (Missing?"Offline · ":"")+Format.ToUpperInvariant()+" · "+Category+
        (Duration>0?String.Format(CultureInfo.InvariantCulture," · {0:0.00}s · {1}Hz · {2}-bit · {3}ch",Duration,Rate,Bits,Channels):"")+
        (Bpm>0?" · "+Bpm+" BPM (verified)":Estimate>0?" · "+Estimate+" BPM (estimated)":"")+
        (String.IsNullOrEmpty(Key)?"":" · "+Key+" (verified)")+
        (Rating==0?"":" · "+new string('★',Rating))+" · "+Path;}
    }
  }
  internal sealed partial class LibraryIndex {
    internal static readonly string[] Formats={".wav",".aif",".aiff",".flac",".mp3",".ogg",".m4a"};
    internal static readonly string[] Categories={"Kick","Snare","Hat","Clap","Percussion","Bass","Loop","Voice","FX","Keys","Guitar","Strings","Brass","Synth","Other"};
    internal static string Category(string name){
      string[] words={"kick|bd|bassdrum","snare|sd|rim","hat|hihat|hh|cymbal","clap","perc|tom|shaker|conga","bass","loop|break","vox|vocal|voice","fx|effect|riser","piano|keys|organ|rhodes","guitar|gtr","violin|strings|cello","trumpet|brass|horn","synth|lead|pad|pluck"};
      string lower=System.IO.Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
      var tokens=System.Text.RegularExpressions.Regex.Split(lower,"[^a-z]+");
      for(int i=0;i<words.Length;i++)if(words[i].Split('|').Any(tokens.Contains))return Categories[i];
      return "Other";
    }
    readonly string path;
    internal LibraryIndex(string path){this.path=path;}
    internal static LibraryIndex Default(){return new LibraryIndex(Path.Combine(SampleStore.Root,"library.sqlite"));}
    LibrarySql Open(){
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      var db=new LibrarySql(path);
      try{
        db.Run("PRAGMA foreign_keys=ON");
        string version=db.Scalar("PRAGMA user_version");
        if(version=="1")return db;
        if(version!="0")throw new InvalidDataException("This Library database requires a different Session Deck version.");
        db.Run("BEGIN IMMEDIATE");
        db.Run("CREATE TABLE IF NOT EXISTS locations(id TEXT PRIMARY KEY,json TEXT NOT NULL,pinned INTEGER)");
        db.Run(@"CREATE TABLE IF NOT EXISTS assets(
          id TEXT PRIMARY KEY, location TEXT NOT NULL REFERENCES locations(id), rel TEXT NOT NULL COLLATE NOCASE, path TEXT NOT NULL COLLATE NOCASE,
          name TEXT COLLATE NOCASE, format TEXT, category TEXT COLLATE NOCASE, size INTEGER, modified INTEGER, added INTEGER,
          scan TEXT, missing INTEGER DEFAULT 0, favorite INTEGER DEFAULT 0, tags TEXT DEFAULT '', collection TEXT DEFAULT '',
          color TEXT DEFAULT '', rating INTEGER DEFAULT 0, bpm REAL DEFAULT 0, estimated REAL DEFAULT 0, musicalkey TEXT DEFAULT '',
          duration REAL DEFAULT 0, rate INTEGER DEFAULT 0, bits INTEGER DEFAULT 0, channels INTEGER DEFAULT 0, hash TEXT DEFAULT '',
          auditioned INTEGER DEFAULT 0, edited INTEGER DEFAULT 0, exported INTEGER DEFAULT 0, uses INTEGER DEFAULT 0,
          UNIQUE(location,rel))");
        db.Run("CREATE INDEX IF NOT EXISTS assets_hash ON assets(hash) WHERE hash<>''");
        db.Run("CREATE INDEX IF NOT EXISTS assets_name ON assets(name,id)");
        db.Run("CREATE INDEX IF NOT EXISTS assets_scope ON assets(location,missing,name)");
        db.Run("CREATE TABLE IF NOT EXISTS smart(name TEXT PRIMARY KEY COLLATE NOCASE,json TEXT NOT NULL)");
        db.Run("PRAGMA user_version=1");db.Run("COMMIT");return db;
      }catch{db.Dispose();throw;}
    }
    internal LibraryLocation[] Locations(){
      using(var db=Open())return db.Rows("SELECT json FROM locations ORDER BY pinned DESC, json").Select(row=>Core.Json.Deserialize<LibraryLocation>(row[0])).ToArray();
    }
    internal void Put(LibraryLocation location){
      using(var db=Open())db.Run("INSERT INTO locations(id,json,pinned) VALUES(?1,?2,?3) ON CONFLICT(id) DO UPDATE SET json=excluded.json,pinned=excluded.pinned",
        location.Id,Core.Json.Serialize(location),location.Pinned?1:0);
    }
    internal void SaveSmart(string name,LibraryQuery query){
      SampleStore.ValidName(name);
      using(var db=Open())db.Run("INSERT INTO smart(name,json) VALUES(?1,?2) ON CONFLICT(name) DO UPDATE SET json=excluded.json",name,Core.Json.Serialize(query));
    }
    internal string[] Collections(){
      using(var db=Open())return db.Rows("SELECT DISTINCT collection FROM assets WHERE collection<>''")
        .SelectMany(row=>row[0].Split(';')).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name=>name).ToArray();
    }
    internal Dictionary<string,LibraryQuery> Smart(){
      using(var db=Open())return db.Rows("SELECT name,json FROM smart ORDER BY name").ToDictionary(row=>row[0],row=>Core.Json.Deserialize<LibraryQuery>(row[1]));
    }
    internal void Snapshot(string destination){
      string output=Path.GetFullPath(destination);Core.CheckOutput(output);Directory.CreateDirectory(Path.GetDirectoryName(output));
      string staged=Path.Combine(Path.GetDirectoryName(output),".sonus-"+Guid.NewGuid().ToString("N")+".sqlite");
      try{
        using(var source=Open())using(var target=new LibrarySql(staged))source.CopyTo(target);
        File.Move(staged,output);
      }finally{if(File.Exists(staged))File.Delete(staged);}
    }
    internal void Restore(string snapshot){
      if(!File.Exists(snapshot))throw new FileNotFoundException("Library snapshot is missing.",snapshot);
      using(var source=new LibrarySql(snapshot,true)){
        if(source.Scalar("PRAGMA quick_check")!="ok"||source.Scalar("PRAGMA user_version")!="1"||
          source.Scalar("SELECT count(*) FROM sqlite_master WHERE name IN ('assets','locations','smart')")!="3")
          throw new InvalidDataException("The file is not a valid Session Deck library snapshot.");
        using(var target=Open())source.CopyTo(target);
      }
    }
    internal void MarkOffline(LibraryLocation location){
      using(var db=Open())db.Run("UPDATE assets SET missing=1 WHERE location=?1 AND missing=0",location.Id);
    }
    const string Upsert=@"INSERT INTO assets(id,location,rel,path,name,format,category,size,modified,added,scan)
      VALUES(lower(hex(randomblob(16))),?1,?2,?3,?4,?5,?6,?7,?8,?9,?10)
      ON CONFLICT(location,rel) DO UPDATE SET path=excluded.path,name=excluded.name,
      missing=0,
      size=excluded.size,modified=excluded.modified,hash=CASE WHEN assets.size=excluded.size AND assets.modified=excluded.modified THEN assets.hash ELSE '' END,
      duration=CASE WHEN assets.size=excluded.size AND assets.modified=excluded.modified THEN assets.duration ELSE 0 END,
      estimated=CASE WHEN assets.size=excluded.size AND assets.modified=excluded.modified THEN assets.estimated ELSE 0 END
      WHERE assets.size<>excluded.size OR assets.modified<>excluded.modified OR assets.missing<>0 OR assets.path COLLATE BINARY<>excluded.path";

    static readonly SemaphoreSlim ScanGate=new SemaphoreSlim(1,1);
    internal int Scan(LibraryLocation location,CancellationToken token,Action<int> progress){
      if(!location.Enabled)return 0;
      ScanGate.Wait(token);
      try{
        string root=location.Resolve();
        if(root==null){MarkOffline(location);return 0;}
        root=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        try{
          int total=ScanLocation(location,root,token,progress);
          if(!String.Equals(location.Path.TrimEnd('\\'),root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)){
            location.Path=root.Length>3?root.TrimEnd('\\'):root;Put(location);
          }
          return total;
        }
        catch(IOException error) when(!Directory.Exists(root)){
          MarkOffline(location);
          throw new IOException("The library location went offline. Reconnect it and refresh to resume.",error);
        }
      }finally{ScanGate.Release();}
    }

    int ScanLocation(LibraryLocation location,string root,CancellationToken token,Action<int> progress){
      var exclusions=(location.Exclusions??"").Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).ToArray();
      // Never resume a stamp-based traversal as a membership-based one (or vice versa).
      string settings=Core.Json.Serialize(new {root,location.Recursive,exclusions,membership=1});
      using(var db=Open())using(var upsert=db.Prepare(Upsert)){
        db.Run("CREATE TABLE IF NOT EXISTS scan_runs(location TEXT PRIMARY KEY,settings TEXT NOT NULL,stamp TEXT NOT NULL)");
        db.Run(@"CREATE TABLE IF NOT EXISTS scan_folders(
          location TEXT NOT NULL REFERENCES scan_runs(location) ON DELETE CASCADE,
          folder TEXT NOT NULL COLLATE NOCASE, ticks TEXT NOT NULL DEFAULT '', total INTEGER NOT NULL DEFAULT -1,
          PRIMARY KEY(location,folder))");
        // Keep asset identity and historical scan values stable. Membership is durable
        // only until the scan completes, is invalidated or is replaced.
        db.Run(@"CREATE TABLE IF NOT EXISTS scan_seen(
          location TEXT NOT NULL REFERENCES scan_runs(location) ON DELETE CASCADE,
          rel TEXT NOT NULL COLLATE NOCASE, PRIMARY KEY(location,rel)) WITHOUT ROWID");
        using(var seen=db.Prepare("INSERT OR IGNORE INTO scan_seen(location,rel) VALUES(?1,?2)")){
        string stamp=db.Scalar("SELECT stamp FROM scan_runs WHERE location=?1 AND settings=?2",location.Id,settings);
        if(stamp!=""&&!ScanDirectoriesUnchanged(db,location.Id,root,token))stamp="";
        ScanTransaction(db,()=>{
          if(!Directory.Exists(root))throw new DirectoryNotFoundException(root);
          if(stamp!="")return;
          db.Run("DELETE FROM scan_runs WHERE location=?1",location.Id);
          stamp=Guid.NewGuid().ToString("N");
          db.Run("INSERT INTO scan_runs(location,settings,stamp) VALUES(?1,?2,?3)",location.Id,settings,stamp);
          db.Run("INSERT INTO scan_folders(location,folder) VALUES(?1,'')",location.Id);
        });
        int total=I(db.Scalar("SELECT COALESCE(SUM(total),0) FROM scan_folders WHERE location=?1 AND total>=0",location.Id));
        if(total>0)progress?.Invoke(total);
        while(true){
          token.ThrowIfCancellationRequested();
          var pending=db.Rows("SELECT folder,ticks FROM scan_folders WHERE location=?1 AND total<0 ORDER BY folder LIMIT 1",location.Id);
          if(pending.Count==0)break;
          string relativeFolder=pending[0][0];
          int folderTotal=0,chunk=0;
          try{
            string folder=ScanFolderPath(root,relativeFolder);
            string ticks=ScanDirectoryTicks(folder,relativeFolder=="");
            if(pending[0][1]!=""&&pending[0][1]!=ticks)throw new IOException("A location changed between scan checkpoints.");
            db.Run("UPDATE scan_folders SET ticks=?3 WHERE location=?1 AND folder=?2",location.Id,relativeFolder,ticks);
            bool transaction=false;
            try{
              foreach(string entry in Directory.EnumerateFileSystemEntries(folder)){
                token.ThrowIfCancellationRequested();
                string relative=entry.Substring(root.Length),name=Path.GetFileName(entry);
                if(exclusions.Any(s=>String.Equals(s,name,StringComparison.OrdinalIgnoreCase)||String.Equals(s,relative,StringComparison.OrdinalIgnoreCase)))continue;
                FileAttributes attr=File.GetAttributes(entry);
                if((attr&FileAttributes.ReparsePoint)!=0)continue;
                bool directory=(attr&FileAttributes.Directory)!=0;
                string format=Path.GetExtension(name).ToLowerInvariant();
                if(directory?!location.Recursive:!Formats.Contains(format))continue;
                if(!transaction){db.Run("BEGIN IMMEDIATE");transaction=true;}
                if(directory)db.Run("INSERT OR IGNORE INTO scan_folders(location,folder) VALUES(?1,?2)",location.Id,relative);
                else{
                  var info=new FileInfo(entry);
                  upsert.Execute(location.Id,relative,entry,name,format,Category(name),info.Length,info.LastWriteTimeUtc.Ticks,DateTime.UtcNow.Ticks,stamp);
                  seen.Execute(location.Id,relative);
                  folderTotal++;
                }
                if(++chunk==256){
                  db.Run("COMMIT");transaction=false;chunk=0;
                  progress?.Invoke(total+folderTotal);
                }
              }
              token.ThrowIfCancellationRequested();
              if(ScanDirectoryTicks(folder,relativeFolder=="")!=ticks)throw new IOException("A location changed during indexing.");
              if(!transaction){db.Run("BEGIN IMMEDIATE");transaction=true;}
              db.Run("UPDATE scan_folders SET total=?3 WHERE location=?1 AND folder=?2",location.Id,relativeFolder,folderTotal);
              db.Run("COMMIT");transaction=false;
            }finally{if(transaction)db.Run("ROLLBACK");}
          }catch(UnauthorizedAccessException error){
            throw new IOException("The library scan paused at an unreadable folder. Previous metadata was retained.",error);
          }catch(InvalidDataException error){
            db.Run("DELETE FROM scan_runs WHERE location=?1",location.Id);
            throw new IOException(error.Message,error);
          }catch(IOException error){
            if(!Directory.Exists(root))throw;
            db.Run("DELETE FROM scan_runs WHERE location=?1",location.Id);
            throw new IOException("The library location changed or could not be read. Previous metadata was retained. Refresh to start a new scan.",error);
          }
          total+=folderTotal;
          progress?.Invoke(total);
        }
        token.ThrowIfCancellationRequested();
        if(!ScanDirectoriesUnchanged(db,location.Id,root,token)){
          if(!Directory.Exists(root))throw new DirectoryNotFoundException(root);
          db.Run("DELETE FROM scan_runs WHERE location=?1",location.Id);
          throw new IOException("The library changed during indexing. Refresh to start a new scan. Previous metadata was retained.");
        }
        ScanTransaction(db,()=>{
          token.ThrowIfCancellationRequested();
          if(db.Scalar("SELECT stamp FROM scan_runs WHERE location=?1",location.Id)!=stamp)
            throw new IOException("The active scan changed. Refresh the library.");
          // Update only rows whose availability changed during the scan.
          // A previously missing asset can reappear, and a present one can disappear.
          db.Run(@"UPDATE assets SET missing=1-missing WHERE location=?1 AND
            missing=EXISTS (SELECT 1 FROM scan_seen WHERE location=?1 AND rel=assets.rel)",location.Id);
          db.Run("DELETE FROM scan_runs WHERE location=?1",location.Id);
        });
        return total;
        }
      }
    }

    static string ScanDirectoryTicks(string path,bool root){
      var info=new DirectoryInfo(path);
      if(!info.Exists||!root&&(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new DirectoryNotFoundException(path);
      return info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
    }

    static string ScanFolderPath(string root,string relative){
      if(relative=="")return root;
      if(Path.IsPathRooted(relative))throw new InvalidDataException("An invalid library scan checkpoint was discarded.");
      string folder=Path.GetFullPath(Path.Combine(root,relative));
      if(!folder.StartsWith(root,StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("An invalid library scan checkpoint was discarded.");
      return folder;
    }

    static bool ScanDirectoriesUnchanged(LibrarySql db,string location,string root,CancellationToken token){
      foreach(var row in db.Rows("SELECT folder,ticks FROM scan_folders WHERE location=?1 AND ticks<>''",location)){
        token.ThrowIfCancellationRequested();
        try{if(ScanDirectoryTicks(ScanFolderPath(root,row[0]),row[0]=="")!=row[1])return false;}
        catch(InvalidDataException){return false;}
        catch(DirectoryNotFoundException){return false;}
      }
      return true;
    }

    static void ScanTransaction(LibrarySql db,Action action){
      db.Run("BEGIN IMMEDIATE");
      try{action();db.Run("COMMIT");}
      catch{db.Run("ROLLBACK");throw;}
    }
    const string Columns="a.id,a.location,a.path,a.name,a.format,a.category,a.tags,a.color,a.musicalkey,a.hash,a.collection,a.size,a.duration,a.bpm,a.estimated,a.rate,a.bits,a.channels,a.rating,a.uses,a.missing,a.favorite,l.json";
    static int I(string value){return value==""?0:Int32.Parse(value,CultureInfo.InvariantCulture);}
    static double D(string value){return value==""?0:Double.Parse(value,CultureInfo.InvariantCulture);}
    static LibraryItem Item(string[] r){
      var location=Core.Json.Deserialize<LibraryLocation>(r[22]);
      return new LibraryItem{Id=r[0],Location=r[1],Path=r[2],Name=r[3],Format=r[4],Category=r[5],Tags=r[6],Color=r[7],
        Key=r[8],Hash=r[9],Collection=r[10],Size=Int64.Parse(r[11],CultureInfo.InvariantCulture),Duration=D(r[12]),Bpm=D(r[13]),
        Estimate=D(r[14]),Rate=I(r[15]),Bits=I(r[16]),Channels=I(r[17]),Rating=I(r[18]),Uses=I(r[19]),Missing=r[20]=="1",Favorite=r[21]=="1",ReadOnly=location.ReadOnly};
    }
    internal LibraryItem Find(string id){
      using(var db=Open())return db.Rows("SELECT "+Columns+" FROM assets a JOIN locations l ON a.location=l.id WHERE a.id=?1",id).Select(Item).FirstOrDefault();
    }
    internal LibraryItem[] Search(LibraryQuery q,int offset,int maximum,out int count){
      var args=new List<object>();
      string order;
      string from=MatchQuery(q,args,out order);
      using(var db=Open()){
        count=I(db.Scalar("SELECT COUNT(*)"+from,args.ToArray()));
        args.Add(maximum);args.Add(offset);
        return db.Rows("SELECT "+Columns+from+order+" LIMIT ?"+(args.Count-1)+" OFFSET ?"+args.Count,args.ToArray()).Select(Item).ToArray();
      }
    }
    // Snapshot the order once. Auditioning changes usage timestamps during navigation.
    internal string[] Folders(){
      using(var db=Open())return db.Rows("SELECT DISTINCT substr(a.path,1,length(a.path)-length(a.name)-1) AS folder FROM assets a JOIN locations l ON a.location=l.id WHERE instr(l.json,'\"Enabled\":false')=0 ORDER BY folder COLLATE NOCASE").Select(x=>x[0]).ToArray();
    }
    internal string[] MatchIds(LibraryQuery q){
      var args=new List<object>();
      string order;
      string from=MatchQuery(q,args,out order);
      using(var db=Open())return db.Rows("SELECT a.id"+from+order,args.ToArray()).Select(r=>r[0]).ToArray();
    }
    internal Dictionary<string,LibraryItem> Window(string[] ids){
      string sql="SELECT "+Columns+" FROM assets a JOIN locations l ON a.location=l.id WHERE a.id IN ("+
        String.Join(",",Enumerable.Repeat("?",ids.Length))+")";
      using(var db=Open())return db.Rows(sql,ids).Select(Item).ToDictionary(a=>a.Id);
    }
    static string MatchQuery(LibraryQuery q,List<object> args,out string order){
      var filters=new List<string>{q.Missing?"1":"instr(l.json,'\"Enabled\":false')=0"};
      Action<string,object> add=(sql,value)=>{args.Add(value);filters.Add(sql.Replace("?", "?"+args.Count.ToString(CultureInfo.InvariantCulture)));};
      if(!String.IsNullOrEmpty(q.Text))add("(instr(lower(a.name),lower(?))>0 OR instr(lower(a.path),lower(?))>0 OR instr(lower(a.tags),lower(?))>0 OR instr(lower(a.category),lower(?))>0)",q.Text);
      if(!String.IsNullOrEmpty(q.Folder))add("instr(lower(a.path),lower(?))=1",q.Folder.TrimEnd('\\')+"\\");
      if(!String.IsNullOrEmpty(q.Location))add("a.location=?",q.Location);
      if(q.Locations?.Length>0){
        var locations=q.Locations.Select(id=>{
          args.Add(id);return "?"+args.Count.ToString(CultureInfo.InvariantCulture);
        }).ToArray();
        filters.Add("a.location IN ("+String.Join(",",locations)+")");
      }
      if(!String.IsNullOrEmpty(q.ContentHash))add("a.hash=?",q.ContentHash.ToUpperInvariant());
      if(!String.IsNullOrEmpty(q.Format))add("a.format=?",q.Format);
      if(!String.IsNullOrEmpty(q.Category))add("instr(lower(a.category),lower(?))>0",q.Category);
      if(!String.IsNullOrEmpty(q.Tag))add("instr(lower(a.tags),lower(?))>0",q.Tag);
      if(!String.IsNullOrEmpty(q.Key))add("a.musicalkey=? COLLATE NOCASE",q.Key);
      if(!String.IsNullOrEmpty(q.Collection))add("instr(';'||lower(a.collection)||';',';'||lower(?)||';')>0",q.Collection);
      if(q.Rating>0)add("a.rating>=CAST(? AS INTEGER)",q.Rating);
      if(q.MinimumLength>0)add("a.duration>=CAST(? AS REAL)",q.MinimumLength);
      if(q.MaximumLength>0)add("a.duration>0 AND a.duration<=CAST(? AS REAL)",q.MaximumLength);
      const string bpm="(CASE WHEN a.bpm>0 THEN a.bpm ELSE a.estimated END)";
      if(q.MinimumBpm>0)add(bpm+">=CAST(? AS REAL)",q.MinimumBpm);
      if(q.MaximumBpm>0)add(bpm+">0 AND "+bpm+"<=CAST(? AS REAL)",q.MaximumBpm);
      if(q.AddedDays>0)add("a.added>=CAST(? AS INTEGER)",DateTime.UtcNow.AddDays(-q.AddedDays).Ticks);
      if(q.UsedDays>0)add("max(a.auditioned,a.edited,a.exported)>=CAST(? AS INTEGER)",DateTime.UtcNow.AddDays(-q.UsedDays).Ticks);
      if(q.Favorites)filters.Add("a.favorite=1");
      if(q.Missing)filters.Add("a.missing=1");
      if(q.Pinned)filters.Add("l.pinned=1");
      if(q.Duplicates)filters.Add("a.hash<>'' AND EXISTS(SELECT 1 FROM assets d WHERE d.hash=a.hash AND d.id<>a.id)");
      string[] sort={"a.name ASC","a.name DESC","a.added DESC","max(a.auditioned,a.edited,a.exported) DESC","a.favorite DESC","a.category ASC","a.uses DESC","a.rating DESC","a.auditioned DESC","a.edited DESC","a.exported DESC"};
      string from=" FROM assets a JOIN locations l ON a.location=l.id WHERE "+String.Join(" AND ",filters);
      order=" ORDER BY "+sort[Math.Max(0,Math.Min(sort.Length-1,q.Sort))]+",a.name,a.id";
      return from;
    }
    internal void Annotate(LibraryItem item){
      using(var db=Open())db.Run("UPDATE assets SET favorite=?1,tags=?2,collection=?3,color=?4,rating=?5,bpm=?6,musicalkey=?7,category=?8 WHERE id=?9",
        item.Favorite?1:0,item.Tags,item.Collection,item.Color,item.Rating,item.Bpm,item.Key,item.Category,item.Id);
    }
    internal void Analyze(LibraryItem item,SourceSample source,bool bpm,CancellationToken token){
      double estimate=bpm?SampleDsp.EstimateBpm(source.Wave,token):item.Estimate;
      using(var db=Open())db.Run("UPDATE assets SET duration=?1,rate=?2,bits=?3,channels=?4,hash=?5,estimated=?6 WHERE id=?7 AND path=?8",
        source.Wave.Seconds,source.Wave.Rate,source.Wave.Bits,source.Wave.Channels,source.Hash,estimate,item.Id,item.Path);
    }
    internal void Identify(LibraryItem item,CancellationToken token){
      string hash=SampleStore.HashFile(item.Path,token);
      using(var db=Open())db.Run("UPDATE assets SET hash=?1 WHERE id=?2 AND path=?3",hash,item.Id,item.Path);
    }
    internal void Track(string id,string action){
      if(String.IsNullOrEmpty(id))return;
      if(action!="auditioned"&&action!="edited"&&action!="exported")throw new ArgumentException("Invalid usage event.");
      using(var db=Open())db.Run("UPDATE assets SET "+action+"=?1,uses=uses+1 WHERE id=?2",DateTime.UtcNow.Ticks,id);
    }
    internal LibraryItem VerifiedTake(string file,CancellationToken token){
      var source=SourceSample.Open(file,token);
      var item=Reference(file,token);Analyze(item,source,false,token);
      var fresh=Find(item.Id);
      if(fresh.Hash!=source.Hash)throw new IOException("Could not verify the recorded source.");
      return fresh;
    }
    internal LibraryItem Reference(string file,CancellationToken token){
      file=Path.GetFullPath(file);
      if(!File.Exists(file)||!Formats.Contains(Path.GetExtension(file).ToLowerInvariant()))throw new IOException("Select an existing supported audio file.");
      var locations=Locations();
      LibraryLocation location=null;string root=null;
      foreach(var candidate in locations.Where(x=>x.Enabled).OrderByDescending(x=>x.Path.Length)){
        string candidateRoot=candidate.Resolve();
        if(candidateRoot!=null&&file.StartsWith(candidateRoot.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)){location=candidate;root=candidateRoot;break;}
      }
      if(location==null){
        root=Path.GetDirectoryName(file);location=LibraryLocation.From(root);location.Recursive=false;Put(location);
      }
      string relative=file.Substring(root.TrimEnd('\\').Length+1);
      var info=new FileInfo(file);token.ThrowIfCancellationRequested();
      using(var db=Open()){
        db.Run(Upsert,location.Id,relative,file,info.Name,info.Extension.ToLowerInvariant(),Category(info.Name),info.Length,info.LastWriteTimeUtc.Ticks,DateTime.UtcNow.Ticks,"manual");
        return db.Rows("SELECT "+Columns+" FROM assets a JOIN locations l ON a.location=l.id WHERE a.location=?1 AND a.rel=?2",location.Id,relative).Select(Item).Single();
      }
    }
    internal void Relink(LibraryItem item,string replacement,bool move){
      var location=Locations().Single(l=>l.Id==item.Location);
      string root=location.Resolve();
      if(root==null)throw new IOException("Relink the sample's location first.");
      replacement=Path.GetFullPath(replacement);
      if(!replacement.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
        throw new IOException("Choose a file under the registered library location.");
      if(move){Core.CheckOutput(item.Path);Core.CheckOutput(replacement);}
      if(move&&Core.Isolated)throw new IOException("Original samples are protected in this candidate.");
      if(move&&location.ReadOnly)throw new IOException("This location is read-only in Session Deck.");
      if(!move&&!File.Exists(replacement))throw new FileNotFoundException("Relink target is missing.");
      using(var db=Open()){
        db.Run("BEGIN IMMEDIATE");
        bool moved=false;
        try{
          if(db.Scalar("SELECT id FROM assets WHERE path=?1 COLLATE NOCASE AND id<>?2 LIMIT 1",replacement,item.Id)!="")
            throw new IOException("The destination already has a different library record.");
          if(move){File.Move(item.Path,replacement);moved=true;}
          var file=new FileInfo(replacement);
          bool verified=move||!String.IsNullOrEmpty(item.Hash)&&String.Equals(SampleStore.HashFile(replacement,CancellationToken.None),item.Hash,StringComparison.OrdinalIgnoreCase);
          if(!move&&!String.IsNullOrEmpty(item.Hash)&&!verified)
            throw new InvalidDataException("The replacement differs from the saved sample checksum. Import it as a separate sample.");
          db.Run(@"UPDATE assets SET path=?1,rel=?2,name=?3,format=?4,missing=0,size=?5,modified=?6,
            hash=CASE WHEN ?7='1' THEN hash ELSE '' END,duration=CASE WHEN ?7='1' THEN duration ELSE 0 END,
            estimated=CASE WHEN ?7='1' THEN estimated ELSE 0 END WHERE id=?8",
            replacement,replacement.Substring(root.TrimEnd('\\').Length+1),file.Name,file.Extension.ToLowerInvariant(),file.Length,file.LastWriteTimeUtc.Ticks,verified?1:0,item.Id);
          db.Run("COMMIT");
        }catch{db.Run("ROLLBACK");if(moved)File.Move(replacement,item.Path);throw;}
      }
    }
  }
}
