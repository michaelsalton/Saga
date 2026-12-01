using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Saga.Rendering.Editor
{
    // a single GameObject carrying the projector, aimed straight down; DropToGround and Saga's scatters see the projector and align its -Z to the surface normal
    static class SagaDecalMenu
    {
        // half a metre straddling the surface: room for uneven ground, shallow enough that feet and grass passing over rarely enter the box
        static readonly Vector3 DefaultSize = new Vector3(1f, 1f, 0.5f);

        [MenuItem("GameObject/Saga/Decal", false, 20)]
        static void CreateDecal(MenuCommand command)
        {
            var decal = new GameObject("Decal");
            var parent = command.context as GameObject;
            if (parent != null) GameObjectUtility.SetParentAndAlign(decal, parent);
            else if (SceneView.lastActiveSceneView != null) decal.transform.position = SceneView.lastActiveSceneView.pivot;
            decal.transform.rotation = SagaDecalOrientation.FromUpright(Quaternion.identity);

            var projector = decal.AddComponent<DecalProjector>();
            // centred on the pivot, so the box reaches above and below the surface; a box starting exactly on it would clip half the pixels to depth noise
            projector.pivot = Vector3.zero;
            projector.size = DefaultSize;

            Undo.RegisterCreatedObjectUndo(decal, "Create Decal");
            Selection.activeObject = decal;
        }
    }
}
