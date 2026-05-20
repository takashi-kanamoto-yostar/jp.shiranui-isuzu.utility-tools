using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Color and GUIStyle constants derived from the UE5 Outliner reference design.
    /// Lazily-initialised GUIStyles avoid touching <c>EditorStyles</c> before domain reload.
    /// </summary>
    internal static class OriginalHierarchyStyles
    {
        internal const string UssPath = "Packages/jp.shiranui-isuzu.utility-tools/Editor/OriginalHierarchy/OriginalHierarchyUSS.uss";

        // ------- Color palette (UE5 Outliner reference) -------
        internal static readonly Color BackgroundDark = HexColor("#1a1a1a");
        internal static readonly Color BackgroundToolbar = HexColor("#252525");
        internal static readonly Color BackgroundHeader = HexColor("#222222");
        internal static readonly Color BackgroundTabBar = HexColor("#2d2d2d");
        internal static readonly Color BackgroundTab = HexColor("#1e1e1e");
        internal static readonly Color Foreground = HexColor("#cccccc");
        internal static readonly Color ForegroundActive = HexColor("#eeeeee");
        internal static readonly Color ForegroundDim = HexColor("#999999");
        internal static readonly Color ForegroundMuted = HexColor("#888888");
        internal static readonly Color ForegroundIcon = HexColor("#555555");
        internal static readonly Color ForegroundIconHover = HexColor("#aaaaaa");
        internal static readonly Color Selection = HexColor("#1e4a6e");
        internal static readonly Color SelectionBorder = HexColor("#5a9fd4");
        internal static readonly Color Hover = HexColor("#2a2a2a");
        internal static readonly Color BorderStrong = HexColor("#111111");
        internal static readonly Color BorderWeak = HexColor("#333333");
        internal static readonly Color BorderInput = HexColor("#3a3a3a");
        internal static readonly Color LinkText = HexColor("#5a9fd4");

        // ------- Icon accents (component-based coloring) -------
        internal static readonly Color AccentScene = HexColor("#e8a030");
        internal static readonly Color AccentLight = HexColor("#e8c050");
        internal static readonly Color AccentMesh = HexColor("#6aaedc");
        internal static readonly Color AccentVolume = HexColor("#8aaac8");
        internal static readonly Color AccentCamera = HexColor("#c08aef");
        internal static readonly Color AccentAudio = HexColor("#d27aa5");
        internal static readonly Color AccentParticle = HexColor("#f0a060");
        internal static readonly Color AccentCanvas = HexColor("#5fc28a");
        internal static readonly Color AccentTimeline = HexColor("#e26a8a");
        internal static readonly Color AccentFolder = HexColor("#e8c050");
        internal static readonly Color AccentDefault = HexColor("#888888");

        // ------- Layout constants -------
        internal const float RowHeight = 22f;
        internal const float ColumnHeaderHeight = 24f;
        internal const float EyeColumnWidth = 28f;
        internal const float TypeColumnWidth = 160f;
        internal const float IndentWidth = 12f;
        internal const float IndentBase = 4f;
        internal const float ChevronWidth = 14f;
        internal const float IconWidth = 16f;
        internal const float IconPadding = 3f;
        internal const float TabBarHeight = 26f;
        internal const float ToolbarHeight = 30f;

        // ------- GUIStyle (Lazy) -------
        private static GUIStyle rowLabel;
        private static GUIStyle rowLabelSelected;
        private static GUIStyle rowLabelDim;
        private static GUIStyle typeLabel;
        private static GUIStyle typeLabelLink;
        private static GUIStyle columnHeaderLabel;
        private static GUIStyle toolbarSearchField;
        private static GUIStyle toolbarIconButton;

        // Note: every selectable Style state (normal / hover / focused /
        // active and their on* counterparts) is overridden here. Without this
        // GUIStyle.Draw falls back to EditorStyles.label.onNormal which is
        // tinted by Unity's built-in selection accent (blue on the dark
        // skin), turning selected labels blue even though we already paint
        // the row background ourselves.
        internal static GUIStyle RowLabel => rowLabel ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(2, 2, 0, 0),
            fontSize = 11,
            normal = { textColor = Foreground },
            hover = { textColor = ForegroundActive },
            active = { textColor = Foreground },
            focused = { textColor = Foreground },
            onNormal = { textColor = Foreground },
            onHover = { textColor = ForegroundActive },
            onActive = { textColor = Foreground },
            onFocused = { textColor = Foreground },
        };

        internal static GUIStyle RowLabelSelected => rowLabelSelected ??= new GUIStyle(RowLabel)
        {
            normal = { textColor = ForegroundActive },
            hover = { textColor = ForegroundActive },
            active = { textColor = ForegroundActive },
            focused = { textColor = ForegroundActive },
            onNormal = { textColor = ForegroundActive },
            onHover = { textColor = ForegroundActive },
            onActive = { textColor = ForegroundActive },
            onFocused = { textColor = ForegroundActive },
        };

        // Unity Hierarchy uses the built-in "PR DisabledLabel" GUIStyle to render
        // inactive GameObject rows (see GameObjectTreeViewGUI.cs:32). We mirror
        // that by overlaying its tint on top of RowLabel so the same metrics
        // apply but the text fades to ~50 % alpha just like the standard window.
        private static GUIStyle prDisabledLabel;
        internal static GUIStyle PRDisabledLabel => prDisabledLabel ??= new GUIStyle("PR DisabledLabel");

        // Disabled / inactive label tint — Unity's "PR DisabledLabel" comes out
        // around #888 (≈ 55 % luminance) on the dark skin. We push slightly
        // dimmer (≈ #6e6e6e at alpha 1.0) so the inactive contrast is obvious
        // against the BackgroundDark row even when the underlying GUI.color is
        // already faded by the icon pass.
        internal static readonly Color ForegroundDisabled = HexColor("#6e6e6e");

        internal static GUIStyle RowLabelDim => rowLabelDim ??= new GUIStyle(RowLabel)
        {
            normal = { textColor = ForegroundDisabled },
            hover = { textColor = ForegroundDisabled },
            active = { textColor = ForegroundDisabled },
            focused = { textColor = ForegroundDisabled },
            onNormal = { textColor = ForegroundDisabled },
            onHover = { textColor = ForegroundDisabled },
            onActive = { textColor = ForegroundDisabled },
            onFocused = { textColor = ForegroundDisabled },
        };

        internal static GUIStyle TypeLabel => typeLabel ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(8, 8, 0, 0),
            fontSize = 11,
            normal = { textColor = ForegroundDim },
            clipping = TextClipping.Clip,
        };

        internal static GUIStyle TypeLabelLink => typeLabelLink ??= new GUIStyle(TypeLabel)
        {
            normal = { textColor = LinkText },
            hover = { textColor = LinkText },
        };

        internal static GUIStyle ColumnHeaderLabel => columnHeaderLabel ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(4, 4, 0, 0),
            fontSize = 11,
            normal = { textColor = ForegroundDim },
        };

        internal static GUIStyle ToolbarSearchField => toolbarSearchField ??= new GUIStyle(EditorStyles.toolbarSearchField);

        internal static GUIStyle ToolbarIconButton => toolbarIconButton ??= new GUIStyle(EditorStyles.toolbarButton)
        {
            padding = new RectOffset(2, 2, 2, 2),
            margin = new RectOffset(0, 0, 0, 0),
            fixedHeight = 22f,
        };

        // Unity's built-in drop-between line style. Same name as
        // TreeViewGUI.Styles.insertion (Editor/Mono/GUI/TreeView/TreeViewGUI.cs:60).
        private static GUIStyle insertionMarker;
        internal static GUIStyle InsertionMarker => insertionMarker ??= new GUIStyle("TV Insertion");

        private static GUIStyle inlineRenameField;
        // TextField style sized to fit a 22 px row exactly: no extra vertical
        // padding so the editor caret stays vertically centred and the box does
        // not protrude above the label row.
        internal static GUIStyle InlineRenameField => inlineRenameField ??= new GUIStyle(EditorStyles.textField)
        {
            alignment = TextAnchor.MiddleLeft,
            padding = new RectOffset(2, 2, 0, 0),
            margin = new RectOffset(0, 0, 0, 0),
            border = new RectOffset(2, 2, 2, 2),
            fontSize = 11,
            fixedHeight = 18f,
        };

        /// <summary>Resolves a UE5 accent color for the primary component on <paramref name="go"/>.</summary>
        internal static Color GetAccentForGameObject(GameObject go)
        {
            if (go == null)
            {
                return AccentDefault;
            }
            if (HierarchyHeaderUtility.IsHeaderName(go.name))
            {
                return AccentFolder;
            }
            // Prefab Instance Root: classify under the Prefab accent regardless
            // of which component the root happens to host (eg. Animator-rooted
            // Prefabs should still read as Prefabs, not as Animators).
            if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
            {
                return AccentMesh;
            }

            if (go.TryGetComponent<Light>(out _)) return AccentLight;
            if (go.TryGetComponent<Camera>(out _)) return AccentCamera;
            if (go.TryGetComponent<AudioSource>(out _)) return AccentAudio;
            if (HasComponentByName(go, "PlayableDirector")) return AccentTimeline;
            if (HasComponentByName(go, "VisualEffect")) return AccentParticle;
            if (HasComponentByName(go, "Volume")) return AccentVolume;
            if (HasComponentByName(go, "CinemachineCamera")
                || HasComponentByName(go, "CinemachineVirtualCamera")
                || HasComponentByName(go, "CinemachineBrain")) return AccentCamera;
            if (go.TryGetComponent<MeshRenderer>(out _)) return AccentMesh;
            if (go.TryGetComponent<SkinnedMeshRenderer>(out _)) return AccentMesh;
            if (go.TryGetComponent<ParticleSystem>(out _)) return AccentParticle;
            if (go.TryGetComponent<Canvas>(out _)) return AccentCanvas;
            if (go.TryGetComponent<Animator>(out _)) return AccentTimeline;
            if (HasComponentByName(go, "VideoPlayer")) return AccentParticle;
            if (HasComponentByName(go, "NavMeshAgent")
                || HasComponentByName(go, "NavMeshObstacle")) return AccentVolume;
            if (HasComponentByName(go, "TerrainCollider")
                || HasComponentByName(go, "Terrain")) return AccentMesh;
            if (go.TryGetComponent<Collider>(out _)) return AccentVolume;
            if (HasComponentByName(go, "Rigidbody")
                || HasComponentByName(go, "Rigidbody2D")) return AccentVolume;
            return AccentDefault;
        }

        /// <summary>Resolves a short type label describing the primary component on <paramref name="go"/>.</summary>
        internal static string GetTypeLabel(GameObject go)
        {
            if (go == null)
            {
                return string.Empty;
            }
            if (HierarchyHeaderUtility.IsHeaderName(go.name))
            {
                return "Folder";
            }
            // Match the icon: outermost Prefab Instance roots report as
            // "Prefab" / "Model" / "Variant" so the Type column is consistent
            // with the row icon (which uses PrefabUtility.GetIconForGameObject).
            if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
            {
                if (PrefabUtility.IsPartOfVariantPrefab(go)) return "Prefab Variant";
                if (PrefabUtility.IsPartOfModelPrefab(go)) return "Model";
                return "Prefab";
            }

            // Specific types first (Cinemachine/Timeline/etc.) so they win over the
            // more generic component checks (e.g. Animator on a Timeline rig).
            if (HasComponentByName(go, "PlayableDirector")) return "Timeline";
            if (HasComponentByName(go, "CinemachineBrain")) return "CinemachineBrain";
            if (HasComponentByName(go, "CinemachineCamera")) return "CinemachineCamera";
            if (HasComponentByName(go, "CinemachineVirtualCamera")) return "CinemachineCamera";
            if (HasComponentByName(go, "CinemachineFreeLook")) return "CinemachineFreeLook";
            if (HasComponentByName(go, "VisualEffect")) return "VFX";
            if (HasComponentByName(go, "Volume")) return "Volume";
            if (HasComponentByName(go, "ReflectionProbe")) return "ReflectionProbe";
            if (HasComponentByName(go, "LightProbeGroup")) return "LightProbeGroup";
            if (HasComponentByName(go, "VideoPlayer")) return "VideoPlayer";
            if (HasComponentByName(go, "NavMeshAgent")) return "NavMeshAgent";
            if (HasComponentByName(go, "NavMeshObstacle")) return "NavMeshObstacle";
            if (HasComponentByName(go, "Terrain")) return "Terrain";
            if (HasComponentByName(go, "Tree")) return "Tree";
            if (HasComponentByName(go, "WindZone")) return "WindZone";
            if (HasComponentByName(go, "TextMeshPro")
                || HasComponentByName(go, "TextMeshProUGUI")) return "Text (TMP)";

            // Common Unity components — report the actual C# class name.
            if (go.TryGetComponent<Light>(out _)) return "Light";
            if (go.TryGetComponent<Camera>(out _)) return "Camera";
            if (go.TryGetComponent<AudioSource>(out _)) return "AudioSource";
            if (HasComponentByName(go, "AudioListener")) return "AudioListener";
            if (go.TryGetComponent<ParticleSystem>(out _)) return "ParticleSystem";
            if (go.TryGetComponent<SkinnedMeshRenderer>(out _)) return "SkinnedMeshRenderer";
            if (go.TryGetComponent<MeshRenderer>(out _)) return "MeshRenderer";
            if (go.TryGetComponent<MeshFilter>(out _)) return "MeshFilter";
            if (go.TryGetComponent<Animator>(out _)) return "Animator";
            if (HasComponentByName(go, "Animation")) return "Animation";

            // Physics
            if (HasComponentByName(go, "Rigidbody")) return "Rigidbody";
            if (HasComponentByName(go, "Rigidbody2D")) return "Rigidbody2D";

            // UI / Canvas
            if (go.TryGetComponent<Canvas>(out _)) return "Canvas";
            if (HasComponentByName(go, "Button")) return "Button";
            if (HasComponentByName(go, "Toggle")) return "Toggle";
            if (HasComponentByName(go, "Slider")) return "Slider";
            if (HasComponentByName(go, "ScrollRect")) return "ScrollRect";
            if (HasComponentByName(go, "Image")) return "Image";
            if (HasComponentByName(go, "RawImage")) return "RawImage";
            if (HasComponentByName(go, "Text")) return "Text";

            // Colliders — surface the concrete subclass when possible so users
            // see "BoxCollider" instead of the abstract "Collider".
            if (go.TryGetComponent<Collider>(out var collider)) return collider.GetType().Name;
            if (HasComponentByName(go, "Collider2D")) return "Collider2D";

            if (go.TryGetComponent<RectTransform>(out _)) return "RectTransform";
            return "GameObject";
        }

        // Reflection cache for PrefabUtility.GetIconForGameObject — the same
        // entry point Unity's built-in SceneHierarchy uses (see
        // GameObjectTreeViewGUI.cs:573). It returns the correct prefab /
        // model / variant icon for Prefab Instance roots and falls through to
        // the regular GameObject icon for nested children.
        private static System.Reflection.MethodInfo prefabGetIconMethod;
        private static bool prefabGetIconInitialized;

        private static Texture2D ResolvePrefabRootIcon(GameObject go)
        {
            if (go == null)
            {
                return null;
            }
            if (!prefabGetIconInitialized)
            {
                prefabGetIconInitialized = true;
                try
                {
                    prefabGetIconMethod = typeof(PrefabUtility).GetMethod(
                        "GetIconForGameObject",
                        System.Reflection.BindingFlags.Static
                        | System.Reflection.BindingFlags.NonPublic);
                }
                catch
                {
                    prefabGetIconMethod = null;
                }
            }
            if (prefabGetIconMethod != null)
            {
                try
                {
                    return prefabGetIconMethod.Invoke(null, new object[] { go }) as Texture2D;
                }
                catch
                {
                    // fall through
                }
            }
            return EditorGUIUtility.ObjectContent(go, typeof(GameObject)).image as Texture2D;
        }

        /// <summary>
        /// Resolves the best icon to draw for <paramref name="go"/>. Mirrors how
        /// Unity's own Hierarchy decides on an icon: walk the components in
        /// priority order and use <see cref="EditorGUIUtility.ObjectContent"/>
        /// to fetch the component-specific icon (Light / Camera / AudioSource
        /// / MeshFilter / ...). Prefab Instance roots short-circuit to the
        /// Prefab / Model / Variant icon (matching Unity's standard window)
        /// so a Prefab whose root carries an Animator is still drawn as a
        /// Prefab — not an Animator.
        /// </summary>
        internal static Texture2D GetIconForGameObject(GameObject go)
        {
            if (go == null)
            {
                return null;
            }
            if (HierarchyHeaderUtility.IsHeaderName(go.name))
            {
                // Folder naming convention overrides component-based icons.
                return EditorGUIUtility.IconContent("Folder Icon").image as Texture2D;
            }

            // Prefab Instance Root → Prefab / Model / Variant icon, identical
            // to how Unity's SceneHierarchy resolves the row icon.
            if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
            {
                var prefabIcon = ResolvePrefabRootIcon(go);
                if (prefabIcon != null)
                {
                    return prefabIcon;
                }
            }

            // Honor any explicitly-assigned Inspector icon — but only when the
            // GameObject is NOT inside a prefab instance. EditorGUIUtility
            // .GetIconForObject can otherwise propagate the parent Prefab icon
            // to nested children, making every child of a Prefab look like a
            // tiny prefab cube. Children should fall through to component-based
            // icon resolution instead.
            if (!PrefabUtility.IsPartOfAnyPrefab(go))
            {
                var explicitIcon = EditorGUIUtility.GetIconForObject(go);
                if (explicitIcon != null)
                {
                    return explicitIcon;
                }
            }

            // Walk known component types in the same order GetTypeLabel uses so
            // both the type label and the icon stay in sync.
            if (TryGetComponentIcon(go, "PlayableDirector", out var tex)) return tex;
            if (TryGetComponentIcon(go, "CinemachineBrain", out tex)) return tex;
            if (TryGetComponentIcon(go, "CinemachineCamera", out tex)) return tex;
            if (TryGetComponentIcon(go, "CinemachineVirtualCamera", out tex)) return tex;
            if (TryGetComponentIcon(go, "CinemachineFreeLook", out tex)) return tex;
            if (TryGetComponentIcon(go, "VisualEffect", out tex)) return tex;
            if (TryGetComponentIcon(go, "Volume", out tex)) return tex;
            if (TryGetComponentIcon(go, "ReflectionProbe", out tex)) return tex;
            if (TryGetComponentIcon(go, "LightProbeGroup", out tex)) return tex;
            if (TryGetComponentIcon(go, "VideoPlayer", out tex)) return tex;
            if (TryGetComponentIcon(go, "Terrain", out tex)) return tex;
            if (TryGetComponentIcon(go, "Tree", out tex)) return tex;
            if (TryGetComponentIcon(go, "WindZone", out tex)) return tex;
            if (TryGetComponentIcon(go, "TextMeshPro", out tex)) return tex;
            if (TryGetComponentIcon(go, "TextMeshProUGUI", out tex)) return tex;

            if (go.TryGetComponent<Light>(out var light)) return ComponentIcon(light);
            if (go.TryGetComponent<Camera>(out var camera)) return ComponentIcon(camera);
            if (go.TryGetComponent<AudioSource>(out var audio)) return ComponentIcon(audio);
            if (TryGetComponentIcon(go, "AudioListener", out tex)) return tex;
            if (go.TryGetComponent<ParticleSystem>(out var ps)) return ComponentIcon(ps);
            if (go.TryGetComponent<SkinnedMeshRenderer>(out var smr)) return ComponentIcon(smr);
            if (go.TryGetComponent<MeshFilter>(out var mf)) return ComponentIcon(mf);
            if (go.TryGetComponent<MeshRenderer>(out var mr)) return ComponentIcon(mr);
            if (go.TryGetComponent<Animator>(out var animator)) return ComponentIcon(animator);
            if (TryGetComponentIcon(go, "Animation", out tex)) return tex;

            if (TryGetComponentIcon(go, "Rigidbody", out tex)) return tex;
            if (TryGetComponentIcon(go, "Rigidbody2D", out tex)) return tex;

            if (go.TryGetComponent<Canvas>(out var canvas)) return ComponentIcon(canvas);
            if (TryGetComponentIcon(go, "Button", out tex)) return tex;
            if (TryGetComponentIcon(go, "Toggle", out tex)) return tex;
            if (TryGetComponentIcon(go, "Slider", out tex)) return tex;
            if (TryGetComponentIcon(go, "ScrollRect", out tex)) return tex;
            if (TryGetComponentIcon(go, "Image", out tex)) return tex;
            if (TryGetComponentIcon(go, "RawImage", out tex)) return tex;
            if (TryGetComponentIcon(go, "Text", out tex)) return tex;

            if (go.TryGetComponent<Collider>(out var col)) return ComponentIcon(col);

            // Generic GameObject icon as the final fallback.
            // We explicitly use the built-in "GameObject Icon" rather than
            // EditorGUIUtility.ObjectContent(go, typeof(GameObject)) because
            // the latter resolves to the Prefab icon for any GameObject that
            // lives inside a Prefab Instance — which would label every child
            // bone / empty as a "prefab cube". The named icon stays the same
            // grey box regardless of prefab membership.
            var fallback = EditorGUIUtility.IconContent("GameObject Icon").image as Texture2D;
            if (fallback != null)
            {
                return fallback;
            }
            // Older Unity skins (pre-2020) used "d_GameObject Icon" instead.
            fallback = EditorGUIUtility.IconContent("d_GameObject Icon").image as Texture2D;
            return fallback;
        }

        private static Texture2D ComponentIcon(Component component)
        {
            if (component == null)
            {
                return null;
            }
            return EditorGUIUtility.ObjectContent(component, component.GetType()).image as Texture2D;
        }

        private static bool TryGetComponentIcon(GameObject go, string typeName, out Texture2D icon)
        {
            icon = null;
            if (go == null || string.IsNullOrEmpty(typeName))
            {
                return false;
            }
            var components = go.GetComponents<Component>();
            for (var i = 0; i < components.Length; i++)
            {
                var c = components[i];
                if (c == null)
                {
                    continue;
                }
                if (c.GetType().Name == typeName)
                {
                    icon = ComponentIcon(c);
                    return icon != null;
                }
            }
            return false;
        }

        // Resolves whether the GameObject hosts a component whose type name matches
        // <paramref name="typeName"/> without requiring a hard reference to its
        // assembly (e.g. Cinemachine / VFX Graph live in optional packages).
        private static bool HasComponentByName(GameObject go, string typeName)
        {
            if (go == null || string.IsNullOrEmpty(typeName))
            {
                return false;
            }
            var components = go.GetComponents<Component>();
            for (var i = 0; i < components.Length; i++)
            {
                var c = components[i];
                if (c == null)
                {
                    continue;
                }
                if (c.GetType().Name == typeName)
                {
                    return true;
                }
            }
            return false;
        }

        private static Color HexColor(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out var color) ? color : Color.magenta;
        }
    }
}
