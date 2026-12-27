#if UNITY_EDITOR
#nullable enable
using System;
using Chubiki.UnityBridge;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Chubiki.Editor
{
    /// <summary>
    /// Автоматически импортирует спрайты главного игрока (playerstand.png / playergo.png) как чёткий
    /// пиксель-арт с PPU = 24, чтобы персонаж совпадал по масштабу с Чубиками и коллайдером Player.
    /// </summary>
    public class ChubikiPlayerSpriteImporter : AssetPostprocessor
    {
        private const string StandPath = "Assets/Resources/Sprites/playerstand.png";
        private const string GoPath = "Assets/Resources/Sprites/playergo.png";
        private const float TargetPixelsPerUnit = 24f;

        private void OnPreprocessTexture()
        {
            if (!IsPlayerSpritePath(assetPath)) return;
            if (assetImporter is not TextureImporter importer) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = TargetPixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
        }

        [MenuItem("Tools/Chubiki Setup/Apply Player Sprites")]
        public static void ApplyPlayerSpritesToScene()
        {
            AssetDatabase.ImportAsset(StandPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(GoPath, ImportAssetOptions.ForceUpdate);

            Sprite? standSprite = AssetDatabase.LoadAssetAtPath<Sprite>(StandPath);
            Sprite? goSprite = AssetDatabase.LoadAssetAtPath<Sprite>(GoPath);
            if (standSprite == null)
            {
                Debug.LogError($"[ChubikiSetup] Не найден спрайт {StandPath}!");
                return;
            }

            GameObject? playerGo = GameObject.Find("Player");
            if (playerGo == null)
            {
                Debug.LogError("[ChubikiSetup] На активной сцене не найден объект Player!");
                return;
            }

            SpriteRenderer? sr = playerGo.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                Undo.RecordObject(sr, "Apply Player Stand Sprite");
                sr.sprite = standSprite;
                EditorUtility.SetDirty(sr);
            }

            PlayerMovement2D? movement = playerGo.GetComponent<PlayerMovement2D>();
            if (movement != null)
            {
                var so = new SerializedObject(movement);
                so.FindProperty("standSprite").objectReferenceValue = standSprite;
                so.FindProperty("goSprite").objectReferenceValue = goSprite;
                so.FindProperty("spriteRenderer").objectReferenceValue = sr;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(movement);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Спрайты игрока (playerstand / playergo) применены к Player и сохранены в сцене!");
        }

        private static bool IsPlayerSpritePath(string path) =>
            path.Equals(StandPath, StringComparison.OrdinalIgnoreCase) ||
            path.Equals(GoPath, StringComparison.OrdinalIgnoreCase);
    }
}
#endif

