# Hapyr Hierarchy Colours

Colours the **names** of GameObjects in the Hierarchy, so groups, avatars and systems stand out without filled bars over
the rows. Selected rows keep Unity's selection colour and inactive objects stay dimmed.

## Use

- **Right-click an object in the Hierarchy > Hierarchy Colour**: pick one of ten pastel presets, **Bold** for group
  headers, or **Clear**. With several objects selected, all of them change. Everything can be undone.
- **Hierarchy Colour > Pick...** opens a small picker: presets, any colour, bold, clear.
- The colour is stored on the object in an editor-only **Hierarchy Colour** component, so it travels with prefabs and
  every prefab instance shows it. You can also add or edit the component in the Inspector.
- **Tools > Hapyr > Hierarchy Colours > Colour Names** switches the colouring off and on; **Settings...** (or
  Preferences > Hapyr > Hierarchy Colours) has the options below.

## Color Labeler

If Color Labeler is installed, its labels show as name colours too (its panels as bold names), and
its own bars, icons and panels in the Hierarchy are hidden. Its right-click label menu and its Project window marks keep
working, and nothing in Color Labeler is edited. Both options can be switched off in the settings. A Hierarchy Colour on the
same object wins over its label.

## Builds

The component does nothing at run time. The VRChat SDK removes it from uploads (it is marked editor-only), and with NDMF
installed it is also removed from the avatar build copy first thing, so optimisers such as Avatar Optimizer neither warn
about it nor keep objects because of it.

## Good to know

- Coloured names need the Harmony library, which ships with the VRChat SDK. Without it, coloured rows get a small colour
  bar at the right end instead.
- Works with the Hapyr Theme Loader and Font Loader, and with any editor theme.

Unity 2022.3. MIT licence.
