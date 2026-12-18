param([switch]$Icons, [switch]$Tests)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $csc)) { throw 'Windows x64 and .NET Framework 4.8 are required.' }
    $flags = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/utf8output','/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Accessibility.dll')
    $out = Join-Path $PSScriptRoot 'dist'
    $dev = Join-Path $PSScriptRoot 'bin'
    if ($Icons -or $Tests -or !(Test-Path 'Assets/app.ico')) {
        New-Item -ItemType Directory -Force -Path $dev | Out-Null
    }
    if ($Icons -or !(Test-Path 'Assets/app.ico')) {
        $generator = Join-Path $dev 'GenerateIcon.exe'
        & $csc @flags /define:MAKEICON "/out:$generator" Assets\Crystal.cs Core\NativeMethods.cs
        if ($LASTEXITCODE) { throw 'Icon compiler failed' }
        & $generator
        if ($LASTEXITCODE) { throw 'Icon generator failed' }
    }
    $sources = @(Get-ChildItem -Path Core,UI,Services,Assets -Filter '*.cs' -File | Sort-Object FullName | ForEach-Object { $_.FullName })
    if ($Tests) {
        $lab = Join-Path $dev 'GuardTests.exe'
        & $csc @flags /target:exe /define:GUARD_TESTS /win32icon:Assets\app.ico /win32manifest:app.manifest "/out:$lab" Program.cs @sources Tests\Diagnostics.cs Tests\Lab.cs Tests\SelfTest.cs Tests\TrayDeepCheck.cs
        if ($LASTEXITCODE) { throw 'GuardTests compilation failed' }
        foreach ($entry in @('PressureCheck','ProcessActionCheck')) {
            $symbol = if ($entry -eq 'PressureCheck') { 'PRESSURECHECK' } else { 'ACTIONCHECK' }
            $target = Join-Path $dev "$entry.exe"
            & $csc @flags /target:exe "/define:$symbol" "/out:$target" @sources "Tests\$entry.cs"
            if ($LASTEXITCODE) { throw "$entry compilation failed" }
        }
    } else {
        New-Item -ItemType Directory -Force -Path $out | Out-Null
        $exe = Join-Path $out '内存守护.exe'
        & $csc @flags /target:winexe /win32icon:Assets\app.ico /win32manifest:app.manifest "/out:$exe" Program.cs @sources
        if ($LASTEXITCODE) { throw 'Release compilation failed' }
        Copy-Item -LiteralPath 'LICENSE','NOTICE.md','使用说明.txt' -Destination $out
        $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
        "$hash  内存守护.exe" | Set-Content -Encoding utf8 -LiteralPath (Join-Path $out 'SHA256.txt')
        Write-Output "$hash  内存守护.exe"
    }
} finally {
    Pop-Location
}
