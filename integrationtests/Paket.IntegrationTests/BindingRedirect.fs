module Paket.IntegrationTests.BindingRedirect

open System
open System.IO
open NUnit.Framework
open FsUnit
open System.Text.RegularExpressions
open Paket

[<Test>]
let ``install should redirect required assemblies only`` () =
    use __ =
        paket "install --redirects --create-new-binding-files" "i001187-binding-redirect"
        |> fst

    let path = Path.Combine(scenarioTempPath "i001187-binding-redirect")
    let config1Path = Path.Combine(path, "Project1", "app.config")
    let config2Path = Path.Combine(path, "Project2", "app.config")
    let config3Path = Path.Combine(path, "Project3", "app.config")
    let config4Path = Path.Combine(path, "Project4", "app.config")

    let config1 = File.ReadAllText(config1Path)
    let config3 = File.ReadAllText(config3Path)
    let config4 = File.ReadAllText(config4Path)

    let Albedo =
        """<assemblyIdentity name="Ploeh.Albedo" publicKeyToken="179ef6dd03497bbd" culture="neutral" />"""

    let AutoFixture =
        """<assemblyIdentity name="Ploeh.AutoFixture" publicKeyToken="b24654c590009d4f" culture="neutral" />"""

    let ``AutoFixture.Idioms`` =
        """<assemblyIdentity name="Ploeh.AutoFixture.Idioms" publicKeyToken="b24654c590009d4f" culture="neutral" />"""

    let ``AutoFixture.Xunit`` =
        """<assemblyIdentity name="Ploeh.AutoFixture.Xunit" publicKeyToken="b24654c590009d4f" culture="neutral" />"""

    let log4net =
        """<assemblyIdentity name="log4net" publicKeyToken="669e0ddf0bb1aa2a" culture="neutral" />"""

    let ``Newtonsoft.Json`` =
        """<assemblyIdentity name="Newtonsoft.Json" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let ``Newtonsoft.Json.Schema`` =
        """<assemblyIdentity name="Newtonsoft.Json.Schema" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let xunit =
        """<assemblyIdentity name="xunit" publicKeyToken="8d05b1bb7a6fdb6c" culture="neutral" />"""

    let ``xunit.extensions`` =
        """<assemblyIdentity name="xunit.extensions" publicKeyToken="8d05b1bb7a6fdb6c" culture="neutral" />"""

    let ``Castle.Core`` =
        """<assemblyIdentity name="Castle.Core" publicKeyToken="407dd0808d44fbdc" culture="neutral" />"""

    let ``Castle.Windsor`` =
        """<assemblyIdentity name="Castle.Windsor" publicKeyToken="407dd0808d44fbdc" culture="neutral" />"""

    config1 |> shouldContainText Albedo
    config1 |> shouldContainText AutoFixture
    config1.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config1.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config1.Contains log4net |> shouldEqual false
    config1 |> shouldContainText ``Newtonsoft.Json``
    config1.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config1.Contains xunit |> shouldEqual false
    config1 |> shouldContainText ``xunit.extensions``
    config1 |> shouldContainText ``Castle.Core``
    config1.Contains ``Castle.Windsor`` |> shouldEqual false

    File.Exists config2Path |> shouldEqual false

    config3.Contains Albedo |> shouldEqual false
    config3.Contains AutoFixture |> shouldEqual false
    config3.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config3.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config3.Contains log4net |> shouldEqual false
    config3 |> shouldContainText ``Newtonsoft.Json``
    config3.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config3.Contains xunit |> shouldEqual false
    config3.Contains ``xunit.extensions`` |> shouldEqual false
    config3 |> shouldContainText ``Castle.Core``
    config3.Contains ``Castle.Windsor`` |> shouldEqual false

    config4.Contains Albedo |> shouldEqual false
    config4.Contains AutoFixture |> shouldEqual false
    config4.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config4.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config4.Contains log4net |> shouldEqual false
    config4.Contains ``Newtonsoft.Json`` |> shouldEqual false
    config4.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config4.Contains xunit |> shouldEqual false
    config4.Contains ``xunit.extensions`` |> shouldEqual false
    config4 |> shouldContainText ``Castle.Core``
    config4.Contains ``Castle.Windsor`` |> shouldEqual false

[<Test>]
let ``#1195 should report broken app.config`` () =
    try
        use __ = paket "install --redirects" "i001195-broken-appconfig" |> fst
        failwith "paket should fail"
    with exn when exn.Message.Contains("Project1") && exn.Message.Contains("app.config") ->
        ()

[<Test>]
let ``#2408 should report wrong app.config parsing`` () =
    try
        use __ = paket "install --redirects" "i002408-indenting-appconfig" |> fst
        failwith "paket should fail"
    with exn when exn.Message.Contains("Project1") && exn.Message.Contains("app.config") ->
        ()

[<Test>]
let ``#1218 install should replace paket's binding redirects with required only`` () =
    use __ =
        paket "install --redirects --create-new-binding-files" "i001218-binding-redirect"
        |> fst

    let path = Path.Combine(scenarioTempPath "i001218-binding-redirect")
    let config1Path = Path.Combine(path, "Project1", "app.config")
    let config2Path = Path.Combine(path, "Project2", "app.config")
    let config3Path = Path.Combine(path, "Project3", "app.config")
    let config4Path = Path.Combine(path, "Project4", "app.config")

    let config1 = File.ReadAllText(config1Path)
    let config2 = File.ReadAllText(config2Path)
    let config3 = File.ReadAllText(config3Path)
    let config4 = File.ReadAllText(config4Path)

    let paketMark = "<Paket>True</Paket>\s*"

    let Albedo =
        """<assemblyIdentity name="Ploeh.Albedo" publicKeyToken="179ef6dd03497bbd" culture="neutral" />"""

    let AutoFixture =
        """<assemblyIdentity name="Ploeh.AutoFixture" publicKeyToken="b24654c590009d4f" culture="neutral" />"""

    let ``AutoFixture.Idioms`` =
        """<assemblyIdentity name="Ploeh.AutoFixture.Idioms" publicKeyToken="b24654c590009d4f" culture="neutral" />"""

    let ``AutoFixture.Xunit`` =
        """<assemblyIdentity name="Ploeh.AutoFixture.Xunit" publicKeyToken="b24654c590009d4f" culture="neutral" />"""

    let log4net =
        """<assemblyIdentity name="log4net" publicKeyToken="669e0ddf0bb1aa2a" culture="neutral" />"""

    let ``Newtonsoft.Json`` =
        """<assemblyIdentity name="Newtonsoft.Json" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let ``Newtonsoft.Json.Schema`` =
        """<assemblyIdentity name="Newtonsoft.Json.Schema" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let xunit =
        """<assemblyIdentity name="xunit" publicKeyToken="8d05b1bb7a6fdb6c" culture="neutral" />"""

    let ``xunit.extensions`` =
        """<assemblyIdentity name="xunit.extensions" publicKeyToken="8d05b1bb7a6fdb6c" culture="neutral" />"""

    let ``Castle.Core`` =
        """<assemblyIdentity name="Castle.Core" publicKeyToken="407dd0808d44fbdc" culture="neutral" />"""

    let ``Castle.Windsor`` =
        """<assemblyIdentity name="Castle.Windsor" publicKeyToken="407dd0808d44fbdc" culture="neutral" />"""

    Regex.IsMatch(config1, paketMark + Albedo) |> shouldEqual true
    Regex.IsMatch(config1, paketMark + AutoFixture) |> shouldEqual true
    config1.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config1.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config1.Contains log4net |> shouldEqual false
    Regex.IsMatch(config1, paketMark + ``Newtonsoft.Json``) |> shouldEqual true
    config1.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config1.Contains xunit |> shouldEqual false
    Regex.IsMatch(config1, paketMark + ``xunit.extensions``) |> shouldEqual true
    Regex.IsMatch(config1, paketMark + ``Castle.Core``) |> shouldEqual true
    config1.Contains ``Castle.Windsor`` |> shouldEqual false

    config2.Contains Albedo |> shouldEqual false
    config2.Contains AutoFixture |> shouldEqual false
    config2.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config2.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config2.Contains log4net |> shouldEqual false
    config2 |> shouldContainText ``Newtonsoft.Json``
    config2.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config2.Contains xunit |> shouldEqual false
    config2.Contains ``xunit.extensions`` |> shouldEqual false
    config2.Contains ``Castle.Core`` |> shouldEqual false
    config2.Contains ``Castle.Windsor`` |> shouldEqual false

    config3.Contains Albedo |> shouldEqual false
    config3 |> shouldContainText AutoFixture
    config3.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config3.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config3.Contains log4net |> shouldEqual false
    Regex.IsMatch(config3, paketMark + ``Newtonsoft.Json``) |> shouldEqual true
    config3.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config3.Contains xunit |> shouldEqual false
    config3.Contains ``xunit.extensions`` |> shouldEqual false
    Regex.IsMatch(config3, paketMark + ``Castle.Core``) |> shouldEqual true
    config3.Contains ``Castle.Windsor`` |> shouldEqual false

    config4.Contains Albedo |> shouldEqual false
    config4.Contains AutoFixture |> shouldEqual false
    config4.Contains ``AutoFixture.Idioms`` |> shouldEqual false
    config4.Contains ``AutoFixture.Xunit`` |> shouldEqual false
    config4.Contains log4net |> shouldEqual false
    config4 |> shouldContainText ``Newtonsoft.Json``
    config4.Contains ``Newtonsoft.Json.Schema`` |> shouldEqual false
    config4.Contains xunit |> shouldEqual false
    config4.Contains ``xunit.extensions`` |> shouldEqual false
    Regex.IsMatch(config4, paketMark + ``Castle.Core``) |> shouldEqual true
    config4.Contains ``Castle.Windsor`` |> shouldEqual false

[<Test>]
let ``#1270 redirects from references`` () =
    use __ = paket "install --create-new-binding-files" "i001270-force-redirects" |> fst
    let path = Path.Combine(scenarioTempPath "i001270-force-redirects")

    let configPath =
        Path.Combine(path, "MyClassLibrary", "MyClassLibrary2", "app.config")

    let ``FSharp.Core`` =
        """<assemblyIdentity name="FSharp.Core" publicKeyToken="b03f5f7f11d50a3a" culture="neutral" />"""

    let AlphaFS =
        """<assemblyIdentity name="AlphaFS" publicKeyToken="4d31a58f7d7ad5c9" culture="neutral" />"""

    let ``Newtonsoft.Json`` =
        """<assemblyIdentity name="Newtonsoft.Json" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let ``Newtonsoft.Json.Schema`` =
        """<assemblyIdentity name="Newtonsoft.Json.Schema" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let config = File.ReadAllText(configPath)

    config.Contains ``FSharp.Core`` |> shouldEqual false
    config.Contains AlphaFS |> shouldEqual false
    config |> shouldContainText ``Newtonsoft.Json.Schema``
    config.Contains ``Newtonsoft.Json`` |> shouldEqual false

[<Test>]
let ``#1574 redirects GAC`` () =
    use __ = paket "install --clean-redirects" "i001574-redirect-gac" |> fst
    let path = Path.Combine(scenarioTempPath "i001574-redirect-gac")
    let configPath = Path.Combine(path, "BindingRedirectPaketBug", "App.config")

    let originalConfigPath =
        Path.Combine(path, "BindingRedirectPaketBug", "App.config.expected")

    let config = File.ReadAllText(configPath) |> normalizeLineEndings
    let originalConfig = File.ReadAllText(originalConfigPath) |> normalizeLineEndings

    config |> shouldEqual originalConfig


[<Test>]
let ``#1621 generates binding redirect when references project with another target profile`` () =
    let scenario = "i001621-different-framework"
    use __ = install scenario |> fst

    let ``NUnit`` =
        """<assemblyIdentity name="nunit.framework" publicKeyToken="2638cd05610744eb" culture="neutral" />"""

    let ``NUnit correct version`` = "newVersion=\"3.0.5813.39031\""

    let path = Path.Combine(scenarioTempPath scenario, "projectB")
    let configPath = Path.Combine(path, "app.config")

    let config = File.ReadAllText(configPath) |> normalizeLineEndings

    config |> shouldContainText ``NUnit``
    config |> shouldContainText ``NUnit correct version``

/// The version that the binding redirect of the assembly redirects to in the config.
let private redirectedVersion (config: string) assemblyName =
    let m =
        Regex.Match(
            config,
            sprintf """name="%s"[^>]*/>\s*<bindingRedirect [^>]*newVersion="([^"]+)""" (Regex.Escape assemblyName)
        )

    Assert.IsTrue(m.Success, sprintf "no binding redirect for %s in:\n%s" assemblyName config)
    m.Groups.[1].Value

[<Test>]
let ``#4299 redirects an SDK project to the assemblies of its framework for a referenced SDK project`` () =
    let scenario = "i004299-redirects-sdk-project-reference"
    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    let newVersion = redirectedVersion (config "App")

    // the assemblies of lib/net462 of the packages, which the net48 project gets from NuGet,
    // rather than those of lib/netstandard2.0, which the referenced project uses
    newVersion "System.Collections.Immutable" |> shouldEqual "9.0.0.2"
    newVersion "System.Runtime.CompilerServices.Unsafe" |> shouldEqual "6.0.3.0"
    newVersion "System.Memory" |> shouldEqual "4.0.5.0"

    // NuGet passes the packages of Lib on through SdkMid, a netstandard2.0 project
    redirectedVersion (config "AppViaSdkMid") "System.Collections.Immutable"
    |> shouldEqual "9.0.0.2"

    // and through OldMid, an old-format project
    redirectedVersion (config "AppViaOldMid") "System.Collections.Immutable"
    |> shouldEqual "9.0.0.2"

    // NuGet passes no package on through a reference without output, as the one to Lib as an analyzer: the net48
    // project keeps the redirect of Paket 12.0.1, from the assembly of lib/netstandard2.0 that Lib uses
    redirectedVersion (config "AppWithAnalyzer") "System.Memory"
    |> shouldEqual "4.0.2.0"

    // nor a package that the restore writes with PrivateAssets=All, for copy_local: true: the net48 project
    // doesn't get lib/net462 of System.Collections.Immutable, and keeps the profile of LibWithCopyLocal
    config "AppViaCopyLocal" |> shouldNotContainText "System.Collections.Immutable"

    // but it passes on System.Memory, which has no copy_local, and its dependencies, but for
    // System.Runtime.CompilerServices.Unsafe: the restore writes it with the settings of System.Collections.Immutable,
    // which also depends on it, so with PrivateAssets=All, and NuGet doesn't pass it on, even as a dependency of
    // System.Memory
    let viaCopyLocal = config "AppViaCopyLocal"
    redirectedVersion viaCopyLocal "System.Memory" |> shouldEqual "4.0.5.0"
    redirectedVersion viaCopyLocal "System.Buffers" |> shouldEqual "4.0.5.0"
    viaCopyLocal |> shouldNotContainText "System.Runtime.CompilerServices.Unsafe"

    // nor a package that the restore doesn't write for the frameworks of the referenced project, as
    // System.Collections.Immutable restricted to net48 in LibWithRestriction, a netstandard2.0 project
    config "AppViaRestriction"
    |> shouldNotContainText "System.Collections.Immutable"

    // LibFromProps gets netstandard2.0 from its Directory.Build.props, which Paket doesn't read: the restrictions
    // of the group, net48 and netstandard2.0, don't keep its packages from being passed on, and the net48 project
    // gets the redirects that the assemblies of lib/net462 need between them
    let viaPropsVersion = redirectedVersion (config "AppViaProps")
    viaPropsVersion "System.Memory" |> shouldEqual "4.0.5.0"

    viaPropsVersion "System.Runtime.CompilerServices.Unsafe"
    |> shouldEqual "6.0.3.0"

    // AppFromProps gets net48 from its Directory.Build.props, and references Lib and MidInTest, a net48 project that
    // gets System.Memory 4.5.5 in group Test and references LibNet48, a net48 one with System.Collections.Immutable in
    // the main group: NuGet gives it 4.6.3, which Lib passes on, and Paket keeps for a package that a project gets at
    // two versions the redirect of Paket 12.0.1, the highest assembly of the pass of the main group, 4.0.5.0 of
    // lib/net462 of 4.6.3, which LibNet48 gets, rather than 4.0.2.0 of lib/netstandard2.0, which Lib gets
    redirectedVersion (config "AppFromProps") "System.Memory"
    |> shouldEqual "4.0.5.0"

[<Test>]
let ``#4299 redirects to the assemblies of an old-format project referenced through an SDK project`` () =
    let scenario = "i004299-redirects-old-project-through-sdk-project"
    use __ = install scenario |> fst

    let configPath = Path.Combine(scenarioTempPath scenario, "App", "app.config")
    let config = File.ReadAllText(configPath) |> normalizeLineEndings

    // NuGet doesn't pass on the packages of the old-format project, which targets v4.0: the net48
    // project gets the assembly of lib/net40 by copy-local, not the one of lib/net45
    redirectedVersion config "nunit.framework" |> shouldEqual "3.0.5813.39032"

[<Test>]
let ``#4299 redirects to the assemblies of the frameworks that an SDK project declares`` () =
    let scenario = "i004299-redirects-declared-net-framework"
    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // AppFromProps gets net48 from its Directory.Build.props, which Paket doesn't read: Paket doesn't know the
    // framework for which NuGet restores NUnit, which Lib passes on, and keeps the assembly of lib/net45, the one
    // of Lib, rather than the one of lib/net40, the framework that Paket assumes without a declared one
    redirectedVersion (config "AppFromProps") "nunit.framework"
    |> shouldEqual "3.0.5813.39031"

    // the config file of AppMulti, a net48;net8.0 project, holds the redirects of net48, the only one of its
    // frameworks that uses them: for NUnit, which LibNet40 passes on, NuGet gives it the assembly of lib/net45,
    // rather than the one of lib/net40, which LibNet40 gets
    redirectedVersion (config "AppMulti") "nunit.framework"
    |> shouldEqual "3.0.5813.39031"

    // and so does the one of AppMultiWithNUnit, which has NUnit in its own paket.references, rather than the
    // assembly that Paket takes for net8.0, 3.0.5813.39035: NuGet gives the one of lib/net45 to net8.0 too, through
    // AssetTargetFallback
    redirectedVersion (config "AppMultiWithNUnit") "nunit.framework"
    |> shouldEqual "3.0.5813.39031"

[<Test>]
let ``#4299 keeps the redirect of Paket 12.0.1 for a package that a referenced project gets at another version in another group``
    ()
    =
    let scenario = "i004299-redirects-package-in-two-groups"
    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // the net48 projects get System.Buffers 4.6.1 in the Main group, and LibTest, which they reference, 4.6.0 in the
    // Test group: NuGet resolves the groups together and gives them the version of their own PackageReference, whose
    // lib/net462 holds 4.0.5.0, but Paket writes the redirects of one group after the other, and keeps for a package
    // that a project gets at two versions the redirect of Paket 12.0.1, the one that the Test group, applied last, asks
    // for with its redirects: force, 4.0.2.0 of lib/netstandard2.0 of 4.6.0, which LibTest uses
    redirectedVersion (config "App") "System.Buffers" |> shouldEqual "4.0.2.0"

    redirectedVersion (config "AppWithForce") "System.Buffers"
    |> shouldEqual "4.0.2.0"

    // also when LibTest comes through Mid, a net48 project without packages
    redirectedVersion (config "AppViaMid") "System.Buffers" |> shouldEqual "4.0.2.0"

[<Test>]
let ``#4299 keeps the redirects of Paket 12.0.1 for a package that a project gets at two versions through the projects that it references``
    ()
    =
    let scenario = "i004299-redirects-package-at-two-versions-through-references"
    use __ = install scenario |> fst

    let config =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, "App", "app.config"))
        |> normalizeLineEndings

    // App, a net48 project, references Mid, a netstandard2.0 one with System.Memory 4.5.5 in the Main group, which
    // references Lib, a netstandard2.0 one with 4.6.3 in the Test group: NuGet gives App the versions of Mid, the
    // nearest references, and its output holds 4.0.3.0 of System.Buffers 4.5.1 and 4.1.4.0 of System.Numerics.Vectors
    // 4.5.0. Paket keeps the redirects of Paket 12.0.1 for these packages, which the project gets at two versions: the
    // pairs of App with the packages that Lib passes on would give it in the pass of the Test group the assemblies of
    // lib/net462 of 4.6.3 and of its dependencies
    redirectedVersion config "System.Buffers" |> shouldEqual "4.0.3.0"
    redirectedVersion config "System.Numerics.Vectors" |> shouldEqual "4.1.4.0"
    config |> shouldNotContainText "\"System.Memory\""
    config |> shouldNotContainText "System.Runtime.CompilerServices.Unsafe"

[<Test>]
let ``#4299 keeps with --only-referenced the redirects of Paket 12.0.2 for a package that a referenced project gets in a strict group at another version``
    ()
    =
    let scenario = "i004299-redirects-package-at-two-versions-through-references"
    use __ = paket "install --only-referenced" scenario |> fst

    let config =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, "AppViaMidStrict", "app.config"))
        |> normalizeLineEndings

    // AppViaMidStrict, a net48 project, references MidStrict, a netstandard2.0 one with System.Memory 4.5.5 in the
    // Strict group, which has references: strict, which references Lib, with 4.6.3 in the Test group: NuGet gives the
    // project the versions that the restore of MidStrict writes, the nearest references, also for the dependencies of
    // System.Memory, and its output holds 4.0.3.0 of System.Buffers 4.5.1, which needs no redirect. With
    // --only-referenced, the install has no package of the Strict group that no paket.references gets there, as
    // System.Buffers, but MidStrict passes it on all the same: the project keeps the redirects of Paket 12.0.2 for the
    // packages that it gets at two versions, none, rather than 4.0.5.0 of lib/net462 of System.Buffers 4.6.1, which
    // the pairs of the project with the packages that Lib passes on would give it in the pass of the Test group
    config |> shouldNotContainText "\"System.Memory\""
    config |> shouldNotContainText "System.Buffers"
    config |> shouldNotContainText "System.Numerics.Vectors"
    config |> shouldNotContainText "System.Runtime.CompilerServices.Unsafe"

[<Test>]
let ``#4299 keeps the redirects of Paket 12.0.2 for a package that the restore of a project writes with copy_local true in another group at another version``
    ()
    =
    let scenario = "i004299-redirects-package-at-two-versions-through-references"
    use __ = install scenario |> fst

    let config =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, "AppStrictCopyLocal", "app.config"))
        |> normalizeLineEndings

    // AppStrictCopyLocal, a net48 project, gets System.Memory 4.5.5 with copy_local: true in the Strict group, and
    // references Lib, a netstandard2.0 one with 4.6.3 in the Test group: NuGet gives the project the versions that its
    // own restore writes, also for the dependencies of System.Memory, and its output holds 4.0.3.0 of System.Buffers
    // 4.5.1, which needs no redirect. The project passes on none of these packages, which its restore writes with
    // copy_local: true or only under such a package, but it gets them at two versions all the same: it keeps the
    // redirects of Paket 12.0.2 for them, none, rather than 4.0.5.0 of lib/net462 of System.Buffers 4.6.1, which its
    // pairs with the packages that Lib passes on would give it in the pass of the Test group
    config |> shouldNotContainText "\"System.Memory\""
    config |> shouldNotContainText "System.Buffers"
    config |> shouldNotContainText "System.Numerics.Vectors"
    config |> shouldNotContainText "System.Runtime.CompilerServices.Unsafe"

[<Test>]
let ``#4299 redirects to the assemblies of its framework a project that references without output a project with another version in another group``
    ()
    =
    let scenario = "i004299-redirects-package-at-two-versions-through-references"
    use __ = install scenario |> fst

    let config =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, "AppWithAnalyzer", "app.config"))
        |> normalizeLineEndings

    // AppWithAnalyzer, a net48 project, references Lib, a netstandard2.0 one with System.Memory 4.6.3 in the Test
    // group, and Mid, with 4.5.5 in the Main group, as an analyzer, with ReferenceOutputAssembly="false": NuGet leaves
    // Mid out of the restore of the project, which gets only the versions that Lib passes on, and its output holds the
    // assemblies of lib/net462 of 4.6.3 and of its dependencies. The project keeps the pairs of Mid, as with Paket
    // 12.0.2, but doesn't get its packages, so that they don't make it keep the redirects of Paket 12.0.2, as 4.0.3.0
    // of System.Buffers 4.5.1, which Mid uses
    redirectedVersion config "System.Memory" |> shouldEqual "4.0.5.0"
    redirectedVersion config "System.Buffers" |> shouldEqual "4.0.5.0"
    redirectedVersion config "System.Numerics.Vectors" |> shouldEqual "4.1.6.0"

    redirectedVersion config "System.Runtime.CompilerServices.Unsafe"
    |> shouldEqual "6.0.3.0"

[<Test>]
let ``#4299 redirects a package that the project gets in another group at the same version`` () =
    let scenario = "i004299-redirects-same-version-in-two-groups"
    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // the net48 projects get System.Memory 4.6.3 in the Test group, and Lib, which they reference, the same version
    // in the Main group, under System.Text.Json, whose assembly of lib/net462 references an older System.Memory: only
    // the Main group sees that the assembly of lib/net462 of System.Memory, 4.0.5.0, needs a redirect, rather than
    // the one of lib/netstandard2.0 that Lib uses
    redirectedVersion (config "App") "System.Memory" |> shouldEqual "4.0.5.0"

[<Test>]
let ``#4299 redirects a package that the project gets in another group at a version with the same assembly`` () =
    let scenario = "i004299-redirects-same-assembly-version-in-two-groups"
    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // the net48 projects get Newtonsoft.Json 13.0.3 in the Test group, and the libraries that they reference 13.0.1 in
    // the Main group, under Newtonsoft.Json.Bson, whose assembly references 12.0.0.0: the projects keep for a package
    // that they get at two versions the redirect of Paket 12.0.1, which only the Main group asks for, and both
    // versions hold 13.0.0.0
    redirectedVersion (config "App") "Newtonsoft.Json" |> shouldEqual "13.0.0.0"

    // also when Lib comes through Mid, a net48 project without packages
    redirectedVersion (config "AppMid") "Newtonsoft.Json" |> shouldEqual "13.0.0.0"

    // and in the old format, for a library in the old format
    redirectedVersion (config "AppOld") "Newtonsoft.Json" |> shouldEqual "13.0.0.0"

[<Test>]
let ``#4299 redirects a package that the project gets in another group only for another framework`` () =
    let scenario = "i004299-redirects-package-of-other-group-for-other-framework"
    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // the net48;net8.0 projects get Microsoft.Bcl.AsyncInterfaces 9.0.0 in another group only for net8.0, which doesn't
    // read the config file, from the restriction of the group or of the line of paket.references: for net48, NuGet gives
    // them the version that Lib, which they reference, gets in the Main group, under System.Text.Json. Paket, which
    // keeps for a package that a project gets at two versions the redirect of Paket 12.0.1, writes the one that the
    // Main group asks for
    redirectedVersion (config "AppMT") "Microsoft.Bcl.AsyncInterfaces"
    |> shouldEqual "11.0.0.1"

    redirectedVersion (config "AppLine") "Microsoft.Bcl.AsyncInterfaces"
    |> shouldEqual "11.0.0.1"

[<Test>]
let ``#4299 redirects no package passed on that has no assembly for the framework of the referenced project`` () =
    let scenario = "i004299-redirects-package-without-assembly-for-referenced-framework"

    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // System.Net.Http, which Lib passes on to the net48 projects that reference it, has only reference assemblies and
    // those of runtimes for netstandard2.0, the framework of Lib: NuGet gives the net48 projects the assembly of
    // lib/net46, 4.1.1.3, which their build leaves out for the higher one of .NET Framework, and they get no redirect
    // for it, even with redirects: force, nor for those of its dependencies that have no such assembly either
    config "App" |> shouldNotContainText "System.Net.Http"

    config "App" |> shouldNotContainText "System.Security.Cryptography.Algorithms"

    // also through Mid, a net48 project without packages
    config "AppViaMid" |> shouldNotContainText "System.Net.Http"

    // and from LibFromProps, which gets netstandard2.0 from its Directory.Build.props: Paket doesn't know its
    // framework, and passes on only the packages that have an assembly for net40, which it assumes, or for
    // netstandard2.0
    config "AppViaProps" |> shouldNotContainText "System.Net.Http"

[<Test>]
let ``#4299 redirects no project to the assembly of a package that .NET Framework supersedes`` () =
    let scenario = "i004299-redirects-package-superseded-by-framework"

    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // System.Text.RegularExpressions 4.3.0, which Lib passes on to the net48 projects that reference it, has in
    // lib/net463 an assembly that only forwards its types to .NET Framework, 4.1.0.0, which their build leaves out for
    // the higher one of .NET Framework 4.8, 4.1.1.0: with redirects: force, they get the version of
    // lib/netstandard1.6, the assembly of Lib, 4.1.1.0
    redirectedVersion (config "App") "System.Text.RegularExpressions"
    |> shouldEqual "4.1.1.0"

    // also when the project gets the package itself
    redirectedVersion (config "AppOwn") "System.Text.RegularExpressions"
    |> shouldEqual "4.1.1.0"

    // and for a project in the old format, whose build leaves out the reference to the assembly of the package for
    // the one of .NET Framework too
    redirectedVersion (config "OldAppOwn") "System.Text.RegularExpressions"
    |> shouldEqual "4.1.1.0"

    // and none from LibFromProps, which gets netstandard2.0 from its Directory.Build.props: Paket assumes net40 for
    // it, for which the package has no assembly
    config "AppViaProps" |> shouldNotContainText "System.Text.RegularExpressions"

[<Test>]
let ``#4299 redirects with redirects on no assembly that only a package passed on references at a lower version`` () =
    let scenario = "i004299-redirects-reference-from-package-passed-on"

    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // System.Runtime.InteropServices.RuntimeInformation 4.3.0, which Lib passes on to the net48 projects that
    // reference it, has in lib/net45 an assembly that references System.Threading 4.0.0.0, whose package has 4.0.12.0
    // in lib/netstandard1.3, the assembly of Lib, but none for net48, which has 4.0.11.0: the build of the net48
    // projects puts no System.Threading in bin, and with redirects: on they get no redirect for it
    config "App" |> shouldNotContainText "\"System.Threading\""

    // also through Mid, a net48 project without packages, and for a project in the old format
    config "AppViaMid" |> shouldNotContainText "\"System.Threading\""
    config "OldAppViaMid" |> shouldNotContainText "\"System.Threading\""

[<Test>]
let ``#4299 redirects with redirects on no assembly that only a package of another group of the project references at a lower version``
    ()
    =
    let scenario = "i004299-redirects-reference-from-package-passed-on"

    use __ = install scenario |> fst

    let config project =
        File.ReadAllText(Path.Combine(scenarioTempPath scenario, project, "app.config"))
        |> normalizeLineEndings

    // AppDiagnosticsInTest, a net48 project with System.Diagnostics.DiagnosticSource 4.3.0 in group Test, references
    // Lib and LibDiagnostics, a net48 one that gets 8.0.1 in the main group: for a package that it gets at two
    // versions, it keeps the redirects of Paket 12.0.1, those that the assembly of lib/net462 of 8.0.1 asks for in the
    // pass of the main group, and gets none for System.Threading either
    let diagnosticsInTest = config "AppDiagnosticsInTest"
    diagnosticsInTest |> shouldNotContainText "\"System.Threading\""
    redirectedVersion diagnosticsInTest "System.Memory" |> shouldEqual "4.0.5.0"

/// The version that the redirect of NUnit in projectB redirects to after an install of the scenario of
/// #1621 with `redirects` instead of its `redirects: on`, and `projectBReferences` as paket.references
/// of projectB.
let private nunitRedirectOfProjectBIn1621 (redirects: string) (projectBReferences: string) =
    let scenario = "i001621-different-framework"
    use __ = prepare scenario
    let root = scenarioTempPath scenario
    let dependenciesPath = Path.Combine(root, "paket.dependencies")

    let dependencies =
        File.ReadAllText(dependenciesPath).Replace("redirects: on", redirects)

    dependencies |> shouldContainText redirects
    File.WriteAllText(dependenciesPath, dependencies)
    File.WriteAllText(Path.Combine(root, "projectB", "paket.references"), projectBReferences)

    directPaket "install" scenario |> ignore<string>

    let config =
        File.ReadAllText(Path.Combine(root, "projectB", "app.config"))
        |> normalizeLineEndings

    redirectedVersion config "nunit.framework"

[<Test>]
let ``#1621 redirects to the assembly of the framework of the project with redirects force`` () =
    // the assembly of lib/net45, the framework of projectB, rather than the one of lib/net40, the
    // framework of projectA, which projectB references
    nunitRedirectOfProjectBIn1621 "redirects: force" "NUnit"
    |> shouldEqual "3.0.5813.39031"

[<Test>]
let ``#1621 redirects with redirects force set only in paket.references`` () =
    // the group sets no redirects: only the setting of NUnit in projectB/paket.references asks for one
    nunitRedirectOfProjectBIn1621 "// no redirects for the group" "NUnit redirects: force"
    |> shouldEqual "3.0.5813.39031"

[<Test>]
let ``#1783 generates binding redirect when assembly with different version of main group`` () =
    let scenario = "i001783-different-versions"
    use __ = install scenario |> fst

    let ``FSharp.Core`` =
        """<assemblyIdentity name="FSharp.Core" publicKeyToken="b03f5f7f11d50a3a" culture="neutral" />"""

    let ``Newtonsoft.Json`` =
        """<assemblyIdentity name="Newtonsoft.Json" publicKeyToken="30ad4fe6b2a6aeed" culture="neutral" />"""

    let path = Path.Combine(scenarioTempPath scenario, "projectB")
    let configPath = Path.Combine(path, "app.config")

    let config = File.ReadAllText(configPath) |> normalizeLineEndings

    config |> shouldContainText ``Newtonsoft.Json``

[<Test>]
let ``#4485 does not warn about FSharp.Core redirects when the framework comes from Directory.Build.props`` () =
    let scenario = "i004485-fsharp-core-warning-inherited-framework"
    let cleanup, output = paket "install" scenario
    use __ = cleanup

    let warnsAbout (project: string) =
        output.Split('\n')
        |> Array.exists (fun line -> line.Contains "without specifying \"redirects: force\"" && line.Contains project)

    // the project that declares net48 itself is warned, so that the checks below can't pass
    // because the text of the warning changed
    Assert.IsTrue(warnsAbout "Framework.fsproj", output)
    Assert.IsFalse(warnsAbout "Inherited.fsproj", output)
    Assert.IsFalse(warnsAbout "Property.fsproj", output)
