module Paket.NupkgWriter.Test

open System.IO
open Paket
open FsUnit
open NUnit.Framework

[<Test>]
let ``#3906 NuGet reads the names with square brackets of the files paket pack harvests`` () =
    let workingDir =
        Path.Combine(Path.GetTempPath(), "paket-nupkgwriter-test-" + System.Guid.NewGuid().ToString("N"))

    let outputDir = Path.Combine(workingDir, "out")
    let harvestDir = Path.Combine(workingDir, "harvest")
    Directory.CreateDirectory(Path.Combine(harvestDir, "sub[1]")) |> ignore
    Directory.CreateDirectory outputDir |> ignore

    try
        File.WriteAllText(Path.Combine(harvestDir, "file[0].txt"), "content")
        File.WriteAllText(Path.Combine(harvestDir, "sub[1]", "file[2].txt"), "content")

        let core: CompleteCoreInfo = {
            Id = "Test.Package"
            Version = Some(SemVer.Parse "1.0.0")
            Authors = [ "Author" ]
            Description = "Description"
            Symbols = false
        }

        let optional = {
            OptionalPackagingInfo.Empty with
                Files = [ "harvest", "content" ]
        }

        let outputPath = NupkgWriter.Write core optional workingDir outputDir

        // The names of the entries may be percent-encoded or not: NuGet decodes both,
        // and only the names it reads matter to the consumers of the package.
        use reader = new NuGet.Packaging.PackageArchiveReader(outputPath)
        let files = reader.GetFiles() |> Seq.toList

        files |> shouldContain "content/file[0].txt"
        files |> shouldContain "content/sub[1]/file[2].txt"
    finally
        if Directory.Exists workingDir then
            Directory.Delete(workingDir, true)
