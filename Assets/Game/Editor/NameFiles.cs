using System.IO;
using System;
using System.Collections.Generic;

namespace AstralOath.Editor
{
    public static class NameFiles
    {
        private static string Path(string value) => AssetNamePaths.ResolveNative(value);
        public static bool Exists(string path) => File.Exists(Path(path));
        public static string ReadAllText(string path) => File.ReadAllText(Path(path));
        public static byte[] ReadAllBytes(string path) => File.ReadAllBytes(Path(path));
        public static FileStream OpenRead(string path) => File.OpenRead(Path(path));
        public static FileStream Create(string path) => File.Create(Path(path));
        public static StreamReader OpenText(string path) => File.OpenText(Path(path));
        public static DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(Path(path));
        public static void SetLastWriteTimeUtc(string path, DateTime lastWriteTimeUtc) => File.SetLastWriteTimeUtc(Path(path), lastWriteTimeUtc);
        public static void WriteAllText(string path, string contents) => File.WriteAllText(Path(path), contents);
        public static void WriteAllText(string path, string contents, System.Text.Encoding encoding) => File.WriteAllText(Path(path), contents, encoding);
        public static void WriteAllBytes(string path, byte[] bytes) => File.WriteAllBytes(Path(path), bytes);
        public static void WriteAllLines(string path, IEnumerable<string> contents) => File.WriteAllLines(Path(path), contents);
        public static void Copy(string sourceFileName, string destFileName, bool overwrite = false) => File.Copy(Path(sourceFileName), Path(destFileName), overwrite);
        public static void Move(string sourceFileName, string destFileName) => File.Move(Path(sourceFileName), Path(destFileName));
        public static void Replace(string sourceFileName, string destinationFileName, string destinationBackupFileName) =>
            File.Replace(Path(sourceFileName), Path(destinationFileName), Path(destinationBackupFileName));
        public static void Delete(string path) => File.Delete(Path(path));
        public static FileAttributes GetAttributes(string path) => File.GetAttributes(Path(path));
    }
}
