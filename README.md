# Mehery PushApp for Unity

Unity package `pushapp.uge`. A game adds this one package and uses it for both Android and iOS. The game sets the Mehery channel id as `Identifier`. The package talks to the same PushApp APIs as the Flutter SDK.

Version 0.1.0 registers the device, logs a player in and out, sends events, shows in-app HTML, and displays notifications with open, button, and dismiss tracking.

## Install

The game needs Unity 2021.3 or newer.

1. Open **Window → Package Manager → + → Add package from git URL**.
2. Paste the repository URL with the version tag: `https://github.com/mehery-soccom/PushApp-Unity.git#v0.1.0`.
3. Import the sample **Basic push** if you want a test scene.

The full setup, call order, and sample walkthrough are in [docs/Mehery-Unity-SDK-Technical-Guide.md](docs/Mehery-Unity-SDK-Technical-Guide.md).

For a local copy, choose **Add package from disk** and select this folder's `package.json`.

## What the game sets

```csharp
var client = new MeheryClient(new MeheryConfig
{
    Identifier = "unity_1796109093135",
    Sandbox = false,
    DevelopmentHost = false,
});
```

`Identifier` is the channel id from Mehery. The tenant is the text before the first `_`, so that example calls `https://unity.pushapp.ai`.

| Flag | Host |
| --- | --- |
| `DevelopmentHost` checked | `https://<tenant>.pushapp.co.in` |
| `Sandbox` checked | `https://<tenant>.pushapp.net` |
| Both unchecked | `https://<tenant>.pushapp.ai` |

`AppId` and `AppSecret` are optional. Leave them empty when the channel does not use app keys. When set, they are sent as `X-App-Id` and `X-App-Key`.

The game still adds Firebase itself: the Firebase Unity Messaging package, `google-services.json` for Android, and `GoogleService-Info.plist` for iOS. Enable Push Notifications on the iOS target. The editor has no push token, so registration runs on a device build.

## What the game calls

```csharp
client.InitializeAndSendToken(fcmToken, apnsToken, registered =>
{
    client.Login("player-1", linked =>
    {
        client.InitPage("home");
        client.SendEvent("game_start", new Dictionary<string, object> { { "level", 1 } });
    });
});
```

`InitPage` sends `page_open`. Logout calls `device/delink`, then registers the device again as a guest. Login and events made before registration finishes are kept and sent after it succeeds.

In-app campaigns return HTML. The package shows that HTML and tracks close, link, and button actions. Notification taps and action buttons are tracked on the push track API.

## iOS notification extensions

Image and button notifications on iOS use the service and content extensions in `Plugins/iOS/NotificationService` and `Plugins/iOS/NotificationContent`. After the iOS export, those two targets have to be part of the Xcode project, with the Push Notifications capability on the app. Android merges `Plugins/Android/AndroidManifest.xml` on its own.
