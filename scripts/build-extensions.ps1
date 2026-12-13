[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',

    [switch]$PublishAot,

    [string]$CertPfxPath,

    [string]$CertPassword,

    [string]$CertThumbprint,

    [string]$TimestampUrl,

    [string]$OutputDir = (Join-Path $PSScriptRoot '..\src\Windows11ContextMenuManager\Assets\Extensions')
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$extensionsRoot = Join-Path $repoRoot 'src\Extensions'
$devSubject = 'CN=Windows11ContextMenuManager'
$devFriendlyName = 'Windows 11 Context Menu Manager Dev Signing'

function Find-SdkTools {
    $candidates = @()

    $kitsBin = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    if (Test-Path -LiteralPath $kitsBin) {
        $candidates += Get-ChildItem -Path $kitsBin -Directory |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64' }
    }

    $nugetRoot = Join-Path $HOME '.nuget\packages\microsoft.windows.sdk.buildtools'
    if (Test-Path -LiteralPath $nugetRoot) {
        $candidates += Get-ChildItem -Path $nugetRoot -Directory |
            Sort-Object Name -Descending |
            ForEach-Object {
                $binDir = Join-Path $_.FullName 'bin'
                if (Test-Path -LiteralPath $binDir) {
                    Get-ChildItem -Path $binDir -Directory |
                        Sort-Object Name -Descending |
                        ForEach-Object { Join-Path $_.FullName 'x64' }
                }
            }
    }

    foreach ($dir in $candidates) {
        $makeappx = Join-Path $dir 'makeappx.exe'
        $makepri = Join-Path $dir 'makepri.exe'
        $signtool = Join-Path $dir 'signtool.exe'
        if ((Test-Path -LiteralPath $makeappx) -and (Test-Path -LiteralPath $makepri) -and (Test-Path -LiteralPath $signtool)) {
            return @{ MakeAppx = $makeappx; MakePri = $makepri; SignTool = $signtool }
        }
    }

    return $null
}

function Ensure-SdkTools {
    $tools = Find-SdkTools
    if ($null -ne $tools) {
        return $tools
    }

    Write-Host 'Windows SDK packaging tools not found locally. Restoring Microsoft.Windows.SDK.BuildTools via NuGet...'
    $tempProjDir = Join-Path ([System.IO.Path]::GetTempPath()) "w11cmm-sdktools-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Force -Path $tempProjDir | Out-Null
    try {
        $tempCsproj = Join-Path $tempProjDir 'tools.csproj'
        @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Windows.SDK.BuildTools" Version="10.0.26100.1742" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath $tempCsproj -Encoding UTF8

        & dotnet restore $tempCsproj --verbosity quiet
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to restore Microsoft.Windows.SDK.BuildTools (exit code $LASTEXITCODE)."
        }
    }
    finally {
        Remove-Item -LiteralPath $tempProjDir -Recurse -Force -ErrorAction SilentlyContinue
    }

    $tools = Find-SdkTools
    if ($null -eq $tools) {
        throw 'Unable to locate makeappx.exe and signtool.exe after restoring Microsoft.Windows.SDK.BuildTools.'
    }
    return $tools
}

function Resolve-SigningCertificate {
    if ($CertPfxPath) {
        if (-not (Test-Path -LiteralPath $CertPfxPath)) {
            throw "Certificate file not found: $CertPfxPath"
        }
        $flags = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet
        $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($CertPfxPath, $CertPassword, $flags)
        return @{
            Mode = 'Pfx'
            PfxPath = (Resolve-Path -LiteralPath $CertPfxPath).Path
            Password = $CertPassword
            Subject = $cert.Subject
        }
    }

    if ($CertThumbprint) {
        $cert = Get-ChildItem -Path 'Cert:\CurrentUser\My', 'Cert:\LocalMachine\My' -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $CertThumbprint } |
            Select-Object -First 1
        if ($null -eq $cert) {
            throw "Certificate with thumbprint '$CertThumbprint' not found in My certificate store."
        }
        return @{
            Mode = 'Store'
            Thumbprint = $cert.Thumbprint
            Subject = $cert.Subject
        }
    }

    $existing = Get-ChildItem -Path 'Cert:\CurrentUser\My' |
        Where-Object {
            $_.Subject -eq $devSubject -and
            $_.HasPrivateKey -and
            $_.NotAfter -gt (Get-Date).AddDays(30) -and
            ($_.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' })
        } |
        Sort-Object NotAfter -Descending |
        Select-Object -First 1

    if ($null -eq $existing) {
        Write-Host "Creating local self-signed development certificate ($devSubject)..."
        $existing = New-SelfSignedCertificate `
            -Type Custom `
            -Subject $devSubject `
            -FriendlyName $devFriendlyName `
            -KeyUsage DigitalSignature `
            -CertStoreLocation 'Cert:\CurrentUser\My' `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
            -NotAfter (Get-Date).AddYears(5)
    }

    return @{
        Mode = 'Store'
        Thumbprint = $existing.Thumbprint
        Subject = $existing.Subject
    }
}

$tools = Ensure-SdkTools
$signing = Resolve-SigningCertificate
$arch = switch ($Runtime) {
    'win-x64' { 'x64' }
    'win-arm64' { 'arm64' }
    default { throw "Unsupported runtime: $Runtime" }
}

New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$extensionDirs = Get-ChildItem -Path $extensionsRoot -Directory
if ($extensionDirs.Count -eq 0) {
    throw "No extensions found under '$extensionsRoot'."
}

foreach ($extDir in $extensionDirs) {
    $extName = $extDir.Name
    $csproj = Join-Path $extDir.FullName "$extName.csproj"
    $manifestTemplate = Join-Path $extDir.FullName 'AppxManifest.xml'
    if (-not (Test-Path -LiteralPath $csproj) -or -not (Test-Path -LiteralPath $manifestTemplate)) {
        continue
    }

    Write-Host "Building extension '$extName' ($Configuration, $Runtime, AOT=$PublishAot)..."
    $stagingDir = Join-Path ([System.IO.Path]::GetTempPath()) "w11cmm-stage-$extName-$([Guid]::NewGuid().ToString('N'))"
    $priWorkDir = Join-Path ([System.IO.Path]::GetTempPath()) "w11cmm-pri-$extName-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null

    try {
        $publishArgs = @(
            'publish', $csproj,
            '-c', $Configuration,
            '-r', $Runtime,
            '-o', $stagingDir,
            '-p:DebugType=none',
            '-p:DebugSymbols=false'
        )
        if ($PublishAot) {
            $publishArgs += '-p:PublishAot=true'
        }
        else {
            $publishArgs += '--no-self-contained'
        }

        & dotnet @publishArgs
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to publish extension '$extName' (exit code $LASTEXITCODE)."
        }

        $extAssetsDir = Join-Path $extDir.FullName 'Assets'
        if (Test-Path -LiteralPath $extAssetsDir) {
            Copy-Item -Path $extAssetsDir -Destination (Join-Path $stagingDir 'Assets') -Recurse -Force
            $logoSrc = Join-Path $extAssetsDir 'Square150x150Logo.png'
            if (Test-Path -LiteralPath $logoSrc) {
                Copy-Item -LiteralPath $logoSrc -Destination (Join-Path $outputDir "$extName.png") -Force
            }
            $darkLogoSrc = Join-Path $extAssetsDir 'Square150x150Logo-dark.png'
            if (Test-Path -LiteralPath $darkLogoSrc) {
                Copy-Item -LiteralPath $darkLogoSrc -Destination (Join-Path $outputDir "$extName-dark.png") -Force
            }
        }

        $manifestContent = Get-Content -LiteralPath $manifestTemplate -Raw -Encoding UTF8
        $manifestContent = $manifestContent.Replace('__PUBLISHER__', $signing.Subject).Replace('__ARCH__', $arch)
        $stagingManifestPath = Join-Path $stagingDir 'AppxManifest.xml'
        Set-Content -LiteralPath $stagingManifestPath -Value $manifestContent -Encoding UTF8

        $extStringsDir = Join-Path $extDir.FullName 'Strings'
        if (Test-Path -LiteralPath $extStringsDir) {
            New-Item -ItemType Directory -Force -Path $priWorkDir | Out-Null
            $priConfigPath = Join-Path $priWorkDir 'priconfig.xml'
            $priOutputPath = Join-Path $priWorkDir 'resources.pri'
            $stagingStringsDir = Join-Path $stagingDir 'Strings'
            Copy-Item -Path $extStringsDir -Destination $stagingStringsDir -Recurse -Force

            & $tools.MakePri createconfig /cf $priConfigPath /dq en-US /pv 10.0.0 /o
            if ($LASTEXITCODE -ne 0) {
                throw "makepri createconfig failed for '$extName' (exit code $LASTEXITCODE)."
            }

            # Keep all languages in a single resources.pri for standalone MSIX packages.
            [xml]$priConfig = Get-Content -LiteralPath $priConfigPath -Raw -Encoding UTF8
            $packagingNode = $priConfig.SelectSingleNode('/resources/packaging')
            if ($null -ne $packagingNode) {
                [void]$priConfig.resources.RemoveChild($packagingNode)
                $priConfig.Save($priConfigPath)
            }

            & $tools.MakePri new /pr $stagingDir /cf $priConfigPath /mn $stagingManifestPath /of $priOutputPath /o
            if ($LASTEXITCODE -ne 0) {
                throw "makepri new failed for '$extName' (exit code $LASTEXITCODE)."
            }

            Move-Item -LiteralPath $priOutputPath -Destination (Join-Path $stagingDir 'resources.pri') -Force
            Remove-Item -LiteralPath $stagingStringsDir -Recurse -Force
        }

        $msixPath = Join-Path $outputDir "$extName.msix"
        & $tools.MakeAppx pack /o /d $stagingDir /p $msixPath
        if ($LASTEXITCODE -ne 0) {
            throw "makeappx failed for '$extName' (exit code $LASTEXITCODE)."
        }

        $signArgs = @('sign', '/fd', 'SHA256')
        if ($signing.Mode -eq 'Pfx') {
            $signArgs += @('/f', $signing.PfxPath)
            if ($signing.Password) {
                $signArgs += @('/p', $signing.Password)
            }
        }
        else {
            $signArgs += @('/sha1', $signing.Thumbprint)
        }
        if ($TimestampUrl) {
            $signArgs += @('/tr', $TimestampUrl, '/td', 'SHA256')
        }
        $signArgs += $msixPath

        & $tools.SignTool @signArgs
        if ($LASTEXITCODE -ne 0) {
            throw "signtool failed for '$extName' (exit code $LASTEXITCODE)."
        }

        Write-Host "Packaged and signed: $msixPath"
    }
    finally {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $priWorkDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
