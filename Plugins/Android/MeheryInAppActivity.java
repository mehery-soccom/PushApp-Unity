package com.mehery.push;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.os.Bundle;
import android.util.DisplayMetrics;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.TextView;
import android.content.Context;
import android.content.Intent;

/**
 * Shows one in-app campaign above the Unity game.
 * A banner is only the top strip, with the X on that strip.
 */
public final class MeheryInAppActivity extends Activity {
    static MeheryInAppActivity current;
    private String kind = "roadblock";
    private String html = "";
    private String align = "bottom-right";
    private String crossColor = "";
    private String crossBgColor = "";
    private String crossBorderColor = "";
    private int widthPct;
    private int heightPct;
    private boolean expanded;
    private boolean draggable;
    private float dragLastX;
    private float dragLastY;
    private boolean floaterDragging;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        kind = getIntent().getStringExtra("kind");
        if (kind == null || kind.length() == 0) {
            kind = "roadblock";
        }
        expanded = getIntent().getBooleanExtra("expanded", false);
        align = getIntent().getStringExtra("align");
        if (align == null || align.length() == 0) {
            align = "bottom-right";
        }
        html = getIntent().getStringExtra("html");
        if (html == null) {
            html = "";
        }
        crossColor = getIntent().getStringExtra("cross");
        if (crossColor == null) {
            crossColor = "";
        }
        crossBgColor = getIntent().getStringExtra("cross_bg");
        if (crossBgColor == null) {
            crossBgColor = "";
        }
        crossBorderColor = getIntent().getStringExtra("cross_border");
        if (crossBorderColor == null) {
            crossBorderColor = "";
        }
        widthPct = getIntent().getIntExtra("width_pct", 0);
        heightPct = getIntent().getIntExtra("height_pct", 0);
        draggable = getIntent().getBooleanExtra("draggable", "floater".equals(kind));
        if (fullScreen()) {
            setTheme(android.R.style.Theme_Translucent_NoTitleBar);
        }
        super.onCreate(savedInstanceState);
        current = this;
        prepareWindow(kind);
        android.util.Log.i("MeheryPush", "in-app kind=" + kind + " align=" + align + " expanded=" + expanded + " html=" + html.length());
        setContentView(build(kind, html));
        getWindow().getDecorView().setPadding(0, 0, 0, 0);
    }

    @Override
    protected void onDestroy() {
        if (current == this) {
            current = null;
        }
        super.onDestroy();
    }

    @Override
    public void onAttachedToWindow() {
        super.onAttachedToWindow();
        applyWindowSize();
    }

    private void prepareWindow(String kind) {
        Window window = getWindow();
        window.setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
        WindowManager.LayoutParams attrs = window.getAttributes();
        if (fullScreen()) {
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_DRAWS_SYSTEM_BAR_BACKGROUNDS
                    | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
                    | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS);
            window.setStatusBarColor(Color.TRANSPARENT);
            window.setNavigationBarColor(Color.TRANSPARENT);
            attrs.width = screenWidth();
            attrs.height = screenHeight();
            attrs.gravity = Gravity.TOP | Gravity.START;
            attrs.x = 0;
            attrs.y = 0;
            window.setAttributes(attrs);
            window.setLayout(attrs.width, attrs.height);
            if (Build.VERSION.SDK_INT >= 30) {
                window.setDecorFitsSystemWindows(false);
            } else {
                window.getDecorView().setSystemUiVisibility(
                        View.SYSTEM_UI_FLAG_LAYOUT_STABLE
                                | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
                                | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
            }
            return;
        }
        boolean banner = "banner".equals(kind);
        attrs.horizontalMargin = 0f;
        attrs.x = 0;
        window.addFlags(WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN);
        if (banner) {
            attrs.width = screenWidth();
            attrs.height = dp(100);
            attrs.gravity = Gravity.TOP | Gravity.START;
            attrs.y = statusBarHeight();
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
        } else if ("bottomsheet".equals(kind)) {
            attrs.width = screenWidth();
            attrs.height = (int) (screenHeight() * 0.6f);
            attrs.gravity = Gravity.BOTTOM | Gravity.START;
            attrs.dimAmount = 0.55f;
            window.addFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
        } else if ("floater".equals(kind)) {
            // Floater: rounded rectangle 140×220; NOT_TOUCH_MODAL so the game stays interactive.
            attrs.width = dp(140);
            attrs.height = dp(220);
            placeFloater(attrs);
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
        } else if ("tooltip".equals(kind)) {
            attrs.width = Math.min(dp(300), screenWidth() - dp(32));
            attrs.height = dp(190);
            placeTooltip(attrs);
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
            window.getDecorView().setBackgroundColor(Color.TRANSPARENT);
        } else if ("pip".equals(kind)) {
            if (expanded) {
                attrs.width = screenWidth();
                attrs.height = screenHeight();
                attrs.gravity = Gravity.TOP | Gravity.START;
                attrs.x = 0;
                attrs.y = 0;
                attrs.dimAmount = 0f;
            } else {
                placePip(attrs);
            }
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
        } else if ("inline".equals(kind)) {
            placeInline(attrs);
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
            window.setFormat(android.graphics.PixelFormat.TRANSLUCENT);
            window.getDecorView().setBackgroundColor(Color.TRANSPARENT);
        } else {
            attrs.width = screenWidth();
            attrs.height = screenHeight();
            attrs.gravity = Gravity.TOP | Gravity.START;
            attrs.y = 0;
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
        }
        window.setAttributes(attrs);
        window.setLayout(attrs.width, attrs.height);
        window.getDecorView().setPadding(0, 0, 0, 0);
    }

    private void applyWindowSize() {
        View decor = getWindow().getDecorView();
        decor.setPadding(0, 0, 0, 0);
        if (!(decor.getLayoutParams() instanceof WindowManager.LayoutParams)) {
            return;
        }
        WindowManager.LayoutParams lp = (WindowManager.LayoutParams) decor.getLayoutParams();
        lp.x = 0;
        lp.horizontalMargin = 0f;
        if ("banner".equals(kind)) {
            lp.width = screenWidth();
            lp.height = dp(100);
            lp.gravity = Gravity.TOP | Gravity.START;
            lp.y = statusBarHeight();
        } else if ("bottomsheet".equals(kind)) {
            lp.width = screenWidth();
            lp.height = (int) (screenHeight() * 0.6f);
            lp.gravity = Gravity.BOTTOM | Gravity.START;
        } else if ("pip".equals(kind)) {
            if (expanded) {
                lp.width = screenWidth();
                lp.height = screenHeight();
                lp.gravity = Gravity.TOP | Gravity.START;
                lp.x = 0;
                lp.y = 0;
            } else {
                placePip(lp);
            }
        } else if ("inline".equals(kind)) {
            placeInline(lp);
        } else if ("tooltip".equals(kind)) {
            lp.width = Math.min(dp(300), screenWidth() - dp(32));
            lp.height = dp(190);
            placeTooltip(lp);
        } else if ("floater".equals(kind)) {
            lp.width = dp(140);
            lp.height = dp(220);
            placeFloater(lp);
        } else {
            lp.width = screenWidth();
            lp.height = screenHeight();
            lp.gravity = Gravity.TOP | Gravity.START;
            lp.y = 0;
            lp.dimAmount = 0f;
        }
        getWindowManager().updateViewLayout(decor, lp);
    }

    private void placeFloater(WindowManager.LayoutParams attrs) {
        int margin = dp(12);
        int width = attrs.width > 0 ? attrs.width : dp(140);
        int height = attrs.height > 0 ? attrs.height : dp(220);
        String place = align == null ? "top-right" : align;
        attrs.gravity = Gravity.TOP | Gravity.START;
        if (place.contains("left")) {
            attrs.x = margin;
        } else if (!place.contains("right")) {
            attrs.x = Math.max(margin, (screenWidth() - width) / 2);
        } else {
            attrs.x = Math.max(margin, screenWidth() - width - margin);
        }
        if (place.contains("bottom")) {
            attrs.y = Math.max(margin, screenHeight() - height - margin);
        } else if (!place.contains("top") && place.contains("center")) {
            attrs.y = Math.max(margin, (screenHeight() - height) / 2);
        } else {
            attrs.y = statusBarHeight() + margin;
        }
    }

    // Tooltip defaults to screen center; room for card + bottom arrow.
    private void placeTooltip(WindowManager.LayoutParams attrs) {
        int margin = dp(16);
        int width = attrs.width > 0 ? attrs.width : Math.min(dp(300), screenWidth() - dp(32));
        int height = attrs.height > 0 ? attrs.height : dp(190);
        String place = align == null || align.length() == 0 ? "center-center" : align;
        attrs.width = width;
        attrs.height = height;
        attrs.gravity = Gravity.TOP | Gravity.START;
        if (place.contains("left")) {
            attrs.x = margin;
        } else if (place.contains("right")) {
            attrs.x = Math.max(margin, screenWidth() - width - margin);
        } else {
            attrs.x = Math.max(margin, (screenWidth() - width) / 2);
        }
        if (place.contains("top")) {
            attrs.y = statusBarHeight() + margin;
        } else if (place.contains("bottom")) {
            attrs.y = Math.max(margin, screenHeight() - height - margin);
        } else {
            attrs.y = Math.max(margin, (screenHeight() - height) / 2);
        }
    }

    private View build(final String kind, String html) {
        FrameLayout root = new FrameLayout(this);
        boolean banner = "banner".equals(kind);
        root.setBackgroundColor(Color.TRANSPARENT);

        WebView web = new WebView(this);
        FrameLayout.LayoutParams webParams = new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT);
        if ("bottomsheet".equals(kind)) {
            webParams.height = (int) (screenHeight() * 0.64f);
            webParams.gravity = Gravity.BOTTOM;
        } else if ("tooltip".equals(kind)) {
            webParams.gravity = Gravity.CENTER;
        }
        web.setLayoutParams(webParams);
        if (banner) {
            web.setBackgroundColor(Color.TRANSPARENT);
            web.setLayerType(View.LAYER_TYPE_SOFTWARE, null);
        } else {
            web.setBackgroundColor(Color.TRANSPARENT);
            web.setLayerType(View.LAYER_TYPE_HARDWARE, null);
        }
        WebSettings settings = web.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setLoadWithOverviewMode(false);
        boolean compactPip = "pip".equals(kind) && !expanded;
        boolean fitted = banner || compactPip || "tooltip".equals(kind);
        settings.setUseWideViewPort(!fitted);
        if ("tooltip".equals(kind) || "inline".equals(kind)) {
            web.setBackgroundColor(Color.TRANSPARENT);
            web.setLayerType(View.LAYER_TYPE_SOFTWARE, null);
        }
        if ("floater".equals(kind)) {
            web.setBackgroundColor(Color.TRANSPARENT);
            final float radius = dp(16);
            web.setOutlineProvider(new android.view.ViewOutlineProvider() {
                @Override
                public void getOutline(View view, android.graphics.Outline outline) {
                    outline.setRoundRect(0, 0, view.getWidth(), view.getHeight(), radius);
                }
            });
            web.setClipToOutline(true);
        }
        // Hide until campaign background image is ready (avoids solid-color flash).
        web.setAlpha(0f);
        web.addJavascriptInterface(new CloseBridge(), "InAppChannel");
        web.setWebViewClient(new WebViewClient() {
            @Override
            public void onPageFinished(WebView view, String url) {
                view.evaluateJavascript(closeScript(), null);
                if ("roadblock".equals(kind)) {
                    view.evaluateJavascript(roadblockVideoMarginScript(), null);
                }
                if ("pip".equals(kind) && !expanded) {
                    view.evaluateJavascript(pipFitScript(), null);
                }
                if ("pip".equals(kind) && expanded) {
                    view.evaluateJavascript(pipExpandedFitScript(), null);
                }
                if ("inline".equals(kind)) {
                    view.evaluateJavascript(inlineFillScript(), null);
                }
                if ("floater".equals(kind)) {
                    view.evaluateJavascript(floaterFitScript(), null);
                }
                view.evaluateJavascript(bgReadyScript(), new android.webkit.ValueCallback<String>() {
                    @Override
                    public void onReceiveValue(String value) {
                        view.animate().alpha(1f).setDuration(120).start();
                    }
                });
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                if (request == null || request.getUrl() == null) {
                    return false;
                }
                String target = request.getUrl().toString();
                if (target.startsWith("http://") || target.startsWith("https://")) {
                    MeheryPushPlugin.notifyUnity("OnInAppLink", target);
                    finish();
                    return true;
                }
                return false;
            }
        });
        web.loadDataWithBaseURL("https://localhost/", page(kind, html), "text/html", "utf-8", null);
        if ("floater".equals(kind) && draggable) {
            enableFloaterDrag(root);
        }
        String imageUrl = ("pip".equals(kind) && html.toLowerCase().indexOf("<video") < 0) ? firstImageUrl(html) : "";
        if (imageUrl.length() > 0) {
            root.setBackgroundColor(expanded ? Color.BLACK : Color.TRANSPARENT);
            ImageView photo = new ImageView(this);
            // Fill the PiP card / fullscreen width (no letterboxed black bars).
            photo.setScaleType(ImageView.ScaleType.CENTER_CROP);
            photo.setBackgroundColor(expanded ? Color.BLACK : Color.TRANSPARENT);
            if (expanded) {
                FrameLayout.LayoutParams full = new FrameLayout.LayoutParams(screenWidth(), screenHeight());
                full.gravity = Gravity.FILL;
                photo.setLayoutParams(full);
            }
            root.addView(photo, webParams);
            loadImage(photo, imageUrl);
            if (!expanded) {
                photo.setOnClickListener(new View.OnClickListener() {
                    @Override
                    public void onClick(View view) {
                        expandPip();
                    }
                });
            }
        } else {
            if (expanded) {
                root.setBackgroundColor(Color.BLACK);
                web.setBackgroundColor(Color.BLACK);
                web.setLayerType(View.LAYER_TYPE_SOFTWARE, null);
            }
            root.addView(web);
            if ("pip".equals(kind) && !expanded) {
                View tap = new View(this);
                tap.setLayoutParams(new FrameLayout.LayoutParams(
                        ViewGroup.LayoutParams.MATCH_PARENT,
                        ViewGroup.LayoutParams.MATCH_PARENT));
                tap.setOnClickListener(new View.OnClickListener() {
                    @Override
                    public void onClick(View view) {
                        expandPip();
                    }
                });
                root.addView(tap);
            }
        }

        if ("pip".equals(kind) && !expanded) {
            // Compact PiP expand control is 32dp, top-right above the creative.
            ExpandIcon icon = new ExpandIcon(this);
            FrameLayout.LayoutParams iconParams = new FrameLayout.LayoutParams(dp(32), dp(32));
            iconParams.gravity = Gravity.TOP | Gravity.END;
            iconParams.topMargin = dp(8);
            iconParams.rightMargin = dp(8);
            icon.setLayoutParams(iconParams);
            icon.setElevation(dp(8));
            icon.setContentDescription("Expand");
            icon.setOnClickListener(new View.OnClickListener() {
                @Override
                public void onClick(View view) {
                    expandPip();
                }
            });
            root.addView(icon);
            return root;
        }

        if ("tooltip".equals(kind)) {
            return root;
        }

        if ("inline".equals(kind)) {
            return root;
        }

        // Native overlay X for banner, roadblock, and bottomsheet.
        TextView close = new TextView(this);
        close.setText("×");
        close.setTextColor(parseColor(crossColor, Color.WHITE));
        close.setGravity(Gravity.CENTER);
        close.setIncludeFontPadding(false);
        close.setTextSize(TypedValue.COMPLEX_UNIT_SP, 12);
        GradientDrawable circle = new GradientDrawable();
        circle.setShape(GradientDrawable.OVAL);
        circle.setColor(parseColor(crossBgColor, 0x8A000000));
        int border = parseColor(crossBorderColor, Color.TRANSPARENT);
        if (crossBorderColor != null && crossBorderColor.length() > 0 && border != Color.TRANSPARENT) {
            circle.setStroke(dp(1), border);
        }
        close.setBackground(circle);
        int closeSize = dp(24);
        FrameLayout.LayoutParams closeParams = new FrameLayout.LayoutParams(closeSize, closeSize);
        closeParams.gravity = Gravity.TOP | Gravity.END;
        // Roadblock: match dashboard — inset from screen edge so the ring does not touch the template.
        if (banner) {
            closeParams.topMargin = dp(4);
            closeParams.rightMargin = dp(8);
        } else if ("roadblock".equals(kind)) {
            // Absolute phone top-right first; content is padded below this chip.
            closeParams.topMargin = statusBarHeight() + dp(2);
            closeParams.rightMargin = dp(12);
            close.setElevation(dp(8));
        } else {
            closeParams.topMargin = dp(8);
            closeParams.rightMargin = dp(8);
        }
        close.setLayoutParams(closeParams);
        close.setElevation(dp(8));
        close.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View view) {
                dismiss();
            }
        });
        root.addView(close);
        return root;
    }

    private static int parseColor(String value, int fallback) {
        if (value == null) {
            return fallback;
        }
        String text = value.trim();
        if (text.length() == 0) {
            return fallback;
        }
        try {
            if (text.startsWith("#")) {
                if (text.length() == 7 || text.length() == 9) {
                    return Color.parseColor(text);
                }
                if (text.length() == 4) {
                    char r = text.charAt(1);
                    char g = text.charAt(2);
                    char b = text.charAt(3);
                    return Color.parseColor("#" + r + r + g + g + b + b);
                }
            }
            if (text.startsWith("rgba") || text.startsWith("rgb")) {
                String inner = text.substring(text.indexOf('(') + 1, text.indexOf(')'));
                String[] parts = inner.split(",");
                if (parts.length >= 3) {
                    int r = (int) Double.parseDouble(parts[0].trim());
                    int g = (int) Double.parseDouble(parts[1].trim());
                    int b = (int) Double.parseDouble(parts[2].trim());
                    int a = parts.length >= 4 ? (int) (Double.parseDouble(parts[3].trim()) * 255.0) : 255;
                    return Color.argb(a, r, g, b);
                }
            }
            return Color.parseColor(text);
        } catch (Exception ignored) {
            return fallback;
        }
    }

    private void enableFloaterDrag(final View root) {
        // Floater pan moves the 140×220 card within screen margins.
        final View.OnTouchListener drag = new View.OnTouchListener() {
            @Override
            public boolean onTouch(View view, MotionEvent event) {
                View decor = getWindow().getDecorView();
                if (!(decor.getLayoutParams() instanceof WindowManager.LayoutParams)) {
                    return false;
                }
                WindowManager.LayoutParams lp = (WindowManager.LayoutParams) decor.getLayoutParams();
                int margin = dp(12);
                int maxX = Math.max(margin, screenWidth() - lp.width - margin);
                int maxY = Math.max(margin, screenHeight() - lp.height - margin);
                switch (event.getActionMasked()) {
                    case MotionEvent.ACTION_DOWN:
                        dragLastX = event.getRawX();
                        dragLastY = event.getRawY();
                        floaterDragging = false;
                        return false;
                    case MotionEvent.ACTION_MOVE: {
                        float dx = event.getRawX() - dragLastX;
                        float dy = event.getRawY() - dragLastY;
                        if (!floaterDragging && Math.abs(dx) < dp(4) && Math.abs(dy) < dp(4)) {
                            return false;
                        }
                        floaterDragging = true;
                        lp.gravity = Gravity.TOP | Gravity.START;
                        int nextX = (int) (lp.x + dx);
                        int nextY = (int) (lp.y + dy);
                        if (nextX < margin) nextX = margin;
                        if (nextY < margin) nextY = margin;
                        if (nextX > maxX) nextX = maxX;
                        if (nextY > maxY) nextY = maxY;
                        lp.x = nextX;
                        lp.y = nextY;
                        getWindowManager().updateViewLayout(decor, lp);
                        dragLastX = event.getRawX();
                        dragLastY = event.getRawY();
                        return true;
                    }
                    case MotionEvent.ACTION_UP:
                    case MotionEvent.ACTION_CANCEL:
                        boolean wasDragging = floaterDragging;
                        floaterDragging = false;
                        return wasDragging;
                    default:
                        return false;
                }
            }
        };
        root.setOnTouchListener(drag);
        // WebView consumes touches — also listen there so drag works over the creative.
        if (root instanceof ViewGroup) {
            ViewGroup group = (ViewGroup) root;
            for (int i = 0; i < group.getChildCount(); i++) {
                View child = group.getChildAt(i);
                if (child instanceof WebView) {
                    child.setOnTouchListener(drag);
                }
            }
        }
    }

    private void expandPip() {
        android.util.Log.i("MeheryPush", "pip expand fullscreen");
        Intent intent = new Intent(this, MeheryInAppActivity.class);
        intent.putExtra("kind", "pip");
        intent.putExtra("html", html);
        intent.putExtra("align", align);
        intent.putExtra("expanded", true);
        intent.putExtra("cross", crossColor);
        intent.putExtra("cross_bg", crossBgColor);
        intent.putExtra("cross_border", crossBorderColor);
        intent.addFlags(Intent.FLAG_ACTIVITY_NO_ANIMATION);
        startActivity(intent);
        finish();
        overridePendingTransition(0, 0);
    }

    private static String firstImageUrl(String html) {
        if (html == null) {
            return "";
        }
        String text = html.replace("&quot;", "\"").replace("&#34;", "\"").replace("&amp;", "&");
        java.util.regex.Matcher css = java.util.regex.Pattern.compile(
                "url\\([\"']?(https?://[^\"')]+)",
                java.util.regex.Pattern.CASE_INSENSITIVE).matcher(text);
        if (css.find()) {
            return css.group(1);
        }
        java.util.regex.Matcher src = java.util.regex.Pattern.compile(
                "src=[\"'](https?://[^\"']+)",
                java.util.regex.Pattern.CASE_INSENSITIVE).matcher(text);
        if (src.find()) {
            return src.group(1);
        }
        return "";
    }

    private static int edgeColor(Bitmap bitmap) {
        int width = bitmap.getWidth();
        int height = bitmap.getHeight();
        if (width < 2 || height < 2) {
            return Color.BLACK;
        }
        int[] samples = new int[] {
                bitmap.getPixel(1, 1),
                bitmap.getPixel(width - 2, 1),
                bitmap.getPixel(1, height - 2),
                bitmap.getPixel(width - 2, height - 2),
                bitmap.getPixel(width / 2, 1),
                bitmap.getPixel(width / 2, height - 2)
        };
        long red = 0;
        long green = 0;
        long blue = 0;
        int count = 0;
        for (int sample : samples) {
            if (Color.alpha(sample) < 128) {
                continue;
            }
            red += Color.red(sample);
            green += Color.green(sample);
            blue += Color.blue(sample);
            count++;
        }
        if (count == 0) {
            return Color.BLACK;
        }
        return Color.rgb((int) (red / count), (int) (green / count), (int) (blue / count));
    }

    private static Bitmap rotateExif(Bitmap bitmap, byte[] data) {
        try {
            android.media.ExifInterface exif = new android.media.ExifInterface(new java.io.ByteArrayInputStream(data));
            int orientation = exif.getAttributeInt(
                    android.media.ExifInterface.TAG_ORIENTATION,
                    android.media.ExifInterface.ORIENTATION_NORMAL);
            int degrees = 0;
            if (orientation == android.media.ExifInterface.ORIENTATION_ROTATE_90) {
                degrees = 90;
            } else if (orientation == android.media.ExifInterface.ORIENTATION_ROTATE_180) {
                degrees = 180;
            } else if (orientation == android.media.ExifInterface.ORIENTATION_ROTATE_270) {
                degrees = 270;
            }
            if (degrees == 0) {
                return bitmap;
            }
            android.graphics.Matrix matrix = new android.graphics.Matrix();
            matrix.postRotate(degrees);
            return Bitmap.createBitmap(bitmap, 0, 0, bitmap.getWidth(), bitmap.getHeight(), matrix, true);
        } catch (Exception ignored) {
            return bitmap;
        }
    }

    private static Bitmap cropToArtwork(Bitmap bitmap) {
        int width = bitmap.getWidth();
        int height = bitmap.getHeight();
        int background = edgeColor(bitmap);
        int baseRed = Color.red(background);
        int baseGreen = Color.green(background);
        int baseBlue = Color.blue(background);
        int step = Math.max(1, Math.min(width, height) / 240);
        int minX = width;
        int minY = height;
        int maxX = 0;
        int maxY = 0;
        for (int y = 0; y < height; y += step) {
            for (int x = 0; x < width; x += step) {
                int pixel = bitmap.getPixel(x, y);
                if (Color.alpha(pixel) < 128) {
                    continue;
                }
                int distance = Math.abs(Color.red(pixel) - baseRed)
                        + Math.abs(Color.green(pixel) - baseGreen)
                        + Math.abs(Color.blue(pixel) - baseBlue);
                if (distance < 48) {
                    continue;
                }
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX <= minX || maxY <= minY) {
            return bitmap;
        }
        int padX = Math.max(step * 2, (maxX - minX) / 12);
        int padY = Math.max(step * 2, (maxY - minY) / 12);
        minX = Math.max(0, minX - padX);
        minY = Math.max(0, minY - padY);
        maxX = Math.min(width - 1, maxX + padX);
        maxY = Math.min(height - 1, maxY + padY);
        if (maxX - minX > width * 0.9f && maxY - minY > height * 0.9f) {
            return bitmap;
        }
        return Bitmap.createBitmap(bitmap, minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private void loadImage(final ImageView photo, final String imageUrl) {
        android.util.Log.i("MeheryPush", "pip image " + imageUrl);
        new Thread(new Runnable() {
            @Override
            public void run() {
                java.net.HttpURLConnection connection = null;
                try {
                    connection = (java.net.HttpURLConnection) new java.net.URL(imageUrl).openConnection();
                    connection.setConnectTimeout(15000);
                    connection.setReadTimeout(20000);
                    connection.connect();
                    java.io.InputStream stream = connection.getInputStream();
                    java.io.ByteArrayOutputStream buffer = new java.io.ByteArrayOutputStream();
                    byte[] chunk = new byte[8192];
                    int read;
                    while ((read = stream.read(chunk)) >= 0) {
                        buffer.write(chunk, 0, read);
                    }
                    stream.close();
                    byte[] data = buffer.toByteArray();
                    Bitmap decoded = BitmapFactory.decodeByteArray(data, 0, data.length);
                    if (decoded == null) {
                        android.util.Log.w("MeheryPush", "pip image decode failed");
                        return;
                    }
                    decoded = rotateExif(decoded, data);
                    // Compact fills the card; expanded matches prior Android behavior:
                    // trim empty borders then FIT so edge text is never cropped.
                    final Bitmap bitmap = expanded ? cropToArtwork(decoded) : decoded;
                    final int fill = expanded ? edgeColor(bitmap) : Color.TRANSPARENT;
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            photo.setImageBitmap(bitmap);
                            photo.setScaleType(expanded
                                    ? ImageView.ScaleType.FIT_CENTER
                                    : ImageView.ScaleType.CENTER_CROP);
                            photo.setBackgroundColor(fill);
                            if (expanded && photo.getParent() instanceof View) {
                                ((View) photo.getParent()).setBackgroundColor(fill);
                            }
                        }
                    });
                } catch (Exception error) {
                    android.util.Log.w("MeheryPush", "pip image failed " + error.getMessage());
                } finally {
                    if (connection != null) {
                        connection.disconnect();
                    }
                }
            }
        }).start();
    }

    /** Centered inline card with L/R margins; size from admin % when present. */
    private void placeInline(WindowManager.LayoutParams attrs) {
        int margin = dp(16);
        int maxW = Math.max(dp(120), screenWidth() - margin * 2);
        int maxH = Math.max(dp(80), (int) (screenHeight() * 0.5f));
        int w = maxW;
        int h = dp(140);
        if (widthPct > 0 && widthPct <= 100) {
            w = Math.round(screenWidth() * (widthPct / 100f));
        }
        if (heightPct > 0 && heightPct <= 100) {
            h = Math.round(screenHeight() * (heightPct / 100f));
        }
        w = Math.max(dp(120), Math.min(w, maxW));
        h = Math.max(dp(80), Math.min(h, maxH));
        attrs.width = w;
        attrs.height = h;
        attrs.gravity = Gravity.CENTER;
        attrs.x = 0;
        attrs.y = 0;
    }

    private void placePip(WindowManager.LayoutParams attrs) {
        attrs.width = dp(120);
        attrs.height = dp(200);
        attrs.dimAmount = 0f;
        int margin = dp(12);
        String place = align == null ? "bottom-right" : align;
        if ("top-left".equals(place)) {
            attrs.gravity = Gravity.TOP | Gravity.START;
            attrs.x = margin;
            attrs.y = statusBarHeight() + margin;
        } else if ("top-center".equals(place)) {
            attrs.gravity = Gravity.TOP | Gravity.CENTER_HORIZONTAL;
            attrs.x = 0;
            attrs.y = statusBarHeight() + margin;
        } else if ("top-right".equals(place)) {
            attrs.gravity = Gravity.TOP | Gravity.END;
            attrs.x = margin;
            attrs.y = statusBarHeight() + margin;
        } else if ("center-left".equals(place)) {
            attrs.gravity = Gravity.CENTER_VERTICAL | Gravity.START;
            attrs.x = margin;
            attrs.y = 0;
        } else if ("center-center".equals(place) || "center".equals(place)) {
            attrs.gravity = Gravity.CENTER;
            attrs.x = 0;
            attrs.y = 0;
        } else if ("center-right".equals(place)) {
            attrs.gravity = Gravity.CENTER_VERTICAL | Gravity.END;
            attrs.x = margin;
            attrs.y = 0;
        } else if ("bottom-left".equals(place)) {
            attrs.gravity = Gravity.BOTTOM | Gravity.START;
            attrs.x = margin;
            attrs.y = margin;
        } else if ("bottom-center".equals(place)) {
            attrs.gravity = Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL;
            attrs.x = 0;
            attrs.y = margin;
        } else {
            attrs.gravity = Gravity.BOTTOM | Gravity.END;
            attrs.x = margin;
            attrs.y = margin;
        }
    }

    private boolean fullScreen() {
        return coversScreen(kind) || ("pip".equals(kind) && expanded);
    }

    private void dismiss() {
        MeheryPushPlugin.notifyUnity("OnInAppClosed", "");
        finish();
    }

    private static boolean coversScreen(String kind) {
        return "roadblock".equals(kind) || "bottomsheet".equals(kind);
    }

    private int screenWidth() {
        DisplayMetrics metrics = new DisplayMetrics();
        getWindowManager().getDefaultDisplay().getRealMetrics(metrics);
        return metrics.widthPixels;
    }

    private int screenHeight() {
        DisplayMetrics metrics = new DisplayMetrics();
        getWindowManager().getDefaultDisplay().getRealMetrics(metrics);
        return metrics.heightPixels;
    }

    private int statusBarHeight() {
        int resourceId = getResources().getIdentifier("status_bar_height", "dimen", "android");
        if (resourceId > 0) {
            return getResources().getDimensionPixelSize(resourceId);
        }
        return dp(24);
    }

    private int dp(int value) {
        return (int) (value * getResources().getDisplayMetrics().density + 0.5f);
    }

    /** Roadblock: in-flow media so admin text stays visible; carousel dots (dark) + auto-advance. */
    private static String roadblockVideoMarginScript() {
        return "(function(){try{"
                + "var bg=document.getElementById('mehery-campaign-bg-layer');"
                + "if(bg){bg.style.setProperty('position','fixed','important');bg.style.setProperty('inset','0','important');"
                + "bg.style.setProperty('width','100%','important');bg.style.setProperty('height','100%','important');"
                + "bg.style.setProperty('background-size','cover','important');bg.style.setProperty('background-position','center','important');}"
                + "document.documentElement.style.setProperty('overflow','auto','important');"
                + "if(document.body){document.body.style.setProperty('overflow','auto','important');}"
                + "var clearTop='calc(env(safe-area-inset-top, 0px) + 36px)';"
                + "var skip={};skip['mehery-campaign-bg-layer']=1;skip['mehery-roadblock-x']=1;skip['mehery-video-carousel']=1;"
                + "var kids=document.body?document.body.children:[];"
                + "for(var k=0;k<kids.length;k++){var el=kids[k];if(!el||!el.tagName)continue;"
                + "var id=el.id||'';var tag=(el.tagName||'').toLowerCase();"
                + "if(skip[id]||tag==='style'||tag==='script')continue;"
                + "el.style.setProperty('padding-top',clearTop,'important');el.style.setProperty('box-sizing','border-box','important');"
                + "el.style.setProperty('padding-left','0','important');el.style.setProperty('padding-right','0','important');"
                + "el.style.setProperty('position','relative','important');el.style.setProperty('z-index','3','important');}"
                + "var textNodes=document.querySelectorAll('.l1,.l2,.l3,.title,.lines,h1,h2,p,a,.cta,button.cta,a.cta,.actions');"
                + "for(var t=0;t<textNodes.length;t++){textNodes[t].style.setProperty('visibility','visible','important');"
                + "textNodes[t].style.setProperty('opacity','1','important');textNodes[t].style.setProperty('z-index','3','important');"
                + "textNodes[t].style.setProperty('position','relative','important');"
                + "textNodes[t].style.setProperty('padding-left','16px','important');textNodes[t].style.setProperty('padding-right','16px','important');}"
                + "var imgs=document.querySelectorAll('img:not(.mehery-full-image)');"
                + "for(var i=0;i<imgs.length;i++){var im=imgs[i];"
                + "im.style.setProperty('object-fit','contain','important');"
                + "im.style.setProperty('max-height','55vh','important');im.style.setProperty('width','100%','important');"
                + "im.style.setProperty('height','auto','important');im.style.setProperty('position','relative','important');}"
                + "var nodes=Array.prototype.slice.call(document.querySelectorAll('video,.hero-video'));"
                + "function styleInFlow(v){"
                + "v.style.setProperty('position','relative','important');"
                + "v.style.setProperty('left','0','important');v.style.setProperty('right','0','important');"
                + "v.style.setProperty('top','auto','important');v.style.setProperty('bottom','auto','important');"
                + "v.style.setProperty('width','100%','important');v.style.setProperty('max-width','100%','important');"
                + "v.style.setProperty('max-height','58vh','important');v.style.setProperty('height','auto','important');"
                + "v.style.setProperty('margin','8px 0','important');v.style.setProperty('padding','0','important');"
                + "v.style.setProperty('object-fit','contain','important');"
                + "v.style.setProperty('display','block','important');v.style.setProperty('z-index','2','important');"
                + "v.style.setProperty('box-sizing','border-box','important');}"
                + "if(nodes.length>1){"
                + "if(window.__meheryVidCarouselV4)return;window.__meheryVidCarouselV4=1;"
                + "var wrap=document.getElementById('mehery-video-carousel');"
                + "if(!wrap){wrap=document.createElement('div');wrap.id='mehery-video-carousel';"
                + "wrap.style.cssText='position:relative;width:100%;max-width:100%;margin:0;padding:0;display:flex;flex-direction:column;align-items:stretch;z-index:2;touch-action:pan-y;box-sizing:border-box';';"
                + "var host=nodes[0].parentNode;if(host){host.insertBefore(wrap,nodes[0]);}else{document.body.appendChild(wrap);}"
                + "for(var i=0;i<nodes.length;i++){wrap.appendChild(nodes[i]);}}"
                + "var hideDots=document.querySelectorAll('.carousel-dots,.swiper-pagination,.slider-dots,.slick-dots,.dots');"
                + "for(var h=0;h<hideDots.length;h++){if(hideDots[h].id!=='mehery-carousel-dots'){hideDots[h].style.setProperty('display','none','important');}}"
                + "var dots=document.getElementById('mehery-carousel-dots');"
                + "if(!dots){dots=document.createElement('div');dots.id='mehery-carousel-dots';wrap.appendChild(dots);}"
                + "else if(dots.parentNode!==wrap){wrap.appendChild(dots);}"
                + "dots.style.cssText='display:flex !important;gap:8px;justify-content:center;align-items:center;margin:10px auto 4px;z-index:5;min-height:12px;position:relative;visibility:visible;opacity:1;';"
                + "var idx=0,busy=false,watchdog=null,startX=0;"
                + "function clearWatch(){if(watchdog){clearTimeout(watchdog);watchdog=null;}}"
                + "function goTo(n){if(busy)return;busy=true;clearWatch();idx=((n%nodes.length)+nodes.length)%nodes.length;paint();setTimeout(function(){busy=false;},350);}"
                + "function goNext(){goTo(idx+1);}function goPrev(){goTo(idx-1);}"
                + "function armWatch(){clearWatch();watchdog=setTimeout(function(){goNext();},4000);}"
                + "function syncDots(){dots.innerHTML='';for(var d=0;d<nodes.length;d++){var s=document.createElement('span');"
                + "s.className=(d===idx)?'active':'';"
                + "s.style.cssText='width:8px;height:8px;border-radius:50%;display:inline-block;background:'+(d===idx?'#222':'rgba(0,0,0,.28)')+';';"
                + "(function(di){s.onclick=function(ev){if(ev)ev.stopPropagation();goTo(di);};})(d);dots.appendChild(s);}}"
                + "function paint(){for(var i=0;i<nodes.length;i++){var on=(i===idx);var v=nodes[i];styleInFlow(v);"
                + "v.style.setProperty('display',on?'block':'none','important');"
                + "v.removeAttribute('loop');v.loop=false;v.muted=true;v.playsInline=true;v.setAttribute('playsinline','');v.controls=false;"
                + "if(on){try{v.currentTime=0;}catch(e){}var p=v.play();if(p&&p.catch)p.catch(function(){});}else{try{v.pause();}catch(e){}}}"
                + "syncDots();armWatch();}"
                + "wrap.addEventListener('touchstart',function(e){if(!e.changedTouches||!e.changedTouches.length)return;startX=e.changedTouches[0].clientX;},{passive:true});"
                + "wrap.addEventListener('touchend',function(e){if(!e.changedTouches||!e.changedTouches.length)return;"
                + "var dx=e.changedTouches[0].clientX-startX;if(Math.abs(dx)<40)return;if(dx<0)goNext();else goPrev();},{passive:true});"
                + "paint();return;}"
                + "for(var i=0;i<nodes.length;i++){styleInFlow(nodes[i]);}"
                + "}catch(e){}})();";
    }

    private static String pipFitScript() {
        return "(function(){try{var html=document.documentElement,body=document.body;if(!html||!body)return;"
                + "html.style.margin='0';html.style.padding='0';html.style.width='100%';html.style.height='100%';html.style.overflow='hidden';"
                + "body.style.margin='0';body.style.padding='0';body.style.width='100%';body.style.height='100%';body.style.overflow='hidden';"
                + "body.style.transform='none';body.style.background='transparent';"
                + "var images=document.querySelectorAll('img,video');for(var i=0;i<images.length;i++){var m=images[i];"
                + "m.style.position='absolute';m.style.left='0';m.style.top='0';m.style.width='100%';m.style.height='100%';"
                + "m.style.maxWidth='none';m.style.maxHeight='none';m.style.objectFit='cover';m.style.objectPosition='center';}"
                + "}catch(e){}})();";
    }

    private static String pipExpandedFitScript() {
        return "(function(){try{var html=document.documentElement,body=document.body;if(!html||!body)return;"
                + "html.style.margin='0';html.style.padding='0';html.style.width='100%';html.style.height='100%';html.style.overflow='hidden';html.style.background='#000';"
                + "body.style.margin='0';body.style.padding='0';body.style.width='100%';body.style.height='100%';body.style.overflow='hidden';"
                + "body.style.transform='none';body.style.position='relative';body.style.background='#000';"
                + "var images=document.querySelectorAll('img,video');for(var i=0;i<images.length;i++){var m=images[i];"
                + "m.style.position='absolute';m.style.left='0';m.style.top='0';m.style.width='100%';m.style.height='100%';"
                + "m.style.maxWidth='none';m.style.maxHeight='none';m.style.objectFit='contain';m.style.objectPosition='center';}"
                + "}catch(e){}})();";
    }

    private static String floaterFitScript() {
        return "(function(){try{var html=document.documentElement,body=document.body;"
                + "if(html){html.style.setProperty('margin','0','important');html.style.setProperty('padding','0','important');"
                + "html.style.setProperty('width','100%','important');html.style.setProperty('height','100%','important');"
                + "html.style.setProperty('overflow','hidden','important');html.style.setProperty('background','transparent','important');}"
                + "if(body){body.style.setProperty('margin','0','important');body.style.setProperty('padding','0','important');"
                + "body.style.setProperty('width','100%','important');body.style.setProperty('height','100%','important');"
                + "body.style.setProperty('overflow','hidden','important');body.style.setProperty('background','transparent','important');"
                + "body.style.setProperty('background-image','none','important');}"
                + "var layer=document.getElementById('mehery-campaign-bg-layer');if(layer&&layer.parentNode){layer.parentNode.removeChild(layer);}"
                + "var media=document.querySelectorAll('img,video,.hero-video');"
                + "for(var i=0;i<media.length;i++){var m=media[i];"
                + "m.controls=false;m.removeAttribute('controls');m.muted=true;m.playsInline=true;m.setAttribute('playsinline','');"
                + "m.style.setProperty('position','absolute','important');m.style.setProperty('left','0','important');"
                + "m.style.setProperty('top','0','important');m.style.setProperty('right','0','important');m.style.setProperty('bottom','0','important');"
                + "m.style.setProperty('width','100%','important');m.style.setProperty('height','100%','important');"
                + "m.style.setProperty('max-width','none','important');m.style.setProperty('max-height','none','important');"
                + "m.style.setProperty('object-fit','cover','important');m.style.setProperty('object-position','center center','important');"
                + "m.style.setProperty('margin','0','important');m.style.setProperty('padding','0','important');"
                + "m.style.setProperty('background','transparent','important');"
                + "try{var p=m.play&&m.play();if(p&&p.catch)p.catch(function(){});}catch(e){}}"
                + "}"
                + "}catch(e){}})();";
    }

    private static String inlineFillScript() {
        return "(function(){try{function white(c){if(!c)return false;var m=c.match(/rgba?\\((\\d+),\\s*(\\d+),\\s*(\\d+)(?:,\\s*([0-9.]+))?\\)/);if(!m)return false;if(m[4]!==undefined&&parseFloat(m[4])<0.08)return false;return +m[1]>245&&+m[2]>245&&+m[3]>245;}"
                + "var html=document.documentElement,body=document.body;"
                + "if(html){html.style.setProperty('background','transparent','important');html.style.setProperty('background-color','transparent','important');html.style.setProperty('background-image','none','important');html.style.margin='0';html.style.padding='0';html.style.width='100%';}"
                + "if(body){body.style.setProperty('background','transparent','important');body.style.setProperty('background-color','transparent','important');body.style.setProperty('background-image','none','important');body.style.margin='0';body.style.padding='0';body.style.width='100%';}"
                + "var layer=document.getElementById('mehery-campaign-bg-layer');if(layer&&layer.parentNode){layer.parentNode.removeChild(layer);}"
                + "var nodes=document.querySelectorAll('body *');var colored=null;"
                + "for(var i=0;i<nodes.length;i++){var el=nodes[i];var bg=window.getComputedStyle(el).backgroundColor;"
                + "if(white(bg)){el.style.setProperty('background','transparent','important');el.style.setProperty('background-color','transparent','important');el.style.setProperty('box-shadow','none','important');}"
                + "else if(bg&&bg!=='transparent'&&bg!=='rgba(0, 0, 0, 0)'){colored=el;}}"
                + "if(colored){var node=colored;while(node){node.style.setProperty('width','100%','important');node.style.setProperty('max-width','none','important');node.style.setProperty('margin-left','0','important');node.style.setProperty('margin-right','0','important');node.style.setProperty('left','0','important');node.style.setProperty('right','0','important');node.style.setProperty('transform','none','important');node.style.setProperty('box-sizing','border-box','important');if(node===document.body||node===document.documentElement)break;node=node.parentElement;}}"
                + "}catch(e){}})();";
    }

    private static String bgReadyScript() {
        return "(function(){function mark(){try{document.documentElement.classList.add('mehery-bg-ready');if(document.body)document.body.classList.add('mehery-bg-ready');}catch(e){}}"
                + "return new Promise(function(resolve){try{"
                + "var urls={},nodes=document.querySelectorAll('html,body,#mehery-campaign-bg-layer,.sheet,.preview-wrapper,.pop-up-dimensions,.banner-wrapper,.inline-wrapper,.inline-card,.roadblock-wrapper,.bottomsheet-wrapper');"
                + "for(var i=0;i<nodes.length;i++){var bi=window.getComputedStyle(nodes[i]).backgroundImage||'';"
                + "var m=bi.match(/url\\([\"']?(https?:\\/\\/[^\"')]+)[\"']?\\)/i);if(m&&m[1])urls[m[1]]=1;}"
                + "var imgs=document.querySelectorAll('img[src]');for(var j=0;j<imgs.length;j++){if(imgs[j].src&&imgs[j].src.indexOf('http')===0)urls[imgs[j].src]=1;}"
                + "var list=Object.keys(urls);if(!list.length){mark();resolve('none');return;}"
                + "var left=list.length,done=false;function finish(){if(done)return;done=true;mark();resolve('ok');}"
                + "setTimeout(finish,2200);"
                + "list.forEach(function(u){var img=new Image();img.onload=function(){if(--left<=0)finish();};img.onerror=function(){if(--left<=0)finish();};img.src=u;});"
                + "}catch(e){mark();resolve('err');}});})();";
    }

    private String closeScript() {
        boolean hideHtmlClose = "banner".equals(kind) || "bottomsheet".equals(kind) || "roadblock".equals(kind);
        return "(function(){"
                + "window.__meheryHideHtmlClose=" + (hideHtmlClose ? "true" : "false") + ";"
                + "function meheryPost(msg){if(window.InAppChannel){InAppChannel.postMessage(msg);}}"
                + "function meheryCtaUrl(el){if(!el)return '';var u=el.getAttribute('data-url')||el.getAttribute('data-href')||el.getAttribute('href')||el.getAttribute('formaction')||el.getAttribute('value')||'';if(!u&&el.dataset){u=el.dataset.url||el.dataset.href||'';}if(!u){var a=el.closest&&el.closest('a[href]');if(a)u=a.getAttribute('href')||'';}if(!u){var nested=el.querySelector&&el.querySelector('a[href]');if(nested)u=nested.getAttribute('href')||'';}return (u||'').trim();}"
                + "function meheryCtaPost(eventType,lab,val){var v=(val||'').toString().trim();var l=(lab||'').toString().trim();"
                + "if(v.indexOf('http://')===0||v.indexOf('https://')===0){meheryPost(JSON.stringify({event:eventType||'cta',timestamp:Date.now(),data:{url:'',label:l,value:v}}));}"
                + "else{meheryPost('close');}}"
                + "function meheryPrimaryCtaLabel(){var b=document.querySelector('button.cta,a.cta,.cta-btn,.banner-cta,[data-cta]');"
                + "return b?((b.innerText||b.textContent||'').trim()):'';}"
                + "window.handleClick=function(eventType,lab,val){var l=(lab||'').toString().trim()||meheryPrimaryCtaLabel();meheryCtaPost(eventType,l,val);};"
                + "if(window.__meheryHideHtmlClose){var nodes=document.querySelectorAll('.close,.close-btn,.btn-close,.banner-close,.cross,.x,[data-close],[data-dismiss]');for(var i=0;i<nodes.length;i++){nodes[i].style.setProperty('display','none','important');}}"
                + "document.addEventListener('click',function(e){"
                + "var t=e.target;if(!t||!t.closest)return;"
                + "if(t.closest('.close,.close-btn,.btn-close,.banner-close,.cross,.x,[data-close],[data-dismiss],[aria-label=\"Close\"]')){"
                + "e.preventDefault();e.stopPropagation();meheryPost('close');return;}"
                + "var video=t.closest('video,.hero-video');"
                + "if(video){var wrap=video.closest('a[href]');var url=meheryCtaUrl(wrap)||meheryCtaUrl(video);"
                + "if(!url){var cta=document.querySelector('button.cta,a.cta,.cta-btn,.banner-cta,[data-cta]');url=meheryCtaUrl(cta);}"
                + "if(url){e.preventDefault();e.stopPropagation();meheryCtaPost('cta',meheryPrimaryCtaLabel(),url);}return;}"
                + "var button=t.closest('button.cta,.cta,.cta-btn,.banner-cta,[data-cta],a.cta');"
                + "if(!button)return;"
                + "var url=meheryCtaUrl(button);"
                + "var lab=(button.innerText||button.textContent||'').trim()||meheryPrimaryCtaLabel();"
                + "e.preventDefault();e.stopPropagation();"
                + "meheryCtaPost('cta',lab,url);"
                + "},true);"
                + "})();";
    }

    private String page(String kind, String html) {
        String source = html == null ? "" : html;
        source = source.replace("[[ALIGN]]", "banner".equals(kind) ? "banner-top" : "center");
        String css = bannerCss(kind);
        String lower = source.toLowerCase();
        if (lower.contains("<head>")) {
            return source.replaceFirst("(?i)<head>", "<head>" + css);
        }
        if (lower.contains("<html")) {
            return source.replaceFirst("(?i)<html>", "<html><head>" + css + "</head>");
        }
        return "<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
                + css
                + "</head><body>"
                + source
                + "</body></html>";
    }

    private String bannerCss(String kind) {
        if ("pip".equals(kind) && !expanded) {
            return "<meta name=\"viewport\" content=\"width=120, initial-scale=1\">"
                    + "<style>html,body{margin:0;padding:0;background:transparent;overflow:hidden;}"
                    + "img,video{max-width:100%;height:auto;}</style>";
        }
        if ("tooltip".equals(kind)) {
            return "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
                    + "<style>html,body{margin:0;padding:0;background:transparent !important;background-color:transparent !important;height:100%;overflow:hidden;}"
                    + "body{display:flex;flex-direction:column;justify-content:center;}"
                    + ".close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss]{display:none !important;}"
                    + "</style>";
        }
        if ("inline".equals(kind)) {
            return "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
                    + "<style>html,body{margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;overflow:hidden;"
                    + "background:transparent !important;background-color:transparent !important;background-image:none !important;}"
                    + ".preview-wrapper,.pop-up-dimensions,.banner-wrapper,.inline-wrapper,.sheet{margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;left:0 !important;right:0 !important;}"
                    + "#mehery-campaign-bg-layer{display:none !important;}"
                    + ".close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss]{display:none !important;}"
                    + "img{max-width:100%;height:auto;display:block;}</style>";
        }
        if ("floater".equals(kind)) {
            return "<meta name=\"viewport\" content=\"width=140, initial-scale=1, maximum-scale=1\">"
                    + "<style>html,body{margin:0 !important;padding:0 !important;width:100% !important;height:100% !important;overflow:hidden;"
                    + "background:transparent !important;background-color:transparent !important;background-image:none !important;"
                    + "border-radius:16px !important;}"
                    + "#mehery-campaign-bg-layer{display:none !important;}"
                    + "img,video,.hero-video{position:absolute !important;left:0 !important;top:0 !important;right:0 !important;bottom:0 !important;"
                    + "width:100% !important;height:100% !important;max-width:none !important;max-height:none !important;"
                    + "object-fit:cover !important;object-position:center center !important;margin:0 !important;padding:0 !important;"
                    + "background:transparent !important;border-radius:16px !important;}</style>";
        }
        if (!"banner".equals(kind)) {
            String viewport = "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\">";
            return viewport + "<style>html,body{margin:0;padding:0;width:100%;min-height:100%;}</style>";
        }
        return "<style id=\"mesend-banner-overrides\">"
                + "html,body{margin:0;padding:0;background:transparent !important;background-color:transparent !important;}"
                + ".preview-wrapper,.pop-up-dimensions{background:transparent !important;background-color:transparent !important;"
                + "box-shadow:none !important;position:static !important;inset:auto !important;transform:none !important;"
                + "margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;}"
                + ".banner-wrapper,.banner-text{box-shadow:none !important;position:static !important;inset:auto !important;"
                + "transform:none !important;margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;}"
                + "</style>";
    }

    public final class CloseBridge {
        @JavascriptInterface
        public void postMessage(String message) {
            final String body = message == null ? "" : message.trim();
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
                    // CTA posts JSON {event,data:{label,value}}; plain http(s) is link navigation.
                    if (body.startsWith("{") || body.startsWith("http://") || body.startsWith("https://")) {
                        MeheryPushPlugin.notifyUnity("OnInAppLink", body);
                        finish();
                        return;
                    }
                    dismiss();
                }
            });
        }
    }

    static final class ExpandIcon extends View {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint glyph = new Paint(Paint.ANTI_ALIAS_FLAG);

        ExpandIcon(Context context) {
            super(context);
            // Dark translucent tile so the expand glyph stays visible on any creative.
            fill.setColor(0x8A000000);
            glyph.setColor(Color.WHITE);
            glyph.setStyle(Paint.Style.STROKE);
            glyph.setStrokeCap(Paint.Cap.ROUND);
            glyph.setStrokeJoin(Paint.Join.ROUND);
            setWillNotDraw(false);
            setClickable(true);
        }

        @Override
        protected void onDraw(Canvas canvas) {
            float size = Math.min(getWidth(), getHeight());
            float radius = size * 0.16f;
            canvas.drawRoundRect(0f, 0f, size, size, radius, radius, fill);
            glyph.setStrokeWidth(Math.max(2f, size * 0.08f));
            float pad = size * 0.28f;
            float right = size - pad;
            float top = pad;
            canvas.drawLine(pad, pad + size * 0.16f, pad, right, glyph);
            canvas.drawLine(pad, right, right, right, glyph);
            canvas.drawLine(right, right, right, pad + size * 0.28f, glyph);
            canvas.drawLine(size * 0.46f, size * 0.54f, right, top, glyph);
            canvas.drawLine(size * 0.58f, top, right, top, glyph);
            canvas.drawLine(right, top, right, size * 0.42f, glyph);
        }
    }

    static final class ArrowView extends View {
        private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);

        ArrowView(Context context) {
            super(context);
            fill.setColor(Color.WHITE);
            fill.setStyle(Paint.Style.FILL);
        }

        @Override
        protected void onDraw(Canvas canvas) {
            Path path = new Path();
            path.moveTo(0f, 0f);
            path.lineTo(getWidth(), 0f);
            path.lineTo(getWidth() / 2f, getHeight());
            path.close();
            canvas.drawPath(path, fill);
        }
    }
}
