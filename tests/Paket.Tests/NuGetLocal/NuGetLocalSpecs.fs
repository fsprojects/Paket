module Paket.NuGetLocalSpecs

open Paket.Domain
open NUnit.Framework
open FsUnit
open Paket.NuGetLocal
open Paket.NuGetCache
open System.IO


[<Test>]
let ``package file name split to id and version correctly`` () =
    [
        "package.1.2.3.nupkg", Some(PackageName "package", SemVer.Parse "1.2.3")
        "package.1.2.3-alpha2.nupkg", Some(PackageName "package", SemVer.Parse "1.2.3-alpha2")
        "package.name.with.dots.1.2.3-alpha2.nupkg",
        Some(PackageName "package.name.with.dots", SemVer.Parse "1.2.3-alpha2")
        "package.1.2.3.nupkg.back", None
        "package.name.without.version.nupkg", None
        "Some.2DBasic.5.5.3-alpha22191.nupkg", Some(PackageName "Some.2DBasic", SemVer.Parse "5.5.3-alpha22191")
        "package.1.2.3.symbols.nupkg", Some(PackageName "package", SemVer.Parse "1.2.3")
        "package.name.with.dots.1.2.3-alpha2.symbols.nupkg",
        Some(PackageName "package.name.with.dots", SemVer.Parse "1.2.3-alpha2")
    ]
    |> List.iter (fun (input, expectedResult) ->
        let actualResult = parsePackageInfoFromFileName input
        shouldEqual expectedResult actualResult
    )

[<Test>]
let ``package file picked up correctly`` () =
    [ // folder * inputPackageId * inputPackageVersion * expectedFileName
        "./NuGetLocal/case1", PackageName "package.name", SemVer.Parse "0.1.0-alpha2", "package.name.0.1.0-alpha2.nupkg"
        "./NuGetLocal/case2",
        PackageName "package.name",
        SemVer.Parse "0.1.0-alpha2",
        "package.name.0.1.0.0-alpha2.nupkg"

        "./NuGetLocal/case1", PackageName "package.name", SemVer.Parse "1.2", "package.name.1.2.0.nupkg"
        "./NuGetLocal/case1", PackageName "package.name", SemVer.Parse "0.1.2", "package.name.0.1.2.nupkg"

        "./NuGetLocal/case2", PackageName "package.name", SemVer.Parse "1.2", "package.name.1.2.0.0.nupkg"

        "./NuGetLocal",
        PackageName "package.in.nested.folder",
        SemVer.Parse "1.0",
        "package.in.nested.folder.1.0.0.nupkg"
    ]
    |> List.iter (fun (folder, packageId, packageVersion, expectedFileName) ->
        let actualResult = findLocalPackage folder packageId packageVersion
        shouldEqual expectedFileName actualResult.Name
    )

[<Test>]
let ``package id with a segment starting with a digit is found in a local feed`` () =
    let feed =
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()))

    try
        let nested = feed.CreateSubdirectory "nested"
        let fileName = "Some.2DBasic.5.5.3-alpha22191.nupkg"
        File.WriteAllText(Path.Combine(nested.FullName, fileName), "")

        let versions packageName =
            let request =
                getAllVersionsFromLocalPath (false, feed.FullName, PackageName packageName, None, feed.FullName)

            match request.DoRequest() |> Async.RunSynchronously with
            | SuccessVersionResponse versions -> versions
            | response -> failwithf "unexpected response %A" response

        versions "Some.2DBasic" |> shouldEqual [| "5.5.3-alpha22191" |]
        versions "Some" |> shouldEqual [||]

        let found =
            findLocalPackage feed.FullName (PackageName "Some.2DBasic") (SemVer.Parse "5.5.3-alpha22191")

        found.Name |> shouldEqual fileName
    finally
        feed.Delete true
