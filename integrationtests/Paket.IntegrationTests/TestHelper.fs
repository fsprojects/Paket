[<AutoOpen>]
module Paket.IntegrationTests.TestHelpers

open Paket
open System
open NUnit.Framework
open FsUnit
open System
open System.IO
open System.IO.Compression
open System.Diagnostics
open Paket.Logging

let (@@) path1 (path2: string) =
    Path.Combine(path1, path2.TrimStart [| '\\'; '/' |])

let (</>) (path1: string) (path2: string) = Path.Combine(path1, path2)
let FullName (path: string) = Path.GetFullPath path

let checkFileExists fileName =
    if not (File.Exists fileName) then
        failwithf "File %s does not exist." fileName

/// Copies the files of source, with their subfolders, into target
let copyDir target source =
    for file in Directory.GetFiles(source, "*", SearchOption.AllDirectories) do
        let newFile = target @@ Path.GetRelativePath(source, file)
        Directory.CreateDirectory(Path.GetDirectoryName newFile) |> ignore
        File.Copy(file, newFile, true)

/// Runs the process and returns its exit code; with silent, its output goes to errorF and messageF
/// instead of the console. Fails when the process doesn't exit before the timeout.
let execProcess (configure: ProcessStartInfo -> unit) (timeout: TimeSpan) silent errorF messageF =
    use proc = new Process()
    proc.StartInfo.UseShellExecute <- false
    configure proc.StartInfo

    if silent then
        proc.StartInfo.RedirectStandardOutput <- true
        proc.StartInfo.RedirectStandardError <- true

        proc.ErrorDataReceived.Add(fun d ->
            if not (isNull d.Data) then
                errorF d.Data
        )

        proc.OutputDataReceived.Add(fun d ->
            if not (isNull d.Data) then
                messageF d.Data
        )

    try
        proc.Start() |> ignore
    with exn ->
        failwithf "Start of process %s failed. %s" proc.StartInfo.FileName exn.Message

    if silent then
        proc.BeginErrorReadLine()
        proc.BeginOutputReadLine()

    if not (proc.WaitForExit(int timeout.TotalMilliseconds)) then
        try
            proc.Kill()
        with _ ->
            traceErrorfn "Could not kill process %s %s after timeout." proc.StartInfo.FileName proc.StartInfo.Arguments

        failwithf "Process %s %s timed out." proc.StartInfo.FileName proc.StartInfo.Arguments
    // The overload without a timeout also waits for the end of the redirected streams
    proc.WaitForExit()
    proc.ExitCode

let disableScenarioCleanup = false // change to true to debug a single test temporarily.

let isLiveUnitTesting =
    AppDomain.CurrentDomain.GetAssemblies()
    |> Seq.exists (fun a -> a.GetName().Name = "Microsoft.CodeAnalysis.LiveUnitTesting.Runtime")

let dotnetToolPath =
    match Environment.GetEnvironmentVariable "DOTNET_EXE_PATH" with
    | null
    | "" -> "dotnet"
    | s -> s

let paketToolPath =
    dotnetToolPath, FullName(__SOURCE_DIRECTORY__ + "../../../bin/net10.0/paket.dll")

let integrationTestPath =
    FullName(__SOURCE_DIRECTORY__ + "../../../integrationtests/scenarios")

let scenarioTempPath scenario =
    Path.Combine(integrationTestPath, scenario, "temp")

let originalScenarioPath scenario =
    Path.Combine(integrationTestPath, scenario, "before")

let cleanup scenario =
    let scenarioPath = scenarioTempPath scenario

    try
        CleanDir scenarioPath
    with e ->
        traceWarnfn "Failed to clean dir '%s', trying again: %O" scenarioPath e
        CleanDir scenarioPath

//let cleanupAllScenarios() =
//    for scenario in scenarios |> Seq.toList do
//        try
//            cleanup scenario
//            scenarios.Remove(scenario) |> ignore<bool>
//        with e ->
//            traceWarnfn "Failed to cleanup a particular scenario %s, %O" scenario e

let createScenarioDir scenario =
    let scenarioPath = scenarioTempPath scenario
    CleanDir scenarioPath
    scenarioPath

let prepare scenario =
    if isLiveUnitTesting then
        Assert.Inconclusive("Integration tests are disabled when in a Live-Unit-Session")
    //if scenarios.Count > 10 then
    //    cleanupAllScenarios()

    //scenarios.Add scenario
    let cleanup = {
        new System.IDisposable with
            member x.Dispose() =
                if not disableScenarioCleanup then
                    try
                        cleanup scenario
                    with e ->
                        eprintfn "Error in test cleanup (Dispose): %O" e
    }

    let mutable shouldDispose = cleanup

    try
        let originalScenarioPath = originalScenarioPath scenario
        let scenarioPath = createScenarioDir scenario
        copyDir scenarioPath originalScenarioPath

        for ext in [ "fsproj"; "csproj"; "vcxproj"; "template"; "json" ] do
            for file in Directory.GetFiles(scenarioPath, (sprintf "*.%stemplate" ext), SearchOption.AllDirectories) do
                File.Move(file, Path.ChangeExtension(file, ext))

        shouldDispose <- null
        cleanup
    finally
        if not (isNull shouldDispose) then
            shouldDispose.Dispose()


let private copyRestoreTargets scenario =
    let tmpPaketFolder = (scenarioTempPath scenario) @@ ".paket"

    let targetsFile =
        FullName(__SOURCE_DIRECTORY__ + "../../../src/Paket.Core/embedded/Paket.Restore.targets")

    if (not (Directory.Exists tmpPaketFolder)) then
        Directory.CreateDirectory tmpPaketFolder |> ignore

    File.Copy(targetsFile, tmpPaketFolder @@ Path.GetFileName targetsFile, true)

let prepareSdk scenario =
    let paketExe = snd paketToolPath

    Environment.SetEnvironmentVariable("PaketExePath", paketExe)
    let cleanup = prepare scenario
    copyRestoreTargets scenario
    cleanup

/// The version of the Paket tool package packTool makes. Any version does: the package is made
/// again for each test, from the build under test, and installed into a scenario folder.
let paketToolPackageVersion = "0.0.0-integrationtest"

/// Packs the paket of bin/net10.0 as a .NET tool into the folder, the way PackAsTool lays it out
let private packTool folder =
    let toolDir = FullName(__SOURCE_DIRECTORY__ + "../../../bin/net10.0")
    Directory.CreateDirectory folder |> ignore

    use zip =
        ZipFile.Open(folder @@ $"Paket.%s{paketToolPackageVersion}.nupkg", ZipArchiveMode.Create)

    let addText (name: string) (text: string) =
        use writer = new StreamWriter(zip.CreateEntry(name).Open())
        writer.Write text

    addText
        "Paket.nuspec"
        (sprintf
            """<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>Paket</id>
    <version>%s</version>
    <authors>Paket</authors>
    <description>The paket under test, packed as a .NET tool</description>
    <packageTypes>
      <packageType name="DotnetTool" />
    </packageTypes>
  </metadata>
</package>
"""
            paketToolPackageVersion)

    addText
        "tools/net10.0/any/DotnetToolSettings.xml"
        """<?xml version="1.0" encoding="utf-8"?>
<DotNetCliTool Version="1">
  <Commands>
    <Command Name="paket" EntryPoint="paket.dll" Runner="dotnet" />
  </Commands>
</DotNetCliTool>
"""

    for file in Directory.GetFiles(toolDir, "*", SearchOption.AllDirectories) do
        let relativePath =
            file.Substring(toolDir.Length).TrimStart(Path.DirectorySeparatorChar).Replace('\\', '/')

        zip.CreateEntryFromFile(file, "tools/net10.0/any/" + relativePath) |> ignore

/// Like prepareSdk, but lets Paket.Restore.targets find paket on its own, the way it does
/// for a user of the Paket .NET tool. Returns the cleanup, the full version of the paket
/// under test (with its "+<commit>"), and the environment to run dotnet with.
/// The tool is packed from bin/net10.0 into a feed of the scenario, the only source of its
/// nuget.config, and installed into a packages folder of the scenario: the global one may
/// hold a package of the same version.
let prepareSdkForTool scenario =
    let productVersion =
        Diagnostics.FileVersionInfo
            .GetVersionInfo(FullName(__SOURCE_DIRECTORY__ + "../../../bin/net10.0/paket.dll"))
            .ProductVersion

    let cleanup = prepare scenario
    copyRestoreTargets scenario
    let scenarioPath = scenarioTempPath scenario
    let feed = scenarioPath @@ "tool-feed"
    packTool feed

    File.WriteAllText(
        scenarioPath @@ "nuget.config",
        sprintf
            """<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="paket-build" value="%s" />
  </packageSources>
</configuration>
"""
            feed
    )
    // A manifest of its own, so that dotnet doesn't walk up to the one of the Paket repository,
    // neither to run `dotnet paket` nor to install a local tool
    Directory.CreateDirectory(scenarioPath @@ ".config") |> ignore

    File.WriteAllText(
        scenarioPath @@ ".config" @@ "dotnet-tools.json",
        """{ "version": 1, "isRoot": true, "tools": {} }"""
    )

    let env = [
        "NUGET_PACKAGES", scenarioPath @@ "nuget-packages"
        // dotnet keeps the folder where it first restored each version of a local tool in a cache of
        // the user, ~/.dotnet/toolResolverCache, and doesn't update it for another NUGET_PACKAGES: a
        // local tool installed in another scenario would run the one of the first scenario, or fail
        // once it is cleaned up
        "DOTNET_CLI_HOME", scenarioPath @@ "dotnet-home"
        // prepareSdk sets it for the whole test process
        "PaketExePath", ""
        // The Linux CI sets it, and it makes the restore ask for Microsoft.WindowsDesktop.App.Ref,
        // which the feed of the scenario doesn't have
        "EnableWindowsTargeting", "false"
    ]

    cleanup, productVersion, env

type OutputMsg = {
    IsError: bool
    Message: string
} with

    static member isError({ IsError = e }: OutputMsg) = e
    static member getMessage({ Message = msg }: OutputMsg) = msg

type OutputData = internal {
    _Messages: ResizeArray<OutputMsg>
} with

    member x.Messages: seq<OutputMsg> = x._Messages :> _

    member x.Errors =
        x._Messages |> Seq.filter OutputMsg.isError |> Seq.map OutputMsg.getMessage

    member x.Outputs =
        x._Messages
        |> Seq.filter (not << OutputMsg.isError)
        |> Seq.map OutputMsg.getMessage

exception ProcessFailedWithExitCode of exitCode: int * fileName: string * msgs: OutputData with
    override x.Message =
        let output =
            String.Join(
                Environment.NewLine,
                x.msgs.Messages
                |> Seq.map (fun m -> (if m.IsError then "ERR:" else "OUT:") + m.Message)
            )

        sprintf "The process '%s' exited with code %i, output: \n%s" x.fileName x.exitCode output

let directToolEx env isPaket toolInfo commands workingDir =
    let processFilename, processArgs =
        match fst toolInfo, snd toolInfo with
        | "", path -> path, commands
        | host, path -> host, (sprintf "%s %s" path commands)

#if INTERACTIVE
    let result =
        execProcess
            (fun info ->
                info.FileName <- processFilename
                info.WorkingDirectory <- workingDir
                info.Arguments <- processArgs
            )
            (System.TimeSpan.FromMinutes 7.)
            false
            (printfn "%s")
            (printfn "%s")

    let res = new ResizeArray()
    res.Add(string result)
    res
#else
    Environment.SetEnvironmentVariable("PAKET_DETAILED_ERRORS", "true")
    Environment.SetEnvironmentVariable("PAKET_DETAILED_WARNINGS", "true")
    // execProcess ends with an unbounded WaitForExit(), which returns only once the
    // redirected streams reach EOF -- the timeout below does not cover it. With node reuse on,
    // `dotnet build/run/pack` leaves MSBuild worker nodes behind that inherit those handles, so
    // EOF never comes and the run hangs silently. Children inherit this variable.
    Environment.SetEnvironmentVariable("MSBUILDDISABLENODEREUSE", "1")
    printfn "%s> %s %s" workingDir (if isPaket then "paket" else processFilename) processArgs
    let perfMessages = ResizeArray()
    let msgs = ResizeArray<OutputMsg>()
    let mutable perfMessagesStarted = false

    let addAndPrint isError msg =
        if not isError then
            if isPaket && msg = "Performance:" then
                perfMessagesStarted <- true
            elif isPaket && perfMessagesStarted then
                perfMessages.Add(msg)

        msgs.Add({ IsError = isError; Message = msg })

    let result =
        try
            execProcess
                (fun info ->
                    info.FileName <- processFilename

                    for key, value in env do
                        info.EnvironmentVariables.[key] <- value

                    info.WorkingDirectory <- workingDir
                    info.CreateNoWindow <- true
                    info.Arguments <- processArgs
                )
                (System.TimeSpan.FromMinutes 7.)
                true
                (addAndPrint true)
                (addAndPrint false)
        with exn ->
            if exn.Message.Contains "timed out" then
                printfn "PROCESS TIMED OUT, OUTPUT WAS: "
            else
                printfn "execProcess failed. Output was: "

            for { IsError = isError; Message = msg } in msgs do
                printfn "%s%s" (if isError then "ERR: " else "") msg

            reraise ()

    // always print stderr
    for msg in msgs do
        if msg.IsError then
            printfn "ERR: %s" msg.Message

    if isPaket then
        // Only throw after the result <> 0 check because the current test might check the argument parsing
        // this is the only case where no performance is printed
        let isUsageError =
            result <> 0
            && msgs
               |> Seq.filter OutputMsg.isError
               |> Seq.map OutputMsg.getMessage
               |> Seq.exists (fun msg -> msg.Contains "USAGE:")

        if not isUsageError then
            printfn "Performance:"

            for msg in perfMessages do
                printfn "%s" msg

    if result <> 0 then
        raise
        <| ProcessFailedWithExitCode(result, processFilename, { _Messages = msgs })

    msgs
#endif

let directPaketInPathEx command scenarioPath =
    directToolEx [] true paketToolPath command scenarioPath

let directPaketInPathExWithEnv command scenarioPath env =
    directToolEx env true paketToolPath command scenarioPath


let checkResults msgs =
    msgs |> Seq.filter OutputMsg.isError |> Seq.toList |> shouldEqual []

let directDotnetEx env checkZeroWarn command workingDir =
    let msgs = directToolEx env false ("", dotnetToolPath) command workingDir

    if checkZeroWarn then
        checkResults msgs

    msgs


let directDotnet checkZeroWarn command workingDir =
    directDotnetEx [] checkZeroWarn command workingDir

let private fromMessages msgs =
    String.Join(Environment.NewLine, msgs |> Seq.map OutputMsg.getMessage)

let directPaketInPath command scenarioPath =
    directPaketInPathEx command scenarioPath |> fromMessages

let directPaketEx command scenario =
    directPaketInPathEx command (scenarioTempPath scenario)

let directPaket command scenario =
    directPaketEx command scenario |> fromMessages

let paketEx checkZeroWarn command scenario =
    let cleanup = prepare scenario
    let mutable shouldDispose = cleanup

    try
        let msgs = directPaketEx command scenario

        if checkZeroWarn then
            checkResults msgs

        shouldDispose <- null
        cleanup, msgs
    finally
        if not (isNull shouldDispose) then
            shouldDispose.Dispose()

let paket command scenario =
    let mutable shouldDispose = null

    try
        let cleanup, msgs = paketEx false command scenario
        shouldDispose <- cleanup
        let newMsgs = msgs |> fromMessages
        shouldDispose <- null
        cleanup, newMsgs
    finally
        if not (isNull shouldDispose) then
            shouldDispose.Dispose()

let updateEx checkZeroWarn scenario =
    let mutable shouldDispose = null

    try
        let cleanup = paketEx checkZeroWarn "update" scenario |> fst
        shouldDispose <- cleanup

        let lockFile =
            LockFile.LoadFrom(Path.Combine(scenarioTempPath scenario, "paket.lock"))

        shouldDispose <- null
        cleanup, lockFile
    finally
        if not (isNull shouldDispose) then
            shouldDispose.Dispose()

let update scenario = updateEx false scenario

let installEx checkZeroWarn scenario =
#if INTERACTIVE
    paket "install --verbose" scenario |> printfn "%s"
#else
    paketEx checkZeroWarn "install" scenario |> fst,
#endif
    LockFile.LoadFrom(Path.Combine(scenarioTempPath scenario, "paket.lock"))

let install scenario = installEx false scenario

let restore scenario = paketEx false "restore" scenario |> fst

let updateShouldFindPackageConflict packageName scenario =
    try
        use __ = update scenario |> fst
        failwith "No conflict was found."
    with exn when
        exn.Message.Contains("Conflict detected")
        && exn.Message.Contains(sprintf "requested package %s" packageName) ->
#if INTERACTIVE
        printfn "Ninject conflict test passed"
#endif
        ()

let clearPackage name =
    // ~/.nuget/packages
    let userPackageFolder = Paket.Constants.UserNuGetPackagesFolder

    // %APPDATA%/NuGet/Cache
    let nugetCache = Paket.Constants.NuGetCacheFolder

    for cacheDir in [ nugetCache; userPackageFolder ] do
        if Directory.Exists cacheDir then
            Directory.EnumerateDirectories(cacheDir)
            |> Seq.filter (fun n -> Path.GetFileName n |> String.startsWithIgnoreCase name)
            |> Seq.iter (fun n -> Directory.Delete(n, true))

            Directory.EnumerateFiles(cacheDir)
            |> Seq.filter (fun n -> Path.GetFileName n |> String.startsWithIgnoreCase name)
            |> Seq.iter (fun n -> File.Delete(n))

let isPackageCached name version =
    // ~/.nuget/packages
    let userPackageFolder = Paket.Constants.UserNuGetPackagesFolder

    // %APPDATA%/NuGet/Cache
    let nugetCache = Paket.Constants.NuGetCacheFolder

    [
        for cacheDir in [ nugetCache; userPackageFolder ] do
            if Directory.Exists cacheDir then
                yield!
                    Directory.EnumerateDirectories(cacheDir)
                    |> Seq.filter (fun n -> Path.GetFileName n |> String.equalsIgnoreCase name)
                    |> Seq.collect (fun n -> Directory.EnumerateDirectories(n))
                    |> Seq.filter (fun n -> Path.GetFileName n |> String.equalsIgnoreCase version)
                    |> Seq.toList
    ]

let clearPackageAtVersion name version =
    isPackageCached name version |> List.iter (fun n -> Directory.Delete(n, true))

// Checks if a given package is present in cache ONLY with lowercase naming (see issue #2812)
let isPackageCachedWithOnlyLowercaseNames (name: string) =
    // // ~/.nuget/packages
    let userPackageFolder = Paket.Constants.UserNuGetPackagesFolder

    // // %APPDATA%/NuGet/Cache
    let nugetCache = Paket.Constants.NuGetCacheFolder

    let lowercaseName = name.ToLowerInvariant()

    let packageFolders =
        [ nugetCache; userPackageFolder ]
        |> List.collect (Directory.GetDirectories >> List.ofArray)
        |> List.filter (fun x -> Path.GetFileName x |> String.equalsIgnoreCase name)

    let packageFolderNames =
        packageFolders |> List.map Path.GetFileName |> List.distinct

    // ensure that names of package directories are lowercase only
    match packageFolderNames with
    | [ x ] when x = lowercaseName ->
        // ensure thet names o package files that start with package name are lowercase only
        let packageFiles =
            packageFolders
            |> Seq.collect Directory.GetDirectories
            |> Seq.collect Directory.GetFiles

        let packageFileNames = packageFiles |> Seq.map Path.GetFileName

        let packageNameSegments =
            packageFileNames
            |> Seq.filter (String.startsWithIgnoreCase <| sprintf "%s." name)
            |> Seq.map (fun x -> x.Substring(0, name.Length))
            |> Seq.distinct
            |> List.ofSeq

        packageNameSegments = [ lowercaseName ]
    | _ -> false

[<AttributeUsage(AttributeTargets.Method, AllowMultiple = false)>]
type FlakyAttribute() =
    inherit CategoryAttribute()
