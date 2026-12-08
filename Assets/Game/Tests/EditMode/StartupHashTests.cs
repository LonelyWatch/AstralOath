using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using AstralOath.Shared.Updates;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class StartupHashTests
    {
        [Test, Explicit("Uses an explicitly selected installed signed release; never writes its payload.")]
        public void MeasureInstalledReleaseVerification()
        {
            string profile = Environment.GetEnvironmentVariable("ASTRAL_HASH_PROFILE");
            Assert.That(profile, Is.Not.Null.And.Not.Empty);
            var settings = JObject.Parse(File.ReadAllText(profile));
            var key = JObject.Parse(File.ReadAllText((string)settings["publicKeyPath"]));
            using var rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String((string)key["modulus"]),
                Exponent = Convert.FromBase64String((string)key["exponent"]) });
            using var http = new System.Net.Http.HttpClient();
            var updater = new ContentUpdater((string)settings["storePath"], http, rsa, 1, 3);
            var clock = Stopwatch.StartNew();
            var release = updater.GetRelease((long)settings["contentVersion"]);
            clock.Stop();
            string output = Environment.GetEnvironmentVariable("ASTRAL_HASH_OUTPUT");
            Assert.That(output, Is.Not.Null.And.Not.Empty);
            Directory.CreateDirectory(output);
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(release.DirectoryPath, "../manifest.json")));
            var result = new JObject { ["milliseconds"] = clock.Elapsed.TotalMilliseconds,
                ["version"] = release.Version, ["shaProvider"] = SHA256.Create().GetType().FullName,
                ["files"] = ((JArray)manifest["files"]).Count };
            File.WriteAllText(Path.Combine(output, "Verification.json"), result.ToString());
            TestContext.WriteLine(result.ToString());
        }
    }
}
