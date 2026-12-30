using System;
using System.IO;
using Newtonsoft.Json.Linq;
using CS2Ukrainian;
class StoryTest
{
    static void Main(string[] args)
    {
        TranslationData.Load(args[0], false);
        JObject story = TranslationData.Load(args[0], true);
        string source = File.ReadAllText(args[1]);
        string localized = TranslationData.BuildStory(story, source);
        File.WriteAllText(args[2], localized);
        try { TranslationData.BuildStory(story, source + " "); throw new Exception("Wrong source accepted"); }
        catch (InvalidOperationException) {}
        story["patches"][1] = story["patches"][0].DeepClone();
        try { TranslationData.BuildStory(story, source); throw new Exception("Duplicate path accepted"); }
        catch (InvalidOperationException) {}
        Console.WriteLine("PASS English source guard and duplicate path guard");
    }
}
