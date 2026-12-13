<#
.SYNOPSIS
    Build and optionally sign a Windows MSIX installer for Rapoo Legacy Configurator.
.DESCRIPTION
    Publishes RapooConfig.App for Windows (win-x64 or win-arm64), renders AppxManifest.xml,
    packs the MSIX using Windows SDK MakeAppx.exe (or falls back to packaging/windows/build-msix.py),
    and optionally signs the package with SignTool.exe using a provided PFX or a self-signed cert.
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Arch = 'x64',
    [string]$Version = '',
    [string]$IdentityName = 'Weaponmasterjax.RapooLegacyConfig',
    [string]$Publisher = 'CN=Weaponmasterjax',
    [string]$DisplayName = 'Rapoo Legacy Configurator',
    [string]$PublisherDisplayName = 'Weaponmasterjax',
    [string]$OutputDir = 'dist',
    [switch]$FrameworkDependent,
    [switch]$SkipTests,
    [string]$PfxPath = '',
    [string]$PfxPassword = '',
    [string]$TimestampUrl = '',
    [switch]$SelfSign,
    [string]$SignOnly = ''
)

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

function Find-WindowsSdkTool {
    param([Parameter(Mandatory)][string]$ToolName)
    $cmd = Get-Command $ToolName -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $kitsRoot = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    if (Test-Path $kitsRoot) {
        $candidates = Get-ChildItem -Path $kitsRoot -Filter $ToolName -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } |
            Sort-Object FullName -Descending
        if ($candidates) { return $candidates[0].FullName }
    }
    return $null
}

function Escape-XmlAttr {
    param([string]$Value)
    return [System.Security.SecurityElement]::Escape($Value)
}

function Invoke-MsixSign {
    param(
        [Parameter(Mandatory)][string]$MsixPath,
        [string]$CertPfxPath,
        [string]$CertPfxPassword,
        [string]$TsUrl,
        [switch]$UseSelfSign,
        [string]$SubjectDn
    )
    $signTool = Find-WindowsSdkTool -ToolName 'signtool.exe'
    if (-not $signTool) {
        throw 'signtool.exe not found. Install the Windows 10/11 SDK to sign MSIX packages.'
    }

    if ($UseSelfSign -and -not $CertPfxPath) {
        $cert = New-SelfSignedCertificate `
            -Type Custom `
            -Subject $SubjectDn `
            -KeyUsage DigitalSignature `
            -FriendlyName 'Rapoo Legacy Configurator Self-Sign' `
            -CertStoreLocation 'Cert:\CurrentUser\My' `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')

        $cerOut = [System.IO.Path]::ChangeExtension($MsixPath, '.cer')
        Export-Certificate -Cert $cert -FilePath $cerOut | Out-Null
        Write-Host "==> Exported public certificate: $cerOut"
        Write-Host '    Trust it on Windows (elevated PowerShell) before double-clicking the MSIX:'
        Write-Host "      Import-Certificate -FilePath `"$cerOut`" -CertStoreLocation Cert:\LocalMachine\TrustedPeople"

        $args = @('sign', '/fd', 'SHA256', '/sha1', $cert.Thumbprint)
        if ($TsUrl) { $args += @('/tr', $TsUrl, '/td', 'SHA256') }
        $args += $MsixPath
        & $signTool @args
        if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE" }
        return
    }

    if ($CertPfxPath) {
        $args = @('sign', '/fd', 'SHA256', '/f', $CertPfxPath)
        if ($CertPfxPassword) { $args += @('/p', $CertPfxPassword) }
        if ($TsUrl) { $args += @('/tr', $TsUrl, '/td', 'SHA256') }
        $args += $MsixPath
        & $signTool @args
        if ($LASTEXITCODE -ne 0) { throw "signtool failed with exit code $LASTEXITCODE" }
    }
}

if ($SignOnly) {
    $resolvedMsix = (Resolve-Path $SignOnly).Path
    if (-not $SelfSign -and -not $PfxPath) {
        throw 'Specify -SelfSign or -PfxPath when using -SignOnly.'
    }
    Invoke-MsixSign -MsixPath $resolvedMsix -CertPfxPath $PfxPath -CertPfxPassword $PfxPassword -TsUrl $TimestampUrl -UseSelfSign:$SelfSign -SubjectDn $Publisher
    Write-Host "==> Signed: $resolvedMsix"
    exit 0
}

if (-not $Version) {
    [xml]$propsXml = Get-Content (Join-Path $RepoRoot 'Directory.Build.props')
    $rawVer = $propsXml.Project.PropertyGroup.Version
    if (-not $rawVer) { $rawVer = '1.0.0' }
    $Version = if ($rawVer -match '^\d+\.\d+\.\d+$') { "$rawVer.0" } else { $rawVer }
}

$rid = if ($Arch -eq 'arm64') { 'win-arm64' } else { 'win-x64' }
$selfContainedStr = if ($FrameworkDependent) { 'false' } else { 'true' }
$threePartVer = ($Version -split '\.')[0..2] -join '.'

if (-not $SkipTests) {
    Write-Host '==> Running unit tests...'
    dotnet test (Join-Path $RepoRoot 'RapooConfig.sln') -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE" }
}

$stageDir = Join-Path ([System.IO.Path]::GetTempPath()) ("rapoo-msix-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $stageDir 'Assets') -Force | Out-Null

try {
    Write-Host "==> Publishing RapooConfig ($rid, self-contained=$selfContainedStr)..."
    dotnet publish (Join-Path $RepoRoot 'src\RapooConfig.App\RapooConfig.App.csproj') `
        -c Release `
        -r $rid `
        --self-contained $selfContainedStr `
        "-p:Version=$threePartVer" `
        "-p:AssemblyVersion=$Version" `
        "-p:FileVersion=$Version" `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -p:PublishTrimmed=false `
        -o $stageDir `
        --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    Get-ChildItem -Path $stageDir -Filter '*.pdb' -Recurse | Remove-Item -Force
    Copy-Item -Path (Join-Path $RepoRoot 'packaging\windows\Assets\*.png') -Destination (Join-Path $stageDir 'Assets') -Force

    $manifestText = Get-Content -Path (Join-Path $RepoRoot 'packaging\windows\AppxManifest.xml.in') -Raw -Encoding UTF8
    $manifestText = $manifestText.Replace('@IDENTITY_NAME@', (Escape-XmlAttr $IdentityName))
    $manifestText = $manifestText.Replace('@PUBLISHER@', (Escape-XmlAttr $Publisher))
    $manifestText = $manifestText.Replace('@VERSION@', (Escape-XmlAttr $Version))
    $manifestText = $manifestText.Replace('@ARCH@', (Escape-XmlAttr $Arch))
    $manifestText = $manifestText.Replace('@DISPLAY_NAME@', (Escape-XmlAttr $DisplayName))
    $manifestText = $manifestText.Replace('@PUBLISHER_DISPLAY_NAME@', (Escape-XmlAttr $PublisherDisplayName))
    [System.IO.File]::WriteAllText((Join-Path $stageDir 'AppxManifest.xml'), $manifestText, [System.Text.UTF8Encoding]::new($false))

    $outDirFull = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $RepoRoot $OutputDir }
    New-Item -ItemType Directory -Path $outDirFull -Force | Out-Null
    $outMsix = Join-Path $outDirFull "RapooLegacyConfig_${Version}_${Arch}.msix"

    $makeAppx = Find-WindowsSdkTool -ToolName 'makeappx.exe'
    if ($makeAppx) {
        Write-Host "==> Packing MSIX via $makeAppx..."
        & $makeAppx pack /d $stageDir /p $outMsix /o
        if ($LASTEXITCODE -ne 0) { throw "makeappx failed with exit code $LASTEXITCODE" }
    } else {
        Write-Host '==> makeappx.exe not found, falling back to packaging/windows/build-msix.py...'
        python (Join-Path $RepoRoot 'packaging\windows\build-msix.py') pack --source $stageDir --output $outMsix --verify
        if ($LASTEXITCODE -ne 0) { throw "build-msix.py failed with exit code $LASTEXITCODE" }
    }

    if ($SelfSign -or $PfxPath) {
        Invoke-MsixSign -MsixPath $outMsix -CertPfxPath $PfxPath -CertPfxPassword $PfxPassword -TsUrl $TimestampUrl -UseSelfSign:$SelfSign -SubjectDn $Publisher
    } else {
        Write-Host '==> Note: MSIX is unsigned. Pass -SelfSign or -PfxPath to sign for Windows installation.'
    }

    Write-Host "==> Done: $outMsix"
}
finally {
    if (Test-Path $stageDir) {
        Remove-Item -Path $stageDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
