module Paket.IntegrationTests.RestoreSpec

open System
open System.IO
open NUnit.Framework
open FsUnit
open Paket
open Paket.Utils

[<Test>]
let ``#3608 dotnet build should work with unparsable cache`` () =
    let project = "console"
    let scenario = "i003608-invalid-cache"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ project
    // Build should work immediately (and call 'paket restore')
    directDotnet true (sprintf "build %s.fsproj" project) wd |> ignore

[<Test>]
[<Ignore("the second restore still reports mismatching hashes and does a full restore, see #4346")>]
let ``#2684 Paket should not be called the second time in msbuild (Restore Performance)`` () =
    // NOTE: This test also ensure that FAKE can be used without paket on the CI server, see https://github.com/fsharp/FAKE/issues/2348
    let project = "console"
    let scenario = "i002684-fast-restore"
    use __ = prepareSdk scenario

    let wd = (scenarioTempPath scenario) @@ project
    // first call paket restore (to restore and to extract the targets file as well as emulate a "full" restore)
    directPaket "restore" scenario |> ignore
    // second time no more paket calls should be required (as we already did a full restore)
    directDotnetEx [ "PAKET_ERROR_ON_MSBUILD_EXEC", "true" ] true (sprintf "restore %s.fsproj" project) wd
    |> ignore
    // make sure it builds as well (checks if restore-targets contains syntax errors)
    directDotnet true (sprintf "build %s.fsproj" project) wd |> ignore

[<Test>]
let ``#2496 Paket fails on projects that target multiple frameworks`` () =
    let project = "EmptyTarget"
    let scenario = "i002496"
    use __ = prepareSdk scenario

    let wd = (scenarioTempPath scenario) @@ project
    directDotnet true (sprintf "restore %s.csproj" project) wd |> ignore

[<Test>]
let ``#3527 BaseIntermediateOutputPath`` () =
    let project = "project"
    let scenario = "i003527"
    use __ = prepareSdk scenario

    let wd = (scenarioTempPath scenario) @@ project
    directDotnet true (sprintf "restore %s.fsproj" project) wd |> ignore

    let defaultObjDir =
        DirectoryInfo(Path.Combine(scenarioTempPath scenario, project, "obj"))

    let customObjDir =
        DirectoryInfo(Path.Combine(scenarioTempPath scenario, project, "obj", "custom"))

    defaultObjDir.GetFiles() |> shouldBeEmpty
    customObjDir.GetFiles().Length |> shouldBeGreaterThan 0

[<Test>]
let ``#4333 paket.lock content change invalidates per-project restore skip`` () =
    // Step 2a's "skip per-project restore" optimisation only invalidates on
    // paket.references content change. When a merge bumps a transitive
    // package version, paket.lock/paket.resolved change but paket.references
    // does not, and (with BaseIntermediateOutputPath redirected) the
    // platform-specific obj/<rid>/<proj>.fsproj.paket.props is left stale —
    // NuGet then resolves to the previous version forever. This test pins
    // the lock-content invalidation that fixes that case.
    let project = "project"
    let scenario = "i4333-lock-content-invalidates-project-props"
    use __ = prepareSdk scenario

    let wd = (scenarioTempPath scenario) @@ project

    // Set up steady state with an initial dotnet restore. This drives
    // MSBuild's PaketRestore target which writes platform-specific
    // obj/custom/<proj>.fsproj.<tfm>.paket.resolved (paket-CLI on its own
    // doesn't know about BaseIntermediateOutputPath).
    directDotnet true (sprintf "restore %s.fsproj" project) wd |> ignore

    // Sanity: in steady state, dotnet restore does not invoke per-project
    // paket restore. PAKET_ERROR_ON_MSBUILD_EXEC=true would error if it did.
    // (Mirrors the assertion in #2684 fast-restore.)
    directDotnetEx [ "PAKET_ERROR_ON_MSBUILD_EXEC", "true" ] true (sprintf "restore %s.fsproj" project) wd
    |> ignore

    // Mutate paket.lock content (simulates a merge that bumps a transitive
    // version while paket.references stays unchanged — the case Step 2a's
    // hash-based skip misses).
    let lockPath = (scenarioTempPath scenario) @@ "paket.lock"

    File.AppendAllText(
        lockPath,
        Environment.NewLine
        + "// trivial content change to invalidate lock hash"
        + Environment.NewLine
    )

    // The next dotnet restore should now detect the lock-content change and
    // request a per-project restore. PAKET_ERROR_ON_MSBUILD_EXEC=true causes
    // that to fail with a message identifying the reason.
    let failure =
        Assert.Throws<ProcessFailedWithExitCode>(fun () ->
            directDotnetEx [ "PAKET_ERROR_ON_MSBUILD_EXEC", "true" ] true (sprintf "restore %s.fsproj" project) wd
            |> ignore
        )

    let message = failure.ToString()

    Assert.IsTrue(
        message.Contains "paket.lock content changed",
        sprintf "expected the restore to fail with a 'paket.lock content changed' reason, got:\n%s" message
    )

[<Test>]
let ``#3000-a dotnet restore`` () =
    let scenario = "i003000-netcoreapp2"
    let projectName = "c1"
    let packageName = "AutoMapper"
    let workingDir = scenarioTempPath scenario
    let projectDir = workingDir @@ projectName

    [ packageName; (packageName.ToLower()) ] |> Seq.iter clearPackage

    use __ = prepareSdk scenario
    directDotnet false "restore" projectDir |> ignore
    directDotnet false "build --no-restore" projectDir |> ignore

[<Test>]
let ``#3012 Paket restore silently fails when TargetFramework(s) are specified in Directory.Build.props and not csproj``
    ()
    =
    let scenario = "i003012"
    let projectName = "dotnet"
    let packageName = "AutoMapper"
    let workingDir = scenarioTempPath scenario
    let projectDir = workingDir @@ projectName

    [ packageName; (packageName.ToLower()) ] |> Seq.iter clearPackage

    use __ = prepareSdk scenario
    directPaket "install" scenario |> ignore
    directDotnet false "build" projectDir |> ignore

[<Test>]
let ``#3410 Paket restore fails when obj files are readonly`` () =
    if not isWindows then
        Assert.Ignore "read-only filesystem entries are really only a Windows thing"

    let scenario = "i003410-readonly-obj"
    let projectName = "dotnet"
    let packageName = "AutoMapper"
    let workingDir = scenarioTempPath scenario
    let projectDir = workingDir @@ projectName

    [ packageName; (packageName.ToLower()) ] |> Seq.iter clearPackage

    use __ = prepareSdk scenario

    let referencesFile = FileInfo(projectDir @@ "paket.references")

    let cachedReferencesFile =
        FileInfo(projectDir @@ "obj" @@ "dotnet.csproj.paket.references.cached")

    cachedReferencesFile.Directory.Create()
    cachedReferencesFile.FullName |> referencesFile.CopyTo |> ignore
    cachedReferencesFile.IsReadOnly <- true

    try
        directDotnet false "restore" projectDir |> ignore
        directDotnet false "build" projectDir |> ignore
    finally
        cachedReferencesFile.IsReadOnly <- false

let private excludeAssetsForFSharpCore (propsPath: string) =
    let propsXml = System.Xml.Linq.XDocument.Load propsPath

    let fsharpCorePackageRef =
        propsXml.Descendants()
        |> Seq.find (fun elem -> elem.Name.LocalName = "PackageReference")

    let excludeAssets =
        fsharpCorePackageRef.Elements()
        |> Seq.find (fun elem -> elem.Name.LocalName = "ExcludeAssets")

    excludeAssets.Value.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries)

[<Test>]
let ``Restore flows through content none to PackageReference`` () =
    let scenario = "packageref-specs" @@ "omit_content"
    let workingDir = scenarioTempPath scenario
    let projectName = "test"
    use __ = prepareSdk scenario
    directPaket "restore" scenario |> ignore
    directDotnet false "restore" workingDir |> ignore
    let paketProps = workingDir @@ "obj" @@ sprintf "%s.fsproj.paket.props" projectName
    excludeAssetsForFSharpCore paketProps |> shouldEqual [| "contentFiles" |]

[<Test>]
let ``Restore flows through copy_local false to PackageReference`` () =
    let scenario = "packageref-specs" @@ "copy_local_false"
    let workingDir = scenarioTempPath scenario
    let projectName = "test"
    use __ = prepareSdk scenario
    directPaket "restore" scenario |> ignore
    directDotnet false "restore" workingDir |> ignore
    let paketProps = workingDir @@ "obj" @@ sprintf "%s.fsproj.paket.props" projectName
    excludeAssetsForFSharpCore paketProps |> shouldEqual [| "runtime" |]

[<Test>]
let ``Restore flows through import_targets false to PackageReference`` () =
    let scenario = "packageref-specs" @@ "import_targets_false"
    let workingDir = scenarioTempPath scenario
    let projectName = "test"
    use __ = prepareSdk scenario
    directPaket "restore" scenario |> ignore
    directDotnet false "restore" workingDir |> ignore
    let paketProps = workingDir @@ "obj" @@ sprintf "%s.fsproj.paket.props" projectName

    excludeAssetsForFSharpCore paketProps
    |> shouldEqual [| "build"; "buildMultitargeting"; "buildTransitive" |]

/// integrationtests/Directory.Build.props adds a PackageReference to it in the projects of the scenarios
let private isReferenceAssemblies (package: string) =
    package.StartsWith "Microsoft.NETFramework.ReferenceAssemblies"

/// The packages that NuGet restored for each framework of the project, as "ID/version"
let private restoredPackages projectDir =
    use assets =
        Text.Json.JsonDocument.Parse(File.ReadAllText(projectDir @@ "obj" @@ "project.assets.json"))

    [
        for target in assets.RootElement.GetProperty("targets").EnumerateObject() ->
            target.Name,
            [
                for package in target.Value.EnumerateObject() do
                    if not (isReferenceAssemblies package.Name) then
                        package.Name
            ]
            |> List.sort
    ]
    |> List.sort

let private nu1510Warnings messages =
    messages
    |> Seq.map OutputMsg.getMessage
    |> Seq.filter (fun msg -> msg.Contains "NU1510")
    |> Seq.toList

/// The packages that NuGet received as a PackageReference for each framework of the project
let private directDependencies projectDir =
    use assets =
        Text.Json.JsonDocument.Parse(File.ReadAllText(projectDir @@ "obj" @@ "project.assets.json"))

    [
        for framework in assets.RootElement.GetProperty("project").GetProperty("frameworks").EnumerateObject() ->
            framework.Name,
            [
                for package in framework.Value.GetProperty("dependencies").EnumerateObject() do
                    if not (isReferenceAssemblies package.Name) then
                        package.Name
            ]
            |> List.sort
    ]
    |> List.sort

// PruningTest.Library depends on System.Memory, which the framework provides on net10.0, and on PruningTest.Dependency
[<Test>]
let ``#4307 restore keeps the transitive packages that the framework provides without NU1510`` () =
    let scenario = "i004307-nu1510-transitive"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ "single"

    directDotnet true "restore single.csproj" wd |> nu1510Warnings |> shouldEqual []

    directDependencies wd
    |> shouldEqual [
        "net10.0", [ "PruningTest.Dependency"; "PruningTest.Library"; "System.Memory" ]
    ]

    restoredPackages wd
    |> shouldEqual [
        "net10.0",
        [
            "PruningTest.Dependency/1.0.0"
            "PruningTest.Library/1.0.0"
            "System.Memory/4.6.3"
        ]
    ]

[<Test>]
let ``#4307 restore keeps the transitive packages that the framework provides without NU1510 in every framework`` () =
    let scenario = "i004307-nu1510-transitive"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ "multi"

    directDotnet true "restore multi.csproj" wd |> nu1510Warnings |> shouldEqual []

    directDependencies wd
    |> shouldEqual [
        "net10.0", [ "PruningTest.Dependency"; "PruningTest.Library"; "System.Memory" ]
        "net8.0", [ "PruningTest.Dependency"; "PruningTest.Library"; "System.Memory" ]
    ]

    restoredPackages wd
    |> shouldEqual [
        "net10.0",
        [
            "PruningTest.Dependency/1.0.0"
            "PruningTest.Library/1.0.0"
            "System.Memory/4.6.3"
        ]
        "net8.0",
        [
            "PruningTest.Dependency/1.0.0"
            "PruningTest.Library/1.0.0"
            "System.Memory/4.6.3"
        ]
    ]

/// The property PaketPropsLoaded, and the value of a metadata, as NoWarn, of each PackageReference item that
/// CollectPackageReferences gives, as NuGet reads them
let private packageReferenceMetadata (metadata: string) msbuildArgs projectDir =
    let output =
        directDotnet
            true
            (sprintf
                "msbuild %s -t:CollectPackageReferences -getItem:PackageReference -getProperty:PaketPropsLoaded"
                msbuildArgs)
            projectDir
        |> Seq.map OutputMsg.getMessage
        |> String.concat Environment.NewLine

    use result = Text.Json.JsonDocument.Parse output

    let paketPropsLoaded =
        result.RootElement.GetProperty("Properties").GetProperty("PaketPropsLoaded").GetString()

    let values =
        [
            for item in result.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray() do
                let package = item.GetProperty("Identity").GetString()

                if not (isReferenceAssemblies package) then
                    let value =
                        match item.TryGetProperty metadata with
                        | true, value -> value.GetString()
                        | _ -> ""

                    package, value
        ]
        |> List.sort

    paketPropsLoaded, values

/// The property PaketPropsLoaded, and the codes of the NoWarn of each PackageReference item, as a set
let private packageReferenceNoWarns msbuildArgs projectDir =
    let paketPropsLoaded, noWarns =
        packageReferenceMetadata "NoWarn" msbuildArgs projectDir

    paketPropsLoaded,
    noWarns
    |> List.map (fun (package, noWarn: string) ->
        package,
        noWarn.Split(';', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
        |> Set.ofArray
    )

[<Test>]
let ``#4307 design-time builds suppress NU1510 for the transitive packages only`` () =
    let scenario = "i004307-nu1510-transitive"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ "single"
    directDotnet true "restore single.csproj" wd |> ignore

    // In a design-time build, the PackageReference items come from the paket.props of the restore
    packageReferenceNoWarns "single.csproj -p:DesignTimeBuild=true" wd
    |> shouldEqual (
        "true",
        [
            "PruningTest.Dependency", set [ "NU1510" ]
            "PruningTest.Library", Set.empty
            "System.Memory", set [ "NU1510" ]
        ]
    )

// multi.csproj gives all its PackageReference items NoWarn="NU1603" with an ItemDefinitionGroup
let private noWarnsOfMulti = [
    "PruningTest.Dependency", set [ "NU1510"; "NU1603" ]
    "PruningTest.Library", set [ "NU1603" ]
    "System.Memory", set [ "NU1510"; "NU1603" ]
]

[<Test>]
let ``#4307 restore adds NU1510 to the NoWarn that the project gives the transitive packages`` () =
    let scenario = "i004307-nu1510-transitive"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ "multi"
    directDotnet true "restore multi.csproj" wd |> ignore

    for framework in [ "net8.0"; "net10.0" ] do
        packageReferenceNoWarns (sprintf "multi.csproj -p:TargetFramework=%s" framework) wd
        |> snd
        |> shouldEqual noWarnsOfMulti

[<Test>]
let ``#4307 design-time builds add NU1510 to the NoWarn that the project gives the transitive packages`` () =
    let scenario = "i004307-nu1510-transitive"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ "multi"
    directDotnet true "restore multi.csproj" wd |> ignore

    // In a design-time build, the PackageReference items come from the paket.props of the restore
    for framework in [ "net8.0"; "net10.0" ] do
        packageReferenceNoWarns (sprintf "multi.csproj -p:TargetFramework=%s -p:DesignTimeBuild=true" framework) wd
        |> shouldEqual ("true", noWarnsOfMulti)

// direct.csproj has System.Memory in its paket.references, and a ProjectReference to single.csproj, where it is transitive
[<Test>]
let ``#4307 restore warns NU1510 for a package of paket.references that the framework provides`` () =
    let scenario = "i004307-nu1510-transitive"
    use __ = prepareSdk scenario
    let wd = (scenarioTempPath scenario) @@ "direct"

    let warnings = directDotnet true "restore direct.csproj" wd |> nu1510Warnings

    let isNu1510OfSystemMemory (msg: string) =
        msg.Contains "direct.csproj : warning NU1510" && msg.Contains "System.Memory"

    if not (List.exists isNu1510OfSystemMemory warnings) then
        Assert.Fail(sprintf "expected NU1510 for System.Memory of direct.csproj, among the NU1510 warnings %A" warnings)
    // The warnings of a referenced project end with the restored project in brackets
    warnings
    |> List.filter (fun msg -> msg.Contains "single.csproj")
    |> shouldEqual []

[<Test>]
let ``Restore excludes the assets of each setting of a package that has several`` () =
    let scenario = "packageref-specs" @@ "combined_settings"
    use __ = prepareSdk scenario
    let wd = scenarioTempPath scenario
    directDotnet true "restore test.csproj" wd |> ignore

    // The exact value, so that an empty or a repeated entry shows
    let excludeAssets = [
        "FSharp.Core", "runtime;contentFiles;build;buildMultitargeting;buildTransitive"
    ]
    // In a build, the PackageReference items come from Paket.Restore.targets
    packageReferenceMetadata "ExcludeAssets" "test.csproj" wd
    |> snd
    |> shouldEqual excludeAssets
    // In a design-time build, they come from the paket.props of the restore
    packageReferenceMetadata "ExcludeAssets" "test.csproj -p:DesignTimeBuild=true" wd
    |> shouldEqual ("true", excludeAssets)

/// The full path of each item of the item types, as the evaluation of the project gives them
let private evaluatedItems (itemTypes: string list) project projectDir =
    let getItems = itemTypes |> List.map (sprintf "-getItem:%s") |> String.concat " "

    let output =
        directDotnet true (sprintf "msbuild %s %s" project getItems) projectDir
        |> Seq.map OutputMsg.getMessage
        |> String.concat Environment.NewLine

    use result = Text.Json.JsonDocument.Parse output
    let items = result.RootElement.GetProperty("Items")

    [
        for itemType in itemTypes ->
            itemType,
            [
                for item in items.GetProperty(itemType).EnumerateArray() -> item.GetProperty("FullPath").GetString()
            ]
    ]

// project.csproj is at the root of the scenario, next to its own Own.cs and to the packages folder where Paket extracts
// SourceFileTest.Package, whose targets add its SourceFileTest.cs to the compilation from the NuGet cache
[<Test>]
let ``#4291 build of a project next to the packages folder takes no item from it`` () =
    let scenario = "i004291-packages-folder-in-project"
    use __ = prepareSdk scenario
    let wd = scenarioTempPath scenario
    let packagesFolder = (wd @@ "packages") + string Path.DirectorySeparatorChar

    directDotnet true "build project.csproj" wd |> ignore

    // The file is in the packages folder, so that the checks below can't pass for nothing
    File.Exists(packagesFolder @@ "SourceFileTest.Package" @@ "build" @@ "SourceFileTest.cs")
    |> shouldEqual true

    let items = evaluatedItems [ "Compile"; "None" ] "project.csproj" wd

    // The project keeps its own files: the checks below would also pass if its whole folder was excluded
    let itemsOf itemType =
        items |> List.find (fun (t, _) -> t = itemType) |> snd

    itemsOf "Compile" |> shouldContain (wd @@ "Own.cs")
    itemsOf "None" |> shouldContain (wd @@ "paket.dependencies")

    [
        for itemType, paths in items do
            for path in paths do
                if path.StartsWith packagesFolder then
                    itemType, path
    ]
    |> shouldEqual []

    // SourceFileTest.cs is compiled once, from the NuGet cache by the targets of the package
    itemsOf "Compile"
    |> List.filter (fun p -> Path.GetFileName p = "SourceFileTest.cs")
    |> List.length
    |> shouldEqual 1

// Library.csproj is in the packages folder, as in a repository that keeps its projects in a folder named packages,
// with storage: none
[<Test>]
let ``#4291 a project in the packages folder keeps its own source files`` () =
    let scenario = "i004291-project-in-packages-folder"
    use __ = prepareSdk scenario
    let wd = scenarioTempPath scenario @@ "packages" @@ "Library"

    evaluatedItems [ "Compile" ] "Library.csproj" wd
    |> shouldEqual [ "Compile", [ wd @@ "Library.cs" ] ]

/// The errors that MSBuild logs, which are all that an IDE shows. The other messages would have the output of paket
/// even when no error has it.
let private msbuildErrors command workingDir =
    let failure =
        Assert.Throws<ProcessFailedWithExitCode>(fun () ->
            directDotnet false (command + " -tl:off -clp:ErrorsOnly") workingDir |> ignore
        )

    failure.ToString()

[<TestCase("false", "restore'")>]
[<TestCase("true", "--target-framework \"net10.0\"'")>]
let ``#4444 the error of a failed paket restore has the message of paket`` (disableGlobalRestore: string, command) =
    let scenario = "i004444-paket-error-in-msbuild"
    use __ = prepareSdk scenario
    let wd = scenarioTempPath scenario @@ "Library"
    File.WriteAllText(wd @@ "paket.references", "NotInLock")

    let errors =
        msbuildErrors (sprintf "restore Library.csproj -p:PaketDisableGlobalRestore=%s" disableGlobalRestore) wd

    errors |> shouldContainText "error PAKET0002"
    errors |> shouldContainText command
    errors |> shouldContainText "NotInLock"

[<TestCase("show-conditions -s")>]
[<TestCase("fix-nuspecs files")>]
let ``#4444 the error of a failed dotnet pack has the message of paket`` (command: string) =
    let scenario = "i004444-paket-error-in-msbuild"
    use __ = prepareSdk scenario
    let wd = scenarioTempPath scenario @@ "Library"
    directDotnet true "build Library.csproj -c Release" wd |> ignore

    let expected =
        if command = "show-conditions -s" then
            File.AppendAllText(scenarioTempPath scenario @@ "paket.dependencies", "\nnotakeyword\n")
            "notakeyword"
        else
            // after the restore of the pack, which would fail first
            File.WriteAllText(
                wd @@ "Directory.Build.targets",
                """<Project>
  <Target Name="BreakReferences" BeforeTargets="PaketOverrideNuspec">
    <WriteLinesToFile File="paket.references" Lines="NotInLock" Overwrite="true" />
  </Target>
</Project>"""
            )

            "NotInLock"

    let errors = msbuildErrors "pack Library.csproj -c Release --no-build" wd

    errors |> shouldContainText "error PAKET0002"
    errors |> shouldContainText command
    errors |> shouldContainText expected
