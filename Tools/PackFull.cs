using System;
using System.IO;
using System.Text;
using System.Linq;
using System.IO.Compression;
using System.Collections.Generic;
using SetupUA;

// Build-time tool. It only writes the selected new ZIP. It never installs any files.
class PackFull
{
    static void Add(ZipArchive zip,string key,byte[] bytes)
    {
        var item=zip.CreateEntry(key,CompressionLevel.Optimal);
        using (Stream stream=item.Open()) stream.Write(bytes,0,bytes.Length);
    }
    static void Main(string[] args)
    {
        if (args.Length != 3)
            throw new ArgumentException("Expected the README path, output ZIP path and LICENSE.md path.");
        byte[] license = File.ReadAllBytes(args[2]);
        if (license.Length == 0) throw new InvalidDataException("Empty LICENSE.md");
        var package=new Package();
        var contents=new Dictionary<string,byte[]>();
        string doc=File.ReadAllText(args[0]).Replace("\r\n","\n").Replace("\n","\r\n");
        contents.Add("README-UA.txt",Encoding.UTF8.GetBytes("\uFEFF"+doc));
        contents.Add("LICENSE.md",license);
        foreach(string key in package.Files.Keys.OrderBy(n=>n,StringComparer.Ordinal))
            contents.Add("Game/"+key,package.Files[key]);
        var checks=new StringBuilder();
        using(var output=new FileStream(args[1],FileMode.CreateNew,FileAccess.Write))
        using(var zip=new ZipArchive(output,ZipArchiveMode.Create))
        {
            foreach(var pair in contents)
            {
                Add(zip,pair.Key,pair.Value);
                checks.Append(Package.Hash(pair.Value)+"  "+pair.Key+"\r\n");
            }
            Add(zip,"SHA256SUMS.txt",Encoding.ASCII.GetBytes(checks.ToString()));
        }
    }
}
