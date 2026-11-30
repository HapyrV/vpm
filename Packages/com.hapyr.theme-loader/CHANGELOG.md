# Changelog

## 1.2.4 - 2026-11-30

- The "Other Hapyr tools" buttons on the settings page include the new Hierarchy Colours tool.

## 1.2.3 - 2026-11-30

- The package description, README and settings page now describe the theme as it is: built from any colour you pick, with
  presets, dotted backgrounds, title bar colours and theme files. The purple preset is now called "Retroma Classic (purple)".

## 1.2.2 - 2026-11-30

- Fixed: at 200 % display scaling IMGUI checkboxes still showed Unity's older gradient design (only recoloured). They now
  use Unity's flat 2x checkbox images, recoloured with the same accent edge as at 100 %, including the hover and mixed
  states, and Unity's own images come back when the theme is turned off.

## 1.2.1 - 2026-11-30

- Fixed: the Poiyomi / Thry material inspector kept Unity greys in its buttons, dropdowns (Rendering mode, Queue, Lock),
  help boxes, "Fix Now" buttons, texture panels and slider tracks. Its style sheets are now recoloured like Unity's own,
  and its checkboxes get an accent edge so they stay visible.
- Fixed: the VRChat SDK's Settings and Content Manager boxes ("Fetching Records") and list rows were plain grey; the styles
  the SDK builds in code are now themed, and themed again when the SDK rebuilds them.
- The VRChat SDK's other UI Toolkit sheets are recoloured too.
- Fixed: IMGUI checkboxes (the VRChat SDK's Settings tab, component inspectors, tool windows) stayed Unity grey at 100 %
  display scaling: Unity draws them from its own flat images there, which the skin pass never saw. They are now recoloured,
  with an accent edge like the UI Toolkit checkboxes, and put back after a script reload.
- Fixed: Poiyomi's property-row checkboxes ("Pixel Mode", "Ignore Alpha", ...) and ticked section checkboxes lost the accent
  edge to Thry's own, more specific rules; they now keep it.

## 1.2.0 - 2026-11-30

- New: the colours Unity writes into its own code are themed too: the Hierarchy's visibility column (the eye and hand icons)
  and its hover row, the window background behind docked panels, curve fields and the Animation window's clip range.
- New: the Poiyomi / Thry material inspector follows the theme (its panels, section headers, fields and text colours).
- Faster: the check for new Unity style sheets ran every 20 s and after every window change and cost 40-70 ms in a big scene;
  it now runs once after a window change and every 5 minutes. Fewer scans of Unity's objects when the theme applies.
- Faster: dragging the accent colour no longer refreshes Unity's skin every frame; the theme follows 0.3 s after you stop.
- Fixed: a newly opened window could keep Unity's colours until you hovered it; it now redraws once it is themed.
- Fixed: the window-frame pass leaked a process handle every 3 s and re-sent the title bar colours to every window; it now only
  styles new windows.
- The Console stays quiet unless "Log theme changes to the Console" is on. A one-time hint after install says where the
  switch is. The settings page links to the other Hapyr tools.

## 1.1.0 - 2026-11-24

- Fixed: the VRChat SDK panel's Build section stayed Unity grey (VRChat paints it rgb(56, 56, 56) with an id selector the theme did
  not override). It now shows the themed window background, and its top line is the bar colour.
- New: "Title bar in the theme colours (Windows 11)": title bar in the bar colour, its text in the text colour, the window border in
  the accent. Windows 10 has no such setting; there the option greys itself out and the title bar keeps the Windows accent colour.
- Settings: the title bar options moved into a "Window frame (Windows)" group. Theme files save the new option.
- Not possible (tested on Windows 10): recolouring the native menu bar. A visual style ignores the menu background brush, and
  un-theming the window to get a plain bar also replaces the title bar with a classic frame until the window is recreated.

## 1.0.0 - 2026-11-24

- First release of the Retroma editor theme as a package: accent presets, theme files, dot strength, part switches.
  Colour variables are built in memory (no generated files). Applies reliably after script reloads while Unity is in the
  background. Fonts moved to the separate Hapyr Font Loader.
