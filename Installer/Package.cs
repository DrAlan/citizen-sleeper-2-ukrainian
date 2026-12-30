using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace SetupUA
{
    internal sealed partial class Package
    {
        internal const string Mod = "BepInEx/plugins/CS2Ukrainian/";
        internal const string Plugin = Mod + "CS2Ukrainian.dll";
        internal const string Story = Mod + "translations/story.uk.json";
        internal const string UI = Mod + "translations/ui.uk.json";
        internal const string Notices = "BepInEx/CS2UA-notices/";
        internal const string LoaderHash = "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755";
        internal readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
        internal readonly Dictionary<string, string> Hashes = new Dictionary<string, string>();
        internal static string Hex(byte[] data) { return BitConverter.ToString(data).Replace("-", "").ToLowerInvariant(); }
        internal static string Hash(byte[] data) { using (var s = SHA256.Create()) return Hex(s.ComputeHash(data)); }
        internal static string Digest(string path)
        {
            if (Directory.Exists(path)) throw new IOException("Замість файла виявлено папку " + path);
            try
            {
                using (var f = File.OpenRead(path))
                using (var s = SHA256.Create()) return Hex(s.ComputeHash(f));
            }
            catch (FileNotFoundException) { return "-"; }
            catch (DirectoryNotFoundException) { return "-"; }
        }
        static byte[] Read(Stream stream)
        {
            using (stream)
            using (var buf = new MemoryStream()) { stream.CopyTo(buf); return buf.ToArray(); }
        }
        static byte[] Resource(string key)
        {
            return Read(Assembly.GetExecutingAssembly().GetManifestResourceStream(key));
        }
        internal static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        internal Package()
        {
            byte[] loader = Resource("Loader");
            Require(Hash(loader) == LoaderHash, "Пошкоджено архів BepInEx.");
            using (var zip = new ZipArchive(new MemoryStream(loader), ZipArchiveMode.Read))
                foreach (var file in zip.Entries)
                {
                    string key = file.FullName == "changelog.txt" ? Notices + "BepInEx-changelog.txt" : file.FullName;
                    Files.Add(key, Read(file.Open()));
                }
            Files.Add(Notices + "THIRD-PARTY.txt", Resource("Licenses"));
            Files.Add(Notices + "UnityDoorstop-4.6.0-source.zip", Resource("DoorstopSource"));
            Files.Add(Story, Resource("Story"));
            Files.Add(UI, Resource("UI"));
            Files.Add(Plugin, Resource("Plugin"));
            foreach (var pair in Files) Hashes.Add(pair.Key, Hash(pair.Value));
            Require(Hashes[Story] == "b414c507734b39eaea05b9d8cf093f4262062ef3af75e0c9c5e3de11c9342b54" &&
                    Hashes[UI] == "d492b02a72a2eae646db4d65a76372b2e505fc01fe8e8a7319746b1afb8715b9" &&
                    Hashes[Notices+"UnityDoorstop-4.6.0-source.zip"] == "95a3d62f5cb2fc792f1dfc61e6b09f78e685e0966401e6f9e6fa58540249e0ea" &&
                    Hashes[Plugin] == Encoding.ASCII.GetString(Resource("PluginSHA")).Trim(),
                    "Файли не збігаються з контрольними сумами цієї збірки.");
        }
    }
}
