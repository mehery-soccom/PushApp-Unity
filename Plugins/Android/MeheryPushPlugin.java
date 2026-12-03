package com.mehery.push;

import android.app.Activity;
import android.os.Build;
import com.unity3d.player.UnityPlayer;
import java.lang.reflect.InvocationHandler;
import java.lang.reflect.Method;
import java.lang.reflect.Proxy;

/**
 * First-cut Android bridge. Unity's C# cannot ask Firebase for a token.
 * This file does only that, then sends the token to the C# object named MeheryPush.
 * Firebase is loaded by reflection so this file still compiles before the game adds Firebase.
 */
public final class MeheryPushPlugin {
    private static final int PERMISSION_REQUEST = 4101;
    static final String PREFS = "com.mehery.push";
    static final String SERVER_URL = "server_url";

    private MeheryPushPlugin() {}

    public static void showInApp(String kind, String html, String align) {
        showInApp(kind, html, align, "", "", "", false, 0, 0);
    }

    public static void showInApp(String kind, String html, String align, String crossColor, String crossBgColor, String crossBorderColor) {
        showInApp(kind, html, align, crossColor, crossBgColor, crossBorderColor, false, 0, 0);
    }

    public static void showInApp(String kind, String html, String align, String crossColor, String crossBgColor, String crossBorderColor, boolean draggable) {
        showInApp(kind, html, align, crossColor, crossBgColor, crossBorderColor, draggable, 0, 0);
    }

    public static void showInApp(String kind, String html, String align, String crossColor, String crossBgColor, String crossBorderColor, boolean draggable, int widthPct, int heightPct) {
        MeheryInAppOverlay.show(kind, html, align, crossColor, crossBgColor, crossBorderColor, draggable, widthPct, heightPct);
    }

    public static void hideInApp() {
        MeheryInAppOverlay.hide();
    }

    static void notifyUnity(String method, String message) {
        send(method, message == null ? "" : message);
    }

    public static void setServerUrl(String url) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null || url == null || url.length() == 0) {
            return;
        }
        activity.getSharedPreferences(PREFS, Activity.MODE_PRIVATE)
                .edit()
                .putString(SERVER_URL, url)
                .apply();
    }

    public static void setTrackContext(String server, String deviceId, String userId, String profileId, String sessionId, String channelId) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            return;
        }
        android.content.SharedPreferences.Editor editor = activity.getSharedPreferences(PREFS, Activity.MODE_PRIVATE).edit();
        if (server != null && server.length() > 0) {
            editor.putString(SERVER_URL, server);
        }
        editor.putString("device_id", deviceId == null ? "" : deviceId);
        editor.putString("user_id", userId == null ? "" : userId);
        editor.putString("p_id", profileId == null ? "" : profileId);
        editor.putString("session_id", sessionId == null ? "" : sessionId);
        editor.putString("channel_id", channelId == null ? "" : channelId);
        editor.apply();
    }

    public static void clearPendingOpen() {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            return;
        }
        activity.getSharedPreferences(PREFS, Activity.MODE_PRIVATE).edit().remove("pending_open").apply();
    }

    public static void requestToken() {
        final Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            fail("No Unity activity.");
            return;
        }
        String pending = activity.getSharedPreferences(PREFS, Activity.MODE_PRIVATE).getString("pending_open", "");
        if (pending != null && pending.length() > 0) {
            activity.getSharedPreferences(PREFS, Activity.MODE_PRIVATE).edit().remove("pending_open").apply();
            send("OnNotificationOpen", pending);
        }
        if (Build.VERSION.SDK_INT >= 33) {
            activity.requestPermissions(
                    new String[]{"android.permission.POST_NOTIFICATIONS"},
                    PERMISSION_REQUEST);
        }
        try {
            Class<?> messagingClass = Class.forName("com.google.firebase.messaging.FirebaseMessaging");
            Object messaging = messagingClass.getMethod("getInstance").invoke(null);
            final Object task = messagingClass.getMethod("getToken").invoke(messaging);
            Class<?> listenerClass = Class.forName("com.google.android.gms.tasks.OnCompleteListener");
            Object listener = Proxy.newProxyInstance(
                    listenerClass.getClassLoader(),
                    new Class<?>[]{listenerClass},
                    new InvocationHandler() {
                        @Override
                        public Object invoke(Object proxy, Method method, Object[] args) {
                            String name = method.getName();
                            if ("onComplete".equals(name) && args != null && args.length > 0) {
                                deliver(args[0]);
                                return null;
                            }
                            if ("hashCode".equals(name)) {
                                return System.identityHashCode(proxy);
                            }
                            if ("equals".equals(name)) {
                                return args != null && args.length > 0 && proxy == args[0];
                            }
                            if ("toString".equals(name)) {
                                return "MeheryOnCompleteListener";
                            }
                            return null;
                        }
                    });
            task.getClass().getMethod("addOnCompleteListener", listenerClass).invoke(task, listener);
        } catch (ClassNotFoundException missing) {
            fail("Firebase Messaging is not in this build. Add the Firebase Unity SDK, or pass the FCM token from the game.");
        } catch (Exception error) {
            fail(error.getMessage() == null ? "FCM token request failed." : error.getMessage());
        }
    }

    private static void deliver(Object task) {
        try {
            boolean success = (Boolean) task.getClass().getMethod("isSuccessful").invoke(task);
            if (!success) {
                fail("FCM getToken was not successful.");
                return;
            }
            Object result = task.getClass().getMethod("getResult").invoke(task);
            if (result == null) {
                fail("FCM token was empty.");
                return;
            }
            send("OnNativeToken", result.toString());
        } catch (Exception error) {
            fail(error.getMessage() == null ? "FCM token read failed." : error.getMessage());
        }
    }

    private static void fail(String message) {
        send("OnNativeTokenFailed", message == null ? "token failed" : message);
    }

    private static void send(final String method, final String message) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null || activity instanceof MeheryInAppActivity) {
            UnityPlayer.UnitySendMessage("MeheryPush", method, message);
            return;
        }
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                UnityPlayer.UnitySendMessage("MeheryPush", method, message);
            }
        });
    }
}
