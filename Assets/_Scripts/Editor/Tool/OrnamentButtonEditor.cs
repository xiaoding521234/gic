using GIC.UI;
using UnityEditor;
using UnityEditor.UI;

namespace GIC.Editor
{
    [CustomEditor(typeof(OrnamentButton)), CanEditMultipleObjects]
    public sealed class OrnamentButtonEditor : ButtonEditor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            serializedObject.Update();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("前景状态", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("foregroundGraphics"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("foregroundColors"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("accentGraphics"), true);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("accentColors"), true);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
