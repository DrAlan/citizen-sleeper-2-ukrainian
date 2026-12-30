using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SetupUA
{
    internal sealed partial class Plan
    {
        string last, pending;
        internal Plan(Package package, string path, Mode mode, string local)
            : this(package,path,mode,local,false) {}
        internal Plan(Package package, string path, Mode mode, string local, bool clean)
        {
            Check(!clean || mode==Mode.Full,"Очищення доступне лише разом із видаленням BepInEx.");
            eraseLocal=clean;
            pkg=package;
            Root=Paths.Full(path);
            History=Paths.Inside(Paths.Full(local),"CS2Ukrainian/"+Package.Hash(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())).Substring(0,24));
            Check(!History.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
                !Root.StartsWith(History+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
                "Папки гри й резервних копій мають бути окремими.");
            Paths.Closed();
            Paths.Verify(Root,false);
            long tick=DateTime.UtcNow.Ticks;
            if (Directory.Exists(History))
            foreach (string d in Directory.GetDirectories(History).OrderBy(n=>n,StringComparer.Ordinal))
            {
                string id=Path.GetFileName(d);
                if (!Regex.IsMatch(id,@"^[0-9]{19}$")) continue;
                tick=Math.Max(tick,checked(Int64.Parse(id)+1));
                if (File.Exists(Paths.Inside(d,"done.tsv"))) last=d;
                if (File.Exists(Paths.Inside(d,"pending.tsv")))
                {
                    Check(pending==null,"Кілька незавершених операцій. Перевірте "+History);
                    pending=d;
                }
            }
            DirectoryName=Paths.Inside(History,tick.ToString("D19"));
            if (pending!=null)
            {
                DirectoryName=pending;
                Action=Mode.Recover;
                ReadPending();
                Summary="Попередню операцію перервано. Відновити файли з резервної копії? Після відновлення повторіть потрібну дію.";
                return;
            }
            Check(mode!=Mode.Recover, "Відновлення вже завершено. Повторіть перевірку.");
            Action=mode;
            if (last!=null)
            foreach (string row in File.ReadAllLines(Paths.Inside(last,"done.tsv")))
            {
                string[] c=row.Split(new char[] { '\t' }, StringSplitOptions.None);
                if(c[0]!="own") continue;
                Check(c.Length==3 && pkg.Hashes.ContainsKey(c[1]), "Невідомий запис у журналі встановлення.");
                if(c[2]==pkg.Hashes[c[1]]) owned.Add(c[1]);
            }
            if (mode==Mode.Install) { Paths.Verify(Root,true); Install(); }
            else Remove(mode==Mode.Full);
        }
        bool PreviousCleanRemoval()
        {
            return last!=null && File.ReadLines(Paths.Inside(last,"done.tsv")).FirstOrDefault()=="operation\tFull";
        }
        IEnumerable<string> Rows()
        {
            yield return "operation\t"+Action;
            foreach (var k in Before.Keys)
                yield return "change\t"+k+"\t"+Before[k]+"\t"+After[k]+"\t"+
                    (LocalFiles.Contains(k)?LocalTag:ModFile(k)?"CS2UA-0.60.0-beta.7":"BepInEx-5.4.23.6+notices");
            foreach (var k in owned.OrderBy(x=>x,StringComparer.Ordinal)) yield return "own\t"+k+"\t"+pkg.Hashes[k];
        }
        string Backup(string key) { return Paths.Inside(DirectoryName,"before/"+key); }
        string Log(string name) { return Paths.Inside(DirectoryName,name+".tsv"); }
        void ReadPending()
        {
            string[] lines=File.ReadAllLines(Log("pending"));
            foreach (string row in lines)
            {
                var c=row.Split(new char[] { '\t' }, StringSplitOptions.None);
                if(c[0]!="change") continue;
                Check(c.Length==5 && (pkg.Files.ContainsKey(c[1]) || LocalFiles.Contains(c[1])),
                    "Пошкоджений журнал відновлення.");
                string k=c[1], old=c[2], next=c[3];
                bool generated=LocalFiles.Contains(k);
                if(generated)
                {
                    Check(lines[0]=="operation\tFull" && c[4]==LocalTag && next=="-" &&
                        Regex.IsMatch(old,"^[a-f0-9]{64}$") && new FileInfo(Backup(k)).Length<=LocalLimit,
                        "Невідомий запис про очищення.");
                }
                else Check((old=="-" || Regex.IsMatch(old,"^[a-f0-9]{64}$")) && old!=next &&
                    (next==pkg.Hashes[k] || (next=="-" && old==pkg.Hashes[k])) &&
                    (ModFile(k) || old=="-" || old==pkg.Hashes[k]), "Не вдалося підтвердити журнал відновлення.");
                Before.Add(k,old);
                After.Add(k,next);
                if (old!="-")
                {
                    Check(Package.Digest(Backup(k))==old,"Пошкоджено резервну копію. "+k);
                    Check(generated || old==pkg.Hashes[k] || (k==Package.Plugin && (old==Previous060 || LegacyVersion(Backup(k))!=null)) ||
                        Edition.KnownFile(k,old),
                        "Невідома версія резервної копії.");
                }
                string current=Package.Digest(At(k));
                Check(current==old || current==next,"Після переривання файл змінився. "+k);
            }
            Check(Count>0, "Порожній журнал відновлення.");
            if (Before.ContainsKey("winhttp.dll") && Before["winhttp.dll"]=="-") ScanMods(true);
        }
        static void WriteNew(string path,byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Paths.Guard(path)));
            using (var f=new FileStream(Paths.Guard(path),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { f.Write(data,0,data.Length); f.Flush(true); }
        }
        void Put(string key,string expected,string final,byte[] data)
        {
            string path=At(key);
            Check(Package.Digest(path)==expected,"Файл змінився під час операції. "+key);
            if(final=="-") File.Delete(path);
            else
            {
                string temp=path+"."+Guid.NewGuid().ToString("N").Substring(0,12)+".tmp";
                try
                {
                    WriteNew(temp,data);
                    Check(Package.Digest(temp)==final && Package.Digest(At(key))==expected,"Перевірка перед записом не пройшла. "+key);
                    if(expected=="-") File.Move(temp,path);
                    else File.Replace(temp,path,null);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            Check(Package.Digest(At(key))==final,"Помилка перевірки після запису. "+key);
        }
        void Rollback()
        {
            foreach (string key in Before.Keys.Reverse())
            {
                string hash=Package.Digest(At(key));
                if(hash==Before[key]) continue;
                Check(hash==After[key],"Знайдено сторонні зміни. "+key);
                byte[] data=Before[key]=="-" ? null : File.ReadAllBytes(Backup(key));
                Put(key,hash,Before[key],data);
            }
            File.Move(Log("pending"),Log("restored"));
        }
        internal void Apply()
        {
            Paths.Closed();
            if(Count==0) return;
            if(Action==Mode.Recover) { Rollback(); return; }
            if(LeftoversOnly) CheckLeftovers();
            else if(Action==Mode.Full) ScanMods(true);
            foreach (string k in Before.Keys)
            {
                string path=At(k);
                Check(Package.Digest(path)==Before[k],"Файл змінився. Повторіть перевірку. "+k);
                if (Before[k]=="-") continue;
                WriteNew(Backup(k),File.ReadAllBytes(path));
                Check(Package.Digest(Backup(k))==Before[k],"Не вдалося перевірити резервну копію.");
            }
            WriteNew(Log("new"),Encoding.UTF8.GetBytes(String.Join("\r\n",Rows())+"\r\n"));
            File.Move(Log("new"),Log("pending"));
            try
            {
                foreach(string k in Before.Keys)
                {
                    Paths.Closed();
                    Put(k,Before[k],After[k],After[k]=="-"?null:pkg.Files[k]);
                }
                foreach (string k in After.Keys) Check(Package.Digest(At(k))==After[k],"Кінцева перевірка не пройшла. "+k);
                File.Move(Log("pending"),Log("done"));
            }
            catch (Exception failure)
            {
                try { Rollback(); }
                catch (Exception rollback)
                {
                    throw new IOException(failure.Message+" Не вдалося відновити всі файли. Закрийте гру й повторіть запуск установника. "+rollback.Message+" "+DirectoryName);
                }
                throw new IOException(failure.Message+" Попередній стан файлів відновлено.");
            }
            if(Action==Mode.Full || Action==Mode.Remove) FinishRemoval();
        }
    }
}
