module Paket.LockFile.QuerySpecs

open Paket
open NUnit.Framework
open FsUnit
open TestHelpers
open Paket.Domain
open Paket.Requirements


let isDependencyOf (lockFile: LockFile, dependentPackage, (group, package)) =
    lockFile.GetAllDependenciesOf((group, package, "test")).Contains dependentPackage

let data =
    """NUGET
  remote: https://www.nuget.org/api/v2
  specs:
    Castle.Windsor (2.1)
    Castle.Windsor-log4net (3.3)
      Castle.Windsor (>= 2.0)
      log4net (>= 1.0)
    Rx-Core (2.1)
    Rx-Main (2.0)
      Rx-Core (>= 2.1)
    log (1.2)
    log4net (1.1)
      log (>= 1.0)
GITHUB
  remote: fsharp/FAKE
  specs:
    src/app/FAKE/Cli.fs (7699e40e335f3cc54ab382a8969253fecc1e08a9)
    src/app/Fake.Deploy.Lib/FakeDeployAgentHelper.fs (Globbing)
"""

let lockFile = LockFile.Parse("Test", toLines data)


[<Test>]
let ``should detect itself as dependency`` () =
    isDependencyOf (lockFile, PackageName "Rx-Core", (Constants.MainDependencyGroup, PackageName "Rx-Core"))
    |> shouldEqual true

[<Test>]
let ``should detect direct dependencies`` () =
    isDependencyOf (lockFile, PackageName "Rx-Core", (Constants.MainDependencyGroup, PackageName "Rx-Main"))
    |> shouldEqual true

[<Test>]
let ``should detect transitive dependencies`` () =
    isDependencyOf (lockFile, PackageName "log", (Constants.MainDependencyGroup, PackageName "Castle.Windsor-log4net"))
    |> shouldEqual true

[<Test>]
let ``should detect when packages are unrelated`` () =
    isDependencyOf (lockFile, PackageName "log", (Constants.MainDependencyGroup, PackageName "Rx-Core"))
    |> shouldEqual false

[<Test>]
let ``should give actionable error message when package is missing from lock file in any group`` () =
    let ex =
        Assert.Throws<System.Exception>(fun () ->
            lockFile.GetAllDependenciesOf(Constants.MainDependencyGroup, PackageName "DoesNotExist", "test")
            |> ignore
        )

    ex.Message.Contains "paket install" |> shouldEqual true
    ex.Message.Contains "paket update" |> shouldEqual true

let hullLockFile =
    LockFile.Parse(
        "Test",
        toLines
            """NUGET
  remote: https://api.nuget.org/v3/index.json
    Argu (4.2.1)
      FSharp.Core (>= 3.1.2)
    FSharp.Core (3.1.2.5)
      System.ValueTuple (>= 4.4)
    System.ValueTuple (4.4)
"""
    )

let hullSettingsFor targetProfile referencesFileContent packageName =
    let referencesFile = ReferencesFile.FromLines(toLines referencesFileContent)

    let hull, _ =
        hullLockFile.GetOrderedPackageHull(Constants.MainDependencyGroup, referencesFile, targetProfile)

    hull
    |> List.pick (fun ((_, name), settings: PackageInstallSettings, _) ->
        if name = PackageName packageName then
            Some settings.Settings
        else
            None
    )

let hullSettingsOf referencesFileContent packageName =
    hullSettingsFor None referencesFileContent packageName

[<Test>]
let ``should keep the settings of paket.references for a package that another package of paket.references depends on``
    ()
    =
    let settings =
        hullSettingsOf
            """Argu
FSharp.Core copy_local: false, import_targets: false, content: none
  alias FSharp.Core.dll Core"""
            "FSharp.Core"

    settings.CopyLocal |> shouldEqual (Some false)
    settings.ImportTargets |> shouldEqual (Some false)
    settings.OmitContent |> shouldEqual (Some ContentCopySettings.Omit)
    settings.Aliases |> shouldEqual (Map.ofList [ "FSharp.Core.dll", "Core" ])

[<Test>]
let ``should not give a package of paket.references the settings of another package of paket.references that depends on it``
    ()
    =
    let settings =
        hullSettingsOf
            """Argu copy_local: false
FSharp.Core"""
            "FSharp.Core"

    settings.CopyLocal |> shouldEqual None

[<Test>]
let ``should give a package that only a package of paket.references depends on the settings of that package`` () =
    let settings = hullSettingsOf "Argu copy_local: false" "FSharp.Core"

    settings.CopyLocal |> shouldEqual (Some false)

[<Test>]
let ``should give a package that only a package of paket.references depends on the settings of that package, not those of another package of paket.references that depends on it``
    ()
    =
    let settings =
        hullSettingsOf
            """Argu copy_local: false
FSharp.Core"""
            "System.ValueTuple"

    settings.CopyLocal |> shouldEqual None

[<Test>]
let ``should give a package of paket.references excluded for the target framework the settings of another package of paket.references that depends on it``
    ()
    =
    let net462 =
        TargetProfile.SinglePlatform(FrameworkIdentifier.DotNetFramework FrameworkVersion.V4_6_2)

    // its own line is filtered out for net462: it comes through Argu, with the settings of Argu
    let settings =
        hullSettingsFor
            (Some net462)
            """Argu copy_local: false
FSharp.Core framework: net8.0"""
            "FSharp.Core"

    settings.CopyLocal |> shouldEqual (Some false)
