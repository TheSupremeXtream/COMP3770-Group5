using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GameFlow.Dialogue
{
    [RequireComponent(typeof(CanvasGroup))]
    public class SceneTransitionFader : MonoBehaviour
    {
        public static SceneTransitionFader Instance { get; private set; }

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Image fadeImage;
        [SerializeField] private float defaultFadeDuration = 0.5f;

        public bool IsTransitioning { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(transform.root.gameObject);

            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
        }

        public void FadeToScene(string sceneName, float duration = -1f, Action onMidpoint = null)
        {
            if (IsTransitioning || string.IsNullOrWhiteSpace(sceneName)) return;
            StartCoroutine(FadeToSceneRoutine(sceneName, duration < 0f ? defaultFadeDuration : duration, onMidpoint));
        }

        public IEnumerator FadeRoutine(float targetAlpha, float duration)
        {
            if (canvasGroup == null) yield break;

            canvasGroup.blocksRaycasts = true;
            float startAlpha = canvasGroup.alpha;
            float elapsed = 0f;

            if (duration <= 0f)
            {
                canvasGroup.alpha = targetAlpha;
            }
            else
            {
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / duration);
                    yield return null;
                }
                canvasGroup.alpha = targetAlpha;
            }

            if (Mathf.Approximately(targetAlpha, 0f))
            {
                canvasGroup.blocksRaycasts = false;
                canvasGroup.interactable = false;
            }
        }

        private IEnumerator FadeToSceneRoutine(string sceneName, float duration, Action onMidpoint)
        {
            IsTransitioning = true;

            yield return StartCoroutine(FadeRoutine(1f, duration));
            onMidpoint?.Invoke();

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return StartCoroutine(FadeRoutine(0f, duration));
            IsTransitioning = false;
        }
    }
}