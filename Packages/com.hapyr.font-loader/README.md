# Hapyr Font Loader

Uses **your own fonts** for the Unity editor's text: IMGUI panels (Inspector, Hierarchy, Project, Console, most tools) and
UI Toolkit windows (Package Manager, the VRChat SDK panel, toolbars). An optional heading font is used for big text.

No fonts are included. Install one from a **.zip** download, a **.ttf/.otf file**, or a font **installed in Windows**.

## Use

- **Tools > Hapyr > Font Loader > Install Font from .zip... / Install Font File... / Install a Windows Font...**
  copies the font into the project (default `Assets/Hapyr Fonts`) with good import settings, then asks whether to use it.
- **Tools > Hapyr > Font Loader > Settings...** (or Project Settings > Hapyr > Font Loader):
  - **Body text** and optional **Headings** font, and from which size headings start (16 px by default).
  - **Match Unity's letter height automatically**: reads the height of your font's capital letters and scales text so it looks
    as big as Unity's own font (Inter). Or set the scale by hand.
  - **UI Toolkit text size**, and **Regular instead of bold** for fonts without a bold face (Unity fakes bold by smearing).
  - **Set import settings of the chosen fonts**: smooth hinted rendering, the font's family name (so Unity finds real bold and
    italic faces) and an import size that matches Unity's 12 px text.
- **Use Custom Fonts** switches them on and off. Off puts Unity's fonts back.

Settings are yours only: `UserSettings/HapyrFontLoader.json` (not shared through version control).

## Good to know

- Nothing in Unity is edited: the fonts are swapped in Unity's font table and skin in memory, and the originals are kept and
  restored.
- Fonts you install are only copied into your project. Check a font's licence before you share a project or package that
  contains it.
- Works with the **Hapyr Theme Loader**; each re-applies its part when the other refreshes Unity's skin.
- Works with Unity's Dark and Light editor themes.

Unity 2022.3. MIT licence.
