## The running version of Paket is kept

A [local .NET tool](https://learn.microsoft.com/dotnet/core/tools/local-tools-how-to-use) runs from the global
packages folder of NuGet, which `paket clear-cache` empties. When Paket runs from that folder, the command keeps the
version of Paket that is running and removes everything else, as the other local tools: run `dotnet tool restore` to
get them back.
