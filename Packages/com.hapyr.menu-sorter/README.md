# Hapyr Menu Sorter

Sorts Unity's cluttered menus into tidy submenus: **Tools**, **GameObject** (also the Hierarchy right-click menu), the
**Project window right-click menu**, **Create**, **Window**, **Help**, and add-on menus in the top bar (Poi, Thry, FaceEmo...),
which can be moved into Tools.

Nothing inside your packages is edited. The sorter hides each original entry and adds a copy under its group that runs the
same code, so package updates cannot undo it and switching it off puts Unity's menus back.

## Use

- **Tools > Hapyr > Menu Sorter > Settings...** (or Project Settings > Hapyr > Menu Sorter)
- **Tools > Hapyr > Menu Sorter > Enabled** switches everything on or off.
- **Sort Menus Now** re-sorts (for example after you installed a package); **Print Report to Console** lists every move.

In the settings, each menu has a tab with:

- **Groups**: the submenus, in menu order. Drag to reorder, rename in place, *Line above* adds a separator. A name with
  `/` makes a sub-folder (`Clothing and Outfits/Outfit Retargeting System`).
- **Entries no group lists**: where new or unknown entries go (or *Stay where they are*).
- **Entries in this menu**: every top-level entry with a drop-down to put it in a group or keep it where it is.
- **Tools only: Menus in the top bar to move into Tools.**

Settings are saved in `ProjectSettings/Packages/com.hapyr.menu-sorter/Settings.json`, so a team can share them. *Export* and
*Import* copy them between projects. The defaults suit a VRChat avatar project.

## Good to know

- Unity's own **Open, Delete, Rename, Reimport All, Open Scene Additive, Extract From Prefab** and **Generate Lighting** are drawn
  by native code and cannot be rebuilt by a script, so they always stay where they are. Other native entries (Show in Explorer,
  Copy Path, Refresh, Reimport, Import/Export Package, and the built-in Create entries such as Material Variant or Animator
  Controller) are rebuilt with Unity's own functions, including their shortcuts (Ctrl+R, Ctrl+Alt+C).
- **Redirect old menu paths** (on by default): some tools open entries by path (`EditorApplication.ExecuteMenuItem`). The
  sorter patches that call so an old path still reaches the moved entry. It uses the Harmony library the VRChat SDK ships and
  is simply inactive without it.
- A moved toggle entry may not show its checkmark: tools set checkmarks by path, and Unity offers no way to forward that.
  `Tools/Hapyr/...` is never moved for that reason.
- The **VRChat SDK** top-bar menu is not moved by default, because other tools open its panel by that path.

Unity 2022.3 (the VRChat version). MIT licence.
