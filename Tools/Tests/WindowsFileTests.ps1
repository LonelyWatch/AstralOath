#requires -Version 7.4
# 在 Windows 编译实际选包入口，覆盖本地卷查询、Unicode 文件名与不允许的路径。失败时抛出。
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Windows required.' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$picker = [IO.File]::ReadAllText((Join-Path $repo 'Assets/Game/Bootstrap/ResourceFile.cs'))
# 桌面 .NET 支持 DriveInfo，Unity Windows IL2CPP 不支持，必须单独防止引入该依赖。
if ($picker -match '\bDriveInfo\b') { throw 'Unsupported IL2CPP DriveInfo call in the Windows picker.' }
$test = @'
namespace AstralOath.Client.Bootstrap
{
    public static class WindowsZipCheck
    {
        // path 为本地样例名，实际调用 Windows 文件系统，检查 ZIP 内容与拒绝条件。
        public static void Test(string path)
        {
            using (var output = System.IO.File.Create(path))
            using (var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create))
                zip.CreateEntry("test");
            using (var input = ResourceFile.OpenWindowsZip(path))
            using (var zip = new System.IO.Compression.ZipArchive(input))
                if (!input.CanSeek || input.CanWrite || zip.GetEntry("test") == null)
                    throw new System.Exception("The selected ZIP must be readable, seekable and read-only.");
            foreach (var bad in new[] { null, "", "x.zip", @"\\host\share\x.zip", @"\\?\C:\x.zip",
                @"\\.\C:\x.zip", @"0:\x.zip", @"C:x.zip", path + ".txt", path + ":other.zip" })
            {
                try { using (ResourceFile.OpenWindowsZip(bad)) {} }
                catch (System.IO.InvalidDataException) { continue; }
                throw new System.Exception("Invalid path accepted");
            }
        }
    }
}
'@
Add-Type -TypeDefinition ("#define UNITY_STANDALONE_WIN" + [Environment]::NewLine + $picker + [Environment]::NewLine + $test)
$root = [IO.Directory]::CreateDirectory((Join-Path $repo '.artifacts/WindowsFileTests'))
$path = Join-Path $root.FullName ("资源 包" + [guid]::NewGuid().ToString('N') + '.ZiP')
try {
    [AstralOath.Client.Bootstrap.WindowsZipCheck]::Test($path)
    'PASS Windows ZIP local read, Unicode path, device, network, stream, extension and relative path guards.'
} finally {
    if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
}
