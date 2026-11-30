using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Hapyr.HierarchyColors
{
    /// <summary>The small drop-down from "Hierarchy Colour/Pick...": preset swatches, any colour, bold, clear.</summary>
    internal sealed class HierarchyColorPicker : EditorWindow
    {
        private GameObject[] targets;

        public static void Open(GameObject[] targets, Vector2 screenPos)
        {
            var w = CreateInstance<HierarchyColorPicker>();
            w.targets = targets;
            w.ShowAsDropDown(new Rect(screenPos, Vector2.zero), new Vector2(Swatches.Width, 120f));
        }

        private void OnGUI()
        {
            targets = targets?.Where(t => t != null).ToArray();
            if (targets == null || targets.Length == 0)
            {
                Close();
                return;
            }
            GameObject first = targets[0];
            first.TryGetComponent(out HierarchyColor own);
            bool hasColour = HierarchyColors.TryGetColor(first, out Color current, out bool bold);

            GUILayout.Space(4);
            GUILayout.Label(targets.Length == 1 ? first.name : targets.Length + " objects", EditorStyles.boldLabel);
            if (Swatches.Draw(hasColour ? current : (Color?)null, out Color picked))
                HierarchyColors.SetColor(targets, picked);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                Color custom = EditorGUILayout.ColorField(GUIContent.none, hasColour ? current : Color.white, true, false, false, GUILayout.Width(60));
                if (EditorGUI.EndChangeCheck())
                    HierarchyColors.SetColor(targets, custom);
                EditorGUI.BeginChangeCheck();
                bool b = GUILayout.Toggle(bold, "Bold", EditorStyles.miniButton, GUILayout.Width(44));
                if (EditorGUI.EndChangeCheck())
                    HierarchyColors.SetBold(targets, b);
                using (new EditorGUI.DisabledScope(!targets.Any(t => t.TryGetComponent(out HierarchyColor _))))
                {
                    if (GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.Width(44)))
                        HierarchyColors.Clear(targets);
                }
            }
            if (own == null && hasColour)
                GUILayout.Label("Colour from Color Labeler", EditorStyles.centeredGreyMiniLabel);
        }
    }

    /// <summary>A row of preset swatches (shared by the picker and the component inspector).</summary>
    internal static class Swatches
    {
        private const float Size = 20f, Gap = 3f;
        public static float Width => HierarchyColors.Presets.Length * (Size + Gap) + 10f;

        public static bool Draw(Color? current, out Color picked)
        {
            picked = default;
            bool clicked = false;
            Rect row = GUILayoutUtility.GetRect(Width - 10f, Size + 4f, GUILayout.ExpandWidth(false));
            for (int i = 0; i < HierarchyColors.Presets.Length; i++)
            {
                HierarchyColors.Preset p = HierarchyColors.Presets[i];
                var r = new Rect(row.x + i * (Size + Gap), row.y + 2f, Size, Size);
                bool on = current.HasValue && HierarchyColors.Same(current.Value, p.Color);
                if (on)
                    EditorGUI.DrawRect(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), EditorGUIUtility.isProSkin ? Color.white : Color.black);
                EditorGUI.DrawRect(r, p.Color);
                if (GUI.Button(r, new GUIContent("", p.Name), GUIStyle.none))
                {
                    picked = p.Color;
                    clicked = true;
                }
            }
            return clicked;
        }
    }

    [CustomEditor(typeof(HierarchyColor)), CanEditMultipleObjects]
    internal sealed class HierarchyColorEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty color = serializedObject.FindProperty(nameof(HierarchyColor.color));
            SerializedProperty bold = serializedObject.FindProperty(nameof(HierarchyColor.bold));
            if (Swatches.Draw(color.hasMultipleDifferentValues ? (Color?)null : color.colorValue, out Color picked))
                color.colorValue = picked;
            EditorGUILayout.PropertyField(color, new GUIContent("Name colour"));
            EditorGUILayout.PropertyField(bold, new GUIContent("Bold"));
            serializedObject.ApplyModifiedProperties();
            if (!HierarchyColors.Enabled)
                EditorGUILayout.HelpBox("Name colours are switched off (" + HierarchyColors.MenuRoot + " > Colour Names).", MessageType.None);
        }
    }
}
