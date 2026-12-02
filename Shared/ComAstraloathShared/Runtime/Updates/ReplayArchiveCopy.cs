using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    public static class ReplayArchiveCopy
    {
        public static void Copy(ReplayArchiveInfo archive,string destination,RSA trustedKey,CancellationToken token)
        {
            if(archive==null||trustedKey==null)throw new ArgumentNullException();
            string release=Path.GetFullPath(Path.Combine(archive.DirectoryPath,"../../.."));
            byte[] data=Read(Path.Combine(release,"manifest.json"),1024*1024),signature=Read(Path.Combine(release,"manifest.sig"),trustedKey.KeySize/8);
            if(ReplayArchiveCheck.Digest(data)!=archive.ManifestHash)throw new InvalidDataException("Replay manifest identity changed after verification.");
            if(!trustedKey.VerifyData(data,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new InvalidDataException("Archive copy signature changed.");
            ContentManifest manifest;using(var stream=new MemoryStream(data))manifest=(ContentManifest)new DataContractJsonSerializer(typeof(ContentManifest)).ReadObject(stream);
            string prefix="yooasset/"+ReplayArchiveInfo.PackageName+"/";
            var entries=manifest.Files.Where(f=>f.Path.StartsWith(prefix,StringComparison.Ordinal)).ToArray();
            if(entries.Length<2||entries.Length>4096)throw new InvalidDataException("Missing replay package.");
            if(Directory.Exists(destination)||File.Exists(destination))throw new InvalidDataException("Archive copy target already exists.");
            RejectAncestors(Path.GetFullPath(destination));Directory.CreateDirectory(destination);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in entries)
            {
                token.ThrowIfCancellationRequested();string name=entry.Path.Substring(prefix.Length);
                if(!Regex.IsMatch(name,@"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}\z")||name.EndsWith(".",StringComparison.Ordinal)||
                    Regex.IsMatch(name,@"\A(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|\z)",RegexOptions.IgnoreCase)||!names.Add(name)||
                    !Regex.IsMatch(entry.Sha256??"",@"\A[a-f0-9]{64}\z")||entry.Size<0||entry.Size>8L*1024*1024*1024)
                    throw new InvalidDataException("Unsafe replay package file.");
                string source=Path.Combine(archive.DirectoryPath,name);RejectAncestors(source);
                using(var input=File.OpenRead(source))using(var output=new FileStream(Path.Combine(destination,name),FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var hash=SHA256.Create())
                {
                    if(input.Length!=entry.Size)throw new InvalidDataException("Archive changed after verification.");
                    var buffer=new byte[128*1024];int count;
                    while((count=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();output.Write(buffer,0,count);hash.TransformBlock(buffer,0,count,null,0);}
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    string digest=BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();
                    if(digest!=entry.Sha256)throw new InvalidDataException("Archive copy payload hash changed.");
                }
            }
        }
        private static byte[] Read(string path,int limit)
        {RejectAncestors(path);using(var f=File.OpenRead(path)){if(f.Length>limit)throw new InvalidDataException("Archive metadata is oversized.");using(var copy=new MemoryStream()){f.CopyTo(copy);return copy.ToArray();}}}
        private static void RejectAncestors(string path)
        {for(string p=path;!string.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))if((Directory.Exists(p)||File.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked replay copy is not allowed.");}
    }
}
