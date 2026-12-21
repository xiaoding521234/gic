using System.Text;
using UnityEditor;
using UnityEngine;

namespace GIC.Editor
{
    /// <summary>战斗音乐导入配置自检，确保 BGM 后台加载且不在导入时预载。</summary>
    public static class BattleMusicImportSelfTest
    {
        private static readonly string[] MusicPaths =
        {
            "Assets/Resources/Audios/Battle/mondstadt_wilds_battle_0.ogg",
            "Assets/Resources/Audios/Battle/mondstadt_wilds_battle_1.ogg",
            "Assets/Resources/Audios/Battle/mondstadt_wilds_battle_2.ogg",
            "Assets/Resources/Audios/Battle/columbina.ogg",
        };

        [MenuItem("Tools/TG/战斗音乐导入配置自检")]
        public static void MenuRun()
        {
            var summary = Run();
            Debug.Log(summary);
            EditorUtility.DisplayDialog("战斗音乐导入配置自检", summary, "确定");
        }

        public static string Run()
        {
            var result = new StringBuilder();
            int failed = 0;
            foreach (string path in MusicPaths)
            {
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                bool exists = importer != null;
                bool background = exists && importer.loadInBackground;
                bool notPreloaded = exists && !importer.defaultSampleSettings.preloadAudioData;
                bool passed = exists && background && notPreloaded;
                if (!passed) failed++;
                result.AppendLine($"{(passed ? "PASS" : "FAIL")} {path}: exists={exists}, loadInBackground={background}, preloadAudioData={!notPreloaded}, loadType={(exists ? importer.defaultSampleSettings.loadType.ToString() : "unknown")}");
            }
            result.Insert(0, failed == 0 ? "[战斗音乐导入配置自检] PASS\n" : $"[战斗音乐导入配置自检] FAIL {failed}/{MusicPaths.Length}\n");
            return result.ToString();
        }
    }
}
