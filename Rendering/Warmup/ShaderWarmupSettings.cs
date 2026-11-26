using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Saga.Rendering
{
    // code that runs before any scene has no inspector, so this asset in a Resources folder is where the warmup's collections come from
    [CreateAssetMenu(menuName = "Saga/Shader Warmup Settings")]
    public class ShaderWarmupSettings : ScriptableObject
    {
        // one per graphics API and quality level traced; a pipeline state built for D3D12 means nothing to Vulkan, so the warmup picks the one matching this run
        public List<GraphicsStateCollection> collections = new();
        // pipeline states compiled per frame; higher finishes sooner, lower keeps the main menu smoother while it runs
        [Min(1)] public int statesPerFrame = 16;
        // development builds record every state drawn that the collection didn't have, so gaps in coverage can be sent back and merged
        public bool traceCacheMisses = true;
    }
}
