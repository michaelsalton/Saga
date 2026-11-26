using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Saga.World
{
    public class UnderwaterRenderFeature : ScriptableRendererFeature
    {
        [Tooltip("Assign the Saga/Underwater shader. The material is created and owned by the feature.")]
        [SerializeField] Shader underwaterShader;

        [Tooltip("When the water volume is applied. Before post-processing, so bloom and tonemapping treat the fogged colour like any other light.")]
        [SerializeField] RenderPassEvent injectionPoint = RenderPassEvent.BeforeRenderingPostProcessing;

        Material material;
        UnderwaterPass pass;

        public override void Create()
        {
            pass = new UnderwaterPass();
            if (underwaterShader != null)
                material = CoreUtils.CreateEngineMaterial(underwaterShader);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null) return;

            pass.renderPassEvent = injectionPoint;
            pass.Setup(material);
            // the pass rebuilds each pixel's world position from depth
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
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
