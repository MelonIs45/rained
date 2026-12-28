# Rained
<p align="center">
    <img src="rained-logo.png" />
    <br />
    <a href="https://github.com/MelonIs45/rained/releases">Downloads</a> | <a href="https://pkhead.github.io/rained/en/">Manual</a> | <a href="https://github.com/pkhead/rained">Original Rained</a>
</p>

Another Rain World level editor. This is an unofficial fork of [pkhead's Rained](https://github.com/pkhead/rained) that uses far less GPU while idle, and adds features people have asked for, such as material previews, asset packs and tab groups. It is based on the original's `main` branch as of 6 December 2026, which is slightly newer than v2.5.1.

> [!tip]
> **Recommended: [Rained visualiser](https://github.com/MelonIs45/rained-visualiser).** It opens a window next to Rained showing roughly what your room will look like in the game, and updates as you edit. This fork fixes the high idle GPU use that its live link causes in the original Rained.

## What's different in this fork

**Much lower GPU use while idle**
- Rained now goes to sleep with the select tool open. The original kept redrawing the whole time.
- Scripts that use `rained.onUpdate`, such as the visualiser's live link, no longer keep Rained running at full speed. They run about 10 times a second while you're idle, and every frame while you're using the editor.
- Animations such as notifications and render progress run at a lower frame rate, and Rained is limited to 30 FPS in the background.
- Palettes and effect matrices are only sent to the GPU when they change.

| Rained left idle | Original GPU use | This fork |
|---|---|---|
| Select tool open, nothing selected | 12.6% | 0% |
| Visualiser's live link loaded | 10.3% | 0.8% |

<sub>Measured on a laptop RTX 3070 Ti with a small level in a 1200×800 window. Your numbers will differ.</sub>

**Other changes**
- When you save a new level, the dialog opens in the folder of the last level you opened or saved, even after a restart.
- The renderer only loads PNG and BMP images. Before, a malformed TIFF renamed to `.png` could freeze a render. If a tile or prop is really a JPEG or GIF named `.png`, save it again as a real PNG.
- ImageSharp is updated to 2.1.13.
- Fixed a crash on startup in builds made without Git history.
- The update checker looks at this fork's releases.
- Fixed a crash that could happen at the end of a mass render.

> [!warning]
> If you've edited `effectsInit.txt` in your Data folder by hand, back it up first. Like the original's `main` branch, this version replaces that file if it came from Rained 2.5.1.

### New features

These were all requested as issues on the original Rained.
- **Material previews**: `Tools > Material Previews` renders every material you have installed, and only the new and changed ones after that. The previews use the palette set in `View > Palettes`. ([#38](https://github.com/pkhead/rained/issues/38))
- **Asset packs**: keep tiles, props and materials in their own folders instead of merging them into the Data folder. Turn it on in the preferences. ([#101](https://github.com/pkhead/rained/issues/101))
- **Tab groups**: drag a level tab onto another to group them. Right-click tabs and groups for names and colors. ([#108](https://github.com/pkhead/rained/issues/108))
- **Background image** behind the level, to trace a sketch: `View > Background Image`. ([#84](https://github.com/pkhead/rained/issues/84))
- **Renders for RegionKit's LevelLayerFour**: `File > Render Layer Four`, or `--layer-four`. ([#95](https://github.com/pkhead/rained/issues/95))
- A second shortcut for each action, and side mouse buttons as shortcuts. ([#16](https://github.com/pkhead/rained/issues/16))
- A line tool in the geometry editor. ([#35](https://github.com/pkhead/rained/issues/35))
- A preview of the prop you're about to place, and a field to type a prop's rotation. ([#15](https://github.com/pkhead/rained/issues/15), [#29](https://github.com/pkhead/rained/issues/29))
- A strength setting for effects. ([#76](https://github.com/pkhead/rained/issues/76))
- On Windows: a button to use the system's file picker, `.rwlz` file association, and a theme that follows the light or dark mode. ([#99](https://github.com/pkhead/rained/issues/99), [#57](https://github.com/pkhead/rained/issues/57), [#61](https://github.com/pkhead/rained/issues/61))
- More Lua functions for the light and tile editors. ([#86](https://github.com/pkhead/rained/issues/86), [#89](https://github.com/pkhead/rained/issues/89))

## Features
- Ease of use
- Undo/redo everything
- Re-envisioned prop editor
- Highly customizable UI
- Asset graphics and palette previews
- [Drizzle](https://github.com/SlimeCubed/Drizzle/tree/community) level rendering with a preview
- Exiting from the light editor does not mess up the screen
- Pressing escape does not crash the program

## Screenshots
![Screenshot of Rained's tile editor.](screenshot1.png)
![Screenshot of Rained's prop editor with tile graphics enabled and a palette applied.](screenshot2.png)

## Building
> [!tip]
> Additional documentation about the development setup is found [here](https://pkhead.github.io/rained/en/developing.html).

Prerequisities:
 - .NET Core toolchain
 - Python 3
 - *(optional)* OpenGL ES driver or [ANGLE libraries](src/Glib/angle) in the DLL search path.
 - *(optional)* [glslang](https://github.com/KhronosGroup/glslang) CLI

Clone with Git:
```bash
git clone --recursive https://github.com/MelonIs45/rained
cd rained
```

Apply this fork's change to Drizzle, which is a separate repository:
```bash
git -C src/Drizzle apply ../../patches/drizzle.patch
```

### Building Drizzle
These steps only need to be followed on the initial build or if you have updated Drizzle.

Compile Drizzle:
```bash
cd src/Drizzle
dotnet run --project Drizzle.Transpiler
```

Back to root directory, export some Drizzle data for Rained to build with:
```bash
dotnet run --project src/DrizzleExport.Console effects src/Rained/Assets/effects.json
```

### Generating Lua API
This step only needs to be run once, or whenever you update ImGui.NET.

In the root directory, run:
```bash
python3 tools/lua-imgui-gen.py
```

This will generate the Lua API for the imgui module.

### Building Rained

#### .NET CLI and Cake
From the root directory, build and run Rained
```bash
# only needs to be run once
dotnet tool restore

# usage of desktop GL or GLES/ANGLE is determined by OS.
dotnet cake

# alternative build command with desktop GL forced on.
dotnet cake --gles=false

# run the project!
dotnet run --no-build --project src/Rained/Rained.csproj
```

#### .NET CLI alone
This is a translation of the Cake build script:
```bash
# validate/compile updated shader source files
# if you don't have glslangValidator, just skip these steps.
python3 tools/shader-preprocessor.py gl330
python3 tools/shader-preprocessor.py gles300

# you have three options here:
dotnet build src/Rained/Rained.csproj /p:GL=ES      # you can build with ES/ANGLE
dotnet build src/Rained/Rained.csproj /p:GL=Desktop # or you can build with normal OpenGL
dotnet build src/Rained/Rained.csproj               # this will auto-select based on OS. windows = GLES/ANGLE, linux = OpenGL
```

Upon first startup, you can configure where your Data folder is located. If you chose to download and install it, Rained will download and extract [this repository](https://github.com/SlimeCubed/Drizzle.Data/tree/community).

## Contributing
For anything about this fork, [open an issue here](https://github.com/MelonIs45/rained/issues). Please don't report problems with this fork to pkhead, unless they also happen in the original Rained.

The changes in this fork were made with the help of generative AI (Claude). **The original project does not accept AI-assisted contributions, so please don't submit code from this fork to it.**

### The original project
The rest of this section is from pkhead's README, and is about the original Rained.

Don't hestiate to report any bugs, complaints, and suggestions by creating an issue or discussion thread on GitHub, or contacting me through Discord. I am in several Rain World modding Discord servers, and I have my own server as well: https://discord.gg/raUQ4yRH9F. You may either ping me in a relevant channel in the server of your choice or DM me (they are open). And you may also join my Discord server if you find announcement channels a conveninent way of keeping track of Rained news and updates.

If you send a crash report, please send me the contents of logs/latest.log.txt before relaunching the program.

Pull requests are welcome. However, I do not accept contributions that were made in collaboration with generative
AI/LLMs/whatever. Any PRs with evidence of AI collaboration will be rejected or ignored.

Documentation about the development setup is found [here](https://pkhead.github.io/rained/en/developing.html).

You can also support me through Ko-Fi donations: https://ko-fi.com/pkhead