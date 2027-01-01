module Paket.InstallModel.Xml.NativeAndManagedTargetsSpecs

open Paket
open NUnit.Framework
open FsUnit
open Paket.TestHelpers
open Paket.Domain
open Paket.Requirements

let private whenConditions (project: ProjectFile) =
    let model =
        createInstallModelFromLibs (
            PackageName "MyPackage",
            SemVer.Parse "1.0.0",
            InstallModelKind.Package,
            FrameworkRestriction.NoRestriction,
            [],
            [
                @"..\MyPackage\build\native\MyPackage.targets"
                @"..\MyPackage\build\netstandard2.0\MyPackage.targets"
            ]
            |> Paket.InstallModel.ProcessingSpecs.fromLegacyList @"..\MyPackage\",
            [],
            Nuspec.All
        )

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

    [
        for node in ctx.FrameworkSpecificPropertyChooseNode.ChildNodes -> node.Attributes.["Condition"].Value
    ]

[<Test>]
let ``native targets should not shadow managed targets in a managed project`` () =
    ensureDir ()

    let conditions =
        whenConditions (ProjectFile.TryLoad("./ProjectFile/TestData/Empty.fsprojtest").Value)

    conditions.Length |> shouldEqual 2
    conditions |> List.last |> shouldEqual "true"

[<Test>]
let ``native targets should stay first in a C++ project`` () =
    ensureDir ()

    let project = {
        (ProjectFile.TryLoad("./ProjectFile/TestData/Empty.fsprojtest").Value) with
            Language = ProjectLanguage.CPP
    }

    whenConditions project |> List.head |> shouldEqual "true"
