using System;
using System.IO;

using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

using IsuzuUtilityTools.Shared.Rename;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// <see cref="IRenameTarget{T}"/> implementation for assets, keyed by GUID. Drives
    /// the actual <c>AssetDatabase.RenameAsset</c> call and rolls back the visual on
    /// error. Also exposes a UI-Toolkit-side inline rename helper so the AssetView can
    /// edit a row in-place. There is intentionally no modal-dialog fallback — if a
    /// VisualElement host is not available the rename is silently skipped.
    /// </summary>
    /// <remarks>
    /// Per-window instance: each <see cref="ProjectBrowserWindow"/> owns its own
    /// adapter so that simultaneously open Project Browser windows can rename
    /// independently without blocking each other's <c>IsRenaming</c> state.
    /// </remarks>
    internal sealed class AssetRenameAdapter : IRenameTarget<string>
    {
        private InlineRenameSession activeSession;

        /// <summary>True while an inline rename popup is currently open for this window.</summary>
        public bool IsActive => this.activeSession != null;

        public bool CanRename(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            // Root folders ("Assets", "Packages/<root>") are immutable.
            if (path == "Assets" || path == "Packages")
            {
                return false;
            }
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
            if (info != null && info.assetPath == path)
            {
                return false;
            }
            return true;
        }

        public string GetCurrentName(string guid)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }
            return AssetDatabase.IsValidFolder(path)
                ? Path.GetFileName(path)
                : Path.GetFileNameWithoutExtension(path);
        }

        public bool RenameEnded(string guid, string newName, bool accepted)
        {
            if (!accepted)
            {
                return false;
            }
            if (string.IsNullOrWhiteSpace(newName))
            {
                return false;
            }
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            var trimmed = newName.Trim();
            var original = this.GetCurrentName(guid);
            if (trimmed == original)
            {
                return false;
            }

            var error = AssetDatabase.RenameAsset(path, trimmed);
            if (!string.IsNullOrEmpty(error))
            {
                Debug.LogWarning($"[IsuzuProjectBrowser] Rename failed: {error}");
                return false;
            }
            return true;
        }

        /// <summary>
        /// Starts an inline rename popup floated over the currently selected asset row
        /// of <paramref name="window"/>. <paramref name="refresh"/> is invoked after a
        /// successful commit so the view rebuilds; <paramref name="selectGuid"/> gets
        /// the same guid back (asset rename keeps its GUID).
        /// </summary>
        internal void BeginRename(ProjectBrowserWindow window, string guid, Action refresh, Action<string> selectGuid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return;
            }
            // 既存セッションがあれば打ち切り。
            this.activeSession?.Cancel();
            this.activeSession = null;

            if (!this.CanRename(guid))
            {
                return;
            }

            if (window == null || window.rootVisualElement == null)
            {
                // インライン rename は VisualElement ホストが必要。モーダルへのフォールバックは行わない。
                return;
            }

            var rowRect = window.AssetView?.GetRowWorldRect(guid) ?? default;
            if (rowRect.width <= 1f || rowRect.height <= 1f)
            {
                // 行が可視範囲にない / レイアウト未確定。インライン以外のフォールバックは行わない。
                return;
            }

            this.activeSession = new InlineRenameSession(this, window, guid, rowRect, refresh, selectGuid);
            this.activeSession.Start();
        }

        internal void EndCurrent()
        {
            this.activeSession?.Dispose();
            this.activeSession = null;
        }

        /// <summary>
        /// Stateful inline-rename session: drops a TextField on top of the row and ends
        /// on Enter / Esc / focus-loss / clicking outside. Maps roughly to Unity's
        /// internal <c>RenameOverlay</c> behaviour but in UI Toolkit space.
        /// </summary>
        private sealed class InlineRenameSession
        {
            private readonly AssetRenameAdapter owner;
            private readonly ProjectBrowserWindow window;
            private readonly string guid;
            private readonly Rect rowRect;
            private readonly Action refresh;
            private readonly Action<string> selectGuid;
            private readonly string originalName;
            private TextField field;
            private VisualElement overlay;
            private bool closed;

            internal InlineRenameSession(
                AssetRenameAdapter owner,
                ProjectBrowserWindow window,
                string guid,
                Rect rowRect,
                Action refresh,
                Action<string> selectGuid)
            {
                this.owner = owner;
                this.window = window;
                this.guid = guid;
                this.rowRect = rowRect;
                this.refresh = refresh;
                this.selectGuid = selectGuid;
                this.originalName = owner.GetCurrentName(guid);
            }

            internal void Start()
            {
                var root = this.window.rootVisualElement;
                this.overlay = new VisualElement
                {
                    pickingMode = PickingMode.Ignore,
                };
                this.overlay.style.position = Position.Absolute;
                this.overlay.style.left = 0;
                this.overlay.style.top = 0;
                this.overlay.style.right = 0;
                this.overlay.style.bottom = 0;

                this.field = new TextField
                {
                    value = this.originalName,
                };
                this.field.style.position = Position.Absolute;
                this.field.style.left = this.rowRect.x - root.worldBound.x;
                this.field.style.top = this.rowRect.y - root.worldBound.y;
                this.field.style.width = Mathf.Max(80f, this.rowRect.width);
                this.field.style.height = Mathf.Max(18f, this.rowRect.height);
                this.field.RegisterCallback<KeyDownEvent>(this.OnKeyDown, TrickleDown.TrickleDown);
                this.field.RegisterCallback<FocusOutEvent>(this.OnFocusOut);
                this.overlay.Add(this.field);

                root.Add(this.overlay);

                this.field.schedule.Execute(() =>
                {
                    this.field.Focus();
                    var inputElement = this.field.Q<TextElement>();
                    inputElement?.Focus();
                    this.field.SelectAll();
                }).StartingIn(10);
            }

            private void OnKeyDown(KeyDownEvent evt)
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    this.Commit();
                    evt.StopPropagation();
                }
                else if (evt.keyCode == KeyCode.Escape)
                {
                    this.Cancel();
                    evt.StopPropagation();
                }
            }

            private void OnFocusOut(FocusOutEvent evt)
            {
                // spec FR-3.3: フォーカス喪失は Cancel (元の名前を維持する)。
                this.Cancel();
            }

            internal void Commit()
            {
                if (this.closed)
                {
                    return;
                }
                this.closed = true;
                var entered = this.field?.value ?? string.Empty;
                this.Dispose();
                if (this.owner.RenameEnded(this.guid, entered, true))
                {
                    this.refresh?.Invoke();
                    this.selectGuid?.Invoke(this.guid);
                }
            }

            internal void Cancel()
            {
                if (this.closed)
                {
                    return;
                }
                this.closed = true;
                this.Dispose();
                // Cancel: 何もしない (元の名前のまま)
            }

            internal void Dispose()
            {
                if (this.overlay != null && this.overlay.parent != null)
                {
                    this.overlay.parent.Remove(this.overlay);
                }
                this.overlay = null;
                this.field = null;
                if (ReferenceEquals(this.owner.activeSession, this))
                {
                    this.owner.activeSession = null;
                }
            }
        }
    }
}
