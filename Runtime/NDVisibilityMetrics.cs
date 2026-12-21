using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace NDVisibility.Metrics
{
    /// <summary>
    /// Official NDVisibility Custom Metrics SDK for Unity (2021.3+, Desktop, Mobile, WebGL).
    /// Batches custom game metrics asynchronously to POST https://api.ndvisibility.com/v1/custom-metrics.
    ///
    /// Security notice: Anything shipped in a game client can be extracted by players.
    /// Always use a write-only API key limited to this game for client telemetry.
    /// </summary>
    public sealed class NDVisibilityMetrics : MonoBehaviour
    {
        public const string DefaultBaseUrl = "https://api.ndvisibility.com";
        public const string IngestPath = "/v1/custom-metrics";
        public const int MaxBatchSizeLimit = 100;
        public const int MaxQueueSize = 1000;
        public const int MaxDimensionsPerPoint = 5;
        public const int MaxDimensionValueLength = 64;
        public const double MaxAbsValue = 1e15;
        private const int MaxRetryAttempts = 5;

        private static readonly Regex MetricNameRegex = new Regex("^[a-z][a-z0-9_.]{0,63}$", RegexOptions.Compiled);
        private static readonly Regex DimKeyRegex = new Regex("^[a-z0-9_]{1,32}$", RegexOptions.Compiled);
        private static readonly Regex IdRegex = new Regex("^[A-Za-z0-9_.:-]{1,64}$", RegexOptions.Compiled);
        private static readonly Regex UuidRegex = new Regex(
            "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
            RegexOptions.Compiled);

        private static NDVisibilityMetrics _instance;
        private static bool _applicationQuitting;

        /// <summary>Fired after a batch is accepted by the API (raw response JSON provided).</summary>
        public static event Action<string> OnFlushSucceeded;

        /// <summary>Fired when a flush fails (HTTP status code or 0 for network error, plus error message).</summary>
        public static event Action<long, string> OnFlushFailed;

        public static bool Enabled { get; set; } = true;
        public static bool DebugLogging { get; set; } = false;

        private string _gameId = "";
        private string _apiKey = "";
        private string _baseUrl = DefaultBaseUrl;
        private float _flushIntervalSeconds = 10f;
        private int _maxBatchSize = MaxBatchSizeLimit;

        private readonly Dictionary<string, string> _defaultDimensions = new Dictionary<string, string>();
        private readonly List<MetricPoint> _queue = new List<MetricPoint>();

        private bool _isFlushing;
        private int _retryCount;
        private float _nextFlushTime;
        private float _blockedUntilTime;

        /// <summary>Returns the singleton instance, creating a persistent GameObject if needed.</summary>
        public static NDVisibilityMetrics Instance
        {
            get
            {
                if (_applicationQuitting) return null;
                if (_instance == null)
                {
                    var go = new GameObject("NDVisibilityMetrics");
                    _instance = go.AddComponent<NDVisibilityMetrics>();
                    DontDestroyOnLoad(go);
                }
                return _instance;
            }
        }

        public static int QueuedCount => _instance != null ? _instance._queue.Count : 0;

        /// <summary>Initialize from an NDVisibilityConfig ScriptableObject asset.</summary>
        public static void Initialize(NDVisibilityConfig config, Dictionary<string, string> defaultDimensions = null)
        {
            if (config == null)
            {
                Debug.LogWarning("[NDVisibilityMetrics] Initialize called with null NDVisibilityConfig.");
                return;
            }

            Enabled = config.enabledByDefault;
            DebugLogging = config.debugLogging;
            Initialize(
                config.gameId,
                config.apiKey,
                defaultDimensions,
                config.baseUrl,
                config.flushIntervalSeconds,
                config.maxBatchSize);
        }

        /// <summary>Initialize the SDK with your Game ID and a write-only API key scoped to this game.</summary>
        public static void Initialize(
            string gameId,
            string apiKey,
            Dictionary<string, string> defaultDimensions = null,
            string baseUrl = DefaultBaseUrl,
            float flushIntervalSeconds = 10f,
            int maxBatchSize = MaxBatchSizeLimit)
        {
            var inst = Instance;
            if (inst == null) return;

            inst._gameId = (gameId ?? "").Trim();
            inst._apiKey = (apiKey ?? "").Trim();
            inst._baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.Trim().TrimEnd('/');
            inst._flushIntervalSeconds = Mathf.Max(1f, flushIntervalSeconds);
            inst._maxBatchSize = Mathf.Clamp(maxBatchSize, 1, MaxBatchSizeLimit);
            inst._nextFlushTime = Time.unscaledTime + inst._flushIntervalSeconds;

            SetDefaultDimensions(defaultDimensions);

            if (!UuidRegex.IsMatch(inst._gameId))
            {
                LogWarn($"gameId does not look like a UUID: '{inst._gameId}'");
            }
        }

        /// <summary>Set default dimensions automatically merged into every tracked point.</summary>
        public static void SetDefaultDimensions(Dictionary<string, string> dimensions)
        {
            var inst = Instance;
            if (inst == null) return;

            inst._defaultDimensions.Clear();
            if (dimensions == null) return;
            foreach (var kv in SanitizeDimensions(dimensions))
            {
                inst._defaultDimensions[kv.Key] = kv.Value;
            }
        }

        /// <summary>Queue a custom numeric metric point. Returns true if valid and queued.</summary>
        public static bool Track(
            string metricName,
            double value = 1.0,
            string unit = MetricUnit.None,
            Dictionary<string, string> dimensions = null,
            string eventId = null)
        {
            if (!Enabled) return false;
            var inst = Instance;
            if (inst == null) return false;

            string cleanName = (metricName ?? "").Trim();
            if (cleanName.StartsWith("ndv.", StringComparison.Ordinal) || !MetricNameRegex.IsMatch(cleanName))
            {
                LogWarn($"Invalid metric name '{cleanName}'. Must match ^[a-z][a-z0-9_.]{{0,63}}$ and not start with 'ndv.'.");
                return false;
            }

            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > MaxAbsValue)
            {
                LogWarn($"Invalid value for '{cleanName}': must be finite and within +/-1e15.");
                return false;
            }

            string cleanUnit = string.IsNullOrWhiteSpace(unit) ? MetricUnit.None : unit.Trim().ToLowerInvariant();
            if (!MetricUnit.IsValid(cleanUnit))
            {
                LogWarn($"Invalid unit '{unit}' for metric '{cleanName}'.");
                return false;
            }

            var merged = new Dictionary<string, string>(inst._defaultDimensions);
            if (dimensions != null)
            {
                foreach (var kv in dimensions)
                {
                    merged[kv.Key] = kv.Value;
                }
            }
            var cleanDims = SanitizeDimensions(merged);

            string cleanId = (eventId ?? "").Trim();
            if (string.IsNullOrEmpty(cleanId))
            {
                cleanId = Guid.NewGuid().ToString("N");
            }
            else if (!IdRegex.IsMatch(cleanId))
            {
                LogWarn($"Invalid eventId '{cleanId}'. Falling back to generated GUID.");
                cleanId = Guid.NewGuid().ToString("N");
            }

            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            var point = new MetricPoint(cleanId, cleanName, value, cleanUnit, timestamp, cleanDims);

            if (inst._queue.Count >= MaxQueueSize)
            {
                inst._queue.RemoveAt(0);
                LogWarn($"Queue full ({MaxQueueSize}). Dropped oldest point.");
            }

            inst._queue.Add(point);

            if (inst._queue.Count >= inst._maxBatchSize)
            {
                inst.FlushInternal();
            }

            return true;
        }

        /// <summary>Convenience helper for count metrics (e.g., tutorial_completed, boss_defeated).</summary>
        public static bool Increment(
            string metricName,
            double amount = 1.0,
            Dictionary<string, string> dimensions = null,
            string eventId = null)
        {
            return Track(metricName, amount, MetricUnit.Count, dimensions, eventId);
        }

        /// <summary>Convenience helper for millisecond timings (e.g., level_load_ms).</summary>
        public static bool TimingMs(
            string metricName,
            double milliseconds,
            Dictionary<string, string> dimensions = null,
            string eventId = null)
        {
            return Track(metricName, milliseconds, MetricUnit.Milliseconds, dimensions, eventId);
        }

        /// <summary>Convenience helper for durations in seconds (e.g., session_duration_s).</summary>
        public static bool TimingSeconds(
            string metricName,
            double seconds,
            Dictionary<string, string> dimensions = null,
            string eventId = null)
        {
            return Track(metricName, seconds, MetricUnit.Seconds, dimensions, eventId);
        }

        /// <summary>Immediately flush up to maxBatchSize queued points asynchronously.</summary>
        public static void Flush()
        {
            if (_instance != null)
            {
                _instance.FlushInternal();
            }
        }

        /// <summary>Discard all unsent points in memory.</summary>
        public static void ClearQueue()
        {
            if (_instance != null)
            {
                _instance._queue.Clear();
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            _nextFlushTime = Time.unscaledTime + _flushIntervalSeconds;
        }

        private void Update()
        {
            if (!Enabled || _isFlushing || _queue.Count == 0) return;

            float now = Time.unscaledTime;
            if (now >= _nextFlushTime && now >= _blockedUntilTime)
            {
                _nextFlushTime = now + _flushIntervalSeconds;
                FlushInternal();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                FlushInternal();
            }
        }

        private void OnApplicationQuit()
        {
            FlushInternal();
            _applicationQuitting = true;
        }

        private void FlushInternal()
        {
            if (!Enabled || _isFlushing || _queue.Count == 0) return;

            if (string.IsNullOrEmpty(_gameId) || string.IsNullOrEmpty(_apiKey))
            {
                LogWarn("Cannot flush metrics: call NDVisibilityMetrics.Initialize(gameId, apiKey) first.");
                return;
            }

            float now = Time.unscaledTime;
            if (now < _blockedUntilTime)
            {
                LogDebug($"Flush paused due to backoff/Retry-After ({_blockedUntilTime - now:F1}s remaining).");
                return;
            }

            int count = Mathf.Min(_queue.Count, _maxBatchSize);
            var batch = _queue.GetRange(0, count);
            _queue.RemoveRange(0, count);

            StartCoroutine(SendBatchCoroutine(batch));
        }

        private IEnumerator SendBatchCoroutine(List<MetricPoint> batch)
        {
            _isFlushing = true;

            string json = MetricsJsonSerializer.SerializeBatch(_gameId, batch);
            byte[] payload = Encoding.UTF8.GetBytes(json);
            string url = _baseUrl + IngestPath;

            using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(payload);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.timeout = 15;
                request.SetRequestHeader("Authorization", "Bearer " + _apiKey);
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("User-Agent", "ndvisibility-unity/1.0.0");

                yield return request.SendWebRequest();

                long statusCode = request.responseCode;
                string responseBody = request.downloadHandler != null ? request.downloadHandler.text : "";

                if (request.result == UnityWebRequest.Result.Success && statusCode >= 200 && statusCode < 300)
                {
                    _retryCount = 0;
                    LogDebug($"Flushed {batch.Count} metric(s): {responseBody}");
                    OnFlushSucceeded?.Invoke(responseBody);
                    _isFlushing = false;

                    if (_queue.Count > 0 && !_applicationQuitting)
                    {
                        FlushInternal();
                    }
                    yield break;
                }

                if (statusCode == 429)
                {
                    float retryAfter = ParseRetryAfter(request.GetResponseHeader("Retry-After"));
                    _blockedUntilTime = Time.unscaledTime + Mathf.Max(retryAfter, 60f);
                    RequeueFront(batch);
                    string msg = $"Daily quota reached (HTTP 429). Pausing flushes for {Mathf.Max(retryAfter, 60f):F0}s.";
                    LogWarn(msg);
                    OnFlushFailed?.Invoke(statusCode, msg);
                    _isFlushing = false;
                    yield break;
                }

                bool isTransient = request.result == UnityWebRequest.Result.ConnectionError || statusCode >= 500;
                if (isTransient)
                {
                    _retryCount++;
                    if (_retryCount <= MaxRetryAttempts)
                    {
                        float delay = Mathf.Min(Mathf.Pow(2f, _retryCount), 60f);
                        _blockedUntilTime = Time.unscaledTime + delay;
                        RequeueFront(batch);
                        string msg = $"Transient error (HTTP {statusCode} / {request.error}). Retrying in {delay:F0}s (attempt {_retryCount}/{MaxRetryAttempts}).";
                        LogWarn(msg);
                        OnFlushFailed?.Invoke(statusCode, msg);
                    }
                    else
                    {
                        _retryCount = 0;
                        string msg = $"Max retries reached (HTTP {statusCode}); dropping {batch.Count} point(s).";
                        LogWarn(msg);
                        OnFlushFailed?.Invoke(statusCode, msg);
                    }
                    _isFlushing = false;
                    yield break;
                }

                // Permanent 4xx (400, 401, 403, 404, 413): drop batch.
                _retryCount = 0;
                string permanentMsg = $"Permanent error HTTP {statusCode} (batch dropped): {responseBody}";
                LogWarn(permanentMsg);
                OnFlushFailed?.Invoke(statusCode, permanentMsg);
                _isFlushing = false;
            }
        }

        private void RequeueFront(List<MetricPoint> batch)
        {
            if (batch == null || batch.Count == 0) return;
            _queue.InsertRange(0, batch);
            if (_queue.Count > MaxQueueSize)
            {
                _queue.RemoveRange(0, _queue.Count - MaxQueueSize);
            }
        }

        private static Dictionary<string, string> SanitizeDimensions(Dictionary<string, string> raw)
        {
            var result = new Dictionary<string, string>();
            if (raw == null) return result;

            foreach (var kv in raw)
            {
                if (result.Count >= MaxDimensionsPerPoint)
                {
                    LogWarn($"Maximum of {MaxDimensionsPerPoint} dimensions per point reached; extra dimensions ignored.");
                    break;
                }

                string key = (kv.Key ?? "").Trim().ToLowerInvariant();
                if (!DimKeyRegex.IsMatch(key))
                {
                    LogWarn($"Skipping invalid dimension key '{key}' (must match ^[a-z0-9_]{{1,32}}$).");
                    continue;
                }

                string val = StripControlChars((kv.Value ?? "").Trim());
                if (string.IsNullOrEmpty(val)) continue;
                if (val.Length > MaxDimensionValueLength)
                {
                    val = val.Substring(0, MaxDimensionValueLength);
                }

                result[key] = val;
            }

            return result;
        }

        private static string StripControlChars(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 0x20 && c != 0x7F)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static float ParseRetryAfter(string headerValue)
        {
            if (!string.IsNullOrWhiteSpace(headerValue) &&
                float.TryParse(headerValue.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds))
            {
                return Mathf.Max(1f, seconds);
            }
            return 60f;
        }

        private static void LogDebug(string message)
        {
            if (DebugLogging) Debug.Log("[NDVisibilityMetrics] " + message);
        }

        private static void LogWarn(string message)
        {
            if (DebugLogging) Debug.LogWarning("[NDVisibilityMetrics] " + message);
        }
    }
}
