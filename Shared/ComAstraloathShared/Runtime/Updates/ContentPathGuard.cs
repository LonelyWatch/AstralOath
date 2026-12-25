using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    // The caller owns this root. OS installation ancestors are outside this trust boundary.
    public static class ContentPathGuard
    {
        public static string Check(string boundary,string path)
        {
            string root=Path.GetFullPath(boundary),full=Path.GetFullPath(path);
            string volume=Path.GetPathRoot(root) ?? throw new InvalidDataException("Missing content volume.");
            if(root.Length>volume.Length)root=root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            var comparison=Path.DirectorySeparatorChar=='\\'?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
            string prefix=root.EndsWith(Path.DirectorySeparatorChar.ToString(),StringComparison.Ordinal)?root:root+Path.DirectorySeparatorChar;
            if(!string.Equals(full,root,comparison)&&!full.StartsWith(prefix,comparison))
                throw new InvalidDataException("Content path escaped its owned storage boundary.");
            for(string current=full;;current=Path.GetDirectoryName(current) ?? throw new InvalidDataException("Missing content ancestor."))
            {
                RejectLink(current);
                if(string.Equals(current,root,comparison))break;
            }
            return full;
        }

        public static void CheckTree(string boundary,string directory,CancellationToken token=default)
        {
            var pending=new Stack<string>();pending.Push(Check(boundary,directory));
            while(pending.Count>0)
            {
                token.ThrowIfCancellationRequested();string current=pending.Pop();Check(boundary,current);
                if(!Directory.Exists(current))continue;
                foreach(string item in Directory.GetFileSystemEntries(current))
                {
                    token.ThrowIfCancellationRequested();Check(boundary,item);
                    if(Directory.Exists(item))pending.Push(item);
                }
            }
        }

        internal static void RejectLink(string path)
        {
            try
            {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("Content store contains a symbolic link or reparse point.");
            }
            catch(FileNotFoundException) { }
            catch(DirectoryNotFoundException) { }
        }
    }
}
