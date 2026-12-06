using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Shared.Updates;
using Xunit;
using Fixture = AstralOath.Server.Tests.ReplayArchiveTests.Fixture;

namespace AstralOath.Server.Tests;

public sealed class ReplayBoundsTests
{
    // Hints are bounded lookups; verified reads establish trust independently.
    private static string Hint(ContentRelease release, string store)
    {
        var id = ReplayArchiveCheck.ReadHint(release);
        Assert.Equal(id, ReplayArchiveCheck.ReadHint(store, release.Version));
        return id;
    }

    [Fact]
    public void HintAllowsAnOsParentJunction()
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root); tree.CopyStore();
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey); using var http = new HttpClient();
        var release = new ContentUpdater(tree.Store, http, key, 1, 3).GetRelease(7, CancellationToken.None);
        Assert.Equal(Path.GetFullPath(tree.Store), release.StorageRoot);
        Assert.Equal(f.Id, Hint(release, tree.Store));
    }

    [Fact]
    public void VerifiedReadAllowsAnOsParentJunction()
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root); tree.CopyStore();
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey); using var http = new HttpClient();
        var release = new ContentUpdater(tree.Store, http, key, 1, 3).GetRelease(7, CancellationToken.None);
        var info = ReplayArchiveCheck.ReadVerified(release, f.Id, f.Baseline, CancellationToken.None);
        Assert.Equal(f.Id, info.ArchiveId);
    }

    [Fact]
    public void CopyDestinationAllowsAnOsParentJunction()
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root);
        var info = ReplayArchiveCheck.Read(f.Updater, 7, f.Id, f.Baseline, CancellationToken.None);
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey);
        var destination = Path.Combine(tree.Alias, "Copied");
        ReplayArchiveCopy.Copy(info, destination, key, CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(destination, "sample.bundle")));
    }

    [Fact]
    public void CopySourceAllowsAnOsParentJunctionWithoutWeakeningItsSignature()
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root); tree.CopyStore();
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey); using var http = new HttpClient();
        var release = new ContentUpdater(tree.Store, http, key, 1, 3).GetRelease(7, CancellationToken.None);
        var info = ReplayArchiveCheck.ReadVerified(release, f.Id, f.Baseline, CancellationToken.None);
        var destination = Path.Combine(tree.Physical, "Copied");
        ReplayArchiveCopy.Copy(info, destination, key, CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(destination, "sample.bundle")));
        File.WriteAllBytes(Path.Combine(tree.PhysicalStore, "releases/7/manifest.sig"), new byte[256]);
        Assert.Throws<InvalidDataException>(() => ReplayArchiveCopy.Copy(info, Path.Combine(tree.Physical, "Tampered"), key, CancellationToken.None));
    }

    [Theory]
    [InlineData("store")][InlineData("release")][InlineData("files")]
    [InlineData("identity")][InlineData("manifest")][InlineData("package")]
    public void TheOwnedBoundaryAndInternalLinksRemainRejected(string component)
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root); tree.CopyStore();
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey); using var http = new HttpClient();
        var release = new ContentUpdater(tree.PhysicalStore, http, key, 1, 3).GetRelease(7, CancellationToken.None);
        string path = component switch {
            "store" => tree.PhysicalStore, "release" => Path.Combine(tree.PhysicalStore, "releases/7"),
            "files" => release.DirectoryPath, "identity" => Path.Combine(release.DirectoryPath, "ReplayIdentity.json"),
            "manifest" => Path.Combine(tree.PhysicalStore, "releases/7/manifest.json"),
            _ => Path.Combine(release.DirectoryPath, "yooasset/ReplayArchive")
        };
        tree.ReplaceWithJunction(path);
        Assert.Throws<InvalidDataException>(() => ReplayArchiveCheck.ReadVerified(release, f.Id, f.Baseline, CancellationToken.None));
        if (component is not ("package" or "manifest"))
            Assert.Throws<InvalidDataException>(() => ReplayArchiveCheck.ReadHint(release));
    }

    [Theory]
    [InlineData("../Outside/file")][InlineData("../StoreSibling/file")]
    public void LexicalEscapesRemainRejected(string relative)
    {
        using var f = new Fixture();
        var root = Path.Combine(f.Root, "Store");
        Assert.Throws<InvalidDataException>(() => ContentPathGuard.Check(root, Path.Combine(root, relative)));
    }

    [Fact]
    public void HintDoesNotEstablishTrustOrHashHistoricalPayload()
    {
        using var f = new Fixture(); var release = f.Updater.GetRelease(7, CancellationToken.None);
        File.Delete(Path.Combine(f.Payload, "yooasset/ReplayArchive/sample.bundle"));
        Assert.Equal(f.Id, Hint(release, f.Root));
        Assert.Throws<InvalidDataException>(() => f.Updater.GetRelease(7, CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReplayArchiveCheck.ReadHint(f.Root, 0));
    }

    [Fact]
    public void CleanupTreeRejectsNestedLinksWithoutFollowingTheirTarget()
    {
        using var f = new Fixture();
        using var tree = new JunctionTree(f.Root);
        string outside = Path.Combine(tree.Physical, "Outside");
        Directory.CreateDirectory(tree.PhysicalStore);
        Directory.CreateDirectory(outside);
        string sentinel = Path.Combine(outside, "Sentinel");
        File.WriteAllText(sentinel, "keep");
        tree.Link(Path.Combine(tree.PhysicalStore, "Nested"), outside);
        Assert.Throws<InvalidDataException>(() => ContentPathGuard.CheckTree(tree.PhysicalStore, tree.PhysicalStore));
        Assert.Equal("keep", File.ReadAllText(sentinel));
        Assert.Throws<InvalidDataException>(() => ContentPathGuard.Check(tree.Alias, tree.Alias));
    }

    [Fact]
    public void BrokenInternalJunctionIsRejectedBeforeFileOpen()
    {
        using var f = new Fixture();
        using var tree = new JunctionTree(f.Root);
        string target = Path.Combine(tree.Physical, "Gone");
        Directory.CreateDirectory(tree.PhysicalStore);
        Directory.CreateDirectory(target);
        string link = Path.Combine(tree.PhysicalStore, "Dangling");
        tree.Link(link, target);
        Directory.Delete(target);
        Assert.Throws<InvalidDataException>(() => ContentPathGuard.Check(tree.PhysicalStore, link));
    }

    [Fact]
    public async Task FetchAllowsAnOsParentJunctionAndReusesItsVerifiedCache()
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root); using var feed = new TcpFeed(f);
        f.Write(mother: Fixture.HistoricalMother);
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey);
        using var fetch = new ReplayArchiveFetch(tree.Store, feed.Manifest, key, f.Baseline, true);
        var downloaded = await fetch.GetAsync(f.Id, CancellationToken.None);
        Assert.Equal(f.Id, downloaded.ArchiveId);
        Assert.Equal(Fixture.HistoricalMother, downloaded.BaselineId);
        var hits = feed.Hits;
        var cached = await fetch.GetAsync(f.Id, CancellationToken.None);
        Assert.Equal(f.Id, cached.ArchiveId);
        Assert.Equal(Fixture.HistoricalMother, cached.BaselineId);
        Assert.Equal(hits, feed.Hits);
        Assert.Equal("9\n7", File.ReadAllText(Path.Combine(f.Root, "active-release")));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task CopyRetainsTheOutermostFetchStoreBoundary(bool cached)
    {
        using var f = new Fixture(); using var tree = new JunctionTree(f.Root); using var feed = new TcpFeed(f);
        using var key = RSA.Create(); key.ImportParameters(f.PublicKey);
        var store = Path.Combine(f.Root, "History");
        using var fetch = new ReplayArchiveFetch(store, feed.Manifest, key, f.Baseline, true);
        var info = await fetch.GetAsync(f.Id, CancellationToken.None);
        if (cached) info = await fetch.GetAsync(f.Id, CancellationToken.None);
        var moved = Path.Combine(f.Root, "HistoryMoved"); Directory.Move(store, moved); tree.Link(store, moved);
        Assert.Throws<InvalidDataException>(() => f.Copy(info));
    }

    internal sealed class JunctionTree : IDisposable
    {
        private readonly string root; private readonly List<(string Path, string Target)> links = new();
        internal readonly string Physical, Alias;
        internal string PhysicalStore => Path.Combine(Physical, "Store");
        internal string Store => Path.Combine(Alias, "Store");
        internal JunctionTree(string root)
        {
            this.root = Path.GetFullPath(root);
            var owned = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../.artifacts/battle-record-review/ArchiveTests")) + Path.DirectorySeparatorChar;
            Assert.StartsWith(owned, this.root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            Assert.True(Guid.TryParseExact(Path.GetFileName(this.root), "N", out _));
            Physical = Path.Combine(root, "Physical"); Alias = Path.Combine(root, "OsParent");
            Directory.CreateDirectory(Physical); Link(Alias, Physical);
        }
        internal void CopyStore() => Copy(Path.Combine(root, "releases"), Path.Combine(PhysicalStore, "releases"));
        private static void Copy(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (var f in Directory.GetFiles(source)) File.Copy(f, Path.Combine(target, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(source)) Copy(d, Path.Combine(target, Path.GetFileName(d)));
        }
        internal void ReplaceWithJunction(string path)
        {
            var moved = Path.Combine(Physical, "Moved");
            if (File.Exists(path)) { Directory.CreateDirectory(moved); File.Move(path, Path.Combine(moved, "Original")); }
            else Directory.Move(path, moved);
            Link(path, moved);
        }
        internal void Link(string path, string target)
        {
            path = Path.GetFullPath(path); target = Path.GetFullPath(target);
            Owned(path); Owned(target);
            if (OperatingSystem.IsWindows()) {
                var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in new[] { "/c", "mklink", "/J", path, target }) start.ArgumentList.Add(a);
                using var process = Process.Start(start)!;
                var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd(); process.WaitForExit();
                Assert.True(process.ExitCode == 0, output);
            } else Directory.CreateSymbolicLink(path, target);
            Assert.True((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);
            links.Add((path, target));
        }
        private void Owned(string path) => Assert.StartsWith(root + Path.DirectorySeparatorChar, Path.GetFullPath(path), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        public void Dispose()
        {
            foreach (var link in links.AsEnumerable().Reverse()) {
                Owned(link.Path); Owned(link.Target);
                Assert.True((File.GetAttributes(link.Path) & FileAttributes.ReparsePoint) != 0);
                Assert.Equal(Path.GetFullPath(link.Target), Path.GetFullPath(new DirectoryInfo(link.Path).LinkTarget!));
                Directory.Delete(link.Path, false);
            }
        }
    }

    private sealed class TcpFeed : IDisposable
    {
        private readonly Fixture source; private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new(); private readonly Task loop;
        private readonly List<Task> replies = new(); private int hits;
        internal int Hits => Volatile.Read(ref hits);
        internal Uri Manifest { get; }
        internal TcpFeed(Fixture source) {
            this.source = source; listener.Start();
            Manifest = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/manifest.json"); loop = Serve();
        }
        private async Task Serve() {
            try { while (!stop.IsCancellationRequested) { var client = await listener.AcceptTcpClientAsync(stop.Token); replies.Add(Reply(client)); } }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (ObjectDisposedException) when (stop.IsCancellationRequested) { }
        }
        private async Task Reply(TcpClient client) {
            using (client) {
                var stream = client.GetStream(); using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                var line = await reader.ReadLineAsync(stop.Token);
                while (!string.IsNullOrEmpty(await reader.ReadLineAsync(stop.Token))) { }
                var path = line!.Split(' ')[1]; var prefix = "/archives/" + source.Id + "/";
                var name = path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : "";
                var allowed = new[] { "manifest.json", "manifest.sig", "ReplayIdentity.json", "yooasset/ReplayArchive/ReplayArchive.version", "yooasset/ReplayArchive/sample.bundle" };
                byte[] body = Array.Empty<byte>(); var status = "404 Not Found";
                if (allowed.Contains(name)) {
                    var file = name is "manifest.json" or "manifest.sig" ? Path.Combine(source.Root, "releases/7", name) : Path.Combine(source.Payload, name);
                    body = await File.ReadAllBytesAsync(file, stop.Token); status = "200 OK";
                }
                Interlocked.Increment(ref hits);
                var header = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(header, stop.Token); await stream.WriteAsync(body, stop.Token);
            }
        }
        public void Dispose() {
            stop.Cancel(); listener.Stop(); loop.GetAwaiter().GetResult();
            Task.WhenAll(replies).GetAwaiter().GetResult(); stop.Dispose();
        }
    }
}

