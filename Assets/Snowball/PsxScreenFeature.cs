using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Snowball
{
    public sealed class PsxScreenFeature : FullScreenPassRendererFeature
    {
        private static readonly int ScreenParameters = Shader.PropertyToID("_PsxScreenParameters");
        private static readonly int DitherPixelSize = Shader.PropertyToID("_DitherPixelSize");

        [SerializeField] private Shader screenShader;
        private Material screenMaterial;

        public override void Create()
        {
            CoreUtils.Destroy(screenMaterial);
            screenMaterial = screenShader != null ? CoreUtils.CreateEngineMaterial(screenShader) : null;
            passMaterial = screenMaterial;
            base.Create();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var cameraData = renderingData.cameraData;
            if (screenMaterial == null || cameraData.renderType != CameraRenderType.Base ||
                (cameraData.cameraType != CameraType.Game && cameraData.cameraType != CameraType.SceneView))
                return;

            var settings = PsxScreenSettings.ForCamera(cameraData.camera);
            if (settings == null)
                return;

            screenMaterial.SetVector(ScreenParameters, settings.ScreenParameters);
            screenMaterial.SetFloat(DitherPixelSize, settings.DitherPixelSize);
            base.AddRenderPasses(renderer, ref renderingData);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            CoreUtils.Destroy(screenMaterial);
        }
    }
}
