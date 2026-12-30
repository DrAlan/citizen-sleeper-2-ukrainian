using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SetupUA
{
    internal enum Mode { Install, Remove, Full, Recover }

    internal sealed partial class Plan
    {
        internal readonly string Root, History;
        internal string Summary, DirectoryName;
        internal Mode Action;
        internal bool LeftoversOnly { get; private set; }
        internal string RemovalResult { get; private set; }
        readonly bool eraseLocal;
        static readonly string[] LocalFiles = {
            "BepInEx/config/BepInEx.cfg",
            "BepInEx/config/local.cs2.ukrainian.prototype.cfg",
            "BepInEx/cache/chainloader_typeloader.dat",
            "BepInEx/cache/harmony_interop_cache.dat",
            "BepInEx/LogOutput.log"
        };
        const string LocalTag="CS2UA-local-v1";
        const long LocalLimit=32L*1024*1024;
        internal int LocalCount { get { return Before.Keys.Count(k=>LocalFiles.Contains(k)); } }
        // Format paths for the Windows UI only. Never use a display string for
        // file operations, history lookup or the slash-separated journal keys.
        internal static string DisplayFolder(string gameRoot, bool full)
        {
            string root=gameRoot.TrimEnd('\\','/').Replace('/','\\');
            if(root.Length>=2 && root[1]==':')
                root=Char.ToUpperInvariant(root[0])+root.Substring(1);
            return root+(full ? @"\BepInEx" : @"\BepInEx\plugins\CS2Ukrainian");
        }
        static string RelativeList(IEnumerable<string> keys)
        {
            return String.Join("\r\n",keys.Select(k=>k.Substring("BepInEx/".Length).Replace('/','\\')));
        }
        string RemovalScope
        {
            get
            {
                string text="Папка BepInEx\r\n"+DisplayFolder(Root,true);
                string[] outside=Before.Keys.Where(k=>!k.Contains("/")).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
                if(outside.Length>0)
                    text+="\r\n\r\nОкремо установник видалить файли поруч із Citizen Sleeper 2.exe\r\n"+
                        String.Join(", ",outside);
                if(LocalCount>0)
                    text+="\r\n\r\nСлужбові файли в папці BepInEx ("+LocalCount+")\r\n"+
                        RelativeList(LocalFiles.Where(k=>Before.ContainsKey(k)));
                return text;
            }
        }
        internal string Confirmation
        {
            get
            {
                string question=LeftoversOnly ? "Прибрати залишки BepInEx?" :
                    "Видалити також BepInEx? Від нього можуть залежати інші моди.";
                return question+"\r\n\r\n"+RemovalScope+"\r\n\r\nПеред видаленням установник збереже резервні копії.";
            }
        }
        internal string PreviewText
        {
            get
            {
                if(Action==Mode.Full) return RemovalScope+"\r\n\r\n"+Summary;
                if(Action==Mode.Remove) return "Папка перекладу\r\n"+DisplayFolder(Root,false)+"\r\n\r\n"+Summary;
                return Summary+"\r\n"+Root;
            }
        }
        internal readonly Dictionary<string,string> Before = new Dictionary<string,string>();
        internal readonly Dictionary<string,string> After = new Dictionary<string,string>();
        readonly HashSet<string> owned = new HashSet<string>();
        readonly Package pkg;
        internal int Count { get { return Before.Count; } }
        internal string Fingerprint
        {
            get { return Root + "|" + last + "|" + pending + "|" + eraseLocal + "|" + Summary + "|" + String.Join(",", Rows()); }
        }
        string At(string key) { return Paths.Inside(Root, key); }
        static bool ModFile(string key) { return key.StartsWith(Package.Mod, StringComparison.Ordinal); }
        static void Check(bool ok, string message) { Package.Require(ok, message); }
        // Only the exact previously released beta.1 / beta.2 plugin is eligible.
        const string Previous060="7888bd896f1644ffe432ccbbc57cb350b732fe8ce79fa98529fd0650705a5f81";
        static string LegacyVersion(string path)
        {
            if (new FileInfo(path).Length > 1024*1024) return null;
            string data=Encoding.ASCII.GetString(File.ReadAllBytes(path));
            if (!data.StartsWith("MZ",StringComparison.Ordinal) || !data.Contains("UkrainianPlugin")) return null;
            // BepInPlugin attribute string lengths and GUID + title, followed by version.
            const string marker="local.cs2.ukrainian.prototype%Citizen Sleeper 2 Ukrainian prototype\u0005";
            foreach (string version in new[]{"0.5.3","0.5.2"})
                if (data.Contains(marker+version+"\0\0")) return version;
            return null;
        }
        void ScanMods(bool removingLoader)
        {
            foreach (string part in new[]{"plugins","patchers"})
                foreach (string file in Paths.Tree(At("BepInEx/"+part)))
                {
                    string key=file.Substring(Root.Length+1).Replace(Path.DirectorySeparatorChar,'/');
                    if (pkg.Files.Keys.Any(k=>ModFile(k) && Paths.IgnoreCase.Equals(k,key))) continue;
                    Check(!removingLoader, "У папці " + part + " є інші файли. Залиште BepInEx і видаліть тільки переклад.");
                    if (!file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)) continue;
                    Check(new FileInfo(file).Length < 64*1024*1024,"Не вдалося перевірити велику DLL. " + file);
                    Check(!Paths.IgnoreCase.Equals(Path.GetFileName(file),"CS2Ukrainian.dll") &&
                        !Encoding.ASCII.GetString(File.ReadAllBytes(file)).Contains("local.cs2.ukrainian.prototype"),
                        "Знайдено ще одну копію плагіна. Перемістіть її за межі папки гри. " + file);
                }
        }
        string Loader()
        {
            foreach (string f in new[]{"version.dll","dxgi.dll","dinput8.dll","winmm.dll","wininet.dll",
                     "MelonLoader","Mods","doorstop_libs","d3d11.dll","dsound.dll","xinput1_3.dll"})
                Check(!Directory.Exists(At(f)) && !File.Exists(At(f)), "Можливий конфлікт із завантажувачем. Знайдено " + f);
            bool old = true, current = true, any = Directory.Exists(At("BepInEx"));
            foreach (var pair in pkg.Legacy)
            {
                string hash = Package.Digest(At(pair.Key));
                any |= hash != "-";
                old &= pair.Value == hash;
                current &= pkg.Hashes[pair.Key] == hash;
            }
            if (!old && !current)
            {
                if (any && pkg.Legacy.Keys.All(k=>Package.Digest(At(k))=="-") &&
                    !Paths.Tree(At("BepInEx")).Any()) any = false;
                if (any && PreviousCleanRemoval() && pkg.Legacy.Keys.All(k=>Package.Digest(At(k))=="-") &&
                    Paths.Tree(At("BepInEx")).All(f=> Residual(f))) any=false;
                Check(!any,"Невідомий або неповний BepInEx. Перевірте winhttp.dll, doorstop_config.ini, .doorstop_version та BepInEx/core. Чужі файли не змінено.");
                return null;
            }
            foreach (string f in Paths.Tree(At("BepInEx/core")))
                if (f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    Check(pkg.Legacy.Keys.Any(k=>Paths.IgnoreCase.Equals(At(k),f)), "Невідома DLL у BepInEx/core. " + f);
            return old ? "5.4.23.5" : "5.4.23.6";
        }
        bool Residual(string file)
        {
            string key=file.Substring(Root.Length+1).Replace(Path.DirectorySeparatorChar,'/');
            return key=="BepInEx/LogOutput.log" || (key.StartsWith("BepInEx/cache/") &&
                (key.EndsWith(".dat",StringComparison.OrdinalIgnoreCase) || key.EndsWith(".cache",StringComparison.OrdinalIgnoreCase))) ||
                key=="BepInEx/config/BepInEx.cfg" || key=="BepInEx/config/local.cs2.ukrainian.prototype.cfg";
        }
        void Change(string key, string before, string after)
        {
            if (after==before) return;
            string path=At(key);
            if (before!="-") Check((File.GetAttributes(path)&FileAttributes.ReadOnly)==0, "Файл доступний лише для читання. "+key);
            Before.Add(key,before);
            After.Add(key,after);
            if (after=="-") owned.Remove(key);
            else owned.Add(key);
        }
        void Install()
        {
            string loader=Loader();
            ScanMods(false);
            string plugin=Package.Digest(At(Package.Plugin));
            string story=Package.Digest(At(Package.Story));
            string ui=Package.Digest(At(Package.UI));
            bool previous=plugin!="-" && plugin!=pkg.Hashes[Package.Plugin];
            string oldVersion=previous ? (plugin==Previous060 ? "0.6.0" : LegacyVersion(At(Package.Plugin))) : null;
            Check(!previous || oldVersion!=null,"У папці вже є інша версія CS2Ukrainian.dll. Автоматична заміна недоступна.");
            string texts=Edition.Explain(pkg,story,ui);
            foreach (string key in pkg.Files.Keys.OrderBy(k=>k=="winhttp.dll"?3:k==Package.Plugin?2:1))
            {
                if (!ModFile(key) && loader!=null) continue;
                string before = Package.Digest(At(key));
                if (ModFile(key))
                    Check(before==(key==Package.Plugin ? plugin : key==Package.Story ? story : ui),
                        "Файл змінився під час перевірки. Повторіть перевірку.");
                Check(ModFile(key) || before=="-", "Файл уже існує. "+key);
                Change(key,before,pkg.Hashes[key]);
            }
            Summary = texts + Environment.NewLine +
                (loader==null ? "Додати BepInEx 5.4.23.6, winhttp.dll і doorstop_config.ini." :
                    "Залишити BepInEx " + loader + " без змін.") +
                Environment.NewLine + (previous ? "Зберегти копію плагіна "+oldVersion+" й оновити його до 0.6.1." : plugin=="-" ?
                    "Додати плагін 0.6.1." : "Плагін 0.6.1 уже є.");
            if (ModKeys().Any(k=> !owned.Contains(k) && !Before.ContainsKey(k)))
                Summary += Environment.NewLine+"Установник збереже раніше встановлені однакові файли й під час видалення.";
            if (Count==0) Summary="Плагін 0.6.1 і тексти редакції 60 уже на місці. BepInEx "+loader+". Змін не потрібно.";
        }
        IEnumerable<string> ModKeys() { return pkg.Files.Keys.Where(ModFile); }
        // A leftover folder alone is never proof that Setup removed the loader.
        // Require the complete set of loader removal records from the same game path.
        bool RecordedLoaderRemoval()
        {
            if(!PreviousCleanRemoval() || owned.Count!=0) return false;
            var rows=new HashSet<string>(File.ReadAllLines(Paths.Inside(last,"done.tsv")));
            return pkg.Hashes.Where(p=>!ModFile(p.Key)).All(p=>
                rows.Contains("change\t"+p.Key+"\t"+p.Value+"\t-\tBepInEx-5.4.23.6+notices"));
        }
        void CheckLeftovers()
        {
            Check(RecordedLoaderRemoval() && pkg.Files.Keys.All(k=>Package.Digest(At(k))=="-"),
                "Не вдалося підтвердити попереднє видалення BepInEx. Файли залишено без змін.");
            ScanMods(true);
            Check(Loader()==null,"У папці знову є завантажувач. Перевірте встановлені моди.");
        }
        void AddLocalFiles()
        {
            foreach(string k in LocalFiles)
            {
                string path=At(k);
                string old=Package.Digest(path);
                if(old=="-") continue;
                Check(new FileInfo(path).Length<=LocalLimit,
                    "Файл завеликий для автоматичного очищення. Зніміть позначку й збережіть його. "+k);
                Change(k,old,"-");
            }
        }
        void Remove(bool full)
        {
            LeftoversOnly=full && !owned.Contains("winhttp.dll") && RecordedLoaderRemoval();
            if(LeftoversOnly) CheckLeftovers();
            else if (full)
            {
                Check(owned.Contains("winhttp.dll"),"Цей установник не додавав BepInEx. Виберіть видалення лише перекладу.");
                Check(Loader()=="5.4.23.6","Завантажувач змінився. Видаліть лише переклад.");
                ScanMods(true);
                foreach (string k in pkg.Files.Keys.Where(k=>!ModFile(k)))
                    Check(owned.Contains(k) && Package.Digest(At(k))==pkg.Hashes[k],"Змінено "+k+". Видаліть лише переклад.");
                foreach (string k in ModKeys())
                    Check(owned.Contains(k) || Package.Digest(At(k))=="-","Є сторонні файли перекладу. Залиште BepInEx.");
                foreach (string f in Paths.Tree(At("BepInEx")))
                    Check(Residual(f) || pkg.Files.Keys.Any(k=>Paths.IgnoreCase.Equals(At(k),f)),
                        "BepInEx може бути потрібен іншому моду. Залиште завантажувач. " + f);
            }
            foreach (string k in owned.OrderBy(k=>k=="winhttp.dll"?0:k==Package.Plugin?1:2).ToArray())
            {
                if (!full && !ModFile(k)) continue;
                string current=Package.Digest(At(k));
                if (current=="-") continue;
                Check(current==pkg.Hashes[k], "Файл змінився. Автоматичне видалення зупинено. "+k);
                Change(k,current,"-");
            }
            if(full && eraseLocal) AddLocalFiles();
            if(LeftoversOnly && Count==0)
            {
                Summary="Переклад і BepInEx вже видалено. "+
                    (LocalFiles.Any(k=>File.Exists(At(k))) ?
                    "Щоб прибрати залишки, позначте «Також видалити налаштування, кеш і журнал BepInEx» і повторіть перевірку." :
                    "Відомих файлів для очищення немає.");
                return;
            }
            if(Count==0) { Summary="Немає файлів перекладу, які додав цей установник."; return; }
            Summary=LeftoversOnly ? "Переклад і BepInEx вже видалено." :
                full ? "Видалити переклад і BepInEx, який додав установник." :
                "Видалити лише файли перекладу, які додав установник. BepInEx залишиться.";
            if(LocalCount>0)
                Summary+="\r\nЗберегти резервні копії й видалити перелічені службові файли.";
            else if(full && !eraseLocal) Summary+="\r\nНалаштування, кеш і журнал залишаться в папці BepInEx.";
            Summary+="\r\nПрибрати порожні папки мода. Збереження гри залишаться на місці.";
        }

        // After the file transaction is committed, try only known, empty folders.
        // Never enumerate and delete unknown children or recursively delete a tree.
        void FinishRemoval()
        {
            bool full=Action==Mode.Full;
            var dirs=new List<string>{"BepInEx/plugins/CS2Ukrainian/translations","BepInEx/plugins/CS2Ukrainian"};
            if(full) dirs.AddRange(new[]{"BepInEx/CS2UA-notices","BepInEx/core","BepInEx/patchers",
                "BepInEx/plugins","BepInEx/cache","BepInEx/config","BepInEx"});
            string report=LeftoversOnly ? "Залишки BepInEx прибрано." :
                full ? "Переклад і BepInEx видалено." : "Файли перекладу видалено. BepInEx залишено.";
            try
            {
                foreach(string dir in dirs)
                {
                    string path=At(dir);
                    if(Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length==0)
                        Directory.Delete(Paths.Guard(path),false);
                }
                if(full && Directory.Exists(At("BepInEx")))
                {
                    string[] kept=LocalFiles.Where(k=>File.Exists(At(k))).ToArray();
                    report+="\r\n"+DisplayFolder(Root,true);
                    report+=kept.Length>0 ? "\r\nЗбережено службові файли ("+kept.Length+")."+
                        (eraseLocal ? "" : " Очищення не вибрано.")+"\r\n"+RelativeList(kept) :
                        "\r\nПапка BepInEx містить інші файли або папки. Їх збережено.";
                }
                else if(full) report+="\r\nПапку BepInEx прибрано.\r\n"+DisplayFolder(Root,true);
            }
            catch(Exception ex)
            {
                // Files are already committed. Report a directory issue separately.
                report+="\r\nНе вдалося прибрати всі порожні папки. "+ex.Message;
            }
            RemovalResult=report+"\r\nЗбереження гри залишилися на місці.";
        }
    }
}
