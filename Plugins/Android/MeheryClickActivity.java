package com.mehery.push;

import android.app.Activity;
import android.app.NotificationManager;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Bundle;
import android.util.Log;
import java.io.OutputStreamWriter;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;

/**
 * Notification bar tap and CTA buttons land here.
 * The track call matches the Flutter push track body: t, event, and ctaId.
 */
public final class MeheryClickActivity extends Activity {
    static final String EXTRA_CLICK_TOKEN = "click_token";
    static final String EXTRA_NOTIFICATION_ID = "notification_id";
    static final String EXTRA_TRACK_EVENT = "track_event";
    static final String EXTRA_CTA_ID = "cta_id";
    static final String EXTRA_BUTTON_ID = "button_id";
    static final String EXTRA_MESSAGE_ID = "message_id";
    static final String EXTRA_FILTER_ID = "filter_id";
    static final String EXTRA_NOTIFICATION_KEY = "notification_key";
    static final String EXTRA_URL = "cta_url";

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        Intent intent = getIntent();
        String token = extra(intent, EXTRA_CLICK_TOKEN);
        String event = extra(intent, EXTRA_TRACK_EVENT);
        String ctaId = extra(intent, EXTRA_CTA_ID);
        String buttonId = extra(intent, EXTRA_BUTTON_ID);
        String messageId = extra(intent, EXTRA_MESSAGE_ID);
        String filterId = extra(intent, EXTRA_FILTER_ID);
        String notificationKey = extra(intent, EXTRA_NOTIFICATION_KEY);
        String url = extra(intent, EXTRA_URL);
        int notificationId = intent == null ? -1 : intent.getIntExtra(EXTRA_NOTIFICATION_ID, -1);
        if (event.length() == 0) {
            event = "opened";
        }
        if (token.length() > 0) {
            String openCta = "opened".equals(event) ? url : ("cta".equals(event) ? ctaId : "");
            track(token, event, openCta, "cta".equals(event) ? buttonId : "", messageId, filterId, notificationKey);
        }
        if (url.contains("://")) {
            try {
                Intent view = new Intent(Intent.ACTION_VIEW, Uri.parse(url));
                view.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
                startActivity(view);
            } catch (Exception error) {
                Log.e("MeheryPush", "CTA url failed " + error.getMessage());
                openApp(url);
            }
        } else {
            openApp(url);
        }
        if (notificationId != -1) {
            NotificationManager manager = (NotificationManager) getSystemService(NOTIFICATION_SERVICE);
            if (manager != null) {
                manager.cancel(notificationId);
            }
        }
        finish();
    }

    private void openApp(String route) {
        Intent launch = getPackageManager().getLaunchIntentForPackage(getPackageName());
        if (launch != null) {
            launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP);
            startActivity(launch);
        }
        if (route == null || route.length() == 0) {
            return;
        }
        getSharedPreferences(MeheryPushPlugin.PREFS, MODE_PRIVATE).edit().putString("pending_open", route).apply();
        final String page = route;
        new android.os.Handler(android.os.Looper.getMainLooper()).postDelayed(new Runnable() {
            @Override
            public void run() {
                try {
                    com.unity3d.player.UnityPlayer.UnitySendMessage("MeheryPush", "OnNotificationOpen", page);
                } catch (Exception error) {
                    Log.w("MeheryPush", "page route failed " + error.getMessage());
                }
            }
        }, 400);
    }

    private void track(final String token, final String event, final String ctaId, final String buttonId, final String messageId, final String filterId, final String notificationKey) {
        SharedPreferences prefs = getSharedPreferences(MeheryPushPlugin.PREFS, MODE_PRIVATE);
        final String server = prefs.getString(MeheryPushPlugin.SERVER_URL, "");
        final String deviceId = prefs.getString("device_id", "");
        final String userId = prefs.getString("user_id", "");
        final String profileId = prefs.getString("p_id", "");
        final String sessionId = prefs.getString("session_id", "");
        if (server.length() == 0) {
            Log.w("MeheryPush", "push track skipped, server url is empty");
            return;
        }
        new Thread(new Runnable() {
            @Override
            public void run() {
                HttpURLConnection connection = null;
                try {
                    StringBuilder json = new StringBuilder();
                    json.append("{\"t\":\"").append(escape(token)).append("\",\"event\":\"").append(escape(event)).append("\"");
                    field(json, "messageId", messageId);
                    field(json, "filterId", filterId);
                    field(json, "notificationId", notificationKey);
                    field(json, "user_id", userId);
                    field(json, "device_id", deviceId);
                    if (userId.length() > 0 && deviceId.length() > 0) {
                        field(json, "contact_id", userId + "_" + deviceId);
                    }
                    field(json, "p_id", profileId);
                    field(json, "session_id", sessionId);
                    if ("dismissed".equals(event)) {
                        json.append(",\"data\":{}");
                    } else if ("opened".equals(event) && ctaId.length() > 0) {
                        json.append(",\"data\":{\"ctaId\":\"").append(escape(ctaId)).append("\"}");
                    } else if ("cta".equals(event)) {
                        json.append(",\"data\":{\"ctaId\":\"").append(escape(ctaId)).append("\",\"button_id\":\"").append(escape(buttonId)).append("\"}");
                    }
                    if ("cta".equals(event) && ctaId.length() > 0) {
                        field(json, "ctaId", ctaId);
                    }
                    json.append("}");
                    connection = (HttpURLConnection) new URL(server + "/pushapp/api/v1/notification/push/track").openConnection();
                    connection.setRequestMethod("POST");
                    connection.setRequestProperty("Content-Type", "application/json");
                    connection.setRequestProperty("X-OS-Name", "Android");
                    connection.setDoOutput(true);
                    connection.setConnectTimeout(15000);
                    connection.setReadTimeout(15000);
                    OutputStreamWriter writer = new OutputStreamWriter(connection.getOutputStream(), StandardCharsets.UTF_8);
                    writer.write(json.toString());
                    writer.close();
                    Log.i("MeheryPush", "push track " + event + " " + connection.getResponseCode());
                } catch (Exception error) {
                    Log.e("MeheryPush", "push track failed " + error.getMessage());
                } finally {
                    if (connection != null) {
                        connection.disconnect();
                    }
                }
            }
        }).start();
    }

    private static void field(StringBuilder json, String key, String value) {
        if (value == null || value.length() == 0) {
            return;
        }
        json.append(",\"").append(key).append("\":\"").append(escape(value)).append("\"");
    }

    private static String extra(Intent intent, String key) {
        if (intent == null) {
            return "";
        }
        String value = intent.getStringExtra(key);
        return value == null ? "" : value.trim();
    }

    private static String escape(String value) {
        return value.replace("\\", "\\\\").replace("\"", "\\\"");
    }
}
