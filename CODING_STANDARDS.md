# C# Coding Standards

本プロジェクトのC#コーディング規約。コードレビュー・新規実装時の基準として使用する。

---

## 1. 命名規則

| 対象 | スタイル | 例 |
|------|----------|-----|
| private フィールド | `camelCase` | `light`, `version` |
| SerializeField | `camelCase` | `lightLambertStrength` |
| static readonly フィールド | `PascalCase` | `BaseColor`, `EmissionColor` |
| const | `PascalCase` | `SpacesPerIndent`, `ConfigGuid` |
| プロパティ | `PascalCase` | `LightLambertStrength` |
| メソッド | `PascalCase` | `UpdateAreaLightEmissiveMesh` |
| クラス / struct | `PascalCase` | `ITS2AdditionalLightData` |
| インターフェース | `I` + `PascalCase` | `IShaderPropertyGenerator` |
| enum / enum値 | `PascalCase` | `AOVBuffers.FinalOutput` |
| ローカル変数 | `camelCase` | `meshFilter`, `cmd` |
| ループカウンタ | 短縮名 | `i`, `j` |

**例外**: Shader Property IDなど定数的に使うstatic readonlyは `PascalCase`:
```csharp
private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
```

---

## 2. アクセス修飾子

- **`private` は常に明示する**（暗黙にしない）
- **`sealed`** を積極的に使う（継承しないクラスには必ず付ける）
- **`internal`** をEditor専用クラスやパッケージ内部クラスに使う
- **`readonly`** を変更しないフィールドに付ける

```csharp
internal sealed class ShaderPropertyExtractor
{
    private readonly ShaderPropertyManager propertyManager = new();
}
```

---

## 3. `this.` の使用

**常に使用する。** フィールド・プロパティ・メソッド呼び出しすべてに `this.` を付ける。

```csharp
// OK
this.serializedObject.Update();
this.aovConfigsList?.DoLayoutList();
this.SetupReorderableList();

// NG
serializedObject.Update();
aovConfigsList?.DoLayoutList();
```

---

## 4. フォーマット

### ブレーススタイル: Allman

```csharp
public void OnGUI()
{
    if (condition)
    {
        DoSomething();
    }
}
```

### インデント: スペース4つ

### 空行
- メソッド間に1行
- クラスメンバーのセクション間に1行
- using群とnamespace間に1行

---

## 5. `var` vs 明示的型

**`var` を優先する。** 型が明白な場合、LINQ結果、ローカルキャッシュ変数に使う。

```csharp
// var を使う
var meshFilter = this.gameObject.AddComponent<MeshFilter>();
var properties = list.Where(p => p.IsValid).ToList();
for (var i = 0; i < count; i++)

// 明示的型を使う場面: 型が不明瞭な場合
Material material = target as Material;
```

---

## 6. Null処理

優先度順に使い分ける:

```csharp
// 1. Null条件演算子 + Null合体演算子
var strength = additionalLightData?.LightLambertStrength ?? 1.0f;

// 2. セーフナビゲーション
this.aovConfigsList?.DoLayoutList();

// 3. TryGetComponent（GetComponentより優先）
if (gameObject.TryGetComponent<MeshRenderer>(out var r)) { ... }

// 4. 早期リターン / throw
if (material == null) throw new ArgumentNullException(nameof(material));
if (string.IsNullOrEmpty(path)) return;
```

**重要: `== null` / `!= null` を使う。`is null` / `is not null` は使わない。**
`UnityEngine.Object` はカスタム等値演算子を持ち、破棄済みオブジェクトを `null` として扱う。
`is null` はこの演算子をバイパスするため、Unity プロジェクトでは全てのnullチェックに `== null` を使う。

---

## 7. 文字列

**補間を優先する。** 連結・`string.Format` は使わない。

```csharp
// OK
Debug.Log($"Generated {this.DisplayName} at: {outputPath}");

// NG
Debug.Log("Generated " + this.DisplayName + " at: " + outputPath);
```

**Null/Emptyチェック**: `string.IsNullOrEmpty()` を使う。

---

## 8. LINQ

**メソッド構文を使う。** クエリ構文は使わない。

```csharp
// OK
var result = config.shaders.FirstOrDefault(s => s.shaderName == name);
var valid = globalTextures.Any(p => p.Name == tex.name);

// NG
var result = from s in config.shaders where s.shaderName == name select s;
```

---

## 9. モダンC#構文

積極的に使用する:

```csharp
// switch式
var dimension = type switch
{
    ShaderPropertyType.Color => 4,
    ShaderPropertyType.Vector => 4,
    _ => 1
};

// パターンマッチング
if (this.lightShape is ITS2LightType.Rectangle or ITS2LightType.Tube)

// expression body（単純な1行の場合）
public string DisplayName => "ShaderProperty";

// record型（データ構造に）
internal record ShaderProperty(ShaderPropertyType Type, string Name);

// ターゲット型new
private readonly Dictionary<int, RTHandle> previewHandles = new();
```

---

## 10. コレクション初期化

```csharp
// オブジェクト初期化子
var config = new GlobalTexturesConfigData
{
    shaderName = "ITS2/ToonLit",
    globalTextures = new List<GlobalTextureDefinition> { ... }
};

// 配列初期化子
private readonly AOVBuffers[] commonAOVs = { AOVBuffers.FinalOutput, AOVBuffers.Normals };
```

---

## 11. using / IDisposable

```csharp
// usingステートメント（スコープが明確な場合）
using (new EditorGUILayout.HorizontalScope())
{
    GUILayout.Button("Apply");
}

// using宣言（メソッド末尾まで有効な場合）
using var scope = new BlockScope(sb, header);
```

---

## 12. コメント / ドキュメント

### XML Doc（公開API・英語）
```csharp
/// <summary>
/// Extracts shader properties from the target shader.
/// </summary>
/// <param name="targetShader">The shader to extract properties from.</param>
/// <returns>A list of extracted shader properties.</returns>
```

### インラインコメント（日本語OK）
```csharp
// テクスチャの有無で _NORMALMAP キーワードを制御
if (material.GetTexture(ShaderProperty.NormalMap) != null)
{
    material.EnableKeyword("_NORMALMAP");
}
```

### ルール
- 公開APIにはXML Docを付ける（英語）
- 実装詳細のインラインコメントは日本語OK
- 自明なコードにコメントは不要

---

## 13. Unity固有パターン

### 属性の書き方
```csharp
// クラス属性: 1行ずつ縦積み
[DisallowMultipleComponent]
[RequireComponent(typeof(Light))]
[ExecuteAlways]
public sealed class ITS2AdditionalLightData : MonoBehaviour

// フィールド属性: 同一行
[SerializeField] private int version = 1;
[SerializeField, Range(0f, 1f)] private float lightLambertStrength = 1;
[SerializeField, ColorUsage(false)] private Color color = Color.white;
```

### 条件コンパイル
```csharp
#if UNITY_EDITOR
    private void OnDrawGizmosSelected() { ... }
#endif
```

---

## 14. ファイル構成

### usingの順序
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

using IsuzuToonShader2.Editor.Utilities;
```

1. `System` 系
2. 空行
3. `UnityEngine` / `UnityEditor` 系
4. 空行
5. プロジェクト固有

### クラスメンバーの順序
1. static フィールド / const
2. private フィールド
3. SerializeField フィールド
4. プロパティ
5. コンストラクタ
6. public メソッド
7. private メソッド
8. `#if UNITY_EDITOR` ブロック
9. ネストクラス

### リージョン
論理的なグルーピングに使用:
```csharp
#region Draw Methods
    private void DrawSurfaceOptions(Material material) { ... }
#endregion
```

---

## 15. 禁止事項

- `DrawShaderProperty` 内で `EditorGUILayout.Space()` / `LabelField()` を使わない
- 暗黙の `private` （必ず明示する）
- `string.Format` による文字列構築（`$""` を使う）
- LINQ クエリ構文
- `GetComponent` の多用（`TryGetComponent` を優先）
- 不要な `#ifndef` ガード（一箇所にのみ定義を残す）
