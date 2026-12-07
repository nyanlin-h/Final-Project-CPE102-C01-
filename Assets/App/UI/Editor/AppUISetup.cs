using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace KMUTT.App.EditorTools
{
    /// <summary>
    /// One-click setup for the Figma UI (KMUTT/App UI/Run Setup). Safe to run again: it only creates what is missing
    /// and re-applies import settings.
    ///  1. Image import settings for Assets/App/UI/Images (UI sprites, no mipmaps, no power-of-two scaling)
    ///  2. Dynamic SDF font assets for Inter / Work Sans, with Noto Sans Symbols 2 as fallback for ✦ ✕ ✓
    ///  3. Panel settings (393 × 852 reference, the Figma frame size) + runtime theme
    ///  4. An "AppUI" object in the open scene with a UIDocument and the AppUI component
    /// </summary>
    public static class AppUISetup
    {
        const string Root = "Assets/App/UI";
        const string Images = Root + "/Images";
        const string Fonts = Root + "/Fonts";
        const string Settings = Root + "/Settings";

        static readonly string[] FontFiles = { "Inter-Regular", "Inter-Medium", "Inter-SemiBold", "Inter-Bold", "WorkSans-Regular" };
        const string SymbolFont = "NotoSansSymbols2-Regular";

        [MenuItem("KMUTT/App UI/Run Setup")]
        public static void RunAll()
        {
            ConfigureImages();
            var fonts = CreateFontAssets();
            var panel = CreatePanelSettings(fonts);
            AddToScene(panel);
            AssetDatabase.SaveAssets();
            Debug.Log("[AppUI] Setup done");
        }

        [MenuItem("KMUTT/App UI/1 Configure Images")]
        public static void ConfigureImages()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Images }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter ti) continue;
                bool photo = Path.GetFileName(path).StartsWith("photo_") || path.EndsWith("route_preview_illustration.png");
                bool changed = ti.textureType != TextureImporterType.Sprite || ti.mipmapEnabled;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 2048;
                // Icons stay sharp and banding-free uncompressed; they are small. Photos are compressed.
                ti.textureCompression = photo ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
                if (changed) Debug.Log($"[AppUI] Configured {path}");
            }
        }

        [MenuItem("KMUTT/App UI/2 Create Font Assets")]
        public static Dictionary<string, FontAsset> CreateFontAssets()
        {
            var result = new Dictionary<string, FontAsset>();
            FontAsset symbols = GetOrCreateFont(SymbolFont, null);
            result[SymbolFont] = symbols;
            foreach (var f in FontFiles) result[f] = GetOrCreateFont(f, symbols);
            return result;
        }

        static FontAsset GetOrCreateFont(string file, FontAsset fallback)
        {
            string assetPath = $"{Fonts}/{file}_SDF.asset";
            var fa = AssetDatabase.LoadAssetAtPath<FontAsset>(assetPath);
            if (fa == null)
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>($"{Fonts}/{file}.ttf");
                if (font == null) { Debug.LogError($"[AppUI] Missing {Fonts}/{file}.ttf"); return null; }
                fa = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
                fa.name = $"{file}_SDF";
                AssetDatabase.CreateAsset(fa, assetPath);
                fa.atlasTextures[0].name = $"{file} Atlas";
                AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
                fa.material.name = $"{file} Material";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
            }
            // Keep the committed asset small: glyphs are added at runtime and wiped before each build.
            var so = new SerializedObject(fa);
            var clear = so.FindProperty("m_ClearDynamicDataOnBuild");
            if (clear != null) { clear.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); }
            if (fallback != null && (fa.fallbackFontAssetTable == null || !fa.fallbackFontAssetTable.Contains(fallback)))
            {
                fa.fallbackFontAssetTable = new List<FontAsset> { fallback };
            }
            EditorUtility.SetDirty(fa);
            return fa;
        }

        [MenuItem("KMUTT/App UI/3 Create Panel Settings")]
        public static void CreatePanelSettingsMenu() => CreatePanelSettings(CreateFontAssets());

        static PanelSettings CreatePanelSettings(Dictionary<string, FontAsset> fonts)
        {
            Directory.CreateDirectory(Settings);

            string themePath = $"{Settings}/AppTheme.tss";
            if (!File.Exists(themePath))
            {
                File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(themePath);
            }
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);

            string textPath = $"{Settings}/AppTextSettings.asset";
            var text = AssetDatabase.LoadAssetAtPath<PanelTextSettings>(textPath);
            if (text == null)
            {
                text = ScriptableObject.CreateInstance<PanelTextSettings>();
                AssetDatabase.CreateAsset(text, textPath);
            }
            text.defaultFontAsset = fonts["Inter-Regular"];
            text.fallbackFontAssets = new List<FontAsset> { fonts[SymbolFont] };
            EditorUtility.SetDirty(text);

            string panelPath = $"{Settings}/AppPanelSettings.asset";
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, panelPath);
            }
            panel.themeStyleSheet = theme;
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(393, 852);   // Figma frame
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0f;                                         // match width: the design is laid out on a 393-wide grid
            panel.clearColor = false;                                 // the AR camera image shows through
            panel.sortingOrder = 10;
            var pso = new SerializedObject(panel);
            var ts = pso.FindProperty("m_TextSettings");
            if (ts != null) { ts.objectReferenceValue = text; pso.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(panel);
            return panel;
        }

        [MenuItem("KMUTT/App UI/4 Add AppUI To Open Scene")]
        public static void AddToSceneMenu() => AddToScene(AssetDatabase.LoadAssetAtPath<PanelSettings>($"{Settings}/AppPanelSettings.asset"));

        static void AddToScene(PanelSettings panel)
        {
            var existing = Object.FindFirstObjectByType<AppUI>(FindObjectsInactive.Include);
            GameObject go = existing != null ? existing.gameObject : new GameObject("AppUI");
            var doc = go.GetComponent<UIDocument>() ?? go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"{Root}/Screens/App.uxml");
            if (existing == null) go.AddComponent<AppUI>();
            EditorSceneManager.MarkSceneDirty(go.scene);
            EditorSceneManager.SaveScene(go.scene);
        }
    }
}
