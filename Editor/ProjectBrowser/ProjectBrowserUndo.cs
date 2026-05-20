using System;
using System.Collections.Generic;

using UnityEngine;
using UnityEditor;

namespace IsuzuUtilityTools.ProjectBrowser
{
    /// <summary>
    /// ProjectBrowser 固有の undo/redo スタック。Unity 標準 Undo に AssetDatabase 操作が
    /// 反映されないケース (MoveAsset, DeleteAsset 等) を補うため、独自スタックで保持する。
    /// </summary>
    internal static class ProjectBrowserUndo
    {
        private const int MaxStackSize = 64;

        private static readonly LinkedList<UndoAction> UndoStack = new();
        private static readonly LinkedList<UndoAction> RedoStack = new();

        internal static event Action OnStackChanged;

        internal static bool CanUndo => UndoStack.Count > 0;
        internal static bool CanRedo => RedoStack.Count > 0;

        internal static string PeekUndoName => UndoStack.Count > 0 ? UndoStack.Last.Value.Name : null;
        internal static string PeekRedoName => RedoStack.Count > 0 ? RedoStack.Last.Value.Name : null;

        internal static void Register(string name, Action undo, Action redo)
        {
            if (undo == null || redo == null)
            {
                return;
            }

            UndoStack.AddLast(new UndoAction(name, undo, redo));
            while (UndoStack.Count > MaxStackSize)
            {
                UndoStack.RemoveFirst();
            }
            RedoStack.Clear();
            OnStackChanged?.Invoke();
        }

        internal static bool PerformUndo()
        {
            if (UndoStack.Count == 0)
            {
                return false;
            }

            var action = UndoStack.Last.Value;
            UndoStack.RemoveLast();

            try
            {
                action.Undo?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogError($"[IsuzuProjectBrowser] Undo failed: {e.Message}");
                OnStackChanged?.Invoke();
                return false;
            }

            RedoStack.AddLast(action);
            OnStackChanged?.Invoke();
            return true;
        }

        internal static bool PerformRedo()
        {
            if (RedoStack.Count == 0)
            {
                return false;
            }

            var action = RedoStack.Last.Value;
            RedoStack.RemoveLast();

            try
            {
                action.Redo?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogError($"[IsuzuProjectBrowser] Redo failed: {e.Message}");
                OnStackChanged?.Invoke();
                return false;
            }

            UndoStack.AddLast(action);
            OnStackChanged?.Invoke();
            return true;
        }

        internal static void Clear()
        {
            UndoStack.Clear();
            RedoStack.Clear();
            OnStackChanged?.Invoke();
        }

        internal static void RegisterMove(string sourcePath, string destPath)
        {
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(destPath) || sourcePath == destPath)
            {
                return;
            }

            // 実際の移動先と移動元を保持 (途中で他の操作が挟まれても整合性が取れるよう、
            // クロージャの中の変数は move 完了時の値を捕捉)
            var current = destPath;
            Register(
                $"Move {System.IO.Path.GetFileName(sourcePath)}",
                undo: () =>
                {
                    var back = AssetDatabase.MoveAsset(current, sourcePath);
                    if (!string.IsNullOrEmpty(back))
                    {
                        Debug.LogWarning($"[IsuzuProjectBrowser] Undo move failed: {back}");
                    }
                    else
                    {
                        AssetDatabase.Refresh();
                    }
                },
                redo: () =>
                {
                    var fwd = AssetDatabase.MoveAsset(sourcePath, current);
                    if (!string.IsNullOrEmpty(fwd))
                    {
                        Debug.LogWarning($"[IsuzuProjectBrowser] Redo move failed: {fwd}");
                    }
                    else
                    {
                        AssetDatabase.Refresh();
                    }
                });
        }

        private readonly struct UndoAction
        {
            internal readonly string Name;
            internal readonly Action Undo;
            internal readonly Action Redo;

            internal UndoAction(string name, Action undo, Action redo)
            {
                this.Name = name;
                this.Undo = undo;
                this.Redo = redo;
            }
        }
    }
}
