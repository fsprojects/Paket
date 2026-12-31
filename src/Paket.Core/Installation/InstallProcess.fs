/// Contains methods for the install process.
module Paket.InstallProcess

open Paket
open Paket.Domain
open Paket.Logging
open Paket.BindingRedirects
open System.IO
open Paket.PackageSources
open Paket.Requirements
open Paket.Xml
open System.Collections.Generic
open System

let updatePackagesConfigFile
    (model: Map<GroupName * PackageName, SemVerInfo * InstallSettings>)
    packagesConfigFileName
    =
    let packagesInConfigFile = PackagesConfigFile.Read packagesConfigFileName

    let packagesInModel =
        model
        |> Seq.filter (fun kv -> defaultArg (snd kv.Value).IncludeVersionInPath false)
        |> Seq.map (fun kv ->
            let v = fst kv.Value

            {
                NugetPackage.Id = (snd kv.Key).ToString()
                VersionRequirement = VersionRequirement(VersionRange.Specific v, PreReleaseStatus.No)
                Kind = NugetPackageKind.Package
                TargetFramework = None
            }
        )
        |> Seq.toList

    if packagesInModel <> [] then
        packagesInConfigFile
        |> Seq.filter (fun p -> packagesInModel |> Seq.exists (fun p' -> p'.Id = p.Id) |> not)
        |> Seq.append packagesInModel
        |> PackagesConfigFile.Save packagesConfigFileName

let findPackageFolder root (groupName, packageName) (version, settings) =
    let includeVersionInPath = defaultArg settings.IncludeVersionInPath false

    let storageOption =
        defaultArg settings.StorageConfig PackagesFolderGroupConfig.Default

    match storageOption.Resolve root groupName packageName version includeVersionInPath with
    | ResolvedPackagesFolder.SymbolicLink targetFolder
    | ResolvedPackagesFolder.ResolvedFolder targetFolder ->
        let direct = DirectoryInfo targetFolder

        if direct.Exists then
            direct
        else
            let lowerName =
                packageName.ToString()
                + if includeVersionInPath then
                      "." + version.ToString()
                  else
                      ""

            let di =
                if groupName = Constants.MainDependencyGroup then
                    DirectoryInfo(Path.Combine(root, Constants.DefaultPackagesFolderName))
                else
                    let groupName = groupName.CompareString

                    let di =
                        DirectoryInfo(Path.Combine(root, Constants.DefaultPackagesFolderName, groupName))

                    if di.Exists then
                        di
                    else

                        match
                            di.GetDirectories()
                            |> Seq.tryFind (fun subDir -> String.endsWithIgnoreCase groupName subDir.FullName)
                        with
                        | Some x -> x
                        | None ->
                            traceWarnfn "The following directories exists:"

                            for d in di.GetDirectories() do
                                traceWarnfn "  %s" d.FullName

                            failwithf "Group directory for group %s was not found." groupName

            let found =
                di.GetDirectories()
                |> Seq.tryFind (fun subDir -> String.endsWithIgnoreCase lowerName subDir.FullName)

            match found with
            | Some x -> x
            | None -> failwithf "Package directory for package %O was not found in %s." packageName di.FullName

    | ResolvedPackagesFolder.NoPackagesFolder ->
        let d = DirectoryInfo(NuGetCache.GetTargetUserFolder packageName version)

        if not d.Exists then
            failwithf
                "Package directory for package %O was not found in %s. Storage mode is \"none\"."
                packageName
                d.FullName

        d

let contentFileIgnoreList: list<FileInfo -> bool> = [
    fun f -> f.Name = "_._"
    fun f -> f.Name.EndsWith ".transform"
    fun f -> f.Name.EndsWith ".pp"
    fun f -> f.Name.EndsWith ".tt"
    fun f -> f.Name.EndsWith ".ttinclude"
    fun f -> f.Name.EndsWith ".install.xdt"
    fun f -> f.Name.EndsWith ".uninstall.xdt"
]

let processContentFiles root project (usedPackages: Map<_, _>) gitRemoteItems options =
    let contentFiles = System.Collections.Generic.HashSet<_>()

    let nuGetFileItems =
        let packageDirectoriesWithContent =
            usedPackages
            |> Seq.map (fun kv ->
                let settings = snd kv.Value

                let contentCopySettings =
                    defaultArg settings.OmitContent ContentCopySettings.Overwrite

                let contentCopyToOutputSettings = settings.CopyContentToOutputDirectory
                kv.Key, kv.Value, contentCopySettings, contentCopyToOutputSettings
            )
            |> Seq.filter (fun (_, _, contentCopySettings, _) -> contentCopySettings <> ContentCopySettings.Omit)
            |> Seq.map (fun ((group, packName), (v, i), s, s') ->
                let packageDir =
                    try
                        findPackageFolder root (group, packName) (v, i)
                    with _ ->
                        findPackageFolder root (group, packName) (v, { i with IncludeVersionInPath = None })

                s, s', packageDir
            )
            |> Seq.choose (fun (contentCopySettings, contentCopyToOutputSettings, packageDir) ->
                packageDir.GetDirectories "Content"
                |> Array.append (packageDir.GetDirectories "content")
                |> Array.tryFind (fun _ -> true)
                |> Option.map (fun x -> x, contentCopySettings, contentCopyToOutputSettings)
            )
            |> Seq.toList

        let copyContentFiles (project: ProjectFile, packagesWithContent) =
            let onIgnoreList (fi: FileInfo) =
                contentFileIgnoreList |> List.exists (fun rule -> rule (fi))

            let rec copyDirContents (fromDir: DirectoryInfo, contentCopySettings, toDir: Lazy<DirectoryInfo>) =
                fromDir.GetDirectories()
                |> Array.toList
                |> List.collect (fun subDir ->
                    copyDirContents (subDir, contentCopySettings, lazy toDir.Force().CreateSubdirectory(subDir.Name))
                )
                |> List.append (
                    fromDir.GetFiles()
                    |> Array.toList
                    |> List.filter (fun file ->
                        if onIgnoreList file then
                            false
                        else if file.Name = "paket.references" then
                            traceWarnfn
                                "You can't use paket.references as a content file in the root of a project. Please take a look at %s"
                                file.FullName

                            false
                        else
                            true
                    )
                    |> List.map (fun file ->
                        let overwrite = contentCopySettings = ContentCopySettings.Overwrite
                        let target = FileInfo(Path.Combine(toDir.Force().FullName, file.Name))
                        contentFiles.Add(target.FullName) |> ignore

                        if overwrite || not target.Exists then
                            file.CopyTo(target.FullName, true)
                        else
                            target
                    )
                )


            packagesWithContent
            |> List.collect (fun (packageDir, contentCopySettings, contentCopyToOutputSettings) ->
                copyDirContents (
                    packageDir,
                    contentCopySettings,
                    lazy (DirectoryInfo(Path.GetDirectoryName(project.FileName)))
                )
                |> List.map (fun x -> x, contentCopySettings, contentCopyToOutputSettings)
            )

        copyContentFiles (project, packageDirectoriesWithContent)
        |> List.map (fun (file, contentCopySettings, contentCopyToOutputSettings) ->
            let createSubNodes = contentCopySettings <> ContentCopySettings.OmitIfExisting

            {
                BuildAction = project.DetermineBuildAction file.Name
                Include = createRelativePath project.FileName file.FullName
                WithPaketSubNode = createSubNodes
                CopyToOutputDirectory = contentCopyToOutputSettings
                Link = None
            }
        )

    let removeCopiedFiles (project: ProjectFile) =
        let rec removeEmptyDirHierarchy (dir: DirectoryInfo) =
            if dir.Exists && dir.EnumerateFileSystemInfos() |> Seq.isEmpty then
                dir.Delete()
                removeEmptyDirHierarchy dir.Parent

        let removeFilesAndTrimDirs (files: FileInfo list) =
            for f in files do
                if f.Exists then
                    f.Delete()

            let dirsPathsDeepestFirst =
                files |> List.map (fun f -> f.Directory.FullName) |> List.distinct |> List.rev

            for dirPath in dirsPathsDeepestFirst do
                removeEmptyDirHierarchy (DirectoryInfo dirPath)

        project.GetPaketFileItems()
        |> List.filter (fun fi ->
            not (fi.FullName.Contains Constants.PaketFilesFolderName)
            && not (contentFiles.Contains fi.FullName)
            && fi.Name <> "paket.references"
        )
        |> removeFilesAndTrimDirs

    removeCopiedFiles project

    project.UpdateFileItems(gitRemoteItems @ nuGetFileItems)


/// Restores the given packages from the lock file.
let CreateModel
    (
        alternativeProjectRoot,
        root,
        force,
        dependenciesFile: DependenciesFile,
        lockFile: LockFile,
        packages: Set<GroupName * PackageName>,
        updatedGroups: Map<_, _>
    ) =
    for kv in lockFile.Groups do
        let files =
            if updatedGroups |> Map.containsKey kv.Key then
                []
            else
                kv.Value.RemoteFiles

        if List.isEmpty files |> not then
            RemoteDownload.DownloadSourceFiles(root, kv.Key, force, files)

    lockFile.Groups
    |> Seq.collect (fun kv' ->
        let sources = dependenciesFile.Groups.[kv'.Key].Sources
        let caches = dependenciesFile.Groups.[kv'.Key].Caches

        kv'.Value.Resolution
        |> Map.filter (fun name _ -> packages.Contains(kv'.Key, name))
        |> Seq.map (fun kv ->
            RestoreProcess.CreateInstallModel(
                alternativeProjectRoot,
                root,
                kv'.Key,
                sources,
                caches,
                force,
                kv'.Value.GetPackage kv.Key
            )
        )
        |> Seq.splitInto 5
        |> Seq.map (fun tasks ->
            async {
                let results = new System.Collections.Generic.List<_>()

                for t in tasks do
                    let! r = t
                    results.Add(r)

                return results
            }
        )
        |> Async.Parallel
        |> Async.RunSynchronously
    )
    |> Seq.concat
    |> Seq.toArray

let inline private getOrAdd (key: 'key) (getValue: 'key -> 'value) (d: Dictionary<'key, 'value>) : 'value =
    match d.TryGetValue key with
    | true, value -> value
    | _ ->
        let value = getValue key
        d.[key] <- value
        value

// HashSet to prevent repeating the same "Broken project dependency" warning
let brokenDeps = HashSet<_>()

/// Whether the profile is one of the classic .NET Framework, the only one whose config file binding redirects
/// apply to: net5.0 and later is modelled as DotNetFramework V5+ but is not .NET Framework, and .NET Core/.NET 5+
/// and netstandard-only projects use assembly unification via deps.json instead.
let private isNetFrameworkProfile (profile: TargetProfile) =
    profile.Frameworks
    |> List.exists (
        function
        | FrameworkIdentifier.DotNetFramework v -> v.IsLegacyVersion
        | _ -> false
    )

/// Applies binding redirects for all strong-named references to all app. and web.config files.
let private applyBindingRedirects
    isFirstGroup
    createNewBindingFiles
    cleanBindingRedirects
    root
    groupName
    (lockFile: LockFile)
    allKnownLibNames
    (projectCache: Dictionary<string, ProjectFile option>)
    (assemblyCache: Dictionary<string, AssemblyMetadata.AssemblyMetadata option>)
    (hasAssemblyCache: Dictionary<GroupName * PackageName * TargetProfile, bool>)
    (graphCache:
        Dictionary<
            string * GroupName,
            Set<PackageName * TargetProfile> *
            Lazy<Set<PackageName>> *
            Set<PackageName * TargetProfile> *
            Lazy<Set<PackageName>>
         >)
    (installModelOf: GroupName * PackageName -> InstallModel option)
    (extractedPackages: seq<InstallModel * _>)
    =

    let referenceFiles = Dictionary<_, ReferencesFile option>()

    let referenceFile (projectFile: ProjectFile) =
        let referenceFile (projectFile: ProjectFile) =
            projectFile.FindReferencesFile() |> Option.map ReferencesFile.FromFile

        referenceFiles |> getOrAdd projectFile referenceFile

    /// Whether the package has an assembly for the profile in the group, computed once per install (see
    /// hasAssemblyCache). A package that the install has no model for counts as having one, as a dependency of a
    /// package of a group with references: strict, which install --only-referenced leaves out: it gives no candidate
    /// to the redirects, which come from the models, but the packages that the project passes on must hold it, so
    /// that the fallback sees that the project gets it in that group (see usedPairs).
    let hasAssembly (package, profile, group) =
        hasAssemblyCache
        |> getOrAdd
            (group, package, profile)
            (fun _ ->
                installModelOf (group, package)
                |> Option.forall (fun model -> not (Seq.isEmpty (model.GetLegacyReferences profile)))
            )

    /// The projects that the project references, with whether the reference has an output (see
    /// ReferenceOutputAssembly), loaded once per install (see projectCache).
    let referencedProjectsOf (projectFile: ProjectFile) =
        projectFile.GetInterProjectDependencies()
        |> Seq.choose (fun r ->
            match getOrAdd r.Path ProjectFile.TryLoad projectCache with
            | Some prj -> Some(r.ReferenceOutputAssembly, prj)
            | None ->
                if brokenDeps.Add(projectFile.FileName, r.Path) then
                    traceWarnfn "Broken project dependency: '%s' -> '%s'" projectFile.FileName r.Path

                None
        )

    /// The dependency closure of the packages of the paket.references of the project in the group.
    let ownPackagesOf groupName (projectFile: ProjectFile) (referenceFile: ReferencesFile) =
        match referenceFile.Groups |> Map.tryFind groupName with
        | Some group ->
            group.NugetPackages
            |> Seq.collect (fun package -> lockFile.GetAllDependenciesOf(groupName, package.Name, projectFile.FileName))
            |> Set.ofSeq
        | None -> Set.empty

    /// The (package, profile) pairs of the assemblies that the project and the projects that it references use in the
    /// pass of the group, as Paket 12.0.2 gave them, the packages that the project passes on to the SDK projects that
    /// reference it, the pairs that the project adds to the first ones: those of the packages passed on to it, and those
    /// that the projects that it references add, and the packages that the restore of an SDK project writes. They are
    /// computed once per project and group for the install (see graphCache); the packages passed on and written, only
    /// when an SDK project for .NET Framework that references the project needs them, or when the redirects of a
    /// project that adds pairs, the project or one that references it, look for those in the other groups (see
    /// usedPairs).
    let rec graph groupName (projectFile: ProjectFile) =
        graphCache
        |> getOrAdd (projectFile.FileName, groupName) (fun _ -> dependencies groupName projectFile)

    and dependencies groupName (projectFile: ProjectFile) =
        match referenceFile projectFile with
        | Some referenceFile ->
            let declaredProfiles = projectFile.GetDeclaredTargetProfiles()
            let targetProfiles = ProjectFile.targetProfilesOf declaredProfiles

            let isSdkProject = projectFile.GetToolsVersion() >= 15.0

            let referencedProjects =
                referencedProjectsOf projectFile
                |> Seq.map (fun (withOutput, p) -> withOutput, graph groupName p)
                |> Seq.toList

            // NuGet passes no package on through a reference without output, as one to a source generator: its
            // dependencies only give the warnings of its broken references. The build may still copy the output:
            // MSBuild compares the value with true as a boolean, and also takes yes, on or !false, for which NuGet
            // leaves out the project and its packages. The packages passed on and the pairs added follow NuGet, which
            // gives the project its packages, but the project keeps the pairs of such a reference, as with Paket
            // 12.0.1, for the redirects only: the fallback doesn't take their packages for ones that the project gets
            // (see usedPairs)
            let withOutput = referencedProjects |> List.filter fst |> List.map snd

            // the dependency closure of the packages of paket.references, first, as it reports a package missing
            // from the lock file
            let ownPackages = ownPackagesOf groupName projectFile referenceFile

            let ofReferencedProjects =
                lazy
                    (withOutput
                     |> Seq.map (fun (_, passedOn, _, _) -> passedOn.Force())
                     |> Set.unionMany)

            // The packages that the project passes on to the SDK projects that reference it, which NuGet
            // restores for their own frameworks: for an SDK project, those that NuGet passes on from what its
            // restore writes (see RestoreProcess.passedOnPackages), and those that the projects that it
            // references pass on. A project in the old format passes on none of its own: they reach the output
            // by copy-local, with the assemblies of its framework.
            // Of its own, only those that have an assembly for one of the frameworks that its project file declares
            // count, so that the pairs of the projects that reference it only change the version of an assembly that
            // its own pairs give, and add none: System.Net.Http has only reference assemblies and those of runtimes
            // for netstandard, and NuGet gives a net48 project that references a netstandard2.0 one the assembly of
            // lib/net46, which its build leaves out for the higher one of .NET Framework. Without a declared
            // framework, as for one that comes from Directory.Build.props, Paket doesn't know the one of the project:
            // it takes net40, which it assumes for its pairs, and netstandard2.0, as for a library that projects for
            // .NET Framework reference. A package that the install has no model for counts (see hasAssembly).
            let restored =
                lazy (RestoreProcess.passedOnPackages lockFile groupName referenceFile declaredProfiles)

            let passedOn =
                lazy
                    (if isSdkProject then
                         let profiles =
                             match declaredProfiles with
                             | [] ->
                                 TargetProfile.SinglePlatform(DotNetStandard DotNetStandardVersion.V2_0)
                                 :: targetProfiles
                             | profiles -> profiles

                         snd (restored.Force())
                         |> Set.filter (fun package ->
                             profiles
                             |> List.exists (fun profile -> hasAssembly (package, profile, groupName))
                         )
                         |> Set.union (ofReferencedProjects.Force())
                     else
                         ofReferencedProjects.Force())

            let pairsOf profiles packages =
                packages
                |> Seq.collect (fun package -> profiles |> Seq.map (fun profile -> package, profile))
                |> Set.ofSeq

            // The pairs of the referenced projects keep their profiles: they give the versions that those were
            // compiled against (#1621).
            let pairs =
                Set.unionMany [
                    pairsOf targetProfiles ownPackages
                    yield! referencedProjects |> Seq.map (fun (_, (pairs, _, _, _)) -> pairs)
                ]

            // The project also uses the assemblies of its profiles for the packages that NuGet restores for its
            // own frameworks from the projects that it references, as the ones of lib/net462 for a net48 project that
            // references a netstandard2.0 one, but Paket 12.0.1 didn't give it those pairs (see bindingRedirects).
            // For these packages, the project file must declare the profiles: without one, as for a framework that
            // comes from Directory.Build.props, GetTargetProfiles assumes net40, whose assemblies NuGet doesn't give
            // to the project. And only those of .NET Framework, the only ones whose config file the redirects apply
            // to: a net8.0 project with an app.config gets no pair of its own profile for these packages, only the
            // redirects that the pairs of the referenced projects give, as with Paket 12.0.1, and Paket reads no
            // assembly of lib/net8.0 for a net48;net8.0 one. The projects that reference the project get these
            // pairs too, unless they have them from elsewhere.
            let addedPairs =
                let netFrameworkProfiles = declaredProfiles |> List.filter isNetFrameworkProfile

                Set.unionMany [
                    if isSdkProject && not netFrameworkProfiles.IsEmpty then
                        ofReferencedProjects.Force() |> pairsOf netFrameworkProfiles
                    yield! withOutput |> Seq.map (fun (_, _, addedPairs, _) -> addedPairs)
                ]
                |> Set.filter (pairs.Contains >> not)

            // the packages that the restore of an SDK project writes, whatever their copy_local, from the same hull as
            // the packages that it passes on, which the fallback reads in the other groups (see usedPairs)
            let written = lazy (if isSdkProject then fst (restored.Force()) else Set.empty)

            pairs, passedOn, addedPairs, written
        | None -> Set.empty, lazy Set.empty, Set.empty, lazy Set.empty

    let bindingRedirects (projectFile: ProjectFile) canWriteRedirects =
        let referenceFile = referenceFile projectFile

        let pairs, _, addedPairs, _ = graph groupName projectFile

        let redirectsFromReference packageName =
            referenceFile
            |> Option.bind (fun r ->
                r.Groups
                |> Seq.filter (fun g -> g.Key = groupName)
                |> Seq.collect (fun g -> g.Value.NugetPackages)
                |> Seq.tryFind (fun p -> p.Name = packageName)
                |> Option.bind (fun p -> p.Settings.CreateBindingRedirects)
            )

        let declaredProfiles = projectFile.GetDeclaredTargetProfiles()
        let targetProfiles = ProjectFile.targetProfilesOf declaredProfiles

        let createsRedirects redirects =
            match redirects with
            | Some BindingRedirectsSettings.On
            | Some BindingRedirectsSettings.Force -> true
            | Some BindingRedirectsSettings.Off
            | None -> false

        let packages =
            extractedPackages
            |> Seq.filter (fun (model, _redirects) ->
                match model.Kind with
                | InstallModelKind.Package -> true
                | InstallModelKind.DotnetCliTool -> false
            )
            |> Seq.map (fun (model, redirects) ->
                (model,
                 redirectsFromReference model.PackageName
                 |> Option.fold (fun _ x -> Some x) redirects)
            )
            |> Seq.toList

        // Only the packages of the project with redirects on or force get a redirect, and only into the config
        // file of the project, or a new one with createNewBindingFiles: the assemblies of the other packages
        // only tell whether those need one, so that without such a package or such a file, no assembly needs
        // to be read
        let packageNames = Seq.append pairs addedPairs |> Seq.map fst |> Set.ofSeq

        let createsRedirectsForProject (model: InstallModel, redirects) =
            createsRedirects redirects && packageNames.Contains model.PackageName

        // A package that the project gets at another version in another group keeps the redirect of Paket 12.0.2,
        // without the added pairs (see dependencies). The project gets it from its pairs or its added pairs in that
        // group, from what its restore writes there, whatever the copy_local, also the dependencies of the packages of
        // a group with references: strict, or from what the projects that it references pass on to it there, but not
        // from the pairs that only a project that it references without output gives it, as a source generator, whose
        // packages NuGet doesn't give to the project. NuGet
        // resolves all the groups together, and gives the project the version of the nearest reference, then the
        // highest, whereas Paket writes the redirects of one group after the other, the last one that asks for a
        // redirect winning: a net48 project that references Mid, with System.Memory 4.5.5 in the main group, which
        // references Lib, with 4.6.3 in group Test, gets from NuGet the version of Mid, and the pairs of the net48
        // project with the packages that Lib passes on would give it in the pass of group Test the assemblies of
        // lib/net462 of 4.6.3, which its output doesn't hold. The pairs and the packages of the project in the other
        // groups are those of their passes (see graph). Only the packages of the added pairs are looked for there, and
        // the other groups are not read when the project adds no pair, so that their graphs, which walk the project
        // references, are only computed when they can change the redirects
        let usedPairs =
            lazy
                (if addedPairs.IsEmpty then
                     pairs
                 else
                     let addedPackages = addedPairs |> Set.map fst

                     let version group package =
                         lockFile.Groups.[group].Resolution
                         |> Map.tryFind package
                         |> Option.map (fun package -> package.Version)

                     // the projects that the project references with an output, when it references one without
                     let referencedWithOutput =
                         lazy
                             (let referencedProjects = referencedProjectsOf projectFile |> Seq.toList

                              if referencedProjects |> List.forall fst then
                                  None
                              else
                                  Some(referencedProjects |> List.filter fst |> List.map snd))

                     // the packages of the pairs of the project in the group, without those that only the projects that
                     // it references without output give: those of its paket.references, and those of the pairs of the
                     // projects that it references with an output, from their graphs, which the one of the project
                     // computed, also those of the projects that these reference without output
                     let packagesOfPairs group pairs =
                         match referencedWithOutput.Force(), referenceFile with
                         | Some referencedProjects, Some referenceFile ->
                             Seq.append
                                 (ownPackagesOf group projectFile referenceFile)
                                 (referencedProjects
                                  |> Seq.collect (fun p ->
                                      let pairs, _, _, _ = graph group p
                                      Seq.map fst pairs
                                  ))
                         | _ -> Seq.map fst pairs

                     let ofOtherVersions =
                         lockFile.Groups
                         |> Seq.filter (fun group -> group.Key <> groupName)
                         |> Seq.collect (fun group ->
                             let pairs, passedOn, addedPairs, written = graph group.Key projectFile

                             Seq.concat [
                                 packagesOfPairs group.Key pairs
                                 Seq.map fst addedPairs
                                 passedOn.Force()
                                 written.Force()
                             ]
                             |> Seq.filter (fun package ->
                                 addedPackages.Contains package
                                 && version group.Key package <> version groupName package
                             )
                         )
                         |> Set.ofSeq

                     addedPairs
                     |> Set.filter (fun (package, _) -> not (ofOtherVersions.Contains package))
                     |> Set.union pairs)

        // an assembly is read once per install (see assemblyCache), as the projects and their profiles often use
        // the same one, as the one of lib/net462 for net462, net472 and net48
        let readAssembly path =
            assemblyCache
            |> getOrAdd
                path
                (fun path ->
                    try
                        Some(AssemblyMetadata.read path)
                    with _ ->
                        None
                )

        // The build of a project for .NET Framework leaves out the assembly of a package that only forwards types to
        // the framework when the framework has a higher version of it, in the box from 4.7.1 on or among the facades
        // that the SDK adds for netstandard: net48 has 4.1.1.0 of System.Text.RegularExpressions, whose package 4.3.0
        // has 4.1.0.0 in lib/net463. Also in the old format, for which Microsoft.NET.Build.Extensions turns on
        // ResolveAssemblyConflicts: the build leaves out the reference that Paket writes to the assembly, and its copy
        // from the projects that the project references. Paket takes as such a version the one of the assembly of the
        // package for netstandard2.0, 4.1.1.0 of lib/netstandard1.6, and leaves out the assembly of a .NET Framework
        // profile that the project declares when it is lower, so that the redirect takes those of the other profiles,
        // as with Paket 12.0.1. Only for a package that also comes with another profile, through the projects that the
        // project references or another of its frameworks: one that the project alone gets, for its .NET Framework
        // frameworks only, keeps its redirect
        let isSupersededFacade =
            let netFrameworkProfiles = declaredProfiles |> List.filter isNetFrameworkProfile

            let withOtherProfiles =
                lazy
                    (usedPairs.Force()
                     |> Seq.filter (fun (_, profile) -> not (List.contains profile netFrameworkProfiles))
                     |> Seq.map fst
                     |> Set.ofSeq)

            let netstandard =
                TargetProfile.SinglePlatform(DotNetStandard DotNetStandardVersion.V2_0)

            fun (model: InstallModel) profile path ->
                List.contains profile netFrameworkProfiles
                && withOtherProfiles.Force().Contains model.PackageName
                && readAssembly path
                   |> Option.exists (fun assembly ->
                       assembly.IsFacade
                       && model.GetLegacyReferences netstandard
                          |> Seq.filter (fun library -> FileInfo(library.Path).Name = FileInfo(path).Name)
                          |> Seq.exists (fun library ->
                              readAssembly library.Path
                              |> Option.exists (fun other -> other.Version > assembly.Version)
                          )
                   )

        let assemblies =
            if canWriteRedirects && packages |> List.exists createsRedirectsForProject then
                packages
                |> Seq.collect (fun (model, redirects) ->
                    usedPairs.Force()
                    |> Set.filter (fst >> ((=) model.PackageName))
                    |> Seq.collect (fun (_, profile) ->
                        let isAdded = addedPairs.Contains(model.PackageName, profile)

                        model.GetLegacyReferences profile
                        |> Seq.filter (fun x -> not (isSupersededFacade model profile x.Path))
                        |> Seq.map (fun x -> x, redirects, profile, isAdded)
                    )
                )
                |> Seq.groupBy (fun (p, _, profile, _) -> profile, FileInfo(p.Path).Name)
                |> Seq.choose (fun (_, librariesForPackage) ->
                    librariesForPackage
                    |> Seq.choose (fun (library, redirects, profile, isAdded) ->
                        readAssembly library.Path
                        |> Option.map (fun assembly ->
                            assembly, assembly.PublicKeyToken, assembly.References, redirects, profile, isAdded
                        )
                    )
                    |> Seq.sortBy (fun (assembly, _, _, _, _, _) -> assembly.Version)
                    |> Seq.toList
                    |> List.rev
                    |> function
                        | head :: _ -> Some head
                        | _ -> None
                )
                |> Seq.cache
            else
                Seq.empty

        let referencesDifferentProfiles assemblyName assemblyVersion profile =
            (targetProfiles |> Seq.exists ((=) profile))
            && assemblies
               |> Seq.filter (fun (_, _, _, _, p, _) -> p <> profile)
               |> Seq.map (fun (a, _, _, _, _, _) -> a)
               |> Seq.filter (fun a -> a.Name = assemblyName)
               |> Seq.exists (fun a -> a.Version <> assemblyVersion)

        assemblies
        |> Seq.choose (fun (assembly, token, refs, redirects, profile, _) ->
            token |> Option.map (fun token -> (assembly, token, refs, redirects, profile))
        )
        |> Seq.filter (fun (_, _, _, redirects, _) -> createsRedirects redirects)
        |> Seq.filter (fun (assembly, _, _, redirects, profile) ->
            redirects = Some BindingRedirectsSettings.Force
            || referencesDifferentProfiles assembly.Name assembly.Version profile
            || assemblies
               // An assembly that the project gets only from the added pairs (see dependencies), of the packages
               // passed on to it, asks for a redirect only of the assembly of a .NET Framework profile that the project
               // declares: the one of another profile, as the one of the profile of a referenced project, may not be
               // the one that the project gets. lib/net45 of System.Runtime.InteropServices.RuntimeInformation 4.3.0,
               // which a net48 project gets from a netstandard2.0 one, references 4.0.0.0 of System.Threading, whose
               // package has 4.0.12.0 in lib/netstandard1.3 but no assembly for net48, which has 4.0.11.0: Paket
               // 12.0.1, which didn't pair the package with net48, wrote no redirect for it
               |> Seq.filter (fun (_, _, _, _, _, isAdded) ->
                   not isAdded
                   || Seq.contains profile declaredProfiles && isNetFrameworkProfile profile
               )
               |> Seq.collect (fun (_, _, refs, _, _, _) -> refs)
               |> Seq.filter (fun a -> assembly.Name = a.RefName)
               |> Seq.exists (fun a -> assembly.Version > a.RefVersion)
        )
        // the output of the project that uses the config file holds the assembly of its own .NET Framework
        // profile, when there is one, rather than the one of the profile of a referenced project or of another
        // framework of the project, as net8.0 next to net48. Without a declared profile, Paket doesn't know the
        // framework of the project, and takes the highest version.
        |> Seq.groupBy (fun (assembly, _, _, _, _) -> assembly.Name)
        |> Seq.map (fun (_, candidates) ->
            candidates
            |> Seq.maxBy (fun (assembly, _, _, _, profile) ->
                Seq.contains profile declaredProfiles && isNetFrameworkProfile profile, assembly.Version
            )
        )
        |> Seq.map (fun (assembly, token, _, _, _) -> {
            BindingRedirect.AssemblyName = assembly.Name
            Version = assembly.Version.ToString()
            PublicKeyToken = token
            Culture = None
        })
        |> Seq.sort

    applyBindingRedirectsToFolder
        isFirstGroup
        createNewBindingFiles
        cleanBindingRedirects
        root
        allKnownLibNames
        bindingRedirects

/// Determines whether the "FSharp.Core references without redirects: force" warning
/// should be emitted for a project that targets the given profiles and has the given
/// resolved binding-redirect settings for its FSharp.Core reference.
/// Binding redirects (and the App.config files they live in) are only relevant for
/// projects that target the classic .NET Framework (see isNetFrameworkProfile), so the
/// warning would be noise for the others.
/// The profiles are the ones that the project file declares: without any, as when the
/// framework comes from Directory.Build.props, Paket can't tell and doesn't warn.
let shouldWarnAboutFSharpCoreRedirects
    (targetProfiles: TargetProfile list)
    (createBindingRedirects: BindingRedirectsSettings option)
    =
    targetProfiles |> List.exists isNetFrameworkProfile
    && createBindingRedirects <> Some BindingRedirectsSettings.Force

let installForDotnetSDK root (project: ProjectFile) =
    let paketTargetsPath = RestoreProcess.extractRestoreTargets root
    let relativePath = createRelativePath project.FileName paketTargetsPath

    Paket.ProjectFile.removePaketNodes project

    // Only remove+re-add the targets import if it doesn't already exist with the same path.
    // Otherwise we would needlessly move it to the end of the file on every install/restore,
    // which breaks projects that rely on a specific import order (see #3209).
    let alreadyImported =
        project.Document
        |> getDescendants "Import"
        |> List.exists (withAttributeValue "Project" relativePath)

    if not alreadyImported then
        project.RemoveImportForPaketTargets()
        project.AddImportForPaketTargets(relativePath)

/// Warns about the groups with a condition that have clitool packages: the restore references these packages in the
/// projects without the condition.
let internal warnAboutIgnoredConditions (dependenciesFile: DependenciesFile) =
    for KeyValue(groupName, group) in dependenciesFile.Groups do
        let cliTools =
            group.Packages
            |> List.filter (fun p -> p.Kind = PackageRequirementKind.DotnetCliTool)
            |> List.map (fun p -> p.Name.ToString())

        if group.Options.Settings.ReferenceCondition.IsSome && not cliTools.IsEmpty then
            traceWarnfn
                "The condition of group %O doesn't apply to its clitool packages, which are referenced whatever its value: %s"
                groupName
                (String.concat ", " cliTools)

/// Installs all packages from the lock file.
let InstallIntoProjects
    (
        options: InstallerOptions,
        forceTouch,
        dependenciesFile,
        lockFile: LockFile,
        projectsAndReferences: (ProjectFile * ReferencesFile) list,
        updatedGroups,
        touchedPackages: ((GroupName * PackageName * (SemVerInfo option) * (SemVerInfo option)) list) option
    ) =
    let packagesToInstall =
        if options.OnlyReferenced then
            projectsAndReferences
            |> List.map (fun (_, referencesFile) ->
                referencesFile |> lockFile.GetPackageHull |> Seq.map (fun p -> p.Key)
            )
            |> Seq.concat
        else
            lockFile.GetGroupedResolution() |> Seq.map (fun kv -> kv.Key)
        |> Set

    warnAboutIgnoredConditions dependenciesFile

    let touchedProjects = System.Collections.Generic.HashSet<_>()
    tracefn "Created dependency graph (%d packages in total)" packagesToInstall.Count
    let root = Path.GetDirectoryName lockFile.FileName
    RestoreProcess.refreshPaketTargets root

    let model =
        CreateModel(
            options.AlternativeProjectRoot,
            root,
            options.Force,
            dependenciesFile,
            lockFile,
            packagesToInstall,
            updatedGroups
        )
        |> Map.ofArray

    let lookup = lockFile.GetDependencyLookupTable()
    let projectCache = Dictionary<string, ProjectFile option>()

    // the assemblies that the binding redirects read, by path, or None when they can't be read: the files of the
    // packages don't change during the install
    let assemblyCache = Dictionary<string, AssemblyMetadata.AssemblyMetadata option>()

    // whether each package has an assembly for each profile in each group, for the packages that the SDK projects pass
    // on: the packages don't change during the install
    let hasAssemblyCache = Dictionary<GroupName * PackageName * TargetProfile, bool>()

    // the pairs of the assemblies that each project and the projects that it references use, the packages that it
    // passes on, the pairs that it adds to those of Paket 12.0.2, and the packages that its restore writes, for the pass
    // of each group: the binding redirects of every project that references it, and of the project in the other passes,
    // read them, and they depend only on the group, the lock file, and the project references, frameworks and
    // paket.references of the projects, which the install doesn't change
    let graphCache =
        Dictionary<
            string * GroupName,
            Set<PackageName * TargetProfile> *
            Lazy<Set<PackageName>> *
            Set<PackageName * TargetProfile> *
            Lazy<Set<PackageName>>
         >()

    let prefix = dependenciesFile.Directory.Length + 1
    let norm (s: string) = (s.Substring prefix).Replace('\\', '/')

    if projectsAndReferences.Length > 0 then
        verbosefn " - Installing to %d projects" projectsAndReferences.Length

    for project, referenceFile in projectsAndReferences do
        let toolsVersion = project.GetToolsVersion()
        verbosefn "   - %s -> %s (MSBuild %O)" (norm referenceFile.FileName) (norm project.FileName) toolsVersion

        let directDependencies, errorMessages =
            referenceFile.Groups
            |> Seq.collect (fun kv ->
                lockFile.GetRemoteReferencedPackages(referenceFile, kv.Value)
                @ kv.Value.NugetPackages
                |> Seq.map (fun ps ->
                    let group =
                        match lockFile.Groups |> Map.tryFind kv.Key with
                        | Some g -> Choice1Of2 g
                        | None ->
                            Choice2Of2(
                                sprintf
                                    " - %s uses the group %O, but this group was not found in paket.lock."
                                    referenceFile.FileName
                                    kv.Key
                            )

                    let package =
                        match model |> Map.tryFind (kv.Key, ps.Name) with
                        | Some(p, _) -> Choice1Of2 p
                        | None ->
                            Choice2Of2(
                                sprintf
                                    " - %s uses NuGet package %O, but it was not found in the paket.lock file in group %O.%s"
                                    referenceFile.FileName
                                    ps.Name
                                    kv.Key
                                    (lockFile.CheckIfPackageExistsInAnyGroup ps.Name)
                            )

                    match group, package with
                    | Choice1Of2 _, Choice1Of2 package ->
                        ((kv.Key, package.Name), (package.Version, ps.Settings + package.Settings))
                        |> Choice1Of2
                    | Choice2Of2 error1, Choice2Of2 error2 -> Choice2Of2(error1 + "\n" + error2)
                    | Choice2Of2 error, _
                    | _, Choice2Of2 error -> Choice2Of2 error
                )
            )
            |> Seq.partitionAndChoose
                (function
                | Choice1Of2 _ -> true
                | Choice2Of2 _ -> false)
                (function
                | Choice1Of2 resolvedPackage -> Some resolvedPackage
                | _ -> None)
                (function
                | Choice2Of2 errorMessage -> Some errorMessage
                | _ -> None
                )
            |> fun (resolvedPackages, dependencyErrors) -> Map.ofSeq resolvedPackages, dependencyErrors

        let usedPackages, errorMessages =
            let mutable d = directDependencies

            /// we want to treat the settings from the references file through the computation so that it can be used as the base that
            /// the other settings modify. In this way we ensure that references files can override the dependencies file, which in turn overrides the lockfile.
            let usedPackageDependencies, groupErrors =
                directDependencies
                |> Seq.collect (fun u -> lookup.[u.Key] |> Seq.map (fun i -> fst u.Key, u.Value, i))
                |> Seq.partitionAndChoose
                    (fun (groupName, _, _) -> lockFile.Groups |> Map.containsKey groupName)
                    (fun (groupName, (_, parentSettings), dep) ->
                        let group = lockFile.Groups.[groupName]

                        match group.TryFind dep with
                        | None -> None
                        | Some p -> Some((groupName, p.Name), (p.Version, parentSettings + p.Settings))
                    )
                    (fun (groupName, _, _) ->
                        Some(
                            sprintf
                                " - %s uses the group %O, but this group was not found in paket.lock."
                                referenceFile.FileName
                                groupName
                        )
                    )

            for key, settings in usedPackageDependencies do
                if d.ContainsKey key |> not then
                    d <- Map.add key settings d

            d, Seq.append errorMessages groupErrors

        let usedPackages, errorMessages =
            let dict =
                System.Collections.Generic.Dictionary<PackageName, SemVerInfo * bool * FrameworkRestrictions>()

            let errors = ResizeArray()

            usedPackages
            |> Map.filter (fun (_groupName, packageName) (v, settings) ->
                let hasCondition = settings.ReferenceCondition.IsSome

                match dict.TryGetValue packageName with
                | true, (_, true, _) when hasCondition -> true
                | true, (v', _, restrictions') ->
                    let filtered = filterRestrictions settings.FrameworkRestrictions restrictions'
                    dict.[packageName] <- (v, hasCondition, filtered)

                    if v' = v then
                        traceWarnfn
                            "Package %O is referenced through multiple groups in %s (inspect lockfile for details). To resolve this warning use a single group for this project to get a unified dependency resolution or use conditions on the groups."
                            packageName
                            project.FileName

                        false
                    else
                        match settings.FrameworkRestrictions, restrictions' with
                        | ExplicitRestriction r, ExplicitRestriction r2 when not (r.IsSubsetOf r2 || r = r2) -> true
                        | _ ->
                            errors.Add(
                                sprintf
                                    "Package %O is referenced in different versions in %s (%O vs %O), (inspect the lockfile for details) to resolve this either add all dependencies to a single group (to get a unified resolution) or use a condition on both groups and control compilation yourself."
                                    packageName
                                    project.FileName
                                    v'
                                    v
                            )

                            false
                | _ ->
                    dict.Add(packageName, (v, hasCondition, settings.FrameworkRestrictions))
                    true
            )
            |> fun usedPackages -> usedPackages, Seq.append errorMessages errors

        let gitRemotePathPairs, errorMessages =
            ((Seq.empty, Seq.empty), referenceFile.Groups)
            ||> Seq.fold (fun (pathAcc, errorAcc) kv ->
                let refpaths, errors =
                    kv.Value.RemoteFiles
                    |> Seq.partitionAndChoose
                        // reject files with missing group names or who can't be found in the group specified
                        (fun remoteFile ->
                            match lockFile.Groups |> Map.tryFind kv.Key with
                            | None -> false
                            | Some group ->
                                group.RemoteFiles
                                |> Seq.exists (fun f -> Path.GetFileName(f.Name) = remoteFile.Name)
                        )
                        // get the full path of the remote item
                        (fun remoteFile ->
                            let group = lockFile.Groups.[kv.Key]

                            group.RemoteFiles
                            |> Seq.find (fun f -> Path.GetFileName(f.Name) = remoteFile.Name)
                            |> fun file -> Some(remoteFile, (file.FilePath(root, kv.Key)))
                        )
                        (fun remoteFile ->
                            Some(
                                sprintf
                                    "%s references file %s in group %O, but it was not found in the paket.lock file."
                                    referenceFile.FileName
                                    remoteFile.Name
                                    kv.Key
                            )
                        )

                (Seq.append pathAcc refpaths), (Seq.append errorAcc errors)
            )
            |> fun (refpaths, errors) -> Seq.toArray refpaths, Seq.concat [| errorMessages; errors |] |> Seq.toArray

        if toolsVersion >= 15.0 then
            // HACK: just validate that the list of packages contains one named FSharp.Core, if it is a *.fsproj
            if project.Name.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) then
                let fsharpCoreEntry =
                    usedPackages
                    |> Seq.tryFind (fun kv ->
                        let _, x = kv.Key
                        x.CompareString = "fsharp.core"
                    )

                match fsharpCoreEntry with
                | None -> traceWarnfn "F# project %s does not reference FSharp.Core." project.FileName
                | Some kv ->
                    let _, settings = kv.Value

                    if
                        shouldWarnAboutFSharpCoreRedirects
                            (project.GetDeclaredTargetProfiles())
                            settings.CreateBindingRedirects
                    then
                        traceWarnfn
                            "F# project %s references FSharp.Core without specifying \"redirects: force\" in paket.dependencies. This can lead to \"Could not load file or assembly 'FSharp.Core'\" errors at runtime. See https://fsprojects.github.io/Paket/dependencies-file.html#Controlling-assembly-binding-redirects for details."
                            project.FileName

        // if any errors have been found during the installation process thus far, fail and print all errors collected
        if not (Seq.isEmpty errorMessages) then
            failwithf "Installation Errors :\n%s" (String.concat "\n" errorMessages)
        else // start the installation process
            if toolsVersion >= 15.0 then
                installForDotnetSDK root project

                if forceTouch then
                    touchedProjects.Add project |> ignore
                else
                    match touchedPackages with
                    | Some touchedPackages ->
                        let packageInstalled =
                            touchedPackages
                            |> Seq.exists (fun (g, p, _, _) -> project.HasPackageInstalled(g, p))

                        if packageInstalled then
                            touchedProjects.Add project |> ignore
                    | _ -> touchedProjects.Add project |> ignore
            else
                project.UpdateReferences(model, directDependencies, usedPackages)

                Path.Combine(FileInfo(project.FileName).Directory.FullName, Constants.PackagesConfigFile)
                |> updatePackagesConfigFile usedPackages

            let gitRemoteItems =
                gitRemotePathPairs
                |> Seq.map (fun (file, remoteFilePath) ->
                    let link =
                        if file.Link = "." then
                            Path.GetFileName file.Name
                        else
                            Path.Combine(file.Link, Path.GetFileName file.Name)

                    verbosefn "FileName: %s " file.Name

                    let linked = defaultArg file.Settings.Link true
                    let buildAction = project.DetermineBuildActionForRemoteItems file.Name

                    if buildAction <> BuildAction.Reference && linked then
                        {
                            BuildAction = buildAction
                            Include = createRelativePath project.FileName remoteFilePath
                            WithPaketSubNode = true
                            CopyToOutputDirectory = None
                            Link = Some link
                        }
                    else
                        {
                            BuildAction = buildAction
                            WithPaketSubNode = true
                            CopyToOutputDirectory = None
                            Include =
                                if buildAction = BuildAction.Reference then
                                    createRelativePath project.FileName remoteFilePath
                                else
                                    let toDir = Path.GetDirectoryName(project.FileName)
                                    let targetFile = FileInfo(Path.Combine(toDir, link))

                                    if targetFile.Directory.Exists |> not then
                                        targetFile.Directory.Create()

                                    File.Copy(remoteFilePath, targetFile.FullName, true)
                                    createRelativePath project.FileName targetFile.FullName
                            Link = None
                        }
                )
                |> Seq.toList

            if toolsVersion >= 15.0 then
                let resolved = lazy (model |> Map.map (fun k v -> fst v))

                let _referencesFile =
                    Paket.RestoreProcess.RestoreNewSdkProject lockFile resolved lockFile.Groups project None

                processContentFiles root project Map.empty gitRemoteItems options
            else
                processContentFiles root project usedPackages gitRemoteItems options

            project.Save forceTouch
            projectCache.[project.FileName] <- Some project

            let mutable first = true

            let allKnownLibNames =
                model
                |> Seq.map (fun kv -> (snd kv.Value).GetAllLegacyReferenceAndFrameworkReferenceNames())
                |> Set.unionMany

            let commandRedirects =
                if options.Redirects = BindingRedirectsSettings.Off then
                    None
                else
                    Some options.Redirects

            for g in lockFile.Groups do
                let group = g.Value

                let groupRedirects = g.Value.Options.Redirects ++ commandRedirects

                model
                |> Seq.filter (fun kv -> (fst kv.Key) = g.Key)
                |> Seq.map (fun kv ->
                    let packageRedirects =
                        group.Resolution
                        |> Map.tryFind (snd kv.Key)
                        |> Option.bind (fun p -> p.Settings.CreateBindingRedirects ++ groupRedirects)

                    (snd kv.Value, packageRedirects)
                )
                |> applyBindingRedirects
                    first
                    options.CreateNewBindingFiles
                    options.CleanBindingRedirects
                    (FileInfo project.FileName).Directory.FullName
                    g.Key
                    lockFile
                    allKnownLibNames
                    projectCache
                    assemblyCache
                    hasAssemblyCache
                    graphCache
                    (fun key -> model |> Map.tryFind key |> Option.map snd)

                first <- false

    let restoreCacheFile = Path.Combine(root, Constants.PaketRestoreHashFilePath)
    let hash = Paket.RestoreProcess.getLockFileHashFromContent (lockFile.ToString())
    // NIT: We probably need to check if we have really fully restored (could be partial install)
    // Lets see if users report issues
    Paket.RestoreProcess.writeRestoreCache restoreCacheFile {
        PackagesDownloadedHash = hash
        ProjectsRestoredHash = hash
    }

    Paket.RestoreProcess.writeGitignore restoreCacheFile

    for project in
        touchedProjects
        |> Seq.distinctBy (fun p -> p.FileName)
        |> Seq.sortBy (fun p -> p.FileName) do
        tracefn " - Project %O needs to be restored" project.Name
        let di = (FileInfo project.FileName).Directory

        for objDir in Directory.EnumerateDirectories(di.FullName, "obj", SearchOption.AllDirectories) do
            for file in Directory.EnumerateFiles(objDir, "project.assets.json", SearchOption.AllDirectories) do
                try
                    File.Delete file
                with _ ->
                    ()

            for file in Directory.EnumerateFiles(objDir, "*.references", SearchOption.AllDirectories) do
                try
                    File.Delete file
                with _ ->
                    ()

            for file in Directory.EnumerateFiles(objDir, "*.paket.*", SearchOption.AllDirectories) do
                try
                    File.Delete file
                with _ ->
                    ()

/// Installs all packages from the lock file.
let Install
    (options: InstallerOptions, forceTouch, dependenciesFile, lockFile: LockFile, updatedGroups, touchedPackages)
    =
    let root = FileInfo(lockFile.FileName).Directory.FullName

    let projects = RestoreProcess.findAllReferencesFiles root |> returnOrFailMany
    InstallIntoProjects(options, forceTouch, dependenciesFile, lockFile, projects, updatedGroups, touchedPackages)
