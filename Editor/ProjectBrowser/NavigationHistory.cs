using System.Collections.Generic;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class NavigationHistory
    {
        private const int MaxStackSize = 32;

        private readonly List<string> backStack = new();
        private readonly List<string> forwardStack = new();
        private string current = string.Empty;

        internal bool CanBack => this.backStack.Count > 0;
        internal bool CanForward => this.forwardStack.Count > 0;
        internal string Current => this.current;

        internal void Initialize(string initialFolderGuid)
        {
            this.backStack.Clear();
            this.forwardStack.Clear();
            this.current = initialFolderGuid ?? string.Empty;
        }

        internal void Push(string folderGuid)
        {
            var next = folderGuid ?? string.Empty;
            if (next == this.current)
            {
                return;
            }

            if (!string.IsNullOrEmpty(this.current) || this.backStack.Count > 0)
            {
                this.backStack.Add(this.current);
                this.TrimStack(this.backStack);
            }

            this.forwardStack.Clear();
            this.current = next;
        }

        internal string Back()
        {
            if (this.backStack.Count == 0)
            {
                return this.current;
            }

            var lastIndex = this.backStack.Count - 1;
            var previous = this.backStack[lastIndex];
            this.backStack.RemoveAt(lastIndex);

            this.forwardStack.Add(this.current);
            this.TrimStack(this.forwardStack);

            this.current = previous;
            return this.current;
        }

        internal string Forward()
        {
            if (this.forwardStack.Count == 0)
            {
                return this.current;
            }

            var lastIndex = this.forwardStack.Count - 1;
            var next = this.forwardStack[lastIndex];
            this.forwardStack.RemoveAt(lastIndex);

            this.backStack.Add(this.current);
            this.TrimStack(this.backStack);

            this.current = next;
            return this.current;
        }

        internal void RestoreFrom(ViewState state)
        {
            if (state == null)
            {
                return;
            }

            this.current = state.CurrentFolderGuid ?? string.Empty;

            this.backStack.Clear();
            this.backStack.AddRange(state.BackHistoryGuids);
            this.TrimStack(this.backStack);

            this.forwardStack.Clear();
            this.forwardStack.AddRange(state.ForwardHistoryGuids);
            this.TrimStack(this.forwardStack);
        }

        internal void SaveTo(ViewState state)
        {
            if (state == null)
            {
                return;
            }

            state.CurrentFolderGuid = this.current;

            state.BackHistoryGuids.Clear();
            state.BackHistoryGuids.AddRange(this.backStack);

            state.ForwardHistoryGuids.Clear();
            state.ForwardHistoryGuids.AddRange(this.forwardStack);
        }

        private void TrimStack(List<string> stack)
        {
            while (stack.Count > MaxStackSize)
            {
                stack.RemoveAt(0);
            }
        }
    }
}
