using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

using UnityEditor;
using UnityEngine;

using Debug = UnityEngine.Debug;

namespace IsuzuUtilityTools.GitStatusOverlay
{
    internal enum GitFileStatus
    {
        Modified,
        Added,
        Untracked,
        Deleted,
        Renamed,
    }

    internal static class GitStatusCache
    {
        private static readonly Dictionary<string, GitFileStatus> StatusMap = new();
        private static double lastUpdateTime;
        private static string repoRoot;
        private static bool isGitRepo = true;

        internal static bool TryGetStatus(string assetPath, out GitFileStatus status)
        {
            return StatusMap.TryGetValue(assetPath, out status);
        }

        internal static void UpdateIfNeeded()
        {
            if (!isGitRepo) return;

            var interval = GitStatusOverlaySettings.Instance.UpdateInterval;
            if (EditorApplication.timeSinceStartup - lastUpdateTime < interval) return;

            lastUpdateTime = EditorApplication.timeSinceStartup;
            Refresh();
        }

        internal static void Refresh()
        {
            if (repoRoot == null)
            {
                repoRoot = FindRepoRoot();
                if (repoRoot == null)
                {
                    isGitRepo = false;
                    return;
                }
            }

            var output = RunGit("status --porcelain -uall");
            if (output == null) return;

            StatusMap.Clear();

            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                if (line.Length < 4) continue;

                var statusCode = line[..2];
                var filePath = line[3..].Trim().Trim('"');

                // リネームの場合 "R  old -> new" 形式
                var arrowIdx = filePath.IndexOf(" -> ", StringComparison.Ordinal);
                if (arrowIdx >= 0)
                {
                    filePath = filePath[(arrowIdx + 4)..];
                }

                var gitStatus = ParseStatus(statusCode);
                if (gitStatus == null) continue;

                // Gitリポジトリルートからの相対パスをUnityプロジェクト相対パスに変換
                var unityPath = GitPathToAssetPath(filePath);
                if (unityPath != null)
                {
                    StatusMap[unityPath] = gitStatus.Value;
                }
            }
        }

        private static GitFileStatus? ParseStatus(string code)
        {
            // index(1文字目) と worktree(2文字目)
            var index = code[0];
            var worktree = code[1];

            if (code == "??") return GitFileStatus.Untracked;
            if (index == 'D' || worktree == 'D') return GitFileStatus.Deleted;
            if (index == 'R' || worktree == 'R') return GitFileStatus.Renamed;
            if (index == 'A' || worktree == 'A') return GitFileStatus.Added;
            if (index == 'M' || worktree == 'M') return GitFileStatus.Modified;

            return null;
        }

        private static string GitPathToAssetPath(string gitRelativePath)
        {
            // repoRootからの絶対パスを構築
            var absolutePath = Path.GetFullPath(Path.Combine(repoRoot, gitRelativePath));
            var projectRoot = Path.GetFullPath(Application.dataPath + "/..");

            // Unityプロジェクトルート配下か確認
            if (!absolutePath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // プロジェクト相対パスに変換
            var relativePath = absolutePath[(projectRoot.Length + 1)..];
            return relativePath.Replace('\\', '/');
        }

        private static string FindRepoRoot()
        {
            var output = RunGit("rev-parse --show-toplevel");
            return output?.Trim();
        }

        private static string RunGit(string arguments)
        {
            try
            {
                var projectDir = Path.GetFullPath(Application.dataPath + "/..");

                var psi = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = arguments,
                    WorkingDirectory = projectDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };

                using var process = Process.Start(psi);
                if (process == null) return null;

                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(5000);

                return process.ExitCode == 0 ? output : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GitStatusOverlay] Git command failed: {e.Message}");
                isGitRepo = false;
                return null;
            }
        }
    }
}
