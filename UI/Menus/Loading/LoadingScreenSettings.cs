using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // code that runs before any scene has no inspector, so this asset is where the cover's references come from
    [CreateAssetMenu(menuName = "Saga/Loading Screen Settings")]
    public class LoadingScreenSettings : ScriptableObject
    {
        // needs a higher sort order than the game UI's panel, or the cover draws underneath it
        public PanelSettings panelSettings;
        public VisualTreeAsset template;
        public LoadingTips tips;
        public float fadeDuration = 0.3f;
        public float spinDegreesPerSecond = 360f;
        // radians per second fed to the prompt's sine; 3 is roughly one breath every two seconds
        public float promptPulseSpeed = 3f;
    }
}
