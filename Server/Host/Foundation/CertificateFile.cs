using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AstralOath.Server.Foundation;

internal sealed class CertificateFile : IDisposable
{
    private const string ServerAuth = "1.3.6.1.5.5.7.3.1";
    private readonly X509Certificate2Collection certificates;
    private int references = 1;
    internal X509Certificate2 Leaf { get; }
    internal SslStreamCertificateContext Context { get; }
    internal DateTime Expires { get; }
    internal string Digest { get; }

    // bytes 为 PFX 内容，password 为口令，ip 为要求的 IP SAN，testRoot 仅用于离线测试。构造已验证的证书和握手上下文，失败抛出异常。
    internal CertificateFile(byte[] bytes, string? password, IPAddress? ip, X509Certificate2? testRoot = null)
    {
        Digest = Convert.ToHexString(SHA256.HashData(bytes));
        certificates = X509CertificateLoader.LoadPkcs12Collection(bytes, password);
        try
        {
            var keys = certificates.Where(c => c.HasPrivateKey).ToArray();
            if (keys.Length != 1) throw new CryptographicException("需要唯一的服务器私钥。");
            Leaf = keys[0];
            Expires = Leaf.NotAfter.ToUniversalTime();
            var now = DateTime.UtcNow;
            if (Leaf.NotBefore.ToUniversalTime() > now || Expires <= now ||
                Leaf.Extensions.OfType<X509BasicConstraintsExtension>().Any(x => x.CertificateAuthority) ||
                Leaf.Extensions.OfType<X509KeyUsageExtension>().Any(x => !x.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature)) ||
                Leaf.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(x => x.EnhancedKeyUsages[ServerAuth] == null))
                throw new CryptographicException("服务器证书有效期或用途不正确。");

            // 先确认运行账户可以使用私钥，避免等到玩家的第一次握手才发现权限或密钥不匹配。
            var challenge = RandomNumberGenerator.GetBytes(32);
            using var rsa = Leaf.GetRSAPrivateKey();
            using var ec = Leaf.GetECDsaPrivateKey();
            using var rsaPublic = Leaf.GetRSAPublicKey();
            using var ecPublic = Leaf.GetECDsaPublicKey();
            if (!(rsa != null && rsaPublic != null && rsaPublic.VerifyHash(challenge,
                    rsa.SignHash(challenge, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) &&
                !(ec != null && ecPublic != null && ecPublic.VerifyHash(challenge, ec.SignHash(challenge))))
                throw new CryptographicException("服务器私钥不可用。");

            var extras = new X509Certificate2Collection();
            foreach (var c in certificates)
                if (!ReferenceEquals(c, Leaf)) extras.Add(c);
            if (ip != null)
            {
                if (!Leaf.MatchesHostname(ip.ToString(), allowWildcards: false, allowCommonName: false))
                    throw new CryptographicException("证书与对外 IP 不匹配。");
                using var chain = new X509Chain();
                var policy = chain.ChainPolicy;
                policy.ApplicationPolicy.Add(new Oid(ServerAuth));
                policy.ExtraStore.AddRange(extras);
                policy.RevocationMode = X509RevocationMode.NoCheck;
                policy.DisableCertificateDownloads = true;
                if (testRoot != null)
                {
                    policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                    policy.CustomTrustStore.Add(testRoot);
                }
                if (!chain.Build(Leaf)) throw new CryptographicException("无法验证服务器证书链。");
                for (int i = 1; i < chain.ChainElements.Count - 1; i++)
                    if (!extras.Contains(chain.ChainElements[i].Certificate))
                        throw new CryptographicException("PFX 未包含所需的中间证书。");
            }
            Context = SslStreamCertificateContext.Create(Leaf, extras, offline: true);
        }
        catch
        {
            foreach (var c in certificates) c.Dispose();
            throw;
        }
    }

    // path 为独立证书文件路径。返回 byte[] 快照，读取中允许发布器原子替换文件。
    internal static byte[] Read(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length is <= 0 or > 1048576) throw new CryptographicException("证书文件长度异常。");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    // path 是正式文件，bytes 是候选 PFX，password 是口令，ip 是公网地址，testRoot 仅用于离线测试。返回 bool，只有成功替换时为真。
    internal static bool Publish(string path, byte[] bytes, string password, IPAddress ip, X509Certificate2? testRoot = null)
    {
        using var next = new CertificateFile(bytes, password, ip, testRoot);
        try
        {
            using var previous = new CertificateFile(Read(path), password, ip, testRoot);
            if (next.Expires <= previous.Expires) return false;
        }
        catch (FileNotFoundException) { /* 首签 */ }
        catch (CryptographicException) { /* 已失效或损坏的旧文件可以由已验证的证书修复。 */ }

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var output = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    // 无参数。返回 void，为即将握手的连接保留此版本的证书。
    internal void Retain() => Interlocked.Increment(ref references);

    // 无参数。返回 void，最后一个连接和发布者都释放引用后才销毁证书。
    public void Dispose()
    {
        if (Interlocked.Decrement(ref references) != 0) return;
        foreach (var c in Context.IntermediateCertificates) c.Dispose();
        foreach (var c in certificates) c.Dispose();
    }
}
