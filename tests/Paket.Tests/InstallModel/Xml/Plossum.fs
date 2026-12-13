module Paket.InstallModel.Xml.PlossumSpecs

open Paket
open NUnit.Framework
open FsUnit
open Paket.TestHelpers
open Paket.Domain
open Paket.Requirements

let expected =
    """
<Choose xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <When Condition="$(TargetFrameworkIdentifier) == '.NETFramework' And ($(TargetFrameworkVersion) == 'v4.0' Or $(TargetFrameworkVersion) == 'v4.0.3' Or $(TargetFrameworkVersion) == 'v4.5' Or $(TargetFrameworkVersion) == 'v4.5.1' Or $(TargetFrameworkVersion) == 'v4.5.2' Or $(TargetFrameworkVersion) == 'v4.5.3' Or $(TargetFrameworkVersion) == 'v4.6' Or $(TargetFrameworkVersion) == 'v4.6.1' Or $(TargetFrameworkVersion) == 'v4.6.2' Or $(TargetFrameworkVersion) == 'v4.6.3' Or $(TargetFrameworkVersion) == 'v4.7' Or $(TargetFrameworkVersion) == 'v4.7.1' Or $(TargetFrameworkVersion) == 'v4.7.2' Or $(TargetFrameworkVersion) == 'v4.8' Or $(TargetFrameworkVersion) == 'v4.8.1')">
    <ItemGroup>
      <Reference Include="Plossum CommandLine">
        <HintPath>..\..\..\Plossum.CommandLine\lib\net40\Plossum CommandLine.dll</HintPath>
        <Private>True</Private>
        <Paket>True</Paket>
      </Reference>
    </ItemGroup>
  </When>
</Choose>"""

[<Test>]
let ``should generate Xml for Plossum`` () =
    ensureDir ()

    let model =
        createInstallModelFromLibs (
            PackageName "Plossum.CommandLine",
            SemVer.Parse "1.5.0",
            InstallModelKind.Package,
            FrameworkRestriction.NoRestriction,
            [ @"..\Plossum.CommandLine\lib\net40\Plossum CommandLine.dll" ]
            |> Paket.InstallModel.ProcessingSpecs.fromLegacyList @"..\Plossum.CommandLine\",
            [],
            [],
            Nuspec.All
        )

    let ctx =
        ProjectFile
            .TryLoad("./ProjectFile/TestData/Empty.fsprojtest")
            .Value.GenerateXml(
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

    ctx.ChooseNodes.Head.OuterXml
    |> normalizeXml
    |> shouldEqual (normalizeXml expected)
