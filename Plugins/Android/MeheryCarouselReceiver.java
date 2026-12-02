package com.mehery.push;

import android.app.AlarmManager;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.os.Build;
import androidx.core.app.NotificationCompat;
import java.util.ArrayList;
import java.util.List;
import org.json.JSONArray;

/**
 * Several images advance on their own, with a dot for each picture.
 * Same timing as the Mehery admin carousel: a new picture every 3 seconds.
 */
public final class MeheryCarouselReceiver extends BroadcastReceiver {
    private static final String ACTION_TICK = "com.mehery.push.CAROUSEL_TICK";
    private static final String ACTION_STOP = "com.mehery.push.CAROUSEL_STOP";
    private static final String PREFS = "mehery_carousel";
    private static final int NOTIFICATION_ID = 4242;
    private static final long STEP_MS = 3000;

    @Override
    public void onReceive(Context context, Intent intent) {
        if (intent == null || intent.getAction() == null) {
            return;
        }
        final PendingResult pending = goAsync();
        final Context app = context.getApplicationContext();
        final String action = intent.getAction();
        new Thread(new Runnable() {
            @Override
            public void run() {
                try {
                    if (ACTION_STOP.equals(action)) {
                        cancel(app);
                        return;
                    }
                    SharedPreferences prefs = app.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
                    List<String> images = read(prefs.getString("images", "[]"));
                    if (images.size() < 2) {
                        cancel(app);
                        return;
                    }
                    int index = prefs.getInt("index", 0);
                    if (ACTION_TICK.equals(action)) {
                        index = (index + 1) % images.size();
                        prefs.edit().putInt("index", index).apply();
                    }
                    if (index < 0 || index >= images.size()) {
                        index = 0;
                    }
                    post(app, prefs, images, index);
                } finally {
                    pending.finish();
                }
            }
        }).start();
    }

    static void show(Context context, String title, String body, String clickToken, String openUrl, List<String> images, int index, String messageId, String filterId, String notificationId) {
        if (images == null || images.size() < 2) {
            return;
        }
        int safe = index;
        if (safe < 0 || safe >= images.size()) {
            safe = 0;
        }
        JSONArray array = new JSONArray();
        for (String image : images) {
            array.put(image);
        }
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
                .edit()
                .putString("title", title)
                .putString("body", body)
                .putString("click_token", clickToken == null ? "" : clickToken)
                .putString("open_url", openUrl == null ? "" : openUrl)
                .putString("message_id", messageId == null ? "" : messageId)
                .putString("filter_id", filterId == null ? "" : filterId)
                .putString("notification_key", notificationId == null ? "" : notificationId)
                .putString("images", array.toString())
                .putInt("index", safe)
                .apply();
        post(context.getApplicationContext(), context.getSharedPreferences(PREFS, Context.MODE_PRIVATE), images, safe);
    }

    private static void post(Context context, SharedPreferences prefs, List<String> images, int index) {
        String title = prefs.getString("title", "Notification");
        String body = prefs.getString("body", "");
        String token = prefs.getString("click_token", "");
        String openUrl = prefs.getString("open_url", "");
        Bitmap picture = MeheryMessagingService.downloadBitmap(images.get(index));
        if (picture != null) {
            picture = withDots(picture, index, images.size());
        }

        NotificationManager manager = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        if (manager == null) {
            return;
        }
        if (Build.VERSION.SDK_INT >= 26) {
            NotificationChannel channel = new NotificationChannel("mehery_push", "Mehery", NotificationManager.IMPORTANCE_HIGH);
            manager.createNotificationChannel(channel);
        }
        int icon = context.getApplicationInfo().icon;
        if (icon == 0) {
            icon = android.R.drawable.ic_dialog_info;
        }
        NotificationCompat.Builder builder = new NotificationCompat.Builder(context, "mehery_push")
                .setSmallIcon(icon)
                .setContentTitle(title)
                .setContentText(body)
                .setAutoCancel(true)
                .setOnlyAlertOnce(true)
                .setPriority(NotificationCompat.PRIORITY_HIGH)
                .setContentIntent(click(context, token, openUrl))
                .setDeleteIntent(stop(context));
        if (picture != null) {
            builder.setLargeIcon(picture);
            builder.setStyle(new NotificationCompat.BigPictureStyle().bigPicture(picture).bigLargeIcon((Bitmap) null));
        }
        manager.notify(NOTIFICATION_ID, builder.build());
        schedule(context);
    }

    private static Bitmap withDots(Bitmap source, int index, int total) {
        Bitmap base = source.copy(Bitmap.Config.ARGB_8888, true);
        if (base == null) {
            return source;
        }
        Canvas canvas = new Canvas(base);
        Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        float radius = Math.max(10f, base.getWidth() / 70f);
        float gap = radius * 3.2f;
        float y = base.getHeight() - radius * 3.5f;
        float start = (base.getWidth() - (total - 1) * gap) / 2f;
        for (int i = 0; i < total; i++) {
            paint.setColor(i == index ? Color.WHITE : Color.argb(150, 255, 255, 255));
            canvas.drawCircle(start + i * gap, y, radius, paint);
        }
        return base;
    }

    private static void schedule(Context context) {
        AlarmManager alarms = (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarms == null) {
            return;
        }
        long when = System.currentTimeMillis() + STEP_MS;
        PendingIntent tick = tick(context);
        if (Build.VERSION.SDK_INT >= 31 && !alarms.canScheduleExactAlarms()) {
            alarms.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, when, tick);
        } else if (Build.VERSION.SDK_INT >= 23) {
            alarms.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, when, tick);
        } else {
            alarms.setExact(AlarmManager.RTC_WAKEUP, when, tick);
        }
    }

    private static void cancel(Context context) {
        AlarmManager alarms = (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarms != null) {
            alarms.cancel(tick(context));
        }
    }

    private static PendingIntent tick(Context context) {
        Intent intent = new Intent(context, MeheryCarouselReceiver.class);
        intent.setAction(ACTION_TICK);
        return PendingIntent.getBroadcast(context, 9201, intent, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static PendingIntent stop(Context context) {
        Intent intent = new Intent(context, MeheryCarouselReceiver.class);
        intent.setAction(ACTION_STOP);
        return PendingIntent.getBroadcast(context, 9202, intent, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static PendingIntent click(Context context, String token, String openUrl) {
        Intent intent = new Intent(context, MeheryClickActivity.class);
        SharedPreferences stored = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
        intent.putExtra(MeheryClickActivity.EXTRA_CLICK_TOKEN, token == null ? "" : token);
        intent.putExtra(MeheryClickActivity.EXTRA_NOTIFICATION_ID, NOTIFICATION_ID);
        intent.putExtra(MeheryClickActivity.EXTRA_TRACK_EVENT, "opened");
        intent.putExtra(MeheryClickActivity.EXTRA_MESSAGE_ID, stored.getString("message_id", ""));
        intent.putExtra(MeheryClickActivity.EXTRA_FILTER_ID, stored.getString("filter_id", ""));
        intent.putExtra(MeheryClickActivity.EXTRA_NOTIFICATION_KEY, stored.getString("notification_key", ""));
        intent.putExtra(MeheryClickActivity.EXTRA_URL, openUrl == null ? "" : openUrl);
        intent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        return PendingIntent.getActivity(context, 9103, intent, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
    }

    private static List<String> read(String json) {
        List<String> images = new ArrayList<String>();
        try {
            JSONArray array = new JSONArray(json == null ? "[]" : json);
            for (int i = 0; i < array.length(); i++) {
                String url = array.optString(i);
                if (url != null && url.length() > 0) {
                    images.add(url);
                }
            }
        } catch (Exception ignored) {
        }
        return images;
    }
}
