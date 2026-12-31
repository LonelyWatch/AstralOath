#requires -Version 7.4
# Unity（string）为编辑器可执行文件路径，仅使用随附的编译工具与引用。输出 string，报告 Android 文件选择桥接校验结果。
[CmdletBinding()]
param([string]$Unity = (Join-Path $env:ProgramFiles 'Unity/Hub/Editor/2022.3.62f3/Editor/Unity.exe'))
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
# Android 分屏由 Unity 在生成主活动时写入，ZIP 转发活动不能代替主活动声明。
$settings = Get-Content -LiteralPath (Join-Path $repo 'ProjectSettings/ProjectSettings.asset') -Raw
if ($settings -notmatch '(?m)^  androidResizableWindow: 1\r?$' -or $settings -notmatch '(?m)^  runInBackground: 1\r?$') {
    throw 'Android multi-window or visible background playback is disabled.'
}
$java = Join-Path $repo 'Assets/Plugins/Android/AstralResourcePicker.java'
$receiver = Join-Path $repo 'Assets/Plugins/Android/AstralZipActivity.java'
$manifest = Join-Path $repo 'Assets/Plugins/Android/ZipImport.androidlib/AndroidManifest.xml'
$cs = Join-Path $repo 'Assets/Game/Bootstrap/AndroidResourceFile.cs'
$data = Join-Path (Split-Path $Unity) 'Data'
$android = Join-Path $data 'PlaybackEngines/AndroidPlayer'
$jdk = Join-Path $android 'OpenJDK/bin'
$sdk = Join-Path $android 'SDK/platforms/android-36/android.jar'
foreach ($file in $java, $cs, "$java.meta", "$cs.meta", $sdk, $receiver, "$receiver.meta", $manifest) {
    if (![IO.File]::Exists($file)) { throw "Missing input $file" }
}
[xml]$library = [IO.File]::ReadAllText($manifest)
$activity = $library.manifest.application.activity
$filter = $activity.'intent-filter'
if ($activity.name -ne 'com.unity3d.player.AstralZipActivity' -or $activity.exported -ne 'true' -or
    $filter.action.name -ne 'android.intent.action.VIEW' -or $filter.category.name -ne 'android.intent.category.DEFAULT' -or
    @($filter.data).Count -ne 2 -or @($filter.data | Where-Object scheme -ne 'content').Count -or
    ($filter.data.mimeType -join ',') -ne 'application/zip,application/x-zip-compressed' -or $library.manifest.'uses-permission') {
    throw 'Expected an exported ZIP-only document receiver with no extra permissions.'
}
$meta = [IO.File]::ReadAllText("$java.meta")
if ($meta -notmatch 'PluginImporter:' -or $meta -notmatch 'Android: Android\s+second:\s+enabled: 1' -or
    $meta -notmatch 'Any:\s+second:\s+enabled: 0') { throw 'Plugin must target Android only.' }
$keep = [IO.File]::ReadAllText((Join-Path $android 'Tools/UnityProGuardTemplate.txt'))
if (!$keep.Contains('-keep class com.unity3d.player.* { *; }') -or
    ![IO.File]::ReadAllText($cs).Contains('com.unity3d.player.AstralResourcePicker')) { throw 'Missing JNI keep rule or entry.' }

$temp = [IO.Directory]::CreateTempSubdirectory('AstralSaf')
try {
    $harness = Join-Path $temp.FullName 'CopyTest.java'
    [IO.File]::WriteAllText($harness, @'
package com.unity3d.player;
import java.io.*;
import java.util.Arrays;
public final class CopyTest {
    // args（String[]）未使用，返回 void。验证流式暂存完整性、越界拒绝和取消。
    public static void main(String[] args) throws Exception {
        if (!AstralZipActivity.accepts("android.intent.action.VIEW", "content", "application/zip", 1) ||
            !AstralZipActivity.accepts("android.intent.action.VIEW", "content", "application/x-zip-compressed", 1) ||
            AstralZipActivity.accepts("android.intent.action.SEND", "content", "application/zip", 1) ||
            AstralZipActivity.accepts("android.intent.action.VIEW", "file", "application/zip", 1) ||
            AstralZipActivity.accepts("android.intent.action.VIEW", "https", "application/zip", 1) ||
            AstralZipActivity.accepts("android.intent.action.VIEW", "content", "application/octet-stream", 1) ||
            AstralZipActivity.accepts("android.intent.action.VIEW", "content", "application/zip", 0))
            throw new AssertionError("Unexpected action, scheme, MIME or read grant handling");
        byte[] bytes = new byte[300001];
        Arrays.fill(bytes, (byte)17);
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        AstralResourcePicker.copy(new ByteArrayInputStream(bytes), output, bytes.length, () -> false);
        if (!Arrays.equals(bytes, output.toByteArray())) throw new AssertionError();
        for (int mode = 0; mode < 3; mode++) {
            boolean cancelled = mode == 1;
            int limit = mode == 0 ? bytes.length - 1 : bytes.length;
            output.reset();
            try {
                AstralResourcePicker.copy(new ByteArrayInputStream(mode == 2 ? new byte[0] : bytes),
                        output, limit, () -> cancelled);
                throw new AssertionError("Unsafe stream accepted");
            } catch (IOException expected) {
                if (output.size() > limit || (cancelled && output.size() != 0)) throw new AssertionError();
            }
        }
    }
}
'@)
    & "$jdk/javac.exe" '-J-Duser.language=en' -encoding UTF-8 --release 8 -cp $sdk -d $temp.FullName $java $receiver $harness
    if ($LASTEXITCODE) { throw 'Java plug-in compile failed.' }
    & "$jdk/java.exe" -cp ($temp.FullName + [IO.Path]::PathSeparator + $sdk) com.unity3d.player.CopyTest
    if ($LASTEXITCODE) { throw 'Bounded copy checks failed.' }
    & "$android/SDK/build-tools/34.0.0/aapt2.exe" link -I $sdk --manifest $manifest --min-sdk-version 29 --target-sdk-version 36 -o (Join-Path $temp.FullName 'Import.apk')
    if ($LASTEXITCODE) { throw 'Import intent manifest link failed.' }

    $refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($file in 'NetStandard/ref/2.1.0/netstandard.dll', 'Managed/UnityEngine/UnityEngine.CoreModule.dll', 'Managed/UnityEngine/UnityEngine.AndroidJNIModule.dll') {
        $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $data $file)))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("#define UNITY_ANDROID" + [Environment]::NewLine + [IO.File]::ReadAllText($cs))
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('AndroidBridge', [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $options)
    $result = $compilation.Emit([IO.Stream]::Null)
    if (!$result.Success) { throw ($result.Diagnostics -join [Environment]::NewLine) }
    Write-Output 'Android Java 8 and Unity Android bridge compiled. Copy, size limit, empty and cancellation checks passed.'
}
finally {
    # 仅清理本次创建的独占临时编译目录。
    if ($temp.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and $temp.Name.StartsWith('AstralSaf')) {
        $temp.Delete($true)
    }
}
