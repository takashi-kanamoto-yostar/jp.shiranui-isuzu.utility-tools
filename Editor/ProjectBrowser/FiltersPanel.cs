using System;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;

namespace IsuzuUtilityTools.ProjectBrowser
{
    internal sealed class FiltersPanel : VisualElement
    {
        private const string PanelClass = "isuzu-pb-filters-panel";
        private const string HeaderClass = "isuzu-pb-filters-panel__header";
        private const string ItemClass = "isuzu-pb-filters-panel__item";
        private const string ItemActiveClass = "isuzu-pb-filters-panel__item--active";

        private static readonly (string Display, string TypeName)[] FilterTypes =
        {
            ("Texture", CommonAssetTypes.Texture),
            ("Material", CommonAssetTypes.Material),
            ("Prefab", CommonAssetTypes.Prefab),
            ("Scene", CommonAssetTypes.Scene),
            ("Script", CommonAssetTypes.Script),
            ("Audio", CommonAssetTypes.Audio),
            ("Animation", CommonAssetTypes.Animation),
            ("ScriptableObject", CommonAssetTypes.ScriptableObject),
            ("Folder", CommonAssetTypes.Folder),
        };

        private readonly ProjectBrowserWindow window;
        private readonly Dictionary<string, Label> itemsByType = new();

        internal event Action OnFiltersChanged;

        internal FiltersPanel(ProjectBrowserWindow window)
        {
            this.window = window;
            this.AddToClassList(PanelClass);
            this.style.flexDirection = FlexDirection.Column;

            var header = new Label("Filters");
            header.AddToClassList(HeaderClass);
            this.Add(header);

            foreach (var f in FilterTypes)
            {
                var item = new Label(f.Display);
                item.AddToClassList(ItemClass);
                var typeName = f.TypeName;
                item.RegisterCallback<MouseDownEvent>(evt =>
                {
                    if (evt.button == 0)
                    {
                        this.ToggleFilter(typeName);
                        evt.StopPropagation();
                    }
                });
                this.Add(item);
                this.itemsByType[typeName] = item;
            }

            this.Refresh();
        }

        internal void Refresh()
        {
            if (this.window == null)
            {
                return;
            }

            var active = this.window.State.ActiveTypeFilters ?? new List<string>();
            foreach (var kv in this.itemsByType)
            {
                if (active.Contains(kv.Key))
                {
                    kv.Value.AddToClassList(ItemActiveClass);
                }
                else
                {
                    kv.Value.RemoveFromClassList(ItemActiveClass);
                }
            }
        }

        private void ToggleFilter(string typeName)
        {
            var active = this.window.State.ActiveTypeFilters;
            if (active.Contains(typeName))
            {
                active.Remove(typeName);
            }
            else
            {
                active.Add(typeName);
            }

            this.Refresh();
            this.OnFiltersChanged?.Invoke();
        }
    }
}
