module Paket.ExtractPackageSpecs

open System.IO
open Paket
open NUnit.Framework
open FsUnit
open System
open System.Net
open Domain
open TestHelpers

[<Test>]
let ``should report blocked download`` () =
    ensureDir ()
    let di = Path.Combine(Path.GetTempPath(), "PaketTests/Extract")

    if Directory.Exists di then
        Directory.Delete(di, true)

    Directory.CreateDirectory(di) |> ignore
    let fileName = Path.Combine(di, "FSharp.Data.nupkg")
    File.Copy(__SOURCE_DIRECTORY__ + @"/../Nuspec/FSharp.Data.nuspec", fileName)

    try
        NuGetCache.ExtractPackage(fileName, di, PackageName "FSharp.Data", SemVer.Parse("0.1.1"), true)
        |> Async.RunSynchronously
    with exn ->
        exn.Message
    |> fun error -> error.Contains("firewall") |> shouldEqual true

[<Test>]
let ``should use lowercase prerelease versions in NuGet cache paths like NuGet does`` () =
    let name = PackageName "Contoso.Lib"
    let version = SemVer.Parse "0.1.0-Xyz.1"
    let folder = NuGetCache.GetTargetUserFolder name version

    Path.GetFileName folder |> shouldEqual "0.1.0-xyz.1"

    NuGetCache.GetTargetUserNupkg name version
    |> shouldEqual (Path.Combine(folder, "contoso.lib.0.1.0-xyz.1.nupkg"))

    Path.GetFileName(NuGetCache.GetTargetUserToolsFolder name version)
    |> shouldEqual "0.1.0-xyz.1"
