using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameFlow.Dialogue
{
    public class DialogueManager : MonoBehaviour
    {
        public static DialogueManager Instance { get; private set; }

        [Header("UI References")]
        [SerializeField] private GameObject dialoguePanel;
        [SerializeField] private TMP_Text speakerNameText;
        [SerializeField] private TMP_Text dialogueBodyText;
        [SerializeField] private Image portraitImage;
        [SerializeField] private GameObject continueIndicator;

        [Header("Audio & Typewriter")]
        [SerializeField] private AudioSource voiceAudioSource;
        [SerializeField] private float charsPerSecond = 40f;
        [SerializeField] private bool allowClickOrSpaceToAdvance = true;

        public bool IsDialogueActive { get; private set; }
        public bool CurrentSequencePausesGameplay { get; private set; }

        public event Action<DialogueSequence> OnDialogueStarted;
        public event Action<DialogueSequence> OnDialogueEnded;

        private DialogueSequence _activeSequence;
        private int _lineIndex;
        private Coroutine _typeRoutine;
        private bool _isTyping;
        private string _currentFullLine;

        [Header("Box Size")]
        [Tooltip("Panel height for short lines (canvas reference pixels). The panel grows upward from here to fit a longer line.")]
        [SerializeField] private float minPanelHeight = 290f;
        [Tooltip("Tallest the panel may grow. A line that still does not fit is split across pages (Space shows the next page).")]
        [SerializeField] private float maxPanelHeight = 430f;

        private readonly List<string> _pages = new List<string>();
        private int _pageIndex;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (dialogueBodyText != null)
            {
                // Keep one readable size; long lines grow the box or page instead of shrinking or clipping.
                dialogueBodyText.enableAutoSizing = false;
                dialogueBodyText.textWrappingMode = TextWrappingModes.Normal;
                dialogueBodyText.overflowMode = TextOverflowModes.Overflow;
                dialogueBodyText.margin = Vector4.zero;   // text stays inside its own rect, which the panel is sized around
            }
            HideUIImmediate();
        }

        private void Update()
        {
            if (!IsDialogueActive || !allowClickOrSpaceToAdvance) return;

            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true || Mouse.current?.leftButton.wasPressedThisFrame == true)
            {
                AdvanceOrComplete();
            }
        }

        public void StartSequence(DialogueSequence sequence)
        {
            if (sequence == null || sequence.lines == null || sequence.lines.Count == 0)
            {
                Debug.LogWarning("[DialogueManager] Attempted to start an empty or null DialogueSequence.");
                return;
            }

            if (_typeRoutine != null)
            {
                StopCoroutine(_typeRoutine);
                _typeRoutine = null;
            }

            _activeSequence = sequence;
            _lineIndex = 0;
            IsDialogueActive = true;
            CurrentSequencePausesGameplay = sequence.pauseGameplay;

            if (dialoguePanel != null) dialoguePanel.SetActive(true);
            OnDialogueStarted?.Invoke(_activeSequence);

            ShowLine(_lineIndex);
        }

        public void AdvanceOrComplete()
        {
            if (!IsDialogueActive) return;

            if (_isTyping)
            {
                // Finish current line immediately
                if (_typeRoutine != null)
                {
                    StopCoroutine(_typeRoutine);
                    _typeRoutine = null;
                }
                dialogueBodyText.text = _currentFullLine;
                _isTyping = false;
                if (continueIndicator != null) continueIndicator.SetActive(true);
                return;
            }

            if (_pageIndex + 1 < _pages.Count)
            {
                _pageIndex++;
                ShowPage();
                return;
            }

            _lineIndex++;
            if (_lineIndex < _activeSequence.lines.Count)
            {
                ShowLine(_lineIndex);
            }
            else
            {
                EndSequence();
            }
        }

        private void ShowLine(int index)
        {
            DialogueLine line = _activeSequence.lines[index];

            if (speakerNameText != null)
            {
                speakerNameText.text = GameSession.Instance != null
                    ? GameSession.Instance.FormatText(line.speakerName)
                    : line.speakerName;
            }

            if (portraitImage != null)
            {
                portraitImage.gameObject.SetActive(line.portrait != null);
                portraitImage.sprite = line.portrait;
            }

            string fullLine = GameSession.Instance != null
                ? GameSession.Instance.FormatText(line.text)
                : line.text;

            if (line.voiceBlip != null && voiceAudioSource != null)
            {
                voiceAudioSource.PlayOneShot(line.voiceBlip);
            }

            BuildPages(fullLine ?? string.Empty);
            _pageIndex = 0;
            ShowPage();
        }

        private void ShowPage()
        {
            _currentFullLine = _pages[_pageIndex];
            FitPanelTo(_currentFullLine);
            if (continueIndicator != null) continueIndicator.SetActive(false);

            if (_typeRoutine != null) StopCoroutine(_typeRoutine);
            _typeRoutine = StartCoroutine(TypeLineRoutine(_currentFullLine));
        }

        // Body text area at the panel's current size, and how much taller it may get before the panel hits its cap.
        private bool TryMeasureBody(out float width, out float chrome, out RectTransform panelRect)
        {
            width = 0f; chrome = 0f; panelRect = null;
            if (dialogueBodyText == null || dialoguePanel == null) return false;
            panelRect = dialoguePanel.transform as RectTransform;
            if (panelRect == null) return false;
            Canvas.ForceUpdateCanvases();
            Rect body = dialogueBodyText.rectTransform.rect;
            width = body.width;
            chrome = panelRect.rect.height - body.height;   // padding above (speaker name) and below the body text
            return width > 1f;
        }

        private float BodyHeightFor(string text, float width) => dialogueBodyText.GetPreferredValues(text, width, 0f).y;

        // Splits a line at word boundaries so each page fits the tallest panel; most lines are a single page.
        private void BuildPages(string fullLine)
        {
            _pages.Clear();
            if (!TryMeasureBody(out float width, out float chrome, out _) ||
                BodyHeightFor(fullLine, width) <= maxPanelHeight - chrome)
            {
                _pages.Add(fullLine);
                return;
            }

            float maxBody = maxPanelHeight - chrome;
            string[] words = fullLine.Split(' ');
            string page = string.Empty;
            foreach (string word in words)
            {
                string candidate = page.Length == 0 ? word : page + " " + word;
                if (page.Length > 0 && BodyHeightFor(candidate, width) > maxBody)
                {
                    _pages.Add(page);
                    page = word;
                }
                else
                {
                    page = candidate;
                }
            }
            if (page.Length > 0) _pages.Add(page);
        }

        // Grows (or shrinks back) the panel upward so the whole page sits inside it, between the min and max height.
        private void FitPanelTo(string pageText)
        {
            if (!TryMeasureBody(out float width, out float chrome, out RectTransform panelRect)) return;
            float wanted = BodyHeightFor(pageText, width) + chrome;
            panelRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Clamp(wanted, minPanelHeight, maxPanelHeight));
        }

        private IEnumerator TypeLineRoutine(string fullText)
        {
            _isTyping = true;
            dialogueBodyText.text = string.Empty;

            float delay = charsPerSecond > 0f ? 1f / charsPerSecond : 0f;
            for (int i = 0; i < fullText.Length; i++)
            {
                dialogueBodyText.text += fullText[i];
                if (delay > 0f)
                {
                    yield return new WaitForSecondsRealtime(delay);
                }
            }

            _isTyping = false;
            if (continueIndicator != null) continueIndicator.SetActive(true);
            _typeRoutine = null;
        }

        // Stops the active sequence immediately and hides the UI without raising OnDialogueEnded or loading the
        // sequence's next scene (used when the level restarts mid-dialogue).
        public void CancelSequence()
        {
            if (_typeRoutine != null)
            {
                StopCoroutine(_typeRoutine);
                _typeRoutine = null;
            }
            _isTyping = false;
            _activeSequence = null;
            IsDialogueActive = false;
            CurrentSequencePausesGameplay = false;
            HideUIImmediate();
        }

        private void EndSequence()
        {
            DialogueSequence finishedSequence = _activeSequence;
            _activeSequence = null;
            IsDialogueActive = false;
            CurrentSequencePausesGameplay = false;

            HideUIImmediate();
            OnDialogueEnded?.Invoke(finishedSequence);

            if (finishedSequence != null && !string.IsNullOrWhiteSpace(finishedSequence.nextSceneOnComplete))
            {
                if (SceneTransitionFader.Instance != null)
                {
                    SceneTransitionFader.Instance.FadeToScene(finishedSequence.nextSceneOnComplete);
                }
            }
        }

        private void HideUIImmediate()
        {
            if (dialoguePanel != null) dialoguePanel.SetActive(false);
            if (continueIndicator != null) continueIndicator.SetActive(false);
        }
    }
}