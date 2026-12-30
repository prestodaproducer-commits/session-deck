// SPDX-License-Identifier: MIT
// Copyright © 2026 Black Eclipse Software LLC
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Sonus {
    public sealed class Preferences {
        public bool Fullscreen { get; set; }
        public string KeyboardShortcut { get; set; }
        public string DesktopReturnShortcut { get; set; }
        public bool ReduceMotion { get; set; }
        public int PollMilliseconds { get; set; }
        public string InstallerFolder { get; set; }
        public List<string> Favorites { get; set; }
        public HomeLayout Home { get; set; }
        public List<AudioMidiProfile> AudioMidi { get; set; }
        public string SelectedAudioMidi { get; set; }
        public List<string> RecentApps { get; set; }
        public string ProjectLocation { get; set; }
        public string VolumeId { get; set; }
        public string Vst2 { get; set; }
        public string FirmwareMidi { get; set; }
        public int FirmwareMidiChannel { get; set; }
        public bool FirmwareNativeMode { get; set; }
        public Dictionary<string,int> FirmwareClocks { get; set; }
        public List<string> RecentFirmware { get; set; }
        public List<string> Libraries { get; set; }
        public List<MusicApp> Applications { get; set; }
        public Dictionary<string,int> Sorts {get;set;}
        public string LabBackend {get;set;} = "Shared";
        public string LabDriver {get;set;}
        public int LabPair {get;set;}
        public string LabOutput {get;set;}
        public int LabBuffer {get;set;} = 20;
        public int NativeAudioVolume {get;set;} = 25;
        public bool NativeAudioMuted {get;set;}
        public LibraryQuery LibraryView {get;set;}
        public string ImportFolder {get;set;}
        public string ExportFolder {get;set;}
        public string TransferFolder {get;set;}
        public bool AutoPreview {get;set;}
        public bool PreviewLoop {get;set;}
        public int PreviewVolume {get;set;}
        public bool LibraryMigrated {get;set;}
        public Preferences() {
            PollMilliseconds = 3000;
            KeyboardShortcut = "LeftStick";
            DesktopReturnShortcut = "Off";
            Favorites = new List<string>();
            RecentApps = new List<string>();
            FirmwareClocks = new Dictionary<string,int>();
            RecentFirmware = new List<string>();
            ProjectLocation = "SSD";

            Sorts=new Dictionary<string,int>();
            LibraryView=new LibraryQuery();
            PreviewVolume=50;
            Libraries = new List<string>();
            Applications = new List<MusicApp>();
        }
    }

    public sealed class MusicApp {
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string Executable { get; set; }
        public string Source { get; set; }
        public string Extensions { get; set; }
        public bool Installed { get { return File.Exists(Executable); } }
        public string Mode { get; set; }
        public string[] Content { get; set; }
        public string[] Plugins { get; set; }
        public string Icon { get { return Executable; } }
    }

    internal static class Core {
        // Only the evaluation wrapper enables these guards. Keep normal launcher routes unchanged.
        internal static bool Isolated=false;
        internal static void RequireInstalled(){
            if(Isolated)throw new InvalidOperationException("System and installation changes are disabled in the isolated candidate.");
        }
        internal static bool PrivatePath(string path){
            return Path.GetFullPath(path).StartsWith(UserData.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
        }
        internal static void CheckOutput(string path,bool replace=false){
            LibrarySql.VerifyPath(Path.GetFullPath(path)+"\\");
            if(!Isolated)return;
            string full=Path.GetFullPath(path);
            LibrarySql.VerifyPath(full+"\\");
            if(full.StartsWith(@"S:\",StringComparison.OrdinalIgnoreCase)||
               full.IndexOf(@"\SONUS_LIBRARY\",StringComparison.OrdinalIgnoreCase)>=0||
               full.StartsWith(@"\\",StringComparison.Ordinal)||full.IndexOf(':',2)>=0||
               (replace&&!PrivatePath(full)))
                throw new IOException("Protected destination. Save a new copy in your private Sample Lab folder.");
            string drive=Path.GetPathRoot(full);
            if(!String.Equals(drive,Path.GetPathRoot(UserData),StringComparison.OrdinalIgnoreCase)&&
               String.Equals(new DriveInfo(drive).VolumeLabel,"SONUS_LIBRARY",StringComparison.OrdinalIgnoreCase))
                throw new IOException("The original sample volume is read-only in this candidate.");
            for(var dir=new DirectoryInfo(full);dir!=null;dir=dir.Parent)
                if((dir.Exists||File.Exists(dir.FullName))&&(File.GetAttributes(dir.FullName)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Choose a local destination without linked folders.");
        }
        internal static readonly string BetaRoot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        // Keep mod tools and catalogs local. Retain legacy path checks for data safety.
        static readonly string Installed = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory),"SONUS-DECK");
        internal static readonly string Root = BetaRoot;
        internal static readonly string ProductionData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SonusDeck");
        internal static readonly string UserData = Path.Combine(BetaRoot,"Data");
        internal static readonly string Projects = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Music","SONUS Projects");
        internal static readonly string JsonPath = Path.Combine(UserData, "preferences.json");
        internal static readonly string Vst3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VST3");
        internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4194304 };
        internal static readonly string[] LibraryNames = { "Samples", "Loops", "One-Shots", "Presets", "Instrument Libraries", "Archives", "Exports" };

        internal static Preferences Load(string path = null) {
            path = path ?? JsonPath;
            if (!File.Exists(path)) return new Preferences();
            try { return Json.Deserialize<Preferences>(File.ReadAllText(path)) ?? new Preferences(); }
            catch (Exception error) {
                Log(error);
                try { return Json.Deserialize<Preferences>(File.ReadAllText(path + ".previous")) ?? new Preferences(); }
                catch (IOException) { return new Preferences(); }
                catch (UnauthorizedAccessException) { return new Preferences(); }
                catch (ArgumentException) { return new Preferences(); }
                catch (InvalidOperationException) { return new Preferences(); }
            }
        }
        internal static void Save(Preferences preferences, string path = null) {
            path = path ?? JsonPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string next = path + ".new";
            File.WriteAllText(next, Json.Serialize(preferences));
            if (File.Exists(path)) File.Replace(next, path, path + ".previous");
            else File.Move(next, path);
        }
        internal static void Log(Exception error) {
            try { Directory.CreateDirectory(UserData); File.AppendAllText(Path.Combine(UserData, "launcher.log"), DateTimeOffset.Now + " " + error + Environment.NewLine); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        internal static void Open(string target) {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, WorkingDirectory = File.Exists(target) ? Path.GetDirectoryName(target) : Root });
        }
        internal static string VolumeIdentity(string root) {
            var volume = new System.Text.StringBuilder(128);
            return GetVolumeNameForVolumeMountPoint(root, volume, volume.Capacity) ? volume.ToString() : null;
        }
        internal static string Library(Preferences preferences) {
            var matches = new List<string>();
            string systemDrive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            foreach (DriveInfo drive in DriveInfo.GetDrives()) {
                try {
                    if (!drive.IsReady) continue;
                    var volume = new System.Text.StringBuilder(128);
                    if (!String.IsNullOrWhiteSpace(preferences.VolumeId)) {
                        if (GetVolumeNameForVolumeMountPoint(drive.Name, volume, volume.Capacity) &&
                            String.Equals(volume.ToString(), preferences.VolumeId, StringComparison.OrdinalIgnoreCase))
                            return drive.RootDirectory.FullName;
                    } else if (!String.Equals(drive.Name, systemDrive, StringComparison.OrdinalIgnoreCase) &&
                        String.Equals(drive.VolumeLabel, "SONUS_LIBRARY", StringComparison.OrdinalIgnoreCase)) {
                        matches.Add(drive.RootDirectory.FullName);
                    }
                } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return matches.Count == 1 ? matches[0] : null;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeNameForVolumeMountPoint(string root, System.Text.StringBuilder volume, int capacity);

        internal static IEnumerable<string> Children(string folder) {
            try { return Directory.GetFileSystemEntries(folder); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
            catch (ArgumentException) { return new string[0]; }
        }
        internal static IEnumerable<string> Walk(string root, int depth, int limit) {
            var pending = new Queue<KeyValuePair<string, int>>();
            if (!String.IsNullOrWhiteSpace(root)) pending.Enqueue(new KeyValuePair<string, int>(root, 0));
            int count = 0;
            while (pending.Count > 0 && count < limit) {
                var item = pending.Dequeue();
                foreach (string entry in Children(item.Key)) {
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(entry); }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                    yield return entry;
                    if (++count >= limit) yield break;
                    if ((attributes & FileAttributes.Directory) != 0 && item.Value < depth)
                        pending.Enqueue(new KeyValuePair<string, int>(entry, item.Value + 1));
                }
            }
        }
        internal static IEnumerable<string> PluginPaths(Preferences preferences) {
            string userVst3 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common", "VST3");
            return new[] { Vst3, userVst3 }.SelectMany(root => Walk(root, 3, 3000)).Where(p => p.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)&&
                p.IndexOf(".vst3"+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)<0)
                .Concat(new[]{Path.Combine(Path.GetDirectoryName(Vst3),"CLAP"),Path.Combine(Path.GetDirectoryName(userVst3),"CLAP")}
                    .SelectMany(root=>Walk(root,2,2000)).Where(path=>path.EndsWith(".clap",StringComparison.OrdinalIgnoreCase)&&File.Exists(path)))
                .Concat(Walk(preferences.Vst2, 2, 1000).Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)));
        }

        internal static MusicApp[] Discover(Preferences preferences, string[] extraDirectories = null) {
            var applications = Json.Deserialize<MusicApp[]>(File.ReadAllText(Path.Combine(Root, "config", "applications.json")));
            var installed = new List<Tuple<string, string, string>>();
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var registry = RegistryKey.OpenBaseKey(hive, view))
            using (var uninstall = registry.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
                if (uninstall == null) continue;
                foreach (string key in uninstall.GetSubKeyNames())
                using (var app = uninstall.OpenSubKey(key)) {
                    if (app == null) continue;
                    string name = Convert.ToString(app.GetValue("DisplayName"));
                    if (!applications.Any(a => name.StartsWith(a.Name == "Ableton Live 12 Suite" ? "Ableton Live 12" : a.Name, StringComparison.OrdinalIgnoreCase))) continue;
                    string icon = Convert.ToString(app.GetValue("DisplayIcon"));
                    var iconPath = Regex.Match(icon, @"^\s*""?(.*?\.exe)(?:""|,|\s|$)", RegexOptions.IgnoreCase);
                    if (iconPath.Success) installed.Add(Tuple.Create(Environment.ExpandEnvironmentVariables(iconPath.Groups[1].Value), name, Convert.ToString(app.GetValue("DisplayVersion"))));
                    string location = Environment.ExpandEnvironmentVariables(Convert.ToString(app.GetValue("InstallLocation")));
                    if (Path.IsPathRooted(location))
                        foreach (string path in Walk(location, 1, 400).Where(IsExecutable))
                            installed.Add(Tuple.Create(path, name, Convert.ToString(app.GetValue("DisplayVersion"))));
                }
            }
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = shellType == null ? null : Activator.CreateInstance(shellType);
            if (shell != null) {
                try {
                    foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                    foreach (string shortcut in Walk(Environment.GetFolderPath(folder), 4, 2000).Where(p => p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))) {
                        string name = Path.GetFileNameWithoutExtension(shortcut);
                        if (!applications.Any(a => name.StartsWith(a.Name == "Ableton Live 12 Suite" ? "Ableton Live 12" : a.Name, StringComparison.OrdinalIgnoreCase))) continue;
                        object link = null;
                        try {
                            link = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { shortcut });
                            string target = Convert.ToString(link.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, link, null));
                            if (IsExecutable(target)) installed.Add(Tuple.Create(target, name, ""));
                        } catch (Exception error) { Log(error); }
                        finally { if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link); }
                    }
                } finally { if (Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
            }
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var knownDirectories = new[] { Path.Combine(data, "Ableton"), Path.Combine(programs, "Ableton"), Path.Combine(programs, "Image-Line"), Path.Combine(programs, "Scaler Music"), Path.Combine(programs,"Native Instruments"), Path.Combine(programs,"Native Access"), Path.Combine(programs,"LMMS"), Path.Combine(programs,"Audacity"), Path.Combine(programs,"iLok"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Arturia","Arturia Software Center"),
                Path.Combine(programs, "Reason Studios"), Path.Combine(programs, "Propellerhead"), Path.Combine(programs, "Spectrasonics") };
            foreach(string name in new[]{"Omnisphere","Keyscape","Trilian","Stylus RMX"}){
                string standalone=Path.Combine(data,"Spectrasonics",name+".exe");
                if(IsExecutable(standalone))installed.Add(Tuple.Create(standalone,"",""));
            }
            foreach (string directory in (extraDirectories ?? new string[0]).Concat(knownDirectories))
            foreach (string candidate in Walk(directory, 3, 1400).Where(IsExecutable))
                installed.Add(Tuple.Create(candidate, "", ""));
            foreach (MusicApp app in applications) {
                var matches = installed.Where(i => Matches(app.Name, i.Item1)).OrderByDescending(i => VersionOf(i.Item1)).ToArray();
                if (matches.Length == 0) continue;
                app.Executable = matches[0].Item1;
                string registered=matches[0].Item3;
                string product=FileVersionInfo.GetVersionInfo(app.Executable).ProductVersion;
                app.Version=app.Name=="Ableton Live 12 Suite"&&!String.IsNullOrWhiteSpace(product)?product:
                    String.IsNullOrWhiteSpace(registered)?VersionOf(app.Executable).ToString():registered;
            }
            return applications.Concat(SoftwareCatalog.Installed()).GroupBy(app=>app.Name,StringComparer.OrdinalIgnoreCase).Select(group=>group.OrderByDescending(app=>app.Installed).First()).Concat((preferences.Applications ?? new List<MusicApp>()).Where(a => a != null && IsExecutable(a.Executable))).ToArray();
        }
        internal static bool IsExecutable(string path) {
            return !String.IsNullOrWhiteSpace(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(path) && File.Exists(path);
        }
        static Version VersionOf(string path) {
            try {
                var value = FileVersionInfo.GetVersionInfo(path);
                return new Version(value.FileMajorPart, value.FileMinorPart, value.FileBuildPart, value.FilePrivatePart);
            } catch (Exception) { return new Version(0, 0); }
        }
        static bool Matches(string app, string path) {
            if (!IsExecutable(path)) return false;
            string name = Path.GetFileNameWithoutExtension(path);
            if (app == "Ableton Live 12 Suite") return Regex.IsMatch(name, @"^Ableton Live 12 Suite(?: \d.*)?$", RegexOptions.IgnoreCase);
            if (app == "Reason") return Regex.IsMatch(name, @"^Reason(?: \d+)?$", RegexOptions.IgnoreCase);
            if (app == "Maschine") return Regex.IsMatch(name, @"^Maschine(?: \d+)?$", RegexOptions.IgnoreCase);
            if (app == "FL Studio") return Regex.IsMatch(name, @"^FL(?:64| Studio)?$", RegexOptions.IgnoreCase);
            return String.Equals(name, app, StringComparison.OrdinalIgnoreCase);
        }

        internal static string Tool(string executable, string arguments) {
            string path = Path.Combine(Environment.SystemDirectory, executable);
            using (var process = Process.Start(new ProcessStartInfo(path, arguments) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(12000)) { process.Kill(); throw new TimeoutException(executable + " timed out."); }
                if (process.ExitCode != 0) throw new InvalidOperationException(executable + " returned " + process.ExitCode + ": " + error.Result.Trim());
                return output.Result.Trim();
            }
        }
        internal static readonly string[] ProfileNames = { "Studio Performance", "Portable Production", "Battery Saver", "Recording" };
        internal static readonly string[] ProfileIds = { "e293f2cb-58bc-47cf-a247-8de5f216e500", "e293f2cb-58bc-47cf-a247-8de5f216e501", "e293f2cb-58bc-47cf-a247-8de5f216e502", "e293f2cb-58bc-47cf-a247-8de5f216e503" };
        [DllImport("PowrProf.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("PowrProf.dll")] static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr subgroup, IntPtr setting, byte[] value, ref uint size);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr value);
        internal static Guid ActiveProfile() {
            IntPtr handle;
            if (PowerGetActiveScheme(IntPtr.Zero, out handle) != 0 || handle == IntPtr.Zero) return Guid.Empty;
            try { return (Guid)Marshal.PtrToStructure(handle, typeof(Guid)); }
            finally { LocalFree(handle); }
        }
        internal static string Profile() {
            Guid id = ActiveProfile();
            if (id == Guid.Empty) return "Unavailable";
            uint size = 0;
            PowerReadFriendlyName(IntPtr.Zero, ref id, IntPtr.Zero, IntPtr.Zero, null, ref size);
            if (size == 0 || size > 4096) return id.ToString();
            byte[] value = new byte[size];
            if (PowerReadFriendlyName(IntPtr.Zero, ref id, IntPtr.Zero, IntPtr.Zero, value, ref size) != 0) return id.ToString();
            return System.Text.Encoding.Unicode.GetString(value).TrimEnd('\0');
        }
        internal static void SelectProfile(int index) {
            RequireInstalled();
            Tool("powercfg.exe", "/setactive " + ProfileIds[index]);
            if (ActiveProfile() != new Guid(ProfileIds[index])) throw new InvalidOperationException("Windows did not activate the selected profile.");
        }
        internal static string Capacity(string root) {
            if (root == null) return "Unavailable";
            try {
                var drive = new DriveInfo(root);
                return String.Format("{0:N1} GB free of {1:N1} GB{2}", drive.AvailableFreeSpace / 1e9, drive.TotalSize / 1e9,
                    drive.AvailableFreeSpace * 10 < drive.TotalSize ? "  ·  LOW SPACE" : "");
            } catch (IOException) { return "Unavailable"; }
            catch (UnauthorizedAccessException) { return "Unavailable"; }
        }
        internal static string Network() {
            return NetworkInterface.GetIsNetworkAvailable() ? "Connected to network" : "Offline";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        internal sealed class MemoryStatus {
            public uint Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
            public uint Load;
            public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }
        [DllImport("kernel32.dll")] internal static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus status);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        internal sealed class CpuUsage {
            long lastIdle, lastKernel, lastUser;
            internal string Sample() {
                long idle, kernel, user;
                if (!GetSystemTimes(out idle, out kernel, out user)) return "Unavailable";
                long total = kernel - lastKernel + user - lastUser;
                string value = lastKernel == 0 || total <= 0 ? "Sampling…" : String.Format("{0:F1}%", 100.0 * (total - (idle - lastIdle)) / total);
                lastIdle = idle; lastKernel = kernel; lastUser = user;
                return value;
            }
        }
    }
}
