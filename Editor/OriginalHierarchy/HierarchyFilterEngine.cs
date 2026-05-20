using System;
using System.Collections.Generic;
using System.Text;

using UnityEngine;

namespace IsuzuUtilityTools.OriginalHierarchy
{
    internal sealed class HierarchyFilterEngine
    {
        private readonly List<SearchToken> tokens = new();

        private string queryText = string.Empty;

        internal bool HasQuery { get; private set; }

        internal void SetQuery(string queryText)
        {
            this.queryText = queryText ?? string.Empty;
            this.tokens.Clear();
            this.tokens.AddRange(ParseTokens(this.queryText));
            this.HasQuery = this.tokens.Count > 0;
        }

        internal IReadOnlyList<HierarchyNode> Apply(IReadOnlyList<HierarchyNode> rootNodes)
        {
            if (rootNodes == null || rootNodes.Count == 0)
            {
                return rootNodes ?? Array.Empty<HierarchyNode>();
            }

            if (!this.HasQuery)
            {
                return rootNodes;
            }

            var matched = new HashSet<HierarchyNode>();
            CollectMatchedNodes(rootNodes, this.tokens, matched);

            if (matched.Count == 0)
            {
                return Array.Empty<HierarchyNode>();
            }

            var clonedRoots = new List<HierarchyNode>(rootNodes.Count);
            foreach (var rootNode in rootNodes)
            {
                var cloned = BuildFlatFilteredRoot(rootNode, matched);
                if (cloned != null)
                {
                    clonedRoots.Add(cloned);
                }
            }

            return clonedRoots;
        }

        private static void CollectMatchedNodes(
            IReadOnlyList<HierarchyNode> nodes,
            IReadOnlyList<SearchToken> tokens,
            HashSet<HierarchyNode> matched)
        {
            foreach (var node in nodes)
            {
                if (node == null)
                {
                    continue;
                }

                if (MatchesAllTokens(node, tokens))
                {
                    matched.Add(node);
                }

                if (node.Children.Count > 0)
                {
                    CollectMatchedNodes(node.Children, tokens, matched);
                }
            }
        }

        private static bool MatchesAllTokens(HierarchyNode node, IReadOnlyList<SearchToken> tokens)
        {
            foreach (var token in tokens)
            {
                var match = MatchesToken(node, token);
                if (token.Negated)
                {
                    match = !match;
                }

                if (!match)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool MatchesToken(HierarchyNode node, SearchToken token)
        {
            return token.Kind switch
            {
                SearchTokenKind.Type => MatchesType(node, token.Value),
                SearchTokenKind.Tag => MatchesTag(node, token.Value),
                SearchTokenKind.Layer => MatchesLayer(node, token.Value),
                SearchTokenKind.Scene => MatchesScene(node, token.Value),
                SearchTokenKind.Active => MatchesActive(node, token.Value),
                _ => Contains(node.Name, token.Value),
            };
        }

        private static bool MatchesType(HierarchyNode node, string value)
        {
            if (node == null)
            {
                return false;
            }

            if (Contains(node.Kind.ToString(), value))
            {
                return true;
            }

            if (node.Kind == NodeKind.Scene && Contains("World", value))
            {
                return true;
            }

            var go = node.GameObject;
            if (go == null)
            {
                return false;
            }

            if (Contains("GameObject", value))
            {
                return true;
            }

            return Contains(node.TypeDisplayName, value) || Contains(node.TypeSearchText, value);
        }

        private static bool MatchesTag(HierarchyNode node, string value)
        {
            var go = node?.GameObject;
            return go != null && Contains(go.tag, value);
        }

        private static bool MatchesLayer(HierarchyNode node, string value)
        {
            var go = node?.GameObject;
            if (go == null)
            {
                return false;
            }

            return Contains(LayerMask.LayerToName(go.layer), value)
                || Contains(go.layer.ToString(), value);
        }

        private static bool MatchesScene(HierarchyNode node, string value)
        {
            if (node == null)
            {
                return false;
            }

            var scene = node.GameObject != null ? node.GameObject.scene : node.Scene;
            if (!scene.IsValid())
            {
                return false;
            }

            return Contains(scene.name, value)
                || Contains(scene.path, value);
        }

        private static bool MatchesActive(HierarchyNode node, string value)
        {
            var go = node?.GameObject;
            if (go == null)
            {
                return false;
            }

            var active = go.activeInHierarchy;
            if (IsTruthy(value))
            {
                return active;
            }

            if (IsFalsy(value))
            {
                return !active;
            }

            return Contains(active ? "true" : "false", value);
        }

        private static bool Contains(string source, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return true;
            }

            return !string.IsNullOrEmpty(source)
                && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsTruthy(string value)
        {
            return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "on", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "active", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFalsy(string value)
        {
            return string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "0", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "no", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "off", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "inactive", StringComparison.OrdinalIgnoreCase);
        }

        private static List<SearchToken> ParseTokens(string query)
        {
            var rawTokens = SplitQuery(query);
            var parsed = new List<SearchToken>(rawTokens.Count);

            foreach (var rawToken in rawTokens)
            {
                var tokenText = rawToken.Trim();
                if (string.IsNullOrEmpty(tokenText))
                {
                    continue;
                }

                var negated = tokenText.Length > 1 && tokenText[0] == '-';
                if (negated)
                {
                    tokenText = tokenText.Substring(1);
                }

                var kind = SearchTokenKind.Name;
                var value = tokenText;
                var colon = tokenText.IndexOf(':');
                if (colon > 0)
                {
                    var prefix = tokenText.Substring(0, colon);
                    var candidateKind = GetTokenKind(prefix);
                    if (candidateKind != SearchTokenKind.Name || IsNamePrefix(prefix))
                    {
                        kind = candidateKind;
                        value = tokenText.Substring(colon + 1);
                    }
                }

                if (!string.IsNullOrWhiteSpace(value))
                {
                    parsed.Add(new SearchToken(kind, value.Trim(), negated));
                }
            }

            return parsed;
        }

        private static SearchTokenKind GetTokenKind(string prefix)
        {
            switch ((prefix ?? string.Empty).ToLowerInvariant())
            {
                case "n":
                case "name":
                    return SearchTokenKind.Name;
                case "t":
                case "type":
                    return SearchTokenKind.Type;
                case "tag":
                    return SearchTokenKind.Tag;
                case "l":
                case "layer":
                    return SearchTokenKind.Layer;
                case "s":
                case "scene":
                    return SearchTokenKind.Scene;
                case "a":
                case "active":
                    return SearchTokenKind.Active;
                default:
                    return SearchTokenKind.Name;
            }
        }

        private static bool IsNamePrefix(string prefix)
        {
            return string.Equals(prefix, "n", StringComparison.OrdinalIgnoreCase)
                || string.Equals(prefix, "name", StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> SplitQuery(string query)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(query))
            {
                return result;
            }

            var current = new StringBuilder();
            var inQuote = false;

            for (var i = 0; i < query.Length; i++)
            {
                var c = query[i];
                if (c == '"')
                {
                    inQuote = !inQuote;
                    continue;
                }

                if (!inQuote && char.IsWhiteSpace(c))
                {
                    if (current.Length > 0)
                    {
                        result.Add(current.ToString());
                        current.Length = 0;
                    }
                    continue;
                }

                current.Append(c);
            }

            if (current.Length > 0)
            {
                result.Add(current.ToString());
            }

            return result;
        }

        private static HierarchyNode BuildFlatFilteredRoot(HierarchyNode source, HashSet<HierarchyNode> matched)
        {
            if (source == null)
            {
                return null;
            }

            var clone = CloneNodeShallow(source, null);
            CollectFlatMatchedChildren(source.Children, matched, clone.Children, clone);

            if (clone.Children.Count > 0 || matched.Contains(source))
            {
                return clone;
            }

            return null;
        }

        private static void CollectFlatMatchedChildren(
            IReadOnlyList<HierarchyNode> source,
            HashSet<HierarchyNode> matched,
            List<HierarchyNode> output,
            HierarchyNode parent)
        {
            if (source == null)
            {
                return;
            }

            foreach (var node in source)
            {
                if (node == null)
                {
                    continue;
                }

                if (matched.Contains(node))
                {
                    output.Add(CloneNodeShallow(node, parent));
                }

                if (node.Children.Count > 0)
                {
                    CollectFlatMatchedChildren(node.Children, matched, output, parent);
                }
            }
        }

        private static HierarchyNode CloneNodeShallow(HierarchyNode source, HierarchyNode parent)
        {
            return new HierarchyNode
            {
                Kind = source.Kind,
                Id = source.Id,
                Name = source.Name,
                GameObject = source.GameObject,
                Scene = source.Scene,
                FolderId = source.FolderId,
                TypeDisplayName = source.TypeDisplayName,
                TagDisplayName = source.TagDisplayName,
                LayerDisplayName = source.LayerDisplayName,
                TypeSearchText = source.TypeSearchText,
                Accent = source.Accent,
                Parent = parent,
            };
        }

        private enum SearchTokenKind
        {
            Name,
            Type,
            Tag,
            Layer,
            Scene,
            Active,
        }

        private readonly struct SearchToken
        {
            internal SearchTokenKind Kind { get; }
            internal string Value { get; }
            internal bool Negated { get; }

            internal SearchToken(SearchTokenKind kind, string value, bool negated)
            {
                this.Kind = kind;
                this.Value = value;
                this.Negated = negated;
            }
        }
    }
}
