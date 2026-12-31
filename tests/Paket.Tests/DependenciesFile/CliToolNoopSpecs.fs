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
