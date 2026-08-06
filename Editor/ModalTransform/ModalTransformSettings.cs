using System;
using System.IO;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// Persisted options for the modal transform tool. Stored as JSON under ProjectSettings so
    /// nothing is written into Assets.
    /// </summary>
    [Serializable]
    internal sealed class ModalTransformSettings
    {
        private static ModalTransformSettings instance;
        private static readonly string SettingsPath = Path.Combine("ProjectSettings", "ModalTransformSettings.json");

        internal static event Action OnSettingsChanged;

        internal static ModalTransformSettings Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = Load();
                }

                return instance;
            }
        }

        [SerializeField] private bool enabled = true;
        [SerializeField] private bool useUnitySnapSettings = true;
        [SerializeField] private float fixedMoveSnap = 1f;
        [SerializeField] private float fixedRotateSnap = 5f;
        [SerializeField] private float fixedScaleSnap = 0.1f;
        [SerializeField] private float precisionFactor = 0.1f;
        [SerializeField] private float fineSnapDivisor = 10f;
        [SerializeField] private bool includeNestedSelection;
        [SerializeField] private bool syncInspectorEuler = true;
        [SerializeField] private bool allowNegativeScale;
        [SerializeField] private bool showAxisLine = true;
        [SerializeField] private bool warnInPlayMode = true;

        /// <summary>
        /// Whether G/R/S are claimed from the Scene View. Turning this off restores Unity's own
        /// W/E/R tool switching, because the shortcut context stops reporting itself as active.
        /// </summary>
        internal bool Enabled => this.enabled;

        /// <summary>Use the Grid and Snap window's increments rather than the fixed ones below.</summary>
        internal bool UseUnitySnapSettings => this.useUnitySnapSettings;

        internal float FixedMoveSnap => this.fixedMoveSnap;

        internal float FixedRotateSnap => this.fixedRotateSnap;

        internal float FixedScaleSnap => this.fixedScaleSnap;

        /// <summary>Multiplier applied to mouse motion while Shift is held.</summary>
        internal float PrecisionFactor => this.precisionFactor;

        /// <summary>Divisor applied to the snap increment while Ctrl and Shift are held together.</summary>
        internal float FineSnapDivisor => this.fineSnapDivisor;

        /// <summary>
        /// When true, every selected transform is edited even if its parent is selected too.
        /// The default matches Unity and Blender: only the topmost transforms move.
        /// </summary>
        internal bool IncludeNestedSelection => this.includeNestedSelection;

        /// <summary>Keep the Inspector's euler display continuous across large rotations.</summary>
        internal bool SyncInspectorEuler => this.syncInspectorEuler;

        /// <summary>Allow a negative scale factor, which mirrors the selection.</summary>
        internal bool AllowNegativeScale => this.allowNegativeScale;

        /// <summary>Draw the infinite constraint axis line through the pivot.</summary>
        internal bool ShowAxisLine => this.showAxisLine;

        /// <summary>Warn in the HUD that Play Mode edits are discarded when play stops.</summary>
        internal bool WarnInPlayMode => this.warnInPlayMode;

        /// <summary>Turns the modal mode on or off and persists the change.</summary>
        internal void SetEnabled(bool value)
        {
            if (this.enabled == value)
            {
                return;
            }

            this.enabled = value;
            this.Save();
            NotifySettingsChanged();
        }

        internal void Save()
        {
            try
            {
                var json = JsonUtility.ToJson(this, true);
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[ModalTransform] Failed to save settings: {e.Message}");
            }
        }

        private static ModalTransformSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var settings = new ModalTransformSettings();
                    JsonUtility.FromJsonOverwrite(json, settings);
                    return settings;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[ModalTransform] Failed to load settings: {e.Message}");
            }

            return new ModalTransformSettings();
        }

        private static void NotifySettingsChanged()
        {
            OnSettingsChanged?.Invoke();
            SceneView.RepaintAll();
        }

        [SettingsProvider]
        private static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider("Project/Isuzu Utility Tools/Modal Transform", SettingsScope.Project)
            {
                label = "Modal Transform",
                guiHandler = _ => DrawSettingsGUI(),
                keywords = new[] { "Modal", "Transform", "Blender", "Grab", "Rotate", "Scale", "Shortcut" }
            };
        }

        private static void DrawSettingsGUI()
        {
            var settings = Instance;

            EditorGUI.BeginChangeCheck();

            settings.enabled = EditorGUILayout.Toggle("Blenderモードを有効化", settings.enabled);
            EditorGUILayout.HelpBox(
                "有効の間、Scene View で G / R / S が移動・回転・スケールになります。" +
                "無効にすると Unity 標準の W / E / R によるツール切替に戻ります。",
                MessageType.None);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("スナップ", EditorStyles.boldLabel);

            settings.useUnitySnapSettings =
                EditorGUILayout.Toggle("Unityのスナップ設定を使う", settings.useUnitySnapSettings);

            using (new EditorGUI.DisabledScope(settings.useUnitySnapSettings))
            {
                settings.fixedMoveSnap = EditorGUILayout.FloatField("移動の増分", settings.fixedMoveSnap);
                settings.fixedRotateSnap = EditorGUILayout.FloatField("回転の増分 (度)", settings.fixedRotateSnap);
                settings.fixedScaleSnap = EditorGUILayout.FloatField("スケールの増分", settings.fixedScaleSnap);
            }

            settings.fineSnapDivisor = Mathf.Max(1f,
                EditorGUILayout.FloatField("微細スナップの分割数 (Ctrl+Shift)", settings.fineSnapDivisor));

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("操作", EditorStyles.boldLabel);

            settings.precisionFactor = Mathf.Clamp(
                EditorGUILayout.FloatField("精密モードの倍率 (Shift)", settings.precisionFactor), 0.001f, 1f);
            settings.includeNestedSelection =
                EditorGUILayout.Toggle("子も個別に動かす", settings.includeNestedSelection);
            settings.allowNegativeScale =
                EditorGUILayout.Toggle("負のスケールを許可 (反転)", settings.allowNegativeScale);
            settings.syncInspectorEuler =
                EditorGUILayout.Toggle("Inspectorの角度表示を連続させる", settings.syncInspectorEuler);

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("表示", EditorStyles.boldLabel);

            settings.showAxisLine = EditorGUILayout.Toggle("拘束軸のガイド線を描く", settings.showAxisLine);
            settings.warnInPlayMode = EditorGUILayout.Toggle("Play Mode中に警告を出す", settings.warnInPlayMode);

            if (EditorGUI.EndChangeCheck())
            {
                settings.Save();
                NotifySettingsChanged();
            }

            EditorGUILayout.Space(20);

            if (GUILayout.Button("設定をリセット"))
            {
                instance = new ModalTransformSettings();
                instance.Save();
                NotifySettingsChanged();
            }
        }
    }
}
