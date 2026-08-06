using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

using IsuzuUtilityTools.Shared.Shortcuts;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// The keys that open a modal session, plus the switch that hands them back to Unity.
    /// Every binding is rebindable from Edit &gt; Shortcuts under <c>IsuzuTools/ModalTransform</c>.
    /// <para>
    /// The three operation entries exist to record and expose their bindings.
    /// <see cref="ModalTransformShortcutContext"/> is never registered, so the shortcut manager
    /// does not dispatch them; <see cref="ModalTransformDriver"/> reads the binding and acts on the
    /// key from the Scene View instead. The bodies below stay correct if they are ever reached.
    /// </para>
    /// </summary>
    internal static class ModalTransformShortcuts
    {
        private const string ToggleMenuPath = "Window/Isuzu Utility Tools/Modal Transform (Blender Mode)";

        [Shortcut(IsuzuShortcutIds.ModalTransformTranslate, typeof(ModalTransformShortcutContext), KeyCode.G)]
        private static void BeginTranslate()
        {
            ModalTransformDriver.Begin(ModalOperation.Translate);
        }

        [Shortcut(IsuzuShortcutIds.ModalTransformRotate, typeof(ModalTransformShortcutContext), KeyCode.R)]
        private static void BeginRotate()
        {
            ModalTransformDriver.Begin(ModalOperation.Rotate);
        }

        [Shortcut(IsuzuShortcutIds.ModalTransformScale, typeof(ModalTransformShortcutContext), KeyCode.S)]
        private static void BeginScale()
        {
            ModalTransformDriver.Begin(ModalOperation.Scale);
        }

        /// <summary>
        /// Unbound by default. Assign a key in the Shortcuts window to flip the mode without
        /// leaving the Scene View.
        /// </summary>
        [Shortcut(IsuzuShortcutIds.ModalTransformToggleMode, typeof(SceneView))]
        private static void ToggleModeShortcut()
        {
            ToggleMode();
        }

        [MenuItem(ToggleMenuPath, false, 120)]
        private static void ToggleModeMenu()
        {
            ToggleMode();
        }

        [MenuItem(ToggleMenuPath, true)]
        private static bool ToggleModeMenuValidate()
        {
            Menu.SetChecked(ToggleMenuPath, ModalTransformSettings.Instance.Enabled);
            return true;
        }

        /// <summary>Flips the mode and reports the new state in the Scene View.</summary>
        internal static void ToggleMode()
        {
            var settings = ModalTransformSettings.Instance;
            var next = !settings.Enabled;
            settings.SetEnabled(next);

            var view = SceneView.lastActiveSceneView;
            if (view != null)
            {
                view.ShowNotification(
                    new GUIContent(next ? "Blender Mode: ON  (G / R / S)" : "Blender Mode: OFF  (W / E / R)"),
                    1.0);
            }
        }
    }
}
