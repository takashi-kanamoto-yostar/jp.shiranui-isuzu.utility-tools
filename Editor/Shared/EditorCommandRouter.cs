using UnityEngine;
using UnityEngine.UIElements;

namespace IsuzuUtilityTools.EditorShared
{
    internal static class EditorCommandRouter
    {
        internal const string Cut = "Cut";
        internal const string Copy = "Copy";
        internal const string Paste = "Paste";
        internal const string Duplicate = "Duplicate";
        internal const string Delete = "Delete";
        internal const string SoftDelete = "SoftDelete";
        internal const string Rename = "Rename";
        internal const string SelectAll = "SelectAll";
        internal const string FrameSelected = "FrameSelected";
        internal const string Find = "Find";

        // FR-2.4 / design §4.5: 全ての単一キーバインドは [Shortcut] 登録に統一する。
        // ここに残しているのは Unity の EditMenu (Ctrl+C / Ctrl+V 等) が UI Toolkit パネルで
        // ExecuteCommandEvent を発行しなかったときのフォールバック。Delete / F2 / Ctrl+D は
        // ProjectBrowserShortcuts に [Shortcut] として登録済みのためここからは除外する。
        internal static string GetCommandName(KeyDownEvent evt, bool plainFFramesSelection)
        {
            if (evt == null || IsTextInputTarget(evt.target))
            {
                return null;
            }

            var actionKey = evt.ctrlKey || evt.commandKey;

            if (actionKey)
            {
                switch (evt.keyCode)
                {
                    case KeyCode.A:
                        return SelectAll;
                    case KeyCode.C:
                        return Copy;
                    case KeyCode.X:
                        return Cut;
                    case KeyCode.V:
                        return Paste;
                    case KeyCode.F:
                        return Find;
                }
            }

            if (plainFFramesSelection && evt.keyCode == KeyCode.F)
            {
                return FrameSelected;
            }

            return null;
        }

        internal static bool IsTextInputTarget(object target)
        {
            var element = target as VisualElement;

            while (element != null)
            {
                if (element is TextField)
                {
                    return true;
                }

                element = element.parent;
            }

            return false;
        }

        internal static void Stop(EventBase evt)
        {
            if (evt == null)
            {
                return;
            }

            #pragma warning disable 0618
            evt.PreventDefault();
            #pragma warning restore 0618
            evt.StopImmediatePropagation();
            evt.StopPropagation();
        }
    }
}
