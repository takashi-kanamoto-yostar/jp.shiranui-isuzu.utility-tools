using System;

using UnityEditor;
using UnityEngine;

namespace IsuzuUtilityTools.Shared.Rename
{
    /// <summary>
    /// IMGUI inline rename overlay mirroring Unity's internal <c>RenameOverlay</c>.
    /// Generic on the identifier type <typeparamref name="T"/> so it can be reused for
    /// GameObject instanceIDs (<c>int</c>) and asset GUIDs (<c>string</c>).
    /// </summary>
    /// <remarks>
    /// Lifecycle:
    /// <list type="number">
    /// <item>Caller calls <see cref="BeginRename"/> for the target row.</item>
    /// <item>Each frame, caller invokes <see cref="OnEvent"/> at the top of OnGUI to
    /// reserve control ids and intercept delay-cancel input.</item>
    /// <item>Caller paints the row but leaves the label area blank for the renaming row
    /// and assigns <see cref="EditFieldRect"/> at Repaint.</item>
    /// <item>Caller calls <see cref="OnGUI"/> last to draw the text field.</item>
    /// <item>If <see cref="OnGUI"/> returns false the session is over; caller reads
    /// <see cref="UserAcceptedRename"/> + <see cref="Name"/> and runs its own
    /// <see cref="IRenameTarget{T}.RenameEnded"/> handler, then calls <see cref="Clear"/>.</item>
    /// </list>
    /// </remarks>
    [Serializable]
    public sealed class IsuzuRenameOverlay<T>
    {
        private const string FocusName = "IsuzuRenameOverlayField";
        private const float RenameDelay = 0.18f;
        private static readonly int TextFieldHash = "IsuzuRenameField".GetHashCode();

        [SerializeField] private bool isRenaming;
        [SerializeField] private bool userAcceptedRename;
        [SerializeField] private string nameBeingEdited;
        [SerializeField] private string originalName;
        [SerializeField] private Rect editFieldRect;
        [SerializeField] private bool isWaitingForDelay;
        [SerializeField] private bool trimWhitespace;
        [SerializeField] private bool isRenamingFilename;

        private T userData;
        private EventType originalEventType = EventType.Ignore;
        private int textFieldControlID;
        private EditorWindow clientWindow;

        /// <summary>True while a rename session is active.</summary>
        public bool IsRenaming => this.isRenaming;

        /// <summary>The identifier passed in to <see cref="BeginRename"/>.</summary>
        public T UserData => this.userData;

        /// <summary>The (potentially edited) name; empty string until first OnGUI frame.</summary>
        public string Name => this.nameBeingEdited;

        /// <summary>The name as it was at <see cref="BeginRename"/>.</summary>
        public string OriginalName => this.originalName;

        /// <summary>True when the last <see cref="EndRename"/> was an Enter / commit.</summary>
        public bool UserAcceptedRename => this.userAcceptedRename;

        /// <summary>True during the optional delay between BeginRename and editable state.</summary>
        public bool IsWaitingForDelay => this.isWaitingForDelay;

        /// <summary>
        /// The rect into which the text field is drawn. Caller must assign this each
        /// Repaint frame after computing the row layout.
        /// </summary>
        public Rect EditFieldRect
        {
            get => this.editFieldRect;
            set => this.editFieldRect = value;
        }

        /// <summary>When true, trims leading / trailing whitespace on EndRename.</summary>
        public bool TrimLeadingAndTrailingWhitespace
        {
            get => this.trimWhitespace;
            set => this.trimWhitespace = value;
        }

        /// <summary>When true, strips invalid filename characters on EndRename.</summary>
        public bool IsRenamingFilename
        {
            get => this.isRenamingFilename;
            set => this.isRenamingFilename = value;
        }

        /// <summary>Returns true when the rename text field currently owns keyboard focus.</summary>
        public bool HasKeyboardFocus()
            => GUI.GetNameOfFocusedControl() == FocusName;

        /// <summary>
        /// Starts a rename session. Returns false if another session is already in flight.
        /// </summary>
        public bool BeginRename(T userData, string name, float delay)
        {
            if (this.isRenaming)
            {
                return false;
            }

            this.userData = userData;
            this.originalName = name ?? string.Empty;
            this.nameBeingEdited = this.originalName;
            this.userAcceptedRename = false;
            this.isRenaming = true;
            this.isWaitingForDelay = delay > 0f;
            this.editFieldRect = default;
            this.textFieldControlID = 0;
            this.clientWindow = EditorWindow.focusedWindow;

            if (this.isWaitingForDelay)
            {
                EditorApplication.delayCall += this.OnDelayExpired;
            }

            this.clientWindow?.Repaint();
            return true;
        }

        /// <summary>
        /// Convenience overload using the default 0.18s delay.
        /// </summary>
        public bool BeginRename(T userData, string name)
            => this.BeginRename(userData, name, RenameDelay);

        /// <summary>
        /// Must be called at the top of the host's OnGUI. Reserves control ids, requests
        /// focus on the rename field, and watches for input during the start delay so a
        /// second click cancels the session (double-click vs select-and-rename heuristic).
        /// Returns false when the session was cancelled by such input.
        /// </summary>
        public bool OnEvent()
        {
            if (!this.isRenaming)
            {
                return true;
            }

            if (!this.isWaitingForDelay)
            {
                GUIUtility.GetControlID(84895748, FocusType.Passive);
                GUI.SetNextControlName(FocusName);
                EditorGUI.FocusTextInControl(FocusName);
                this.textFieldControlID = GUIUtility.GetControlID(
                    TextFieldHash, FocusType.Keyboard, this.editFieldRect);
            }

            this.originalEventType = Event.current.type;
            if (this.isWaitingForDelay &&
                (this.originalEventType == EventType.MouseDown ||
                 this.originalEventType == EventType.KeyDown))
            {
                this.EndRename(false);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Draws the text field. Returns true while the session continues, false once it
        /// ended this frame. <paramref name="style"/> defaults to <see cref="EditorStyles.textField"/>.
        /// </summary>
        public bool OnGUI(GUIStyle style = null)
        {
            if (this.isWaitingForDelay)
            {
                return true;
            }
            if (!this.isRenaming)
            {
                return false;
            }
            if (this.editFieldRect.width <= 0f || this.editFieldRect.height <= 0f || this.textFieldControlID == 0)
            {
                HandleUtility.Repaint();
                return true;
            }

            var evt = Event.current;

            if (evt.type == EventType.KeyDown)
            {
                if (evt.keyCode == KeyCode.Escape)
                {
                    evt.Use();
                    this.EndRename(false);
                    return false;
                }
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    evt.Use();
                    this.EndRename(true);
                    return false;
                }
            }

            // spec FR-3.3: MouseDown outside the edit rect cancels the rename
            // (focus loss / outside click does NOT commit — the original name stays).
            if (this.originalEventType == EventType.MouseDown &&
                !this.editFieldRect.Contains(Event.current.mousePosition))
            {
                this.EndRename(false);
                return false;
            }

            if (GUIUtility.keyboardControl != this.textFieldControlID)
            {
                GUIUtility.keyboardControl = this.textFieldControlID;
            }

            GUI.SetNextControlName(FocusName);
            style ??= EditorStyles.textField;
            this.nameBeingEdited = EditorGUI.TextField(this.editFieldRect, this.nameBeingEdited, style);

            if (evt.type == EventType.ScrollWheel)
            {
                evt.Use();
            }
            return true;
        }

        /// <summary>
        /// Ends the session. <paramref name="accepted"/> = true for Enter/commit, false for cancel.
        /// </summary>
        public void EndRename(bool accepted)
        {
            if (!this.isRenaming)
            {
                return;
            }

            EditorGUIUtility.editingTextField = false;

            if (this.isRenamingFilename && !string.IsNullOrEmpty(this.nameBeingEdited))
            {
                this.nameBeingEdited = UnityEditorInternal.InternalEditorUtility
                    .RemoveInvalidCharsFromFileName(this.nameBeingEdited, true);
            }
            if (this.trimWhitespace)
            {
                this.nameBeingEdited = this.nameBeingEdited?.Trim();
            }

            this.userAcceptedRename = accepted;
            this.isRenaming = false;
            this.isWaitingForDelay = false;
            this.clientWindow?.Repaint();
        }

        /// <summary>Resets all internal state. Call after running RenameEnded.</summary>
        public void Clear()
        {
            this.isRenaming = false;
            this.isWaitingForDelay = false;
            this.userAcceptedRename = false;
            this.nameBeingEdited = string.Empty;
            this.originalName = string.Empty;
            this.editFieldRect = default;
            this.userData = default;
            this.textFieldControlID = 0;
            this.originalEventType = EventType.Ignore;
            this.clientWindow = null;
        }

        private void OnDelayExpired()
        {
            if (!this.isRenaming || !this.isWaitingForDelay)
            {
                return;
            }
            this.isWaitingForDelay = false;
            this.clientWindow?.Repaint();
        }
    }
}
