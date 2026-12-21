using UnityEngine;

namespace NDVisibility.Metrics
{
    /// <summary>
    /// Optional ScriptableObject asset for configuring NDVisibility Custom Metrics in the Inspector.
    /// Security notice: Always use a write-only API key scoped to a single game for client builds.
    /// </summary>
    [CreateAssetMenu(fileName = "NDVisibilityConfig", menuName = "NDVisibility/Metrics Config")]
    public sealed class NDVisibilityConfig : ScriptableObject
    {
        [Header("Credentials (use a write-only key scoped to this game)")]
        [Tooltip("Your NDVisibility Game UUID (shown in the game URL).")]
        public string gameId = "";

        [Tooltip("Write-only API key created in NDVisibility Account Settings -> Developer API.")]
        public string apiKey = "";

        [Tooltip("API base URL. Leave default for production.")]
        public string baseUrl = "https://api.ndvisibility.com";

        [Header("Batching & Logging")]
        [Min(1f)]
        [Tooltip("Seconds between automatic background flushes.")]
        public float flushIntervalSeconds = 10f;

        [Range(1, 100)]
        [Tooltip("Maximum number of metric points per HTTP request (API max is 100).")]
        public int maxBatchSize = 100;

        [Tooltip("Enable/disable telemetry collection (e.g. for player opt-out).")]
        public bool enabledByDefault = true;

        [Tooltip("Log validation warnings and flush responses to the Unity Console.")]
        public bool debugLogging = false;
    }
}
