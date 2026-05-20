using System.Collections;

using NUnit.Framework;

using UnityEditor;
using UnityEngine.TestTools;

using IsuzuUtilityTools.ProjectBrowser;

namespace IsuzuUtilityTools.Tests.ProjectBrowser
{
    /// <summary>
    /// Open / close lifecycle smoke tests for <see cref="ProjectBrowserWindow"/>.
    /// Domain Reload restoration is gated behind [Explicit] (manual run) because the
    /// test runner already performs reloads when scripts change and a synthetic
    /// reload from inside a test creates ordering hazards.
    /// </summary>
    [TestFixture]
    public sealed class SmokeTests
    {
        [Test]
        public void OpenAndClose_DoesNotThrow()
        {
            ProjectBrowserWindow window = null;
            Assert.DoesNotThrow(() =>
            {
                window = EditorWindow.GetWindow<ProjectBrowserWindow>();
                window.Close();
            });
        }

        [Test]
        public void Reopen_PreservesViewStateSearchText()
        {
            var window = EditorWindow.GetWindow<ProjectBrowserWindow>();
            const string probe = "isuzu-smoke-probe";
            window.State.SearchText = probe;
            window.Close();

            var reopened = EditorWindow.GetWindow<ProjectBrowserWindow>();
            try
            {
                // In-memory serialization (close+reopen without Domain Reload) preserves
                // [SerializeField] ViewState. Without reload Unity keeps the same window
                // instance; either way SearchText should be readable.
                Assert.IsNotNull(reopened.State);
                Assert.AreEqual(probe, reopened.State.SearchText);
            }
            finally
            {
                reopened.State.SearchText = string.Empty;
                reopened.Close();
            }
        }

        [UnityTest, Explicit("Triggers a real Domain Reload; run manually outside the batch runner.")]
        public IEnumerator Reopen_AfterScriptReload_RestoresSearchText()
        {
            var window = EditorWindow.GetWindow<ProjectBrowserWindow>();
            const string probe = "isuzu-smoke-reload";
            window.State.SearchText = probe;
            window.Close();

            EditorUtility.RequestScriptReload();
            for (var i = 0; i < 30; i++)
            {
                yield return null;
            }

            var reopened = EditorWindow.GetWindow<ProjectBrowserWindow>();
            try
            {
                Assert.AreEqual(probe, reopened.State.SearchText);
            }
            finally
            {
                reopened.State.SearchText = string.Empty;
                reopened.Close();
            }
        }
    }
}
