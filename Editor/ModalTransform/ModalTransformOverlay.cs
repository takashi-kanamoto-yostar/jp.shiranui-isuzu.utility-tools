using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine.UIElements;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// A Scene View overlay for flipping the modal mode without leaving the viewport.
    /// Hidden by default; enable it from the Scene View's Overlays menu.
    /// </summary>
    [Overlay(typeof(SceneView), OverlayId, "Modal Transform", defaultDisplay = false)]
    internal sealed class ModalTransformOverlay : Overlay
    {
        private const string OverlayId = "isuzu-modal-transform";

        private Toggle modeToggle;

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement();

            this.modeToggle = new Toggle("Blender Mode")
            {
                value = ModalTransformSettings.Instance.Enabled,
                tooltip = "G / R / S を Scene View で移動・回転・スケールに割り当てます。"
                    + "オフにすると Unity 標準の W / E / R によるツール切替に戻ります。",
            };
            this.modeToggle.RegisterValueChangedCallback(this.OnToggleChanged);
            root.Add(this.modeToggle);

            var hint = new Label("X / Y / Z 軸固定    Shift+X 平面    数値入力    Enter 確定    Esc 取消")
            {
                style = { opacity = 0.7f, marginTop = 4f, whiteSpace = WhiteSpace.Normal, maxWidth = 260f },
            };
            root.Add(hint);

            return root;
        }

        public override void OnCreated()
        {
            ModalTransformSettings.OnSettingsChanged += this.SyncFromSettings;
        }

        public override void OnWillBeDestroyed()
        {
            ModalTransformSettings.OnSettingsChanged -= this.SyncFromSettings;
        }

        private void OnToggleChanged(ChangeEvent<bool> evt)
        {
            ModalTransformSettings.Instance.SetEnabled(evt.newValue);
        }

        private void SyncFromSettings()
        {
            if (this.modeToggle == null)
            {
                return;
            }

            // 設定側やメニューから切り替わった場合に、通知を再帰させずに表示だけ合わせる。
            this.modeToggle.SetValueWithoutNotify(ModalTransformSettings.Instance.Enabled);
        }
    }
}
