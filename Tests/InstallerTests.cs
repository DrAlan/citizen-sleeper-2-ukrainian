using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.IO.Compression;
using SetupUA;

class InstallerTests
{
    static int n;
    static string root, local, sandbox;
    static Package pkg;
    static void Assert(bool test,string label)
    {
        if (!test) throw new Exception(label);
        Console.WriteLine("PASS "+(++n)+"  "+label);
    }
    static void Fails(Action act,string label,string message)
    {
        try { act(); } catch(Exception e) { if (e.Message.Contains(message)) { Assert(true,label); return; } throw; }
        throw new Exception("Should have failed: "+label);
    }
    static Plan Get(Mode mode=Mode.Install) { return new Plan(pkg,root,mode,local); }
    static Plan Clean() { return new Plan(pkg,root,Mode.Full,local,true); }
    static void TestCleanup(byte[] sample)
    {
        string[] keys={"BepInEx/cache/chainloader_typeloader.dat","BepInEx/cache/harmony_interop_cache.dat",
            "BepInEx/config/BepInEx.cfg","BepInEx/config/local.cs2.ukrainian.prototype.cfg","BepInEx/LogOutput.log"};
        Func<bool> kept=()=>keys.All(k=>File.Exists(P(k)) && File.ReadAllBytes(P(k)).SequenceEqual(sample));
        foreach(string k in keys) Write(k,sample);
        Directory.CreateDirectory(P("BepInEx/patchers"));
        Write("changelog.txt",sample);
        Fails(()=>new Plan(pkg,root,Mode.Remove,local,true),"Cleanup not available for mod-only removal","лише");
        Plan initial=Get(Mode.Full);
        Assert(initial.Count==27 && initial.LocalCount==0 && kept(),"Preserve all five runtime files by default");
        string display=Plan.DisplayFolder(root,true);
        string[] outside={"winhttp.dll","doorstop_config.ini",".doorstop_version"};
        Assert(Plan.DisplayFolder(@"g:\CS2-UA-Test",true)==@"G:\CS2-UA-Test\BepInEx" &&
            Plan.DisplayFolder("g:/CS2-UA-Test/",true)==@"G:\CS2-UA-Test\BepInEx" &&
            Plan.DisplayFolder(@"D:\Мої ігри\Тест\",false)==@"D:\Мої ігри\Тест\BepInEx\plugins\CS2Ukrainian",
            "Correct Windows target display with lower-case drive, trailing separator and Ukrainian names");
        Assert(initial.PreviewText.Contains(display+"\r\n") && initial.Confirmation.Contains(display+"\r\n") &&
            !initial.Confirmation.EndsWith("\r\n"+root,StringComparison.Ordinal) && !initial.PreviewText.EndsWith("\r\n"+root,StringComparison.Ordinal),
            "Full removal preview and confirmation point to BepInEx, not game root");
        Assert(outside.All(k=>initial.Confirmation.Contains(k) && initial.PreviewText.Contains(k)) &&
            !initial.Confirmation.Contains("LogOutput.log"),"Full removal separately identifies only planned game-root files");
        initial.Apply();
        Assert(initial.RemovalResult.Contains(display) && initial.RemovalResult.Contains(@"config\BepInEx.cfg"),
            "Retained files identified relative to full BepInEx path");
        Assert(!Directory.Exists(P("BepInEx/core")) && !Directory.Exists(P("BepInEx/plugins")) &&
            !Directory.Exists(P("BepInEx/patchers")) && !Directory.Exists(P("BepInEx/CS2UA-notices")) &&
            kept() && initial.RemovalResult.Contains("5"),"Remove known empty folders and report retained files");
        Assert(Get(Mode.Full).Count==0 && kept(),"A second full removal without opt-in does not clean settings");
        Fails(()=>new Plan(pkg,root,Mode.Full,local+"-other",true),"No cleanup without same-path ownership history","не додавав");
        string receipt=Path.Combine(initial.DirectoryName,"done.tsv");
        string saved=File.ReadAllText(receipt);
        File.WriteAllText(receipt,"operation\tFull\n");
        Fails(()=>Clean(),"No cleanup with an incomplete prior receipt","не додавав");
        File.WriteAllText(receipt,saved);
        Write("BepInEx/plugins/extra/foreign.dll",sample);
        Fails(()=>Clean(),"Remnants blocked by another plugin","інші файли");
        File.Delete(P("BepInEx/plugins/extra/foreign.dll"));
        Directory.Delete(P("BepInEx/plugins/extra"));
        Write("BepInEx/config/custom.cfg",sample);
        Fails(()=>Clean(),"Remnants blocked by unknown settings","Невідом");
        File.Delete(P("BepInEx/config/custom.cfg"));
        Plan leftover=Clean();
        string[] localNames=keys.Select(k=>k.Substring("BepInEx/".Length).Replace('/','\\')).ToArray();
        Assert(leftover.LeftoversOnly && leftover.Count==5 && leftover.LocalCount==5 && kept() &&
            localNames.All(k=>leftover.Confirmation.Contains(k) && leftover.PreviewText.Contains(k)),
            "Five Windows-style relative file names in cleanup preview and confirmation");
        Assert(new[]{leftover.PreviewText,leftover.Confirmation}.All(t=>t.Contains(display+"\r\n") &&
            !outside.Any(k=>t.Contains(k)) && !t.Contains("BepInEx/") && !t.Contains(@"BepInEx\BepInEx") &&
            !t.EndsWith("\r\n"+root,StringComparison.Ordinal)),"Cleanup displays only the BepInEx folder and its relative entries");
        Write(keys[0],new byte[]{42});
        Assert(Clean().Fingerprint!=leftover.Fingerprint,"Preview tied to exact runtime bytes");
        Fails(()=>leftover.Apply(),"Reject changed local cache","змінився");
        Write(keys[0],sample);
        Assert(kept(),"No deletion after changed cache");
        // Simulate loss of power during opt-in cleanup and verify exact recovery.
        var interrupted=Clean();
        string dir=interrupted.DirectoryName;
        foreach(string k in keys)
        {
            var backup=Path.Combine(dir,"before",k);
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            File.Copy(P(k),backup);
        }
        string pendingFile=Path.Combine(dir,"pending.tsv");
        string rows="operation\tFull\n"+String.Join("",keys.Select(k=>"change\t"+k+"\t"+Package.Hash(sample)+"\t-\tCS2UA-local-v1\n"));
        File.WriteAllText(pendingFile,rows.Replace(keys[0],"BepInEx/cache/other.dat"));
        Fails(()=>Get(Mode.Full),"Recovery rejects unrelated cache names","Пошкоджений");
        File.WriteAllText(pendingFile,rows);
        File.Delete(P(keys[0])); File.Delete(P(keys[4]));
        var recovery=Get(Mode.Full);
        Assert(recovery.Action==Mode.Recover && recovery.Count==5,"Runtime file recovery recognized");
        recovery.Apply();
        Assert(kept(),"Interrupted cleanup restored all five backup bytes");
        var final=Clean();
        final.Apply();
        Assert(!Directory.Exists(P("BepInEx")) && File.ReadAllBytes(P("changelog.txt")).SequenceEqual(sample),
            "Runtime-only cleanup removed empty BepInEx tree and preserved root changelog");
        Assert(keys.All(k=>File.ReadAllBytes(Path.Combine(final.DirectoryName,"before",k)).SequenceEqual(sample)),
            "Five byte-exact backups for opt-in cleanup");
        Get().Apply();
        foreach(string k in keys) Write(k,sample);
        Directory.CreateDirectory(P("BepInEx/patchers"));
        var opt=Clean();
        Assert(opt.Count==32 && opt.LocalCount==5 && opt.Fingerprint!=Get(Mode.Full).Fingerprint,
            "27 payload plus five optional files in one transaction");
        Assert(new[]{opt.PreviewText,opt.Confirmation}.All(t=>t.Contains(display) &&
            outside.All(k=>t.Contains(k)) && localNames.All(k=>t.Contains(k))),
            "Combined removal shows both groups of targets");
        opt.Apply();
        Assert(!Directory.Exists(P("BepInEx")) && opt.RemovalResult.Contains("Папку BepInEx прибрано"),
            "Complete clean removal after a fresh install");
        Get().Apply();
        Directory.CreateDirectory(P("BepInEx/unrelated-empty"));
        Write("BepInEx/cache/unknown.dat",sample);
        var limited=Clean();
        limited.Apply();
        Assert(Directory.Exists(P("BepInEx/unrelated-empty")) &&
            File.ReadAllBytes(P("BepInEx/cache/unknown.dat")).SequenceEqual(sample),"No wildcard cleanup, no removal of unknown folders");
        File.Delete(P("BepInEx/cache/unknown.dat"));
        Directory.Delete(P("BepInEx/unrelated-empty"));
        Get().Apply();
    }
    static string P(string key) { return Path.Combine(root,key); }
    static void Write(string key,byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(P(key)));
        File.WriteAllBytes(P(key),bytes);
    }
    static void FillZip(string path)
    {
        using (var z=new ZipArchive(File.OpenRead(path),ZipArchiveMode.Read))
        foreach(var f in z.Entries)
            using(var b=new MemoryStream()) using (var input=f.Open()) { input.CopyTo(b); Write(f.FullName,b.ToArray()); }
    }
    static void CheckPackage()
    {
        Assert(pkg.Hashes.All(i=>Package.Digest(P(i.Key))==i.Value),"Every installed byte matches embedded content");
    }
    static void Main(string[] args)
    {
        // Only copy test inputs into a new temporary directory. Never modify the original game.
        sandbox=Path.Combine(Path.GetTempPath(),"CS2 тест "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        try { Run(args); }
        finally { Directory.Delete(sandbox,true); }
    }
    static void Run(string[] args)
    {
        pkg=new Package();
        Assert(Edition.All.Length==76 && Edition.All.Select(e=>e.Story+e.UI).Distinct().Count()==76,
            "Unique edition pairs");
        Assert(Edition.All.All(e=>Edition.Match(e.Story,e.UI)==e && Edition.KnownFile(Package.UI,e.UI) &&
            Edition.KnownFile(Package.Story,e.Story) && Edition.Explain(pkg,e.Story,e.UI).Contains("60")),
            "All 76 archived pairs recognized for installation and recovery");
        var valid=new HashSet<string>(Edition.All.Select(e=>e.Story+e.UI));
        Assert(Edition.All.All(x=>Edition.All.All(y=>valid.Contains(x.Story+y.UI)==(Edition.Match(x.Story,y.UI)!=null))),
            "No cross-release false matches in 5776 lookups");
        Fails(()=>Edition.Explain(pkg,Edition.All[0].Story,new string('e',64)),"Identify unknown UI file","ui.uk.json — невідома");
        Fails(()=>Edition.Explain(pkg,new string('d',64),Edition.All[0].UI),"Identify unknown story file","story.uk.json — невідома");
        string steam=Path.Combine(sandbox,"Steam");
        string lib=Path.Combine(sandbox,"Бібліотека");
        string apps=Path.Combine(lib,"steamapps");
        root=Path.Combine(apps,"common","Перевірка гри");
        local=Path.Combine(sandbox,"Користувач");
        Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),"\"path\" \""+lib.Replace(@"\",@"\\")+"\"");
        File.WriteAllText(Path.Combine(apps,"appmanifest_2442460.acf"),"\"installdir\"  \"Перевірка гри\"");
        Fails(()=>Get(),"Missing exe","Citizen Sleeper 2.exe");
        string exe=Paths.Game+".exe";
        byte[] bin=new byte[256]; bin[0]=77;bin[1]=90;bin[60]=96;bin[96]=80;bin[97]=69;bin[100]=76;bin[101]=1;
        Write(exe,bin);
        Assert(Paths.CleanInput("  \""+root+"\"  ")==root && Paths.CleanInput(null)=="",
            "Quoted manual input and null handling");
        Assert(Paths.Search(new[]{" \""+steam+"\" "},new string[0],new string[0]).Libraries.Contains(steam),
            "Quoted Steam path reaches library discovery");
        var none=new string[0];
        string disk=Path.Combine(sandbox,"LocalDrive");
        string[] drives=new[]{disk}, clients=new[]{steam};
        string[] manual=new[]{root};
        Assert(Paths.Search(clients,none,none).Matches.Count==0,"Ignore a stray EXE without game data");
        Directory.CreateDirectory(P(Paths.Game+"_Data"));
        Assert(Paths.Search(clients,none,none).Single==root,"Unicode Steam library and custom manifest");
        Assert(Paths.Search(none,manual,none).Single==root,"Direct registered install location");
        string def=Path.Combine(disk,"SteamLibrary","steamapps","common",Paths.DefaultFolder);
        Directory.CreateDirectory(Path.Combine(def,Paths.Game+"_Data"));
        File.WriteAllBytes(Path.Combine(def,exe),bin);
        Assert(Paths.Search(none,none,drives).Single==def,"Standard secondary drive layout without registry or VDF");
        string acf=Path.Combine(disk,"SteamLibrary","steamapps","appmanifest_2442460.acf");
        File.WriteAllText(acf,"\"installdir\"  \"Missing copy\"");
        Assert(Paths.Search(none,none,drives).Single==def,"Stale manifest does not hide standard directory");
        var both=Paths.Search(clients,none,drives);
        Assert(both.Single=="" && both.Matches.Count==2 && both.Matches.Contains(root) && both.Matches.Contains(def),
            "Ambiguous matches offered for explicit selection");
        Assert(Paths.Search(clients,new[]{root,root+Path.DirectorySeparatorChar},none).Matches.Count==1,"Duplicate paths merged");
        string vdf=Path.Combine(steam,"steamapps","libraryfolders.vdf");
        Directory.CreateDirectory(Path.Combine(steam,"config"));
        string cfg=Path.Combine(steam,"config","libraryfolders.vdf");
        File.Move(vdf,cfg);
        Assert(Paths.Search(clients,none,none).Single==root,"Alternative config metadata");
        File.WriteAllText(cfg,"\"libraryfolders\"\n{\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\""+lib.Replace(@"\",@"\\")+"\"\n\t}\n}");
        Assert(Paths.Search(clients,none,none).Single==root,"Nested modern VDF");
        File.WriteAllText(cfg,"\"1\" \""+lib.Replace(@"\",@"\\")+"\"");
        Assert(Paths.Search(clients,none,none).Single==root,"Legacy numeric VDF");
        File.WriteAllText(cfg,"\"path\" \"\\\\\\\\example.invalid\\\\share\"\r\n\"path\" \"relative/path\"");
        var miss=Paths.Search(clients,none,none);
        Assert(miss.Matches.Count==0 && miss.Libraries.Count==1 && miss.Status.Contains("не знайдено"),"No auto-selection of remote or relative paths");
        string before=File.ReadAllText(acf);
        Assert(Paths.Search(new[]{steam,Path.Combine(sandbox,"missing")},none,drives).Single==def &&
            File.ReadAllText(acf)==before && !Directory.Exists(local),"Fallback after invalid metadata is read-only");
        File.Delete(acf);
        Directory.Delete(disk,true);
        Fails(()=>Get(),"Refuse 32-bit PE","Windows x64");
        bin[100]=100;bin[101]=134;Write(exe,bin);
        foreach(string f in new[]{"UnityEngine","UnityEngine.CoreModule","UnityEngine.UIModule","UnityEngine.UI","Unity.TextMeshPro","UnityEngine.TextRenderingModule","Newtonsoft.Json"})
            Write(Paths.Managed+f+".dll",bin);
        foreach(string f in new[]{"Assembly-CSharp.dll","Assembly-CSharp-firstpass.dll","Ink-Libraries.dll"})
            Write(Paths.Managed+f,File.ReadAllBytes(Path.Combine(args[0],f)));
        string shared=Paths.Game+"_Data/sharedassets0.assets";
        Write(shared,bin);
        Fails(()=>Get(),"Refuse changed resources","sharedassets0");
        File.Copy(args[1],P(shared),true);
        Fails(()=>Paths.Inside(root,"../x"),"No directory traversal","межами");
        Write("winhttp.dll",bin);
        Fails(()=>Get(),"Unknown proxy","BepInEx");
        Assert(!Directory.Exists(local) && File.ReadAllBytes(P("winhttp.dll")).SequenceEqual(bin),"Preflight did not write");
        File.Delete(P("winhttp.dll"));
        Write("version.dll",bin);
        Fails(()=>Get(),"Other loader","version.dll"); File.Delete(P("version.dll"));
        Plan first=Get();
        Assert(first.Count==pkg.Files.Count && first.Fingerprint==Get().Fingerprint,"Clean install and stable preview");
        Write(Package.Plugin,bin);
        Fails(()=>first.Apply(),"Change after preview","змінився");
        File.Delete(P(Package.Plugin));
        // Introduce a blocking directory after staging to exercise failure after several writes.
        Plan tx=Get();
        Directory.CreateDirectory(P("winhttp.dll"));
        Fails(()=>tx.Apply(),"Conflict during backup","Замість файла");
        Directory.Delete(P("winhttp.dll"));
        Plan interrupted=Get();
        // A simulated power loss: a valid journal and a strict subset of new files.
        Directory.CreateDirectory(interrupted.DirectoryName);
        string[] changes=interrupted.Before.Keys.Select(k=>"change\t"+k+"\t-\t"+pkg.Hashes[k]+"\tfixture").ToArray();
        File.WriteAllLines(Path.Combine(interrupted.DirectoryName,"pending.tsv"),changes);
        Write(Package.Plugin,pkg.Files[Package.Plugin]);
        Write("winhttp.dll",pkg.Files["winhttp.dll"]);
        Plan rescue=Get();
        Assert(rescue.Action==Mode.Recover,"Interrupted transaction detected");
        rescue.Apply();
        Assert(!pkg.Files.Keys.Any(k=>File.Exists(P(k))),"Rollback restored missing files");
        Plan badInstall=Get();
        byte[] actual=pkg.Files[Package.Plugin];
        pkg.Files[Package.Plugin]=bin;
        Fails(()=>badInstall.Apply(),"Corrupt last payload after staging triggers automatic rollback","відновлено");
        pkg.Files[Package.Plugin]=actual;
        Assert(!pkg.Files.Keys.Any(k=>File.Exists(P(k))) && File.Exists(Path.Combine(badInstall.DirectoryName,"restored.tsv")),
               "Automatic rollback completed and journal finalized");
        Plan clean=Get(); clean.Apply();
        CheckPackage();
        Assert(Get().Count==0,"Idempotent");
        Write(Package.UI,bin);
        Fails(()=>Get(),"Protect local edits","правки");
        Fails(()=>Get(Mode.Remove),"Do not delete edited files","змінився");
        Write(Package.UI,pkg.Files[Package.UI]);
        string outsider="BepInEx/plugins/another/other.dll";
        Write(outsider,pkg.Files[Package.Plugin]);
        Fails(()=>Get(),"Detect renamed duplicate","копію");
        Write(outsider,bin);
        Fails(()=>Get(Mode.Full),"Protect other mod on full removal","інші файли");
        Write("BepInEx/config/BepInEx.cfg",bin);
        Write("BepInEx/LogOutput.log",bin);
        Write("BepInEx/cache/chainloader_typeloader.dat",bin);
        var remove=Get(Mode.Remove);
        Assert(remove.PreviewText.Contains(Plan.DisplayFolder(root,false)) && !remove.PreviewText.Contains("winhttp.dll"),
            "Translation-only removal displays its own plugin folder");
        Assert(remove.Count==3,"Remove mod only");
        Write(shared,bin);
        Get(Mode.Remove).Apply();
        Assert(File.Exists(P("winhttp.dll")) && !File.Exists(P(Package.Plugin)) &&
            File.ReadAllBytes(P(outsider)).SequenceEqual(bin),"Removal after game update + other mod preserved");
        File.Copy(args[1],P(shared),true);
        File.Delete(P(outsider));
        Directory.Delete(Path.GetDirectoryName(P(outsider))); // remove only the foreign test fixture
        Get().Apply();
        CheckPackage();
        Get(Mode.Full).Apply();
        Assert(!pkg.Files.Keys.Any(k=>File.Exists(P(k))) && File.Exists(P("BepInEx/config/BepInEx.cfg")),"Full removal retains config");
        Get().Apply();
        CheckPackage();
        TestCleanup(bin);
        Get(Mode.Full).Apply();
        FillZip(args[2]);
        string loader="BepInEx/core/BepInEx.dll";
        string h=Package.Digest(P(loader));
        var useOld=Get();
        Assert(useOld.Count==3 && useOld.Summary.Contains("5.4.23.5"),"Reuse 5.4.23.5");
        useOld.Apply();
        Fails(()=>Get(Mode.Full),"Never remove an existing loader","не додавав");
        Fails(()=>Clean(),"Opt-in cannot remove a pre-existing loader","не додавав");
        Get(Mode.Remove).Apply();
        Assert(h==Package.Digest(P(loader)),"Existing loader byte-identical");
        Write(Package.Plugin,bin);
        Fails(()=>Get(),"Unknown plugin at expected path","інша версія");
        byte[] legacy=args.Length>4?File.ReadAllBytes(args[4]):Encoding.ASCII.GetBytes("MZ UkrainianPlugin local.cs2.ukrainian.prototype%Citizen Sleeper 2 Ukrainian prototype\u00050.5.3\0\0");
        if (args.Length>10)
        {
            // Real archived builds. The game directory remains a temporary test fixture.
            byte[] old052=File.ReadAllBytes(args[7]);
            foreach (int i in new[]{8,9,10})
            {
                byte[] earlier=i==8 ? old052 : legacy;
                byte[] sourceStory=File.ReadAllBytes(Path.Combine(args[i],"story.uk.json"));
                byte[] sourceUI=File.ReadAllBytes(Path.Combine(args[i],"ui.uk.json"));
                string edition=new[]{"Гекспорт 2d","Far Spindle 6a","Far Spindle 42"}[i-8];
                Write(Package.Plugin,earlier);
                Write(Package.Story,sourceStory);
                Write(Package.UI,sourceUI);
                if (i==9)
                {
                    Write(Package.UI,File.ReadAllBytes(Path.Combine(args[10],"ui.uk.json")));
                    Fails(()=>Get(),"Protect mismatched genuine versions on disk","різних випусків");
                    Assert(File.ReadAllBytes(P(Package.Story)).SequenceEqual(sourceStory) &&
                        File.ReadAllBytes(P(Package.UI)).SequenceEqual(File.ReadAllBytes(Path.Combine(args[10],"ui.uk.json"))),
                        "Conflicting pair intact");
                    Write(Package.UI,sourceUI);
                }
                Plan old=Get();
                Assert(old.Summary.Contains(edition) && old.Count==3 && old.Summary.Contains(i==8 ? "0.5.2" : "0.5.3"),
                    "Recognized archived pair and plugin "+edition);
                if (i==10)
                {
                    // Simulated crash after both texts were replaced, before the DLL change.
                    foreach(string key in old.Before.Keys) Write(Path.Combine(old.DirectoryName,"before",key),File.ReadAllBytes(P(key)));
                    File.WriteAllLines(Path.Combine(old.DirectoryName,"pending.tsv"),
                        old.Before.Keys.Select(k=>"change\t"+k+"\t"+old.Before[k]+"\t"+old.After[k]+"\tfixture").ToArray());
                    Write(Package.Story,pkg.Files[Package.Story]);
                    Write(Package.UI,pkg.Files[Package.UI]);
                    var undo=Get();
                    Assert(undo.Action==Mode.Recover,"Recover interrupted archive upgrade");
                    undo.Apply();
                    Assert(File.ReadAllBytes(P(Package.Story)).SequenceEqual(sourceStory) &&
                        File.ReadAllBytes(P(Package.UI)).SequenceEqual(sourceUI),"Both earlier texts restored");
                    old=Get();
                }
                old.Apply();
                Assert(File.ReadAllBytes(Path.Combine(old.DirectoryName,"before",Package.Plugin)).SequenceEqual(earlier) &&
                    File.ReadAllBytes(Path.Combine(old.DirectoryName,"before",Package.Story)).SequenceEqual(sourceStory) &&
                    File.ReadAllBytes(Path.Combine(old.DirectoryName,"before",Package.UI)).SequenceEqual(sourceUI),
                    "All three originals backed up "+edition);
                Assert(Package.Digest(P(Package.Story))==pkg.Hashes[Package.Story] && Package.Digest(P(Package.UI))==pkg.Hashes[Package.UI]
                    && Package.Digest(P(Package.Plugin))==pkg.Hashes[Package.Plugin] && h==Package.Digest(P(loader)),
                    "Installed revision 60, original loader unchanged "+edition);
                Get(Mode.Remove).Apply();
            }
        }
        Write(Package.Plugin,legacy);
        if(args.Length>5)
        {
            Write(Package.Story,File.ReadAllBytes(Path.Combine(args[5],"story.uk.json")));
            Write(Package.UI,File.ReadAllBytes(Path.Combine(args[5],"ui.uk.json")));
        }
        var upgrade=Get();
        Assert(upgrade.Count==3 && upgrade.Summary.Contains("0.5.3"),"Legacy upgrade preview");
        if(args.Length>5)
        {
            byte[] oldStory=File.ReadAllBytes(P(Package.Story));
            pkg.Files[Package.Plugin]=bin;
            Fails(()=>upgrade.Apply(),"Rollback in-place upgrade after new texts were written","відновлено");
            Assert(oldStory.SequenceEqual(File.ReadAllBytes(P(Package.Story))) &&
                legacy.SequenceEqual(File.ReadAllBytes(P(Package.Plugin))),"Old translation and old plugin restored");
            pkg.Files[Package.Plugin]=actual;
            upgrade=Get();
        }
        upgrade.Apply();
        Assert(File.ReadAllBytes(Path.Combine(upgrade.DirectoryName,"before",Package.Plugin)).SequenceEqual(legacy) &&
            pkg.Hashes[Package.Plugin]==Package.Digest(P(Package.Plugin)),"Upgrade + exact previous DLL backup");
        Get(Mode.Remove).Apply();
        if(args.Length>6)
        {
            byte[] previousPlugin=File.ReadAllBytes(args[6]);
            Write(Package.Plugin,previousPlugin);
            Write(Package.Story,pkg.Files[Package.Story]);
            Write(Package.UI,pkg.Files[Package.UI]);
            var update=Get();
            Assert(update.Count==1 && update.Summary.Contains("0.6.0") && update.Summary.Contains("0.6.1"),
                "Beta 2 upgrade changes only the exact previous DLL");
            update.Apply();
            Assert(File.ReadAllBytes(Path.Combine(update.DirectoryName,"before",Package.Plugin)).SequenceEqual(previousPlugin) &&
                Get().Count==0, "Beta 2 plugin backed up and new receipt readable");
            Get(Mode.Remove).Apply();
            Assert(!File.Exists(P(Package.Plugin)) && File.Exists(P(Package.Story)) && File.Exists(P(Package.UI)),
                "Original manual texts retained after upgrade removal");
            File.Delete(P(Package.Story));
            File.Delete(P(Package.UI));
        }
        FillZip(args[3]);
        var useNew=Get();
        Assert(useNew.Count==3 && useNew.Summary.Contains("5.4.23.6"),"Reuse existing 5.4.23.6");
        useNew.Apply();
        Get(Mode.Remove).Apply();
        Write("doorstop_config.ini",bin);
        Fails(()=>Get(),"Reject modified loader configuration","BepInEx");
        Assert(Package.Digest(P(shared))==Package.Digest(args[1]) && File.ReadAllBytes(P(exe)).SequenceEqual(bin),"No game file changes");
        var wrong=Path.Combine(Get(Mode.Remove).History,"0999999999999999999");
        Directory.CreateDirectory(wrong);
        File.WriteAllText(Path.Combine(wrong,"pending.tsv"),"change\t../escape\t-\tfoo\ttest");
        Fails(()=>Get(Mode.Remove),"Tampered recovery path","Пошкоджений");
        Console.WriteLine("ALL TESTS PASSED");
    }
}
