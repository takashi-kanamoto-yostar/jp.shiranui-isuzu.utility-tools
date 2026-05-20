namespace IsuzuUtilityTools.Shared.Rename
{
    /// <summary>
    /// Callback contract that bridges <see cref="IsuzuRenameOverlay{T}"/> with the
    /// underlying object identified by <typeparamref name="T"/>
    /// (e.g. <c>int</c> instanceID for GameObjects, <c>string</c> GUID for assets).
    /// </summary>
    public interface IRenameTarget<T>
    {
        /// <summary>True when <paramref name="id"/> can currently be renamed.</summary>
        bool CanRename(T id);

        /// <summary>Returns the current display name for <paramref name="id"/>.</summary>
        string GetCurrentName(T id);

        /// <summary>
        /// Invoked when the overlay finishes. <paramref name="accepted"/> is true for
        /// Enter / focus-lost commit, false for Esc / cancel.
        /// </summary>
        /// <returns>True when the rename was actually applied.</returns>
        bool RenameEnded(T id, string newName, bool accepted);
    }
}
