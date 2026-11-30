# Hapyr Tools for Unity

Four editor tools for VRChat creators (Unity 2022.3), each its own package:

| Package | What it does | Open it from |
|---|---|---|
| [Menu Sorter](Packages/com.hapyr.menu-sorter/README.md) (`com.hapyr.menu-sorter`) | Sorts Tools, GameObject, the Project right-click menu, Create, Window, Help and top-bar add-on menus into submenus | Tools > Hapyr > Menu Sorter |
| [Theme Loader](Packages/com.hapyr.theme-loader/README.md) (`com.hapyr.theme-loader`) | Themes the whole editor in Retroma, built from any colour you pick; presets, dotted backgrounds, theme files | Tools > Hapyr > Theme Loader |
| [Font Loader](Packages/com.hapyr.font-loader/README.md) (`com.hapyr.font-loader`) | Your own fonts for editor text, sized to match Unity's; install from .zip, font file or Windows fonts | Tools > Hapyr > Font Loader |
| [Hierarchy Colours](Packages/com.hapyr.hierarchy-colors/README.md) (`com.hapyr.hierarchy-colors`) | Colours GameObject names in the Hierarchy (presets, any colour, bold); shows Color Labeler labels the same way; editor only | Right-click in the Hierarchy > Hierarchy Colour; Tools > Hapyr > Hierarchy Colours |

![Menu Sorter settings](screenshots/menu-sorter.png)

## Install

- **VCC / ALCOM / vrc-get:** add the listing `https://hapyrv.github.io/vpm/index.json` (or the *Add to VCC* button on
  https://hapyrv.github.io/vpm/), then add the packages to your project.
- **.unitypackage:** download from the same page and import; the tools land in `Assets/Hapyr/`. Use one way or the other,
  not both.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Writes `docs/packages/*.zip` (one per package), `docs/index.json` (the VPM listing), `docs/index.html` (download page) and
`docs/downloads/*.unitypackage`. GitHub Pages serves `docs/`. To release a new version: raise `version` in the package's
`package.json`, add a CHANGELOG entry, run the build, commit, push.

Packages need their `.meta` files (stable GUIDs): open a project that references the package folder once after adding a file.

## Licence

MIT. Retroma started from [Retroma](https://github.com/emarpiee/Retroma), an Obsidian theme by emarpiee (MIT).
