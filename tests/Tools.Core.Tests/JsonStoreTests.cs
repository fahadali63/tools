using Tools.Core.Storage;
using Xunit;

namespace Tools.Core.Tests;

public class JsonStoreTests
{
    [Fact]
    public void Round_trips_and_missing_file_gives_the_default()
    {
        var dir = Directory.CreateTempSubdirectory("tools-store").FullName;
        try
        {
            var store = new UserDataStore(dir);
            Assert.Equal(2, store.Settings.Load().MaxParallelJobs);
            var settings = store.Settings.Load();
            settings.MaxParallelJobs = 4;
            store.Settings.Save(settings);
            Assert.Equal(4, new UserDataStore(dir).Settings.Load().MaxParallelJobs);
            Assert.False(File.Exists(store.Settings.Path + ".tmp"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_broken_file_is_kept_aside_and_the_default_is_used()
    {
        var dir = Directory.CreateTempSubdirectory("tools-store").FullName;
        try
        {
            var store = new UserDataStore(dir);
            File.WriteAllText(store.Settings.Path, "{ not json");
            Assert.Equal(2, store.Settings.Load().MaxParallelJobs);
            Assert.True(File.Exists(store.Settings.Path + ".broken"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void History_keeps_the_newest_entries_only()
    {
        var history = new History();
        for (var i = 0; i < History.MaxEntries + 10; i++)
            history.Add(new HistoryEntry { Source = i.ToString() });
        Assert.Equal(History.MaxEntries, history.Entries.Count);
        Assert.Equal((History.MaxEntries + 9).ToString(), history.Entries[0].Source);
    }
}
