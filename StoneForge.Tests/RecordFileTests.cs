using System.Collections.Generic;
using System.IO;
using System.Linq;
using StoneForge;
using Xunit;

public class RecordFileTests
{
    private static string Folder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "sf-records-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public void Written_whole_with_the_last_one_kept()
    {
        string folder = Folder(), path = Path.Combine(folder, "mod_buffs.json");
        try
        {
            RecordFile.Write(path, new Dictionary<string, int> { ["a"] = 1 });
            RecordFile.Write(path, new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 });
            Assert.Equal(2, RecordFile.Read<Dictionary<string, int>>(path).Count);
            Assert.Contains("\"a\"", File.ReadAllText(path + ".bak"));
            Assert.False(File.Exists(path + ".new"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void An_unreadable_one_is_kept_aside_and_its_backup_used()
    {
        string folder = Folder(), path = Path.Combine(folder, "mod_items.json");
        try
        {
            RecordFile.Write(path, new Dictionary<string, int> { ["a"] = 1 });
            RecordFile.Write(path, new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 });
            File.WriteAllText(path, "{ broken");
            var read = RecordFile.Read<Dictionary<string, int>>(path);
            Assert.Equal(new[] { "a" }, read.Keys);
            Assert.Single(Directory.GetFiles(folder, "mod_items.json.unreadable-*"));
            RecordFile.Write(path, read);
            Assert.Contains("\"a\"", File.ReadAllText(path + ".bak"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Neither_readable_starts_empty()
    {
        string folder = Folder(), path = Path.Combine(folder, "mod_units.json");
        try
        {
            File.WriteAllText(path, "nope");
            File.WriteAllText(path + ".bak", "nope");
            Assert.Empty(RecordFile.Read<List<string>>(path));
        }
        finally { Directory.Delete(folder, true); }
    }
}
