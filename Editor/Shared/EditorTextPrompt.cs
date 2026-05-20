using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

namespace IsuzuUtilityTools.EditorShared
{
    internal sealed class EditorTextPrompt : EditorWindow
    {
        private string message = string.Empty;
        private string inputText = string.Empty;
        private string result;
        private bool committed;

        internal static string Show(string title, string message, string defaultValue)
        {
            var window = CreateInstance<EditorTextPrompt>();
            window.titleContent = new GUIContent(title);
            window.message = message ?? string.Empty;
            window.inputText = defaultValue ?? string.Empty;
            window.position = new Rect(Screen.width / 2f, Screen.height / 2f, 320f, 110f);
            window.minSize = new Vector2(320f, 110f);
            window.maxSize = new Vector2(320f, 110f);
            window.ShowModalUtility();

            return window.committed ? window.result : null;
        }

        private void CreateGUI()
        {
            var root = this.rootVisualElement;
            root.style.paddingLeft = 8f;
            root.style.paddingRight = 8f;
            root.style.paddingTop = 8f;
            root.style.paddingBottom = 8f;

            var label = new Label(this.message);
            label.style.marginBottom = 4f;
            root.Add(label);

            var field = new TextField { value = this.inputText };
            field.RegisterValueChangedCallback(e => this.inputText = e.newValue);
            field.RegisterCallback<KeyDownEvent>(this.HandleFieldKeyDown);
            root.Add(field);

            root.schedule.Execute(() =>
            {
                field.Focus();
                field.SelectAll();
            }).StartingIn(0);

            var buttonRow = new VisualElement();
            buttonRow.style.flexDirection = FlexDirection.Row;
            buttonRow.style.justifyContent = Justify.FlexEnd;
            buttonRow.style.marginTop = 8f;

            var cancel = new Button(this.Cancel) { text = "Cancel" };
            cancel.style.width = 80f;
            cancel.style.marginRight = 4f;
            buttonRow.Add(cancel);

            var ok = new Button(this.Commit) { text = "OK" };
            ok.style.width = 80f;
            buttonRow.Add(ok);

            root.Add(buttonRow);
        }

        private void HandleFieldKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                this.Commit();
                EditorCommandRouter.Stop(evt);
            }
            else if (evt.keyCode == KeyCode.Escape)
            {
                this.Cancel();
                EditorCommandRouter.Stop(evt);
            }
        }

        private void Commit()
        {
            this.result = this.inputText;
            this.committed = true;
            this.Close();
        }

        private void Cancel()
        {
            this.result = null;
            this.committed = false;
            this.Close();
        }
    }
}
