using System.Collections.Generic;
using UnityEngine;
using Mehery.Push;

/// <summary>
/// Game-style login and home for a device test.
/// The typed player name is the user id. Each game tab and button sends an event.
/// </summary>
public sealed class MeheryPushSample : MonoBehaviour
{
    public string identifier;
    public string appId;
    public string appSecret;
    public bool sandbox = false;
    public bool developmentHost = false;
    public string playerId = "";

    enum Page
    {
        Login,
        Home,
    }

    enum GameTab
    {
        Play,
        Shop,
        Rewards,
        Profile,
    }

    static readonly Color Night = new Color(0.04f, 0.05f, 0.09f, 1f);
    static readonly Color Card = new Color(0.10f, 0.13f, 0.20f, 1f);
    static readonly Color Raised = new Color(0.14f, 0.18f, 0.28f, 1f);
    static readonly Color Field = new Color(0.06f, 0.08f, 0.13f, 1f);
    static readonly Color Gold = new Color(1f, 0.78f, 0.28f, 1f);
    static readonly Color Mint = new Color(0.22f, 0.90f, 0.62f, 1f);
    static readonly Color Coral = new Color(1f, 0.36f, 0.45f, 1f);
    static readonly Color Sky = new Color(0.25f, 0.78f, 1f, 1f);
    static readonly Color Violet = new Color(0.55f, 0.48f, 1f, 1f);
    static readonly Color Cream = new Color(0.96f, 0.97f, 1f, 1f);
    static readonly Color Muted = new Color(0.62f, 0.68f, 0.80f, 1f);
    static readonly Color Ink = new Color(0.07f, 0.08f, 0.12f, 1f);
    static Texture2D _round;
    static GUIStyle _slice;

    MeheryClient _client;
    Page _page;
    GameTab _tab = GameTab.Play;
    string _userId = "";
    string _signedInId = "";
    string _status = "Waiting for push token...";
    bool _busy;
    bool _registered;
    bool _nameFocused;
    readonly List<MeheryInAppMessage> _inbox = new List<MeheryInAppMessage>();
    int _acked;
    const string SignedInUserKey = "mehery_signed_in_user";
    const string SignedInVersionKey = "mehery_signed_in_version";
    const string InlinePlaceholder = "home_inline";
    const string TooltipPlaceholder = "home_tooltip";
    bool _placeholdersSent;

    void Start()
    {
        _client = new MeheryClient(new MeheryConfig
        {
            Identifier = identifier,
            AppId = appId,
            AppSecret = appSecret,
            Sandbox = sandbox,
            DevelopmentHost = developmentHost,
        });

        MeheryPushNative.TokenReceived += OnToken;
        MeheryPushNative.TokenFailed += OnTokenFailed;
        MeheryPushNative.InAppClosed += OnNativeInAppClosed;
        MeheryPushNative.InAppLink += OnNativeInAppLink;
        MeheryPushNative.NotificationOpened += OnNotificationOpen;
        var saved = PlayerPrefs.GetString(SignedInUserKey, "");
        var savedVersion = PlayerPrefs.GetString(SignedInVersionKey, "");
        if (saved.Length > 0 && savedVersion == Application.version)
        {
            _userId = saved;
            _signedInId = saved;
            _page = Page.Home;
            _status = "Signed in as " + saved;
        }
        MeheryPushNative.RequestToken();
    }

    void OnDestroy()
    {
        MeheryPushNative.TokenReceived -= OnToken;
        MeheryPushNative.TokenFailed -= OnTokenFailed;
        MeheryPushNative.InAppClosed -= OnNativeInAppClosed;
        MeheryPushNative.InAppLink -= OnNativeInAppLink;
        MeheryPushNative.NotificationOpened -= OnNotificationOpen;
    }

    void OnToken(string token)
    {
        if (_signedInId.Length == 0)
        {
            _status = "Registering this phone...";
        }
        var android = Application.platform == RuntimePlatform.Android;
        _client.InitializeAndSendToken(android ? token : null, android ? null : token, registered =>
        {
            _registered = registered;
            Debug.Log("[MeheryPush] registered=" + registered);
            if (!registered)
            {
                _status = "Device registration failed.";
                return;
            }
            if (_signedInId.Length > 0)
            {
                _status = "Signed in as " + _signedInId;
                ResumeHome();
                return;
            }
            _status = "Phone registered. Type your player name.";
        });
    }

    void ResumeHome()
    {
        _busy = true;
        _client.Login(_signedInId, linked =>
        {
            _busy = false;
            Debug.Log("[MeheryPush] login=" + linked);
            if (!linked)
            {
                _status = "Signed in as " + _signedInId;
                return;
            }
            _page = Page.Home;
            _tab = GameTab.Play;
            _status = "Signed in as " + _signedInId;
            _client.InitPage("home");
            AnnouncePlaceholders();
            RefreshInApp();
        });
    }

    void OnTokenFailed(string message)
    {
        _status = "No push token. " + message;
        Debug.LogWarning("[MeheryPush] sample stopped: " + message);
    }

    void SignIn()
    {
        var userId = (_userId ?? "").Trim();
        if (userId.Length == 0 || !_registered || _busy)
        {
            if (userId.Length == 0)
            {
                _status = "Enter a player name.";
            }
            return;
        }

        _busy = true;
        _status = "Signing in as " + userId + "...";
        _client.Login(userId, linked =>
        {
            _busy = false;
            Debug.Log("[MeheryPush] login=" + linked);
            if (!linked)
            {
                _status = "Login failed.";
                return;
            }

            _signedInId = userId;
            _page = Page.Home;
            _tab = GameTab.Play;
            _status = "Signed in as " + userId;
            PlayerPrefs.SetString(SignedInUserKey, userId);
            PlayerPrefs.SetString(SignedInVersionKey, Application.version);
            PlayerPrefs.Save();
            _client.InitPage("home");
            AnnouncePlaceholders();
            RefreshInApp();
        });
    }

    void AnnouncePlaceholders()
    {
        if (_placeholdersSent)
        {
            return;
        }
        _placeholdersSent = true;
        SendPlaceholder(InlinePlaceholder);
        SendPlaceholder(TooltipPlaceholder);
    }

    void SendPlaceholder(string id)
    {
        _client.SendEvent("widget_open", new Dictionary<string, object> { { "compare", id } }, ok =>
        {
            Debug.Log("[MeheryPush] widget_open " + id + "=" + ok);
        });
    }

    void SendNamedEvent(string eventName, string screen, string itemId)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        _status = "Sending " + eventName + "...";
        var data = new Dictionary<string, object>
        {
            { "source", "game" },
            { "screen_name", screen },
        };
        if (!string.IsNullOrEmpty(itemId))
        {
            data["item_id"] = itemId;
        }
        _client.SendEvent(eventName, data, sent =>
        {
            _busy = false;
            _status = sent ? "Event sent: " + eventName : "Event failed: " + eventName;
            Debug.Log("[MeheryPush] " + eventName + "=" + sent);
            if (sent)
            {
                RefreshInApp();
            }
        });
    }

    void OpenTab(GameTab tab, string eventName)
    {
        if (_tab == tab)
        {
            return;
        }
        _tab = tab;
        SendNamedEvent(eventName, tab.ToString().ToLowerInvariant(), "");
    }

    void SignOut()
    {
        if (_busy || _signedInId.Length == 0)
        {
            return;
        }

        _busy = true;
        _status = "Signing out...";
        var userId = _signedInId;
        _client.Logout(userId, done =>
        {
            _busy = false;
            Debug.Log("[MeheryPush] logout=" + done);
            _page = Page.Login;
            _signedInId = "";
            _nameFocused = false;
            _inbox.Clear();
            _acked = 0;
            PlayerPrefs.DeleteKey(SignedInUserKey);
            PlayerPrefs.Save();
            _placeholdersSent = false;
            _status = done ? "Signed out. Delink was called for " + userId + "." : "Sign out failed.";
        });
    }

    void RefreshInApp()
    {
        _client.PollInApp(messages =>
        {
            _inbox.Clear();
            if (messages != null)
            {
                _inbox.AddRange(messages);
            }
            _acked = 0;
            if (_inbox.Count > 0)
            {
                _status = "In-app: " + _inbox[0].Kind;
            }
            AcknowledgeCurrent();
        });
    }

    void AcknowledgeCurrent()
    {
        if (_inbox.Count == 0 || _acked > 0)
        {
            return;
        }
        _acked = 1;
        _client.AckInApp(_inbox[0], ok => Debug.Log("[MeheryPush] in-app ack=" + ok));
        ShowNativeInApp();
    }

    void ShowNativeInApp()
    {
        if (_inbox.Count == 0 || _inbox[0].Html.Length == 0)
        {
            return;
        }
        var current = _inbox[0];
        MeheryPushNative.ShowInApp(current.Kind, current.Html, current.Align, current.CrossColor, current.CrossBgColor, current.CrossBorderColor, current.Draggable, current.WidthPct, current.HeightPct);
        Debug.Log("[MeheryPush] show in-app " + _inbox[0].Kind + " align=" + _inbox[0].Align + " html=" + _inbox[0].Html.Length);
    }

    void OnNativeInAppClosed()
    {
        if (_inbox.Count == 0)
        {
            return;
        }
        _client.TrackInApp(_inbox[0], "dismissed", "", ok => Debug.Log("[MeheryPush] in-app dismissed=" + ok));
        CloseInApp();
    }

    void OnNotificationOpen(string destination)
    {
        MeheryPushNative.ClearPendingOpen();
        var page = (destination ?? "").Trim().TrimStart('/');
        if (page.Length == 0 || _signedInId.Length == 0)
        {
            return;
        }
        _page = Page.Home;
        if (string.Equals(page, "play", System.StringComparison.OrdinalIgnoreCase)) OpenTab(GameTab.Play, "play_open");
        else if (string.Equals(page, "shop", System.StringComparison.OrdinalIgnoreCase)) OpenTab(GameTab.Shop, "shop_open");
        else if (string.Equals(page, "rewards", System.StringComparison.OrdinalIgnoreCase)) OpenTab(GameTab.Rewards, "rewards_open");
        else if (string.Equals(page, "profile", System.StringComparison.OrdinalIgnoreCase)) OpenTab(GameTab.Profile, "profile_open");
        else if (string.Equals(page, "home", System.StringComparison.OrdinalIgnoreCase)) _tab = GameTab.Play;
    }

    void OnNativeInAppLink(string payload)
    {
        if (_inbox.Count == 0)
        {
            return;
        }

        // Button CTA: data.ctaId = button name (label); URL is redirect + button_id.
        // Background / notification_url tap (INAPP_OPEN): track event "open" (not cta).
        var message = _inbox[0];
        var eventType = "";
        var label = "";
        var value = payload ?? "";
        var trimmed = value.Trim();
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
                        var nestedUrl = data["url"].ToString().Trim();
                        if (nestedUrl.Length > 0)
                        {
                            value = nestedUrl;
                        }
                    }
                }
            }
        }

        var isHttp = value.StartsWith("http://") || value.StartsWith("https://");
        var upper = (eventType ?? "").ToUpperInvariant();
        var isOpenEvent = upper == "INAPP_OPEN" || upper == "OPEN";
        // Never use the URL as ctaId — prefer payload label, else campaign CTA button name.
        var ctaName = label;
        if (ctaName.Length == 0 && message.ButtonLabels.Count > 0)
        {
            ctaName = message.ButtonLabels[0];
        }
        if (value.Length > 0 || ctaName.Length > 0)
        {
            if (isOpenEvent)
            {
                // Video / background engagement: still event "open", but ctaId = button name (not URL).
                var openId = ctaName.Length > 0 ? ctaName : value;
                _client.TrackInApp(message, "open", openId, ok => Debug.Log("[MeheryPush] in-app open=" + ok + " name=" + openId));
            }
            else
            {
                // Button or video tap with URL: ctaId = button name; button_id = URL.
                if (ctaName.Length == 0)
                {
                    ctaName = "Open";
                }
                _client.TrackInApp(message, "cta", ctaName, value, ok => Debug.Log("[MeheryPush] in-app cta=" + ok + " name=" + ctaName));
            }
            if (isHttp)
            {
                Application.OpenURL(value);
            }
        }

        CloseInApp();
    }

    void CloseInApp()
    {
        if (_inbox.Count == 0)
        {
            return;
        }
        MeheryPushNative.HideInApp();
        _inbox.RemoveAt(0);
        _acked = 0;
        _status = _inbox.Count == 0 ? "In-app closed." : "In-app: " + _inbox[0].Kind;
        AcknowledgeCurrent();
    }

    void TapInAppButton(int index)
    {
        if (_inbox.Count == 0)
        {
            return;
        }
        var message = _inbox[0];
        var label = index < message.ButtonLabels.Count ? message.ButtonLabels[index] : "";
        var buttonId = index < message.ButtonValues.Count ? message.ButtonValues[index] : "";
        // ctaId = button name; button_id = URL/value; redirect when http(s).
        var ctaName = label.Length > 0 ? label : buttonId;
        _client.TrackInApp(message, "cta", ctaName, buttonId, ok => Debug.Log("[MeheryPush] in-app cta=" + ok + " name=" + ctaName));
        if (buttonId.StartsWith("http://") || buttonId.StartsWith("https://"))
        {
            Application.OpenURL(buttonId);
        }
        CloseInApp();
    }

    void OnGUI()
    {
        var scale = Screen.dpi > 0f ? Mathf.Max(1f, Screen.dpi / 160f) : 2f;
        var previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var width = Screen.width / scale;
        var height = Screen.height / scale;
        GUI.skin.settings.cursorColor = Gold;
        GUI.skin.settings.selectionColor = new Color(1f, 0.78f, 0.28f, 0.35f);
        GUI.skin.settings.cursorFlashSpeed = 1f;

        var safe = Screen.safeArea;
        var top = (Screen.height - safe.yMax) / scale;
        var bottom = safe.yMin / scale;
        if (top < 28f) top = 28f;
        if (bottom < 8f) bottom = 8f;

        DrawBackdrop(width, height, top);
        if (_page == Page.Login)
        {
            DrawLogin(width, height, top, bottom);
        }
        else
        {
            DrawHome(width, height, top, bottom);
            DrawInApp(width, height);
        }

        GUI.matrix = previous;
    }

    void DrawBackdrop(float width, float height, float top)
    {
        Paint(new Rect(0f, 0f, width, height), Night);
        Paint(new Rect(0f, 0f, width, height * 0.42f), new Color(0.18f, 0.10f, 0.02f, 0.55f));
        Paint(new Rect(0f, height * 0.72f, width, height * 0.28f), new Color(0.02f, 0.10f, 0.16f, 0.45f));
        Paint(new Rect(0f, top, width, 3f), Gold);
    }

    void DrawLogin(float width, float height, float top, float bottom)
    {
        var cardHeight = 460f;
        var available = height - top - bottom;
        var y = top + Mathf.Max(0f, (available - cardHeight) * 0.46f);
        var card = new Rect(20f, y, width - 40f, cardHeight);
        PaintRound(new Rect(card.x, card.y + 6f, card.width, card.height), new Color(0f, 0f, 0f, 0.45f));
        PaintRound(card, Card);
        Paint(new Rect(card.x + 22f, card.y, card.width - 44f, 3f), Gold);
        GUILayout.BeginArea(new Rect(card.x + 22f, card.y + 28f, card.width - 44f, card.height - 48f));
        CenterLabel("LIVE ARENA", Sky, 13, true);
        GUILayout.Space(4f);
        CenterLabel("ARENA", Gold, 40, true);
        CenterLabel("Enter the pit under your own name.", Muted, 15, false);
        GUILayout.Space(22f);
        CenterLabel("PLAYER NAME", Gold, 12, true);
        GUILayout.Space(6f);
        DrawNameField();
        GUILayout.Space(6f);
        var typed = (_userId ?? "").Trim();
        CenterLabel(typed.Length + " characters", Mint, 13, false);
        GUILayout.Space(18f);
        GUI.enabled = _registered && !_busy;
        if (ColorButton("Play", Gold, Ink, 56f))
        {
            SignIn();
        }
        GUI.enabled = true;
        GUILayout.Space(14f);
        CenterLabel(_status, Muted, 13, false);
        GUILayout.EndArea();
    }

    void DrawNameField()
    {
        var style = new GUIStyle(GUI.skin.textField);
        style.fontSize = 22;
        style.fontStyle = FontStyle.Bold;
        style.alignment = TextAnchor.MiddleLeft;
        style.padding = new RectOffset(14, 14, 10, 10);
        style.normal.textColor = Cream;
        style.focused.textColor = Cream;
        style.hover.textColor = Cream;
        style.active.textColor = Cream;

        GUI.SetNextControlName("player-name");
        var rect = GUILayoutUtility.GetRect(10f, 56f, GUILayout.ExpandWidth(true));
        PaintRound(rect, Field);
        Paint(new Rect(rect.x + 12f, rect.y, rect.width - 24f, 2f), Gold);
        var shown = _userId ?? "";
        var previousCursor = GUI.skin.settings.cursorColor;
        GUI.skin.settings.cursorColor = new Color(0f, 0f, 0f, 0f);
        var next = GUI.TextField(rect, shown, style);
        GUI.skin.settings.cursorColor = previousCursor;
        if (next != shown)
        {
            _userId = next;
        }
        if (!_nameFocused && Event.current.type == EventType.Repaint)
        {
            GUI.FocusControl("player-name");
            _nameFocused = true;
        }
        if (GUI.GetNameOfFocusedControl() == "player-name" && Mathf.Repeat(Time.realtimeSinceStartup, 1f) < 0.55f)
        {
            float textWidth = 0f;
            if (shown.Length > 0)
            {
                textWidth = style.CalcSize(new GUIContent(shown)).x - style.padding.left - style.padding.right;
                if (textWidth < 0f) textWidth = 0f;
            }
            float caretX = rect.x + style.padding.left + textWidth;
            float caretH = style.fontSize;
            float caretY = rect.y + (rect.height - caretH) * 0.5f;
            Paint(new Rect(caretX, caretY, 2f, caretH), Gold);
        }
    }

    void DrawHome(float width, float height, float top, float bottom)
    {
        var tabBar = 72f;
        var headerH = 78f;
        var headerY = top;
        Paint(new Rect(0f, headerY, width, headerH), new Color(0.07f, 0.09f, 0.14f, 1f));
        Paint(new Rect(0f, headerY + headerH - 2f, width, 2f), Gold);
        GUILayout.BeginArea(new Rect(16f, headerY + 10f, width - 32f, headerH - 18f));
        CenterLabel(_signedInId.Length > 0 ? _signedInId : "Arena", Gold, 26, true);
        CenterLabel(_status, Muted, 13, false);
        GUILayout.EndArea();

        var contentTop = headerY + headerH + 14f;
        var contentBottom = height - bottom - tabBar - 10f;
        var content = new Rect(14f, contentTop, width - 28f, Mathf.Max(120f, contentBottom - contentTop));
        PaintRound(content, Card);
        GUILayout.BeginArea(new Rect(content.x + 18f, content.y + 16f, content.width - 36f, content.height - 28f));
        GUILayout.FlexibleSpace();
        if (_tab == GameTab.Play) DrawPlay();
        else if (_tab == GameTab.Shop) DrawShop();
        else if (_tab == GameTab.Rewards) DrawRewards();
        else DrawProfile();
        var inline = CurrentInline();
        if (inline != null && inline.Html.Length == 0)
        {
            GUILayout.Space(12f);
            DrawMessageBody(inline, true);
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();

        DrawTabs(width, height - bottom - tabBar, tabBar);
    }

    static void CenterLabel(string text, Color color, int size, bool title)
    {
        var style = title ? TitleStyle(color, size) : BodyStyle(color, size);
        style.alignment = TextAnchor.MiddleCenter;
        GUILayout.Label(text, style);
    }

    void DrawPlay()
    {
        CenterLabel("BATTLE", Sky, 12, true);
        CenterLabel("Play", Cream, 32, true);
        CenterLabel("Start a match or a practice round.", Muted, 15, false);
        GUILayout.Space(18f);
        GUI.enabled = !_busy;
        if (ColorButton("Start match", Gold, Ink, 58f)) SendNamedEvent("match_start", "play", "");
        GUILayout.Space(12f);
        if (ColorButton("Practice", Sky, Ink, 58f)) SendNamedEvent("practice_start", "play", "");
        GUI.enabled = true;
    }

    void DrawShop()
    {
        CenterLabel("ARMORY", Gold, 12, true);
        CenterLabel("Shop", Cream, 32, true);
        CenterLabel("Look at an item, or add it to the cart.", Muted, 15, false);
        GUILayout.Space(16f);
        GUI.enabled = !_busy;
        DrawItem("Sword", "sword", Gold);
        GUILayout.Space(12f);
        DrawItem("Shield", "shield", Sky);
        GUI.enabled = true;
    }

    void DrawItem(string label, string itemId, Color accent)
    {
        var row = GUILayoutUtility.GetRect(10f, 28f, GUILayout.ExpandWidth(true));
        PaintRound(new Rect(row.x, row.y + 4f, 18f, 18f), accent);
        var name = TitleStyle(Cream, 20);
        name.alignment = TextAnchor.MiddleLeft;
        GUI.Label(new Rect(row.x + 28f, row.y, row.width - 28f, row.height), label, name);
        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        if (ColorButton("View", Sky, Ink, 48f)) SendNamedEvent("view_item", "shop", itemId);
        GUILayout.Space(10f);
        if (ColorButton("Add", Mint, Ink, 48f)) SendNamedEvent("add_to_cart", "shop", itemId);
        GUILayout.EndHorizontal();
    }

    void DrawRewards()
    {
        CenterLabel("VAULT", Violet, 12, true);
        CenterLabel("Rewards", Cream, 32, true);
        CenterLabel("Claim the daily gift, or check in-app messages.", Muted, 15, false);
        GUILayout.Space(18f);
        GUI.enabled = !_busy;
        if (ColorButton("Claim daily gift", Gold, Ink, 58f)) SendNamedEvent("daily_reward", "rewards", "daily_gift");
        GUILayout.Space(12f);
        if (ColorButton("Check messages", Mint, Ink, 58f))
        {
            _status = "Checking in-app messages...";
            RefreshInApp();
        }
        GUI.enabled = true;
    }

    void DrawProfile()
    {
        CenterLabel("PLAYER", Coral, 12, true);
        CenterLabel("Profile", Cream, 32, true);
        CenterLabel("Signed in as " + _signedInId, Muted, 16, false);
        GUILayout.Space(18f);
        GUI.enabled = !_busy;
        if (ColorButton("Sign out", Coral, Cream, 58f)) SignOut();
        GUI.enabled = true;
    }

    void DrawTabs(float width, float y, float height)
    {
        var names = new[] { "Play", "Shop", "Rewards", "Profile" };
        var tabs = new[] { GameTab.Play, GameTab.Shop, GameTab.Rewards, GameTab.Profile };
        var events = new[] { "play_open", "shop_open", "rewards_open", "profile_open" };
        var colors = new[] { Gold, Sky, Mint, Coral };
        var tabWidth = width / names.Length;
        Paint(new Rect(0f, y, width, height), new Color(0.05f, 0.06f, 0.10f, 1f));
        Paint(new Rect(0f, y, width, 1f), new Color(1f, 1f, 1f, 0.08f));
        for (var i = 0; i < names.Length; i++)
        {
            var rect = new Rect(i * tabWidth, y, tabWidth, height);
            var selected = _tab == tabs[i];
            if (selected)
            {
                Paint(new Rect(rect.x + 16f, rect.y, rect.width - 32f, 3f), colors[i]);
            }
            var style = BodyStyle(selected ? colors[i] : Muted, 14);
            style.alignment = TextAnchor.MiddleCenter;
            style.fontStyle = FontStyle.Bold;
            GUI.Label(rect, names[i], style);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                OpenTab(tabs[i], events[i]);
            }
        }
    }

    void DrawInApp(float width, float height)
    {
        if (_inbox.Count == 0 || _inbox[0].Kind == "inline" || _inbox[0].Html.Length > 0)
        {
            return;
        }

        var message = _inbox[0];
        if (message.Kind == "roadblock" || message.Kind == "bottomsheet")
        {
            Paint(new Rect(0f, 0f, width, height), new Color(0f, 0f, 0f, 0.55f));
        }

        Rect card;
        if (message.Kind == "banner") card = new Rect(16f, 16f, width - 32f, 200f);
        else if (message.Kind == "bottomsheet") card = new Rect(0f, height - 300f, width, 300f);
        else if (message.Kind == "tooltip" || message.Kind == "floater") card = new Rect(width - 280f, 24f, 260f, 200f);
        else if (message.Kind == "pip") card = new Rect(width - 220f, height - 190f, 200f, 160f);
        else card = new Rect(24f, (height - 300f) * 0.5f, width - 48f, 300f);

        PaintRound(card, Raised);
        GUILayout.BeginArea(new Rect(card.x + 12f, card.y + 12f, card.width - 24f, card.height - 24f));
        DrawMessageBody(message, false);
        GUILayout.EndArea();
    }

    void DrawMessageBody(MeheryInAppMessage message, bool inline)
    {
        var titleColor = inline ? Gold : Ink;
        var bodyColor = inline ? Cream : Ink;
        GUILayout.BeginHorizontal();
        GUILayout.Label(message.Title, TitleStyle(titleColor, 18));
        GUILayout.FlexibleSpace();
        if (ColorButton("X", Coral, Cream, 36f))
        {
            CloseInApp();
        }
        GUILayout.EndHorizontal();
        if (message.Body.Length > 0)
        {
            GUILayout.Label(message.Body, BodyStyle(bodyColor, 14));
        }
        GUI.enabled = !_busy;
        var count = message.ButtonLabels.Count;
        for (var i = 0; i < count; i++)
        {
            var index = i;
            if (ColorButton(message.ButtonLabels[i], Gold, Ink, 40f))
            {
                TapInAppButton(index);
            }
        }
        GUI.enabled = true;
    }

    MeheryInAppMessage CurrentInline()
    {
        if (_inbox.Count == 0 || _inbox[0].Kind != "inline")
        {
            return null;
        }
        return _inbox[0];
    }

    static void Paint(Rect rect, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    static void PaintRound(Rect rect, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        GUI.Label(rect, GUIContent.none, Slice());
        GUI.color = previous;
    }

    static GUIStyle Slice()
    {
        if (_slice != null)
        {
            return _slice;
        }
        _slice = new GUIStyle();
        _slice.normal.background = RoundTex();
        _slice.border = new RectOffset(18, 18, 18, 18);
        return _slice;
    }

    static Texture2D RoundTex()
    {
        if (_round != null)
        {
            return _round;
        }
        const int size = 64;
        const float radius = 18f;
        _round = new Texture2D(size, size, TextureFormat.RGBA32, false);
        _round.wrapMode = TextureWrapMode.Clamp;
        _round.hideFlags = HideFlags.HideAndDontSave;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = 0f;
                var dy = 0f;
                if (x < radius) dx = radius - x;
                else if (x > size - 1 - radius) dx = x - (size - 1 - radius);
                if (y < radius) dy = radius - y;
                else if (y > size - 1 - radius) dy = y - (size - 1 - radius);
                var alpha = 1f;
                if (dx > 0f || dy > 0f)
                {
                    alpha = Mathf.Clamp01(radius + 0.75f - Mathf.Sqrt(dx * dx + dy * dy));
                }
                _round.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        _round.Apply();
        return _round;
    }

    static bool ColorButton(string label, Color fill, Color text, float height)
    {
        var rect = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
        PaintRound(new Rect(rect.x, rect.y + 4f, rect.width, rect.height - 2f), new Color(0f, 0f, 0f, 0.40f));
        PaintRound(rect, fill);
        Paint(new Rect(rect.x + 16f, rect.y + 2f, rect.width - 32f, 2f), new Color(1f, 1f, 1f, 0.35f));
        var style = BodyStyle(text, 17);
        style.alignment = TextAnchor.MiddleCenter;
        style.fontStyle = FontStyle.Bold;
        GUI.Label(rect, label, style);
        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }

    static GUIStyle TitleStyle(Color color, int size)
    {
        var style = new GUIStyle(GUI.skin.label);
        style.fontSize = size;
        style.fontStyle = FontStyle.Bold;
        style.wordWrap = true;
        style.normal.textColor = color;
        style.hover.textColor = color;
        return style;
    }

    static GUIStyle BodyStyle(Color color, int size)
    {
        var style = new GUIStyle(GUI.skin.label);
        style.fontSize = size;
        style.wordWrap = true;
        style.normal.textColor = color;
        style.hover.textColor = color;
        return style;
    }
}
