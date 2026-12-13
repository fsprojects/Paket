# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Paket is a dependency manager for .NET with support for NuGet packages and git repositories. It maintains transitive dependency information in `paket.lock` alongside `paket.dependencies`, providing explicit control over dependency resolution that NuGet traditionally lacked.

## Build Commands

Both scripts run `build.fsx` with `dotnet fsi`; FAKE 6 is used as a library, there is no FAKE runner
to install. Its modules come from the `BuildScript` group of `paket.dependencies`, and the scripts
that load them are written by the `paket generate-load-scripts` call in `build.sh` / `build.cmd`.
Running `dotnet fsi build.fsx <Target>` directly therefore assumes one of those entry points has
been run at least once.

```bash
# Full build (restores, builds, runs tests)
build.cmd                    # Windows
./build.sh                   # Linux/Mac

# Build with specific targets
build.cmd Build              # Build only
build.cmd QuickTest          # Run unit tests without full build
build.cmd RunTests           # Run all unit tests
build.cmd QuickIntegrationTests  # Run quick integration tests (scriptgen category)
build.cmd RunIntegrationTestsNetCore # Run full integration tests
build.cmd GenerateDocs       # Generate the site in docs/output with fsdocs
build.cmd KeepRunning        # Preview the site with fsdocs watch

# Skip specific stages: these are build parameters, so they take a value and
# come after the target name (they can also be passed as environment variables)
build.cmd BuildPackage SkipTests=true            # Skip all tests
build.cmd BuildPackage SkipIntegrationTests=true # Skip integration tests only
build.cmd BuildPackage SkipDocs=true             # Skip the documentation of local builds

# Format the F# code with Fantomas, a local tool that `dotnet tool restore` installs
dotnet fantomas .            # Format, before committing
dotnet fantomas --check .    # Check only, as the CI does
```

The build only needs the .NET SDK, on every OS: Paket is a .NET tool since 12.0, and neither Mono nor
.NET Framework tooling is required.

## Testing

**Unit Tests:**
```bash
dotnet test tests/Paket.Tests/Paket.Tests.fsproj
dotnet test tests/Paket.Tests/Paket.Tests.fsproj --filter "FullyQualifiedName~SemVerSpecs"
```

**Integration Tests:**
```bash
dotnet test integrationtests/Paket.IntegrationTests/Paket.IntegrationTests.fsproj
dotnet test integrationtests/Paket.IntegrationTests/Paket.IntegrationTests.fsproj --filter "TestCategory=scriptgen"
```

Tests use NUnit. Integration tests have scenario folders under `integrationtests/scenarios/` with `before/` directories containing test fixtures.

## Architecture

### Project Structure

- **src/Paket.Core/** - Core library with all dependency management logic (F#)
- **src/Paket/** - CLI executable (F#, references Paket.Core)
- **src/Paket.LegacyStub/** - The `paket.exe` stub shipped for bootstrappers older than 11.0 (C#, net461)
- **src/FSharp.DependencyManager.Paket/** - F# Interactive integration (`#r "paket:"` support)

### Paket.Core Organization

The core library is organized into these logical layers (see `Paket.Core.fsproj` for exact file order):

1. **Common/** - Shared utilities (logging, async helpers, XML, networking, encryption)
2. **Versioning/** - SemVer parsing, version ranges, framework handling, platform matching, package sources
3. **Dependencies/** - NuGet protocol (V2/V3), Git handling, package resolution algorithm, dependency parsing
4. **PaketConfigFiles/** - File format parsers/writers for paket.dependencies, paket.lock, paket.references, .fsproj/.csproj
5. **Installation/** - Restore, install, update processes; binding redirects; script generation
6. **PackageAnalysis/** - Outdated detection, find-refs, simplifier, `paket why` functionality
7. **PackageManagement/** - Add/remove packages, NuGet conversion
8. **Packaging/** - `paket pack` for creating NuGet packages

### Key Types

- `DependenciesFile` - Represents paket.dependencies
- `LockFile` - Represents paket.lock
- `ReferencesFile` - Represents paket.references
- `ProjectFile` - Represents .fsproj/.csproj with Paket modifications
- `SemVerInfo` - Semantic version parsing
- `FrameworkIdentifier` - Target framework handling
- `PackageResolver` - The dependency resolution algorithm

### Public API

`PublicAPI.fs` exposes the `Dependencies` class for programmatic access, used by F# Interactive and external tooling.

### CLI Commands

Commands are defined in `src/Paket/Commands.fs` using Argu. Each command has corresponding args types (e.g., `AddArgs`, `RestoreArgs`). Command documentation is auto-generated from these definitions.

## Target Frameworks

- **Paket.Core**: `net10.0`
- **Paket CLI**: `net10.0`, packed as the `paket` .NET tool
- **FSharp.DependencyManager.Paket**: `netstandard2.0`
- **Tests**: `net10.0`
- **Paket.LegacyStub**: `net461`, the only .NET Framework project

## Integration Test Scenarios

Each scenario in `integrationtests/scenarios/` typically has:
- `before/` - Initial state with paket.dependencies, paket.lock, project files
- Tests copy `before/` to `temp/`, run Paket commands, verify results
- Scenario names often reference GitHub issue numbers (e.g., `i001234-description`)

## Release Process

The build script reads `RELEASE_NOTES.md` for version info. Releases publish the NuGet packages, with the `paket` .NET tool, and the `paket.exe` stub of `bin/legacy-stub/` as a GitHub release asset, along with `paket.targets` for the auto-restore of Paket 11 and earlier.

## Repo Assist

`.github/workflows/repo-assist.md` is the source of the gh-aw workflow; `repo-assist.lock.yml` is generated from it and must not be edited by hand. After changing the source, regenerate the lock with:

```bash
gh aw compile --dir .github/workflows
```

Without `--dir`, gh-aw also runs its maintenance-workflow step: as the repository has no `aw.json` opting into issue expiration, it rewrites `GH_AW_ACTION_FAILURE_ISSUE_EXPIRES_HOURS` from `168` to `0` in the lock.
