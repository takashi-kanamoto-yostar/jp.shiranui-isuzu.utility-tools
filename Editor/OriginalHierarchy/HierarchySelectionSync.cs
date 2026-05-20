using System;
using System.Collections.Generic;

using UnityEditor;

using IsuzuUtilityTools.Shared.Selection;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Two-way bridge between <see cref="HierarchyTreeView"/> selection and Unity's
    /// global <see cref="UnityEditor.Selection"/> using the shared
    /// <see cref="SelectionSync"/> helper to avoid reentry feedback loops.
    /// </summary>
    internal sealed class HierarchySelectionSync
    {
        private readonly Func<IReadOnlyList<int>> getSelectedIds;
        private readonly Func<int> getActiveId;
        private readonly Action onExternalSelectionChanged;

        private Action unsubscribe;
        private bool locked;
        private bool initialized;

        public HierarchySelectionSync(
            Func<IReadOnlyList<int>> getSelectedIds,
            Func<int> getActiveId,
            Action onExternalSelectionChanged)
        {
            this.getSelectedIds = getSelectedIds ?? throw new ArgumentNullException(nameof(getSelectedIds));
            this.getActiveId = getActiveId ?? throw new ArgumentNullException(nameof(getActiveId));
            this.onExternalSelectionChanged = onExternalSelectionChanged
                ?? throw new ArgumentNullException(nameof(onExternalSelectionChanged));
        }

        /// <summary>
        /// When true (lock toggle in the title-bar) the window stops reacting to
        /// external selection changes. Outbound pushes still go through.
        /// </summary>
        public bool Locked
        {
            get => this.locked;
            set => this.locked = value;
        }

        /// <summary>Subscribes to <see cref="UnityEditor.Selection.selectionChanged"/>.</summary>
        public void Initialize()
        {
            if (this.initialized)
            {
                return;
            }
            this.unsubscribe = SelectionSync.SubscribeWithGuard(this.HandleExternalSelectionChanged);
            this.initialized = true;
        }

        /// <summary>Symmetric counterpart of <see cref="Initialize"/>.</summary>
        public void Dispose()
        {
            this.unsubscribe?.Invoke();
            this.unsubscribe = null;
            this.initialized = false;
        }

        /// <summary>
        /// Pushes the current TreeView selection through to Unity's editor
        /// selection. Reentrancy is guarded by <see cref="SelectionSync"/>.
        /// </summary>
        public void PushFromTreeView()
        {
            var ids = this.getSelectedIds.Invoke();
            var active = this.getActiveId.Invoke();
            var array = ids != null ? CopyToArray(ids) : Array.Empty<int>();
            SelectionSync.PushSelection(array, active);
        }

        /// <summary>Pushes an explicit selection / active id pair.</summary>
        public void Push(IReadOnlyList<int> ids, int activeId)
        {
            SelectionSync.PushSelection(ids == null ? Array.Empty<int>() : CopyToArray(ids), activeId);
        }

        private void HandleExternalSelectionChanged()
        {
            if (this.locked)
            {
                return;
            }
            this.onExternalSelectionChanged.Invoke();
        }

        private static int[] CopyToArray(IReadOnlyList<int> source)
        {
            var array = new int[source.Count];
            for (var i = 0; i < source.Count; i++)
            {
                array[i] = source[i];
            }
            return array;
        }
    }
}
