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
 * A banner is only the top strip, the same height Flutter uses, with the X on that strip.
 */
public final class MeheryInAppActivity extends Activity {
    static MeheryInAppActivity current;
    private String kind = "roadblock";
    private String html = "";
    private String align = "bottom-right";
    private boolean expanded;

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
            attrs.width = dp(260);
            attrs.height = dp(200);
            attrs.gravity = Gravity.TOP | Gravity.END;
            attrs.y = statusBarHeight() + dp(12);
            attrs.x = dp(12);
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
        } else if ("tooltip".equals(kind)) {
            attrs.width = (int) (screenWidth() * 0.78f);
            attrs.height = dp(132);
            attrs.gravity = Gravity.CENTER;
            attrs.x = 0;
            attrs.y = -dp(12);
            attrs.dimAmount = 0f;
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
            window.getDecorView().setBackgroundColor(Color.TRANSPARENT);
        } else if ("pip".equals(kind)) {
            placePip(attrs);
            window.clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);
        } else if ("inline".equals(kind)) {
            attrs.width = screenWidth();
            attrs.height = dp(140);
            attrs.gravity = Gravity.CENTER;
            attrs.x = 0;
            attrs.y = 0;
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
            placePip(lp);
        } else if ("inline".equals(kind)) {
            lp.width = screenWidth();
            lp.height = dp(140);
            lp.gravity = Gravity.CENTER;
            lp.x = 0;
            lp.y = 0;
        } else if ("tooltip".equals(kind)) {
            lp.width = (int) (screenWidth() * 0.78f);
            lp.height = dp(132);
            lp.gravity = Gravity.CENTER;
            lp.x = 0;
            lp.y = -dp(12);
        } else if (!"floater".equals(kind)) {
            lp.width = screenWidth();
            lp.height = screenHeight();
            lp.gravity = Gravity.TOP | Gravity.START;
            lp.y = 0;
            lp.dimAmount = 0f;
        }
        getWindowManager().updateViewLayout(decor, lp);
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
        web.addJavascriptInterface(new CloseBridge(), "InAppChannel");
        web.setWebViewClient(new WebViewClient() {
            @Override
            public void onPageFinished(WebView view, String url) {
                view.evaluateJavascript(closeScript(), null);
                if ("pip".equals(kind) && !expanded) {
                    view.evaluateJavascript(pipFitScript(), null);
                }
                if ("pip".equals(kind) && expanded) {
                    view.evaluateJavascript(pipExpandedFitScript(), null);
                }
                if ("inline".equals(kind)) {
                    view.evaluateJavascript(inlineFillScript(), null);
                }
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
        String imageUrl = ("pip".equals(kind) && html.toLowerCase().indexOf("<video") < 0) ? firstImageUrl(html) : "";
        if (imageUrl.length() > 0) {
            root.setBackgroundColor(expanded ? Color.BLACK : Color.TRANSPARENT);
            ImageView photo = new ImageView(this);
            photo.setScaleType(expanded ? ImageView.ScaleType.FIT_CENTER : ImageView.ScaleType.CENTER_CROP);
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
            ExpandIcon icon = new ExpandIcon(this);
            FrameLayout.LayoutParams iconParams = new FrameLayout.LayoutParams(dp(20), dp(20));
            iconParams.gravity = Gravity.TOP | Gravity.END;
            iconParams.topMargin = dp(6);
            iconParams.rightMargin = dp(6);
            icon.setLayoutParams(iconParams);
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

        TextView close = new TextView(this);
        close.setText("×");
        close.setTextColor(Color.WHITE);
        close.setGravity(Gravity.CENTER);
        close.setIncludeFontPadding(false);
        close.setTextSize(TypedValue.COMPLEX_UNIT_SP, 16);
        GradientDrawable circle = new GradientDrawable();
        circle.setShape(GradientDrawable.OVAL);
        circle.setColor(0x8A000000);
        close.setBackground(circle);
        int closeSize = dp(24);
        FrameLayout.LayoutParams closeParams = new FrameLayout.LayoutParams(closeSize, closeSize);
        closeParams.gravity = Gravity.TOP | Gravity.END;
        if ("bottomsheet".equals(kind)) {
            closeParams.topMargin = screenHeight() - (int) (screenHeight() * 0.64f) + dp(10);
        } else {
            closeParams.topMargin = banner ? dp(4) : statusBarHeight() + dp(8);
        }
        closeParams.rightMargin = dp(12);
        close.setLayoutParams(closeParams);
        close.setElevation(dp(6));
        close.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View view) {
                dismiss();
            }
        });
        root.addView(close);
        return root;
    }

    private void expandPip() {
        android.util.Log.i("MeheryPush", "pip expand");
        Intent intent = new Intent(this, MeheryInAppActivity.class);
        intent.putExtra("kind", "pip");
        intent.putExtra("html", html);
        intent.putExtra("align", align);
        intent.putExtra("expanded", true);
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
                    final Bitmap bitmap = expanded ? cropToArtwork(decoded) : decoded;
                    runOnUiThread(new Runnable() {
                        @Override
                        public void run() {
                            photo.setImageBitmap(bitmap);
                            if (expanded) {
                                photo.setScaleType(ImageView.ScaleType.FIT_CENTER);
                                int fill = edgeColor(bitmap);
                                photo.setBackgroundColor(fill);
                                if (photo.getParent() instanceof View) {
                                    ((View) photo.getParent()).setBackgroundColor(fill);
                                }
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

    private static String pipFitScript() {
        return "(function(){try{var html=document.documentElement,body=document.body;if(!html||!body)return;"
                + "html.style.margin='0';html.style.padding='0';html.style.overflow='hidden';"
                + "body.style.margin='0';body.style.overflow='hidden';body.style.transform='none';"
                + "var bw=Math.max(body.scrollWidth,html.scrollWidth,body.offsetWidth);var bh=Math.max(body.scrollHeight,html.scrollHeight,body.offsetHeight);"
                + "var vw=window.innerWidth,vh=window.innerHeight;if(!bw||!bh||!vw||!vh)return;var scale=Math.min(vw/bw,vh/bh);"
                + "if(scale>=0.98)return;body.style.transformOrigin='top left';body.style.transform='scale('+scale+')';"
                + "body.style.width=bw+'px';body.style.height=bh+'px';}catch(e){}})();";
    }

    private static String pipExpandedFitScript() {
        return "(function(){try{var html=document.documentElement,body=document.body;if(!html||!body)return;"
                + "html.style.margin='0';html.style.padding='0';html.style.width='100%';html.style.height='100%';html.style.overflow='hidden';html.style.background='#000';"
                + "body.style.margin='0';body.style.padding='0';body.style.overflow='hidden';body.style.transform='none';body.style.position='static';body.style.width='100%';body.style.minHeight='100%';"
                + "var images=document.querySelectorAll('img');for(var i=0;i<images.length;i++){images[i].style.maxWidth='100%';images[i].style.maxHeight='100%';images[i].style.objectFit='contain';images[i].style.objectPosition='center';}"
                + "var bw=Math.max(body.scrollWidth,html.scrollWidth,body.offsetWidth,1);var bh=Math.max(body.scrollHeight,html.scrollHeight,body.offsetHeight,1);"
                + "var vw=window.innerWidth,vh=window.innerHeight;if(!vw||!vh)return;var scale=Math.min(vw/bw,vh/bh);"
                + "if(scale<1.02&&scale>0.98)return;body.style.transformOrigin='top left';body.style.transform='scale('+scale+')';body.style.position='absolute';"
                + "body.style.left=((vw-bw*scale)/2)+'px';body.style.top=((vh-bh*scale)/2)+'px';}catch(e){}})();";
    }

    private static String inlineFillScript() {
        return "(function(){try{function white(c){if(!c)return false;var m=c.match(/rgba?\\((\\d+),\\s*(\\d+),\\s*(\\d+)(?:,\\s*([0-9.]+))?\\)/);if(!m)return false;if(m[4]!==undefined&&parseFloat(m[4])<0.08)return false;return +m[1]>245&&+m[2]>245&&+m[3]>245;}"
                + "var nodes=document.querySelectorAll('html,body,body *');var colored=null;"
                + "for(var i=0;i<nodes.length;i++){var el=nodes[i];var bg=window.getComputedStyle(el).backgroundColor;"
                + "if(white(bg)){el.style.setProperty('background','transparent','important');el.style.setProperty('background-color','transparent','important');el.style.setProperty('box-shadow','none','important');}"
                + "else if(bg&&bg!=='transparent'&&bg!=='rgba(0, 0, 0, 0)'){colored=el;}}"
                + "var html=document.documentElement,body=document.body;if(html){html.style.margin='0';html.style.padding='0';html.style.width='100%';}"
                + "if(body){body.style.margin='0';body.style.padding='0';body.style.width='100%';}"
                + "if(colored){var node=colored;while(node){node.style.setProperty('width','100%','important');node.style.setProperty('max-width','none','important');node.style.setProperty('margin-left','0','important');node.style.setProperty('margin-right','0','important');node.style.setProperty('left','0','important');node.style.setProperty('right','0','important');node.style.setProperty('transform','none','important');node.style.setProperty('box-sizing','border-box','important');if(node===document.body||node===document.documentElement)break;node=node.parentElement;}}"
                + "}catch(e){}})();";
    }

    private static String closeScript() {
        return "(function(){"
                + "window.handleClick=function(){if(window.InAppChannel){InAppChannel.postMessage('close');}};"
                + "document.addEventListener('click',function(e){"
                + "var t=e.target;if(!t||!t.closest)return;"
                + "if(t.closest('.close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss],[aria-label=\"Close\"]')){"
                + "e.preventDefault();e.stopPropagation();window.handleClick();}"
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
                    + "<style>html,body{margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;overflow:hidden;}"
                    + ".preview-wrapper,.pop-up-dimensions,.banner-wrapper{margin:0 !important;padding:0 !important;width:100% !important;max-width:100% !important;left:0 !important;right:0 !important;}"
                    + ".close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss]{display:none !important;}"
                    + "img{max-width:100%;height:auto;display:block;}</style>";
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
            runOnUiThread(new Runnable() {
                @Override
                public void run() {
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
            fill.setColor(0xFF111111);
            glyph.setColor(Color.WHITE);
            glyph.setStyle(Paint.Style.STROKE);
            glyph.setStrokeCap(Paint.Cap.ROUND);
            glyph.setStrokeJoin(Paint.Join.ROUND);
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
