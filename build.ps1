[CmdletBinding()]
param([switch]$Offline, [switch]$TestOnly, [switch]$StageOnly)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $sdk = Join-Path $PSScriptRoot '.build\dotnet\dotnet.exe'
    if (Test-Path -LiteralPath $sdk) {
        $env:DOTNET_ROOT=Split-Path -Parent $sdk
        $env:DOTNET_CLI_HOME=Join-Path $PSScriptRoot '.build'
        $env:NUGET_PACKAGES=Join-Path $PSScriptRoot '.build\nuget'
    } else {
        $sdk=(Get-Command dotnet.exe).Source
    }
    $sources=@()
    if ($Offline) { $sources=@('--source',$env:NUGET_PACKAGES,'-p:NuGetAudit=false') }
    function Invoke-MurmurBuild {
        & $sdk @args
        if($LASTEXITCODE -ne 0) { throw "Build step failed ($LASTEXITCODE)" }
    }
    Invoke-MurmurBuild restore tests @sources
    Invoke-MurmurBuild build tests -c Release --no-restore '-p:UseSharedCompilation=false'
    Invoke-MurmurBuild tests\bin\Release\net10.0-windows\Murmur.Tests.dll
    if($TestOnly) { return }
    $release=if($StageOnly) { '.build\release' } else { 'dist' }
    New-Item -ItemType Directory -Path $release -Force | Out-Null
    $hashes=@()
    Invoke-MurmurBuild restore app '-p:PublishSingleFile=true' '-p:SelfContained=true' @sources
    foreach($arch in @('arm64','x64')) {
        $publish = if($StageOnly) { ".build\stage-publish\$arch" } else { ".build\publish\$arch" }
        Invoke-MurmurBuild publish app -c Release -r "win-$arch" --self-contained true --no-restore -o $publish '-p:PublishSingleFile=true' '-p:UseSharedCompilation=false'
        $exe="Murmur-$arch.exe"
        $file=Join-Path $publish 'Murmur.exe'
        $binary=[IO.BinaryReader]::new([IO.File]::OpenRead((Resolve-Path -LiteralPath $file).Path))
        try {
            $binary.BaseStream.Position=60
            $binary.BaseStream.Position=$binary.ReadInt32()+4
            $machine=$binary.ReadUInt16()
            if(($arch -eq 'arm64' -and $machine -ne 0xAA64) -or ($arch -eq 'x64' -and $machine -ne 0x8664)) {
                throw "Unexpected PE machine type $machine for $arch"
            }
        } finally { $binary.Dispose() }
        $target=Join-Path $release $exe
        Copy-Item -LiteralPath $file -Destination $target -Force
        $hashes+=((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()+"  $exe")
        Write-Output ("Verified {0} machine 0x{1:X4}, {2:N1} MB" -f $exe,$machine,((Get-Item $target).Length/1MB))
    }
    $hashes | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding ascii
    Copy-Item -LiteralPath .build\test-output\Dictation.png -Destination (Join-Path $release 'Preview.png') -Force
    Copy-Item -LiteralPath .build\test-output\Shortcuts.png -Destination (Join-Path $release 'Shortcuts.png') -Force
    Copy-Item -LiteralPath .build\test-output\Modes.png -Destination (Join-Path $release 'Styles.png') -Force
} finally { Pop-Location }
