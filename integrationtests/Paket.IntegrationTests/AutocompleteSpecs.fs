module Paket.IntegrationTests.AutocompleteSpecs

open System
open NUnit.Framework
open FsUnit
open System
open System.IO
open System.Diagnostics
open System.IO.Compression
open Paket
open Paket.PackageSources

[<Test>]
let ``#1298 should autocomplete for dapper on local feed`` () =
    let result =
        Dependencies.FindPackagesByName(
            [
                PackageSource.LocalNuGet(Path.Combine(originalScenarioPath "i001219-props-files", "nuget_repo"), None)
            ],
            "dapp"
        )

    result |> shouldContain "Dapper"
    result |> shouldNotContain "dapper"

[<Test>]
let ``#1298 should autocomplete for fake on local feed`` () =
    let result =
        Dependencies.FindPackagesByName(
            [
                PackageSource.LocalNuGet(Path.Combine(originalScenarioPath "i001219-props-files", "nuget_repo"), None)
            ],
            "fake"
        )

    result |> shouldContain "FAKE.Core"
    result |> shouldNotContain "Dapper"
    result |> shouldNotContain "dapper"

[<Test>]
let ``#1298 should autocomplete versions for FAKE on NuGet3`` () =
    let result =
        Dependencies.FindPackageVersions("", [ PackageSource.NuGetV3Source Constants.DefaultNuGetV3Stream ], "fake")

    result |> shouldContain "2.6.15"
    result |> shouldContain "4.14.9"
    result.Length |> shouldEqual 1000
    result |> shouldNotContain "FAKE.Core"

[<Test>]
let ``#1298 should autocomplete versions for dapper on local feed`` () =
    let result =
        Dependencies.FindPackageVersions(
            "",
            [
                PackageSource.LocalNuGet(
                    DirectoryInfo(Path.Combine(originalScenarioPath "i001219-props-files", "nuget_repo")).FullName,
                    None
                )
            ],
            "Dapper"
        )

    result |> shouldEqual [| "1.42.0"; "1.40" |]

[<Test>]
let ``#4243 should autocomplete on a local feed with a folder per package and version`` () =
    // In the layout that `dotnet nuget push` writes, a .nuspec and a .nupkg.sha512 file sit next to
    // the .nupkg, and only the .nupkg is a package.
    let feed =
        Path.Combine(originalScenarioPath "i004243-find-packages-local-feed", "nuget_repo")

    let source = PackageSource.LocalNuGet(feed, None)

    Dependencies.FindPackagesByName([ source ], "multi")
    |> shouldEqual [ "MultiTarget" ]
    // The file names are in lowercase, and the search ignores the case, as on nuget.org.
    Dependencies.FindPackagesByName([ source ], "MultiTarget")
    |> shouldEqual [ "MultiTarget" ]
    // Only the .nupkg.sha512 file has this text, so the check doesn't depend on the order in which
    // the file system lists the files.
    Dependencies.FindPackagesByName([ source ], "sha512") |> shouldEqual []

[<Test>]
let ``should autocomplete on a local feed whose file names have uppercase letters`` () =
    // The search ignores the case of the file names, as of the search text.
    let feed = Path.Combine(originalScenarioPath "i001219-props-files", "nuget_repo")

    let result =
        Dependencies.FindPackagesByName([ PackageSource.LocalNuGet(feed, None) ], "multi")

    result |> shouldEqual [ "MultiTarget" ]

[<Test>]
let ``#4243 should autocomplete on a local feed relative to the given root`` () =
    let root = originalScenarioPath "i004243-find-packages-local-feed"

    let result =
        Dependencies.FindPackagesByName(root, [ PackageSource.LocalNuGet("nuget_repo", None) ], "multi")

    result |> shouldEqual [ "MultiTarget" ]

[<Test>]
let ``#4243 should autocomplete on a local feed in the home directory`` () =
    let feed =
        Path.Combine(originalScenarioPath "i004243-find-packages-local-feed", "nuget_repo")

    let relative = Path.GetRelativePath(Utils.GetHomeDirectory(), feed)
    Assume.That(not (Path.IsPathRooted relative), "The feed is on another drive than the home directory")
    let source = PackageSource.Parse("source ~/" + relative)
    let result = Dependencies.FindPackagesByName([ source ], "multi")
    result |> shouldEqual [ "MultiTarget" ]
