using System;
using System.Collections.Generic;
using System.Reflection;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// Builds and shows the IMGUI right-click context menu for the Original
    /// Hierarchy window. Mirrors <c>UnityEditor.SceneHierarchy.CreateGameObjectContextClick</c>
    /// by reusing Unity's own GameObject menu (so third-party packages that
    /// extend <c>GameObject/</c> appear in the right-click menu automatically)
    /// and the <c>SceneHierarchyHooks</c> custom-context-menu extension point.
    /// </summary>
    internal sealed class HierarchyContextMenu
    {
        // Reflection cache for Unity internals (Menu.GetMenuItems / ScriptingMenuItem / SceneHierarchyHooks).
        private static MethodInfo getMenuItemsMethod;
        private static FieldInfo scriptingMenuItemPath;
        private static FieldInfo scriptingMenuItemIsSeparator;
        private static MethodInfo addCustomGameObjectContextMenuItems;

        // Scene management internals (all internal static in Unity 6.x;
        // see SceneManager.bindings.cs:73, EditorSceneManager.bindings.cs:154
        // and .cs:190, EditorApplication.cs:408).
        private static MethodInfo canSetAsActiveSceneMethod;
        private static MethodInfo saveSceneAsMethod;
        private static MethodInfo reloadSceneMethod;
        private static MethodInfo requestRepaintAllViewsMethod;

        // SceneHierarchy.CreateGameObjectContextClick / CreateSceneHeaderContextClick
        // (private/internal instance methods). Re-using them lets us inherit
        // every Unity-shipped menu entry plus any third-party Hierarchy hooks.
        private static MethodInfo createGameObjectContextClickMethod;
        private static MethodInfo createSceneHeaderContextClickMethod;

        private static bool reflectionInitialized;

        private readonly OriginalHierarchyWindow window;

        public HierarchyContextMenu(OriginalHierarchyWindow window)
        {
            this.window = window;
        }

        /// <summary>
        /// Shows the menu at the current mouse position. Pass <c>0</c> as
        /// <paramref name="rowId"/> when the user right-clicked on empty space.
        /// </summary>
        public void Show(int rowId)
        {
            EnsureReflection();

            var sceneRow = default(Scene);
            var isSceneRow = rowId != 0 && TryGetSceneByHandle(rowId, out sceneRow);

            // Fast path — delegate the entire menu construction to Unity's own
            // SceneHierarchy. That way every menu item shipped by Unity (plus
            // any plug-in extensions added through SceneHierarchyHooks) appears
            // automatically without us re-implementing them.
            if (TryShowFromOfficialSceneHierarchy(rowId, isSceneRow, sceneRow))
            {
                return;
            }

            // Fallback: hand-rolled menus. Only used when no SceneHierarchyWindow
            // has been opened in the current Editor session or when the
            // reflection bindings could not be resolved.
            if (isSceneRow)
            {
                this.ShowSceneHeaderMenu(sceneRow);
                return;
            }

            var menu = new GenericMenu();
            var selectedIds = this.window.SelectedInstanceIDs;
            var hasSelection = selectedIds.Count > 0;
            var primary = rowId != 0 ? EditorUtility.InstanceIDToObject(rowId) as GameObject : null;
            var isInnerPrefab = primary != null && HierarchyPrefabGuard.IsInnerPrefabChild(primary);

            // -------- Cut / Copy / Paste / Paste As Child --------
            AddItem(menu, "Cut", hasSelection && !isInnerPrefab,
                () => EditorApplication.ExecuteMenuItem("Edit/Cut"));
            AddItem(menu, "Copy", hasSelection,
                () => EditorApplication.ExecuteMenuItem("Edit/Copy"));
            AddItem(menu, "Paste", true,
                () => EditorApplication.ExecuteMenuItem("Edit/Paste"));
            AddItem(menu, "Paste As Child", hasSelection,
                () => EditorApplication.ExecuteMenuItem("Edit/Paste As Child"));
            menu.AddSeparator(string.Empty);

            // -------- Rename / Duplicate / Delete --------
            AddItem(menu, "Rename", selectedIds.Count == 1 && !isInnerPrefab,
                this.window.BeginRenameActiveItem);
            AddItem(menu, "Duplicate", hasSelection,
                () => EditorApplication.ExecuteMenuItem("Edit/Duplicate"));
            AddItem(menu, "Delete", hasSelection, this.window.DeleteSelection);
            menu.AddSeparator(string.Empty);

            // -------- Selection helpers --------
            AddItem(menu, "Select All", true, this.window.SelectAllVisible);
            AddItem(menu, "Deselect All", hasSelection, this.window.DeselectAll);
            AddItem(menu, "Invert Selection", true, this.window.InvertSelection);
            AddItem(menu, "Select Children", hasSelection, this.window.SelectChildrenOfSelection);
            menu.AddSeparator(string.Empty);

            // -------- Toggle Active --------
            AddItem(menu, "Toggle Active", hasSelection, this.window.ToggleActiveOnSelection);
            menu.AddSeparator(string.Empty);

            // -------- Default parent --------
            AddItem(menu, "Set as Default Parent", primary != null && !isInnerPrefab, () =>
            {
                if (primary != null)
                {
                    EditorUtility.SetDefaultParentObject(primary);
                    SceneView.lastActiveSceneView?.Repaint();
                }
            });
            AddItem(menu, "Clear Default Parent", true, EditorUtility.ClearDefaultParentObject);
            menu.AddSeparator(string.Empty);

            // -------- GameObject create menu (mirrors Unity's GameObject/...) --------
            // SceneHierarchy.cs:884 AddCreateGameObjectItemsToMenu uses
            // Menu.GetMenuItems("GameObject", true, false) to retrieve every
            // registered MenuItem (including ones added by other plugins) and
            // injects them under the create section. We do the same via
            // reflection because the API is internal.
            AppendGameObjectMenu(menu, primary);

            // -------- Third-party Hierarchy extensions --------
            // SceneHierarchy.cs:1429 calls SceneHierarchyHooks.AddCustomGameObjectContextMenuItems.
            // Forward the reflection-bound call so that packages adding hooks
            // see this window's context menu too.
            InvokeHierarchyHooks(menu, primary);

            // -------- Properties --------
            if (hasSelection)
            {
                menu.AddSeparator(string.Empty);
                menu.AddItem(new GUIContent("Properties..."), false,
                    () => EditorApplication.ExecuteMenuItem("Assets/Properties..."));
            }

            menu.ShowAsContext();
        }

        /// <summary>Hint for fallback callers.</summary>
        public IReadOnlyList<int> SelectedIds => this.window.SelectedInstanceIDs;

        private static void EnsureReflection()
        {
            if (reflectionInitialized)
            {
                return;
            }
            reflectionInitialized = true;

            try
            {
                var menuType = typeof(Menu);
                getMenuItemsMethod = menuType.GetMethod("GetMenuItems",
                    BindingFlags.Static | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(string), typeof(bool), typeof(bool) },
                    null);

                var scriptingMenuItemType = typeof(EditorWindow).Assembly
                    .GetType("UnityEditor.ScriptingMenuItem");
                if (scriptingMenuItemType != null)
                {
                    scriptingMenuItemPath = scriptingMenuItemType.GetField("m_Path",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    scriptingMenuItemIsSeparator = scriptingMenuItemType.GetField("m_IsSeparator",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                }

                var hooksType = typeof(EditorWindow).Assembly
                    .GetType("UnityEditor.SceneHierarchyHooks");
                if (hooksType != null)
                {
                    addCustomGameObjectContextMenuItems = hooksType.GetMethod(
                        "AddCustomGameObjectContextMenuItems",
                        BindingFlags.Static | BindingFlags.NonPublic);
                }

                canSetAsActiveSceneMethod = typeof(SceneManager).GetMethod(
                    "CanSetAsActiveScene",
                    BindingFlags.Static | BindingFlags.NonPublic);

                saveSceneAsMethod = typeof(EditorSceneManager).GetMethod(
                    "SaveSceneAs",
                    BindingFlags.Static | BindingFlags.NonPublic);

                reloadSceneMethod = typeof(EditorSceneManager).GetMethod(
                    "ReloadScene",
                    BindingFlags.Static | BindingFlags.NonPublic);

                requestRepaintAllViewsMethod = typeof(EditorApplication).GetMethod(
                    "RequestRepaintAllViews",
                    BindingFlags.Static | BindingFlags.NonPublic);

                var sceneHierarchyType = typeof(EditorWindow).Assembly
                    .GetType("UnityEditor.SceneHierarchy");
                if (sceneHierarchyType != null)
                {
                    createGameObjectContextClickMethod = sceneHierarchyType.GetMethod(
                        "CreateGameObjectContextClick",
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        null,
                        new[] { typeof(GenericMenu), typeof(int) },
                        null);
                    createSceneHeaderContextClickMethod = sceneHierarchyType.GetMethod(
                        "CreateSceneHeaderContextClick",
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        null,
                        new[] { typeof(GenericMenu), typeof(Scene) },
                        null);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OriginalHierarchy] Failed to bind Unity reflection helpers: {e.Message}");
            }
        }

        // ---- Reflection-backed wrappers for internal Unity APIs ----
        private static bool CanSetAsActiveSceneRef(Scene scene)
        {
            if (canSetAsActiveSceneMethod == null)
            {
                // Fallback: any loaded scene can normally be activated.
                return scene.isLoaded;
            }
            try
            {
                return (bool)canSetAsActiveSceneMethod.Invoke(null, new object[] { scene });
            }
            catch
            {
                return scene.isLoaded;
            }
        }

        private static bool SaveSceneAsRef(Scene scene)
        {
            if (saveSceneAsMethod != null)
            {
                try
                {
                    var result = saveSceneAsMethod.Invoke(null, new object[] { scene });
                    return result is bool b && b;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[OriginalHierarchy] SaveSceneAs failed: {e.Message}");
                }
            }
            // Fallback: route through EditorApplication menu so the standard
            // "Save Scene As" workflow still kicks in even when reflection fails.
            return EditorApplication.ExecuteMenuItem("File/Save As...");
        }

        private static bool ReloadSceneRef(Scene scene)
        {
            if (reloadSceneMethod != null)
            {
                try
                {
                    var result = reloadSceneMethod.Invoke(null, new object[] { scene });
                    return result is bool b && b;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[OriginalHierarchy] ReloadScene failed: {e.Message}");
                }
            }
            // Fallback: close (no save) then reopen at the same path.
            if (string.IsNullOrEmpty(scene.path))
            {
                return false;
            }
            var path = scene.path;
            EditorSceneManager.CloseScene(scene, false);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            return true;
        }

        private static void RequestRepaintAllViewsRef()
        {
            if (requestRepaintAllViewsMethod != null)
            {
                try
                {
                    requestRepaintAllViewsMethod.Invoke(null, null);
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[OriginalHierarchy] RequestRepaintAllViews failed: {e.Message}");
                }
            }
            // Fallback: repaint hierarchy + scene views directly.
            EditorApplication.RepaintHierarchyWindow();
            SceneView.RepaintAll();
        }

        // Inserts every entry under "GameObject/" into the supplied GenericMenu
        // at the top level. Mirrors SceneHierarchy.AddCreateGameObjectItemsToMenu
        // (SceneHierarchy.cs:884) which strips the leading "GameObject/" so the
        // entries appear directly as "Create Empty", "3D Object/Cube", ... in the
        // context menu — no extra "Create/" prefix.
        private static void AppendGameObjectMenu(GenericMenu menu, GameObject contextGo)
        {
            menu.AddSeparator(string.Empty);

            var injected = false;
            if (getMenuItemsMethod != null && scriptingMenuItemPath != null)
            {
                try
                {
                    // Menu.bindings.cs:65 — "separators" here means submenu
                    // roots (e.g. "GameObject/" or "GameObject/3D Object/").
                    // GenericMenu builds submenus from "/" in the path on its
                    // own, so we only want the leaves. Pass includeSeparators
                    // = false and additionally skip any item whose own
                    // isSeparator flag is set.
                    var items = getMenuItemsMethod.Invoke(null,
                        new object[] { "GameObject", false, false }) as Array;
                    if (items != null)
                    {
                        var seenPaths = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var entry in items)
                        {
                            if (entry == null)
                            {
                                continue;
                            }
                            var path = scriptingMenuItemPath.GetValue(entry) as string;
                            if (string.IsNullOrEmpty(path))
                            {
                                continue;
                            }
                            var isSep = scriptingMenuItemIsSeparator != null
                                && (bool)scriptingMenuItemIsSeparator.GetValue(entry);
                            if (isSep)
                            {
                                continue;
                            }

                            const string Prefix = "GameObject/";
                            if (!path.StartsWith(Prefix, StringComparison.Ordinal))
                            {
                                continue;
                            }
                            var sub = path.Substring(Prefix.Length);
                            if (string.IsNullOrEmpty(sub))
                            {
                                continue;
                            }
                            // Trailing "/" marks a submenu root in some Unity
                            // versions even when includeSeparators=false.
                            if (sub.EndsWith("/", StringComparison.Ordinal))
                            {
                                continue;
                            }
                            if (!seenPaths.Add(path))
                            {
                                continue;
                            }

                            var capturedPath = path;
                            var capturedParent = contextGo;
                            menu.AddItem(new GUIContent(sub), false, () =>
                                ExecuteCreateMenuItem(capturedPath, capturedParent));
                        }
                        injected = true;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[OriginalHierarchy] Failed to enumerate GameObject menu: {e.Message}");
                }
            }

            if (!injected)
            {
                // Reflection failed — provide the common subset by hand so the
                // menu remains usable on Unity versions where the API moved.
                AppendFallbackCreateMenu(menu, contextGo);
            }
        }

        // Forwards an ExecuteMenuItem call, briefly switching Selection so the
        // created object gets parented to the context-clicked row (SceneHierarchy
        // uses the same trick via EditorSceneManager.SetTargetSceneForNewGameObjects).
        private static void ExecuteCreateMenuItem(string menuPath, GameObject parent)
        {
            var previousSelection = Selection.objects;
            try
            {
                if (parent != null)
                {
                    Selection.activeGameObject = parent;
                }
                EditorApplication.ExecuteMenuItem(menuPath);
            }
            finally
            {
                if (parent != null && Selection.activeGameObject == parent)
                {
                    // Restore previous selection only if Unity didn't already
                    // overwrite it with the newly created GameObject.
                    Selection.objects = previousSelection;
                }
            }
        }

        private static void AppendFallbackCreateMenu(GenericMenu menu, GameObject parent)
        {
            void Add(string label, string path)
                => menu.AddItem(new GUIContent(label), false,
                    () => ExecuteCreateMenuItem(path, parent));

            Add("Create Empty", "GameObject/Create Empty");
            Add("Create Empty Child", "GameObject/Create Empty Child");
            menu.AddSeparator(string.Empty);
            Add("3D Object/Cube", "GameObject/3D Object/Cube");
            Add("3D Object/Sphere", "GameObject/3D Object/Sphere");
            Add("3D Object/Capsule", "GameObject/3D Object/Capsule");
            Add("3D Object/Cylinder", "GameObject/3D Object/Cylinder");
            Add("3D Object/Plane", "GameObject/3D Object/Plane");
            Add("3D Object/Quad", "GameObject/3D Object/Quad");
            Add("Effects/Particle System", "GameObject/Effects/Particle System");
            Add("Light/Directional Light", "GameObject/Light/Directional Light");
            Add("Light/Point Light", "GameObject/Light/Point Light");
            Add("Light/Spotlight", "GameObject/Light/Spotlight");
            Add("Light/Area Light", "GameObject/Light/Area Light");
            Add("Audio/Audio Source", "GameObject/Audio/Audio Source");
            Add("UI/Canvas", "GameObject/UI/Canvas");
            Add("UI/Text", "GameObject/UI/Text");
            Add("UI/Image", "GameObject/UI/Image");
            Add("UI/Button", "GameObject/UI/Button");
            Add("Camera", "GameObject/Camera");
        }

        private static void InvokeHierarchyHooks(GenericMenu menu, GameObject contextGo)
        {
            if (addCustomGameObjectContextMenuItems == null)
            {
                return;
            }
            try
            {
                addCustomGameObjectContextMenuItems.Invoke(null, new object[] { menu, contextGo });
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OriginalHierarchy] SceneHierarchyHooks invocation failed: {e.Message}");
            }
        }

        private static void AddItem(GenericMenu menu, string label, bool enabled, GenericMenu.MenuFunction action)
        {
            if (enabled)
            {
                menu.AddItem(new GUIContent(label), false, action);
            }
            else
            {
                menu.AddDisabledItem(new GUIContent(label));
            }
        }

        // -------- Reuse Unity's own SceneHierarchy context menu via reflection --------
        // SceneHierarchyWindow.lastInteractedHierarchyWindow is the same handle
        // Unity itself uses to route menu actions, and the SceneHierarchy class
        // already builds GenericMenu instances populated by every plugin that
        // registers SceneHierarchyHooks callbacks. Calling the Unity-shipped
        // method through reflection keeps Isuzu's window in lockstep with the
        // built-in Hierarchy whenever the user has at least one standard
        // Hierarchy window open.
        private bool TryShowFromOfficialSceneHierarchy(int rowId, bool isSceneRow, Scene sceneRow)
        {
            // Push selection / active id into Unity's Selection so the methods
            // that read Selection.gameObjects (Cut/Copy/Duplicate/...) see what
            // the user clicked on in our window.
            var selected = this.window.SelectedInstanceIDs;
            if (selected != null && selected.Count > 0)
            {
                var ids = new int[selected.Count];
                for (var i = 0; i < ids.Length; i++)
                {
                    ids[i] = selected[i];
                }
                Selection.instanceIDs = ids;
                Selection.activeInstanceID = rowId != 0 ? rowId : ids[ids.Length - 1];
            }
            else if (rowId != 0)
            {
                Selection.activeInstanceID = rowId;
            }

            var sceneHierarchyInstance = GetOfficialSceneHierarchyInstance();
            if (sceneHierarchyInstance == null)
            {
                return false;
            }

            try
            {
                var menu = new GenericMenu();
                if (isSceneRow)
                {
                    if (createSceneHeaderContextClickMethod == null)
                    {
                        return false;
                    }
                    createSceneHeaderContextClickMethod.Invoke(
                        sceneHierarchyInstance,
                        new object[] { menu, sceneRow });
                }
                else
                {
                    if (createGameObjectContextClickMethod == null)
                    {
                        return false;
                    }
                    createGameObjectContextClickMethod.Invoke(
                        sceneHierarchyInstance,
                        new object[] { menu, rowId });
                }
                menu.ShowAsContext();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[OriginalHierarchy] Falling back to local menu: {e.Message}");
                return false;
            }
        }

        // Returns the internal UnityEditor.SceneHierarchy instance owned by the
        // most recently focused SceneHierarchyWindow. We try the public typed
        // accessor first and fall back to reflection if it isn't visible.
        private static object GetOfficialSceneHierarchyInstance()
        {
            var hierarchyWindowType = typeof(EditorWindow).Assembly
                .GetType("UnityEditor.SceneHierarchyWindow");
            if (hierarchyWindowType == null)
            {
                return null;
            }

            var lastProperty = hierarchyWindowType.GetProperty(
                "lastInteractedHierarchyWindow",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var windowInstance = lastProperty?.GetValue(null, null);
            if (windowInstance == null)
            {
                // Force-instantiate (and hide) a Hierarchy window so we can grab
                // its sceneHierarchy on first call.
                var open = hierarchyWindowType.GetMethod("GetWindow",
                    BindingFlags.Static | BindingFlags.Public,
                    null,
                    new[] { typeof(bool) },
                    null);
                if (open != null)
                {
                    try
                    {
                        windowInstance = open.Invoke(null, new object[] { true });
                    }
                    catch
                    {
                        windowInstance = null;
                    }
                }
                if (windowInstance == null)
                {
                    return null;
                }
            }

            var sceneHierarchyProperty = hierarchyWindowType.GetProperty(
                "sceneHierarchy",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return sceneHierarchyProperty?.GetValue(windowInstance, null);
        }

        // -------- Scene header context menu (Unity Hierarchy parity) --------
        // Mirrors SceneHierarchy.CreateSceneHeaderContextClick (SceneHierarchy.cs:1500).

        private static bool TryGetSceneByHandle(int handle, out Scene scene)
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.handle == handle)
                {
                    scene = s;
                    return true;
                }
            }
            scene = default;
            return false;
        }

        private void ShowSceneHeaderMenu(Scene scene)
        {
            var menu = new GenericMenu();
            var loadedSceneCount = 0;
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isLoaded)
                {
                    loadedSceneCount++;
                }
            }
            var hasMultipleScenes = SceneManager.sceneCount > 1;
            var isPlaying = EditorApplication.isPlaying;

            // ---- Set Active Scene ----
            if (scene.isLoaded)
            {
                if (hasMultipleScenes && CanSetAsActiveSceneRef(scene))
                {
                    var s = scene;
                    menu.AddItem(new GUIContent("Set Active Scene"), false,
                        () => EditorSceneManager.SetActiveScene(s));
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("Set Active Scene"));
                }
                menu.AddSeparator(string.Empty);
            }

            // ---- Save / Save As / Save All ----
            if (scene.isLoaded)
            {
                if (!isPlaying)
                {
                    var s = scene;
                    menu.AddItem(new GUIContent("Save Scene"), false,
                        () => EditorSceneManager.SaveScene(s));
                    menu.AddItem(new GUIContent("Save Scene As"), false,
                        () => SaveSceneAsRef(s));
                    if (hasMultipleScenes)
                    {
                        menu.AddItem(new GUIContent("Save All"), false,
                            () => EditorSceneManager.SaveOpenScenes());
                    }
                    else
                    {
                        menu.AddDisabledItem(new GUIContent("Save All"));
                    }
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("Save Scene"));
                    menu.AddDisabledItem(new GUIContent("Save Scene As"));
                    menu.AddDisabledItem(new GUIContent("Save All"));
                }
                menu.AddSeparator(string.Empty);
            }

            // ---- Unload / Load / Remove ----
            var canUnloadOrRemove = loadedSceneCount > 1 || !scene.isLoaded;
            if (scene.isLoaded)
            {
                var canUnload = canUnloadOrRemove && !isPlaying && !string.IsNullOrEmpty(scene.path);
                if (canUnload)
                {
                    var s = scene;
                    menu.AddItem(new GUIContent("Unload Scene"), false,
                        () => CloseScene(s, removeFromHierarchy: false));
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("Unload Scene"));
                }
            }
            else
            {
                if (!isPlaying)
                {
                    var s = scene;
                    menu.AddItem(new GUIContent("Load Scene"), false, () =>
                    {
                        if (!s.isLoaded)
                        {
                            EditorSceneManager.OpenScene(s.path, OpenSceneMode.Additive);
                        }
                    });
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("Load Scene"));
                }
            }
            var canRemove = canUnloadOrRemove && !isPlaying && SceneManager.sceneCount > 1;
            if (canRemove)
            {
                var s = scene;
                menu.AddItem(new GUIContent("Remove Scene"), false,
                    () => CloseScene(s, removeFromHierarchy: true));
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Remove Scene"));
            }

            // ---- Discard changes ----
            if (scene.isLoaded)
            {
                var canDiscard = !isPlaying && scene.isDirty && !string.IsNullOrEmpty(scene.path);
                if (canDiscard)
                {
                    var s = scene;
                    menu.AddItem(new GUIContent("Discard changes"), false, () => DiscardChanges(s));
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("Discard changes"));
                }
            }
            menu.AddSeparator(string.Empty);

            // ---- Find In Project ----
            if (!string.IsNullOrEmpty(scene.path))
            {
                var s = scene;
                menu.AddItem(new GUIContent("Find In Project"), false, () =>
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(s.path);
                    if (asset != null)
                    {
                        Selection.activeObject = asset;
                        EditorGUIUtility.PingObject(asset);
                    }
                });
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Find In Project"));
            }

            // ---- Add New Scene ----
            if (!isPlaying)
            {
                var s = scene;
                menu.AddItem(new GUIContent("Add New Scene"), false, () =>
                {
                    var existingUntitled = EditorSceneManager.GetSceneByPath(string.Empty);
                    if (existingUntitled.IsValid())
                    {
                        var save = EditorUtility.DisplayDialog(
                            "Save Untitled Scene",
                            "Existing Untitled scene needs to be saved before creating a new scene. Only one untitled scene is supported at a time.",
                            "Save", "Cancel");
                        if (!save || !EditorSceneManager.SaveScene(existingUntitled))
                        {
                            return;
                        }
                    }
                    var newScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Additive);
                    if (s.IsValid())
                    {
                        EditorSceneManager.MoveSceneAfter(newScene, s);
                    }
                });
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("Add New Scene"));
            }

            // ---- Create sub-menu (only on loaded scenes; mirrors SceneHierarchy:1614) ----
            if (scene.isLoaded)
            {
                menu.AddSeparator(string.Empty);
                AppendGameObjectMenu(menu, null);
            }

            // ---- Third-party Hierarchy hooks ----
            InvokeHierarchyHooks(menu, null);

            menu.ShowAsContext();
        }

        private static void CloseScene(Scene scene, bool removeFromHierarchy)
        {
            if (scene.isDirty)
            {
                var saved = EditorSceneManager.SaveModifiedScenesIfUserWantsTo(new[] { scene });
                if (!saved)
                {
                    return;
                }
            }
            EditorSceneManager.CloseScene(scene, removeFromHierarchy);
            RequestRepaintAllViewsRef();
        }

        private static void DiscardChanges(Scene scene)
        {
            if (string.IsNullOrEmpty(scene.path))
            {
                Debug.LogWarning("Discarding changes in a scene that has not yet been saved is not supported.");
                return;
            }
            var ok = EditorUtility.DisplayDialog(
                "Discard Changes",
                $"Are you sure you want to discard the changes in the following scenes:\n\n   {scene.name}\n\nYour changes will be lost.",
                "OK", "Cancel");
            if (!ok)
            {
                return;
            }
            ReloadSceneRef(scene);
            RequestRepaintAllViewsRef();
        }
    }
}
