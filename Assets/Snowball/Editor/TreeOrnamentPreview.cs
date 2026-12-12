using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Snowball.Editor
{
    [InitializeOnLoad]
    internal static class TreeOrnamentPreview
    {
        private const string Menu = "Tools/Snowball/Preview Tree Ornaments";
        private const string DisplayKey = "Snowball.ShowTreeOrnamentPreview";

        private sealed class Ornament
        {
            public Transform Socket;
            public Transform Source;
            public Transform Model;
            public Transform Attachment;
            public Vector3 AttachmentOffset;
            public Vector3 CordEnd;
            public LineRenderer Cord;
        }

        private static readonly List<Ornament> ornaments = new();
        private static GameObject previewRoot;

        static TreeOrnamentPreview()
        {
            EditorApplication.delayCall += Rebuild;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.activeSceneChangedInEditMode += (_, _) => Rebuild();
            EditorSceneManager.sceneOpened += (_, _) => Rebuild();
            PrefabStage.prefabStageOpened += _ => Dispose();
            PrefabStage.prefabStageClosing += _ => EditorApplication.delayCall += Rebuild;
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            SceneView.duringSceneGui += ShowInScene;
        }

        [MenuItem(Menu)]
        private static void Toggle()
        {
            SessionState.SetBool(DisplayKey, !SessionState.GetBool(DisplayKey, true));
            Rebuild();
        }

        [MenuItem(Menu, true)]
        private static bool ValidateToggle()
        {
            UnityEditor.Menu.SetChecked(Menu, SessionState.GetBool(DisplayKey, true));
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                Dispose();
            else if (state == PlayModeStateChange.EnteredEditMode)
                EditorApplication.delayCall += Rebuild;
        }

        private static void Rebuild()
        {
            EditorApplication.delayCall -= Rebuild;
            Dispose();
            if (!SessionState.GetBool(DisplayKey, true) || EditorApplication.isPlayingOrWillChangePlaymode ||
                PrefabStageUtility.GetCurrentPrefabStage() != null)
                return;

            Scene scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded)
                return;
            SnowballPlayer player = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                if ((player = root.GetComponentInChildren<SnowballPlayer>(true)) != null)
                    break;
            if (player == null)
                return;

            previewRoot = PreviewObject("Tree ornament preview");
            using var references = new SerializedObject(player);
            Add(ReadTransform(references.FindProperty("ornament")), ReadTransform(references.FindProperty("ornamentSocket")));
            SerializedProperty toys = references.FindProperty("additionalOrnaments");
            SerializedProperty sockets = references.FindProperty("additionalOrnamentSockets");
            for (int i = 0; i < Mathf.Min(toys.arraySize, sockets.arraySize); i++)
                Add(ReadTransform(toys.GetArrayElementAtIndex(i)), ReadTransform(sockets.GetArrayElementAtIndex(i)));

            UpdatePreviews();
            SceneView.RepaintAll();
        }

        private static Transform ReadTransform(SerializedProperty property) => property.objectReferenceValue as Transform;

        private static void Add(Transform item, Transform socket)
        {
            if (item == null || socket == null)
                return;
            Transform model = PreviewObject(item.name).transform;
            model.SetParent(previewRoot.transform, false);
            CopyMeshes(item, model);
            var ornament = new Ornament { Socket = socket, Source = item, Model = model };
            foreach (MonoBehaviour behaviour in socket.GetComponents<MonoBehaviour>())
            {
                if (behaviour == null || behaviour.GetType().Name != "TreeOrnamentMount")
                    continue;
                using var settings = new SerializedObject(behaviour);
                ornament.Attachment = ReadTransform(settings.FindProperty("attachment"));
                ornament.AttachmentOffset = settings.FindProperty("attachmentOffset").vector3Value;
                ornament.CordEnd = settings.FindProperty("cordEnd").vector3Value;
                if (settings.FindProperty("cord").objectReferenceValue is LineRenderer cord && ornament.Attachment != null)
                {
                    ornament.Cord = model.gameObject.AddComponent<LineRenderer>();
                    ornament.Cord.sharedMaterial = cord.sharedMaterial;
                    ornament.Cord.widthMultiplier = cord.widthMultiplier;
                    ornament.Cord.positionCount = 2;
                    ornament.Cord.useWorldSpace = true;
                    ornament.Cord.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                break;
            }
            ornaments.Add(ornament);
        }

        private static void CopyMeshes(Transform source, Transform target)
        {
            if (source.TryGetComponent(out MeshFilter mesh) && source.TryGetComponent(out MeshRenderer renderer))
            {
                target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                target.gameObject.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            foreach (Transform child in source)
            {
                if (!child.gameObject.activeSelf)
                    continue;
                Transform copy = PreviewObject(child.name).transform;
                copy.SetParent(target, false);
                copy.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
                copy.localScale = child.localScale;
                CopyMeshes(child, copy);
            }
        }

        private static GameObject PreviewObject(string name) =>
            new(name) { hideFlags = HideFlags.HideAndDontSave };

        private static void UpdatePreviews()
        {
            foreach (Ornament ornament in ornaments)
            {
                if (ornament.Socket == null || ornament.Source == null || ornament.Model == null)
                    continue;
                Transform socket = ornament.Socket;
                ornament.Model.SetPositionAndRotation(socket.position, socket.rotation);
                ornament.Model.localScale = Vector3.Scale(socket.lossyScale, ornament.Source.localScale);
                if (ornament.Cord != null && ornament.Attachment != null)
                {
                    Transform anchor = ornament.Attachment;
                    ornament.Cord.SetPosition(0, anchor.position + anchor.rotation * ornament.AttachmentOffset);
                    ornament.Cord.SetPosition(1, socket.position + socket.rotation * ornament.CordEnd);
                }
            }
        }

        private static void ShowInScene(SceneView view)
        {
            if (previewRoot == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            UpdatePreviews();
            using var drawing = new Handles.DrawingScope(new Color(.48f, .84f, .88f, .8f));
            foreach (Ornament ornament in ornaments)
            {
                Transform socket = ornament.Socket;
                if (socket == null || Selection.activeTransform == socket)
                    continue;
                float size = HandleUtility.GetHandleSize(socket.position);
                if (Handles.Button(socket.position, Quaternion.identity, size * .028f, size * .075f, Handles.DotHandleCap))
                    Selection.activeTransform = socket;
            }
        }

        private static void Dispose()
        {
            ornaments.Clear();
            if (previewRoot != null)
                Object.DestroyImmediate(previewRoot);
            previewRoot = null;
        }
    }
}
