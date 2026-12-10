using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class CharacterArtIndex
    {
        public const string Address = "character/ui/index";
        public sealed class Skill
        {
            public readonly string id, variant, address;
            internal Skill(JObject row)
            {
                id = Text(row, "id");
                variant = Text(row, "variant");
                if (variant != "normal" && variant != "speedUp" && variant != "alternate")
                    throw new InvalidDataException("Unknown skill variant: " + variant);
                address = SpriteAddress(row, "address");
            }
        }

        public sealed class Hero
        {
            public readonly string id, thumbnailGroupAddress, detailAddress, wideAddress, cardAddress, portraitAddress, modelAddress;
            public readonly IReadOnlyList<Skill> skills;

            internal Hero(JObject row)
            {
                id = Text(row, "id");
                if (!Regex.IsMatch(id, @"\Ac[0-9]{4}\z")) throw new InvalidDataException("Invalid hero ID: " + id);
                int number = int.Parse(id.Substring(1), CultureInfo.InvariantCulture);
                if (number == 0) throw new InvalidDataException("Invalid hero ID: " + id);
                thumbnailGroupAddress = Expected(row, "thumbnailGroupAddress", "character/ui/thumbs/g" +
                    ((number - 1) / 32).ToString("D4", CultureInfo.InvariantCulture));
                detailAddress = SpriteAddress(row, "detailAddress");
                wideAddress = SpriteAddress(row, "wideAddress");
                cardAddress = SpriteAddress(row, "cardAddress");
                string root = "character/ui/skeleton/" + id + "/";
                portraitAddress = Expected(row, "portraitAddress", root + "portrait");
                modelAddress = Expected(row, "modelAddress", root + "model");
                var entries = new List<Skill>();
                var keys = new HashSet<(string, string)>();
                foreach (var skillRow in Rows(row, "skills"))
                {
                    var entry = new Skill(skillRow);
                    if (!keys.Add((entry.id, entry.variant))) throw new InvalidDataException("Duplicate skill variant: " + id + "/" + entry.id + "/" + entry.variant);
                    entries.Add(entry);
                }
                skills = entries.AsReadOnly();
            }

            internal string SkillAddress(string skillId, string variant)
            {
                foreach (var skill in skills)
                    if (skill.id == skillId && skill.variant == variant) return skill.address;
                throw new KeyNotFoundException("Unknown skill icon: " + id + "/" + skillId + "/" + variant);
            }
        }

        readonly Dictionary<string, Hero> heroes = new Dictionary<string, Hero>(StringComparer.Ordinal);
        private CharacterArtIndex() { }

        public static CharacterArtIndex Parse(string json)
        {
            JObject root = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (root["schema"]?.Type != JTokenType.Integer || (long)root["schema"] != 1)
                throw new InvalidDataException("Unsupported character art schema.");
            var index = new CharacterArtIndex();
            foreach (var row in Rows(root, "heroes"))
            {
                var hero = new Hero(row);
                if (index.heroes.ContainsKey(hero.id)) throw new InvalidDataException("Duplicate hero: " + hero.id);
                index.heroes.Add(hero.id, hero);
            }
            return index;
        }

        public Hero Get(string heroId) => heroes[heroId];

        static IEnumerable<JObject> Rows(JObject row, string key)
        {
            if (!(row[key] is JArray rows)) throw new InvalidDataException("Expected array: " + key);
            foreach (var item in rows)
                yield return item as JObject ?? throw new InvalidDataException("Expected object in " + key);
        }

        static string Text(JObject row, string key)
        {
            if (row[key]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)row[key]))
                throw new InvalidDataException("Invalid character art field: " + key);
            return (string)row[key];
        }

        static string Expected(JObject row, string key, string expected)
        {
            string value = Text(row, key);
            if (value != expected) throw new InvalidDataException("Unexpected " + key + ": " + value);
            return value;
        }

        static string SpriteAddress(JObject row, string key)
        {
            string value = Text(row, key);
            if (!Regex.IsMatch(value, @"\Acharacter/ui/sprite/[0-9a-f]{32}\z"))
                throw new InvalidDataException("Invalid Sprite address: " + value);
            return value;
        }
    }
}
