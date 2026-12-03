using System.Collections;
using UnityEngine;

namespace GameFlow.Dialogue
{
    public class OpeningCutsceneController : MonoBehaviour
    {
        [Header("Cutscene Setup")]
        [SerializeField] private DialogueSequence openingSequence;
        [SerializeField] private float startDelay = 0.25f;

        [Header("Fallback Transition (If Sequence Next Scene Is Blank)")]
        [SerializeField] private string fallbackNextScene = "MarsOrbitLevel";
        [SerializeField] private float fadeDuration = 0.5f;

        private bool _subscribed;

        private IEnumerator Start()
        {
            if (startDelay > 0f)
            {
                yield return new WaitForSecondsRealtime(startDelay);
            }

            if (DialogueManager.Instance == null)
            {
                Debug.LogWarning("[OpeningCutsceneController] DialogueManager.Instance is missing.");
                yield break;
            }

            if (openingSequence == null)
            {
                Debug.LogWarning("[OpeningCutsceneController] Opening Sequence is not assigned.");
                yield break;
            }

            DialogueManager.Instance.OnDialogueEnded += HandleDialogueEnded;
            _subscribed = true;
            DialogueManager.Instance.StartSequence(openingSequence);
        }

        private void OnDestroy()
        {
            if (_subscribed && DialogueManager.Instance != null)
            {
                DialogueManager.Instance.OnDialogueEnded -= HandleDialogueEnded;
            }
        }

        private void HandleDialogueEnded(DialogueSequence finishedSequence)
        {
            if (finishedSequence != openingSequence) return;

            if (_subscribed && DialogueManager.Instance != null)
            {
                DialogueManager.Instance.OnDialogueEnded -= HandleDialogueEnded;
                _subscribed = false;
            }

            // DialogueManager already handles nextSceneOnComplete when set; use fallback only if blank.
            if (string.IsNullOrWhiteSpace(openingSequence.nextSceneOnComplete)
                && !string.IsNullOrWhiteSpace(fallbackNextScene))
            {
                if (SceneTransitionFader.Instance != null)
                {
                    SceneTransitionFader.Instance.FadeToScene(fallbackNextScene, fadeDuration);
                }
                else
                {
                    Debug.LogWarning("[OpeningCutsceneController] SceneTransitionFader.Instance is missing.");
                }
            }
        }
    }
}