package com.mehery.push;

import android.app.ActivityManager;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.os.Build;
import android.util.Log;
import androidx.core.app.NotificationCompat;
import com.google.firebase.messaging.FirebaseMessagingService;
import com.google.firebase.messaging.RemoteMessage;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLDecoder;
import java.util.ArrayList;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import org.json.JSONArray;

/**
 * Mehery puts the visible text in the data payload, the same way the Flutter
 * apps do. Android only draws a tray banner for a notification payload, so
 * this service posts one from data title and body.
 */
public final class MeheryMessagingService extends FirebaseMessagingService {
    private static final String TAG = "MeheryPush";
    private static final String CHANNEL_ID = "mehery_push";
    private static String lastPushKey = "";
    private static long lastPushAt = 0L;

    @Override
    public void onMessageReceived(RemoteMessage remoteMessage) {
        Map<String, String> data = remoteMessage.getData();
        RemoteMessage.Notification notification = remoteMessage.getNotification();
        if (notification != null && !isInForeground()) {
            Log.i(TAG, "notification payload left for the system tray");
            return;
        }

        String title = first(data, "title", "message1");
        String body = first(data, "body", "message", "message2");
        if (title == null && notification != null) {
            title = notification.getTitle();
        }
        if (body == null && notification != null) {
            body = notification.getBody();
        }
        boolean hasData = data != null && !data.isEmpty();
        if (!hasData && notification == null) {
            return;
        }
        if (title == null || title.trim().length() == 0) {
            title = "Notification";
        }
        if (body == null || body.trim().length() == 0) {
            body = "You have a new message";
        }
        if (isDuplicate(title, body)) {
            Log.i(TAG, "skipped duplicate push title=" + title);
            return;
        }
        Log.i(TAG, "showing push title=" + title);
        show(data, title, body);
    }

    private static boolean isDuplicate(String title, String body) {
        String key = (title == null ? "" : title) + "\n" + (body == null ? "" : body);
        long now = android.os.SystemClock.elapsedRealtime();
        if (key.equals(lastPushKey) && now - lastPushAt < 3000L) {
            return true;
        }
        lastPushKey = key;
        lastPushAt = now;
        return false;
    }

    private static String first(Map<String, String> data, String... keys) {
        if (data == null) {
            return null;
        }
        for (String key : keys) {
            String value = data.get(key);
            if (value != null && value.trim().length() > 0) {
                return value;
            }
        }
        return null;
    }

    private boolean isInForeground() {
        ActivityManager manager = (ActivityManager) getSystemService(ACTIVITY_SERVICE);
        if (manager == null) {
            return false;
        }
        List<ActivityManager.RunningAppProcessInfo> processes = manager.getRunningAppProcesses();
        if (processes == null) {
            return false;
        }
        int pid = android.os.Process.myPid();
        for (ActivityManager.RunningAppProcessInfo process : processes) {
            if (process.pid == pid) {
                return process.importance == ActivityManager.RunningAppProcessInfo.IMPORTANCE_FOREGROUND;
            }
        }
        return false;
    }

    private void show(Map<String, String> data, String title, String body) {
        NotificationManager manager = (NotificationManager) getSystemService(NOTIFICATION_SERVICE);
        if (manager == null) {
            return;
        }
        if (Build.VERSION.SDK_INT >= 26) {
            NotificationChannel channel = new NotificationChannel(
                    CHANNEL_ID,
                    "Mehery",
                    NotificationManager.IMPORTANCE_HIGH);
            channel.setDescription("Mehery push");
            manager.createNotificationChannel(channel);
        }

        int icon = getApplicationInfo().icon;
        if (icon == 0) {
            icon = android.R.drawable.ic_dialog_info;
        }

        int requestCode = (int) (System.currentTimeMillis() & 0x7fffffff);
        String clickToken = clickToken(data);
        String messageId = first(data, "messageId", "message_id");
        String filterId = first(data, "filterId", "filter_id");
        String notificationKey = first(data, "notification_id", "notificationId");
        String openUrl = openUrl(data);
        List<String> images = imageUrls(data);
        if (images.size() > 1) {
            MeheryCarouselReceiver.show(this, title, body, clickToken == null ? "" : clickToken, openUrl, images, 0, messageId, filterId, notificationKey);
            return;
        }
        Bitmap picture = images.size() == 1 ? downloadBitmap(images.get(0)) : null;
        NotificationCompat.Builder builder = new NotificationCompat.Builder(this, CHANNEL_ID)
                .setSmallIcon(icon)
                .setContentTitle(title)
                .setContentText(body)
                .setAutoCancel(true)
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setContentIntent(clickPending(clickToken, requestCode, "opened", "", "", messageId, filterId, notificationKey, openUrl, requestCode));
        if (picture != null) {
            builder.setLargeIcon(picture);
            builder.setStyle(new NotificationCompat.BigPictureStyle().bigPicture(picture).bigLargeIcon((Bitmap) null));
        } else {
            builder.setStyle(new NotificationCompat.BigTextStyle().bigText(body));
        }
        addButton(builder, data, "title1", "url1", "action1", messageId, filterId, notificationKey, requestCode, requestCode + 1);
        addButton(builder, data, "title2", "url2", "action2", messageId, filterId, notificationKey, requestCode, requestCode + 2);
        addButton(builder, data, "title3", "url3", "action3", messageId, filterId, notificationKey, requestCode, requestCode + 3);
        manager.notify(requestCode, builder.build());
    }

    static String openUrl(Map<String, String> data) {
        String value = first(data,
                "notification_url",
                "notificationUrl",
                "deeplink",
                "deep_link",
                "deepLink",
                "click_url",
                "clickUrl",
                "landing_url",
                "landingUrl",
                "link",
                "url");
        if (value == null) {
            return "";
        }
        String text = value.trim();
        if (text.contains("://") || text.startsWith("/") || text.matches("[A-Za-z0-9_-]+")) {
            return text;
        }
        return "";
    }

    static List<String> imageUrls(Map<String, String> data) {
        LinkedHashSet<String> urls = new LinkedHashSet<String>();
        if (data == null) {
            return new ArrayList<String>();
        }
        String[] keys = {
            "images", "image_urls", "imageUrls", "carousel_images", "carouselImages",
            "imageUrl", "image_url", "image", "imageURL"
        };
        for (String key : keys) {
            addImageValues(urls, data.get(key));
        }
        for (int i = 1; i <= 8; i++) {
            addImageValues(urls, data.get("image" + i));
            addImageValues(urls, data.get("image_" + i));
        }
        return new ArrayList<String>(urls);
    }

    private static void addImageValues(LinkedHashSet<String> urls, String raw) {
        String value = clean(raw);
        if (value.length() == 0) {
            return;
        }
        value = value.replace("\\/", "/");
        try {
            value = URLDecoder.decode(value, "UTF-8");
        } catch (Exception ignored) {
        }
        if (value.startsWith("\"") && value.endsWith("\"") && value.length() >= 2) {
            value = value.substring(1, value.length() - 1);
        }
        if (value.startsWith("[") && value.endsWith("]")) {
            try {
                JSONArray array = new JSONArray(value);
                for (int i = 0; i < array.length(); i++) {
                    addImageValues(urls, array.optString(i));
                }
                return;
            } catch (Exception ignored) {
            }
        }
        Matcher links = Pattern.compile("https?://[^\\s\"'<>\\]),]+", Pattern.CASE_INSENSITIVE).matcher(value);
        while (links.find()) {
            urls.add(links.group());
        }
    }

    static Bitmap downloadBitmap(String imageUrl) {
        HttpURLConnection connection = null;
        try {
            connection = (HttpURLConnection) new URL(imageUrl).openConnection();
            connection.setInstanceFollowRedirects(true);
            connection.setConnectTimeout(12000);
            connection.setReadTimeout(12000);
            connection.setRequestProperty("Accept", "image/*");
            connection.connect();
            if (connection.getResponseCode() != 200) {
                Log.w(TAG, "image HTTP " + connection.getResponseCode());
                return null;
            }
            Bitmap bitmap = BitmapFactory.decodeStream(connection.getInputStream());
            if (bitmap == null) {
                return null;
            }
            int max = 1024;
            int width = bitmap.getWidth();
            int height = bitmap.getHeight();
            if (width <= max && height <= max) {
                return bitmap;
            }
            float scale = Math.min(max / (float) width, max / (float) height);
            return Bitmap.createScaledBitmap(bitmap, Math.max(1, (int) (width * scale)), Math.max(1, (int) (height * scale)), true);
        } catch (Exception error) {
            Log.w(TAG, "image failed " + error.getMessage());
            return null;
        } finally {
            if (connection != null) {
                connection.disconnect();
            }
        }
    }

    private static String clean(String value) {
        if (value == null) {
            return "";
        }
        String text = value.trim();
        if (text.length() >= 2 && text.charAt(0) == '"' && text.charAt(text.length() - 1) == '"') {
            text = text.substring(1, text.length() - 1);
        }
        text = text.replace("\\\"", "\"").trim();
        try {
            text = URLDecoder.decode(text, "UTF-8").trim();
        } catch (Exception ignored) {
        }
        return text;
    }

    private void addButton(NotificationCompat.Builder builder, Map<String, String> data, String titleKey, String urlKey, String buttonId, String messageId, String filterId, String notificationKey, int notificationId, int requestCode) {
        if (data == null) {
            return;
        }
        String label = data.get(titleKey);
        String url = data.get(urlKey);
        if (label == null || label.trim().length() == 0) {
            return;
        }
        String machine = data.get(buttonId);
        if (machine == null || machine.trim().length() == 0) {
            machine = data.get("button_id" + buttonId.replace("action", ""));
        }
        builder.addAction(0, label.trim(), clickPending(clickToken(data), notificationId, "cta", label.trim(), machine == null ? "" : machine.trim(), messageId, filterId, notificationKey, url == null ? "" : url, requestCode));
    }

    private static String clickToken(Map<String, String> data) {
        return first(data, "t", "click_token", "clickToken", "track_token", "trackToken");
    }

    private PendingIntent clickPending(String clickToken, int notificationId, String trackEvent, String ctaId, String buttonId, String messageId, String filterId, String notificationKey, String url, int requestCode) {
        Intent intent = new Intent(this, MeheryClickActivity.class);
        intent.putExtra(MeheryClickActivity.EXTRA_CLICK_TOKEN, clickToken == null ? "" : clickToken);
        intent.putExtra(MeheryClickActivity.EXTRA_NOTIFICATION_ID, notificationId);
        intent.putExtra(MeheryClickActivity.EXTRA_TRACK_EVENT, trackEvent);
        intent.putExtra(MeheryClickActivity.EXTRA_CTA_ID, ctaId == null ? "" : ctaId);
        intent.putExtra(MeheryClickActivity.EXTRA_BUTTON_ID, buttonId == null ? "" : buttonId);
        intent.putExtra(MeheryClickActivity.EXTRA_MESSAGE_ID, messageId == null ? "" : messageId);
        intent.putExtra(MeheryClickActivity.EXTRA_FILTER_ID, filterId == null ? "" : filterId);
        intent.putExtra(MeheryClickActivity.EXTRA_NOTIFICATION_KEY, notificationKey == null ? "" : notificationKey);
        intent.putExtra(MeheryClickActivity.EXTRA_URL, url == null ? "" : url);
        intent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        return PendingIntent.getActivity(
                this,
                requestCode,
                intent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }
}
