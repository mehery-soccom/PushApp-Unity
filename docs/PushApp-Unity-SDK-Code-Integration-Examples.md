# PushApp Unity SDK — Code Integration Examples

Copy-paste C# examples for `pushapp.uge` **0.1.0**. Snippets match the **Basic push** sample (`Samples~/Basic/MeheryPushSample.cs`) and the public API in `Mehery.Push`.

For package install, Firebase, and platform setup, use the [README](../README.md).

Install URL: `https://github.com/mehery-soccom/PushApp-Unity.git#v0.1.0`

```csharp
using System.Collections.Generic;
using UnityEngine;
using Mehery.Push;
```

**Testing:** Push token registration and in-app overlays must be verified on **physical Android and iOS devices**. The Unity Editor does not deliver a usable FCM/APNs token for this flow.

---

## Environments (Development / Sandbox / Production)

Choose **one** host that matches the Mehery app you were given. Do not mix credentials from one environment with another.

| Environment | Config | Server |
| --- | --- | --- |
| Development | `DevelopmentHost = true` | `https://<tenant>.pushapp.co.in` |
| Sandbox | `Sandbox = true` (and `DevelopmentHost = false`) | `https://<tenant>.pushapp.net` |
| Production | both `false` | `https://<tenant>.pushapp.ai` |

Optional: `ServerUrlOverride` replaces the host. Do not include a trailing `/pushapp` — the SDK adds API paths.

---

## 1. SDK initialization

**When:** Once at app start. Use **one** `MeheryClient` per game session.

**What:** Build `MeheryConfig`, create `MeheryClient`, subscribe to native events, then request a push token.

`Identifier` is **mandatory** (empty throws). `AppId` and `AppSecret` are **optional** dashboard credentials (`X-App-Id` / `X-App-Key`).

```csharp
MeheryClient client;
MeheryInAppMessage currentInApp; // keep the message you last showed (needed for TrackInApp)

void Start()
{
    client = new MeheryClient(new MeheryConfig
    {
        Identifier = "yourTenant_yourChannelId", // required — from Mehery dashboard
        AppId = "yourAppId",                     // optional
        AppSecret = "yourAppSecret",             // optional
        Sandbox = false,
        DevelopmentHost = false,
    });

    MeheryPushNative.TokenReceived += OnToken;
    MeheryPushNative.TokenFailed += OnTokenFailed;
    MeheryPushNative.NotificationOpened += OnNotificationOpen;
    MeheryPushNative.InAppClosed += OnInAppClosed;
    MeheryPushNative.InAppLink += OnInAppLink;

    MeheryPushNative.RequestToken();
}

void OnDestroy()
{
    MeheryPushNative.TokenReceived -= OnToken;
    MeheryPushNative.TokenFailed -= OnTokenFailed;
    MeheryPushNative.NotificationOpened -= OnNotificationOpen;
    MeheryPushNative.InAppClosed -= OnInAppClosed;
    MeheryPushNative.InAppLink -= OnInAppLink;
}
```

| Field | Required | Notes |
| --- | --- | --- |
| `Identifier` | **Yes** | Channel id, e.g. `demo_1751694691225`. Tenant = text before first `_`. |
| `AppId` | No | Optional; sent as `X-App-Id` |
| `AppSecret` | No | Optional; sent as `X-App-Key` |
| `Sandbox` | No | Sandbox host when `true` |
| `DevelopmentHost` | No | Development host when `true` (wins over Sandbox) |

---

## 2. Device token request and registration

**When:** After event subscriptions. Token callbacks only fire on a **physical device**.

**Platform handling (matches the SDK):**

| Platform | What `RequestToken` delivers | What to pass to `InitializeAndSendToken` |
| --- | --- | --- |
| Android | FCM token string | First arg = token, second = `null` |
| iOS | APNs device token (hex) | First = `null`, second = token |
| Editor | Nothing | Cannot register |

```csharp
void OnToken(string token)
{
    // Same token string for both platforms; pick the correct argument by RuntimePlatform.
    bool android = Application.platform == RuntimePlatform.Android;
    client.InitializeAndSendToken(
        android ? token : null,   // fcmToken — Android only
        android ? null : token,   // apnsToken — iOS only
        registered =>
        {
            if (!registered)
            {
                Debug.LogWarning("[MeheryPush] device registration failed");
                return;
            }
            // Ready for Login / InitPage / SendEvent
        });
}

void OnTokenFailed(string message)
{
    Debug.LogWarning("[MeheryPush] no push token: " + message);
}
```

On success the SDK registers or updates the device token, sends install/open style session events, and flushes any `Login` / `SendEvent` calls that were queued early.

---

## 3. Login

**When:** After `InitializeAndSendToken` succeeds and your auth has a stable player id.

**Callback:** `Action<bool>` — `true` when device link succeeds.

```csharp
client.Login(playerId, linked =>
{
    if (!linked)
    {
        Debug.LogWarning("[MeheryPush] login failed");
        return;
    }
    client.InitPage("home");
    // Optional: PollInApp here (sample does after login)
});
```

`playerId` is your account id — not the push token and not the device id. Calling `Login` with a different id delinks the previous user first.

---

## 4. Logout

**When:** User signs out with no replacement account.

**Callback:** `Action<bool>` — `true` when delink returns HTTP 200.

```csharp
client.Logout(playerId, done =>
{
    Debug.Log("[MeheryPush] logout=" + done);
});
```

**Guest re-registration:** `Logout` delinks the player, then registers the install again as a **guest** so anonymous campaigns can still reach the device. Call only after the device is registered; an empty id does nothing and returns `false`.

---

## 5. Page tracking (`InitPage`)

**When:** A screen or tab becomes active.

```csharp
client.InitPage("home");
client.InitPage("shop");
```

Sends event `page_open` with `{ "page": "<name>" }`. Names must match Mehery campaign / segment config.

---

## 6. Custom event tracking (`SendEvent`)

**When:** Gameplay or UI actions that should unlock campaigns or analytics.

**Signature:** `SendEvent(string eventName, Dictionary<string, object> eventData, Action<bool> onComplete = null)`

```csharp
client.SendEvent("match_start", new Dictionary<string, object>
{
    { "source", "game" },
    { "screen_name", "play" },
    { "level", 3 },
},
sent => Debug.Log("[MeheryPush] match_start=" + sent));
```

Inline / tooltip placeholders:

```csharp
client.SendEvent("widget_open", new Dictionary<string, object>
{
    { "compare", "home_inline" },
});
```

Send `widget_open` once when the slot appears, not every frame. Identity uses the logged-in user id, or the guest id before login.

---

## 7. Notification click handling

**When:** User taps a tray notification that should open an in-game screen.

`destination` is a plain string from native (route path or URL) — not JSON.

```csharp
void OnNotificationOpen(string destination)
{
    MeheryPushNative.ClearPendingOpen(); // avoid replaying this open on next launch
    string page = (destination ?? "").Trim().TrimStart('/');

    if (page.Contains("://"))
    {
        Application.OpenURL(page);
        return;
    }

    // Map campaign click routes, e.g. "play", "shop", "rewards", "profile", "home"
}
```

Tray open and button CTA are tracked by the native Android/iOS plugins. If your own code must track with a click token:

```csharp
// Push CTA: ctaId = button title; button_id = action id
client.TrackNotification(clickToken, "cta", buttonTitle, actionId);
```

---

## 8. In-app message integration

**When:** After login, or after an event that should show a campaign.

Keep the message you show — `TrackInApp` needs that `MeheryInAppMessage` instance (at least `MessageId`).

```csharp
client.PollInApp(messages =>
{
    if (messages == null || messages.Length == 0)
    {
        return;
    }

    currentInApp = messages[0];
    client.AckInApp(currentInApp);
    MeheryPushNative.ShowInApp(
        currentInApp.Kind,
        currentInApp.Html,
        currentInApp.Align,
        currentInApp.CrossColor,
        currentInApp.CrossBgColor,
        currentInApp.CrossBorderColor,
        currentInApp.Draggable);
});
```

| Field | Meaning |
| --- | --- |
| `Kind` | `roadblock`, `banner`, `bottomsheet`, `tooltip`, `inline`, `pip`, `floater` |
| `Html` | Markup for the native WebView |
| `Draggable` | Floater can be dragged when true |
| `MessageId` | Required for ack and track |

`PollInApp` returns an empty array until the device is registered and an identity exists. `ShowInApp` only draws on device. Empty HTML shows nothing.

For a queued inbox (show next after close), use the **Basic push** sample.

---

## 9. In-app callbacks (close, CTA, background click)

**Where values come from**

| Value | Source |
| --- | --- |
| `currentInApp` / `message` | The `MeheryInAppMessage` you stored when calling `ShowInApp` (sample keeps `_inbox[0]`) |
| `payload` on `InAppLink` | Native WebView: JSON `{ "event", "data": { "label", "value" } }` or a plain `http(s)` URL |
| Button name | `data.label` |
| URL | `data.value` (or the plain URL string) |

### Close

```csharp
void OnInAppClosed()
{
    MeheryPushNative.HideInApp();
    currentInApp = null;
    // Sample: remove inbox head and show the next message
}
```

### Complete `InAppLink` handler (parse + track + open)

Verified against sample `OnNativeInAppLink`:

```csharp
void OnInAppLink(string payload)
{
    if (currentInApp == null)
    {
        MeheryPushNative.HideInApp();
        return;
    }

    string eventType = "";
    string label = "";
    string value = payload ?? "";
    string trimmed = value.Trim();

    if (trimmed.StartsWith("{"))
    {
        var map = MeheryJson.AsMap(MeheryJson.Parse(trimmed));
        if (map != null)
        {
            eventType = (MeheryJson.FindString(map, "event") ?? "").Trim();
            var data = map.ContainsKey("data") ? MeheryJson.AsMap(map["data"]) : null;
            if (data != null)
            {
                if (data.ContainsKey("label") && data["label"] != null)
                {
                    label = data["label"].ToString().Trim();
                }
                if (data.ContainsKey("value") && data["value"] != null)
                {
                    value = data["value"].ToString().Trim();
                }
                else if (data.ContainsKey("url") && data["url"] != null)
                {
                    string nested = data["url"].ToString().Trim();
                    if (nested.Length > 0)
                    {
                        value = nested;
                    }
                }
            }
        }
    }

    bool isHttp = value.StartsWith("http://") || value.StartsWith("https://");
    string upper = eventType.ToUpperInvariant();
    bool isOpenEvent = upper == "INAPP_OPEN" || upper == "OPEN";

    if (value.Length > 0 || label.Length > 0)
    {
        if (isOpenEvent)
        {
            // Background / image notification_url → event "open"
            client.TrackInApp(currentInApp, "open", value);
        }
        else
        {
            // Button CTA → ctaId = button name; button_id = URL/value
            string ctaName = label.Length > 0 ? label : value;
            client.TrackInApp(currentInApp, "cta", ctaName, value);
        }

        if (isHttp)
        {
            Application.OpenURL(value);
        }
    }

    MeheryPushNative.HideInApp();
    currentInApp = null;
}
```

| Event | Track | `ctaId` | Then |
| --- | --- | --- | --- |
| CTA button | `"cta"` | Button name (`label`) | Open URL in `value` / `button_id` |
| Background / image (`INAPP_OPEN`) | `"open"` | URL | Open URL |

---

## 10. Recommended call order

1. `MeheryConfig` + `MeheryClient` (`Identifier` required)
2. Subscribe to `MeheryPushNative` events
3. `RequestToken()` on a physical device
4. `InitializeAndSendToken` when the token arrives
5. `Login(playerId)`
6. `InitPage` / `SendEvent`
7. `PollInApp` → store message → `AckInApp` → `ShowInApp`
8. Handle `NotificationOpened` / `InAppLink` / `InAppClosed`
9. `Logout` on sign-out (guest re-register follows)

---

## Working reference

1. **Package Manager → Mehery PushApp → Samples → Basic push**, or the MeheryPushExample project.
2. Build to a **physical** Android phone and iPhone.
3. Filter logs with `MeheryPush`.

Complete inbox, JSON parse, and CTA/open handling: `MeheryPushSample.OnNativeInAppLink`.
