using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameFlow.Dialogue
{
    /// <summary>
    /// Plays a dialogue sequence after chosen waves of a WaveEncounter and holds the encounter until it finishes:
    /// wave cleared -> its dialogue plays once -> dialogue finishes -> next wave starts (after its usual delay).
    /// After the last wave (and its dialogue, if any) the encounter completes and the next scene fades in.
    /// Restarting the encounter during a dialogue (R in the demo) cancels it and unpauses, so the level starts fresh.
    /// </summary>
    public class WaveDialogueDirector : MonoBehaviour
    {
        [Serializable]
        public class WaveDialogue
        {
            [Tooltip("Wave the dialogue follows (1 = first wave).")]
            public int afterWave = 1;
            public DialogueSequence sequence;
        }

        [SerializeField] private WaveEncounter encounter;
        [SerializeField] private List<WaveDialogue> dialogues = new List<WaveDialogue>();

        [Header("Gameplay Pause")]
        [Tooltip("Disabled while a dialogue that pauses gameplay is showing (e.g. the player ship, so Space does not fire).")]
        [SerializeField] private Behaviour[] gameplayBehavioursToPause;

        [Tooltip("HUD whose bottom controls bar is hidden while a dialogue is open. Found in the scene if left empty.")]
        [SerializeField] private EncounterDebugHUD hud;

        [Header("After the last wave")]
        [Tooltip("Scene loaded (with a fade) once the encounter completes. Leave blank to stay in this scene.")]
        [SerializeField] private string nextSceneName = "DebriefingScene";
        [SerializeField] private float fadeDuration = 0.5f;

        private readonly HashSet<int> played = new HashSet<int>();
        private readonly List<Behaviour> disabled = new List<Behaviour>();
        private DialogueSequence current;
        private bool paused;
        private float previousTimeScale = 1f;

        public bool IsPlaying => current != null;
        public DialogueSequence Current => current;

        void OnEnable()
        {
            if (encounter == null)
            {
                return;
            }
            encounter.onWaveStarted.AddListener(HandleWaveStarted);
            encounter.onWaveCleared.AddListener(HandleWaveCleared);
            encounter.onEncounterCompleted.AddListener(HandleCompleted);
        }

        void OnDisable()
        {
            if (encounter != null)
            {
                encounter.onWaveStarted.RemoveListener(HandleWaveStarted);
                encounter.onWaveCleared.RemoveListener(HandleWaveCleared);
                encounter.onEncounterCompleted.RemoveListener(HandleCompleted);
            }
            Cancel();
        }

        void Update()
        {
            // The encounter clears its hold when it is restarted or stopped: drop the dialogue with it.
            if (current != null && (encounter == null || !encounter.HoldAfterWave))
            {
                Cancel();
            }
        }

        private void HandleWaveStarted(int waveIndex)
        {
            if (waveIndex == 0)
            {
                played.Clear(); // a fresh run (start or restart) plays every dialogue again, once
            }
        }

        private void HandleWaveCleared(int waveIndex)
        {
            int wave = waveIndex + 1;
            DialogueSequence sequence = SequenceAfter(wave);
            if (sequence == null || played.Contains(wave) || DialogueManager.Instance == null)
            {
                if (sequence != null && DialogueManager.Instance == null)
                {
                    Debug.LogWarning("[WaveDialogueDirector] No DialogueManager in the scene; skipping the dialogue.", this);
                }
                return;
            }
            played.Add(wave);
            current = sequence;
            encounter.HoldAfterWave = true;
            SetControlsBarVisible(false); // the dialogue box sits where the controls bar is
            if (sequence.pauseGameplay)
            {
                SetPaused(true);
            }
            DialogueManager.Instance.OnDialogueEnded += HandleDialogueEnded;
            DialogueManager.Instance.StartSequence(sequence);
            Debug.Log($"[WaveDialogueDirector] Wave {wave} cleared: playing '{sequence.name}'.", this);
        }

        private void HandleDialogueEnded(DialogueSequence finished)
        {
            if (finished != current)
            {
                return;
            }
            Debug.Log($"[WaveDialogueDirector] '{finished.name}' finished; resuming the encounter.", this);
            Finish();
            if (encounter != null)
            {
                encounter.HoldAfterWave = false; // next wave (or encounter completion) continues
            }
        }

        private void HandleCompleted()
        {
            if (string.IsNullOrWhiteSpace(nextSceneName))
            {
                return;
            }
            if (SceneTransitionFader.Instance != null)
            {
                Debug.Log($"[WaveDialogueDirector] Encounter complete: fading to '{nextSceneName}'.", this);
                SceneTransitionFader.Instance.FadeToScene(nextSceneName, fadeDuration);
            }
            else
            {
                Debug.LogWarning("[WaveDialogueDirector] SceneTransitionFader.Instance is missing; not loading the next scene.", this);
            }
        }

        // Drops the current dialogue without resuming the encounter (it was restarted or stopped).
        private void Cancel()
        {
            if (current == null)
            {
                return;
            }
            Debug.Log($"[WaveDialogueDirector] Encounter restarted during '{current.name}': dialogue cleared.", this);
            if (DialogueManager.Instance != null)
            {
                DialogueManager.Instance.CancelSequence();
            }
            Finish();
        }

        private void Finish()
        {
            if (DialogueManager.Instance != null)
            {
                DialogueManager.Instance.OnDialogueEnded -= HandleDialogueEnded;
            }
            current = null;
            SetPaused(false);
            SetControlsBarVisible(true); // back when gameplay resumes, or when R restarts the level
        }

        private void SetControlsBarVisible(bool visible)
        {
            if (hud == null)
            {
                hud = FindAnyObjectByType<EncounterDebugHUD>();
            }
            if (hud != null)
            {
                hud.SetControlsVisible(visible);
            }
        }

        private DialogueSequence SequenceAfter(int wave)
        {
            foreach (WaveDialogue d in dialogues)
            {
                if (d != null && d.afterWave == wave && d.sequence != null)
                {
                    return d.sequence;
                }
            }
            return null;
        }

        private void SetPaused(bool pause)
        {
            if (pause == paused)
            {
                return;
            }
            paused = pause;
            if (pause && gameplayBehavioursToPause != null)
            {
                // Only switch off what is on now, and later switch back on only those.
                foreach (Behaviour behaviour in gameplayBehavioursToPause)
                {
                    if (behaviour != null && behaviour.enabled)
                    {
                        behaviour.enabled = false;
                        disabled.Add(behaviour);
                    }
                }
            }
            else if (!pause)
            {
                foreach (Behaviour behaviour in disabled)
                {
                    if (behaviour != null)
                    {
                        behaviour.enabled = true;
                    }
                }
                disabled.Clear();
            }
            if (pause)
            {
                previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = previousTimeScale;
            }
        }
    }
}
