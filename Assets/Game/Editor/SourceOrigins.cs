using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace AstralOath.Editor
{
    // Editor source IO only. Yoo/FMOD addresses are not filesystem source identities.
    public static class SourceOrigins
    {
        private const string ConfigPath = "Config/SourceOrigins.json";

        public static string Resolve(string value, string root = null)
        {
            var registry = Read();
            var source = Parse(value, registry.Origins);
            string configured = root ?? Environment.GetEnvironmentVariable(registry.Environment);
            Require(!string.IsNullOrWhiteSpace(configured) && Path.IsPathRooted(configured),
                "Set an explicit external source root or its configured environment value.");
            string volume = Path.GetPathRoot(configured);
            Require(!string.IsNullOrEmpty(volume) && (volume.EndsWith("/") || volume.EndsWith("\\")) &&
                !configured.Replace('\\', '/').Split('/').Any(part => part is "." or ".."),
                "External source roots must be absolute and contain no traversal.");
            string basis = Path.GetFullPath(configured);
            string physical = Path.GetFullPath(Path.Combine(basis,
                registry.Origins[source.Origin].Replace('/', Path.DirectorySeparatorChar),
                source.Suffix.Replace('/', Path.DirectorySeparatorChar)));
            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            Require(string.Equals(physical, basis, comparison) || physical.StartsWith(
                basis.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar,
                comparison), "Source path escaped its configured root.");
            RejectLinks(physical);
            return physical;
        }

        public static string Relative(string value, string origin)
        {
            var registry = Read();
            var source = Parse(value, registry.Origins);
            Require(registry.Origins.ContainsKey(origin) && source.Origin == origin,
                "Source identity belongs to a different origin.");
            return source.Suffix;
        }

        private static (string Origin, string Suffix) Parse(string value, Dictionary<string, string> origins)
        {
            Require(Ascii(value), "Source identities must be ASCII.");
            foreach (string origin in origins.Keys.OrderByDescending(item => item.Length))
            {
                if (value == origin) return (origin, "");
                if (value.StartsWith(origin + "/", StringComparison.Ordinal))
                    return (origin, Decode(value.Substring(origin.Length + 1), false));
            }
            throw new InvalidDataException("Unknown source origin.");
        }

        private static (string Environment, Dictionary<string, string> Origins) Read()
        {
            var document = JObject.Parse(NameFiles.ReadAllText(ConfigPath));
            Require((int?)document["schemaVersion"] == 1 && document["origins"] is JArray,
                "Unsupported source-origin manifest.");
            string environment = (string)document["environment"];
            Require(environment != null && Regex.IsMatch(environment, "^[A-Z][A-Z0-9_]*$"),
                "Invalid source-root environment name.");
            var origins = new Dictionary<string, string>(StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in (JArray)document["origins"])
            {
                string id = (string)row["id"], encoded = (string)row["relativeDirectory"];
                Require(id != null && Regex.IsMatch(id, "^[A-Za-z][A-Za-z0-9]*(/[A-Za-z][A-Za-z0-9]*)*$"),
                    "Invalid logical source origin.");
                string relative = Decode(encoded, true);
                Require(ids.Add(id) && paths.Add(relative), "Duplicate or ambiguous source origin.");
                origins.Add(id, relative);
            }
            Require(origins.Count != 0, "No source origins were configured.");
            return (environment, origins);
        }

        private static string Decode(string encoded, bool empty)
        {
            Require(Ascii(encoded), "Source identities require ASCII UTF-8 percent encoding.");
            if (encoded.Length == 0 && empty) return "";
            return string.Join("/", encoded.Split('/').Select(segment =>
            {
                string decoded = Uri.UnescapeDataString(segment);
                Require(decoded.Length != 0 && decoded != "." && decoded != ".." &&
                    !decoded.EndsWith(".", StringComparison.Ordinal) && !decoded.EndsWith(" ", StringComparison.Ordinal) &&
                    !decoded.Any(character => character < 32 || "/\\:*?\"<>|".IndexOf(character) >= 0) &&
                    !Regex.IsMatch(decoded, "^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\\..*)?$", RegexOptions.IgnoreCase) &&
                    Uri.EscapeDataString(decoded) == segment, "Unsafe or noncanonical source path segment.");
                return decoded;
            }));
        }

        private static void RejectLinks(string path)
        {
            for (string current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                try
                {
                    Require((File.GetAttributes(current) & FileAttributes.ReparsePoint) == 0,
                        "Source roots and paths must not traverse reparse points.");
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        private static bool Ascii(string value) => value != null && value.All(character => character <= 127);
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
    }
}
