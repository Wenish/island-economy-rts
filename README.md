# Island Economy RTS · 0.0.1

Found a port, lay roads on a square grid and grow a settlement from Pioneers to Aristocrats. Run every Anno 1602 production chain, mine finite iron mountains, pave roads, build large ships and harbour offices, trade with other players through their trade menus or by market cart, and raise a monument, palace or cathedral. Race a Medium AI in the economic skirmish, or play a continuous sandbox. Offline play needs no Steam account.

[Play guide and seventeen scenarios](docs/GettingStarted.md) · [Multiplayer and saves](docs/technical/Multiplayer.md) · [Architecture and decisions](docs/technical/Architecture.md) · [Builds, measurements and verification](docs/technical/Platforms.md)

## Start a development build

Extract the whole archive. On Windows launch `IslandEconomyRTS.exe`. On macOS open `Island Economy RTS.app`. On Linux run `./IslandEconomyRTS.x86_64` inside the extracted directory. Keep the data directory and PCK with the executable. Choose **Quick Play**, select your ship and click **Found Settlement**. For a populated world use **Development Scenarios → 4. Maritime Logistics**.

## Build from source

Clone the repository and run all examples from its root. Install the .NET 10 SDK specified by [global.json](global.json) (tested with 10.0.400) and unpack the **Godot 4.8 stable .NET** editor from the [pinned release](https://github.com/godotengine/godot/releases/tag/4.8-stable). Use the .NET edition throughout. The first restore requires NuGet access. Godot.NET.Sdk 4.8.0 targets net10.0. Steamworks.NET 2025.165.0 and native dependencies are [vendored](src/IslandEconomyRTS.Steam/native/README.md).

| Host | Editor setup |
|---|---|
| macOS Apple Silicon | Place Godot_mono.app under `tools/godot/`. Run `export GODOT="$PWD/tools/godot/Godot_mono.app/Contents/MacOS/Godot"`. |
| macOS Intel | Use the x86_64 .NET editor and SDK with the same variable. Native verification pending. |
| Linux x86_64 | Unpack the linux_x86_64 archive, grant execute permission and set `export GODOT=/absolute/path/to/Godot_v4.8-stable_mono_linux.x86_64`. |
| Windows x86_64 | Unpack win64 and set `$env:GODOT = 'C:\Godot\Godot_v4.8-stable_mono_win64_console.exe'` in PowerShell, adapting the path. |

```sh
dotnet restore IslandEconomyRTS.slnx
dotnet build IslandEconomyRTS.slnx --nologo
dotnet test IslandEconomyRTS.slnx --nologo
dotnet build client/IslandEconomyRTS.Client.csproj --nologo
```

On macOS and Linux run the following commands. In PowerShell replace `"$GODOT"` with `& $env:GODOT`.

```sh
"$GODOT" --headless --path client --import
"$GODOT" --headless --editor --path client --build-solutions --quit
```

## Development – run the client from source

After the [initial setup](#build-from-source), run this from the repository root to rebuild the client and launch it without Steam.

**macOS** with `Godot_mono.app` in `tools/godot/`

```sh
dotnet build client/IslandEconomyRTS.Client.csproj --nologo && ./tools/godot/Godot_mono.app/Contents/MacOS/Godot --path client -- --no-steam
```

**Linux** with `GODOT` set in the current shell

```sh
dotnet build client/IslandEconomyRTS.Client.csproj --nologo && "$GODOT" --path client -- --no-steam
```

**Windows (PowerShell)**, one command: `.\tools\dev.ps1` builds the client and starts the game without Steam. On the first run it downloads the Godot 4.8 .NET editor to `tools/godot/` (unless `$env:GODOT` is set) and imports the assets. Use `-Editor` to open the Godot editor instead, or `-GameArgs '--scenario','chains'` for extra game arguments. If scripts are blocked, run `powershell -ExecutionPolicy Bypass -File tools\dev.ps1`.

Manually, with `$env:GODOT` set in the current session

```powershell
dotnet build client/IslandEconomyRTS.Client.csproj --nologo
if ($LASTEXITCODE -eq 0) { & $env:GODOT --path client -- --no-steam }
```

Alternatively import `client/project.godot` in the editor and press F5. To automate Quick Play, run `"$GODOT" --headless --path client -- --smoke-test`. The root solution contains the libraries, tools and tests. Godot uses its own client solution to build and export.

## Two players on one PC

Start the client twice with `-- --no-steam`. In **Multiplayer**, select **Host Direct Match → Host Match** in the first window. In the second, enter `127.0.0.1` under **Host IP or name** and select **Join Direct Match**. Use the same TCP port in both windows (default `27960`). Host only on a trusted network. See [direct launch commands and Steam setup](docs/technical/Multiplayer.md).

## Repository

| Location | Contents |
|---|---|
| `src/IslandEconomyRTS.Simulation` | GameSimulation, systems, commands, saves, scenarios, AI and embedded JSON in Content/Data and Content/Maps |
| `src/IslandEconomyRTS.Networking` | Protocol, sessions, in-process and TCP transports |
| `src/IslandEconomyRTS.Steam` | Steam lifecycle, lobby, peer transport and platform binaries |
| `client` | Godot scenes, C# UI, input, procedural 3D meshes, audio and export presets |
| `tests/IslandEconomyRTS.Tests` | xUnit 2.9.3 unit and integration tests, runnable without Steam |
| `tools` | MapGen, Benchmark, pinned versions and packaging scripts |
| `docs` | [Current scope](docs/VerticalSlice-0.0.1.md), [decisions](docs/DesignDecisions.md) and [long-term design](docs/GameDesignDocument.md) |
| `.github/workflows` | CI matrix and manual or tagged export workflow |

Treat this as a development build. Cross-platform and live Steam tests remain open. No signing credentials or publishing automation are required to play locally.
