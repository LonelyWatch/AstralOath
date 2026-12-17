using System;

namespace AstralOath.Client.Core
{
    public sealed class CurrentPresentation
    {
        public string ArchiveId { get; }
#if UNITY_EDITOR
        public bool IsWorkspace { get; private set; }
        public static CurrentPresentation Workspace(string archiveId) =>
            new CurrentPresentation(archiveId) { IsWorkspace = true };
#endif
        public CurrentPresentation(string archiveId)
        {
            if(!string.IsNullOrEmpty(archiveId)&&(archiveId.Length!=32||!IsHex(archiveId)))
                throw new ArgumentException("Presentation archive must be a signed build identity.",nameof(archiveId));
            ArchiveId=archiveId??string.Empty;
        }
        private static bool IsHex(string value){foreach(char c in value)if(!(c>='0'&&c<='9'||c>='a'&&c<='f'))return false;return true;}
    }
}
