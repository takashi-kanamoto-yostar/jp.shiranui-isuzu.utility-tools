using System.Collections.Generic;
using System.Text.RegularExpressions;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ColoredConsole
{
    internal sealed class ColoredConsoleWindow : EditorWindow
    {
        private static readonly Regex TagRegex = new(@"^\[(\w+)\]\s*", RegexOptions.Compiled);

        private readonly List<ColoredConsoleEntry> entries = new();
        private readonly Dictionary<string, int> collapseMap = new();

        private Vector2 scrollPosition;
        private string searchFilter = string.Empty;
        private bool showLog = true;
        private bool showWarning = true;
        private bool showError = true;
        private bool collapse;
        private bool autoScroll = true;
        private int selectedIndex = -1;

        private GUIStyle entryStyle;
        private GUIStyle entryStyleAlt;
        private GUIStyle tagBarStyle;
        private bool stylesInitialized;

        [MenuItem("Window/Isuzu Utility Tools/Colored Console")]
        private static void Open()
        {
            GetWindow<ColoredConsoleWindow>("Colored Console");
        }

        private void OnEnable()
        {
            Application.logMessageReceived += OnLogReceived;
        }

        private void OnDisable()
        {
            Application.logMessageReceived -= OnLogReceived;
        }

        private void OnLogReceived(string message, string stackTrace, LogType type)
        {
            var tag = ExtractTag(message);

            if (collapse)
            {
                var key = $"{type}:{message}";
                if (collapseMap.TryGetValue(key, out var existingIndex))
                {
                    entries[existingIndex] = new ColoredConsoleEntry
                    {
                        Message = entries[existingIndex].Message,
                        StackTrace = stackTrace,
                        Type = type,
                        Tag = tag,
                        Timestamp = EditorApplication.timeSinceStartup,
                        Count = entries[existingIndex].Count + 1
                    };
                    Repaint();
                    return;
                }

                collapseMap[key] = entries.Count;
            }

            var entry = new ColoredConsoleEntry
            {
                Message = message,
                StackTrace = stackTrace,
                Type = type,
                Tag = tag,
                Timestamp = EditorApplication.timeSinceStartup,
                Count = 1
            };

            entries.Add(entry);

            // 上限超過時に古いエントリを削除
            var max = ColoredConsoleSettings.Instance.MaxEntries;
            while (entries.Count > max)
            {
                entries.RemoveAt(0);
                // collapseMapのインデックスがずれるので再構築
                if (collapse) RebuildCollapseMap();
            }

            Repaint();
        }

        private static string ExtractTag(string message)
        {
            var match = TagRegex.Match(message);
            return match.Success ? match.Groups[1].Value : null;
        }

        private void InitStyles()
        {
            if (stylesInitialized) return;

            entryStyle = new GUIStyle(EditorStyles.label)
            {
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(4, 4, 2, 2),
                fontSize = 12
            };

            entryStyleAlt = new GUIStyle(entryStyle);

            tagBarStyle = new GUIStyle
            {
                fixedWidth = 4
            };

            stylesInitialized = true;
        }

        private void OnGUI()
        {
            InitStyles();
            DrawToolbar();
            DrawLogList();
            DrawDetails();
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            if (GUILayout.Button("Clear", EditorStyles.toolbarButton, GUILayout.Width(45)))
            {
                entries.Clear();
                collapseMap.Clear();
                selectedIndex = -1;
            }

            collapse = GUILayout.Toggle(collapse, "Collapse", EditorStyles.toolbarButton, GUILayout.Width(60));

            GUILayout.Space(6);

            autoScroll = GUILayout.Toggle(autoScroll, "Auto Scroll", EditorStyles.toolbarButton, GUILayout.Width(75));

            GUILayout.FlexibleSpace();

            searchFilter = EditorGUILayout.TextField(searchFilter, EditorStyles.toolbarSearchField, GUILayout.MinWidth(100));

            GUILayout.Space(6);

            showLog = GUILayout.Toggle(showLog, "Log", EditorStyles.toolbarButton, GUILayout.Width(35));
            showWarning = GUILayout.Toggle(showWarning, "Warn", EditorStyles.toolbarButton, GUILayout.Width(40));
            showError = GUILayout.Toggle(showError, "Error", EditorStyles.toolbarButton, GUILayout.Width(40));

            EditorGUILayout.EndHorizontal();
        }

        private void DrawLogList()
        {
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));

            var settings = ColoredConsoleSettings.Instance;
            var visibleIndex = 0;

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];

                if (!PassesFilter(entry)) continue;

                var isSelected = selectedIndex == i;
                var isAlt = visibleIndex % 2 == 1;
                var entryRect = EditorGUILayout.BeginHorizontal(GUILayout.Height(22));

                // 背景
                if (isSelected)
                {
                    EditorGUI.DrawRect(entryRect, new Color(0.17f, 0.36f, 0.53f, 1f));
                }
                else if (isAlt)
                {
                    EditorGUI.DrawRect(entryRect, new Color(0.22f, 0.22f, 0.22f, 0.3f));
                }

                // タグ色バー
                var tagColor = settings.GetTagColor(entry.Tag);
                if (entry.Tag != null)
                {
                    var barRect = new Rect(entryRect.x, entryRect.y, 4, entryRect.height);
                    EditorGUI.DrawRect(barRect, tagColor);
                }

                GUILayout.Space(8);

                // アイコン
                var icon = GetLogIcon(entry.Type);
                GUILayout.Label(icon, GUILayout.Width(18), GUILayout.Height(18));

                // メッセージ（1行目のみ）
                var firstLine = GetFirstLine(entry.Message);
                var style = entryStyle;
                if (entry.Tag != null)
                {
                    var hex = ColorUtility.ToHtmlStringRGB(tagColor);
                    firstLine = firstLine.Replace($"[{entry.Tag}]", $"<color=#{hex}>[{entry.Tag}]</color>");
                }

                GUILayout.Label(firstLine, style, GUILayout.Height(18));

                GUILayout.FlexibleSpace();

                // Collapseカウント
                if (collapse && entry.Count > 1)
                {
                    GUILayout.Label($"{entry.Count}", EditorStyles.miniLabel, GUILayout.Width(30));
                }

                EditorGUILayout.EndHorizontal();

                // クリック処理
                if (Event.current.type == EventType.MouseDown && entryRect.Contains(Event.current.mousePosition))
                {
                    if (Event.current.clickCount == 2)
                    {
                        OpenSourceFile(entry.StackTrace);
                    }

                    selectedIndex = i;
                    Event.current.Use();
                    Repaint();
                }

                visibleIndex++;
            }

            // オートスクロール
            if (autoScroll && Event.current.type == EventType.Repaint)
            {
                scrollPosition.y = float.MaxValue;
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawDetails()
        {
            if (selectedIndex < 0 || selectedIndex >= entries.Count) return;

            var entry = entries[selectedIndex];

            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Height(80));
            EditorGUILayout.SelectableLabel(
                $"{entry.Message}\n{entry.StackTrace}",
                EditorStyles.wordWrappedMiniLabel,
                GUILayout.ExpandHeight(true)
            );
            EditorGUILayout.EndVertical();
        }

        private bool PassesFilter(ColoredConsoleEntry entry)
        {
            switch (entry.Type)
            {
                case LogType.Log when !showLog:
                case LogType.Warning when !showWarning:
                case LogType.Error when !showError:
                case LogType.Exception when !showError:
                case LogType.Assert when !showError:
                    return false;
            }

            if (!string.IsNullOrEmpty(searchFilter))
            {
                return entry.Message.Contains(searchFilter, System.StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }

        private static GUIContent GetLogIcon(LogType type)
        {
            return type switch
            {
                LogType.Error or LogType.Exception or LogType.Assert
                    => EditorGUIUtility.IconContent("console.erroricon.sml"),
                LogType.Warning
                    => EditorGUIUtility.IconContent("console.warnicon.sml"),
                _ => EditorGUIUtility.IconContent("console.infoicon.sml")
            };
        }

        private static string GetFirstLine(string message)
        {
            var idx = message.IndexOf('\n');
            return idx >= 0 ? message[..idx] : message;
        }

        private static void OpenSourceFile(string stackTrace)
        {
            if (string.IsNullOrEmpty(stackTrace)) return;

            // スタックトレースからファイル:行番号を抽出
            var match = Regex.Match(stackTrace, @"\(at (.+):(\d+)\)");
            if (!match.Success) return;

            var filePath = match.Groups[1].Value;
            var line = int.Parse(match.Groups[2].Value);

            var asset = AssetDatabase.LoadAssetAtPath<Object>(filePath);
            if (asset != null)
            {
                AssetDatabase.OpenAsset(asset, line);
            }
        }

        private void RebuildCollapseMap()
        {
            collapseMap.Clear();
            for (var i = 0; i < entries.Count; i++)
            {
                var key = $"{entries[i].Type}:{entries[i].Message}";
                collapseMap[key] = i;
            }
        }
    }
}
