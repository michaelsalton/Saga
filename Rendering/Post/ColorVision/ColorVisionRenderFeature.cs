using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering
{
    // the colour-blindness filter from the Display settings; daltonizes the finished image so colours that look alike pull apart
    public class ColorVisionRenderFeature : ScriptableRendererFeature
    {
        [Tooltip("Assign the Hidden/Saga/ColorVision shader. The material is created and owned by the feature.")]
        [SerializeField] Shader colorVisionShader;

        Material material;
        ColorVisionPass pass;

        public override void Create()
        {
            pass = new ColorVisionPass();
            if (colorVisionShader != null)
                material = CoreUtils.CreateEngineMaterial(colorVisionShader);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null || ColorVision.Mode == ColorVisionMode.Off || ColorVision.Strength <= 0f) return;

            pass.Setup(material);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
        }
    }
}
