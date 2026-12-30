# Tai Launcher

A lightweight Windows launcher for Minecraft: Java Edition with multi-instancing and mod support.

## Description

Tai Launcher manages isolated Minecraft instances for vanilla, Fabric, Quilt, Forge, and NeoForge. Browse and install mods, resource packs, shaders, and modpacks from Modrinth; import, create, export, or update modpacks; manage worlds, backups, and servers; edit per-instance Java, memory, JVM arguments, game arguments, and environment variables; and launch using offline accounts. Logs, crash reports, and log upload are built in. All launcher data is stored locally under `%APPDATA%\TaiLauncher`.

## Screenshots

![Tai Launcher main window](docs/screenshot.png)

## Getting Started

### Dependencies

- Windows 10 or Windows 11 (x64)
- .NET 10 SDK (only when building or running from source)

### Installing

- Download the latest release from [GitHub Releases](https://github.com/randemlyy/tai-launcher/releases):
  - `TaiLauncher-win-Setup.exe` - installer (recommended)
  - `TaiLauncher-win-Portable.zip` - portable build
- Run the installer and follow the prompts, or extract the portable archive to any folder and run `Tai Launcher.exe`.
- No files or folders need to be modified manually. Data and settings are created automatically in `%APPDATA%\TaiLauncher`.
- The builds are unsigned, so Windows SmartScreen may show a warning on first launch.

### Executing program

- Start Tai Launcher from the Start Menu or Desktop shortcut (installed), or run `Tai Launcher.exe` from the extracted folder (portable).
- On first launch, enter an offline username and select **Start playing**.
- Create a new instance or import a modpack, adjust the instance settings if needed, and select **Play**.
- To build and run from source:

```powershell
dotnet build TaiLauncher.sln
dotnet run --project src\TaiLauncher.App
```

## Help

When running from source, the command-line interface prints its available commands and usage when started without arguments:

```powershell
dotnet run --project src\TaiLauncher.Cli
```

For launcher problems, open the Logs page to copy or upload the latest log, then report the issue on [GitHub Issues](https://github.com/randemlyy/tai-launcher/issues).

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.
