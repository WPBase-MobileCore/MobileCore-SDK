# Windows PowerShell 5.1 or PowerShell 7. The SDK itself uses VS2017, never dotnet build.
[CmdletBinding()]
param(
    [ValidateSet('ARM','x86')][string[]]$Platforms = @('ARM','x86'),
    [string]$MsBuildPath,
    [switch]$SkipSample,
    [switch]$RunTests,
    [switch]$UsePackagedDll,
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,54}$')][string]$Candidate
)
$ErrorActionPreference = 'Stop'
Remove-Item Env:Version -ErrorAction SilentlyContinue
$repo = Split-Path $PSScriptRoot -Parent
if (!$MsBuildPath) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere) {
        foreach ($root in (& $vswhere -products * -version '[15.0,16.0)' -property installationPath)) {
            $tool = Join-Path $root 'MSBuild\15.0\Bin\MSBuild.exe'
            if (Test-Path -LiteralPath $tool) { $MsBuildPath = $tool; break }
        }
    }
    if (!$MsBuildPath) {
        $command = Get-Command MSBuild.exe -ErrorAction SilentlyContinue
        if ($command) { $MsBuildPath = $command.Source }
    }
}
if (!$MsBuildPath -or !(Test-Path -LiteralPath $MsBuildPath)) {
    throw 'Set -MsBuildPath to the x86 VS2017 MSBuild.exe path or run from a VS2017 Developer Prompt.'
}
$artifact = Join-Path $repo 'artifacts\sdk'
if ($Candidate) { $artifact = Join-Path $artifact $Candidate }
New-Item -ItemType Directory -Path $artifact -Force | Out-Null
$sdk = 'src\Clients\MegaApp.Sdk.Uwp\MegaApp.Sdk.Uwp.csproj'
$sample = 'samples\MegaSdk.Sample\MegaSdk.Sample.csproj'
$results = @()
foreach ($platform in $Platforms) {
    $targets = @($sdk)
    if (!$SkipSample) { $targets += $sample }
    foreach ($relative in $targets) {
        $project = Join-Path $repo $relative
        $name = [IO.Path]::GetFileNameWithoutExtension($project)
        $log = Join-Path $artifact "$name-$platform.log"
        $arguments = @($project, '/restore', '/p:Configuration=Release', "/p:Platform=$platform",
            '/p:TargetPlatformMinVersion=10.0.10240.0', '/p:TargetPlatformVersion=10.0.15063.0',
            '/p:UwpPackageVersion=5.4.4', '/p:UseSharedCompilation=false', '/p:AppxPackageSigningEnabled=false',
            '/p:SingleThreadNUTC=true', '/p:OutOfProcPDB=true', '/p:NoLinkerSymbols=true',
            '/nr:false', '/v:minimal', '/nologo')
        if ($relative -eq $sample) {
            $arguments += @('/p:AppxBundle=Never', '/p:UapAppxPackageBuildMode=SideloadOnly',
                '/p:BuildAppxSideloadPackageForUap=true', '/p:UseDotNetNativeToolchain=true')
            if ($UsePackagedDll) { $arguments += '/p:UsePackagedDll=true' }
        }
        Write-Host "Building $name | Release | $platform | 10240"
        & $MsBuildPath @arguments *> $log
        if ($LASTEXITCODE -ne 0) {
            Get-Content -LiteralPath $log -Tail 24 | Out-Host
            throw "$name $platform build failed. See $log"
        }
        $folder = Split-Path $project -Parent
        $assetsFile = Join-Path $folder 'obj\project.assets.json'
        $assets = [IO.File]::ReadAllText($assetsFile)
        if ($assets -notmatch '"UAP,Version=v10\.0\.10240"\s*:' -or
            $assets -notmatch '"Microsoft\.NETCore\.UniversalWindowsPlatform/5\.4\.4"\s*:' -or
            $assets -notmatch '"Microsoft\.Net\.Native\.Compiler/1\.7\.1"\s*:' -or
            $assets -notmatch '"lib/netstandard1\.3/Newtonsoft\.Json\.dll"\s*:' -or
            $assets -match '"(?:ref|lib)/netstandard2\.[^"]+\.dll"\s*:') {
            throw "Unexpected UWP dependency graph in $assetsFile"
        }
        if ($relative -eq $sdk) {
            $file = Get-Item -LiteralPath (Join-Path $folder "bin\$platform\Release\$name.dll")
            $identity = [Reflection.AssemblyName]::GetAssemblyName($file.FullName)
            if ($identity.Name -ne 'MegaApp.Sdk.Uwp' -or $identity.Version.ToString() -ne '0.0.0.0' -or
                [Diagnostics.FileVersionInfo]::GetVersionInfo($file.FullName).FileVersion -ne '2.1.0.2') {
                throw 'Unexpected compatibility assembly identity.'
            }
        }
        else {
            $file = Get-ChildItem -LiteralPath (Join-Path $folder 'AppPackages') -Filter "MegaSdk.Sample_*_$platform.appx" -Recurse -File |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if (!$file) { throw 'The sample must produce an APPX.' }
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            $archive = [IO.Compression.ZipFile]::OpenRead($file.FullName)
            try {
                $reader = [IO.StreamReader]::new($archive.GetEntry('AppxManifest.xml').Open())
                try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
                if ($manifest.Package.Dependencies.TargetDeviceFamily.MinVersion -ne '10.0.10240.0' -or
                    $manifest.Package.Identity.ProcessorArchitecture -ne $platform) { throw 'APPX baseline or architecture mismatch.' }
                $exe = $archive.GetEntry('MegaSdk.Sample.exe')
                if (!$exe -or !$archive.GetEntry('MegaSdk.Sample.dll')) { throw 'Missing native sample payload.' }
                $bytes = [IO.MemoryStream]::new()
                $stream = $exe.Open()
                try { $stream.CopyTo($bytes); $data = $bytes.ToArray() }
                finally { $stream.Dispose(); $bytes.Dispose() }
                $offset = [BitConverter]::ToInt32($data, 60)
                $machine = [BitConverter]::ToUInt16($data, $offset + 4)
                $expected = if ($platform -eq 'ARM') { 0x01C4 } else { 0x014C }
                if ($machine -ne $expected -or [BitConverter]::ToUInt32($data, $offset + 24 + 96 + 112) -ne 0) {
                    throw 'The sample executable must be a native PE for the requested architecture.'
                }
            }
            finally { $archive.Dispose() }
        }
        $results += [ordered]@{ component = $name; architecture = $platform; minVersion = '10.0.10240.0'
            path = $file.FullName.Substring($repo.Length + 1); sha256 = (Get-FileHash -LiteralPath $file.FullName).Hash }
    }
}
if ($RunTests) {
    & dotnet test (Join-Path $repo 'tests\Client.ProtocolTests\SdkOnly\MobileCore.Sdk.Tests.csproj') --nologo
    if ($LASTEXITCODE -ne 0) { throw 'SDK tests failed.' }
}
ConvertTo-Json -InputObject $results -Depth 4 | Set-Content -LiteralPath (Join-Path $artifact 'build.json') -Encoding UTF8
$results | ForEach-Object { Write-Host "Verified $($_.path)" }
