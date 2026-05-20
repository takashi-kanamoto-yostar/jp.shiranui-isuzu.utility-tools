using System.Collections.Generic;
using System.IO;

using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

using IsuzuUtilityTools.Shared.DragAndDrop;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    /// <summary>
    /// IMGUI drag and drop handler for the Original Hierarchy window. Uses the
    /// shared <see cref="DragAndDropDelay"/> (6 px threshold),
    /// <see cref="DropPositionResolver"/> (4 px Above / Upon / Below bands) and
    /// <see cref="AutoExpandTimer"/> (0.7 s) to mirror Unity's Scene Hierarchy.
    /// </summary>
    internal sealed class HierarchyDragAndDrop
    {
        private const string GenericDataKey = "IsuzuTools/OriginalHierarchy/Source";
        private const string DragTitle = "Hierarchy Items";

        private readonly HierarchyTreeView treeView;
        private readonly AutoExpandTimer autoExpand = new();
        private bool initialized;

        // Drop-between insertion marker state (mirrors Unity's
        // TreeViewDragging.m_DropData.insertionMarkerYPosition pattern).
        // -1 means no marker visible this frame.
        private float insertionMarkerY = -1f;
        private float insertionMarkerIndent;

        public HierarchyDragAndDrop(HierarchyTreeView treeView)
        {
            this.treeView = treeView;
        }

        /// <summary>Subscribes the timer's expand callback and editor update.</summary>
        public void Initialize()
        {
            if (this.initialized)
            {
                return;
            }
            this.autoExpand.OnExpand += this.OnAutoExpand;
            EditorApplication.update += this.OnEditorUpdate;
            this.initialized = true;
        }

        /// <summary>Symmetric tear-down for <see cref="Initialize"/>.</summary>
        public void Dispose()
        {
            if (!this.initialized)
            {
                return;
            }
            this.autoExpand.OnExpand -= this.OnAutoExpand;
            EditorApplication.update -= this.OnEditorUpdate;
            this.initialized = false;
        }

        /// <summary>
        /// Hook called from <see cref="HierarchyTreeView"/> when a row is being
        /// drawn under the current event. Drives drag start, drop preview and
        /// drop perform.
        /// </summary>
        public void HandleRowEvent(Rect rowRect, int rowId, bool canBeParent, GameObject hoveredGo)
        {
            var evt = Event.current;
            var controlId = GUIUtility.GetControlID(FocusType.Passive);

            switch (evt.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (evt.button == 0 && rowRect.Contains(evt.mousePosition))
                    {
                        var delay = DragAndDropDelay.Get(controlId);
                        delay.MouseDownPosition = evt.mousePosition;
                    }
                    break;
                case EventType.MouseDrag:
                    if (rowRect.Contains(evt.mousePosition))
                    {
                        var delay = DragAndDropDelay.Get(controlId);
                        if (delay.CanStartDrag(evt.mousePosition))
                        {
                            this.StartDrag();
                            evt.Use();
                        }
                    }
                    break;
                case EventType.DragUpdated:
                    if (rowRect.Contains(evt.mousePosition))
                    {
                        this.UpdateDragOver(rowRect, hoveredGo, canBeParent);
                        this.UpdateInsertionMarker(rowRect, hoveredGo, canBeParent);
                        this.autoExpand.Hover(rowId, EditorApplication.timeSinceStartup);
                        evt.Use();
                    }
                    break;
                case EventType.DragPerform:
                    if (rowRect.Contains(evt.mousePosition))
                    {
                        this.PerformDrop(rowRect, hoveredGo, canBeParent);
                        this.ClearInsertionMarker();
                        evt.Use();
                    }
                    break;
                case EventType.DragExited:
                    this.autoExpand.Reset();
                    this.ClearInsertionMarker();
                    break;
            }
        }

        /// <summary>True when a drop marker should be drawn this frame.</summary>
        public bool HasInsertionMarker => this.insertionMarkerY >= 0f;

        /// <summary>Y coordinate (scroll-view local) of the marker line center.</summary>
        public float InsertionMarkerY => this.insertionMarkerY;

        /// <summary>Indent offset (in pixels) at which the line should start.</summary>
        public float InsertionMarkerIndent => this.insertionMarkerIndent;

        // Records where the drop indicator line should appear this frame.
        // Matches TreeViewDragging.cs:381 — Above => row.y, Below => row.yMax.
        // Upon (= reparent onto the row) does NOT show a line; the row tint is enough.
        private void UpdateInsertionMarker(Rect rowRect, GameObject hovered, bool canBeParent)
        {
            var position = DropPositionResolver.Resolve(rowRect, Event.current.mousePosition, canBeParent);
            var mode = this.ResolveVisualMode(hovered, position);
            if (mode == DragAndDropVisualMode.Rejected || mode == DragAndDropVisualMode.None)
            {
                this.ClearInsertionMarker();
                return;
            }
            if (position == DropPositionResolver.DropPosition.Upon)
            {
                this.ClearInsertionMarker();
                return;
            }

            this.insertionMarkerY = position == DropPositionResolver.DropPosition.Above
                ? rowRect.y
                : rowRect.yMax;
            this.insertionMarkerIndent = rowRect.x;
        }

        private void ClearInsertionMarker()
        {
            this.insertionMarkerY = -1f;
            this.insertionMarkerIndent = 0f;
        }

        private void StartDrag()
        {
            var ids = this.treeView.SelectedIDs;
            if (ids == null || ids.Count == 0)
            {
                return;
            }

            var objects = new List<Object>(ids.Count);
            foreach (var id in ids)
            {
                var obj = EditorUtility.InstanceIDToObject(id);
                if (obj != null)
                {
                    objects.Add(obj);
                }
            }
            if (objects.Count == 0)
            {
                return;
            }

            DragAndDrop.PrepareStartDrag();
            DragAndDrop.objectReferences = objects.ToArray();
            DragAndDrop.SetGenericData(GenericDataKey, true);
            DragAndDrop.StartDrag(DragTitle);
            GUIUtility.hotControl = 0;
        }

        private void UpdateDragOver(Rect rowRect, GameObject hovered, bool canBeParent)
        {
            var position = DropPositionResolver.Resolve(rowRect, Event.current.mousePosition, canBeParent);
            DragAndDrop.visualMode = this.ResolveVisualMode(hovered, position);
        }

        private void PerformDrop(Rect rowRect, GameObject hovered, bool canBeParent)
        {
            var position = DropPositionResolver.Resolve(rowRect, Event.current.mousePosition, canBeParent);
            var mode = this.ResolveVisualMode(hovered, position);
            if (mode == DragAndDropVisualMode.Rejected || mode == DragAndDropVisualMode.None)
            {
                return;
            }

            this.PerformDropInternal(hovered, position);
        }

        // Shared drop handler that works for both row drops and empty-area drops.
        // hovered = null + position = Upon means "drop onto the active scene root".
        public void PerformDropAtRoot()
        {
            var refs = DragAndDrop.objectReferences;
            var paths = DragAndDrop.paths;
            var fromHierarchy = DragAndDrop.GetGenericData(GenericDataKey) != null;
            if ((refs == null || refs.Length == 0) && (paths == null || paths.Length == 0))
            {
                return;
            }
            // For Hierarchy-internal drag onto empty area we reject (no parent
            // changes happen). Project → Hierarchy drag is always allowed.
            if (fromHierarchy)
            {
                return;
            }
            this.PerformDropInternal(null, DropPositionResolver.DropPosition.Upon);
        }

        private void PerformDropInternal(GameObject hovered, DropPositionResolver.DropPosition position)
        {
            DragAndDrop.AcceptDrag();

            var draggedObjects = DragAndDrop.objectReferences;
            var draggedPaths = DragAndDrop.paths;
            var fromHierarchy = DragAndDrop.GetGenericData(GenericDataKey) != null;

            // Project → Hierarchy drops (Prefab / Model / SceneAsset / etc.)
            if (!fromHierarchy && draggedPaths != null && draggedPaths.Length > 0)
            {
                this.InstantiateAssets(draggedPaths, hovered, position);
                this.ExpandDropParent(hovered, position);
                return;
            }

            // Hierarchy ↔ Hierarchy reparent.
            if (fromHierarchy)
            {
                this.ReparentInHierarchy(draggedObjects, hovered, position);
                this.ExpandDropParent(hovered, position);
            }
        }

        // Unity Hierarchy parity: after a drop, the new parent row is expanded
        // automatically so the freshly placed children are visible.
        private void ExpandDropParent(GameObject hovered, DropPositionResolver.DropPosition position)
        {
            if (hovered == null)
            {
                return;
            }
            if (position == DropPositionResolver.DropPosition.Upon)
            {
                this.treeView?.SetExpanded(hovered.GetInstanceID(), true);
            }
        }

        private DragAndDropVisualMode ResolveVisualMode(GameObject hovered, DropPositionResolver.DropPosition position)
        {
            var refs = DragAndDrop.objectReferences;
            var paths = DragAndDrop.paths;
            var fromHierarchy = DragAndDrop.GetGenericData(GenericDataKey) != null;

            // For Hierarchy-internal drags, enforce prefab guards on the reparent target.
            if (fromHierarchy && refs != null)
            {
                foreach (var obj in refs)
                {
                    if (obj is GameObject go && hovered != null
                        && position == DropPositionResolver.DropPosition.Upon)
                    {
                        if (!HierarchyPrefabGuard.CanReparent(go, hovered))
                        {
                            return DragAndDropVisualMode.Rejected;
                        }
                    }
                }
                var alt = Event.current.alt;
                return alt ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Move;
            }

            // Project → Hierarchy: accept any asset path Unity can resolve to a
            // GameObject (Prefab/Model/FBX/...) or SceneAsset (.unity). Even
            // bare object references (e.g. dragging a Mesh inspector field) are
            // accepted when we can load the underlying GameObject.
            if (paths != null && paths.Length > 0)
            {
                foreach (var path in paths)
                {
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
                    {
                        return DragAndDropVisualMode.Link;
                    }
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
                    {
                        return DragAndDropVisualMode.Copy;
                    }
                }
            }

            return DragAndDropVisualMode.None;
        }

        // Project Window から来た path 群を、種別に応じてシーンへ反映する。
        //   - .prefab / .fbx / .obj / .blend / .gltf 等 (= AssetDatabase が
        //     GameObject としてロードできる Model/Prefab) は PrefabUtility.InstantiatePrefab
        //   - .unity (SceneAsset) は EditorSceneManager.OpenScene(Additive)
        //     (Alt 押下時は AdditiveWithoutLoading、Unity 公式 SceneHierarchy 同等)
        //   - その他は読めるなら GameObject として、ダメなら無視
        private void InstantiateAssets(string[] paths, GameObject hovered, DropPositionResolver.DropPosition position)
        {
            var alt = Event.current.alt;
            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                // SceneAsset → Additive load (Unity Hierarchy parity:
                // AssetOrGameObjectTreeViewDragging.cs:410-412).
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
                if (sceneAsset != null)
                {
                    var loaded = SceneManager.GetSceneByPath(path);
                    if (!loaded.IsValid() || !loaded.isLoaded)
                    {
                        var mode = alt ? OpenSceneMode.AdditiveWithoutLoading : OpenSceneMode.Additive;
                        EditorSceneManager.OpenScene(path, mode);
                    }
                    continue;
                }

                // GameObject asset (Prefab / Model / FBX / OBJ / Blend / glTF /
                // anything that AssetDatabase can load as GameObject).
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null)
                {
                    continue;
                }

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                if (instance == null)
                {
                    // Fallback for non-prefab GameObject assets (rare).
                    instance = Object.Instantiate(asset);
                    if (instance != null)
                    {
                        instance.name = asset.name;
                    }
                }
                if (instance == null)
                {
                    continue;
                }

                Undo.RegisterCreatedObjectUndo(instance, "Instantiate " + asset.name);
                this.ApplyParent(instance, hovered, position);
                if (instance.scene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(instance.scene);
                }
                Selection.activeGameObject = instance;
            }
        }

        private void ReparentInHierarchy(Object[] draggedObjects, GameObject hovered, DropPositionResolver.DropPosition position)
        {
            if (draggedObjects == null || draggedObjects.Length == 0)
            {
                return;
            }

            // ドロップ位置に応じて挿入先 (parent + sibling index) を確定し、複数選択を順番に挿入する
            var insertIndex = ComputeInsertIndex(hovered, position);
            var newParent = DetermineNewParent(hovered, position);

            foreach (var obj in draggedObjects)
            {
                if (obj is not GameObject go)
                {
                    continue;
                }
                if (!HierarchyPrefabGuard.CanReparent(go, hovered))
                {
                    continue;
                }

                Undo.SetTransformParent(go.transform, newParent?.transform, "Hierarchy Reparent");

                // 同階層内ドラッグで自分自身が target より前にいた場合、SetTransformParent 直後に
                // 一旦末尾へ移動した結果 insertIndex がずれることがあるため、現親 child count で clamp
                var resolvedIndex = ResolveSiblingIndex(go, newParent, insertIndex);
                Undo.RecordObject(go.transform, "Hierarchy Sibling Index");
                go.transform.SetSiblingIndex(resolvedIndex);

                if (go.scene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(go.scene);
                }

                insertIndex = resolvedIndex + 1;
            }
        }

        private void ApplyParent(GameObject child, GameObject hovered, DropPositionResolver.DropPosition position)
        {
            var parent = DetermineNewParent(hovered, position);
            if (parent != null)
            {
                child.transform.SetParent(parent.transform, false);
            }
            else if (hovered != null && hovered.scene.IsValid())
            {
                // Scene root へ移すケース (Upon == シーン全体は無いが、Above/Below で hovered の親が null)
                SceneManager.MoveGameObjectToScene(child, hovered.scene);
            }

            var insertIndex = ComputeInsertIndex(hovered, position);
            child.transform.SetSiblingIndex(ResolveSiblingIndex(child, parent, insertIndex));
        }

        private static GameObject DetermineNewParent(GameObject hovered, DropPositionResolver.DropPosition position)
        {
            if (hovered == null)
            {
                return null;
            }
            if (position == DropPositionResolver.DropPosition.Upon)
            {
                return hovered;
            }
            // Above / Below — drop as a sibling under hovered's parent.
            return hovered.transform.parent != null ? hovered.transform.parent.gameObject : null;
        }

        private static int ComputeInsertIndex(GameObject hovered, DropPositionResolver.DropPosition position)
        {
            if (hovered == null)
            {
                return 0;
            }
            switch (position)
            {
                case DropPositionResolver.DropPosition.Upon:
                    // Upon = 中央: hovered の子の末尾に挿入 (Unity 標準と一致)
                    return hovered.transform.childCount;
                case DropPositionResolver.DropPosition.Above:
                    return hovered.transform.GetSiblingIndex();
                case DropPositionResolver.DropPosition.Below:
                default:
                    return hovered.transform.GetSiblingIndex() + 1;
            }
        }

        private static int ResolveSiblingIndex(GameObject child, GameObject newParent, int desiredIndex)
        {
            int siblingCount;
            if (newParent != null)
            {
                siblingCount = newParent.transform.childCount;
            }
            else if (child != null && child.scene.IsValid())
            {
                // Scene root の場合、root GameObject の数で clamp
                siblingCount = child.scene.rootCount;
            }
            else
            {
                siblingCount = 0;
            }
            if (desiredIndex < 0)
            {
                return 0;
            }
            if (desiredIndex > siblingCount)
            {
                return Mathf.Max(0, siblingCount - 1);
            }
            return desiredIndex;
        }

        private void OnAutoExpand(int id)
        {
            if (id == 0)
            {
                return;
            }
            this.treeView.ToggleExpanded(id);
        }

        private void OnEditorUpdate()
        {
            this.autoExpand.Update(EditorApplication.timeSinceStartup);
        }

        /// <summary>Serializes the selected GameObjects to a prefab on Hierarchy → Project drop.</summary>
        public static void SaveSelectionAsPrefabs(IReadOnlyList<int> ids, string destFolder)
        {
            if (ids == null || ids.Count == 0 || string.IsNullOrEmpty(destFolder))
            {
                return;
            }
            if (!AssetDatabase.IsValidFolder(destFolder))
            {
                return;
            }

            foreach (var id in ids)
            {
                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go == null)
                {
                    continue;
                }
                var safeName = string.IsNullOrEmpty(go.name) ? "GameObject" : go.name;
                var path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(destFolder, safeName + ".prefab"));
                PrefabUtility.SaveAsPrefabAssetAndConnect(go, path, InteractionMode.UserAction);
            }
        }
    }
}
