using System;
using UnityEditor;
using UnityEngine;

namespace Hapyr.Retroma
{
    /// <summary>
    /// Runs an action once, a short pause after the last Schedule() call. Dragging the accent colour or a slider calls
    /// Schedule every frame; the expensive work (refreshing Unity's skin, recolouring textures) then runs once at the end.
    /// </summary>
    internal sealed class Debounce
    {
        private readonly double seconds;
        private readonly Action action;
        private double due;
        private bool hooked;

        public Debounce(double seconds, Action action)
        {
            this.seconds = seconds;
            this.action = action;
        }

        public void Schedule()
        {
            due = EditorApplication.timeSinceStartup + seconds;
            if (hooked)
                return;
            hooked = true;
            EditorApplication.update += Tick;
        }

        private void Tick()
        {
            if (EditorApplication.timeSinceStartup < due)
                return;
            EditorApplication.update -= Tick;
            hooked = false;
            try { action(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
