module Paket.Constants

open System
open System.IO
open Paket.Domain


[<Literal>]
let GitHubUrl = "https://github.com"

[<Literal>]
let DefaultNuGetStream = "https://www.nuget.org/api/v2"

[<Literal>]
let DefaultNuGetV3Stream = "https://api.nuget.org/v3/index.json"

[<Literal>]
let GitHubReleasesUrl = "https://api.github.com/repos/fsprojects/Paket/releases"

/// 'paket.lock'
[<Literal>]
let LockFileName = "paket.lock"

/// 'paket.local'
[<Literal>]
let LocalFileName = "paket.local"

/// 'paket.restore.sha512'
[<Literal>]
let RestoreHashFile = "paket.restore.cached"

/// 'paket.dependencies'
[<Literal>]
let DependenciesFileName = "paket.dependencies"

/// '.paket'
[<Literal>]
let PaketFolderName = ".paket"

[<Literal>]
let TargetsFileName = "paket.targets"

[<Literal>]
let ReferencesFile = "paket.references"

[<Literal>]
let AccessLockFileName = "paket.processlock"

[<Literal>]
let PaketFilesFolderName = "paket-files"

[<Literal>]
let DefaultPackagesFolderName = "packages"

[<Literal>]
let SolutionFolderProjectGuid = "2150E333-8FDC-42A3-9474-1A3956D46DE8"

[<Literal>]
let PaketVersionFileName = "paket.version"

[<Literal>]
let TemplateFile = "paket.template"

[<Literal>]
let PackagesConfigFile = "packages.config"

[<Literal>]
let FullProjectSourceFileName = "FULLPROJECT"

[<Literal>]
let ProjectDefaultNameSpace = "http://schemas.microsoft.com/developer/msbuild/2003"

[<Literal>]
let ProjectDefaultNameSpaceCore =
    "http://schemas.microsoft.com/developer/msbuild/2003"

[<Literal>]
let NuGetProtocolVersion = "4.1.0"

module Environment =
    type SpecialFolder =
        | ApplicationData
        | UserProfile
        | LocalApplicationData
        | ProgramFiles
        | ProgramFilesX86

    let GetFolderPath sf =
        let envVar, monoPathSuffix =
            match sf with
            | ApplicationData -> "APPDATA", ".config"
            | UserProfile -> "USERPROFILE", ""
            | LocalApplicationData -> "LocalAppData", ".local/share"
            | ProgramFiles -> "PROGRAMFILES", ".programfiles"
            | ProgramFilesX86 -> "PROGRAMFILES(X86)", ".programfilesX86"

        let isWindows =
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                System.Runtime.InteropServices.OSPlatform.Windows
            )

        let home () =
            let nonEmpty value =
                if System.String.IsNullOrEmpty value then
                    None
                else
                    Some value

            let fromEnv name =
                nonEmpty (Environment.GetEnvironmentVariable name)

            (if isWindows then
                 fromEnv "USERPROFILE" |> Option.orElse (fromEnv "HOME")
             else
                 fromEnv "HOME")
            // Else the profile that .NET finds: on Unix, the home of the password database, as for root in a
            // container that doesn't set HOME
            |> Option.orElseWith (fun () ->
                nonEmpty (System.Environment.GetFolderPath System.Environment.SpecialFolder.UserProfile)
            )
            |> Option.defaultWith (fun () ->
                failwith "Could not determine the home folder of the user: set the HOME environment variable."
            )

        if isWindows then
            let res = Environment.GetEnvironmentVariable(envVar)

            if System.String.IsNullOrEmpty res then
                System.IO.Path.Combine(home (), monoPathSuffix)
            else
                res
        else
            System.IO.Path.Combine(home (), monoPathSuffix)

let MainDependencyGroup = GroupName "Main"

let getEnVar variable =
    let envar = Environment.GetEnvironmentVariable variable
    if String.IsNullOrEmpty envar then None else Some envar

let getEnvDir specialPath =
    let dir = Environment.GetFolderPath specialPath
    if String.IsNullOrEmpty dir then None else Some dir

let AppDataFolder =
    getEnvDir Environment.SpecialFolder.ApplicationData
    |> Option.defaultWith (fun _ ->
        let fallback = Path.GetFullPath ".paket"

        Logging.traceWarnfn
            "Could not find AppDataFolder, try to set the APPDATA environment variable. Using '%s' instead."
            fallback

        if not (Directory.Exists fallback) then
            Directory.CreateDirectory fallback |> ignore

        fallback
    )


let PaketConfigFolder = Path.Combine(AppDataFolder, "Paket")
let PaketConfigFile = Path.Combine(PaketConfigFolder, "paket.config")

let PaketRestoreHashFilePath = Path.Combine(PaketFilesFolderName, RestoreHashFile)

let LocalRootForTempData =
    getEnvDir Environment.SpecialFolder.UserProfile
    |> Option.orElse (getEnvDir Environment.SpecialFolder.LocalApplicationData)
    |> Option.defaultWith (fun _ ->
        let fallback = Path.GetFullPath ".paket"

        Logging.traceWarnfn
            "Could not detect a root for our (user specific) temporary files. Try to set the 'HOME' or 'LocalAppData' environment variable!. Using '%s' instead."
            fallback

        if not (Directory.Exists fallback) then
            Directory.CreateDirectory fallback |> ignore

        fallback
    )

let GitRepoCacheFolder = Path.Combine(LocalRootForTempData, ".paket", "git", "db")

[<Literal>]
let GlobalPackagesFolderEnvironmentKey = "NUGET_PACKAGES"

let UserNuGetPackagesFolder =

    NuGet.Configuration.Settings.LoadDefaultSettings(null)
    |> NuGet.Configuration.SettingsUtility.GetGlobalPackagesFolder

/// The magic unpublished date is 1900-01-01T00:00:00
let MagicUnlistingDate =
    DateTimeOffset(1900, 1, 1, 0, 0, 0, TimeSpan.FromHours(-8.)).DateTime

/// The NuGet cache folder.
let NuGetCacheFolder =
    getEnVar "NuGetCachePath"
    |> Option.bind (fun cachePath ->
        let di = DirectoryInfo cachePath

        if not di.Exists then
            di.Create()

        Some di.FullName
    )
    |> Option.orElseWith (fun _ ->
        getEnvDir Environment.SpecialFolder.LocalApplicationData
        |> Option.bind (fun appData ->
            let di = DirectoryInfo(Path.Combine(appData, "Nuget", "Cache"))

            if not di.Exists then
                di.Create()

            Some di.FullName
        )
    )
    |> Option.defaultWith (fun _ ->
        let fallback = Path.GetFullPath ".paket"

        Logging.traceWarnfn
            "Could not find LocalApplicationData folder, try to set the 'LocalAppData' environment variable. Using '%s' instead"
            fallback

        fallback
    )
