# Wobbly Life mod template

Starting point for a Wobbly Life mod (BepInEx 5) that depends on [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) and installs through CWAN. Click **Use this template** on GitHub to get your own copy.

## Rename it

1. Rename the folder `ExampleMod/`, the `ExampleMod.csproj` file and the `ExampleMod.netkan` file to your mod's name.
2. In the csproj, set `AssemblyName`, `RootNamespace`, `Product` and `BepInExPluginGuid` (use something like `yourname.yourmod`). The DLL file name must equal the assembly name, or BepInEx will not load the mod.
3. In `Plugin.cs`, fix the namespace. `[BepInPlugin]`, `[BepInDependency("cwan.moddingtoolkit")]` and `[TestedGameVersions]` must sit on the concrete class that derives `ToolkitMod`, not on a base class.
4. In `.github/workflows/build.yml`, set `project:` and `mod-id:` to your names. `mod-id` must equal the assembly name.
5. In the `.netkan`, set `identifier`, `name`, `abstract`, the `$kref` (your GitHub owner and repo), the license, and `find` (your mod-id).
6. Put your own name in `LICENSE`, or swap in any license you like (see below). Keep the `.netkan` `license` field in step with it.

## Build

Needs the .NET SDK (8 or newer works; the project targets net472 through reference assemblies, so Windows and Linux both build it).

```
dotnet build ExampleMod/ExampleMod.csproj -c Release
```

The output is `ExampleMod/bin/Release/net472/ExampleMod.dll`. No game files are needed: the toolkit package brings BepInEx and the Unity modules, and you can patch game code by name with `AccessTools` (see the comment in `Plugin.cs`).

### Compile against the game's types

Pick one, both are described in `ExampleMod.csproj`:

- `WobblyLife.GameLibs` NuGet package: flip the two `Condition="false"` blocks to `true`.
- A local install, publicized at build time:
  ```
  dotnet build ExampleMod/ExampleMod.csproj -c Release -p:WobblyLifeDir="C:\Program Files (x86)\Steam\steamapps\common\Wobbly Life"
  ```
  Add `-p:DeployToGame=true` to also copy the build into `BepInEx/plugins/ExampleMod/` of that install. It never deploys unless you pass it.

## Test in game

Install BepInEx 5 and ModdingToolkit (through CWAN, or by hand), copy `ExampleMod.dll` into `BepInEx/plugins/ExampleMod/`, start the game and read `BepInEx/LogOutput.log`. The toolkit prints a banner listing the game version and every ToolkitMod it found.

## Release

Push a tag like `v0.1.0`. The workflow in `.github/workflows/build.yml` calls the org build, takes the version from the tag, and publishes a GitHub release with `ExampleMod-0.1.0.zip` (containing `ExampleMod/ExampleMod.dll`). Plain pushes and PRs only build.

## Icon and screenshots

CWAN shows an icon next to your mod in its list, and up to 5 screenshots in the mod's details.

- Put `icon.png` (square, at least 128 px) and a `screenshots/` folder in this repo's root. Screenshots can be PNG, JPEG, WebP or BMP; CWAN uses the first 5 by file name, so name them `01-...`, `02-...`. Neither goes into the release zip.
- Take screenshots at 16:9, for example with the game in a 1920×1080 window. Show what the mod does, in daylight, and leave out debug text and Steam or player names.
- Convert them before committing, so the repo stays small and carries no photo metadata: `python3 scripts/media.py prepare <your-images> <out>` from a clone of [CWAN-NetKAN](https://github.com/Wobbly-CWAN/CWAN-NetKAN) (it needs Pillow: `pip install -r scripts/requirements.txt`).
- Repos in the Wobbly-CWAN org are read automatically. For a repo anywhere else, add `media/<YourModId>/` to your CWAN-NetKAN pull request: either the images themselves, or a `links.yml` with their raw URLs (see CWAN-NetKAN's README).
- Only add images you're allowed to share. CWAN keeps converted copies in [Wobbly-CWAN/CWAN-media](https://github.com/Wobbly-CWAN/CWAN-media).

## Submit to CWAN

Open a pull request to [Wobbly-CWAN/CWAN-NetKAN](https://github.com/Wobbly-CWAN/CWAN-NetKAN) that adds your `.netkan` under `NetKAN/`. The bot then picks up your releases automatically.

## This repo's own CI

`template-ci.yml` only runs in the template repository. It builds the sample against the toolkit's current `main` and asserts that no GameLibs package gets restored. Generated repos only get `build.yml`.

## License

The template is [0BSD](LICENSE): do whatever you want with it, no attribution needed. Your mod can use any license. If you change it, update the `license` field in your `.netkan` too (CWAN accepts SPDX-style names such as `MIT`, `0BSD`, `LGPL-3.0`, `GPL-3.0`).

ModdingToolkit itself is LGPL-3.0. Referencing it from a mod with a different license is fine, because mods link to the toolkit's DLL rather than copying its code.
