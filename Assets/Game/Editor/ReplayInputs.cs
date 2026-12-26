using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AstralOath.Editor
{
    // Unity 构建和 PowerShell 签名共同使用，禁止依赖 Unity 或任何待签镜像里的可执行逻辑。
    public static class ReplayInputs
    {
        public const string R82 = "2c63bd302b57902c424a71a07cf7cbeb87c8d7d76a8bc95c1b40aa605235c17b";
        // R82 的 62 个输入经 v2 规范化后的指纹，沿用已有战报的编号。
        private const string NormalizedR82 = "285ab99bcff7093bbda9da73f44537b626b9eed776c6e399a531d8c1f886cf4e";
        private const string Battle = "Shared/ComAstraloathShared/Runtime/Battle";
        private static readonly string[] Config =
        {
            "Config/Schema/battle.xml", "Config/Schema/artifact.xml",
            "Config/Tables/battle_heroes.csv", "Config/Tables/battle_growth_presets.csv",
            "Config/Tables/battle_awakening_steps.csv", "Config/Tables/BattleSpecialties.csv",
            "Config/Tables/battle_skills.csv", "Config/Tables/battle_skill_effects.csv",
            "Config/Tables/battle_skill_enhancements.csv", "Config/Tables/artifact_templates.csv",
            "Config/ArenaFrenzy/Catalog.json", "Config/Monsters/Catalog.json",
            "Assets/Game/Modules/BattleScene/Configs/SkiTimeliOverrid12FE.json"
        };

        // 枚举两个平台实际共用的战斗规则。root (string) 为 Unity 工程根，返回 string[] 为按序排列的相对路径。
        public static string[] Paths(string root)
        {
            var paths = new List<string>(Config);
            var pending = new Stack<string>();
            pending.Push(Battle);
            while (pending.Count != 0)
            {
                string relative = pending.Pop();
                string directory = Path.Combine(root, relative);
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    string name = Path.GetFileName(entry);
                    if (name == "bin" || name == "obj" || name == ".git") continue;
                    var attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Unexpected battle input link: " + entry);
                    if ((attributes & FileAttributes.Directory) != 0) pending.Push(relative + "/" + name);
                    else if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                        && name != "BloomCost.cs" && name != "CombatPowerCalculator.cs"
                        && name != "EquipmentScoreCalculator.cs" && name != "BattleTurnClockView.cs")
                        paths.Add(relative + "/" + name);
                }
            }
            if (!paths.Contains(Battle + "/BattleSkillResolver.cs") || !paths.Contains(Battle + "/BattleMatch.cs"))
                throw new InvalidDataException("Battle rule sources missing from build inputs.");
            paths.Sort(StringComparer.Ordinal);
            return paths.ToArray();
        }

        // 仅省略已核对的非战斗列。text (string) 是换行已统一的 CSV，artifact (bool) 表示神器表。
        // 返回 string 为指纹输入。保留所有未知列及原始分隔符，遇到不支持的语法或列数不齐则保留全文。
        private static string RuleColumns(string text, bool artifact)
        {
            int header = text.IndexOf('\n');
            if (header <= 0 || text.IndexOf('\r') >= 0) return "raw-csv\n" + text;
            string[] names = text.Substring(0, header).Split(',');
            if (names[0] != "##" || names.Length < 2 || names[1] != "id") return "raw-csv\n" + text;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var skip = new bool[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                if (!seen.Add(name) || name.Length == 0 || name.IndexOf('"') >= 0) return "raw-csv\n" + text;
                skip[i] = artifact
                    ? name == "sellGold" || name == "sellPowder" || name == "canSummon" || name == "canUseBottle"
                        || name == "icon" || name == "name" || name == "description"
                    : name == "iconAsset" || name == "speedUpIconAsset" || name == "alternateIconAsset";
            }

            var result = new StringBuilder(text.Length).Append("rule-columns\n").Append(text, 0, header + 1);
            int at = header + 1, column = 0;
            while (true)
            {
                if (column == names.Length) return "raw-csv\n" + text;
                int start = at;
                if (at < text.Length && text[at] == '"')
                {
                    // 字段中的换行属于原字段，成对双引号表示转义。
                    at++;
                    while (true)
                    {
                        if (at == text.Length) return "raw-csv\n" + text;
                        if (text[at++] != '"') continue;
                        if (at == text.Length || text[at] != '"') break;
                        at++;
                    }
                }
                else
                {
                    while (at < text.Length && text[at] != ',' && text[at] != '\n')
                        if (text[at++] == '"') return "raw-csv\n" + text;
                }
                if (!skip[column++]) result.Append(text, start, at - start);
                if (at == text.Length) return column == names.Length ? result.ToString() : "raw-csv\n" + text;
                char delimiter = text[at++];
                result.Append(delimiter);
                if (delimiter == ',') continue;
                if (delimiter != '\n' || column != names.Length) return "raw-csv\n" + text;
                if (at == text.Length) return result.ToString();
                column = 0;
            }
        }

        // text (string) 为 C# 源文本。返回 string 为去除单独注释行的指纹输入。
        // 有跨行字符串、块注释或调用点信息时保留全文，避免将字符串内容或代码误认成注释。
        private static string RuleSource(string text)
        {
            if (text.Contains("@\"") || text.Contains("@$\"") || text.Contains("\"\"\"") || text.Contains("/*") ||
                text.Contains("#line") || text.Contains("CallerLineNumber") || text.Contains("CallerArgumentExpression") ||
                text.IndexOfAny(new[] { '\r', '\u0085', '\u2028', '\u2029' }) >= 0)
                return text;
            var result = new StringBuilder(text.Length).Append("rule-source\n");
            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.TrimStart(' ', '\t');
                if (trimmed.Length != 0 && !trimmed.StartsWith("//", StringComparison.Ordinal))
                    result.Append(line).Append('\n');
            }
            return result.ToString();
        }

        // 计算与目录、平台、BOM 和换行无关的战斗指纹。root (string) 为实际源工程，返回 string 为完整 SHA-256。
        public static string Fingerprint(string root)
        {
            var utf8 = new UTF8Encoding(false, true);
            var index = new StringBuilder("AstralOath.ReplayRules.v2\n");
            using (var sha = SHA256.Create())
            {
                foreach (string relative in Paths(root))
                {
                    string path = Path.Combine(root, relative);
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Unexpected replay input link: " + relative);
                    string text = File.ReadAllText(path, utf8).Replace("\r\n", "\n");
                    if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("Empty replay input: " + relative);
                    if (relative == "Config/Tables/artifact_templates.csv") text = RuleColumns(text, true);
                    else if (relative == "Config/Tables/battle_skills.csv") text = RuleColumns(text, false);
                    else if (relative.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) text = RuleSource(text);
                    index.Append(relative).Append('\0').Append(Convert.ToBase64String(sha.ComputeHash(utf8.GetBytes(text)))).Append('\n');
                }
                return BitConverter.ToString(sha.ComputeHash(utf8.GetBytes(index.ToString()))).Replace("-", "").ToLowerInvariant();
            }
        }

        // 兼容首发记录并为新规则派生标识。fingerprint (string) 为完整规则指纹，返回 string 为 32 位小写十六进制 ID。
        public static string ArchiveId(string fingerprint)
        {
            if (fingerprint == null || fingerprint.Length != 64 ||
                !System.Text.RegularExpressions.Regex.IsMatch(fingerprint, @"\A[0-9a-f]{64}\z"))
                throw new InvalidDataException("Invalid replay fingerprint.");
            return (fingerprint == R82 || fingerprint == NormalizedR82) ? "ad1c952dbda14c01b906a3b85c762a3c" : fingerprint.Substring(0, 32);
        }
    }
}
