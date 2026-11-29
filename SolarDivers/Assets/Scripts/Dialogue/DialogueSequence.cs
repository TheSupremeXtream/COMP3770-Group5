using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameFlow.Dialogue
{
    [Serializable]
    public struct DialogueLine
    {
        public string speakerName;
        public Sprite portrait;

        [TextArea(2, 5)]
        public string text;

        public AudioClip voiceBlip;
    }

    [CreateAssetMenu(fileName = "NewDialogueSequence", menuName = "Game Flow/Dialogue Sequence")]
    public class DialogueSequence : ScriptableObject
    {
        [Tooltip("Whether gameplay systems should pause while this sequence is active.")]
        public bool pauseGameplay = true;

        [Tooltip("Optional scene to load automatically when this sequence finishes. Leave blank if handled manually.")]
        public string nextSceneOnComplete;

        public List<DialogueLine> lines = new List<DialogueLine>();
    }
}
