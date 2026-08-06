using UnityEditor.ShortcutManagement;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// The context the modal shortcuts declare, so the Shortcuts window lists them under
    /// <c>IsuzuTools/ModalTransform</c> and lets them be rebound.
    /// <para>
    /// It is deliberately never registered with <see cref="ShortcutManager"/>, so it never reports
    /// itself as active and the shortcut manager never fires these entries. Firing them from there
    /// would be unreliable: a modal key can share its binding with another non-global entry — S is
    /// also <c>Overlays/Show Tool Settings</c> — and two live candidates make the shortcut manager
    /// raise a conflict prompt rather than run either one. Instead
    /// <see cref="ModalTransformDriver"/> reads the binding recorded here and acts on the key from
    /// the Scene View's own IMGUI pass, which Unity runs before the shortcut manager sees the event.
    /// </para>
    /// </summary>
    internal sealed class ModalTransformShortcutContext : IShortcutContext
    {
        /// <summary>Always false: this context exists to name the bindings, not to dispatch them.</summary>
        public bool active => false;
    }
}
