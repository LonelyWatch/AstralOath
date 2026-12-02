using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Shared.Updates;
using Xunit;

namespace AstralOath.Server.Tests;

public sealed class ReplayArchiveTests
{
    [Fact]
    public void VerifiedArchiveHasImmutableIdentityAndNeverActivatesOldCode()
    {
        using var f=new Fixture();var pointer=File.ReadAllBytes(Path.Combine(f.Root,"active-release"));
        var a=ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None);
        Assert.Equal(f.Id,a.ArchiveId);Assert.Equal("foundation-7",a.PackageVersion);
        Assert.Equal(pointer,File.ReadAllBytes(Path.Combine(f.Root,"active-release")));
    }
    [Theory]
    [InlineData("../outside")][InlineData("C:/outside")][InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaA")]
    public void ArchiveIdIsNeverInterpretedAsAPath(string id)
    {using var f=new Fixture();Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.Read(f.Updater,7,id,f.Baseline,CancellationToken.None));}
    [Fact]
    public void UnknownReleaseAndWrongArchiveAreRejected()
    {using var f=new Fixture();Assert.Throws<DirectoryNotFoundException>(()=>ReplayArchiveCheck.Read(f.Updater,8,f.Id,f.Baseline,CancellationToken.None));Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.Read(f.Updater,7,new string('b',32),f.Baseline,CancellationToken.None));}
    [Theory]
    [InlineData("baseline")][InlineData("platform")][InlineData("contract")][InlineData("version")]
    public void SignedButIncompatiblePresentationCannotLoad(string field)
    {using var f=new Fixture(field);Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None));}
    [Fact]
    public void TamperedPayloadAndSignatureAreRejected()
    {
        using var f=new Fixture();File.AppendAllText(Path.Combine(f.Payload,"yooasset/ReplayArchive/sample.bundle"),"tamper");
        Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None));
        f.Write();File.WriteAllBytes(Path.Combine(f.Root,"releases/7/manifest.sig"),new byte[256]);
        Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None));
    }
    [Fact]
    public void SignedTraversalManifestIsRejected()
    {using var f=new Fixture("path");Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None));}
    [Fact]
    public void VerifiedReleaseCannotBeReboundToMutatedIdentity()
    {
        using var f=new Fixture();var release=f.Updater.GetRelease(7);
        string path=Path.Combine(f.Payload,"ReplayIdentity.json");File.WriteAllText(path,File.ReadAllText(path).Replace(f.Id,new string('b',32)));
        Assert.Throws<InvalidDataException>(()=>ReplayArchiveCheck.ReadVerified(release,new string('b',32),f.Baseline,CancellationToken.None));
    }
    [Fact]
    public void CopyCannotSwitchToAnotherValidSignedManifestAfterRead()
    {
        using var f=new Fixture();var info=ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None);f.Write(new string('b',32));
        Assert.Throws<InvalidDataException>(()=>f.Copy(info));
    }
    [Fact]
    public void CopyVerifiesEveryCopiedByteAfterItsOriginalRead()
    {
        using var f=new Fixture();var info=ReplayArchiveCheck.Read(f.Updater,7,f.Id,f.Baseline,CancellationToken.None);
        File.WriteAllBytes(Path.Combine(f.Payload,"yooasset/ReplayArchive/sample.bundle"),new byte[]{1,2,4});
        Assert.Throws<InvalidDataException>(()=>f.Copy(info));
    }

    internal sealed class Fixture:IDisposable
    {
        internal readonly string Id=new('a',32);
        internal readonly string Root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../.artifacts/battle-record-review/ArchiveTests",Guid.NewGuid().ToString("N")));
        internal string Payload=>Path.Combine(Root,"releases/7/files");
        private readonly RSA rsa=RSA.Create(2048);
        internal RSAParameters PublicKey=>rsa.ExportParameters(false);
        private readonly HttpClient http=new();private readonly string? change;
        internal ContentUpdater Updater{get;}
        internal readonly PlayerBaseline Baseline=new(){baselineId="mother",platform="StandaloneWindows64",architecture="x64"};
        internal Fixture(string? change=null){this.change=change;Updater=new ContentUpdater(Root,http,rsa,1,3);Write();}
        internal void Copy(ReplayArchiveInfo info)=>ReplayArchiveCopy.Copy(info,Path.Combine(Root,"Copy"),rsa,CancellationToken.None);
        internal void Write(string? archiveId=null,string? mother=null)
        {
            Directory.CreateDirectory(Path.Combine(Payload,"yooasset/ReplayArchive"));
            File.WriteAllText(Path.Combine(Root,"active-release"),"9\n7");
            var identity=new{archiveId=archiveId??Id,baselineId=mother??(change=="baseline"?"other":"mother"),platform=change=="platform"?"Android":"StandaloneWindows64",architecture="x64",presentationContract=change=="contract"?2:1,packageVersion=change=="version"?"foundation-8":"foundation-7",presentationPackage="ReplayArchive"};
            var files=new Dictionary<string,byte[]>{["ReplayIdentity.json"]=JsonSerializer.SerializeToUtf8Bytes(identity),["yooasset/ReplayArchive/ReplayArchive.version"]=Encoding.UTF8.GetBytes("foundation-7"),["yooasset/ReplayArchive/sample.bundle"]=new byte[]{1,2,3}};
            foreach(var e in files)File.WriteAllBytes(Path.Combine(Payload,e.Key.Replace('/',Path.DirectorySeparatorChar)),e.Value);
            var entries=files.Select(e=>new{path=change=="path"&&e.Key=="ReplayIdentity.json"?"../outside":e.Key,size=e.Value.Length,sha256=Convert.ToHexStringLower(SHA256.HashData(e.Value))}).ToArray();
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new{version=7,protocolVersion=1,schemaVersion=3,files=entries});
            File.WriteAllBytes(Path.Combine(Root,"releases/7/manifest.json"),bytes);File.WriteAllBytes(Path.Combine(Root,"releases/7/manifest.sig"),rsa.SignData(bytes,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }
        public void Dispose(){http.Dispose();rsa.Dispose();if(Directory.Exists(Root)&&Path.GetFileName(Root).Length==32&&Root.Contains(Path.Combine(".artifacts","battle-record-review","ArchiveTests")))Directory.Delete(Root,true);}
    }
}
