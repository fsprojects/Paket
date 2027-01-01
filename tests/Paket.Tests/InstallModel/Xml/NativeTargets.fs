module Paket.InstallModel.Xml.NativeTargetsSpecs

open System.IO
open System.Text
open System.Xml
open Paket
open NUnit.Framework
open FsUnit
open Paket.TestHelpers
open Paket.Domain
open Paket.Requirements

let private rootFiles = [ "build/Pkg.props"; "build/Pkg.targets" ]
let private nativeFiles = [ "build/native/Pkg.props"; "build/native/Pkg.targets" ]
let private net45Files = [ "build/net45/Pkg.targets" ]

/// The files of the package that Paket imports in a project with the given file name, and the
/// values of the properties that select the files of a framework
let private getImports projectFileName files =
    ensureDir ()

    let model =
        createInstallModelFromLibs (
            PackageName "Pkg",
            SemVer.Parse "1.0.0",
            InstallModelKind.Package,
            FrameworkRestriction.NoRestriction,
            [],
            files
            |> List.map (fun file -> "../Pkg/" + file)
            |> Paket.InstallModel.ProcessingSpecs.fromLegacyList "../Pkg/",
            [],
            Nuspec.All
        )

    let xml =
        """<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003"></Project>"""

    use stream = new MemoryStream(Encoding.UTF8.GetBytes xml)
    let project = ProjectFile.loadFromStream projectFileName stream

    let ctx =
        project.GenerateXml(
            model,
            System.Collections.Generic.HashSet<_>(),
            Map.empty,
            None,
            Some true,
            None,
            true,
            KnownTargetProfiles.AllProfiles,
            None
        )

    let imports =
        [
            yield! ctx.GlobalPropsNodes
            yield! ctx.GlobalTargetsNodes
            yield! ctx.FrameworkSpecificPropsNodes
            yield! ctx.FrameworkSpecificTargetsNodes
        ]
        |> List.map (fun (node: XmlElement) ->
            let path = node.GetAttribute("Project").Replace('\\', '/')
            path.Substring(path.IndexOf "build/")
        )
        |> List.sort

    let properties = [
        for property in ctx.FrameworkSpecificPropertyChooseNode.SelectNodes "*/*/*" do
            property.InnerText.Replace('\\', '/')
    ]

    imports, properties

[<Test>]
let ``#4304 a C++ project imports build/native instead of the files directly in build`` () =
    getImports "a.vcxproj" (rootFiles @ nativeFiles)
    |> shouldEqual (nativeFiles, List.empty<string>)

[<Test>]
let ``#4304 a C++ project imports only build/native next to the files of another framework`` () =
    getImports "a.vcxproj" (rootFiles @ net45Files @ nativeFiles)
    |> shouldEqual (nativeFiles, List.empty<string>)

[<Test>]
let ``#4304 a C++ project imports the files directly in build without build/native`` () =
    getImports "a.vcxproj" rootFiles |> shouldEqual (rootFiles, List.empty<string>)

[<Test>]
let ``#4304 a C++ project imports the files directly in build when build/native has none to import`` () =
    getImports "a.vcxproj" (rootFiles @ [ "build/native/readme.txt" ])
    |> shouldEqual (rootFiles, List.empty<string>)

[<Test>]
let ``#4304 a C++ project imports the files directly in build next to a folder that isn't only native`` () =
    getImports "a.vcxproj" (rootFiles @ [ "build/net45+native/Pkg.targets" ])
    |> shouldEqual (
        [
            "build/$(__paket__Pkg_targets).targets"
            "build/Pkg.props"
            "build/Pkg.targets"
        ],
        [ "net45+native/Pkg" ]
    )

[<Test>]
let ``#4304 a .NET project imports build/native and the files directly in build`` () =
    getImports "a.csproj" (rootFiles @ nativeFiles)
    |> shouldEqual (rootFiles @ nativeFiles, List.empty<string>)

[<Test>]
let ``#4304 a .NET project imports build/native without files directly in build`` () =
    getImports "a.csproj" nativeFiles
    |> shouldEqual (nativeFiles, List.empty<string>)
