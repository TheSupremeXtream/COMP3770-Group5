using System;
using System.Collections;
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

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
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

            _currentFullLine = GameSession.Instance != null
                ? GameSession.Instance.FormatText(line.text)
                : line.text;

            if (continueIndicator != null) continueIndicator.SetActive(false);

            if (line.voiceBlip != null && voiceAudioSource != null)
            {
                voiceAudioSource.PlayOneShot(line.voiceBlip);
            }

            if (_typeRoutine != null) StopCoroutine(_typeRoutine);
            _typeRoutine = StartCoroutine(TypeLineRoutine(_currentFullLine));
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