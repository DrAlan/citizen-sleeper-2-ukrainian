using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CS2Ukrainian
{
    internal static class TranslationData
    {
        internal static JObject Load(string directory, bool story)
        {
            string file = Path.Combine(directory, story ? "story.uk.json" : "ui.uk.json");
            using (FileStream stream = File.OpenRead(file))
            {
                Check(stream.Length > 0 && stream.Length <= 16 * 1024 * 1024, "Invalid file length: " + file);
                using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false, true), false))
                {
                    JObject data = JObject.Parse(reader.ReadToEnd().TrimStart(new char[] { '\uFEFF' }));
                    Check((int)data["format"] == 1 && (string)data["locale"] == "uk", "Unsupported patch: " + file);
                    RequireEntries(data, "patches", story ? 9577 : 5276);
                    if (story)
                        Check((string)data["englishStorySha256"] == "87e7d8e6fbd7560e9da8043993e964f37e464f15b2126b811ae2091f8a94044c",
                              "Unsupported English story");
                    else
                    {
                        RequireEntries(data, "journal", 180);
                        RequireEntries(data, "displayLabels", 109);
                    }
                    return data;
                }
            }
        }

        private static void RequireEntries(JObject data, string field, int count)
        {
            JArray entries = data[field] as JArray;
            Check(entries != null && entries.Count == count, "Incomplete patch: " + field);
            foreach (JToken entry in entries)
                Check(entry["translation"] != null && entry["translation"].Type == JTokenType.String &&
                      !String.IsNullOrWhiteSpace((string)entry["translation"]), "Invalid text in " + field);
        }

        internal static string BuildStory(JObject story, string englishJson)
        {
            Check(Hash(englishJson) == (string)story["englishStorySha256"], "Wrong English story");
            JObject root = JObject.Parse(englishJson);
            Check((int)root["inkVersion"] == 19, "Unexpected Ink version");
            JArray patches = (JArray)story["patches"];
            Check(patches != null, "External story patch array missing");
            HashSet<string> seen = new HashSet<string>();
            foreach (JToken patch in patches)
            {
                JArray path = (JArray)patch["path"];
                Check(path != null && path.Count > 0, "Empty story path");
                Check(seen.Add(path.ToString(Formatting.None)), "Duplicate story path");
                JToken item = root;
                foreach (JToken segment in path)
                {
                    Check(item != null, "Missing story path");
                    if (segment.Type == JTokenType.Integer)
                        item = item[(int)segment];
                    else
                    {
                        Check(segment.Type == JTokenType.String, "Invalid path segment");
                        item = item[(string)segment];
                    }
                }
                JValue value = item as JValue;
                Check(value != null && value.Type == JTokenType.String, "Story path is not a string");
                string source = (string)value;
                Check(source.StartsWith("^", StringComparison.Ordinal), "Story path is a control node, not text");
                Check(Hash(source.Substring(1)) == (string)patch["sourceSha256"], "Story text changed at " + path);
                string translated = (string)patch["translation"];
                Check(!String.IsNullOrEmpty(translated) && !translated.StartsWith("^", StringComparison.Ordinal), "Invalid Ink patch text");
                value.Value = "^" + translated;
            }
            return root.ToString(Formatting.None);
        }

        internal static string Hash(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
