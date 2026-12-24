# Agent guide for MobileCore-SDK

Read this file, [README.md](README.md), [CONTRIBUTING.md](CONTRIBUTING.md), and the
relevant compatibility/migration guide before changing files. Check the default
branch, open PRs, and recent Actions for concurrent work.

## Project structure

- `src/Clients/MegaApp.Sdk.Uwp/`: UWP SDK and `MegaApp.Sdk.Uwp` compatibility surface.
- `tests/Client.ProtocolTests/SdkOnly/`: the actual desktop protocol test project.
- `samples/MegaSdk.Sample/`: UWP host used to validate packaged-DLL integration.
- `scripts/build-sdk.ps1`: authoritative UWP build, package, and assertion script.
- `docs/sdk/`: public SDK, compatibility, migration, and protocol documentation.

## Build and test

```text
Windows: .\scripts\build-sdk.ps1 -MsBuildPath <VS2017-x86-MSBuild> -RunTests
Desktop: dotnet test tests/Client.ProtocolTests/SdkOnly/MobileCore.Sdk.Tests.csproj
```

Run the desktop project that exists; do not assume every file under `tests/` is
compiled. `ActivityRealtimeProtocolTests.cs` is currently linked by the test
project; if a test is intentionally excluded, record that decision rather than
silently adding business code or changing the test project in a governance change.

## Constraints

- Minimum OS 10.0.10240.0; target UAP SDK 10.0.15063.0; supported ARM32/x86 only.
- VS2017 15.9, C# 7.3, UWP 5.4.4, .NET Native 1.7; preserve the documented
  `project.assets.json` dependency assertions.
- Preserve `MegaApp.Sdk.Uwp.dll`, namespace, assembly version `0.0.0.0`, OAuth
  identifiers, storage keys, and migration behavior.
- Do not raise minimum OS, add architectures, or change dependencies to make CI pass.
- Desktop tests and static package checks are not physical-device validation.
- Source and current `main` are MIT; old Release assets retain their release-time
  license. Do not rewrite LICENSE or retroactively relicense historical assets.

## Safety and delivery

Never commit secrets, signing material, user data, generated packages, caches, or
local configuration. Use a dedicated branch, focused conventional commits, and PRs.
Never force-push, reset shared branches, modify production, or publish Releases
without explicit maintainer authorization. Report branch/PR URLs, actual checks,
Actions results, compatibility impact, and unrun validation in the final handoff.
