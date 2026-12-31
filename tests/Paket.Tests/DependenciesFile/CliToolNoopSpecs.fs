module Paket.DependenciesFile.CliToolNoopSpecs

open Paket
open NUnit.Framework
open FsUnit
open TestHelpers
open Paket.Domain
open Paket.PackageResolver

[<Test>]
let ``should detect no changes when clitool unchanged`` () =
    let before =
        """source https://api.nuget.org/v3/index.json

clitool dotnet-fake >= 5.0
nuget FSharp.Core"""

    let lockFileData =
        """NUGET
  remote: https://api.nuget.org/v3/index.json
    dotnet-fake (5.0) - clitool: true
    FSharp.Core (4.5.4)
"""

    let after = before

    let cfg = DependenciesFile.FromSource(after)
    let lockFile = LockFile.Parse("", toLines lockFileData)

    let changedDependencies =
        DependencyChangeDetection.findNuGetChangesInDependenciesFile (cfg, lockFile, true)

    changedDependencies.IsEmpty |> shouldEqual true

let private toolsGroup = GroupName "Tools"
let private tool = PackageName "dotnet-fake"

let private depsWithTool =
    """source https://api.nuget.org/v3/index.json
nuget dotnet-fake

group Tools
source https://api.nuget.org/v3/index.json
clitool dotnet-fake >= 5.0
nuget FSharp.Core"""

let private resolve (dependenciesFile: DependenciesFile) lockFile updateMode semVerUpdateMode =
    let graph =
        OfSimpleGraph [
            "dotnet-fake", "5.0.0", [ "FSharp.Core", VersionRequirement.Parse "4.5.4" ]
            "dotnet-fake", "5.0.1", [ "FSharp.Core", VersionRequirement.AllReleases ]
            "FSharp.Core", "4.5.3", []
            "FSharp.Core", "4.5.4", []
        ]

    let lockFile, _ =
        UpdateProcess.selectiveUpdate
            true
            noSha1
            (VersionsFromGraph graph)
            (PackageDetailsFromGraph graph)
            (GetRuntimeGraphFromGraph graph)
            lockFile
            dependenciesFile
            updateMode
            semVerUpdateMode

    lockFile

let private kindsOf (lockFile: LockFile) =
    lockFile.GetGroupedResolution()
    |> Seq.filter (fun kv -> snd kv.Key = tool)
    |> Seq.map (fun kv -> (fst kv.Key).ToString(), kv.Value.Kind)
    |> Seq.sort
    |> Seq.toList

let private expectedKinds = [
    "Main", ResolvedPackageKind.Package
    "Tools", ResolvedPackageKind.DotnetCliTool
]

let private emptyLockFile () = LockFile.Parse("", [||])

[<Test>]
let ``should keep the clitool when its version is updated`` () =
    let updated =
        DependenciesFile.FromSource(depsWithTool).UpdatePackageVersion(toolsGroup, tool, "5.0.1")

    updated.GetPackage(toolsGroup, tool).Kind
    |> shouldEqual Requirements.PackageRequirementKind.DotnetCliTool

    updated.GetPackage(Constants.MainDependencyGroup, tool).Kind
    |> shouldEqual Requirements.PackageRequirementKind.Package

[<Test>]
let ``should keep the clitool when the version of a filter is updated`` () =
    let filter = PackageFilter.PackageFilter(PackageMatch "dotnet-.*")

    let updated =
        DependenciesFile.FromSource(depsWithTool).UpdateFilteredPackageVersion(toolsGroup, filter, "5.0.1")

    updated.GetPackage(toolsGroup, tool).Kind
    |> shouldEqual Requirements.PackageRequirementKind.DotnetCliTool

    updated.GetPackage(Constants.MainDependencyGroup, tool).Kind
    |> shouldEqual Requirements.PackageRequirementKind.Package

[<TestCase("major")>]
[<TestCase("minor")>]
[<TestCase("patch")>]
let ``should keep the clitool in the lock file when the update keeps a part of the version`` keep =
    let mode =
        match keep with
        | "major" -> SemVerUpdateMode.KeepMajor
        | "minor" -> SemVerUpdateMode.KeepMinor
        | _ -> SemVerUpdateMode.KeepPatch

    let deps = DependenciesFile.FromSource depsWithTool

    let lockFile =
        resolve deps (emptyLockFile ()) UpdateMode.UpdateAll SemVerUpdateMode.NoRestriction

    kindsOf lockFile |> shouldEqual expectedKinds

    resolve deps lockFile UpdateMode.UpdateAll mode
    |> kindsOf
    |> shouldEqual expectedKinds

[<Test>]
let ``should repair a lock file that lost its clitool`` () =
    let deps = DependenciesFile.FromSource depsWithTool

    let good =
        resolve deps (emptyLockFile ()) UpdateMode.UpdateAll SemVerUpdateMode.NoRestriction

    let broken =
        LockFile.Parse("", toLines (good.ToString().Replace(" - clitool: true", "")))

    kindsOf broken |> shouldNotEqual expectedKinds

    let repaired = resolve deps broken UpdateMode.Install SemVerUpdateMode.NoRestriction

    kindsOf repaired |> shouldEqual expectedKinds

let private installModes = [ UpdateMode.Install; UpdateMode.InstallGroup toolsGroup ]

let private lockWithoutCliTool =
    """

GROUP Tools
NUGET
  remote: https://api.nuget.org/v3/index.json
    dotnet-fake (5.0)
      FSharp.Core
    FSharp.Core (4.5.3)
"""

let private toolsVersions (lockFile: LockFile) =
    lockFile.GetGroup(toolsGroup).Resolution
    |> Seq.map (fun kv -> kv.Key.ToString(), kv.Value.Version.ToString())
    |> Seq.sort
    |> Seq.toList

let private depsWithRemoteFile =
    """source https://api.nuget.org/v3/index.json

group Tools
source https://api.nuget.org/v3/index.json
clitool dotnet-fake >= 5.0
nuget FSharp.Core
github owner/project:master folder/file.fs"""

// FSharp.Core is older than what dotnet-fake requires, as after `paket update FSharp.Core --version "== 4.5.3"`
let private lockWithRemoteFile =
    """

GROUP Tools
NUGET
  remote: https://api.nuget.org/v3/index.json
    dotnet-fake (5.0) - clitool: true
      FSharp.Core (>= 4.5.4)
    FSharp.Core (4.5.3)
GITHUB
  remote: owner/project
    folder/file.fs (commit1)
"""

/// The resolver would take newer versions, and fail on the sha1 of the remote file.
let private shouldRepairOnlyTheKind updateMode (deps: string) (brokenLock: string) (expectedLock: string) =
    let broken = LockFile.Parse("", toLines brokenLock)
    let expected = LockFile.Parse("", toLines expectedLock)

    let repaired =
        resolve (DependenciesFile.FromSource deps) broken updateMode SemVerUpdateMode.NoRestriction

    repaired.ToString() |> shouldEqual (expected.ToString())

[<TestCaseSource(nameof installModes)>]
let ``should put back the clitool without resolving the group again`` (updateMode: UpdateMode) =
    shouldRepairOnlyTheKind
        updateMode
        depsWithRemoteFile
        (lockWithRemoteFile.Replace(" - clitool: true", ""))
        lockWithRemoteFile

[<TestCaseSource(nameof installModes)>]
let ``should remove the clitool without resolving the group again`` (updateMode: UpdateMode) =
    shouldRepairOnlyTheKind
        updateMode
        (depsWithRemoteFile.Replace("clitool", "nuget"))
        lockWithRemoteFile
        (lockWithRemoteFile.Replace(" - clitool: true", ""))

[<TestCaseSource(nameof installModes)>]
let ``should update the clitool when it is repaired and its locked version is not valid`` (updateMode: UpdateMode) =
    let deps = DependenciesFile.FromSource(depsWithTool.Replace(">= 5.0", ">= 5.0.1"))
    let broken = LockFile.Parse("", toLines lockWithoutCliTool)

    let repaired = resolve deps broken updateMode SemVerUpdateMode.NoRestriction

    repaired.GetGroup(toolsGroup).Resolution.[tool].Kind
    |> shouldEqual ResolvedPackageKind.DotnetCliTool

    toolsVersions repaired
    |> shouldEqual [ "FSharp.Core", "4.5.4"; "dotnet-fake", "5.0.1" ]

[<Test>]
let ``should keep the clitool when a package is both a clitool and a nuget of the group`` () =
    let deps =
        DependenciesFile.FromSource
            """source https://api.nuget.org/v3/index.json
nuget dotnet-fake
clitool dotnet-fake"""

    let lockFile =
        resolve deps (emptyLockFile ()) UpdateMode.UpdateAll SemVerUpdateMode.NoRestriction

    kindsOf lockFile |> shouldEqual [ "Main", ResolvedPackageKind.DotnetCliTool ]

    let installed =
        resolve deps lockFile UpdateMode.Install SemVerUpdateMode.NoRestriction

    installed.ToString() |> shouldEqual (lockFile.ToString())

[<Test>]
let ``should warn when a group with a condition has a clitool`` () =
    let warningsOf source =
        collectWarnings (fun () -> InstallProcess.warnAboutIgnoredConditions (DependenciesFile.FromSource source))
        |> snd

    let withCondition =
        depsWithTool.Replace("group Tools", "group Tools\ncondition: LEGACY")

    match warningsOf withCondition with
    | [ warning ] -> warning |> shouldContainText "group Tools doesn't apply to its clitool packages"
    | warnings -> failwithf "expected one warning, got %A" warnings

    warningsOf depsWithTool |> shouldEqual []
    warningsOf (withCondition.Replace("clitool", "nuget")) |> shouldEqual []
