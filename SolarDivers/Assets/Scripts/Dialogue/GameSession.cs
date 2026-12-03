using UnityEngine;

namespace GameFlow.Dialogue
{
    public class GameSession : MonoBehaviour
    {
        public static GameSession Instance { get; private set; }

        [Header("Player Session Data")]
        [SerializeField] private string defaultPlayerName = "Johnson";
        public string PlayerName { get; set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (string.IsNullOrWhiteSpace(PlayerName))
            {
                PlayerName = defaultPlayerName;
            }
        }

        public string FormatText(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return string.Empty;
            string nameToUse = string.IsNullOrWhiteSpace(PlayerName) ? defaultPlayerName : PlayerName.Trim();
            return rawText.Replace("{PLAYER_NAME}", nameToUse);
        }
    }
}