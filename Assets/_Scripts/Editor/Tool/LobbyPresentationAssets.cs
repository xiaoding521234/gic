using System.Collections.Generic;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace GIC.Editor
{
    /// <summary>导入后把小型联机控件素材补入公共图集；背景大图保留独立纹理。</summary>
    [InitializeOnLoad]
    public static class LobbyPresentationAssets
    {
        internal const string ArtDirectory = "Assets/Resources/UI/Lobby";
        internal const string AtlasPath = "Assets/SpriteAtlases/UICommon.spriteatlas";

        static LobbyPresentationAssets()
        {
            EditorApplication.delayCall += InstallWhenReady;
        }

        private static void InstallWhenReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += InstallWhenReady;
                return;
            }
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Install();
        }

        [MenuItem("Tools/TG/联机界面/补齐控件图集")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AtlasPath);
            if (atlas == null) return;
            var included = new HashSet<Object>(atlas.GetPackables());
            var missing = new List<Object>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArtDirectory }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/backdrop.png") || path.EndsWith("/header_constellation.png")
                    || path.EndsWith("/room_header.png") || path.EndsWith("/room_stardust.png")) continue;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture != null && !included.Contains(texture)) missing.Add(texture);
            }
            if (missing.Count == 0) return;
            atlas.Add(missing.ToArray());
            EditorUtility.SetDirty(atlas);
            AssetDatabase.SaveAssets();
        }
    }
}
