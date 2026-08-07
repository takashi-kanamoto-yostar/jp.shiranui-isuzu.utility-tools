using System;

using UnityEngine;
using UnityEditor;
using UnityEditor.ShortcutManagement;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// The context the modal shortcuts declare, so the Shortcuts window lists them under
    /// <c>IsuzuTools/ModalTransform</c> and lets them be rebound.
    /// <para>
    /// It reports itself active only while a hierarchy window has focus, never while the Scene
    /// View does. That split is deliberate. With the Scene View focused,
    /// <see cref="ModalTransformDriver"/> claims the key from the Scene View's own IMGUI pass,
    /// which Unity runs before the shortcut manager sees the event; dispatching from the shortcut
    /// manager there would be unreliable, because a modal key can share its binding with another
    /// non-global entry — S is also <c>Overlays/Show Tool Settings</c>, bound to
    /// <c>typeof(SceneView)</c> — and two live candidates make the shortcut manager raise a
    /// conflict prompt instead of running either one.
    /// </para>
    /// <para>
    /// With a hierarchy window focused the Scene View never sees the key at all, and the
    /// <c>typeof(SceneView)</c> entries are not candidates either, so dispatching here is both
    /// necessary and free of that collision. This mirrors Unity's own
    /// <c>ToolShortcutContext</c>, which keeps W/E/R working from the hierarchy.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    internal sealed class ModalTransformShortcutContext : IShortcutContext
    {
        private static readonly Type UnityHierarchyWindowType =
            typeof(EditorWindow).Assembly.GetType("UnityEditor.SceneHierarchyWindow");

        private static ModalTransformShortcutContext registered;

        static ModalTransformShortcutContext()
        {
            // 登録は Editor の初期化が落ち着いてから。Unity 標準の ToolShortcutContext と同じ作法。
            EditorApplication.delayCall += Register;
            AssemblyReloadEvents.beforeAssemblyReload += Unregister;
        }

        public bool active
        {
            get
            {
                if (!ModalTransformSettings.Instance.Enabled)
                {
                    return false;
                }

                if (!IsHierarchyFocused())
                {
                    return false;
                }

                return GUIUtility.hotControl == 0;
            }
        }

        private static void Register()
        {
            if (registered != null)
            {
                return;
            }

            registered = new ModalTransformShortcutContext();
            ShortcutManager.RegisterContext(registered);
        }

        private static void Unregister()
        {
            if (registered == null)
            {
                return;
            }

            ShortcutManager.UnregisterContext(registered);
            registered = null;
        }

        /// <summary>
        /// True when the focused window is a hierarchy. Recognises Unity's own window and this
        /// package's replacement by name, so no assembly-level dependency is created between the
        /// two tools.
        /// </summary>
        private static bool IsHierarchyFocused()
        {
            var focused = EditorWindow.focusedWindow;
            if (focused == null)
            {
                return false;
            }

            if (UnityHierarchyWindowType != null && UnityHierarchyWindowType.IsInstanceOfType(focused))
            {
                return true;
            }

            return focused.GetType().Name == "OriginalHierarchyWindow";
        }
    }
}
