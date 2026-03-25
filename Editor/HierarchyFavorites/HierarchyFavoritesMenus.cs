using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.HierarchyFavorites
{
    internal static class HierarchyFavoritesMenus
    {
        [MenuItem("GameObject/お気に入りに追加", false, 49)]
        private static void AddToFavorites()
        {
            var gameObjects = Selection.gameObjects;

            foreach (var go in gameObjects)
            {
                AddFavorite(go);
            }

            HierarchyFavoritesPanel.MarkDirty();
        }

        [MenuItem("GameObject/お気に入りに追加", true)]
        private static bool AddToFavoritesValidate()
        {
            if (Selection.activeGameObject == null)
            {
                return false;
            }

            // 1つでも未登録のものがあればメニューを有効にする
            foreach (var go in Selection.gameObjects)
            {
                var id = GlobalObjectId.GetGlobalObjectIdSlow(go);

                if (!HierarchyFavoritesDatabase.Instance.HasEntry(id.ToString()))
                {
                    return true;
                }
            }

            return false;
        }

        [MenuItem("GameObject/お気に入りから削除", false, 50)]
        private static void RemoveFromFavorites()
        {
            var gameObjects = Selection.gameObjects;

            foreach (var go in gameObjects)
            {
                var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
                HierarchyFavoritesDatabase.Instance.RemoveEntry(id.ToString());
            }

            HierarchyFavoritesPanel.MarkDirty();
        }

        [MenuItem("GameObject/お気に入りから削除", true)]
        private static bool RemoveFromFavoritesValidate()
        {
            if (Selection.activeGameObject == null)
            {
                return false;
            }

            // 1つでも登録済みのものがあればメニューを有効にする
            foreach (var go in Selection.gameObjects)
            {
                var id = GlobalObjectId.GetGlobalObjectIdSlow(go);

                if (HierarchyFavoritesDatabase.Instance.HasEntry(id.ToString()))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddFavorite(GameObject go)
        {
            var id = GlobalObjectId.GetGlobalObjectIdSlow(go);
            var idString = id.ToString();

            if (HierarchyFavoritesDatabase.Instance.HasEntry(idString))
            {
                return;
            }

            var sceneGuid = id.assetGUID.ToString();
            var scene = go.scene;
            var scenePath = scene.path;
            var hierarchyPath = GetHierarchyPath(go);
            var sortOrder = HierarchyFavoritesDatabase.Instance.GetNextSortOrder(sceneGuid);

            var entry = new HierarchyFavoriteEntry(
                idString, sceneGuid, scenePath,
                go.name, hierarchyPath, sortOrder
            );

            HierarchyFavoritesDatabase.Instance.AddEntry(entry);
        }

        private static string GetHierarchyPath(GameObject go)
        {
            var path = go.name;
            var current = go.transform.parent;

            while (current != null)
            {
                path = $"{current.name}/{path}";
                current = current.parent;
            }

            return path;
        }
    }
}
