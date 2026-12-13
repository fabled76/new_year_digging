using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Snowball.Editor
{
    [CustomEditor(typeof(SnowballHud))]
    internal sealed class SnowballHudEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Preview Gameplay HUD"))
                    Show(SnowballHud.EditPreview.Gameplay);
                if (GUILayout.Button("Preview Garland Prompt"))
                    Show(SnowballHud.EditPreview.Garland);
                if (GUILayout.Button("Preview Night Results"))
                    Show(SnowballHud.EditPreview.NightResults);
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }

        private void Show(SnowballHud.EditPreview preview)
        {
            var hud = (SnowballHud)target;
            Undo.RegisterFullObjectHierarchyUndo(hud.gameObject, "Preview Snowball HUD");
            Canvas.ForceUpdateCanvases();
            hud.ShowEditPreview(preview);
            EditorSceneManager.MarkSceneDirty(hud.gameObject.scene);
            SceneView.RepaintAll();
        }
    }
}
