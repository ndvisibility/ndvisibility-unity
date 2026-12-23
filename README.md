# NDVisibility Custom Metrics SDK for Unity

[![openupm](https://img.shields.io/npm/v/com.ndvisibility.metrics?label=openupm&registry_uri=https://package.openupm.com)](https://openupm.com/packages/com.ndvisibility.metrics/)

Official open-source Unity Package Manager (UPM) SDK (`com.ndvisibility.metrics`) for sending custom gameplay, demo funnel, and performance metrics to **[NDVisibility](https://www.ndvisibility.com)** and charting them alongside your page views, favorites, and store click-throughs.

- **Zero external dependencies** — no Newtonsoft.Json required; uses `UnityWebRequest` and works across **Desktop, Mobile, and WebGL**.
- **Automatic batching** — queues up to 100 points per HTTP request and flushes every 10 seconds, on batch fill, or on pause/quit.
- **Idempotent retries** — attaches an invariant-culture UTC ISO 8601 timestamp and GUID `id` to every point so retries never double-count.
- **Smart backoff** — respects `Retry-After` on HTTP `429` daily quota limits, retries `5xx` with exponential backoff, and drops invalid `4xx` payloads safely.

---

## Installation

### Option 1: OpenUPM CLI (Recommended)
```bash
openupm add com.ndvisibility.metrics
```
View on OpenUPM: https://openupm.com/packages/com.ndvisibility.metrics/

### Option 2: Unity Package Manager (Git URL)
1. Open Unity → **Window → Package Manager**.
2. Click the **`+`** button → **Add package from git URL...**
3. Paste:
   ```
   https://github.com/ndvisibility/ndvisibility-unity.git
   ```
   *(Pin to a specific release with `https://github.com/ndvisibility/ndvisibility-unity.git#v1.0.0`.)*

### Option 2: `Packages/manifest.json`
Add the following entry to your project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.ndvisibility.metrics": "https://github.com/ndvisibility/ndvisibility-unity.git#v1.0.0"
  }
}
```

### Option 3: Direct ZIP
Download the latest release from [GitHub Releases](https://github.com/ndvisibility/ndvisibility-unity/releases) or [www.ndvisibility.com/developers/custom-metrics](https://www.ndvisibility.com/developers/custom-metrics) and drop it into `Assets/` or `Packages/`.

---

## Quickstart

Create an API key in [NDVisibility Account Settings → Developer API](https://www.ndvisibility.com/user/account?tab=developer) (or your Organization settings).

> **Security notice:** Anything shipped inside a game client can be extracted by players. When tracking from a Unity client, create a **write-only API key scoped to a single game**. For sensitive business metrics (such as revenue), send them from your own backend server instead.

```csharp
using System.Collections.Generic;
using NDVisibility.Metrics;
using UnityEngine;

public class TelemetryBootstrap : MonoBehaviour
{
    void Start()
    {
        NDVisibilityMetrics.Initialize(
            gameId: "00000000-0000-0000-0000-000000000000", // Your NDVisibility Game ID
            apiKey: "ndv_live_your_write_only_key",         // Write-only key scoped to this game
            defaultDimensions: new Dictionary<string, string>
            {
                { "platform", Application.platform.ToString().ToLowerInvariant() },
                { "build", Application.version },
            }
        );

        NDVisibilityMetrics.Increment("demo_started");
    }

    public void OnLevelCompleted(int levelNumber, double elapsedMs)
    {
        var dims = new Dictionary<string, string> { { "level", levelNumber.ToString() } };
        NDVisibilityMetrics.Increment("level_completed", 1, dims);
        NDVisibilityMetrics.TimingMs("level_duration_ms", elapsedMs, dims);
    }

    public void OnWishlistButtonClicked()
    {
        NDVisibilityMetrics.Increment("in_game_wishlist_clicked", 1, new Dictionary<string, string>
        {
            { "surface", "end_screen" }
        });
        NDVisibilityMetrics.Flush();
    }
}
```

### Inspector Configuration (Optional)
Right-click in your Project window → **Create → NDVisibility → Metrics Config**, fill in your `Game Id` and write-only `Api Key`, and pass the asset to `NDVisibilityMetrics.Initialize(config)`.

---

## API Reference

| Method | Description |
| --- | --- |
| `NDVisibilityMetrics.Initialize(gameId, apiKey, defaultDimensions, baseUrl, flushIntervalSeconds, maxBatchSize)` | Configures credentials, default dimensions, and batching options. |
| `NDVisibilityMetrics.Initialize(NDVisibilityConfig config, defaultDimensions)` | Configures using an Inspector `ScriptableObject`. |
| `NDVisibilityMetrics.Track(name, value, unit, dimensions, eventId)` | Queues a custom metric point. Returns `true` if valid and queued. |
| `NDVisibilityMetrics.Increment(name, amount = 1, dimensions, eventId)` | Shorthand for `unit: MetricUnit.Count`. |
| `NDVisibilityMetrics.TimingMs(name, milliseconds, dimensions, eventId)` | Shorthand for `unit: MetricUnit.Milliseconds`. |
| `NDVisibilityMetrics.TimingSeconds(name, seconds, dimensions, eventId)` | Shorthand for `unit: MetricUnit.Seconds`. |
| `NDVisibilityMetrics.Flush()` | Immediately sends up to 100 queued points asynchronously. |
| `NDVisibilityMetrics.ClearQueue()` | Discards all unsent points in memory. |

### Valid Units (`MetricUnit`)
`Count`, `Percent`, `Seconds`, `Milliseconds`, `Bytes`, `Usd`, `Eur`, `Gbp`, `None`

### Properties & Events
- `NDVisibilityMetrics.Enabled = false;` (honors player telemetry opt-out)
- `NDVisibilityMetrics.DebugLogging = true;` (prints flush results and validation warnings)
- `NDVisibilityMetrics.OnFlushSucceeded += (json) => ...;`
- `NDVisibilityMetrics.OnFlushFailed += (statusCode, message) => ...;`

---

## Links
- [Custom Metrics API Documentation](https://www.ndvisibility.com/developers/custom-metrics)
- [NDVisibility Platform](https://www.ndvisibility.com)
- [Godot 4 SDK](https://github.com/ndvisibility/ndvisibility-godot) · [Unreal Engine SDK](https://github.com/ndvisibility/ndvisibility-unreal)

## License
MIT License — see [LICENSE.md](LICENSE.md).
