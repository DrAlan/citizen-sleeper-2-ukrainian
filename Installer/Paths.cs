using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SetupUA
{
    internal static class Paths
    {
        internal const string Game = "Citizen Sleeper 2";
        internal const string Managed = Game + "_Data/Managed/";
        internal static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        // .NET Framework has Trim(char[]) but not Trim(char).
        internal static string CleanInput(string value)
        {
            return (value ?? String.Empty).Trim().Trim(new char[] { '"' }).Trim();
        }
        internal static string Full(string path)
        {
            Package.Require(!String.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) &&
                !path.StartsWith(@"\\") && !path.StartsWith("//"), "Виберіть локальну папку гри.");
            if (Path.DirectorySeparatorChar == '\\')
                Package.Require(Regex.IsMatch(path, @"^[A-Za-z]:[\\/]") && path.IndexOf(':',2) < 0 &&
                    !Regex.IsMatch(path, @"(?:^|[\\/])[^\\/]*[ .](?:[\\/]|$)"), "Некоректний шлях до папки.");
            string full = Path.GetFullPath(path);
            Package.Require(full.Length > Path.GetPathRoot(full).Length, "Виберіть папку гри.");
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        // Also check every existing ancestor when the target does not yet exist.
        internal static string Guard(string path)
        {
            path = Path.GetFullPath(path);
            for (string p=path; !String.IsNullOrEmpty(p); p=Path.GetDirectoryName(p))
            {
                try
                {
                    if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Шлях містить посилання або точку з’єднання. Виберіть справжню папку. " + p);
                }
                catch (FileNotFoundException) {}
                catch (DirectoryNotFoundException) {}
            }
            return path;
        }
        internal static string Inside(string root, string key)
        {
            string p = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
            Package.Require(p.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Шлях за межами папки.");
            return Guard(p);
        }
        internal static void Closed()
        {
            Process[] games = Process.GetProcessesByName(Game);
            foreach (Process game in games) game.Dispose();
            Package.Require(games.Length == 0, "Спершу закрийте Citizen Sleeper 2.");
        }
        internal static void Verify(string root, bool install)
        {
            string exe = Inside(root, Game + ".exe");
            Package.Require(File.Exists(exe), "Не знайдено Citizen Sleeper 2.exe. Виберіть папку гри у Steam.");
            using (var br = new BinaryReader(File.OpenRead(exe)))
            {
                Package.Require(br.BaseStream.Length >= 128 && br.ReadUInt16()==0x5A4D,"Некоректний EXE гри.");
                br.BaseStream.Position = 60;
                br.BaseStream.Position = br.ReadUInt32();
                Package.Require(br.ReadUInt32() == 0x4550 && br.ReadUInt16() == 0x8664, "Потрібна гра для Windows x64.");
            }
            Package.Require(Directory.Exists(Inside(root, Game + "_Data")), "Не знайдено Citizen Sleeper 2_Data.");
            if (!install) return;
            foreach (string dll in new[]{"UnityEngine", "UnityEngine.CoreModule", "UnityEngine.UIModule", "UnityEngine.UI",
                     "Unity.TextMeshPro", "UnityEngine.TextRenderingModule", "Newtonsoft.Json"})
                Package.Require(File.Exists(Inside(root, Managed + dll + ".dll")), "У Managed немає " + dll + ".dll.");
            foreach (var item in new Dictionary<string,string> {
                {Managed+"Assembly-CSharp.dll","cead860e0602288d7174e25a8caf786768a061db064114981709ae5b366b7fd6"},
                {Managed+"Assembly-CSharp-firstpass.dll","597c67803d2d4dfa436998833392b71228fd7e20df41b46ff704c855919ee771"},
                {Managed+"Ink-Libraries.dll","4d3cfb2fa99cf3031fceb1e2f1a448069ca85afaa413c30dcfd722f0904b9088"},
                {Game+"_Data/sharedassets0.assets","aa646d83788cefabd33d7e783b98b1e06f4797332fcc83cc4dc0203aa0634f21"}
            })
                Package.Require(Package.Digest(Inside(root,item.Key))==item.Value,
                   "Файл " + Path.GetFileName(item.Key) + " відрізняється від перевіреної версії 1.2.26. Можлива інша збірка гри або модифікація.");
        }
        internal static IEnumerable<string> Tree(string dir)
        {
            if (!Directory.Exists(Guard(dir))) yield break;
            foreach (string p in Directory.GetFileSystemEntries(dir))
            {
                Guard(p);
                if (Directory.Exists(p)) { foreach (string f in Tree(p)) yield return f; }
                else yield return p;
            }
        }
        internal const string DefaultFolder = "Citizen Sleeper 2 Starward Vector";
        const string SteamManifest = "appmanifest_2442460.acf";
        const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 2442460";

        // Discovery only proposes local paths. The actual install still requires a full
        // game/version/loader check, a preview and a second explicit confirmation.
        internal sealed class Results
        {
            internal readonly List<string> Matches = new List<string>();
            internal readonly HashSet<string> Libraries = new HashSet<string>(IgnoreCase);
            internal int Skipped;
            internal string Single { get { return Matches.Count==1 ? Matches[0] : ""; } }
            internal string Status
            {
                get
                {
                    if (Matches.Count==1) return "Папку гри знайдено";
                    if (Matches.Count>1) return "Знайдено кілька копій гри";
                    return "Папку гри не знайдено";
                }
            }
        }
        static bool LocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.StartsWith(@"\") || path.StartsWith("//")) return false;
            if (Path.DirectorySeparatorChar!='\\') return path.StartsWith("/");
            if (!Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]") || path.IndexOf(':',2)>=0) return false;
            DriveType type = new DriveInfo(path.Substring(0,1)).DriveType;
            return type==DriveType.Fixed || type==DriveType.Removable;
        }
        static void AddLocal(HashSet<string> set,string path,Results result)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path)) return;
                path=CleanInput(path);
                if (LocalPath(path)) set.Add(Full(path));
            }
            catch (Exception) { result.Skipped++; }
        }
        // Steam can refresh its metadata while the installer is open.
        static string Metadata(string path, Results result)
        {
            try
            {
                if (!File.Exists(path)) return "";
                using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    if (stream.Length>4194304) { result.Skipped++; return ""; }
                    using (var reader=new StreamReader(stream,Encoding.UTF8,true)) return reader.ReadToEnd();
                }
            }
            catch (Exception) { result.Skipped++; return ""; }
        }
        static void ReadLocations(string path, Results result)
        {
            foreach (Match m in Regex.Matches(Metadata(path,result),
                @"(?:^|[\r\n{])[\t ]*""(?:path|[0-9]+)""\s*""([^""\r\n]+)""", RegexOptions.IgnoreCase))
                AddLocal(result.Libraries,m.Groups[1].Value.Replace(@"\\",@"\"),result);
        }
        static void RegistryPaths(RegistryHive hive,RegistryView view,HashSet<string> clients,HashSet<string> installed,Results r)
        {
            using (RegistryKey root=RegistryKey.OpenBaseKey(hive,view))
            foreach (string sub in new[]{@"SOFTWARE\Valve\Steam",Uninstall})
            try
            {
                using (RegistryKey key=root.OpenSubKey(sub,false))
                {
                    if(key==null) continue;
                    if (sub==Uninstall) AddLocal(installed,key.GetValue("InstallLocation") as string,r);
                    else
                    {
                        foreach(string name in new[]{"SteamPath","InstallPath"}) AddLocal(clients,key.GetValue(name) as string,r);
                        string exe=key.GetValue("SteamExe") as string;
                        if(!String.IsNullOrEmpty(exe)) AddLocal(clients,Path.GetDirectoryName(CleanInput(exe)),r);
                    }
                }
            }
            catch (Exception) { r.Skipped++; }
        }

        internal static Results Search(IEnumerable<string> clients,IEnumerable<string> installed,IEnumerable<string> drives)
        {
            var result=new Results();
            var seeds=new HashSet<string>(IgnoreCase);
            var candidates=new HashSet<string>(IgnoreCase);
            foreach(string p in installed) AddLocal(candidates,p,result);
            foreach(string p in clients) AddLocal(seeds,p,result);
            // Probe a short list of conventional locations only. No recursive disk scan.
            foreach(string disk in drives)
            foreach(string folder in new[]{"SteamLibrary","Steam","Games/SteamLibrary","Games/Steam","Program Files (x86)/Steam","Program Files/Steam"})
                try { AddLocal(seeds,Path.Combine(disk,folder.Replace('/',Path.DirectorySeparatorChar)),result); }
                catch (Exception) { result.Skipped++; }
            foreach (string s in seeds)
            {
                if (!Directory.Exists(s)) continue;
                result.Libraries.Add(s);
                ReadLocations(Path.Combine(s,"steamapps","libraryfolders.vdf"),result);
                ReadLocations(Path.Combine(s,"config","libraryfolders.vdf"),result);
            }
            foreach (string library in result.Libraries)
            try
            {
                string apps=Path.Combine(library,"steamapps");
                string common=Path.Combine(apps,"common");
                if (!Directory.Exists(common)) continue;
                AddLocal(candidates,Path.Combine(common,DefaultFolder),result);
                string manifest=Metadata(Path.Combine(apps,SteamManifest),result);
                Match m=Regex.Match(manifest,@"""installdir""\s*""([^""/\\:\r\n]+)""",RegexOptions.IgnoreCase);
                if (m.Success && m.Groups[1].Value.Trim(' ','.').Length>0)
                    AddLocal(candidates,Path.Combine(common,m.Groups[1].Value),result);
            }
            catch (Exception) { result.Skipped++; }
            foreach (string path in candidates)
            try
            {
                if (File.Exists(Path.Combine(path,Game+".exe")) && Directory.Exists(Path.Combine(path,Game+"_Data")))
                    result.Matches.Add(path);
            }
            catch (Exception) { result.Skipped++; }
            result.Matches.Sort(IgnoreCase);
            return result;
        }

        internal static Results Discover()
        {
            var clients=new HashSet<string>(IgnoreCase);
            var installed=new HashSet<string>(IgnoreCase);
            var disks=new List<string>();
            var registry=new Results();
            foreach (var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach (var view in new[]{RegistryView.Registry32,RegistryView.Registry64})
                try { RegistryPaths(hive,view,clients,installed,registry); }
                catch (Exception) { registry.Skipped++; }
            foreach (var location in new[]{Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.ProgramFiles})
            {
                string programFiles=Environment.GetFolderPath(location);
                if (!String.IsNullOrEmpty(programFiles)) AddLocal(clients,Path.Combine(programFiles,"Steam"),registry);
            }
            try
            {
                foreach (DriveInfo disk in DriveInfo.GetDrives())
                try
                {
                    if ((disk.DriveType==DriveType.Fixed || disk.DriveType==DriveType.Removable) && disk.IsReady)
                        disks.Add(disk.RootDirectory.FullName);
                }
                catch (Exception) { registry.Skipped++; }
            }
            catch (Exception) { registry.Skipped++; }
            var result=Search(clients,installed,disks);
            result.Skipped+=registry.Skipped;
            return result;
        }
    }
}
