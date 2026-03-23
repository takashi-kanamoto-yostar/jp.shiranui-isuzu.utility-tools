using System;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.FolderComment
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(DefaultAsset))]
    internal sealed class FolderCommentInspector : Editor
    {
        private static readonly Color DefaultTitleColor = new(0.4f, 0.8f, 1f);
        private static readonly Color SeparatorColor = new(0.5f, 0.5f, 0.5f, 0.5f);
        private const int CommentTextAreaMinHeight = 100;

        private string currentGuid = string.Empty;
        private FolderCommentData currentData;
        private bool isFolder;

        // 編集モード
        private bool isInEditMode;
        private string tempTitle = string.Empty;
        private string tempComment = string.Empty;
        private Color tempTitleColor = DefaultTitleColor;
        private bool hasUnsavedChanges;

        // スタイルキャッシュ
        private GUIStyle titleStyle;
        private Color cachedTitleColor;
        private GUIStyle commentStyle;
        private GUIStyle italicStyle;

        private void OnEnable()
        {
            if (this.target == null)
            {
                return;
            }

            var path = AssetDatabase.GetAssetPath(this.target);
            this.isFolder = AssetDatabase.IsValidFolder(path);

            if (!this.isFolder)
            {
                return;
            }

            this.currentGuid = AssetDatabase.AssetPathToGUID(path);
            this.RefreshData();
        }

        private void OnDisable()
        {
            if (this.hasUnsavedChanges)
            {
                var save = EditorUtility.DisplayDialog(
                    "未保存の変更",
                    "コメントに未保存の変更があります。保存しますか？",
                    "保存", "破棄"
                );

                if (save)
                {
                    this.SaveChanges();
                }
            }
        }

        public override void OnInspectorGUI()
        {
            // デフォルトのInspectorを描画
            base.OnInspectorGUI();

            if (!this.isFolder)
            {
                return;
            }

            // DefaultAssetのInspectorがGUI.enabledをfalseにするため復元
            GUI.enabled = true;

            EditorGUILayout.Space(10);
            this.DrawSeparator();
            EditorGUILayout.Space(4);

            // ヘッダー
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Folder Comment", this.GetHeaderStyle());
                GUILayout.FlexibleSpace();

                if (this.isInEditMode)
                {
                    if (GUILayout.Button("保存", GUILayout.Width(50)))
                    {
                        this.SaveChanges();
                    }

                    if (GUILayout.Button("キャンセル", GUILayout.Width(70)))
                    {
                        this.CancelChanges();
                    }
                }
                else
                {
                    if (GUILayout.Button("編集", GUILayout.Width(50)))
                    {
                        this.EnterEditMode();
                    }
                }
            }

            EditorGUILayout.Space(4);

            if (this.isInEditMode)
            {
                this.DrawEditModeUI();
            }
            else
            {
                this.DrawViewModeUI();
            }

            // 右クリックメニュー
            var lastRect = GUILayoutUtility.GetLastRect();

            if (Event.current.type == EventType.ContextClick && lastRect.Contains(Event.current.mousePosition))
            {
                this.ShowContextMenu();
                Event.current.Use();
            }
        }

        #region View Mode

        private void DrawViewModeUI()
        {
            if (this.currentData == null)
            {
                EditorGUILayout.LabelField("コメントなし", this.GetItalicStyle());
                return;
            }

            // タイトル
            if (!string.IsNullOrEmpty(this.currentData.Title))
            {
                EditorGUILayout.LabelField(this.currentData.Title, this.GetTitleStyle(this.currentData.TitleColor));
            }

            // コメント
            if (!string.IsNullOrEmpty(this.currentData.Comment))
            {
                EditorGUILayout.Space(2);
                EditorGUILayout.LabelField(this.currentData.Comment, this.GetCommentStyle());
            }

            // タイムスタンプ
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(
                $"更新: {FormatDateTime(this.currentData.ModifiedTime)}",
                FolderCommentStyles.TimeInfoStyle
            );
        }

        #endregion

        #region Edit Mode

        private void DrawEditModeUI()
        {
            EditorGUI.BeginChangeCheck();

            // タイトル
            EditorGUILayout.LabelField("タイトル");
            this.tempTitle = EditorGUILayout.TextField(this.tempTitle);

            EditorGUILayout.Space(4);

            // タイトル色
            this.tempTitleColor = EditorGUILayout.ColorField("タイトル色", this.tempTitleColor);

            EditorGUILayout.Space(4);

            // コメント
            EditorGUILayout.LabelField("コメント");
            this.tempComment = EditorGUILayout.TextArea(
                this.tempComment,
                GUILayout.MinHeight(CommentTextAreaMinHeight)
            );

            if (EditorGUI.EndChangeCheck())
            {
                this.hasUnsavedChanges = true;
            }

            // 削除ボタン
            if (this.currentData != null)
            {
                EditorGUILayout.Space(8);

                var defaultColor = GUI.backgroundColor;
                GUI.backgroundColor = new Color(1f, 0.4f, 0.4f);

                if (GUILayout.Button("コメントを削除"))
                {
                    this.DeleteComment();
                }

                GUI.backgroundColor = defaultColor;
            }
        }

        #endregion

        #region Actions

        private void EnterEditMode()
        {
            this.isInEditMode = true;
            this.tempTitle = this.currentData?.Title ?? string.Empty;
            this.tempComment = this.currentData?.Comment ?? string.Empty;
            this.tempTitleColor = this.currentData?.TitleColor ?? DefaultTitleColor;
            this.hasUnsavedChanges = false;
        }

        private void ExitEditMode()
        {
            this.isInEditMode = false;
            this.hasUnsavedChanges = false;
        }

        private new void SaveChanges()
        {
            if (string.IsNullOrEmpty(this.tempTitle) && string.IsNullOrEmpty(this.tempComment))
            {
                this.DeleteComment();
                return;
            }

            FolderCommentManager.Instance.SetComment(
                this.currentGuid,
                this.tempTitle,
                this.tempComment,
                this.tempTitleColor
            );

            this.RefreshData();
            this.ExitEditMode();
        }

        private void CancelChanges()
        {
            if (this.hasUnsavedChanges)
            {
                var discard = EditorUtility.DisplayDialog(
                    "変更を破棄",
                    "未保存の変更を破棄しますか？",
                    "破棄", "戻る"
                );

                if (!discard)
                {
                    return;
                }
            }

            this.ExitEditMode();
        }

        private void DeleteComment()
        {
            var confirm = EditorUtility.DisplayDialog(
                "コメントの削除",
                "このフォルダのコメントを削除しますか？",
                "削除", "キャンセル"
            );

            if (!confirm)
            {
                return;
            }

            FolderCommentManager.Instance.RemoveComment(this.currentGuid);
            this.RefreshData();
            this.ExitEditMode();
        }

        private void ShowContextMenu()
        {
            var menu = new GenericMenu();

            if (this.isInEditMode)
            {
                menu.AddItem(new GUIContent("保存"), false, this.SaveChanges);
                menu.AddItem(new GUIContent("キャンセル"), false, this.CancelChanges);
            }
            else
            {
                menu.AddItem(new GUIContent("編集"), false, this.EnterEditMode);

                if (this.currentData != null)
                {
                    menu.AddItem(new GUIContent("削除"), false, this.DeleteComment);
                }
            }

            menu.ShowAsContext();
        }

        #endregion

        #region Helpers

        private void RefreshData()
        {
            this.currentData = FolderCommentManager.Instance.GetComment(this.currentGuid);
        }

        private void DrawSeparator()
        {
            var rect = EditorGUILayout.GetControlRect(false, 1);
            EditorGUI.DrawRect(rect, SeparatorColor);
        }

        private GUIStyle GetHeaderStyle()
        {
            return FolderCommentStyles.HeaderLabelStyle;
        }

        private GUIStyle GetTitleStyle(Color color)
        {
            if (this.titleStyle == null || this.cachedTitleColor != color)
            {
                this.titleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 13,
                    normal = { textColor = color },
                    wordWrap = true
                };
                this.cachedTitleColor = color;
            }

            return this.titleStyle;
        }

        private GUIStyle GetCommentStyle()
        {
            if (this.commentStyle == null)
            {
                this.commentStyle = new GUIStyle(EditorStyles.wordWrappedLabel)
                {
                    richText = true
                };
            }

            return this.commentStyle;
        }

        private GUIStyle GetItalicStyle()
        {
            if (this.italicStyle == null)
            {
                this.italicStyle = new GUIStyle(EditorStyles.label)
                {
                    fontStyle = FontStyle.Italic,
                    normal = { textColor = new Color(0.6f, 0.6f, 0.6f) }
                };
            }

            return this.italicStyle;
        }

        private static string FormatDateTime(DateTime dt)
        {
            return dt.ToString("yyyy-MM-dd HH:mm:ss");
        }

        #endregion
    }
}
