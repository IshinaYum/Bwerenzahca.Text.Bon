# BON to JSON examples

Both projects read `data\001.bon` by default and write the parsed value as
indented JSON to standard output. Pass a BON file path to select another input.
BON records become JSON objects using their schema field names, record and
scalar arrays become JSON arrays, and BON empty fields become `null`.

## C#

```powershell
dotnet run --project examples\managed\Bon.JsonExampleCs.csproj
dotnet run --project examples\managed\Bon.JsonExampleCs.csproj -- examples\data\003.bon
```

## C++

Build `examples\native\Bon.JsonExampleCpp.vcxproj` with Visual Studio or MSBuild,
then run the produced executable. The native DLL is built through the project
reference.

# Usage examples

These projects contain the code samples shown in the repository's `README.md`.
When you change a sample, update both places.

## C#

```powershell
dotnet run --project examples\managed-usage\Bon.UsageExampleCs.csproj
```

## C++

Build `examples\native-usage\Bon.UsageExampleCpp.vcxproj` with Visual Studio or
MSBuild, then run the produced executable. `Bon.Native.dll` must be in the same
folder as the executable or on `PATH`.
