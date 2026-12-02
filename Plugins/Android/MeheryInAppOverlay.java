package com.mehery.push;

import android.app.Activity;
import android.content.Intent;
import com.unity3d.player.UnityPlayer;

/**
 * Opens the in-app page above the game. A view added on the Unity activity
 * stays behind Unity's surface, so the HTML is shown in its own screen.
 */
public final class MeheryInAppOverlay {
    private MeheryInAppOverlay() {}

    public static void show(final String kind, final String html, final String align) {
        final Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            return;
        }
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (MeheryInAppActivity.current != null) {
                    MeheryInAppActivity.current.finish();
                }
                Intent intent = new Intent(activity, MeheryInAppActivity.class);
                intent.putExtra("kind", kind == null ? "roadblock" : kind);
                intent.putExtra("html", html == null ? "" : html);
                intent.putExtra("align", align == null ? "" : align);
                activity.startActivity(intent);
            }
        });
    }

    public static void hide() {
        final Activity activity = UnityPlayer.currentActivity;
        if (activity == null) {
            return;
        }
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                if (MeheryInAppActivity.current != null) {
                    MeheryInAppActivity.current.finish();
                }
            }
        });
    }
}
