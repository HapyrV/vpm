# Changelog

## 1.1.2 - 2026-11-30

- The "Other Hapyr tools" buttons on the settings page include the new Hierarchy Colours tool.

## 1.1.1 - 2026-11-30

- Fixed: bold text from other tools (the VRChat SDK's titles, coloured Hierarchy rows, ...) still looked smeared and
  low-res, with letters running together: Unity fakes bold for fonts without a bold face. With "Regular instead of bold" on,
  the editor now uses a copy of each chosen font marked as bold (same letters, in "<install folder>/Regular as Bold"), so
  Unity never fakes it, in any tool.

## 1.1.0 - 2026-11-30

- Works with Unity's Light editor theme too (it only changed the Dark skin before).
- Faster: one scan of Unity's skins per pass instead of two or three, and the stored originals are read once per script
  load instead of on every pass (about 90 ms down to 30 ms in a big scene).
- Faster: dragging a size slider in the settings applies once, 0.4 s after you stop, instead of every frame.
- Fixed: a newly opened window could show Unity's font until you hovered it.
- "Install a Windows Font" lists 400+ fonts without lag (only the visible rows are drawn) and shows how many match the search;
  picking a font still works if scripts reloaded while the window was open.
- A one-time hint after install says where to pick a font. The settings page links to the other Hapyr tools.

## 1.0.0 - 2026-11-24

- First release: custom body and heading fonts for IMGUI and UI Toolkit, sized from the font's real capital height,
  install from .zip / font file / Windows fonts, import settings helper. Re-applies sizes when Unity refreshes its skin.
