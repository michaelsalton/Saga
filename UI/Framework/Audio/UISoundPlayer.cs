using System;
using Saga.Audio;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [RequireComponent(typeof(PanelRenderer))]
    [DisallowMultipleComponent]
    public class UISoundPlayer : MonoBehaviour
    {
        // overlapping sounds at once; one more steals the oldest voice
        const int VoiceCount = 4;

        [SerializeField] UISoundBank bank;
        // overrides the UI bus from the audio config; leave empty to use that
        [SerializeField] AudioMixerGroup output;
        [Tooltip("Random pitch spread on the Move sound, as a fraction either way, so scrolling a list doesn't sound mechanical.")]
        [Range(0f, 0.2f)]
        [SerializeField] float movePitchVariation = 0.04f;
        [Tooltip("Pitch of the slider tick at the bottom and top of the slider's range; it rises in between as the value does.")]
        [SerializeField] Vector2 valueStepPitchRange = new(0.85f, 1.2f);

        readonly AudioSource[] voices = new AudioSource[VoiceCount];
        readonly float[] lastPlayTimes = new float[Enum.GetValues(typeof(UICue)).Length];
        int nextVoice;
        PanelRenderer panelRenderer;
        VisualElement root;

        void Awake()
        {
            panelRenderer = GetComponent<PanelRenderer>();
            for (int i = 0; i < VoiceCount; i++)
            {
                var voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                // UI has no position in the world, so no distance falloff or panning
                voice.spatialBlend = 0f;
                voice.outputAudioMixerGroup = output != null ? output : SagaAudio.Group(AudioBus.Ui);
                // menus are open exactly while the listener is paused, so their clicks have to play through it
                voice.ignoreListenerPause = true;
                voices[i] = voice;
            }
            Array.Fill(lastPlayTimes, float.NegativeInfinity);
        }

        void OnEnable() => panelRenderer.RegisterUIReloadCallback(OnUIReload);

        void OnDisable()
        {
            panelRenderer.UnregisterUIReloadCallback(OnUIReload);
            Detach();
        }

        void OnUIReload(PanelRenderer _, VisualElement newRoot, int version)
        {
            if (newRoot == root) return;
            Detach();
            root = newRoot;
            root.RegisterCallback<UICueEvent>(OnCue);
            root.RegisterCallback<FocusInEvent>(OnFocusIn);
        }

        void Detach()
        {
            if (root == null) return;
            root.UnregisterCallback<UICueEvent>(OnCue);
            root.UnregisterCallback<FocusInEvent>(OnFocusIn);
            root = null;
        }

        void OnCue(UICueEvent cueEvent) => Play(cueEvent.Cue, cueEvent.Position);

        void OnFocusIn(FocusInEvent focusEvent)
        {
            // Focus() from code and mouse clicks carry no direction; only gamepad or keyboard navigation counts as a move
            if (focusEvent.direction == FocusChangeDirection.unspecified || focusEvent.direction == FocusChangeDirection.none) return;
            Play(UICue.Move);
        }

        // position: where a value sits in its range, 0..1, or negative for none
        void Play(UICue cue, float position = -1f)
        {
            var entry = bank != null ? bank.Find(cue) : null;
            if (entry == null) return;
            // menus run at timeScale 0, where Time.time stands still and every repeat would look too soon
            float now = Time.unscaledTime;
            if (now - lastPlayTimes[(int)cue] < entry.minimumInterval) return;
            lastPlayTimes[(int)cue] = now;
            var voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % VoiceCount;
            voice.resource = entry.sound;
            voice.volume = entry.volume;
            voice.pitch = Pitch(cue, position);
            voice.Play();
        }

        // set on every play, since the voices are shared and the last cue's pitch would otherwise carry over
        float Pitch(UICue cue, float position)
        {
            if (cue == UICue.ValueStep && position >= 0f) return Mathf.Lerp(valueStepPitchRange.x, valueStepPitchRange.y, Mathf.Clamp01(position));
            if (cue == UICue.Move) return 1f + UnityEngine.Random.Range(-movePitchVariation, movePitchVariation);
            return 1f;
        }
    }
}
