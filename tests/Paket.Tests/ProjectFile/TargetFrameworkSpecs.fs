module Paket.ProjectFile.TargetFrameworkSpecs

open Paket
open NUnit.Framework
open FsUnit
open Paket.TestHelpers

let portable =
    TargetProfile.FindPortable true [
        DotNetFramework FrameworkVersion.V4_5
        Windows WindowsVersion.V8
        WindowsPhone WindowsPhoneVersion.V8
        WindowsPhoneApp WindowsPhoneAppVersion.V8_1
    ]

let TestData: obj[][] = [|
    // project file name,
    //  expected TargetProfile
    //  expected TargetProfile.ToString
    //  expected TargetFramework
    [|
        "Project2.fsprojtest"
        (TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V4))
        "net40"
        (DotNetFramework FrameworkVersion.V4)
    |]
    [|
        "Empty.fsprojtest"
        (TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V4))
        "net40"
        (DotNetFramework FrameworkVersion.V4)
    |]
    [|
        "NewSilverlightClassLibrary.csprojtest"
        (TargetProfile.SinglePlatform(Silverlight SilverlightVersion.V5))
        "sl5"
        (Silverlight SilverlightVersion.V5)
    |]
    [|
        "FSharp.Core.Fluent-3.1.fsprojtest"
        portable
        "portable-net45+win8+wp8+wpa81"
        (DotNetFramework FrameworkVersion.V4_5)
    |]
    [|
        "MicrosoftNetSdkWithTargetFramework.csprojtest"
        (TargetProfile.SinglePlatform(DotNetStandard DotNetStandardVersion.V1_4))
        "netstandard1.4"
        (DotNetStandard DotNetStandardVersion.V1_4)
    |]
|]

[<Test>]
let ``should detect profile259`` () =
    portable
    |> shouldEqual (TargetProfile.PortableProfile PortableProfileType.Profile259)

[<Test>]
[<TestCaseSource("TestData")>]
let ``should detect the correct framework on test projects``
    projectFile
    expectedProfile
    expectedProfileString
    expectedTargetFramework
    =
    ensureDir ()
    let p = ProjectFile.TryLoad("./ProjectFile/TestData/" + projectFile).Value
    p.GetTargetProfiles() |> shouldEqual [ expectedProfile ]
    p.GetTargetProfiles().Head.ToString() |> shouldEqual expectedProfileString


let private sdkProject properties =
    let content =
        sprintf
            """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>%s</PropertyGroup>
</Project>"""
            properties

    ProjectFile.LoadFromString("Project.fsproj", content)

[<Test>]
let ``declares no target profile when the framework comes from Directory.Build.props`` () =
    let p = sdkProject ""
    p.GetDeclaredTargetProfiles() |> shouldEqual []

    p.GetTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V4) ]

[<Test>]
let ``declares no target profile when the framework is a property defined outside of the project file`` () =
    let p = sdkProject "<TargetFramework>$(DefaultTargetFramework)</TargetFramework>"
    p.GetDeclaredTargetProfiles() |> shouldEqual []

    p.GetTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V4) ]

[<Test>]
let ``ignores an empty entry of TargetFrameworks`` () =
    // the entry after the last separator is blank
    let p = sdkProject "<TargetFrameworks>net8.0; </TargetFrameworks>"

    p.GetDeclaredTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V8) ]

[<Test>]
let ``declares the target profile of the framework in the project file`` () =
    let p = sdkProject "<TargetFramework>net48</TargetFramework>"

    p.GetDeclaredTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework FrameworkVersion.V4_8) ]

[<TestCase("<TargetFramework>netstandard2.0</TargetFramework><TargetFrameworks>netstandard2.0;net45</TargetFrameworks>",
           "netstandard2.0")>]
[<TestCase("<TargetFramework></TargetFramework><TargetFrameworks>net472;net8.0</TargetFrameworks>", "net472;net8.0")>]
[<TestCase("<TargetFrameworks>net472;net8.0</TargetFrameworks>", "net472;net8.0")>]
let ``a build compiles TargetFramework when it is set, else TargetFrameworks``
    (properties: string)
    (frameworks: string)
    =
    // as the SDK, unlike the declared target profiles
    (sdkProject properties).GetBuildTargetProfiles "Debug" ""
    |> List.map string
    |> shouldEqual (List.ofArray (frameworks.Split ';'))

[<TestCase("Release", "netstandard2.0;net45;net47")>]
[<TestCase("release", "netstandard2.0;net45;net47")>]
[<TestCase("DotnetCore", "netstandard2.0")>]
let ``a build compiles the frameworks that the project file declares for its configuration``
    (configuration: string)
    (frameworks: string)
    =
    let p =
        sdkProject
            """<TargetFramework Condition=" '$(Configuration)' == 'DotnetCore' ">netstandard2.0</TargetFramework>
<TargetFrameworks Condition=" '$(Configuration)' == 'Debug' Or '$(Configuration)' == 'Release' ">netstandard2.0;net45;net47</TargetFrameworks>"""

    p.GetBuildTargetProfiles configuration ""
    |> List.map string
    |> shouldEqual (List.ofArray (frameworks.Split ';'))

[<TestCase("Release", "netstandard2.0;net461")>]
[<TestCase("Debug", "netstandard2.0")>]
let ``a build compiles the frameworks that a condition on its configuration sets in place of the others``
    (configuration: string)
    (frameworks: string)
    =
    let p =
        sdkProject
            """<TargetFrameworks>netstandard2.0</TargetFrameworks>
<TargetFrameworks Condition=" '$(Configuration)' == 'Release' ">netstandard2.0;net461</TargetFrameworks>"""

    p.GetBuildTargetProfiles configuration ""
    |> List.map string
    |> shouldEqual (List.ofArray (frameworks.Split ';'))
