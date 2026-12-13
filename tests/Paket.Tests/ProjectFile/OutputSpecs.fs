module Paket.ProjectFile.OutputSpecs

open Paket
open NUnit.Framework
open FsUnit
open System.Xml
open System.Xml.Linq
open TestHelpers


[<Test>]
let ``should detect lib output type for Project1 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project1.fsprojtest").Value.OutputType
    |> shouldEqual ProjectOutputType.Library

[<Test>]
let ``should detect exe output type for Project2 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project2.fsprojtest").Value.OutputType
    |> shouldEqual ProjectOutputType.Exe

[<Test>]
let ``should detect exe output type for Project3 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project3.fsprojtest").Value.OutputType
    |> shouldEqual ProjectOutputType.Exe

[<Test>]
let ``should detect BuildOutputTargetFolder none for Project3 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project3.fsprojtest").Value.BuildOutputTargetFolder
    |> shouldEqual None

[<Test>]
let ``should detect BuildOutputTargetFolder for AnalyzerProject proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/AnalyzerProject.csprojtest").Value.BuildOutputTargetFolder
    |> shouldEqual (Some @"analyzers\dotnet\cs")

[<Test>]
let ``should detect AppendTargetFrameworkToOutputPath for MicrosoftNetSdkWithTargetFrameworkAndOutputPath proj file``
    ()
    =
    ensureDir ()

    ProjectFile
        .TryLoad("./ProjectFile/TestData/MicrosoftNetSdkWithTargetFrameworkAndOutputPath.csprojtest")
        .Value.AppendTargetFrameworkToOutputPath
    |> shouldEqual true

[<Test>]
let ``should detect AppendTargetFrameworkToOutputPath for AnalyzerProject proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/AnalyzerProject.csprojtest").Value.AppendTargetFrameworkToOutputPath
    |> shouldEqual false

[<Test>]
let ``should detect target framework for Project1 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project1.fsprojtest").Value.GetTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework(FrameworkVersion.V4_5)) ]

[<Test>]
let ``should detect target framework for Project2 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project2.fsprojtest").Value.GetTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework(FrameworkVersion.V4)) ]

[<Test>]
let ``should detect output path for proj file``
    ([<Values("Project1", "Project2", "Project3", "ProjectWithConditions")>] project)
    ([<Values("Debug", "Release", "dEbUg", "rElEaSe")>] configuration)
    =
    ensureDir ()

    let outPath =
        ProjectFile.TryLoad(sprintf "./ProjectFile/TestData/%s.fsprojtest" project).Value.GetOutputDirectory
            configuration
            ""
            None

    let expected = (System.IO.Path.Combine(@"bin", configuration) |> normalizePath)
    outPath.ToLowerInvariant() |> shouldEqual (expected.ToLowerInvariant())

[<Test>]
let ``should detect output path for netsdk csproj file``
    ([<Values("MicrosoftNetSdkWithTargetFramework.csprojtest")>] project)
    ([<Values("Debug", "Release", "dEbUg", "rElEaSe")>] configuration)
    =
    ensureDir ()

    let projectFile =
        ProjectFile.TryLoad(sprintf "./ProjectFile/TestData/%s" project).Value

    let target = projectFile.GetTargetProfiles().Head.ToString()
    let outPath = projectFile.GetOutputDirectory configuration "" None

    let expected =
        (System.IO.Path.Combine(@"bin", configuration, target) |> normalizePath)

    outPath.ToLowerInvariant() |> shouldEqual (expected.ToLowerInvariant())

[<Test>]
let ``should detect output path for netsdk with outputPath csproj file``
    ([<Values("MicrosoftNetSdkWithTargetFrameworkAndOutputPath.csprojtest")>] project)
    ([<Values("Release")>] configuration)
    =
    ensureDir ()

    let projectFile =
        ProjectFile.TryLoad(sprintf "./ProjectFile/TestData/%s" project).Value

    let target = projectFile.GetTargetProfiles().Head.ToString()
    let outPath = projectFile.GetOutputDirectory configuration "" None

    let expected =
        (System.IO.Path.Combine(@"bin", configuration, "netstandard1.4_bin", target)
         |> normalizePath)

    outPath.ToLowerInvariant() |> shouldEqual (expected.ToLowerInvariant())

[<Test>]
let ``should detect output path for netsdk with outputPath and appendTargetFrameworkToOutputPath false csproj file``
    ([<Values("MicrosoftNetSdkWithOutputPathAndAppendTargetFrameworkFalse.csprojtest")>] project)
    ([<Values("Release")>] configuration)
    =
    ensureDir ()

    let projectFile =
        ProjectFile.TryLoad(sprintf "./ProjectFile/TestData/%s" project).Value

    let outPath = projectFile.GetOutputDirectory configuration "" None

    let expected =
        (System.IO.Path.Combine(@"bin", configuration, "netstandard1.4_bin")
         |> normalizePath)

    outPath.ToLowerInvariant() |> shouldEqual (expected.ToLowerInvariant())

[<Test>]
let ``should detect framework profile for ProjectWithConditions file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/ProjectWithConditions.fsprojtest").Value.GetTargetProfiles()
    |> shouldEqual [ TargetProfile.SinglePlatform(DotNetFramework(FrameworkVersion.V4_6)) ]

[<Test>]
let ``should detect assembly name for Project1 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project1.fsprojtest").Value.GetAssemblyName()
    |> shouldEqual "Paket.Tests.dll"

[<Test>]
let ``should detect assembly name for Project2 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project2.fsprojtest").Value.GetAssemblyName()
    |> shouldEqual "Paket.Tests.exe"

[<Test>]
let ``should detect assembly name for Project3 proj file`` () =
    ensureDir ()

    ProjectFile.TryLoad("./ProjectFile/TestData/Project3.fsprojtest").Value.GetAssemblyName()
    |> shouldEqual "Paket.Tests.Win.exe"

[<Test>]
let ``should maintain order when updating project file items`` () =
    ensureDir ()

    let projFile =
        ProjectFile.TryLoad("./ProjectFile/TestData/MaintainsOrdering.fsprojtest").Value

    let fileItems = [
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\Pluralizer.fs"
            Link = Some("fsharp_data\\Pluralizer.fs")
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\NameUtils.fs"
            Link = Some("fsharp_data\\NameUtils.fs")
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\TextConversions.fs"
            Link = Some("fsharp_data\\TextConversions.fs")
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\StructuralTypes.fs"
            Link = Some("fsharp_data\\StructuralTypes.fs")
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\StructuralInference.fs"
            Link = Some("fsharp_data\\StructuralInference.fs")
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\TextRuntime.fs"
            Link = Some("fsharp_data\\TextRuntime.fs")
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "DebugProvidedTypes.fs"
            Link = None
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "ProvidedTypes.fs"
            Link = None
        }
        {
            BuildAction = BuildAction.Content
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "ProvidedTypes.fsi"
            Link = None
        }
    ]

    projFile.UpdateFileItems(fileItems)

    let rec nodes node =
        seq {
            for node in node |> Seq.cast<XmlNode> do
                if List.contains node.Name BuildAction.PaketFileNodeNames then
                    yield Paket.Xml.getAttribute "Include" node

                yield! nodes node
        }

    let actual = nodes projFile.Document |> Seq.choose id |> Seq.toList

    let expected = [
        "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\Pluralizer.fs"
        "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\NameUtils.fs"
        "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\TextConversions.fs"
        "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\StructuralTypes.fs"
        "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\StructuralInference.fs"
        "..\\..\\paket-files\\fsharp\\FSharp.Data\\src\\CommonRuntime\\TextRuntime.fs"
        "ProvidedTypes.fsi"
        "ProvidedTypes.fs"
        "DebugProvidedTypes.fs"
        "QuotationHelpers.fs"
        "CommonTypes.fs"
        "ExcelProvider.fs"
        "WordProvider.fs"
        "ProviderEntryPoint.fs"
    ]

    CollectionAssert.AreEqual(expected, actual)

[<Test>]
let ``should not fail on Compile Remove entry without Include or Update attribute`` () =
    ensureDir ()

    let projFile =
        ProjectFile.TryLoad("./ProjectFile/TestData/CompileRemoveOnly.csprojtest").Value

    let cache = PackProcessCache.empty
    projFile.GetCompileItems false cache |> Seq.toList |> shouldEqual []

/// The file names of the compile items, in their order, of an SDK project with these files and this content
let private compileItemFileNames (files: string list) (projectContent: string) =
    withTempDir (fun root ->
        for file in files do
            let path = System.IO.Path.Combine(root, file)

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName path)
            |> ignore

            System.IO.File.WriteAllText(path, "")

        let projectPath = System.IO.Path.Combine(root, "Project.csproj")

        System.IO.File.WriteAllText(
            projectPath,
            sprintf "<Project Sdk=\"Microsoft.NET.Sdk\">%s\n</Project>" projectContent
        )

        ProjectFile.LoadFromFile(projectPath).GetCompileItems false PackProcessCache.empty
        |> Seq.map (fun item -> System.IO.Path.GetFileName item.SourceFile)
        |> Seq.toList
    )

[<Test>]
let ``should leave out the files that a Compile Remove entry names after their Include`` () =
    compileItemFileNames
        [ "A.cs"; "sub/B.cs"; "sub/Secret.cs" ]
        """
  <ItemGroup>
    <Compile Include="*.cs" />
    <Compile Include="sub/*.cs" />
    <Compile Remove="sub\secret.cs;Other.cs" />
  </ItemGroup>"""
    |> shouldEqual [ "A.cs"; "B.cs" ]

[<Test>]
let ``should keep the files of a Compile Remove entry before their Include`` () =
    compileItemFileNames
        [ "A.cs" ]
        """
  <ItemGroup>
    <Compile Remove="A.cs" />
    <Compile Include="A.cs" />
  </ItemGroup>"""
    |> shouldEqual [ "A.cs" ]

[<Test>]
let ``should not expand the wildcards of a Compile Remove entry, unlike MSBuild`` () =
    compileItemFileNames
        [ "A.cs" ]
        """
  <ItemGroup>
    <Compile Include="A.cs" />
    <Compile Remove="*.cs" />
  </ItemGroup>"""
    |> shouldEqual [ "A.cs" ]

[<Test>]
let ``should list the file of a Compile Update entry`` () =
    compileItemFileNames
        [ "A.cs" ]
        """
  <ItemGroup>
    <Compile Update="A.cs" />
  </ItemGroup>"""
    |> shouldEqual [ "A.cs" ]

[<Test>]
let ``should list the compile items in the order of the project file`` () =
    compileItemFileNames
        [ "A.cs"; "B.cs"; "C.cs" ]
        """
  <ItemGroup>
    <Compile Include="C.cs" />
    <Compile Include="A.cs" />
    <Compile Include="B.cs" />
    <Compile Remove="A.cs" />
    <Compile Include="A.cs" />
  </ItemGroup>"""
    |> shouldEqual [ "C.cs"; "B.cs"; "A.cs" ]

[<Test>]
let ``should skip the Compile entries without Include, Update or Remove attribute`` () =
    compileItemFileNames
        [ "A.cs" ]
        """
  <ItemDefinitionGroup>
    <Compile>
      <Generated>false</Generated>
    </Compile>
  </ItemDefinitionGroup>
  <ItemGroup>
    <Compile Include="A.cs" />
  </ItemGroup>"""
    |> shouldEqual [ "A.cs" ]

[<Test>]
let ``should remove missing files that exist in the project`` () =
    ensureDir ()

    let projFile =
        ProjectFile.TryLoad("./ProjectFile/TestData/MaintainsOrdering.fsprojtest").Value

    let fileItems = [
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "DebugProvidedTypes.fs"
            Link = None
        }
        {
            BuildAction = BuildAction.Compile
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "ProvidedTypes.fs"
            Link = None
        }
        {
            BuildAction = BuildAction.Content
            WithPaketSubNode = true
            CopyToOutputDirectory = None
            Include = "ProvidedTypes.fsi"
            Link = None
        }
    ]

    projFile.UpdateFileItems(fileItems)

    let rec nodes node =
        seq {
            for node in node |> Seq.cast<XmlNode> do
                if List.contains node.Name BuildAction.PaketFileNodeNames then
                    yield Paket.Xml.getAttribute "Include" node

                yield! nodes node
        }

    let actual = nodes projFile.Document |> Seq.choose id |> Seq.toList

    let expected = [
        "ProvidedTypes.fsi"
        "ProvidedTypes.fs"
        "DebugProvidedTypes.fs"
        "QuotationHelpers.fs"
        "CommonTypes.fs"
        "ExcelProvider.fs"
        "WordProvider.fs"
        "ProviderEntryPoint.fs"
    ]

    CollectionAssert.AreEqual(expected, actual)

let private sdkProject (properties: string) =
    let content =
        sprintf
            """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    %s
  </PropertyGroup>
</Project>"""
            properties

    ProjectFile.LoadFromString("Project.csproj", content)

// paket pack looks for the output folder of each target profile of a build of the project
let private outputDirectoriesOfSdkProject (properties: string) =
    let projectFile = sdkProject properties

    projectFile.GetBuildTargetProfiles "Debug" ""
    |> List.map (fun profile -> projectFile.GetOutputDirectory "Debug" "" (Some profile))

[<TestCase("TargetFramework", "net8.0-windows")>]
[<TestCase("TargetFrameworks", "net472;net8.0-windows")>]
[<TestCase("TargetFrameworks", "net472;net11.0-windows")>]
[<TestCase("TargetFrameworks", "net8.0-windows10.0.19041")>]
[<TestCase("TargetFrameworks", "NET472;net11.0")>]
let ``should detect output path of each target framework of a netsdk project as the SDK names it``
    (property: string)
    (frameworks: string)
    =
    outputDirectoriesOfSdkProject (sprintf "<%s>%s</%s>" property frameworks property)
    |> shouldEqual [
        for framework in frameworks.Split ';' ->
            System.IO.Path.Combine("bin", "Debug", framework.ToLowerInvariant())
            |> normalizePath
    ]

[<TestCase("")>]
[<TestCase("$(UndefinedTargetFramework)")>]
let ``should detect output path of each target framework of a netsdk project that clears TargetFramework``
    (targetFramework: string)
    =
    outputDirectoriesOfSdkProject (
        sprintf
            "<TargetFramework>%s</TargetFramework><TargetFrameworks>net472;net8.0</TargetFrameworks>"
            targetFramework
    )
    |> shouldEqual [
        for framework in [ "net472"; "net8.0" ] -> System.IO.Path.Combine("bin", "Debug", framework) |> normalizePath
    ]

[<Test>]
let ``should detect output path of the target framework of a netsdk project that sets it next to TargetFrameworks`` () =
    // the SDK only builds TargetFramework
    outputDirectoriesOfSdkProject
        "<TargetFramework>netstandard2.0</TargetFramework><TargetFrameworks>netstandard2.0;net45</TargetFrameworks>"
    |> shouldEqual [ System.IO.Path.Combine("bin", "Debug", "netstandard2.0") |> normalizePath ]

[<Test>]
let ``should detect output path of each target framework that a netsdk project declares for the configuration`` () =
    outputDirectoriesOfSdkProject
        "<TargetFrameworks Condition=\"'$(Configuration)' == 'Debug'\">net472;net8.0</TargetFrameworks>"
    |> shouldEqual [
        for framework in [ "net472"; "net8.0" ] -> System.IO.Path.Combine("bin", "Debug", framework) |> normalizePath
    ]

[<TestCase("portable-net45+win8+wpa81", "Profile111")>]
[<TestCase("Portable-Net45+Win8+WPA81", "Profile111")>]
[<TestCase("portable-net45+win8+wpa81+wp8", "Profile259")>]
let ``should detect output path of a portable netsdk project`` (targetFramework: string) (profile: string) =
    outputDirectoriesOfSdkProject (
        sprintf
            "<TargetFramework>%s</TargetFramework><TargetFrameworkProfile>%s</TargetFrameworkProfile>"
            targetFramework
            profile
    )
    |> shouldEqual [
        System.IO.Path.Combine("bin", "Debug", targetFramework.ToLowerInvariant())
        |> normalizePath
    ]

[<TestCase("TargetFramework", "net8.0-windows")>]
[<TestCase("TargetFrameworks", "net472;net8.0-windows")>]
[<TestCase("TargetFrameworks", "NET472;net8.0")>]
let ``should append each target framework as the SDK names it to the output path of a netsdk project``
    (property: string)
    (frameworks: string)
    =
    outputDirectoriesOfSdkProject (
        sprintf "<%s>%s</%s><OutputPath>build\\$(Configuration)\\</OutputPath>" property frameworks property
    )
    |> shouldEqual [
        for framework in frameworks.Split ';' ->
            System.IO.Path.Combine("build", "Debug", framework.ToLowerInvariant())
            |> normalizePath
    ]

[<Test>]
let ``should append each target framework that a netsdk project declares for the configuration to its output path`` () =
    let properties =
        "<TargetFrameworks Condition=\"'$(Configuration)' == 'Debug'\">net472;net8.0</TargetFrameworks><OutputPath>build\\$(Configuration)\\</OutputPath>"

    let folder framework =
        System.IO.Path.Combine("build", "Debug", framework) |> normalizePath
    // paket pack reads the assembly of the project in the output folder of its first framework
    (sdkProject properties).GetOutputDirectory "Debug" "" None
    |> shouldEqual (folder "net472")

    outputDirectoriesOfSdkProject properties
    |> shouldEqual [ folder "net472"; folder "net8.0" ]

// paket pack reads the assembly of a project in the output folder of its first framework
[<TestCase("<TargetFrameworks>$(ExtraTargetFramework) ;net8.0</TargetFrameworks>", "net8.0")>]
[<TestCase("<TargetFramework>NET472</TargetFramework>", "net472")>]
[<TestCase("<TargetFramework></TargetFramework><TargetFrameworks>net472;net8.0</TargetFrameworks>", "net472")>]
[<TestCase("<TargetFrameworks Condition=\"'$(Configuration)' == 'Debug'\">net472;net8.0</TargetFrameworks>", "net472")>]
let ``should detect output path of the first target framework of a netsdk project``
    (properties: string)
    (folder: string)
    =
    (sdkProject properties).GetOutputDirectory "Debug" "" None
    |> shouldEqual (System.IO.Path.Combine("bin", "Debug", folder) |> normalizePath)
