using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.MobileProtocol;
using Typedown.Storage;

namespace Typedown.MobileProtocolTests;

/// <summary>
/// Two PCs, or two installs, sending to phones through one storage account (the user, 2026-12-04): each suggests a
/// folder of its own, and two inboxes side by side in one account neither see nor clean up each other's files.
/// </summary>
[TestClass]
public sealed class InboxFolderTests
{
    /// <summary>A folder of a storage in memory, as a connection with a folder sees it.</summary>
    sealed class Under(MemoryStorage inner, string prefix) : StorageClient(new HttpClient(), new StorageConnection { Kind = StorageKind.S3, Url = "http://localhost/", Bucket = "b", Folder = prefix })
    {
        public override Task<IReadOnlyList<StorageEntry>> List(string folder, CancellationToken ct = default) => inner.List(prefix + folder, ct);
        public override Task<byte[]?> Get(string path, CancellationToken ct = default) => inner.Get(prefix + path, ct);
        public override Task Put(string path, byte[] data, CancellationToken ct = default) => inner.Put(prefix + path, data, ct);
        public override Task Delete(string path, CancellationToken ct = default) => inner.Delete(prefix + path, ct);
        public override Task DeleteFolder(string folder, CancellationToken ct = default) => inner.DeleteFolder(prefix + folder, ct);
        public override Task Move(string from, string to, CancellationToken ct = default) => inner.Move(prefix + from, prefix + to, ct);
        public override Task<bool> CreateFolder(string folder, CancellationToken ct = default) => Task.FromResult(false);
    }

    [TestMethod]
    public void EachPcAndInstallSuggestsAFolderOfItsOwn()
    {
        var folders = new[]
        {
            StorageInbox.DefaultFolder("Typeleaf", "DESKTOP-A"),
            StorageInbox.DefaultFolder("Typeleaf", "DESKTOP-B"),
            StorageInbox.DefaultFolder("Typeleaf", "DESKTOP-A", "exe"),
            StorageInbox.DefaultFolder("Typedown", "DESKTOP-A", "exe"),
        };
        CollectionAssert.AllItemsAreUnique(folders);
        Assert.AreEqual("Typeleaf Inbox/DESKTOP-A/", folders[0]);
        Assert.AreEqual("Typeleaf Inbox/DESKTOP-A (exe)/", folders[2]);
        // A name with what a path cannot hold is kept to safe characters; none at all is "PC".
        Assert.AreEqual("Typeleaf Inbox/a-b-c/", StorageInbox.DefaultFolder("Typeleaf", "a/b\\c"));
        Assert.AreEqual("Typeleaf Inbox/PC/", StorageInbox.DefaultFolder("Typeleaf", "  "));
        Assert.AreEqual("Typeleaf Inbox/张三的电脑/", StorageInbox.DefaultFolder("Typeleaf", "张三的电脑"));
    }

    [TestMethod]
    public async Task TwoInboxesSideBySideInOneAccountKeepToTheirOwnFolders()
    {
        var account = new MemoryStorage();
        var a = await StorageInbox.Create(new Under(account, StorageInbox.DefaultFolder("Typeleaf", "PC-A")), Ids.ToText(Ids.New()), account.Now);
        var b = await StorageInbox.Create(new Under(account, StorageInbox.DefaultFolder("Typeleaf", "PC-B")), Ids.ToText(Ids.New()), account.Now);
        Assert.AreEqual(a.Id, await StorageInbox.ReadId(a.Storage));
        Assert.AreEqual(b.Id, await StorageInbox.ReadId(b.Storage), "the second PC's setup leaves the first's inbox where it is");

        var objectA = Ids.ToText(Ids.New());
        var objectB = Ids.ToText(Ids.New());
        await a.Upload(objectA, [1, 2, 3], account.Now);
        await b.Upload(objectB, [4, 5, 6], account.Now);
        CollectionAssert.AreEqual(new[] { objectA }, (await a.ReadyObjects()).ToArray());
        CollectionAssert.AreEqual(new[] { objectB }, (await b.ReadyObjects()).ToArray());

        // One PC's clean-up, long after (everything of its own expired), leaves the other's files alone.
        await a.Cleanup([], account.Now + StorageInbox.Retention + TimeSpan.FromDays(1));
        CollectionAssert.AreEqual(new[] { objectB }, (await b.ReadyObjects()).ToArray());
        Assert.AreEqual(b.Id, await StorageInbox.ReadId(b.Storage));
    }
}
