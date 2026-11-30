# Changelog

## 1.1.1 - 2026-11-30

- The "Other Hapyr tools" buttons on the settings page include the new Hierarchy Colours tool.

## 1.1.0 - 2026-11-30

- Fixed: renaming a group that ends or starts with "/" left the "Entries no group lists" choice pointing at the old name.
- Faster settings page: the list of top-bar menus is worked out once per script load (it was rebuilt on every repaint), and
  the entry list is grouped once instead of on every repaint.
- A one-time hint after the first sort says where the settings are. The settings page links to the other Hapyr tools.

## 1.0.0 - 2026-11-24

- First release: sorts Tools, GameObject, the Project right-click menu, Create, Window and Help into groups, and moves add-on
  menus from the top bar into Tools. Settings page with groups, per-entry placement, import/export. Rebuilds Unity's native
  entries (with shortcuts) so they can be grouped. Optional redirect of old menu paths.
