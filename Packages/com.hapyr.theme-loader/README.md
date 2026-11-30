# Hapyr Theme Loader

Themes the **whole Unity editor** in Retroma, built from any colour you pick: backgrounds, panels, text and borders are all
derived from it. Window and panel
backgrounds, tabs, toolbars, fields, buttons, the Hierarchy, Project and Console, UI Toolkit windows (Package Manager, the VRChat
SDK panel, Scene view overlays, the Poiyomi / Thry material inspector) and the Windows title bar (dark, or in the theme colours
on Windows 11) all follow it.

No Unity file is touched and no Unity code is replaced: the theme recolours Unity's style tables in memory, keeps the
originals, and puts them back when you switch it off.

## Use

- **Tools > Hapyr > Theme Loader > Theme the Whole Editor** switches the theme on for this project (scripts reload once).
- **Tools > Hapyr > Theme Loader > Settings...** (or Preferences > Hapyr > Theme Loader):
  - **Accent**: pick any colour; backgrounds, text and borders are derived from it (OKLCH).
  - **Presets**: Retroma Classic purple, Retroma Matcha blue, and a range of other colours (red to gray).
  - **Dotted backgrounds** and their strength.
  - **Window frame** (Windows): dark title bar; title bar in the theme colours (Windows 11 only).
  - **What gets themed**: switch a part off if it clashes with another tool.
- **Load Theme File... / Save Theme File...**: share a theme as a small `.hapyrtheme.json` file.

The accent and look are per user (they follow you into every project); *Theme the whole editor* and the dots are per project.

## For tool authors

Your own windows can use the palette:

```csharp
using Hapyr.Retroma;

// UI Toolkit
void CreateGUI() => Retroma.Apply(rootVisualElement);

// IMGUI
void OnGUI() { RetromaGui.Begin(position); RetromaGui.Header("Title", "Subtitle"); /* ... */ RetromaGui.End(); }

// Colours
Color c = RetromaPalette.Accent;   // also Deep, Panel, Raised, Text, TextMuted, Blue, Cyan, Yellow, Red
```

## Good to know

- Needs Unity's **Dark** editor theme (Preferences > General > Editor Theme).
- Dots over Unity's own panels use the Harmony library the VRChat SDK ships; without it they only appear in Retroma windows.
- Fonts are the job of the separate **Hapyr Font Loader** package; the two work together.
- Not themable: asset preview thumbnails, the Windows menu bar and native menus (your Windows theme
  draws them). On Windows 10 the title bar colour comes from Windows (Settings > Personalisation > Colours > "Title bars and
  window borders"); Windows 10 has no per-window title bar colour.

Unity 2022.3. MIT licence. Retroma started from [Retroma](https://github.com/emarpiee/Retroma), an Obsidian theme by emarpiee
(MIT, see LICENSE.md).
