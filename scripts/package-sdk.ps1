# Build an independent, allowlisted SDK distribution. Never export the platform repository or working tree.
[CmdletBinding()]
param(
    [string]$MsBuildPath,
    [switch]$SkipBuild,
    [switch]$SourceOnly,
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,54}$')][string]$Candidate
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$version = '2.1.0-beta.3'
$name = "MobileCore.Sdk.Uwp-$version"
if (!$SkipBuild -and !$SourceOnly) {
    $arguments = @{ MsBuildPath = $MsBuildPath; RunTests = $true }
    if ($Candidate) { $arguments.Candidate = $Candidate }
    & (Join-Path $PSScriptRoot 'build-sdk.ps1') @arguments
}
$artifact = Join-Path $repo 'artifacts\sdk'
if ($Candidate) { $artifact = Join-Path $artifact $Candidate }
$stage = Join-Path $artifact ('stage-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
function Copy-SdkDistributionFile([string]$Relative, [string]$Destination) {
    if (!$Destination) { $Destination = $Relative }
    $from = Join-Path $repo $Relative
    $to = Join-Path $stage $Destination
    if (!(Test-Path -LiteralPath $from -PathType Leaf)) { throw "Missing SDK input: $Relative" }
    New-Item -ItemType Directory -Path (Split-Path $to -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $from -Destination $to
}
foreach ($folder in @('src\Clients\MegaApp.Sdk.Uwp','samples\MegaSdk.Sample','docs\sdk',
                      'src\Contracts\Schemas','src\Contracts\Examples','src\Contracts\TestVectors')) {
    $base = Join-Path $repo $folder
    foreach ($file in Get-ChildItem -LiteralPath $base -Recurse -File) {
        $relative = $file.FullName.Substring($repo.Length + 1)
        if ($relative -match '(^|[\\/])(bin|obj|AppPackages|BundleArtifacts|\.vs|artifacts|Generated Files|[.](git|idea))([\\/]|$)') { continue }
        if ($file.Name -notmatch '(\.(cs|csproj|xaml|appxmanifest|md|png|rd\.xml|json)$|^New-SampleIcons\.ps1$|^LICENSE$)') { continue }
        if ($file.Name -match '(?i)(development|appsettings|secrets|credentials|private|\.local\.|\.user\.)') {
            throw "Review unapproved input before distribution: $relative"
        }
        Copy-SdkDistributionFile $relative
    }
}
foreach ($test in @('OAuthSdkTests','SyncClientTests','DeepLinkValidatorTests','ActivityRealtimeProtocolTests','ShareEnvelopeTests','UpdateProtocolTests','MobileCoreClientTests')) {
    Copy-SdkDistributionFile "tests\Client.ProtocolTests\$test.cs"
}
Copy-SdkDistributionFile 'tests\Client.ProtocolTests\SdkOnly\MobileCore.Sdk.Tests.csproj'
Copy-SdkDistributionFile 'scripts\build-sdk.ps1'
Copy-SdkDistributionFile 'scripts\package-sdk.ps1'
Copy-SdkDistributionFile 'docs\sdk\LICENSE' 'LICENSE'
Copy-SdkDistributionFile 'docs\sdk\THIRD-PARTY-NOTICES.md' 'THIRD-PARTY-NOTICES.md'
Copy-SdkDistributionFile 'docs\sdk\CHANGELOG.md' 'CHANGELOG.md'
$utf8 = [Text.UTF8Encoding]::new($false)
$index = [IO.File]::ReadAllText((Join-Path $stage 'docs\sdk\INDEX.md'))
[IO.File]::WriteAllText((Join-Path $stage 'README.md'), $index.Replace('](../../', ']('), $utf8)
[IO.File]::WriteAllText((Join-Path $stage '.gitignore'),"**/bin/`n**/obj/`n**/AppPackages/`nartifacts/`n.vs/`n*.pfx`n*.user`nlib/`nSHA256SUMS`n",$utf8)
[IO.File]::WriteAllText((Join-Path $stage 'NuGet.Config'),
    '<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>', $utf8)

if (!$SourceOnly) {
    foreach ($platform in @('ARM','x86')) {
        $dll = "src\Clients\MegaApp.Sdk.Uwp\bin\$platform\Release\MegaApp.Sdk.Uwp.dll"
        $path = Join-Path $repo $dll
        if ([Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion -ne '2.1.0.3') {
            throw "Wrong SDK version for $platform."
        }
        $image = [IO.File]::ReadAllBytes($path)
        $machine = [BitConverter]::ToUInt16($image, [BitConverter]::ToInt32($image, 60) + 4)
        $expected = if ($platform -eq 'ARM') { 0x01C4 } else { 0x014C }
        if ($machine -ne $expected -or [Text.Encoding]::ASCII.GetString($image) -match '(?i)[a-z]:\\Users\\') {
            throw "Rebuild the $platform SDK. Distribution DLLs must match their platform and omit local debug paths."
        }
        Copy-SdkDistributionFile $dll "lib\$platform\MegaApp.Sdk.Uwp.dll"
    }
}
$metadata = [ordered]@{
    name = 'MobileCore SDK'; version = $version; assembly = 'MegaApp.Sdk.Uwp'; minVersion = '10.0.10240.0'
    sdk = '10.0.15063.0'; language = 'C# 7.3'; platforms = @('ARM','x86')
    sourceOnly = $SourceOnly.IsPresent; testedOnPhone = $false
}
[IO.File]::WriteAllText((Join-Path $stage 'sdk.json'), ($metadata | ConvertTo-Json -Depth 4), $utf8)
$lines = foreach ($file in Get-ChildItem -LiteralPath $stage -Force -Recurse -File | Sort-Object FullName) {
    $relative = $file.FullName.Substring($stage.Length + 1).Replace('\','/')
    if ($relative -match '(?i)(^|/)Server/|\.(pfx|key|pem|cer|pdb|binlog|log)$') { throw "Unexpected file: $relative" }
    if ($file.Extension -notin '.dll','.png') {
        $raw = [IO.File]::ReadAllText($file.FullName)
        if ($raw -match '(?i)-----BEGIN [A-Z ]*PRIVATE KEY-----|(?:ghp_|github_pat_)[A-Za-z0-9_]{24,}|[a-z]:\\Users\\[^\\]+\\|password\s*=\s*[^ "'';]{10,}') {
            throw "Review distribution file for local or sensitive data: $relative"
        }
    }
    (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $relative
}
[IO.File]::WriteAllLines((Join-Path $stage 'SHA256SUMS'), [string[]]$lines, $utf8)
Add-Type -AssemblyName System.IO.Compression.FileSystem
if ($SourceOnly) { $name += '-source' }
$zip = Join-Path $artifact "$name.zip"
$temporaryZip = $stage + '.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $temporaryZip, [IO.Compression.CompressionLevel]::Optimal, $false)
Move-Item -LiteralPath $temporaryZip -Destination $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText(($zip + '.sha256'), "$hash  $name.zip`n", $utf8)
[pscustomobject]@{ Zip = $zip; Source = $stage; Sha256 = $hash; Files = $lines.Count + 1 }
