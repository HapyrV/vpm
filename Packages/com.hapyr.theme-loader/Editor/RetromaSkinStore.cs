using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Survives script reloads (HideAndDontSave, found again with FindObjectsOfTypeAll). Holds Unity's original skin
    /// textures and colours so RetromaSkin can put them back or recolour from them, and the textures Retroma made so
    /// they are destroyed instead of leaking. Lives in its own file because a ScriptableObject class must match its file name.
    /// </summary>
    public sealed class RetromaSkinStore : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public int skin, style, state;
            public Texture2D background;
            public Texture2D[] scaled;
            public Color text;
        }

        public List<Entry> originals = new List<Entry>();
        public List<Texture2D> made = new List<Texture2D>();
        public List<Texture2D> garbage = new List<Texture2D>();   // replaced textures, destroyed after the next script reload
        public string paletteKey;
        public int version;   // 2 = originals indexed by the dark skins found in memory (see RetromaSkin.DarkSkins)

        // One style that was recoloured, to notice if Unity rebuilt its skins behind our back.
        public int sentinelSkin = -1, sentinelStyle, sentinelState;
        public Texture2D sentinel;
    }
}
