/// Paket invokation for In-Script reference loading
namespace ReferenceLoading.Internals

module Logic =

    let paketVersionSortForNugetCacheFolder somethingAndNames =
        somethingAndNames
        |> Seq.map (fun (something, (name: string)) ->
            let splits = name.Split([| '-' |], 2)

            something,
            match splits with
            | [| numbers |] ->
                let splits = numbers.Split('.')

                [|
                    for split in splits do
                        match System.UInt64.TryParse split with
                        | false, _ -> ()
                        | true, v -> v
                |],
                []

            | [| numbers; rest |] ->
                let splits = numbers.Split('.')

                [|
                    for split in splits do
                        match System.UInt64.TryParse split with
                        | false, _ -> ()
                        | true, v -> v
                |],
                [ rest ]
            | _ -> [||], []
        )
        |> Seq.groupBy (fst << snd)
        |> Seq.map (fun (number, versions) ->
            let struo =
                versions
                |> Seq.map (fun (something, (version, rest)) -> something, rest)
                // a release comes before its prereleases
                |> Seq.sortByDescending (fun (_, rest) -> List.isEmpty rest, rest)

            number, struo
        )
        |> Seq.sortByDescending fst
        //|> Seq.concat
        //|> Seq.map fst

    /// The version of a tool in a tool manifest as NuGet normalizes it when dotnet reads it: three numbers, or
    /// four when the last isn't 0, without their leading zeros, without the white space around the version and
    /// around each number, then the prerelease labels with their case, without the build metadata. None when
    /// NuGet refuses it.
    /// `dotnet tool restore` records the tool under that version in the toolResolverCache, and restores it
    /// in the folder of that version in lower case.
    let normalizedNuGetVersion (version: string) =
        let isPart allowLeadingZeros (part: string) =
            part <> ""
            && part
               |> Seq.forall (fun c ->
                   (c >= '0' && c <= '9')
                   || (c >= 'a' && c <= 'z')
                   || (c >= 'A' && c <= 'Z')
                   || c = '-'
               )
            // a number with leading zeros isn't a prerelease label
            && (allowLeadingZeros
                || part.Length = 1
                || part.[0] <> '0'
                || not (part |> Seq.forall (fun c -> c >= '0' && c <= '9')))

        let version = version.Trim()

        let release, metadata =
            match version.IndexOf '+' with
            | -1 -> version, None
            | i -> version.Substring(0, i), Some(version.Substring(i + 1))

        let numbers, labels =
            match release.IndexOf '-' with
            | -1 -> release, None
            | i -> release.Substring(0, i), Some(release.Substring(i + 1))

        let numbers =
            numbers.Split('.')
            |> Array.map (fun number ->
                // NuGet parses each number as an Int32 after String.Trim, and refuses the NUL characters that
                // Int32.TryParse ignores at the end: the digits are checked first
                let number = number.Trim()

                if number = "" || not (number |> Seq.forall (fun c -> c >= '0' && c <= '9')) then
                    None
                else
                    match
                        System.Int32.TryParse(
                            number,
                            System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                    with
                    | true, number -> Some number
                    | false, _ -> None
            )

        let arePartsOf allowLeadingZeros (parts: string option) =
            parts
            |> Option.forall (fun parts -> parts.Split('.') |> Array.forall (isPart allowLeadingZeros))

        if
            numbers.Length > 4
            || Array.contains None numbers
            || not (arePartsOf false labels)
            || not (arePartsOf true metadata)
        then
            None
        else
            let numbers = Array.choose id numbers

            let number i =
                if i < numbers.Length then numbers.[i] else 0

            let revision = if number 3 > 0 then $".%d{number 3}" else ""

            let labels =
                labels |> Option.map (fun labels -> "-" + labels) |> Option.defaultValue ""

            Some $"%d{number 0}.%d{number 1}.%d{number 2}%s{revision}%s{labels}"

    /// The paket tool that a tool manifest declares
    type ManifestPaket = {
        /// As the manifest writes it, which the messages show
        Version: string
        /// As NuGet normalizes it: the version of the toolResolverCache and of the folder of the tool
        NormalizedVersion: string
        /// "rollForward": true, as `dotnet tool install --allow-roll-forward` writes it, for which
        /// `dotnet tool run` runs the tool with --roll-forward Major
        RollForward: bool
    }

    /// A JSON value, with the properties of an object in their order, those written twice included
    type JsonValue =
        | JsonObject of (string * JsonValue) list
        | JsonArray of JsonValue list
        | JsonString of string
        | JsonNumber of string
        | JsonBool of bool
        | JsonNull

    exception private InvalidJson

    /// The JSON value of a text, or None when it isn't JSON, as System.Text.Json reads it by default, as dotnet
    /// reads a tool manifest: without comments or trailing commas, which dotnet refuses. It reads objects and
    /// arrays 64 deep at most, as System.Text.Json does, so that a text can't overflow the stack.
    let parseJson (text: string) =
        // where the reading is, in a cell as closures can't capture a mutable variable
        let i = ref 0
        let fail () = raise InvalidJson

        let isAt (c: char) =
            i.Value < text.Length && text.[i.Value] = c

        let isAtDigit () =
            i.Value < text.Length && text.[i.Value] >= '0' && text.[i.Value] <= '9'

        let isAtText (s: string) =
            System.String.CompareOrdinal(text, i.Value, s, 0, s.Length) = 0

        let advance (count: int) = i.Value <- i.Value + count

        let skipSpace () =
            while isAt ' ' || isAt '\t' || isAt '\n' || isAt '\r' do
                advance 1

        let expect (c: char) = if isAt c then advance 1 else fail ()

        let parseString () =
            expect '"'
            let value = System.Text.StringBuilder()

            while not (isAt '"') do
                // a control character is only written with an escape
                if i.Value >= text.Length || text.[i.Value] < ' ' then
                    fail ()

                if text.[i.Value] <> '\\' then
                    value.Append text.[i.Value] |> ignore
                    advance 1
                else
                    let escaped =
                        if i.Value + 1 < text.Length then
                            text.[i.Value + 1]
                        else
                            fail ()

                    if escaped = 'u' then
                        let hex =
                            if i.Value + 6 <= text.Length then
                                text.Substring(i.Value + 2, 4)
                            else
                                fail ()

                        if not (hex |> Seq.forall System.Uri.IsHexDigit) then
                            fail ()

                        value.Append(char (System.Convert.ToInt32(hex, 16))) |> ignore
                        advance 6
                    else
                        let unescaped =
                            match escaped with
                            | '"'
                            | '\\'
                            | '/' -> escaped
                            | 'b' -> '\b'
                            | 'f' -> '\f'
                            | 'n' -> '\n'
                            | 'r' -> '\r'
                            | 't' -> '\t'
                            | _ -> fail ()

                        value.Append unescaped |> ignore
                        advance 2

            advance 1
            value.ToString()
        // the items of an object or an array, separated by commas, up to its end
        let parseItems (closing: char) (parseItem: unit -> 'item) =
            advance 1
            let items = ResizeArray<'item>()
            skipSpace ()

            if isAt closing then
                advance 1
            else
                let mutable more = true

                while more do
                    items.Add(parseItem ())
                    skipSpace ()

                    if isAt ',' then
                        advance 1
                        skipSpace ()
                    else
                        expect closing
                        more <- false

            List.ofSeq items
        // one or more digits
        let digits () =
            if not (isAtDigit ()) then
                fail ()

            while isAtDigit () do
                advance 1

        let rec parseValue (depth: int) =
            skipSpace ()

            if i.Value >= text.Length then
                fail ()

            match text.[i.Value] with
            | '{'
            | '[' when depth > 64 -> fail ()
            | '{' ->
                parseItems
                    '}'
                    (fun () ->
                        let name = parseString ()
                        skipSpace ()
                        expect ':'
                        name, parseValue (depth + 1)
                    )
                |> JsonObject
            | '[' -> parseItems ']' (fun () -> parseValue (depth + 1)) |> JsonArray
            | '"' -> JsonString(parseString ())
            | _ when isAtText "true" ->
                advance 4
                JsonBool true
            | _ when isAtText "false" ->
                advance 5
                JsonBool false
            | _ when isAtText "null" ->
                advance 4
                JsonNull
            | _ ->
                let start = i.Value

                if isAt '-' then
                    advance 1
                // without a leading zero, as 01
                if isAt '0' then advance 1 else digits ()

                if isAt '.' then
                    advance 1
                    digits ()

                if isAt 'e' || isAt 'E' then
                    advance 1

                    if isAt '+' || isAt '-' then
                        advance 1

                    digits ()

                JsonNumber(text.Substring(start, i.Value - start))

        try
            let value = parseValue 1
            skipSpace ()
            if i.Value < text.Length then None else Some value
        with InvalidJson ->
            None

    /// The value of a property of a JSON object: the last one when it is written twice, as System.Text.Json
    /// gives it
    let private jsonProperty (name: string) (properties: (string * JsonValue) list) =
        properties |> List.tryFindBack (fst >> (=) name) |> Option.map snd

    /// What the content of a tool manifest says of paket: the tool it declares, if any, and whether it is
    /// "isRoot", which dotnet doesn't look above. It reads the manifest as JSON, by its structure, as dotnet
    /// does: only the tools of "tools" count, and "tools", "version", "rollForward" and "isRoot" are read
    /// with their case, the last of each when it is written twice. The paket tool is the first with the ID
    /// "paket", in any case, as dotnet compares the IDs. An Error tells why it refuses a manifest, as dotnet
    /// does: one that isn't JSON, with comments or trailing commas, that isn't a JSON object, without "isRoot"
    /// true or false, with "tools" that isn't an object, or whose paket tool has no version or one that NuGet
    /// refuses. Unlike dotnet, it doesn't check the rest: it reads a manifest that dotnet refuses for the "version"
    /// of the manifest, for another tool, or for the "commands" of the paket tool or a "rollForward" that isn't
    /// true or false, taken as false.
    let paketOfToolManifest (content: string) =
        match parseJson content with
        | Some(JsonObject manifest) ->
            match
                jsonProperty "isRoot" manifest, jsonProperty "tools" manifest |> Option.defaultValue (JsonObject [])
            with
            | Some(JsonBool isRoot), JsonObject tools ->
                match tools |> List.tryFind (fun (id, _) -> id.ToLowerInvariant() = "paket") with
                | None -> Ok(None, isRoot)
                | Some(_, tool) ->
                    let properties =
                        match tool with
                        | JsonObject properties -> properties
                        | _ -> []

                    match jsonProperty "version" properties with
                    | Some(JsonString version) ->
                        match normalizedNuGetVersion version with
                        | Some normalizedVersion ->
                            let rollForward = jsonProperty "rollForward" properties = Some(JsonBool true)

                            Ok(
                                Some {
                                    Version = version
                                    NormalizedVersion = normalizedVersion
                                    RollForward = rollForward
                                },
                                isRoot
                            )
                        // the folder of the tool is looked for under the version: one with a / or a .. would leave the
                        // NuGet packages folder
                        | None -> Error $"the version '%s{version}' of paket isn't a NuGet version"
                    | _ -> Error "the paket tool has no \"version\""
            | Some(JsonBool _), _ -> Error "its \"tools\" isn't an object"
            | _ -> Error "it has no \"isRoot\" true or false"
        | Some _ -> Error "it isn't a JSON object"
        | None -> Error "it isn't JSON, which allows no comment or trailing comma"

    /// The first of the tool manifests up from the script that declares paket, with the paket tool and the folder
    /// that the manifest is for, of the manifests given in order with their folder, which are read one by one with
    /// readManifest. As dotnet, it doesn't read the manifests above an "isRoot" one, nor above one that it refuses,
    /// which gives the Error that tells why.
    let localToolOfManifests (readManifest: string -> string) (manifests: (string * string) seq) =
        manifests
        |> Seq.map (fun (folder, manifest) -> folder, manifest, paketOfToolManifest (readManifest manifest))
        |> Seq.tryFind (fun (_, _, paket) ->
            match paket with
            | Ok(paket, isRoot) -> Option.isSome paket || isRoot
            | Error _ -> true
        )
        |> function
            | Some(folder, manifest, Ok(Some paket, _)) -> Ok(Some(manifest, paket, folder))
            | Some(_, manifest, Error reason) -> Error $"The tool manifest '%s{manifest}' is invalid: %s{reason}."
            | _ -> Ok None

    /// Whether dotnet reads a tool manifest in the root folder of a drive, as the SDK decides it: when
    /// DOTNET_TOOLS_ALLOW_MANIFEST_IN_ROOT is set, only when it is true, in any case, or 1, and else
    /// everywhere but on Windows, where any user can create a folder there
    let allowsManifestInRoot (isWindows: bool) (allowManifestInRoot: string) =
        if System.String.IsNullOrWhiteSpace allowManifestInRoot then
            not isWindows
        else
            System.String.Equals(allowManifestInRoot, "true", System.StringComparison.OrdinalIgnoreCase)
            || allowManifestInRoot = "1"

    /// A folder and its parents, in that order, up to the root folder of its drive, which is left out unless
    /// withRoot
    let folderAndParents (withRoot: bool) (folder: System.IO.DirectoryInfo) =
        folder
        |> Seq.unfold (fun folder -> if isNull folder then None else Some(folder, folder.Parent))
        |> Seq.filter (fun folder -> withRoot || not (isNull folder.Parent))

    /// Where to look for dotnet, in order: the host that runs the script (DOTNET_HOST_PATH, the
    /// running process when it is dotnet, the root of the running runtime), then DOTNET_ROOT, the
    /// PATH and the default install folders. A relative path, which would depend on the current
    /// folder, or on the current drive on Windows, is left out.
    let dotnetCandidates
        (isWindows: bool)
        (getEnvironmentVariable: string -> string)
        (processPath: string option)
        (runtimeDirectory: string option)
        (programFiles: string)
        (userProfile: string)
        =
        let dotnetExe = if isWindows then "dotnet.exe" else "dotnet"
        // file names are compared without case on Windows only
        let nameComparison =
            if isWindows then
                System.StringComparison.OrdinalIgnoreCase
            else
                System.StringComparison.Ordinal

        let inFolder (folders: string list) =
            if List.exists System.String.IsNullOrEmpty folders then
                None
            else
                // on .NET Framework, Path.Combine throws on invalid characters, such as quotes
                try
                    Some(System.IO.Path.Combine(Array.ofList (folders @ [ dotnetExe ])))
                with _ ->
                    None

        let isFullyQualified (path: string) =
            if isWindows then
                // a drive or a UNC path, and not \folder or C:folder, which depend on the current drive or on
                // its current folder
                path.StartsWith(@"\\", System.StringComparison.Ordinal)
                || path.StartsWith("//", System.StringComparison.Ordinal)
                || (path.Length >= 3
                    && System.Char.IsLetter path.[0]
                    && path.[1] = ':'
                    && (path.[2] = '\\' || path.[2] = '/'))
            else
                System.IO.Path.IsPathRooted path

        [
            match getEnvironmentVariable "DOTNET_HOST_PATH" with
            | null
            | "" -> ()
            | path -> yield Some path
            // `dotnet fsi`
            match processPath with
            | Some exe when System.String.Equals(System.IO.Path.GetFileName exe, dotnetExe, nameComparison) ->
                yield Some exe
            | _ -> ()
            // the root of the runtime that runs the script, <root>/shared/Microsoft.NETCore.App/<version>/,
            // and not the folder of the .NET Framework or of a self-contained app
            match runtimeDirectory with
            | None -> ()
            | Some runtimeDirectory ->
                yield
                    try
                        let app = System.IO.DirectoryInfo(runtimeDirectory).Parent
                        let shared = if isNull app then null else app.Parent

                        if
                            not (isNull shared)
                            && not (isNull shared.Parent)
                            && System.String.Equals(app.Name, "Microsoft.NETCore.App", nameComparison)
                            && System.String.Equals(shared.Name, "shared", nameComparison)
                        then
                            inFolder [ shared.Parent.FullName ]
                        else
                            None
                    with _ ->
                        None
            yield inFolder [ getEnvironmentVariable "DOTNET_ROOT" ]
            match getEnvironmentVariable "PATH" with
            | null -> ()
            | path ->
                yield!
                    path.Split(System.IO.Path.PathSeparator)
                    |> Seq.map (fun folder -> inFolder [ folder.Trim '"' ])
            if isWindows then
                // the Program Files of a 32-bit process is Program Files (x86)
                yield inFolder [ getEnvironmentVariable "ProgramW6432"; "dotnet" ]
                yield inFolder [ programFiles; "dotnet" ]
                // the default of dotnet-install.ps1
                yield inFolder [ getEnvironmentVariable "LOCALAPPDATA"; "Microsoft"; "dotnet" ]
            else
                yield inFolder [ "/usr/local/share/dotnet" ]
                yield inFolder [ "/usr/share/dotnet" ]
                yield inFolder [ "/usr/lib/dotnet" ]
                yield inFolder [ "/usr/lib64/dotnet" ]
            // the default of dotnet-install.sh
            yield inFolder [ userProfile; ".dotnet" ]
        ]
        |> List.choose id
        |> List.filter isFullyQualified
        |> List.distinct

    /// The version of Microsoft.NETCore.App that an app asks for in its runtimeconfig.json, and
    /// whether the app runs on a later major version when that one is missing
    type NetCoreApp = {
        Major: int
        Minor: int
        Patch: int
        RollsForwardToLaterMajor: bool
    }

    /// The major, minor and patch numbers of a version, and whether it is a prerelease
    let private parseVersion (version: string) =
        let m =
            System.Text.RegularExpressions.Regex.Match(version, "^(\\d+)\\.(\\d+)\\.(\\d+)(-|$)")

        let number (group: int) =
            match System.Int32.TryParse m.Groups.[group].Value with
            | true, number -> Some number
            | false, _ -> None

        if not m.Success then
            None
        else
            match number 1, number 2, number 3 with
            | Some major, Some minor, Some patch -> Some((major, minor, patch), m.Groups.[4].Value = "-")
            | _ -> None

    /// The Microsoft.NETCore.App that the content of a runtimeconfig.json asks for. It reads the
    /// runtimeconfig.json that the SDK writes, with "name" before "version" and without comments.
    /// A rollForwardOnNoCandidateFx of 2 rolls forward as a rollForward of Major, as the hosts
    /// released so far do. The host of .NET 12 ignores it: a rollForward of Major in its place in the
    /// runtimeconfig.json of the tool fixes that, as the hosts before .NET 12 refuse both.
    let netCoreAppOfRuntimeConfig (content: string) =
        let options = System.Text.RegularExpressions.RegexOptions.IgnoreCase

        let version =
            System.Text.RegularExpressions.Regex.Match(
                content,
                "\"name\"\\s*:\\s*\"Microsoft\\.NETCore\\.App\"[^}]*?\"version\"\\s*:\\s*\"([^\"]+)\"",
                options
            )

        let rollsForwardToLaterMajor =
            System.Text.RegularExpressions.Regex.IsMatch(content, "\"rollForward\"\\s*:\\s*\"(Latest)?Major\"", options)
            || System.Text.RegularExpressions.Regex.IsMatch(
                content,
                "\"rollForwardOnNoCandidateFx\"\\s*:\\s*2\\b",
                options
            )

        if not version.Success then
            None
        else
            parseVersion version.Groups.[1].Value
            |> Option.map (fun ((major, minor, patch), _) -> {
                Major = major
                Minor = minor
                Patch = patch
                RollsForwardToLaterMajor = rollsForwardToLaterMajor
            })

    /// The Microsoft.NETCore.App of an app with the DOTNET_ROLL_FORWARD of the environment, which
    /// the host takes over the roll forward of the runtimeconfig.json
    let withRollForwardVariable (rollForward: string) (netCoreApp: NetCoreApp) =
        match rollForward with
        | null
        | "" -> netCoreApp
        | rollForward ->
            let is (value: string) =
                System.String.Equals(rollForward, value, System.StringComparison.OrdinalIgnoreCase)

            {
                netCoreApp with
                    RollsForwardToLaterMajor = is "Major" || is "LatestMajor"
            }

    /// The Microsoft.NETCore.App of an app that dotnet runs with --roll-forward Major when rollForward,
    /// which the host takes over DOTNET_ROLL_FORWARD and the runtimeconfig.json, or else with the
    /// DOTNET_ROLL_FORWARD of the environment
    let withRollForward (rollForward: bool) (rollForwardVariable: string) (netCoreApp: NetCoreApp) =
        withRollForwardVariable (if rollForward then "Major" else rollForwardVariable) netCoreApp

    /// The arguments of dotnet that run a framework-dependent paket.dll, before the ones of paket: with
    /// --roll-forward Major when rollForward, as `dotnet tool run` runs a local tool whose manifest says
    /// "rollForward": true
    let dotnetArguments (rollForward: bool) (paketDll: string) =
        (if rollForward then "--roll-forward Major " else "") + $"\"%s{paketDll}\" "

    /// Whether one of the runtimes of a dotnet, the folders of its shared/Microsoft.NETCore.App
    /// named after their version, runs an app that asks for that Microsoft.NETCore.App. As the host,
    /// it takes a runtime of the same major version, or of a later one when the app rolls forward,
    /// that isn't below the version asked for, as a prerelease of that version is. The roll forward
    /// of LatestPatch or Disable, which keep the minor version (Disable the whole version), is taken
    /// as Minor.
    let runsApp (netCoreApp: NetCoreApp) (runtimes: string seq) =
        let asked = netCoreApp.Major, netCoreApp.Minor, netCoreApp.Patch

        runtimes
        |> Seq.choose parseVersion
        |> Seq.exists (fun ((major, _, _) as version, isPrerelease) ->
            (if isPrerelease then version > asked else version >= asked)
            && (major = netCoreApp.Major
                || (netCoreApp.RollsForwardToLaterMajor && major > netCoreApp.Major))
        )

    /// The runtimes of a dotnet: the versions in the shared/Microsoft.NETCore.App folder next to it
    /// that have their Microsoft.NETCore.App.deps.json, without which the host passes over them.
    /// None when there is no such folder, as next to a link like /usr/bin/dotnet.
    let runtimesOfDotnet (dotnet: string) =
        let runtimes =
            System.IO.DirectoryInfo(
                System.IO.Path.Combine(System.IO.Path.GetDirectoryName dotnet, "shared", "Microsoft.NETCore.App")
            )

        if not runtimes.Exists then
            None
        else
            runtimes.GetDirectories()
            |> Array.filter (fun runtime ->
                System.IO.File.Exists(System.IO.Path.Combine(runtime.FullName, "Microsoft.NETCore.App.deps.json"))
            )
            |> Array.map (fun runtime -> runtime.Name)
            |> List.ofArray
            |> Some

    /// The first dotnet known to run the app, or else the first one whose runtimes are unknown, as
    /// for a link like /usr/bin/dotnet, or else the first one, which says what runtime is missing.
    /// It stops at the first dotnet known to run the app, without looking at the next ones.
    let pickDotnet (runsTheApp: string -> bool option) (dotnets: string seq) =
        let rated =
            dotnets |> Seq.map (fun dotnet -> dotnet, runsTheApp dotnet) |> Seq.cache

        rated
        |> Seq.tryFind (fun (_, runs) -> runs = Some true)
        |> Option.orElseWith (fun () -> rated |> Seq.tryFind (fun (_, runs) -> Option.isNone runs))
        |> Option.orElseWith (fun () -> Seq.tryHead rated)
        |> Option.map fst

    /// The dotnet to run a framework-dependent paket.dll: of dotnets, the one that pickDotnet picks for
    /// the Microsoft.NETCore.App that its runtimeconfig.json asks for, with --roll-forward Major when
    /// rollForward, which the host takes over DOTNET_ROLL_FORWARD, or else with rollForwardVariable, the
    /// DOTNET_ROLL_FORWARD of the environment
    let findDotnet (rollForwardVariable: string) (dotnets: string seq) (rollForward: bool) (paketDll: string) =
        let netCoreApp =
            try
                System.IO.Path.ChangeExtension(paketDll, ".runtimeconfig.json")
                |> System.IO.File.ReadAllText
                |> netCoreAppOfRuntimeConfig
                |> Option.map (withRollForward rollForward rollForwardVariable)
            with _ ->
                None

        let runsPaket (dotnet: string) =
            match netCoreApp with
            | None -> None
            | Some netCoreApp ->
                try
                    runtimesOfDotnet dotnet |> Option.map (runsApp netCoreApp)
                with _ ->
                    None

        dotnets |> pickDotnet runsPaket

    /// Whether a dotnet has an SDK, which `dotnet nuget` needs: a folder of the sdk folder next to it
    /// with the dotnet.dll of an SDK. None when there is no shared folder next to it either, as next
    /// to a link like /usr/bin/dotnet.
    let hasSdk (dotnet: string) =
        let folder = System.IO.Path.GetDirectoryName dotnet
        let sdks = System.IO.DirectoryInfo(System.IO.Path.Combine(folder, "sdk"))

        if
            sdks.Exists
            && sdks.GetDirectories()
               |> Array.exists (fun sdk -> System.IO.File.Exists(System.IO.Path.Combine(sdk.FullName, "dotnet.dll")))
        then
            Some true
        elif System.IO.Directory.Exists(System.IO.Path.Combine(folder, "shared")) then
            Some false
        else
            None

    /// The paket.dll files that `dotnet tool restore` recorded for a version of paket, in the content
    /// of the .dotnet/toolResolverCache/1/paket file of the dotnet home folder, which `dotnet tool run`
    /// reads: the PathToExecutable of the paket command of that version that dotnet runs, for any
    /// target framework. It reads the JSON that the SDK writes, an array of objects.
    let paketDllsOfToolResolverCache (version: string) (content: string) =
        let rows =
            match parseJson content with
            | Some(JsonArray rows) -> rows
            | _ -> []

        rows
        |> List.choose (
            function
            | JsonObject row ->
                let value (name: string) =
                    match jsonProperty name row with
                    | Some(JsonString value) -> Some value
                    | _ -> None

                if
                    value "Name" = Some "paket"
                    // and not an executable, as a tool package for a runtime can have
                    && value "Runner" = Some "dotnet"
                    && value "Version"
                       |> Option.exists (fun recorded ->
                           System.String.Equals(recorded, version, System.StringComparison.OrdinalIgnoreCase)
                       )
                then
                    value "PathToExecutable"
                else
                    None
            | _ -> None
        )

    /// The folders of the Paket .NET tool in a NuGet packages folder and in the one of the user
    /// profile, ~/.nuget/packages, in that order and once each, without case on Windows. A folder
    /// with characters that .NET Framework refuses in a path is left out.
    let paketFolders (isWindows: bool) (nugetPackages: string option) (userProfile: string) =
        [
            match nugetPackages with
            | Some nugetPackages -> yield [| nugetPackages; "paket" |]
            | None -> ()
            if not (System.String.IsNullOrEmpty userProfile) then
                yield [| userProfile; ".nuget"; "packages"; "paket" |]
        ]
        |> List.choose (fun parts ->
            try
                Some(System.IO.Path.GetFullPath(System.IO.Path.Combine parts))
            with _ ->
                None
        )
        |> List.distinctBy (fun folder -> if isWindows then folder.ToUpperInvariant() else folder)

    /// The folder in the output of `dotnet nuget locals global-packages --list`, or in a line of it, which
    /// is global-packages: <folder>, or info : global-packages: <folder> before NuGet 5.5 (SDK 3.1.200).
    /// A relative folder, one with a character that the output couldn't encode, or one that .NET Framework
    /// refuses in a path, is left out.
    let globalPackagesOfNuGetLocals (output: string) =
        let info = "info : "
        let prefix = "global-packages:"

        output.Split([| '\r'; '\n' |], System.StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun line ->
            if line.StartsWith(info, System.StringComparison.Ordinal) then
                line.Substring info.Length
            else
                line
        )
        |> Array.tryPick (fun line ->
            if line.StartsWith(prefix, System.StringComparison.Ordinal) then
                Some(line.Substring(prefix.Length).Trim())
            else
                None
        )
        // U+FFFD for bytes that aren't UTF-8, as from the OEM code page of the console on Windows before
        // 10 1909, where the SDK doesn't switch its output to UTF-8; on .NET Framework, IsPathRooted throws on
        // quotes, which would end F# Interactive from the output handler of runNuGetLocals
        |> Option.filter (fun folder ->
            folder.IndexOf '\uFFFD' < 0
            && (try
                    System.IO.Path.IsPathRooted folder
                with _ ->
                    false)
        )

    /// What nugetPackagesFolder tells of the NuGet packages folder of a folder
    type NuGetPackagesFolder =
        /// the folder, or None when neither NUGET_PACKAGES nor dotnet gives one
        | Known of string option
        /// the dotnet of `dotnet nuget locals` didn't exit within 30 seconds, as with an SDK that hangs, which
        /// would hang again; with the folder that its output gave until then, if any
        | TimedOut of string option

    /// Process.Kill(bool) of .NET Core 3.0 and later, which kills the child processes too; null on .NET
    /// Framework
    let processKillTree =
        typeof<System.Diagnostics.Process>.GetMethod("Kill", [| typeof<bool> |])

    /// Kills a process with its child processes, as the one of NuGet that `dotnet nuget` starts, with
    /// processKillTree; else the process only. Once the process exited, only processKillTree on Windows
    /// still finds the processes that it started, from its handle, and theirs through the ones that still
    /// run: on Linux and macOS it no longer looks for them, and on .NET Framework Kill() fails.
    let killProcessTree (p: System.Diagnostics.Process) =
        try
            match processKillTree with
            | null -> p.Kill()
            | kill -> kill.Invoke(p, [| box true |]) |> ignore
        with _ ->
            ()

    /// Runs `dotnet nuget locals global-packages --list` with startInfo, which redirects its output and
    /// its errors, and tells the NuGet packages folder that it gives: Known None when the command fails,
    /// or its output has no full path, by its end or within outputTimeout milliseconds after dotnet exits.
    /// TimedOut when dotnet doesn't exit within exitTimeout milliseconds, with the folder of its output until
    /// then. killsLeftOver tells whether killProcessTree still finds the processes that dotnet started and
    /// left running once it exited, as on Windows: the end of the output is then waited for, within
    /// outputTimeout milliseconds after dotnet exits in all, and what keeps it open is killed if
    /// killProcessTree finds it.
    let runNuGetLocals
        (killsLeftOver: bool)
        (exitTimeout: int)
        (outputTimeout: int)
        (startInfo: System.Diagnostics.ProcessStartInfo)
        =
        use p = System.Diagnostics.Process.Start startInfo
        // the folder of the line that has one, or None at the end of the output: the folder is taken
        // without waiting for the end of an output that a process left running by dotnet keeps open
        let folder = System.Threading.Tasks.TaskCompletionSource<string option>()
        let ended = System.Threading.Tasks.TaskCompletionSource<bool>()

        p.OutputDataReceived.Add(fun line ->
            match line.Data with
            | null ->
                folder.TrySetResult None |> ignore
                ended.TrySetResult true |> ignore
            | line ->
                match globalPackagesOfNuGetLocals line with
                | Some packages -> folder.TrySetResult(Some packages) |> ignore
                | None -> ()
        )
        // both read while it runs, so that neither pipe fills up
        p.BeginOutputReadLine()
        p.BeginErrorReadLine()
        // a process that the dotnet that exited left running, and that keeps its output open, is killed
        // where killProcessTree still finds it, the only place where the end of the output is waited for
        // after a failure or a folder
        let killLeftOver (wait: int) =
            if killsLeftOver && not (ended.Task.Wait wait) then
                killProcessTree p
        // an SDK that hangs doesn't block the script, nor stays running where processKillTree kills the
        // process of NuGet too; the folder that it gave is taken before the kill ends its output
        if not (p.WaitForExit exitTimeout) then
            let packages = if folder.Task.IsCompleted then folder.Task.Result else None
            killProcessTree p
            TimedOut packages
        else
            // the folder and the end of the output are waited for within outputTimeout milliseconds in all
            let exited = System.Diagnostics.Stopwatch.StartNew()
            // the output of a dotnet that failed is discarded
            if p.ExitCode <> 0 then
                killLeftOver outputTimeout
                Known None
            // a dotnet that exited didn't hang, even when a process it left running keeps its output open: the
            // next folder is still asked
            elif folder.Task.Wait outputTimeout then
                killLeftOver (max 0 (outputTimeout - int exited.ElapsedMilliseconds))
                Known folder.Task.Result
            else
                // the output didn't end either
                killLeftOver 0
                Known None

    /// The NuGet packages folder of a folder, as nugetPackagesFolder tells it, for one resolution:
    /// nugetPackagesFolder runs at most once per folder, compared as a string, and for no other folder
    /// after a run that timed out: a folder not asked before it is then None.
    let nugetPackagesFolderOnce (nugetPackagesFolder: string -> NuGetPackagesFolder) =
        let folders = System.Collections.Generic.Dictionary<string, string option>()
        let timedOut = ref false

        fun (folder: string) ->
            match folders.TryGetValue folder with
            | true, packages -> packages
            | false, _ ->
                let packages =
                    if timedOut.Value then
                        None
                    else
                        match nugetPackagesFolder folder with
                        | Known packages -> packages
                        | TimedOut packages ->
                            timedOut.Value <- true
                            packages

                folders.[folder] <- packages
                packages

    /// Where a global tool of paket is, in ~/.dotnet/tools and then ~/.paket. None without a user profile,
    /// and not relative to the current folder when HOME is empty. A path with characters that .NET Framework
    /// refuses in a path, such as quotes, is left out.
    let globalToolPaths (executable: string) (userProfile: string) =
        if System.String.IsNullOrEmpty userProfile then
            []
        else
            [
                [| userProfile; ".dotnet"; "tools"; executable |]
                [| userProfile; ".paket"; executable |]
            ]
            |> List.choose (fun parts ->
                try
                    Some(System.IO.Path.Combine parts)
                with _ ->
                    None
            )

    /// Why the local tool doesn't run, which the warnings and errors of a paket that runs in its place repeat, as
    /// it may be another version: that it isn't restored when localTool, the manifest that declares paket, says
    /// so, or else invalidManifest, that the lookup reached a manifest that dotnet refuses, which may have
    /// declared paket
    let localToolProblem (invalidManifest: string option) (localTool: (string * Result<string * bool, string>) option) =
        match localTool with
        | Some(_, Error notRestored) -> Some notRestored
        | _ -> invalidManifest

    /// The error when #r "paket:" finds no Paket: the message of why the local tool doesn't run, that it isn't
    /// restored when the manifest declares paket, or that the lookup reached a manifest that dotnet refuses, or
    /// else that Paket wasn't found, with the locations looked in, if any. There is none without a user profile,
    /// NUGET_PACKAGES or a dotnet that tells the NuGet packages folder.
    let paketNotFound (localToolProblem: string option) (scriptDir: string) (locations: string list) =
        match localToolProblem with
        | Some localToolProblem -> localToolProblem
        | None ->
            let locations =
                match locations with
                | [] -> "."
                | locations ->
                    ", or in those locations:\n\n"
                    + (locations
                       |> List.map (fun location -> " - " + location)
                       |> String.concat System.Environment.NewLine)

            $"Paket was not found in '%s{scriptDir}' or a parent directory, as a local tool%s{locations}\n\nPlease install the Paket .NET tool: dotnet tool install paket"

    /// The Paket that #r "paket:" runs
    type PaketToRun =
        /// an executable: Paket installed with --tool-path, or a global tool
        | PaketExe of string
        /// a paket.dll that dotnet runs: the local tool, or the most recent Paket .NET tool restored; with
        /// --roll-forward Major when rollForward
        | PaketDll of paketDll: string * rollForward: bool

    /// The Paket that #r "paket:" runs, or None when there is none, with the warnings it gives on the way.
    /// localTool is the manifest that declares paket, with the paket.dll of its local tool and the
    /// rollForward of the manifest, or else the message that it isn't restored. A Paket installed with
    /// --tool-path only runs without such a manifest, as in the targets: it can be an older Paket, such as
    /// the paket.exe or bootstrapper of Paket 11, and a warning says that it is skipped, unless it is the
    /// global tool of ~/.paket. When the local tool isn't restored, a global tool still runs, or else the
    /// most recent Paket .NET tool restored, with a warning that it may be another version; the latter runs
    /// without the rollForward of the manifest, which is for the local tool. invalidManifest is the message
    /// that the lookup of the local tool reached a manifest that dotnet refuses, which may have declared paket:
    /// the Paket that runs then is the one that would run without a manifest that declares paket, with a
    /// warning that it may be another version. globalTool and restoredTool are only looked for when needed,
    /// in that order.
    let choosePaket
        (warn: string -> unit)
        (invalidManifest: string option)
        (localTool: (string * Result<string * bool, string>) option)
        (toolPathExe: string option)
        (isGlobalToolPath: string -> bool)
        (globalTool: unit -> string option)
        (restoredTool: unit -> string option)
        =
        let insteadOfLocalTool (paket: string) =
            localToolProblem invalidManifest localTool
            |> Option.iter (fun problem -> warn $"%s{problem} Running %s{paket} instead, which may be another version.")

        match localTool, toolPathExe with
        | None, Some paketExe ->
            insteadOfLocalTool paketExe
            Some(PaketExe paketExe)
        | _ ->

            match localTool, toolPathExe with
            | Some(manifest, paketDll), Some paketExe when not (isGlobalToolPath paketExe) ->
                // when the local tool isn't restored, the next warning tells what runs instead, or else the error asks
                // to restore it
                let runsInstead =
                    match paketDll with
                    | Ok _ -> ", which runs instead"
                    | Error _ -> ""

                warn
                    $"Ignoring %s{paketExe}: '%s{manifest}' declares paket%s{runsInstead}. Delete it if it is an older Paket, such as the paket.exe or bootstrapper of Paket 11."
            | _ -> ()

            match localTool with
            | Some(_, Ok(paketDll, rollForward)) -> Some(PaketDll(paketDll, rollForward))
            | _ ->

                match globalTool () with
                | Some paketExe ->
                    insteadOfLocalTool "a global tool"
                    Some(PaketExe paketExe)
                | None ->
                    match restoredTool () with
                    | Some paketDll ->
                        insteadOfLocalTool "the most recent Paket .NET tool restored"
                        Some(PaketDll(paketDll, false))
                    | None -> None

namespace ReferenceLoading

module internal PaketHandler =

    open System
    open System.IO

    let PM_DIR = ".paket"

    let userProfile =
        let res = Environment.GetEnvironmentVariable("USERPROFILE")

        if System.String.IsNullOrEmpty res then
            Environment.GetEnvironmentVariable("HOME")
        else
            res

    let tweakTargetFramework =
        function
        | "net5.0" -> "net50"
        | "netcoreapp5.0" -> "net50"
        | targetFramework -> targetFramework

    let MakeDependencyManagerCommand scriptType packageManagerTargetFramework projectRootDirArgument =
        let packageManagerTargetFramework =
            tweakTargetFramework packageManagerTargetFramework

        sprintf
            "install --generate-load-scripts --load-script-type %s --load-script-framework %s project-root \"%s\""
            scriptType
            packageManagerTargetFramework
            (System.IO.Path.GetFullPath projectRootDirArgument)

    let isWindows =
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
            System.Runtime.InteropServices.OSPlatform.Windows
        )

    /// The executable `dotnet tool install paket --tool-path` writes
    let toolPathExecutable = if isWindows then "paket.exe" else "paket"

    /// The folders that a tool manifest or a Paket installed with --tool-path is looked for in: the folder of
    /// the script and its parents, without the root folder of a drive where dotnet doesn't read a manifest,
    /// as on Windows, where any user can create a folder there
    let lookupFolders (baseDir: DirectoryInfo) =
        let withRoot =
            Internals.Logic.allowsManifestInRoot
                isWindows
                (Environment.GetEnvironmentVariable "DOTNET_TOOLS_ALLOW_MANIFEST_IN_ROOT")

        Internals.Logic.folderAndParents withRoot baseDir

    /// Walks up directory structure and tries to find paket installed with --tool-path
    let findPaketExe (prioritizedSearchPaths: string seq) (baseDir: DirectoryInfo) =
        let dirs = [
            yield! Seq.map DirectoryInfo prioritizedSearchPaths
            yield! lookupFolders baseDir
        ]

        // for each given directory, we look for paket and .paket/paket
        dirs
        |> Seq.collect (fun dir -> [ dir; yield! dir.GetDirectories(PM_DIR) ])
        |> Seq.map (fun dir -> Path.Combine(dir.FullName, toolPathExecutable))
        |> Seq.tryFind File.Exists

    /// Whether paket installed with --tool-path is the global tool of ~/.paket, which the walk up from
    /// a script in the home folder finds too
    let isGlobalToolPath (paketExe: string) =
        not (String.IsNullOrEmpty userProfile)
        && String.Equals(
            Path.GetDirectoryName paketExe,
            Path.GetFullPath(Path.Combine(userProfile, PM_DIR)),
            StringComparison.OrdinalIgnoreCase
        )

    /// paket.dll of a version of the Paket .NET tool restored into the NuGet packages folder
    let tryFindToolDll (versionFolder: DirectoryInfo) =
        let tools = DirectoryInfo(Path.Combine(versionFolder.FullName, "tools"))

        if not tools.Exists then
            None
        else
            tools.GetDirectories()
            |> Seq.map (fun frameworkFolder -> Path.Combine(frameworkFolder.FullName, "any", "paket.dll"))
            |> Seq.tryFind File.Exists

    /// The first tool manifest up from the directory that has paket, with the paket tool it declares and
    /// the folder that the manifest is for: the one of dotnet-tools.json or of its .config folder,
    /// where `dotnet tool restore` is run. As dotnet, it doesn't look above an "isRoot" manifest, nor
    /// above one that it refuses, which gives the Error that tells why, and skips the root folder of a
    /// drive where it doesn't read a manifest.
    let findLocalTool (baseDir: DirectoryInfo) =
        lookupFolders baseDir
        |> Seq.collect (fun dir -> [
            dir.FullName, Path.Combine(dir.FullName, ".config", "dotnet-tools.json")
            dir.FullName, Path.Combine(dir.FullName, "dotnet-tools.json")
        ])
        |> Seq.filter (snd >> File.Exists)
        |> Internals.Logic.localToolOfManifests File.ReadAllText

    /// The dotnetCandidates that exist, each one checked for existence once, when an enumeration
    /// first reaches it
    let existingDotnets () =
        let processPath =
            try
                use current = System.Diagnostics.Process.GetCurrentProcess()
                use mainModule = current.MainModule
                Option.ofObj mainModule.FileName
            with _ ->
                None

        let runtimeDirectory =
            try
                Some(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory())
            with _ ->
                None

        Internals.Logic.dotnetCandidates
            isWindows
            Environment.GetEnvironmentVariable
            processPath
            runtimeDirectory
            (Environment.GetFolderPath Environment.SpecialFolder.ProgramFiles)
            userProfile
        |> Seq.filter File.Exists
        |> Seq.cache

    /// The dotnet to run `dotnet nuget`: of the dotnets of existingDotnets, the one that pickDotnet picks
    /// with hasSdk
    let findSdkDotnet (dotnets: string seq) =
        dotnets
        // an sdk folder that can't be listed is unknown
        |> Internals.Logic.pickDotnet (fun dotnet ->
            try
                Internals.Logic.hasSdk dotnet
            with _ ->
                None
        )

    /// The NuGet packages folder of a folder, as `dotnet nuget locals global-packages --list` gives it
    /// there from the nuget.config files, run with sdkDotnet, the dotnet of findSdkDotnet, which is only
    /// looked for when needed. NUGET_PACKAGES, which NuGet takes first, is taken without running dotnet,
    /// and only when it is a full path, as NuGet requires. Known None otherwise, or when dotnet doesn't
    /// tell it: there is no dotnet, the command fails, or its output has no full path, by its end or
    /// within 5 seconds after dotnet exits. TimedOut when dotnet doesn't exit within 30 seconds, with the
    /// folder of its output until then.
    let nugetPackagesFolder (sdkDotnet: Lazy<string option>) (folder: string) =
        match Environment.GetEnvironmentVariable "NUGET_PACKAGES" with
        | null
        | "" ->
            sdkDotnet.Value
            |> Option.map (fun dotnet ->
                try
                    let newStartInfo () =
                        System.Diagnostics.ProcessStartInfo(
                            FileName = dotnet,
                            Arguments = "nuget locals global-packages --list",
                            WorkingDirectory = folder,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            CreateNoWindow = true,
                            UseShellExecute = false
                        )

                    let startInfo =
                        try
                            let startInfo = newStartInfo ()
                            startInfo.Environment.["DOTNET_NOLOGO"] <- "1"
                            startInfo.Environment.["DOTNET_CLI_UI_LANGUAGE"] <- "en"
                            // the first use of an SDK doesn't create the ASP.NET Core development certificate,
                            // nor check the workloads, whose message would be lost
                            startInfo.Environment.["DOTNET_GENERATE_ASPNET_CERTIFICATE"] <- "false"
                            startInfo.Environment.["DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK"] <- "true"
                            startInfo
                        // on .NET Framework, Environment throws when two variables differ only by case, as the
                        // TMP and tmp of Git Bash, and keeps the variables read until then: a new start info
                        // runs dotnet with all the variables of F# Interactive instead
                        with _ ->
                            newStartInfo ()
                    // what recent SDKs write on Windows 10 1909 and later, and elsewhere with a UTF-8 locale
                    startInfo.StandardOutputEncoding <- Text.Encoding.UTF8
                    let killsLeftOver = isWindows && not (isNull Internals.Logic.processKillTree)
                    Internals.Logic.runNuGetLocals killsLeftOver 30000 5000 startInfo
                with _ ->
                    Internals.Logic.Known None
            )
            |> Option.defaultValue (Internals.Logic.Known None)
        // as NuGet, which refuses a relative one; on .NET Framework, IsPathRooted throws on quotes
        | folder when
            (try
                Path.IsPathRooted folder
             with _ ->
                 false)
            ->
            Internals.Logic.Known(Some folder)
        | _ -> Internals.Logic.Known None

    /// The folders of the Paket .NET tool in the NuGet packages folders of a folder: the one that
    /// nugetPackages gives, then the one of ~/.nuget/packages, for a tool restored from another folder
    /// or when nugetPackages gives none. nugetPackages is the nugetPackagesFolderOnce of the resolution.
    let paketFoldersOfNuGetPackages (nugetPackages: string -> string option) (folder: string) =
        Internals.Logic.paketFolders isWindows (nugetPackages folder) userProfile

    /// The paket.dll of a version of the local tool that `dotnet tool run` runs: the one that
    /// `dotnet tool restore` recorded in the toolResolverCache of the dotnet home folder, DOTNET_CLI_HOME
    /// or else the user profile, if it exists
    let paketDllOfToolResolverCache (version: string) =
        let dotnetHome =
            match Environment.GetEnvironmentVariable "DOTNET_CLI_HOME" with
            | null
            | "" -> userProfile
            | dotnetHome -> dotnetHome

        try
            if String.IsNullOrEmpty dotnetHome then
                None
            else
                let cache = Path.Combine(dotnetHome, ".dotnet", "toolResolverCache", "1", "paket")

                if not (File.Exists cache) then
                    None
                else
                    File.ReadAllText cache
                    |> Internals.Logic.paketDllsOfToolResolverCache version
                    |> List.tryFind File.Exists
        with _ ->
            None

    /// A program as a command line shows it, in quotes when its path has a space, as
    /// C:\Program Files\dotnet\dotnet.exe
    let quoteProgram (path: string) =
        if path.Contains " " then "\"" + path + "\"" else path

    /// The dotnet that findDotnet picks among dotnets, the ones of existingDotnets, with rollForward and
    /// the DOTNET_ROLL_FORWARD of the environment, and the arguments that run a framework-dependent
    /// paket.dll, with --roll-forward Major when rollForward; fails when there is no dotnet
    let dotnetCommand (dotnets: string seq) (rollForward: bool) (paketDll: string) =
        match
            Internals.Logic.findDotnet
                (Environment.GetEnvironmentVariable "DOTNET_ROLL_FORWARD")
                dotnets
                rollForward
                paketDll
        with
        | Some dotnet -> dotnet, Internals.Logic.dotnetArguments rollForward paketDll
        | None ->
            failwith
                $"No dotnet was found to run '%s{paketDll}'. Please set DOTNET_ROOT to the folder of dotnet in the environment of the IDE or app that runs F# Interactive, or add that folder to its PATH."

    /// Resolves absolute load script location: something like
    /// baseDir/.paket/load/scriptName
    /// or
    /// baseDir/.paket/load/frameworkDir/scriptName
    let GetPaketLoadScriptLocation baseDir optionalFrameworkDir scriptName =
        let paketLoadFolder = System.IO.Path.Combine(PM_DIR, "load")

        let frameworkDir =
            match optionalFrameworkDir with
            | None -> paketLoadFolder
            | Some frameworkDir -> System.IO.Path.Combine(paketLoadFolder, frameworkDir)

        System.IO.Path.Combine(baseDir, frameworkDir, scriptName)


    /// Resolve packages loaded into scripts using `paket:` in `#r` directives such as `#r @"paket: nuget AmazingNugetPackage"`.
    /// <remarks>This function will throw if the resolution is not successful, or if the tool or a dotnet to run it wasn't found</remarks>
    /// <param name="fileType">A string given to paket command to select the output language. Can be `fsx` or `csx`</param>
    /// <param name="targetFramework">A string given to paket command to fix the framework.</param>
    /// <param name="prioritizedSearchPaths">List of directories which are checked first to resolve paket installed with --tool-path.</param>
    /// <param name="scriptDir"The folder containing the script</param>
    /// <param name="scriptName">filename for the script (not necessarily existing if interactive evaluation)</param>
    /// <param name="packageManagerTextLinesFromScript">Package manager text lines from script, those are meant to be just the inner part, without `#r "paket:` prefix</param>
    let ResolveDependenciesForLanguage
        (
            fileType,
            targetFramework: string,
            prioritizedSearchPaths: string seq,
            scriptDir: string,
            scriptName: string,
            packageManagerTextLinesFromScript: string seq
        ) =
        let hashString (str: string) =
            // https://andrewlock.net/why-is-string-gethashcode-different-each-time-i-run-my-program-in-net-core/
            let mutable hash1 = (5381 <<< 16) + 5381
            let mutable hash2 = hash1

            if str.Length = 0 then
                hash2
            else
                for i in 0..2 .. str.Length do
                    if i < str.Length then
                        hash1 <- ((hash1 <<< 5) + hash1) ^^^ (int str.[i])

                    if i + 1 < str.Length then
                        hash2 <- ((hash2 <<< 5) + hash2) ^^^ (int str.[i + 1])

                hash1 + (hash2 * 1566083941)

        let scriptDirHash = abs (hashString (scriptDir + scriptName))

        let workingDir =
            Path.Combine(Path.GetTempPath(), "script-packages", string scriptDirHash)

        let depsFileName = "paket.dependencies"
        let workingDirSpecFile = FileInfo(Path.Combine(workingDir, depsFileName))

        if not (Directory.Exists workingDir) then
            Directory.CreateDirectory workingDir |> ignore

        let packageManagerTextLinesFromScript =
            packageManagerTextLinesFromScript
            |> Seq.toList
            |> List.filter (not << String.IsNullOrWhiteSpace)

        let rootDir, packageManagerTextLines =
            let rec findSpecFile dir =
                let fi = FileInfo(Path.Combine(dir, depsFileName))

                if fi.Exists then
                    let lockfileName = "paket.lock"
                    let lockFile = FileInfo(Path.Combine(fi.Directory.FullName, lockfileName))
                    let depsFileLines = File.ReadAllLines fi.FullName

                    if lockFile.Exists then
                        let originalDepsFile = FileInfo(workingDirSpecFile.FullName + ".original")

                        if
                            not originalDepsFile.Exists
                            || File.ReadAllLines originalDepsFile.FullName <> depsFileLines
                        then
                            File.Copy(fi.FullName, originalDepsFile.FullName, true)
                            let targetLockFile = FileInfo(Path.Combine(workingDir, lockfileName))
                            File.Copy(lockFile.FullName, targetLockFile.FullName, true)

                    let lines =
                        if List.isEmpty packageManagerTextLinesFromScript then
                            Array.toList depsFileLines
                        else
                            (Array.toList depsFileLines)
                            @ ("group Main" :: packageManagerTextLinesFromScript)

                    fi.Directory.FullName, lines
                elif not (isNull fi.Directory.Parent) then
                    findSpecFile fi.Directory.Parent.FullName
                else
                    let withImplicitSource =
                        match packageManagerTextLinesFromScript with
                        | line :: _ when line.StartsWith "source" -> packageManagerTextLinesFromScript
                        | _ -> "source https://nuget.org/api/v2" :: packageManagerTextLinesFromScript

                    workingDir, ("framework: " + targetFramework) :: withImplicitSource

            findSpecFile scriptDir

        /// hardcoded to load the "Main" group (implicit in paket)
        let loadScript =
            GetPaketLoadScriptLocation
                workingDir
                (Some(tweakTargetFramework targetFramework))
                ("main.group." + fileType)

        let additionalIncludeFolders () =
            [ Path.Combine(workingDir, "paket-files") ] |> List.filter Directory.Exists

        if
            workingDirSpecFile.Exists
            && (File.ReadAllLines(workingDirSpecFile.FullName) |> Array.toList) = packageManagerTextLines
            && File.Exists loadScript
        then
            (loadScript, additionalIncludeFolders ())
        else
            // a line after the :paket> prefix, with only the prefix in that color
            let writeLine (color: ConsoleColor) (message: string) =
                Console.ForegroundColor <- color
                Console.Write ":paket>"
                Console.ResetColor()
                Console.WriteLine(" " + message)

            let warn = writeLine ConsoleColor.Yellow
            // looked for once, when needed: the dotnets, both for the one that runs a paket.dll and for the one
            // with an SDK that `dotnet nuget locals` needs
            let dotnets = lazy (existingDotnets ())
            let sdkDotnet = lazy (findSdkDotnet dotnets.Value)
            // the folder of the manifest is often the folder of the script: `dotnet nuget locals` runs at most once
            // per folder, and in no other folder after a run that timed out, as the same dotnet would hang again
            let nugetPackages =
                Internals.Logic.nugetPackagesFolderOnce (nugetPackagesFolder sdkDotnet)
            // the folder of the script, which findLocalTool walks up from: when the manifest is for that folder,
            // findLocalTool gives the FullName that paketFolders below asks nugetPackages for, which runs once for both
            let scriptFolder = DirectoryInfo scriptDir
            // the manifest that declares paket, or the message that the lookup reached a manifest that dotnet refuses
            let foundLocalTool, invalidManifest =
                match findLocalTool scriptFolder with
                | Ok foundLocalTool -> foundLocalTool, None
                | Error invalidManifest -> None, Some invalidManifest
            // the manifest that declares paket, with the paket.dll of its local tool and the rollForward of the
            // manifest, or else the message that it isn't restored
            let localTool =
                foundLocalTool
                |> Option.map (fun (manifest, paket, manifestFolder) ->
                    let version = paket.NormalizedVersion
                    // where `dotnet tool restore` restores it when run in the folder of the manifest, or where it was
                    // restored with another dotnet home folder, only looked for when the cache doesn't have it
                    let versionFolders =
                        lazy
                            (paketFoldersOfNuGetPackages nugetPackages manifestFolder
                             |> List.map (fun paketFolder -> Path.Combine(paketFolder, version.ToLowerInvariant())))

                    let paketDll =
                        paketDllOfToolResolverCache version
                        |> Option.orElseWith (fun () ->
                            // a folder that can't be read doesn't stop the lookup in the next one
                            versionFolders.Value
                            |> List.tryPick (fun folder ->
                                try
                                    tryFindToolDll (DirectoryInfo folder)
                                with _ ->
                                    None
                            )
                        )

                    manifest,
                    match paketDll with
                    | Some paketDll -> Ok(paketDll, paket.RollForward)
                    | None ->
                        let notRestoredIn =
                            match versionFolders.Value with
                            | [] -> ""
                            | folders ->
                                " in "
                                + (folders |> List.map (fun folder -> $"'%s{folder}'") |> String.concat " or ")

                        Error
                            $"Paket %s{paket.Version}, the local tool of '%s{manifest}', is not restored%s{notRestoredIn}. Please run 'dotnet tool restore' in '%s{manifestFolder}'."
                )

            // the errors of a paket that runs in place of the local tool repeat why: it may be another version, which
            // only a warning told
            let localToolProblem = Internals.Logic.localToolProblem invalidManifest localTool

            let withLocalToolHint (message: string) =
                match localToolProblem with
                | Some localToolProblem -> message + Environment.NewLine + localToolProblem
                | None -> message

            // we try to resolve paket installed with --tool-path any place up in the folder structure from current script
            let toolPathExe = findPaketExe prioritizedSearchPaths scriptFolder

            let globalTools = Internals.Logic.globalToolPaths toolPathExecutable userProfile

            let paketFolders =
                lazy (paketFoldersOfNuGetPackages nugetPackages scriptFolder.FullName)
            // the newest Paket .NET tool restored in the NuGet packages folders
            let restoredTool () =
                paketFolders.Value
                |> Seq.map DirectoryInfo
                |> Seq.filter (fun paketFolder -> paketFolder.Exists)
                |> Seq.collect (fun paketFolder ->
                    try
                        paketFolder.GetDirectories()
                    with _ -> [||]
                )
                |> Seq.map (fun d -> d, d.Name)
                |> Internals.Logic.paketVersionSortForNugetCacheFolder
                |> Seq.map snd
                |> Seq.concat
                |> Seq.map fst
                |> Seq.tryPick (fun versionFolder ->
                    try
                        tryFindToolDll versionFolder
                    with _ ->
                        None
                )

            let toolPath, toolArguments =
                // the warnings come before dotnetCommand, which can fail
                match
                    Internals.Logic.choosePaket
                        warn
                        invalidManifest
                        localTool
                        toolPathExe
                        isGlobalToolPath
                        (fun () -> globalTools |> List.tryFind File.Exists)
                        restoredTool
                with
                | Some(Internals.Logic.PaketExe paketExe) -> paketExe, ""
                | Some(Internals.Logic.PaketDll(paketDll, rollForward)) ->
                    try
                        dotnetCommand dotnets.Value rollForward paketDll
                    with e when Option.isSome localToolProblem ->
                        failwith (withLocalToolHint e.Message)
                | None ->
                    // restoredTool ran, which looked for paketFolders
                    failwith (
                        Internals.Logic.paketNotFound localToolProblem scriptDir [
                            yield! globalTools
                            yield! paketFolders.Value
                        ]
                    )

            writeLine ConsoleColor.Green (sprintf "using %s" ((quoteProgram toolPath + " " + toolArguments).TrimEnd()))

            try
                File.Delete(loadScript)
            with _ ->
                ()

            File.WriteAllLines(workingDirSpecFile.FullName, packageManagerTextLines)

            let startInfo =
                System.Diagnostics.ProcessStartInfo(
                    FileName = toolPath,
                    WorkingDirectory = workingDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    Arguments = toolArguments + MakeDependencyManagerCommand fileType targetFramework rootDir,
                    CreateNoWindow = true,
                    UseShellExecute = false
                )

            use p = new System.Diagnostics.Process()
            let errors = ResizeArray<_>()
            let log = ResizeArray<_>()
            p.StartInfo <- startInfo

            p.ErrorDataReceived.Add(fun d ->
                if not (isNull d.Data) then
                    errors.Add d.Data
            )

            p.OutputDataReceived.Add(fun d ->
                if not (isNull d.Data) then
                    writeLine ConsoleColor.Green d.Data
                    log.Add d.Data
            )
            // as a global tool that isn't executable
            try
                p.Start() |> ignore
            // its message only, as with dotnetCommand: an inner exception would come after the restore message
            with e when Option.isSome localToolProblem ->
                failwith (withLocalToolHint e.Message)

            p.BeginErrorReadLine()
            p.BeginOutputReadLine()
            p.WaitForExit()

            if p.ExitCode <> 0 then
                let msg = String.Join(Environment.NewLine, errors)

                sprintf
                    "Package resolution using '%s %s' failed, see directory '%s'.%s%s"
                    (quoteProgram startInfo.FileName)
                    startInfo.Arguments
                    workingDir
                    Environment.NewLine
                    msg
                |> withLocalToolHint
                |> failwith
            else
                // the result of a paket that ran in place of the local tool, maybe another version, isn't kept: with
                // a comment, paket.dependencies no longer equals the lines of the script, and the next resolution runs
                // paket again, the local tool once it is restored or its manifest valid, which installs the versions of
                // the paket.lock left
                // here, as paket install does. It isn't deleted, as another resolution of the script may have started
                // a paket that waits for the lock of this folder to read it.
                if Option.isSome localToolProblem then
                    try
                        File.AppendAllLines(
                            workingDirSpecFile.FullName,
                            [ "// installed by a paket that ran in place of the local tool" ]
                        )
                    with _ ->
                        ()

                (loadScript, additionalIncludeFolders ())

    /// Resolve packages loaded into scripts using `paket:` in `#r` directives such as `#r @"paket: nuget AmazingNugetPackage"`.
    /// <remarks>This function will throw if the resolution is not successful, or if the tool or a dotnet to run it wasn't found</remarks>
    /// <param name="targetFramework">A string given to paket command to fix the framework.</param>
    /// <param name="scriptDir"The folder containing the script</param>
    /// <param name="scriptName">filename for the script (not necessarily existing if interactive evaluation)</param>
    /// <param name="packageManagerTextLinesFromScript">Package manager text lines from script, those are meant to be just the inner part, without `#r "paket:` prefix</param>
    let ResolveDependencies
        (targetFramework: string, scriptDir: string, scriptName: string, packageManagerTextLinesFromScript: string seq)
        =
        let extension =
            if scriptName.ToLowerInvariant().EndsWith(".fsx") then
                "fsx"
            elif scriptName.ToLowerInvariant().EndsWith(".csx") then
                "csx"
            else
                // default to F# in case the calling process doesn't honor giving the script name to discriminate on
                "fsx"

        ResolveDependenciesForLanguage(
            extension,
            targetFramework,
            Seq.empty,
            scriptDir,
            scriptName,
            packageManagerTextLinesFromScript
        )
