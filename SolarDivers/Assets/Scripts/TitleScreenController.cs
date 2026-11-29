using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GameFlow.Dialogue
{
    public class TitleScreenController : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_InputField playerNameInput;
        [SerializeField] private Button startButton;

        [Header("Transition")]
        [SerializeField] private string nextSceneName = "OpeningCutscene";
        [SerializeField] private string fallbackName = "Pilot";
        [SerializeField] private float fadeDuration = 0.5f;

        private void Awake()
        {
            if (startButton != null)
            {
                startButton.onClick.AddListener(OnStartPressed);
            }
        }

        private void OnDestroy()
        {
            if (startButton != null)
            {
                startButton.onClick.RemoveListener(OnStartPressed);
            }
        }

        public void OnStartPressed()
        {
            if (startButton != null)
            {
                startButton.interactable = false;
            }

            string enteredName = playerNameInput != null ? playerNameInput.text.Trim() : string.Empty;
            string finalName = string.IsNullOrWhiteSpace(enteredName) ? fallbackName : enteredName;

            if (GameSession.Instance != null)
            {
                GameSession.Instance.PlayerName = finalName;
            }

            if (SceneTransitionFader.Instance != null)
            {
                SceneTransitionFader.Instance.FadeToScene(nextSceneName, fadeDuration);
            }
            else
            {
                Debug.LogWarning("[TitleScreenController] SceneTransitionFader.Instance is missing. Add TransitionFaderCanvas to the scene.");
            }
        }
    }
}