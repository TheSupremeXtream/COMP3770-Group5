using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace GameFlow.Dialogue
{
    public class MarsCutsceneTrigger : MonoBehaviour
    {
        [Header("Cutscene Sequence")]
        [SerializeField] private DialogueSequence sequence;
        [SerializeField] private bool playOnce = true;
        [SerializeField] private bool playOnStart = false;
        [SerializeField] private float startDelay = 0.25f;

        [Header("Gameplay Pause & Events")]
        [Tooltip("Optional gameplay objects (player controller, spawners, rail movement) to disable while paused.")]
        [SerializeField] private Behaviour[] gameplayBehavioursToPause;
        [SerializeField] private UnityEvent onCutsceneStarted;
        [SerializeField] private UnityEvent onCutsceneEnded;

        [Header("Optional Exit Transition")]
        [SerializeField] private bool fadeToNextSceneOnComplete = false;
        [SerializeField] private string nextSceneName = "";
        [SerializeField] private float fadeDuration = 0.5f;

        private bool _hasPlayed;
        private bool _isListening;
        private float _previousTimeScale = 1f;

        private IEnumerator Start()
        {
            if (!playOnStart) yield break;

            if (startDelay > 0f)
            {
                yield return new WaitForSecondsRealtime(startDelay);
            }

            PlayCutscene();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            PlayCutscene();
        }

        public void PlayCutscene()
        {
            if (playOnce && _hasPlayed) return;

            if (DialogueManager.Instance == null)
            {
                Debug.LogWarning("[MarsCutsceneTrigger] DialogueManager.Instance is missing.");
                return;
            }

            if (sequence == null)
            {
                Debug.LogWarning("[MarsCutsceneTrigger] Sequence is not assigned.");
                return;
            }

            _hasPlayed = true;
            onCutsceneStarted?.Invoke();

            if (sequence.pauseGameplay)
            {
                SetGameplayPaused(true);
            }

            DialogueManager.Instance.OnDialogueEnded += HandleDialogueEnded;
            _isListening = true;
            DialogueManager.Instance.StartSequence(sequence);
        }

        private void HandleDialogueEnded(DialogueSequence finishedSequence)
        {
            if (finishedSequence != sequence) return;

            if (_isListening && DialogueManager.Instance != null)
            {
                DialogueManager.Instance.OnDialogueEnded -= HandleDialogueEnded;
                _isListening = false;
            }

            if (sequence.pauseGameplay)
            {
                SetGameplayPaused(false);
            }

            onCutsceneEnded?.Invoke();

            if (fadeToNextSceneOnComplete && !string.IsNullOrWhiteSpace(nextSceneName))
            {
                if (SceneTransitionFader.Instance != null)
                {
                    SceneTransitionFader.Instance.FadeToScene(nextSceneName, fadeDuration);
                }
                else
                {
                    Debug.LogWarning("[MarsCutsceneTrigger] SceneTransitionFader.Instance is missing.");
                }
            }
        }

        private void SetGameplayPaused(bool paused)
        {
            if (gameplayBehavioursToPause != null)
            {
                foreach (Behaviour behaviour in gameplayBehavioursToPause)
                {
                    if (behaviour != null)
                    {
                        behaviour.enabled = !paused;
                    }
                }
            }

            // Keep timeScale at 1 if DialogueManager uses unscaled waits, or pause world time if needed.
            if (paused)
            {
                _previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
            }
            else
            {
                Time.timeScale = _previousTimeScale > 0f ? _previousTimeScale : 1f;
            }
        }

        private void OnDestroy()
        {
            if (_isListening && DialogueManager.Instance != null)
            {
                DialogueManager.Instance.OnDialogueEnded -= HandleDialogueEnded;
            }

            if (Time.timeScale == 0f)
            {
                Time.timeScale = _previousTimeScale > 0f ? _previousTimeScale : 1f;
            }
        }
    }
}