module Paket.InstallModel.PassedOnPackagesSpecs

open Paket
open Paket.Domain
open NUnit.Framework
open FsUnit
open TestHelpers

let private lockFile =
    LockFile.Parse(
        "paket.lock",
        toLines
            """NUGET
  remote: https://api.nuget.org/v3/index.json
    NETStandard.Library (1.6.1)
      System.Net.Http (>= 4.3)
    System.Buffers (4.6.1)
    System.Collections.Immutable (9.0.2)
      System.Memory (>= 4.6)
      System.Runtime.CompilerServices.Unsafe (>= 6.1)
    System.Formats.Asn1 (9.0.2)
      System.Memory (>= 4.6)
      System.ValueTuple (>= 4.6) - restriction: == net48
    System.Memory (4.6.3)
      System.Buffers (>= 4.6)
      System.Runtime.CompilerServices.Unsafe (>= 6.1)
    System.Net.Http (4.3.4)
    System.Runtime.CompilerServices.Unsafe (6.1.2)
    System.Text.Json (9.0.2) - copy_local: true
      System.Buffers (>= 4.6)
    System.ValueTuple (4.6.1) - restriction: == net48
"""
    )

let private net48 =
    TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V4_8)

let private netstandard20 =
    TargetProfile.SinglePlatform(DotNetStandard DotNetStandardVersion.V2_0)

let private passedOn references declaredProfiles =
    RestoreProcess.passedOnPackages
        lockFile
        Constants.MainDependencyGroup
        (ReferencesFile.FromLines(toLines references))
        declaredProfiles
    |> snd
    |> Set.map (fun (p: PackageName) -> p.ToString())

[<Test>]
let ``passes on the packages written without copy_local and their dependencies`` () =
    passedOn "System.Memory" [ netstandard20 ]
    |> shouldEqual (set [ "System.Buffers"; "System.Memory"; "System.Runtime.CompilerServices.Unsafe" ])

[<Test>]
let ``passes on no package written with copy_local true, even as a dependency of a package that it passes on`` () =
    let references =
        """System.Collections.Immutable copy_local: true
System.Memory
System.Runtime.CompilerServices.Unsafe copy_local: true
"""

    passedOn references [ netstandard20 ]
    |> shouldEqual (set [ "System.Buffers"; "System.Memory" ])

[<Test>]
let ``passes on a package written with copy_local false only as a dependency of a package that it passes on`` () =
    passedOn "System.Memory copy_local: false" [ netstandard20 ]
    |> shouldEqual Set.empty

    let references =
        """System.Collections.Immutable
System.Memory copy_local: false
"""

    passedOn references [ netstandard20 ]
    |> shouldEqual (
        set [
            "System.Buffers"
            "System.Collections.Immutable"
            "System.Memory"
            "System.Runtime.CompilerServices.Unsafe"
        ]
    )

[<Test>]
let ``passes on the dependencies written without copy_local of a package that it doesn't pass on`` () =
    // System.Text.Json has copy_local: true in paket.dependencies, but not System.Buffers, which System.Memory also
    // brings to the group
    passedOn "System.Text.Json" [ netstandard20 ]
    |> shouldEqual (set [ "System.Buffers" ])

    // NETStandard.Library, which the restore doesn't write
    passedOn "NETStandard.Library" [ netstandard20 ]
    |> shouldEqual (set [ "System.Net.Http" ])

[<Test>]
let ``passes on no package that the restore doesn't write for the profile, even under one that it passes on`` () =
    // NuGet gives System.ValueTuple to a project for net48 that references a netstandard2.0 one, but resolves it
    // itself, at the lowest version that System.Formats.Asn1 allows
    passedOn "System.Formats.Asn1" [ netstandard20 ]
    |> shouldEqual (
        set [
            "System.Buffers"
            "System.Formats.Asn1"
            "System.Memory"
            "System.Runtime.CompilerServices.Unsafe"
        ]
    )

    passedOn "System.Formats.Asn1" [ net48 ]
    |> shouldEqual (
        set [
            "System.Buffers"
            "System.Formats.Asn1"
            "System.Memory"
            "System.Runtime.CompilerServices.Unsafe"
            "System.ValueTuple"
        ]
    )

[<Test>]
let ``passes on a package of the lock file only for the declared profiles that its restrictions match`` () =
    passedOn "System.ValueTuple" [ netstandard20 ] |> shouldEqual Set.empty

    passedOn "System.ValueTuple" [ netstandard20; net48 ]
    |> shouldEqual (set [ "System.ValueTuple" ])

    // without a declared profile, the restrictions are not checked
    passedOn "System.ValueTuple" [] |> shouldEqual (set [ "System.ValueTuple" ])

[<Test>]
let ``a package that paket.references lists twice in the group counts once`` () =
    let references =
        """System.Memory
group Test
System.Buffers
group Main
System.Memory
"""

    passedOn references [ netstandard20 ]
    |> shouldEqual (set [ "System.Buffers"; "System.Memory"; "System.Runtime.CompilerServices.Unsafe" ])

[<Test>]
let ``a package that paket.references lists twice in the group counts from a line that matches the profile`` () =
    // the first line is restricted to net8.0: the restore writes System.Memory for net48 from the second one, as the
    // hull reads only the lines that match the profile
    let references =
        """System.Memory framework: net8.0
group Test
System.Buffers
group Main
System.Memory
"""

    passedOn references [ net48 ]
    |> shouldEqual (set [ "System.Buffers"; "System.Memory"; "System.Runtime.CompilerServices.Unsafe" ])
