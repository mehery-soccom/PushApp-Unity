# Mehery PushApp Unity SDK — Technical Guide

This guide is for a Unity game team adding Mehery push, events, and in-app messages. Follow the three parts in order.

| Part | What you do |
| --- | --- |
| 1. Setup | Put the package, Firebase, and store credentials into the Unity project. |
| 2. Implementation | Call the SDK from your own game scripts, in the order below. |
| 3. Example app | Run the included sample on a phone and see each call happen. |

The SDK is a Unity package named `pushapp.uge`. Your game talks to it in C#. The package then calls the Mehery PushApp HTTP APIs, and the Android and iOS plugins read the phone push token and draw notifications and in-app HTML.

Unity **2021.3 or newer** is required. Push tokens exist only on a real Android phone or iPhone. The Unity Editor can compile the game, but it cannot register a device.

Install URL: `https://github.com/mehery-soccom/PushApp-Unity.git#v0.1.0` (`pushapp.uge` **0.1.0**). Copy-paste snippets only: [PushApp-Unity-SDK-Code-Integration-Examples.md](PushApp-Unity-SDK-Code-Integration-Examples.md).

---

## Part 1. Setup

### 1.1 Collect these before you open Unity

From the Mehery console, for the app you will send campaigns to:

- **Identifier.** This is the channel id, for example `demo_1751694691225`. The text before the first `_` is the tenant. The SDK builds the server from that tenant.
- **App id** and **app secret.** These are sent as `X-App-Id` and `X-App-Key` on API calls.
- Which host the app uses:
  - Development: `https://<tenant>.pushapp.co.in`
  - Sandbox: `https://<tenant>.pushapp.net`
  - Production: `https://<tenant>.pushapp.ai`

You can also set a full server URL yourself. If you do, do not include a trailing `/pushapp`. The SDK adds the API paths.

From Firebase, use the **same Firebase project** the Mehery campaign sends through:

- Android: `google-services.json`
- iOS: `GoogleService-Info.plist`
- An APNs authentication key (or certificate) uploaded in the Firebase console for the iOS app
- The iOS bundle id and the Android package name must match the Firebase apps

You also need a test phone. Android 13 and newer will show the notification permission prompt. iOS will show the standard notification permission prompt.

### 1.2 Add the package

This is the customer install. Unity 2021.3 or newer.

1. In Unity, open **Window → Package Manager**.
2. Click **+ → Add package from git URL…**
3. Paste `https://github.com/mehery-soccom/PushApp-Unity.git#v0.1.0`

That URL is the publish link. `v0.1.0` is the version tag. For a local copy, use **+ → Add package from disk…** and select this folder’s `package.json`.

Unity imports:

- `Runtime/` — the C# API (`Mehery.Push`)
- `Plugins/Android/` — FCM token, notification display, notification taps, in-app overlay
- `Plugins/iOS/` — APNs permission and token, Firebase messaging, in-app overlay, rich-notification extension sources

To try the sample later, in Package Manager select **Mehery PushApp**, open **Samples**, and import **Basic push**.

### 1.3 Check plugin platforms

After import, select these files in the Project window and confirm the platform checkboxes:

| File | Platform |
| --- | --- |
| `Plugins/Android/*.java` and `Plugins/Android/AndroidManifest.xml` | Android only |
| `Plugins/iOS/MeheryPushPlugin.mm` | iOS only |

If a Java file is also enabled for the Editor or for iOS, the Android build can fail or the wrong code can be included.

The Android manifest inside the package is merged into the game. You do not paste it by hand. It already declares:

- `INTERNET`
- `POST_NOTIFICATIONS` (required on Android 13+)
- `MeheryMessagingService` — receives FCM and draws the tray notification, including image and carousel
- `MeheryClickActivity` — handles a tap or a button and reports it to Mehery
- `MeheryCarouselReceiver` — carousel next and previous
- `MeheryInAppActivity` — in-app host

### 1.4 Add Firebase

The Android plugin loads `com.google.firebase.messaging.FirebaseMessaging` by reflection. The iOS plugin compiles against `FirebaseCore` and `FirebaseMessaging`. A build without Firebase will not produce a push token.

1. Import the [Firebase Unity SDK](https://firebase.google.com/docs/unity/setup) into the game.
2. Enable **Firebase Messaging** (Firebase Cloud Messaging).
3. Put `google-services.json` in the Unity project for Android, as the Firebase Unity setup describes.
4. Put `GoogleService-Info.plist` in the Unity project for iOS.
5. Let External Dependency Manager resolve Android libraries, then build once so Gradle downloads them.

Do not add a second Android `FirebaseMessagingService` that also consumes the same messages and cancels them. `MeheryMessagingService` is the service that turns Mehery’s data payload into a visible notification. Mehery sends the title and body in the **data** payload, which is why this service exists. A notification payload alone is not enough when the app is in the foreground.

### 1.5 Android player settings

In **Edit → Project Settings → Player → Android**:

- **Package name** matches the Firebase Android app.
- **Minimum API** can stay on your game’s current value. The plugin asks for `POST_NOTIFICATIONS` only when the phone is API 33 or newer.
- **Internet Access** is Require.
- **Target API** is 33 or newer so the permission prompt is available on current phones.
- Custom main manifest must not strip the merged Mehery service, activities, or receiver. If you use a manifest tool such as `tools:node="remove"` on `com.google.firebase.MESSAGING_EVENT`, push display stops.

Build a **Development Build** the first time so `adb logcat` shows lines tagged `MeheryPush`.

### 1.6 iOS player settings and Xcode

In **Edit → Project Settings → Player → iOS**:

- **Bundle identifier** matches the Firebase iOS app and the App ID that has Push Notifications.
- **Target minimum iOS** must support UserNotifications and the Firebase iOS SDK you imported (iOS 13 or newer is a safe floor).

In **Player → Other Settings → Identification**, set a signing team. Push does not work on an unsigned build.

Build to an Xcode project (or build and run to a device). Then in Xcode, on the **Unity-iPhone** target:

1. **Signing & Capabilities → + Capability → Push Notifications.**
2. **+ Capability → Background Modes**, and enable **Remote notifications**.
3. Confirm `GoogleService-Info.plist` is in the app target.
4. Confirm the Firebase iOS frameworks (`FirebaseCore`, `FirebaseMessaging`, and their dependencies) link. The plugin file `MeheryPushPlugin.mm` imports them. If Xcode reports `FirebaseCore/FirebaseCore.h` file not found, Firebase is not in this iOS build yet.

On the Apple Developer account, the App ID needs the Push Notifications capability, and the provisioning profile used for this build must include it. Upload the APNs key to the same Firebase iOS app.

Install the build from Xcode onto a **physical iPhone**. The simulator does not give a production-style APNs token for this flow.

### 1.7 Rich notifications on iOS (images and carousel)

Standard alerts work with the steps above. Image download and the carousel content extension need two extra Xcode targets. Unity does not create app-extension targets by itself. The source is already in the package:

- `Plugins/iOS/NotificationService/` — notification service extension. It downloads image attachments before the alert is shown.
- `Plugins/iOS/NotificationContent/` — notification content extension. It draws carousel categories `CAROUSEL` and `CAROUSEL_CATEGORY`.

After the Unity iOS build:

1. In Xcode, **File → New → Target → Notification Service Extension**. Name it `NotificationService`. When Xcode offers a new file, replace its `NotificationService.m` with the package file of the same name. Bundle id must be `<game bundle id>.NotificationService`.
2. **File → New → Target → Notification Content Extension**. Name it `NotificationContent`. Use the package’s `NotificationViewController.m` and the package `Info.plist` extension settings (categories `CAROUSEL` and `CAROUSEL_CATEGORY`, user interaction enabled). Bundle id must be `<game bundle id>.NotificationContent`.
3. Sign both extensions with a profile that includes the app group of the parent app’s team. They do not need the Push Notifications entitlement themselves. The parent app does.
4. Set each extension’s deployment target to the same iOS version as the game.

Skip this section if you only need title-and-body alerts. Android images and carousels do not need an extra target. `MeheryMessagingService` and `MeheryCarouselReceiver` handle them.

### 1.8 Where the credentials go

Do not hard-code secrets in a scene that you commit if the project is public. For a private game project, the usual place is the inspector on your bootstrap object (the sample does this) or your own remote-config loader that fills `MeheryConfig` before `new MeheryClient`.

Host selection on `MeheryConfig`:

| `DevelopmentHost` | `Sandbox` | Server |
| --- | --- | --- |
| true | ignored | `https://<tenant>.pushapp.co.in` |
| false | true | `https://<tenant>.pushapp.net` |
| false | false | `https://<tenant>.pushapp.ai` |

`ServerUrlOverride`, when not empty, replaces that host entirely.

A legacy identifier of the form `tenant$channel` is still accepted. Prefer the full channel id (`name_numbers`).

Setup is done when a development build installs on a phone, Firebase is present, and the three credentials are ready to pass into `MeheryConfig`.

---

## Part 2. Implementation

Put this in one `MonoBehaviour` that lives for the whole session. The SDK creates a hidden object named `MeheryPush` and marks it `DontDestroyOnLoad`. Native code sends the token and notification taps to that object **by that name**. Do not create your own GameObject named `MeheryPush`, and do not rename it.

All public types are in the namespace `Mehery.Push`.

### 2.1 Order of calls

Use this order every cold start:

1. Build `MeheryConfig` and create `MeheryClient`.
2. Subscribe to `MeheryPushNative` events.
3. Call `MeheryPushNative.RequestToken()`.
4. When the token arrives, call `InitializeAndSendToken`.
5. After registration succeeds, call `Login` with your player id.
6. After login succeeds, send `InitPage` and your gameplay events.
7. After an event that should unlock a campaign, call `PollInApp` and show the message.
8. On notification tap, read `NotificationOpened` and open the matching screen.
9. On sign-out, call `Logout`.

`Login` and `SendEvent` made **before** registration finishes are kept and sent after it succeeds. You can call them early. They do not run until the device is registered.

### 2.2 Create the client

```csharp
using Mehery.Push;

MeheryClient client = new MeheryClient(new MeheryConfig
{
    Identifier = "demo_1751694691225",
    AppId = "<app id from Mehery>",
    AppSecret = "<app secret from Mehery>",
    Sandbox = true,
    DevelopmentHost = false,
});
```

`new MeheryClient` validates the identifier immediately. An empty identifier throws. The client stores a device id in `PlayerPrefs` the first time it is needed and reuses it, so Mehery sees one device across launches.

Useful reads after login:

- `client.IsDeviceRegistered`
- `client.UserId` — the id you passed to `Login`
- `client.GuestId` — the id Mehery assigned before login

### 2.3 Ask the phone for a token

Subscribe first, then request. Unsubscribe in `OnDestroy`.

```csharp
void OnEnable()
{
    MeheryPushNative.TokenReceived += OnToken;
    MeheryPushNative.TokenFailed += OnTokenFailed;
    MeheryPushNative.NotificationOpened += OnNotificationOpen;
    MeheryPushNative.InAppClosed += OnInAppClosed;
    MeheryPushNative.InAppLink += OnInAppLink;
    MeheryPushNative.RequestToken();
}

void OnDisable()
{
    MeheryPushNative.TokenReceived -= OnToken;
    MeheryPushNative.TokenFailed -= OnTokenFailed;
    MeheryPushNative.NotificationOpened -= OnNotificationOpen;
    MeheryPushNative.InAppClosed -= OnInAppClosed;
    MeheryPushNative.InAppLink -= OnInAppLink;
}
```

What `RequestToken` does:

- **Android.** On API 33+ it asks for notification permission, then reads the FCM token. The token string is delivered to `TokenReceived`.
- **iOS.** It asks for alert, badge, and sound, then registers with APNs. The hex APNs token is delivered to `TokenReceived`. The plugin also connects Firebase with that APNs token.
- **Editor.** Nothing is delivered. The console logs that a token exists only on a device.

`TokenFailed` means Firebase is missing, the user denied a step the OS treats as a hard failure, or the token came back empty. Registration cannot continue until a later `RequestToken` succeeds (for example after the player enables notifications in system settings and relaunches).

If your game already has an FCM or APNs token from its own Firebase code, you may skip `RequestToken` and pass that token into `InitializeAndSendToken`. Do not request two competing notification permission prompts.

### 2.4 Register the device

```csharp
void OnToken(string token)
{
    bool android = Application.platform == RuntimePlatform.Android;
    client.InitializeAndSendToken(
        android ? token : null,
        android ? null : token,
        registered =>
        {
            if (!registered)
            {
                Debug.LogWarning("Mehery device registration failed.");
                return;
            }
            client.Login(currentPlayerId, OnLoggedIn);
        });
}
```

Pass the FCM token as the first argument on Android. Pass the APNs token as the second argument on iOS. The other argument can be null.

On success the SDK:

- `POST /pushapp/api/device/register` the first time, or `POST /pushapp/api/update/token` if this install was already registered
- sends `app_open` and `App launch`
- sends `App install` once per install
- flushes any login or events that were queued

The callback argument is `false` when the token is empty or the server rejects the call. Filter `MeheryPush` in the log to see the HTTP status.

### 2.5 Login and logout

```csharp
client.Login(playerId, linked =>
{
    if (!linked)
    {
        return;
    }
    client.InitPage("home");
});
```

`playerId` is your own stable user id, the same id you will target in Mehery. It is not the push token and not the device id.

`Login`:

- calls `POST /pushapp/api/device/link`
- if the saved device cannot be linked, registers a new device id once and links again
- if the player id changes, it delinks the previous id first

```csharp
client.Logout(playerId, done =>
{
    // done == true when delink returned HTTP 200
});
```

`Logout` calls `POST /pushapp/api/device/delink`, clears the user, and registers the device again as a guest so the install can still receive anonymous campaigns.

Call `Logout` only after the device is registered. Calling it with an empty id does nothing and returns `false`.

### 2.6 Pages and custom events

`InitPage` is a shortcut for the event `page_open` with data `{ "page": "<name>" }`.

```csharp
client.InitPage("shop");

client.SendEvent("match_start", new Dictionary<string, object>
{
    { "source", "game" },
    { "screen_name", "play" },
    { "level", 3 },
},
sent => Debug.Log("match_start " + sent));
```

Event names and data keys must match the campaign or segment you built in Mehery. The SDK does not invent names. `SendEvent` posts to `/pushapp/api/v1/event` with the logged-in user id, or the guest id if the player has not logged in.

An event is skipped if the name is empty, or if registration finished but there is still no user id and no guest id.

For in-app tooltips and inline widgets, send `widget_open` with the placeholder id Mehery expects in `compare`:

```csharp
client.SendEvent("widget_open", new Dictionary<string, object>
{
    { "compare", "home_inline" },
});
```

Send `widget_open` once when that placeholder appears, not on every frame.

`Ping` (`POST /pushapp/api/ping`) is optional. Use it if you want a heartbeat after the device is registered. It returns `false` if you call it too early.

### 2.7 In-app messages

Campaigns are not pushed into the game by a socket in this package. The game asks for them.

```csharp
client.PollInApp(messages =>
{
    if (messages == null || messages.Length == 0)
    {
        return;
    }
    var message = messages[0];
    client.AckInApp(message);
    MeheryPushNative.ShowInApp(
        message.Kind,
        message.Html,
        message.Align,
        message.CrossColor,
        message.CrossBgColor,
        message.CrossBorderColor,
        message.Draggable);
});
```

Poll after login and after an event that should trigger a message (the sample polls after every successful gameplay event). `PollInApp` returns an empty array until the device is registered and an identity exists.

`MeheryInAppMessage` fields you will use:

| Field | Meaning |
| --- | --- |
| `Kind` | `roadblock`, `banner`, `bottomsheet`, `tooltip`, `inline`, `pip`, or `floater` |
| `Html` | Markup the native web view draws |
| `Align` | For example `bottom-right`, from the campaign style |
| `MessageId` | Required for ack and track |
| `Draggable` | Floater can be dragged when true |
| `Title`, `Body`, `ButtonLabels`, `ButtonValues` | Plain text, if you draw the message in Unity UI instead of the web view |

Ack when you show it (`POST /pushapp/api/v1/notification/in-app/ack`).

#### In-app button CTA and background click

Native WebView taps arrive on `MeheryPushNative.InAppLink` as either:

- JSON `{ "event": "cta", "data": { "label": "<button name>", "value": "<url>" } }` for a CTA button
- JSON `{ "event": "INAPP_OPEN", "data": { "value": "<url>" } }` when the campaign wires a background / image `notification_url`
- or a plain `http(s)` URL from link navigation

Match push CTA semantics: **`data.ctaId` = button name**, **`data.button_id` = URL/value**. Open the URL after tracking.

```csharp
void OnInAppLink(string payload)
{
    // Parse JSON from native (see sample OnNativeInAppLink), or handle a plain URL.
    string eventType = /* "cta" | "INAPP_OPEN" | "OPEN" | "" */;
    string buttonName = /* data.label */;
    string value = /* data.value or the plain URL */;

    bool isHttp = value.StartsWith("http://") || value.StartsWith("https://");
    bool isOpen = eventType == "INAPP_OPEN" || eventType == "OPEN";

    if (isOpen)
    {
        // Background / image engagement URL — event "open" (not cta).
        client.TrackInApp(message, "open", value);
    }
    else
    {
        // Button tap — ctaId is the button name; button_id is the URL/value.
        string ctaName = string.IsNullOrEmpty(buttonName) ? value : buttonName;
        client.TrackInApp(message, "cta", ctaName, value);
    }

    if (isHttp)
    {
        Application.OpenURL(value);
    }
    MeheryPushNative.HideInApp();
}
```

When the player closes the view, `InAppClosed` fires. Hide is also safe to call yourself.

`ShowInApp` only draws on a device. In the Editor it logs and returns.

Show one message at a time. The sample keeps a list, shows the first, and on close removes it and shows the next. Full parse + queue logic lives in the **Basic push** sample (`MeheryPushSample.cs`).

### 2.8 Notification taps

You do not draw the Android tray notification yourself. `MeheryMessagingService` does that, and `MeheryClickActivity` reports the open or the button tap to Mehery.

When the tap should open a screen inside the game, Mehery delivers the destination string to:

```csharp
void OnNotificationOpen(string destination)
{
    MeheryPushNative.ClearPendingOpen();
    string page = (destination ?? "").Trim().TrimStart('/');
    // page is a path such as "shop", or a full URL
}
```

Call `ClearPendingOpen` so a later launch does not open the same page again. If the destination contains `://`, the native side treats it as a URL. Otherwise it is an in-app route. The sample maps `play`, `shop`, `rewards`, `profile`, and `home` onto its tabs. Use the same route strings in the campaign’s click URL that you handle here.

`TrackNotification(clickToken, eventName, ctaId, buttonId)` is the C# call for an open or a button when your own code has the click token. `eventName` is `"open"` or `"cta"`. For push CTA buttons, **`ctaId` is the button title** and **`button_id` is the action id**. The Android click activity already tracks the tray tap. Call `TrackNotification` from C# when the game itself is the thing that observed the click.

### 2.9 What is stored on the device

`PlayerPrefs` keys (do not delete these while a player is installed, or Mehery will see a new device):

| Key | Contents |
| --- | --- |
| `mehery_device_id` | Stable id for this install |
| `mehery_device_registered` | Whether register succeeded |
| `mehery_device_token` | Last APNs or FCM token sent as `token` |
| `mehery_fcm_token` | Last FCM token |
| `mehery_user_id` | Last linked player |
| `mehery_guest_id` | Guest id from register |
| `mehery_session_id` | Session from link |
| `mehery_p_id` | Profile id |
| `mehery_app_install_tracked` | Stops `App install` from sending twice |

Android also stores the server URL and a pending notification route in shared preferences named `com.mehery.push`. iOS stores the pending route in `NSUserDefaults` under `mehery_pending_open`.

### 2.10 Rules

- Create **one** `MeheryClient` per game session. A second client writes the same `PlayerPrefs` keys.
- Call `RequestToken` once per launch, from a running scene, after the subscriptions exist. Calling it from a static constructor is too early. There is no Unity activity yet.
- Keep the caller object alive across scene loads, or put the client in a `DontDestroyOnLoad` object of your own. The hidden `MeheryPush` runner survives scene loads. Your event handlers do not, unless you do.
- Callbacks arrive on the Unity main thread via the runner. You may change UI from them.
- Registration, login, and events need a network connection. Failures are `false` on the callback and a `Debug.LogWarning` starting with `[MeheryPush]`.
- Do not log `AppSecret` or push tokens in release builds.

---

## Part 3. Example app

The sample is `Samples~/Basic/MeheryPushSample.cs`, shown in Package Manager as **Basic push**. It is a small game shell called Arena. It is the reference for Part 2. It is not a library you have to ship.

### 3.1 Put it in a scene

1. Finish Part 1, including Firebase, and import the **Basic push** sample.
2. Create an empty scene, or use a test scene that is not your production boot scene.
3. Create an empty GameObject, for example `MeherySample`.
4. Add the `MeheryPushSample` component.
5. Fill the inspector:

| Field | Set it to |
| --- | --- |
| `identifier` | Channel id from Mehery, such as `demo_1751694691225` |
| `appId` | Mehery app id |
| `appSecret` | Mehery app secret |
| `sandbox` | Checked for `pushapp.net`. Ignored when development host is checked. |
| `developmentHost` | Checked for `pushapp.co.in`. Uncheck for sandbox or production. |
| `playerId` | Leave empty. The name typed on the login screen is the user id. |

6. Add this scene to **File → Build Settings** and build to a device. Editor Play Mode stops at “No push token”.

### 3.2 What the player sees

**Login.** Status starts as “Waiting for push token…”. After `RequestToken` and a successful `InitializeAndSendToken`, status becomes “Phone registered. Type your player name.” The player types a name and presses **Play**. That name is `Login`’s user id. The **Play** button stays disabled until registration has succeeded.

**Home.** Four tabs. The signed-in name is shown in the header. Status text shows the last SDK result.

| Tab | Buttons | Event sent |
| --- | --- | --- |
| Play | Start match | `match_start` |
| Play | Practice | `practice_start` |
| Shop | View on Sword or Shield | `view_item` with `item_id` `sword` or `shield` |
| Shop | Add | `add_to_cart` with the same `item_id` |
| Rewards | Claim daily gift | `daily_reward` with `item_id` `daily_gift` |
| Rewards | Check messages | `PollInApp` only, no extra event |
| Profile | Sign out | `Logout` |

Opening a tab also sends `play_open`, `shop_open`, `rewards_open`, or `profile_open`. Login sends `page_open` for `home`, then `widget_open` for the placeholders `home_inline` and `home_tooltip`.

Every event payload includes `source` = `game` and `screen_name` set to the tab. Shop and rewards also send `item_id`.

A successful event immediately polls in-app messages. If Mehery returns HTML, the sample calls `ShowInApp` and acks the message. A link tap tracks `cta` and opens http(s) URLs. The close control hides the view and shows the next message if one is waiting.

**Sign out.** Profile → Sign out calls `Logout`, returns to the login screen, and clears the saved name.

**Next launch.** The sample stores the signed-in name in `PlayerPrefs` (`mehery_signed_in_user`) together with `Application.version`. If the version is unchanged, it skips the login screen and calls `Login` again after registration. A new `Application.version` shows the login screen again. That version check belongs to the sample, not to the SDK.

### 3.3 Notification routes in the sample

A notification tap calls `OnNotificationOpen`. The sample only reacts when a player is already signed in. The destination, with a leading `/` removed, is matched ignoring case:

| Destination | Result |
| --- | --- |
| `play` | Play tab, and sends `play_open` |
| `shop` | Shop tab, and sends `shop_open` |
| `rewards` | Rewards tab, and sends `rewards_open` |
| `profile` | Profile tab, and sends `profile_open` |
| `home` | Play tab, no extra event |
| anything else, or empty | Ignored |

Use one of those words as the campaign’s in-app route if you want the sample to move tabs. A full `https://` URL is opened by the native click handler instead of switching tabs.

### 3.4 How to test the sample

1. Install the build, allow notifications, and wait until the login screen says the phone is registered.
2. In logcat or the Xcode console, filter `MeheryPush`. You want `registered=true`, then `login=true`.
3. Sign in with a player id you can search in Mehery.
4. Open Shop and press View. You want `view_item=true`.
5. In Mehery, confirm the device is on this channel and the event arrived. Then send a push to that player.
6. Put the app in the background and confirm the tray banner. Tap it. If the route is `shop`, the sample should land on Shop.
7. Trigger an in-app campaign for an event you can press in the sample, for example `match_start` or `page_open` on `home`. Press the matching button, or sign in again, and confirm the overlay. Press the campaign button and confirm a `cta` track in the log (`in-app cta=true`).

If registration stays false, check the host flags first. A development identifier sent to `pushapp.ai`, or the reverse, fails with an HTTP warning in the `MeheryPush` log. Then check that the identifier, app id, and app secret are the set for that host.

### 3.5 Move from the sample to your game

Keep the sample’s sequence. Replace the UI.

1. Your boot object creates `MeheryClient` and calls `RequestToken` the same way `Start` does.
2. Your account system calls `Login` with the real account id where the sample calls `SignIn`.
3. Your screen router calls `InitPage` with your screen name where the sample calls `InitPage("home")`.
4. Your buttons call `SendEvent` with the event names your campaigns use. The names in the table above are examples for Arena, not required names.
5. Your UI calls `PollInApp` at the moments a campaign should appear. Showing the native HTML overlay can stay as it is in `ShowNativeInApp`.
6. Your router handles `NotificationOpened` with your own routes. Delete the Arena tab names when you leave the sample.
7. Your sign-out button calls `Logout`.

You can delete `MeheryPushSample` from the production scene after your own script covers that list. Leave the `Runtime` scripts and the `Plugins` folder in the project. Those are the SDK.
