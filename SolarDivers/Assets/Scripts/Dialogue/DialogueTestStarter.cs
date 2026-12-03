using System.Collections;
using UnityEngine;

namespace GameFlow.Dialogue
{
    public class DialogueTestStarter : MonoBehaviour
    {
        [SerializeField] private DialogueSequence testSequence;
        [SerializeField] private float startDelay = 0.1f;

        private IEnumerator Start()
        {
            if (startDelay > 0f)
            {
                yield return new WaitForSecondsRealtime(startDelay);
            }

            if (DialogueManager.Instance == null)
            {
                Debug.LogWarning("[DialogueTestStarter] No DialogueManager.Instance found in scene.");
                yield break;
            }

            if (testSequence == null)
            {
                Debug.LogWarning("[DialogueTestStarter] No testSequence assigned.");
                yield break;
            }

            DialogueManager.Instance.StartSequence(testSequence);
        }
    }
}