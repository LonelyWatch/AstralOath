using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class TestCharacterArt
    {
        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                scope.Token.ThrowIfCancellationRequested();
                return Task.FromResult(Read<T>(address));
            }
        }

        public static CharacterUiArt Open(BindingScope owner) =>
            CharacterUiArt.CreateAsync(new Assets(),owner).GetAwaiter().GetResult();

        public static CharacterUiArt Open(GameObject fixture) => Open(Scope(fixture));

        public static BindingScope Scope(GameObject fixture)
        {
            var token=fixture.GetComponent<AstralOath.Client.Common.BindingMap>().destroyCancellationToken;
            var owner=new BindingScope(token);
            token.Register(owner.Dispose);
            return owner;
        }

        public static Sprite Thumb(string heroId) =>
            Read<CharacterThumbGroup>(Hero(heroId).thumbnailGroupAddress).heroes.Single(entry=>entry.id==heroId).sprite;

        public static Sprite Sprite(string heroId,CharacterSpriteUse use)
        {
            var hero=Hero(heroId);
            return Read<Sprite>(use switch
            {
                CharacterSpriteUse.Card => hero.cardAddress,
                CharacterSpriteUse.Detail => hero.detailAddress,
                CharacterSpriteUse.Wide => hero.wideAddress,
                _ => throw new ArgumentOutOfRangeException(nameof(use))
            });
        }

        public static Sprite Skill(string heroId,string skillId,string variant="normal") =>
            Read<Sprite>(Hero(heroId).skills.Single(skill=>skill.id==skillId && skill.variant==variant).address);

        public static SkeletonPlayerSource Source(string heroId,CharacterSkeletonUse use=CharacterSkeletonUse.Portrait)
        {
            var hero=Hero(heroId);
            return Read<CharacterSkeletonArt>(use==CharacterSkeletonUse.Model?hero.modelAddress:hero.portraitAddress).CreateSource();
        }

        static CharacterArtIndex.Hero Hero(string id) =>
            CharacterArtIndex.Parse(Read<TextAsset>(CharacterArtIndex.Address).text).Get(id);

        public static T Read<T>(string address) where T:Object
        {
            string[] parts=address.Split('/');
            string path=parts[2] switch
            {
                "index" => HeroUiAuthor.IndexPath,
                "sprite" => AssetDatabase.GUIDToAssetPath(parts[3]),
                "thumbs" => HeroUiAuthor.Res+"Ui/Thumbs/"+parts[3].ToUpperInvariant()+".asset",
                "skeleton" => HeroUiAuthor.Characters+parts[3].ToUpperInvariant()+"/Ui/"+
                    (parts[4]=="portrait"?"Portrait.asset":"Model.asset"),
                _ => throw new InvalidDataException(address)
            };
            var asset=AssetDatabase.LoadAssetAtPath<T>(path);
            if(!asset)throw new FileNotFoundException(address,path);
            return asset;
        }
    }
}
