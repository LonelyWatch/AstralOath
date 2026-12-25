#requires -Version 7.4
# 测试正式启动器的只读检查和拒绝路径。Package 为 string 完整正式包路径，输出 string 检查结果，不调用 CA 或启动服务。
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference = 'Stop'
$folder = (Resolve-Path -LiteralPath $Package).Path
$exe = Join-Path $folder 'StageHost.exe'

# 运行不写入状态的检查。Mode 为 string 启动模式，Allow 为 bool 预期是否通过。输出 void，超时或状态不符抛错。
function Test-LaunchCheck([string]$Mode, [bool]$Allow) {
    $psi = [Diagnostics.ProcessStartInfo]::new($exe)
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.ArgumentList.Add($Mode)
    $p = [Diagnostics.Process]::Start($psi)
    try {
        $p.StandardInput.Close()
        if (!$p.WaitForExit(30000)) { $p.Kill($true); throw "检查超时 $Mode" }
        if (($p.ExitCode -eq 0) -ne $Allow) { throw "启动器返回值不符 $Mode $($p.ExitCode)" }
    } finally { $p.Dispose() }
}
Test-LaunchCheck '--check-live' $true
Test-LaunchCheck '--check' $false
Test-LaunchCheck '--verify' $false
$stream = [IO.File]::Open((Join-Path $folder 'Files.sha256'), 'Open', 'Read', 'None')
try { Test-LaunchCheck '--check-live' $false } finally { $stream.Dispose() }
Test-LaunchCheck '--check-live' $true
if (Test-Path -LiteralPath "$folder/StageState") { throw '正式包不应启动预演' }
'正式包完整性、预演隔离、重复启动保护与解锁恢复均已验证。'
