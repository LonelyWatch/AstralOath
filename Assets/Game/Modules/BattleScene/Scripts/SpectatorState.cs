using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene
{
    public sealed class SpectatorPlayer
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string AvatarId { get; }
        public string PvpRankId { get; }
        public string GuildName { get; }
        internal SpectatorPlayer(JObject value)
        {
            Id = (string)value["id"];
            DisplayName = (string)value["displayName"];
            AvatarId = (string)value["avatarId"];
            PvpRankId = (string)value["pvpRankId"];
            GuildName = (string)value["guildName"];
            if (string.IsNullOrEmpty(Id) || string.IsNullOrEmpty(DisplayName) || string.IsNullOrEmpty(AvatarId))
                throw new InvalidDataException("Spectator seat identity is missing.");
        }
    }

    public sealed class SpectatorState
    {
        public string ViewerRole => "spectator";
        public bool CanCommand => false;
        public bool CanReady => false;
        public string RoomId { get; }
        public string DraftId { get; }
        public string Phase { get; }
        public int Version { get; }
        public string PresentationArchiveId { get; }
        public string ContentHash { get; }
        public string RealmId { get; }
        public string WinnerSide { get; }
        public SpectatorPlayer Host { get; }
        public SpectatorPlayer Guest { get; }
        public JObject Draft { get; }
        public JObject Battle { get; }
        internal SpectatorState(JObject value, string roomId, string expectedDraft, string presentation)
        {
            if (value["protocolVersion"]?.Type != JTokenType.Integer || (int)value["protocolVersion"] != 1 ||
                (string)value["viewerRole"] != "spectator" ||
                value["canCommand"]?.Type != JTokenType.Boolean || (bool)value["canCommand"] ||
                value["canReady"]?.Type != JTokenType.Boolean || (bool)value["canReady"])
                throw new InvalidDataException("The response does not grant an independent read-only observer role.");
            RoomId = (string)value["roomId"];
            DraftId = (string)value["draftId"];
            Phase = (string)value["phase"];
            Version = (int?)value["version"] ?? -1;
            PresentationArchiveId = (string)value["presentationArchiveId"];
            ContentHash = (string)value["contentHash"];
            RealmId = (string)value["realmId"];
            WinnerSide = (string)value["winnerSide"];
            if (RoomId != roomId || PresentationArchiveId != presentation || string.IsNullOrEmpty(ContentHash) ||
                expectedDraft != null && expectedDraft != DraftId ||
                WinnerSide != null && WinnerSide != "host" && WinnerSide != "guest" && WinnerSide != "draw")
                throw new InvalidDataException("The observed match or signed presentation changed.");
            if (Phase != "waiting" && Phase != "preban" && Phase != "pick" && Phase != "ban" &&
                Phase != "formation" && Phase != "battle" && Phase != "cancelled")
                throw new InvalidDataException("Unknown spectator match phase.");
            Host = value["host"] is JObject host ? new SpectatorPlayer(host) : null;
            Guest = value["guest"] is JObject guest ? new SpectatorPlayer(guest) : null;
            Draft = value["draft"] as JObject;
            Battle = value["battle"] as JObject;
            if (Phase == "waiting")
            {
                if (DraftId != null || Version != 0 || Draft != null || Battle != null || WinnerSide != null)
                    throw new InvalidDataException("Waiting room contains an inconsistent match.");
                return;
            }
            if (string.IsNullOrEmpty(DraftId) || Version < 1 || Host == null || Guest == null || Draft == null ||
                Host.Id == Guest.Id || (string)Draft["id"] != DraftId || (string)Draft["roomId"] != RoomId ||
                (string)Draft["phase"] != Phase || (int?)Draft["version"] != Version || (string)Draft["mySide"] != "spectator")
                throw new InvalidDataException("Spectator draft identity is inconsistent.");
            if (Phase == "battle")
            {
                if (Battle == null || (string)Battle["contentHash"] != ContentHash ||
                    (string)Battle["snapshot"]?["battleId"] != DraftId)
                    throw new InvalidDataException("Spectator battle identity is inconsistent.");
            }
            else if (Battle != null || WinnerSide != null)
                throw new InvalidDataException("A non-battle phase contains battle state.");
        }
    }
}
