using UnityEngine;
using UnityEditor;
using UnityEditor.ShortcutManagement;

using IsuzuUtilityTools.Shared.Shortcuts;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// Owns the active modal session and feeds it Scene View input.
    /// <para>
    /// Runs from <see cref="SceneView.duringSceneGui"/>, which the Scene View invokes before its
    /// gizmos, before the camera navigation handling and before its Escape handler. Unity also
    /// dispatches window IMGUI ahead of the shortcut manager, so consuming an event here keeps it
    /// away from every other binding for the duration of the session.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    internal static class ModalTransformDriver
    {
        private static readonly int ModalControlHint = "IsuzuModalTransform".GetHashCode();

        /// <summary>Survives a domain reload so a leaked <see cref="Tools.hidden"/> can be repaired.</summary>
        private const string HiddenFlagKey = "IsuzuUtilityTools.ModalTransform.ToolsHidden";

        private static ModalTransformSession session;

        static ModalTransformDriver()
        {
            SceneView.duringSceneGui += OnSceneGui;
            Selection.selectionChanged += CancelIfActive;
            Undo.undoRedoPerformed += AbandonIfActive;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.update += OnEditorUpdate;
            AssemblyReloadEvents.beforeAssemblyReload += CancelIfActive;
            ModalTransformSettings.OnSettingsChanged += OnSettingsChanged;
        }

        /// <summary>True while a modal edit is in progress.</summary>
        public static bool IsActive => session != null && !session.IsFinished;

        /// <summary>Starts a modal edit in the focused Scene View, if there is something to edit.</summary>
        public static void Begin(ModalOperation operation)
        {
            var settings = ModalTransformSettings.Instance;
            if (!settings.Enabled)
            {
                return;
            }

            var startedFromSceneView = EditorWindow.focusedWindow is SceneView;
            var view = startedFromSceneView
                ? (SceneView)EditorWindow.focusedWindow
                : SceneView.lastActiveSceneView;

            if (view == null)
            {
                return;
            }

            CancelIfActive();

            session = ModalTransformSession.Begin(operation, view, settings);
            if (session == null)
            {
                return;
            }

            SessionState.SetBool(HiddenFlagKey, true);

            // Hierarchy から始めた場合、以降のキーは Scene View が受け取る必要がある。
            if (!startedFromSceneView)
            {
                view.Focus();
            }

            view.Repaint();
        }

        /// <summary>Aborts any running session, restoring the transforms it had changed.</summary>
        public static void CancelIfActive()
        {
            if (session == null)
            {
                return;
            }

            session.Cancel();
            Discard();
        }

        /// <summary>
        /// Ends a session without restoring or unwinding anything. Undo has already rewound the
        /// scene by the time this runs, and touching the undo API from inside its own callback
        /// trips an assertion in Unity.
        /// </summary>
        private static void AbandonIfActive()
        {
            if (session == null)
            {
                return;
            }

            session.Abandon();
            Discard();
        }

        private static void Discard()
        {
            session = null;
            SessionState.SetBool(HiddenFlagKey, false);
        }

        private static void DiscardIfFinished()
        {
            if (session != null && session.IsFinished)
            {
                Discard();
            }
        }

        private static void OnSettingsChanged()
        {
            if (!ModalTransformSettings.Instance.Enabled)
            {
                CancelIfActive();
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            CancelIfActive();
        }

        private static void OnEditorUpdate()
        {
            if (session != null)
            {
                return;
            }

            // セッションが失われたのに標準ギズモを隠したままだと、原因の分からない不具合になる。
            if (!SessionState.GetBool(HiddenFlagKey, false))
            {
                return;
            }

            Tools.hidden = false;
            SessionState.SetBool(HiddenFlagKey, false);
            SceneView.RepaintAll();
        }

        private static void OnSceneGui(SceneView view)
        {
            DiscardIfFinished();

            if (session == null)
            {
                TryBeginFromKey(view);
                return;
            }

            if (view != session.Owner)
            {
                return;
            }

            if (!session.Targets.IsValid)
            {
                CancelIfActive();
                return;
            }

            var evt = Event.current;
            var controlId = GUIUtility.GetControlID(ModalControlHint, FocusType.Passive);

            switch (evt.type)
            {
                case EventType.Layout:
                case EventType.MouseMove:
                    // 矩形選択は duringSceneGui より前に既定コントロールを登録する。後から上書きして奪う。
                    HandleUtility.AddDefaultControl(controlId);
                    break;
            }

            if (session.IsPending && evt.type != EventType.Used)
            {
                session.LatchAnchor(evt.mousePosition);
            }

            switch (evt.type)
            {
                case EventType.Repaint:
                    // Repaint でトランスフォームを書き換えると描画中の変更になるため、描くだけにする。
                    ModalTransformHud.Draw(view, session);
                    return;

                case EventType.KeyDown:
                    // Windows では KeyDown が2回来る。1回目に keyCode、2回目に character が載る。
                    if (evt.keyCode != KeyCode.None)
                    {
                        session.HandleCommandKey(evt);
                    }
                    else if (evt.character != '\0')
                    {
                        session.HandleCharacter(evt.character);
                    }

                    if (session != null && !session.IsFinished)
                    {
                        session.UpdateFromMouse(evt.mousePosition, evt.shift, IsSnapModifier(evt));
                    }

                    evt.Use();
                    DiscardIfFinished();
                    view.Repaint();
                    return;

                case EventType.KeyUp:
                    // Shift や Ctrl を離した瞬間に値が飛ばないよう、修飾キーの解除も拾う。
                    session.UpdateFromMouse(evt.mousePosition, evt.shift, IsSnapModifier(evt));
                    evt.Use();
                    view.Repaint();
                    return;

                case EventType.MouseMove:
                case EventType.MouseDrag:
                    session.UpdateFromMouse(evt.mousePosition, evt.shift, IsSnapModifier(evt));
                    evt.Use();
                    view.Repaint();
                    return;

                case EventType.MouseDown:
                    if (evt.button == 0)
                    {
                        session.Confirm();
                    }
                    else if (evt.button == 1)
                    {
                        session.Cancel();
                    }

                    evt.Use();
                    DiscardIfFinished();
                    view.Repaint();
                    return;

                case EventType.MouseUp:
                case EventType.ScrollWheel:
                    // 確定・取り消しの直後に来る MouseUp や、ズーム操作を素通りさせない。
                    evt.Use();
                    return;
            }
        }

        private static bool IsSnapModifier(Event evt)
        {
            return evt.control || evt.command;
        }

        /// <summary>
        /// Opens a session straight from the Scene View's own key handling.
        /// <para>
        /// The shortcut manager only runs on events the focused window left unused, so consuming
        /// the key here keeps it away from every other binding. That matters because a modal key
        /// can collide with a non-global binding — S is also Overlays/Show Tool Settings — and two
        /// live candidates make the shortcut manager raise its conflict prompt instead of firing
        /// either one. The <c>[Shortcut]</c> entries stay registered so the keys remain visible and
        /// rebindable in the Shortcuts window, and this method honours whatever they are bound to.
        /// </para>
        /// </summary>
        private static void TryBeginFromKey(SceneView view)
        {
            var evt = Event.current;
            if (evt.type != EventType.KeyDown || evt.keyCode == KeyCode.None)
            {
                return;
            }

            if (!ModalTransformSettings.Instance.Enabled)
            {
                return;
            }

            if (EditorWindow.focusedWindow != view || GUIUtility.hotControl != 0)
            {
                return;
            }

            // 名前入力などのテキスト編集中はキーを渡さない。
            if (EditorGUIUtility.editingTextField)
            {
                return;
            }

            var operation = MatchOperation(evt);
            if (operation == ModalOperation.None)
            {
                return;
            }

            Begin(operation);

            if (session != null)
            {
                evt.Use();
                view.Repaint();
            }
        }

        private static ModalOperation MatchOperation(Event evt)
        {
            if (BindingMatches(IsuzuShortcutIds.ModalTransformTranslate, evt))
            {
                return ModalOperation.Translate;
            }

            if (BindingMatches(IsuzuShortcutIds.ModalTransformRotate, evt))
            {
                return ModalOperation.Rotate;
            }

            if (BindingMatches(IsuzuShortcutIds.ModalTransformScale, evt))
            {
                return ModalOperation.Scale;
            }

            return ModalOperation.None;
        }

        private static bool BindingMatches(string shortcutId, Event evt)
        {
            var binding = ShortcutManager.instance.GetShortcutBinding(shortcutId);

            foreach (var combination in binding.keyCombinationSequence)
            {
                // 単一キーのバインドしか使わないので、最初の組み合わせだけ見れば足りる。
                return combination.keyCode == evt.keyCode && ModifiersMatch(combination.modifiers, evt);
            }

            return false;
        }

        private static bool ModifiersMatch(ShortcutModifiers modifiers, Event evt)
        {
            var wantsAlt = (modifiers & ShortcutModifiers.Alt) != 0;
            var wantsShift = (modifiers & ShortcutModifiers.Shift) != 0;
            var wantsAction = (modifiers & ShortcutModifiers.Action) != 0;
            var wantsControl = (modifiers & ShortcutModifiers.Control) != 0;

            var hasAction = Application.platform == RuntimePlatform.OSXEditor ? evt.command : evt.control;

            if (wantsAlt != evt.alt || wantsShift != evt.shift)
            {
                return false;
            }

            if (wantsAction != hasAction)
            {
                return false;
            }

            return !wantsControl || evt.control;
        }
    }
}
