(**
# Using Paket from F# Interactive

This page demonstrates how to use Paket from the F# Interactive.

## Reference Paket.Core

As first step we need to reference Paket.Core, the library the Paket .NET tool
is built on. It targets net10.0, so the script needs the F# Interactive of the
.NET 10 SDK or later (`dotnet fsi`).
*)

open System
open System.IO

Environment.CurrentDirectory <- __SOURCE_DIRECTORY__

#r "nuget: Paket.Core"

(**
## Configure which `paket.dependencies` file to use

Now we need open the `Paket` namespace and to tell Paket which
[`paket.dependencies`](dependencies-file.html) file to use.
*)

open Paket

// Locate the paket.dependencies file.
let dependencies = Dependencies.Locate(__SOURCE_DIRECTORY__)
// [fsi:found: paket.dependencies]

(**
## Adding and removing NuGet packages

Paket allows to install and uninstall NuGet packages programmatically:
*)

// Install a package.
dependencies.Add "FSharp.Data"

// Check which version is installed.
dependencies.GetInstalledVersion "FSharp.Data"
// [fsi:val it : string option = Some "2.1.0"]

// Remove a package.
dependencies.Remove "FSharp.Data"

// Check again which version is installed.
dependencies.GetInstalledVersion "FSharp.Data"
// [fsi:val it : string option = None]

(**
## Query the install model

It's possible to do queries against the installed NuGet packages:
*)

// Install some packages.
dependencies.Add "FSharp.Data"
dependencies.Add "FSharp.Formatting"
dependencies.Add "FsUnit"

// List all installed packages.
dependencies.GetInstalledPackages()
// [fsi:val it : (string * string * string) list =]
// [fsi:  [("Main", "FSharp.Compiler.Service", "0.0.67"); ("Main", "FSharp.Data", "2.1.0");]
// [fsi:   ("Main", "FSharp.Formatting", "2.4.36"); ("Main", "FsUnit", "1.3.0.1");]
// [fsi:   ("Main", "Microsoft.AspNet.Razor", "2.0.30506.0"); ("Main", "NUnit", "2.6.3");]
// [fsi:   ("Main", "RazorEngine", "3.3.0"); ("Main", "Zlib.Portable", "1.10.0")]]

// List only the direct dependencies.
dependencies.GetDirectDependencies()
// [fsi:val it : (string * string * string) list =]
// [fsi:  [("Main", "FSharp.Data", "2.1.0"); ("Main", "FSharp.Formatting", "2.4.36");]
// [fsi:   ("Main", "FsUnit", "1.3.0.1")]]

// List direct dependencies for the given package.
dependencies.GetDirectDependenciesForPackage(Domain.GroupName "Main", "FSharp.Compiler.Service")
// [fsi:val it : (string * string * string) list =]
// [fsi:  ...]

// List all usages of a package in Paket.
let paketDependencies =
    Dependencies.Locate(System.IO.Path.Combine(__SOURCE_DIRECTORY__, ".."))
// [fsi:found: D:\code\Paket\paket.dependencies]
paketDependencies.FindReferencesFor "UnionArgParser"
// [fsi:val it : string list = ["D:\code\Paket\src\Paket\Paket.fsproj"]]
