# multifariousInstaller

Builds Windows installers from Inno Setup scripts (.iss) without needing Inno Setup: a script editor, a command-line compiler and its own setup engine.

It is at an early stage: the application opens and the setup engine starts, and nothing is compiled or installed yet.  The design is in `Docs\Design\TDD_multifariousInstaller.md`.

## Requirements

- Windows 10 or 11, x64.
- The .NET 10 SDK.
- To publish the setup engine: Visual Studio 2022 or its Build Tools with "Desktop development with C++", which NativeAOT needs to link.

Inno Setup is not needed.

## Running it

Build everything, then start the application:

```
dotnet build multifariousInstaller.sln -c Debug
dotnet run --project multifariousInstaller
```

Publish the setup engine and run its self-check, which ends with exit code 0:

```
dotnet publish engine\multifariousInstaller.Engine.csproj -c Release
engine\bin\Release\net10.0-windows\win-x64\publish\multifariousInstaller.Engine.exe /CHECK
```

## Layout

- `multifariousInstaller\`: the application, where a script is edited and compiled (WPF).
- `engine\`: the setup engine, the program inside every installer (NativeAOT).
- `Docs\`: the design, the changelog and `Working with Git.md`.
- `.github\`, `.githooks\`: the issue forms, the checks and the local hooks.

## Licence

MIT: see `LICENSE`.  To report a security problem, see `SECURITY.md`.

## Working on it

How changes get in, and the commands for each step: `CONTRIBUTING.md` and `Docs\Working with Git.md`.
