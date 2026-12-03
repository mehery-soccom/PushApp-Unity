using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Mehery.Push
{
    /// <summary>
    /// One in-app message from the in-app poll endpoint.
    /// The template HTML is reduced to text and up to three buttons so Unity
    /// can draw banner, roadblock, bottom sheet, tooltip, inline, and pip.
    /// </summary>
    public sealed class MeheryInAppMessage
    {
        public string Kind = "roadblock";
        public string Title = "";
        public string Body = "";
        public string Html = "";
        public string MessageId = "";
        public string FilterId = "";
        public string JournlId = "";
        public string PlaceholderId = "";
        public string Align = "bottom-right";
        /// <summary>Admin template width as percent of screen (1–100). 0 = unset.</summary>
        public int WidthPct;
        /// <summary>Admin template height as percent of screen (1–100). 0 = unset.</summary>
        public int HeightPct;
        public string CrossColor = "";
        public string CrossBgColor = "";
        public string CrossBorderColor = "";
        /// <summary>Floater `draggable` — when true the card can be dragged on screen.</summary>
        public bool Draggable;
        public readonly List<string> ButtonLabels = new List<string>();
        public readonly List<string> ButtonValues = new List<string>();

        public static MeheryInAppMessage[] FromPoll(string json)
        {
            var found = new List<MeheryInAppMessage>();
            var root = MeheryJson.AsMap(MeheryJson.Parse(json));
            if (root == null)
            {
                return found.ToArray();
            }
            object success;
            if (root.TryGetValue("success", out success) && success is bool && !(bool)success)
            {
                return found.ToArray();
            }
            object results;
            if (!root.TryGetValue("results", out results))
            {
                return found.ToArray();
            }
            var list = results as List<object>;
            if (list == null)
            {
                return found.ToArray();
            }
            for (var i = 0; i < list.Count; i++)
            {
                var item = MeheryJson.AsMap(list[i]);
                if (item == null)
                {
                    continue;
                }
                var message = FromItem(item);
                if (message == null)
                {
                    continue;
                }
                if (message.Title.Length > 0 || message.Body.Length > 0 || message.ButtonLabels.Count > 0 || message.Html.Length > 0)
                {
                    found.Add(message);
                }
            }
            return found.ToArray();
        }

        static MeheryInAppMessage FromItem(Dictionary<string, object> item)
        {
            var message = new MeheryInAppMessage();
            message.MessageId = Text(item, "messageId");
            if (message.MessageId.Length == 0)
            {
                message.MessageId = Text(item, "message_id");
            }
            message.FilterId = Text(item, "filterId");
            if (message.FilterId.Length == 0)
            {
                message.FilterId = Text(item, "filter_id");
            }
            message.JournlId = Text(item, "journlId");
            if (message.JournlId.Length == 0)
            {
                message.JournlId = Text(item, "journalId");
            }
            var template = Child(item, "template");
            var style = template == null ? null : Child(template, "style");
            var code = style == null ? "" : Text(style, "code");
            message.Kind = KindFrom(code);
            message.PlaceholderId = CompareOf(item);
            message.Align = AlignFrom(style, message.Kind);
            // Tooltip is always screen-centered (card + arrow), independent of admin bottom defaults.
            if (message.Kind == "tooltip")
            {
                message.Align = "center-center";
            }
            message.WidthPct = ClampPct(DimensionExact(style, "width"));
            message.HeightPct = ClampPct(DimensionExact(style, "height"));
            // templateStyle['draggable']. Floater defaults to draggable when unset.
            message.Draggable = BoolFlag(style, "draggable", message.Kind == "floater");
            var html = style == null ? "" : Text(style, "html");
            message.Html = Unescape(html);
            // Close button defaults: white X on semi-black circle.
            message.CrossColor = Text(style, "cross_color");
            if (message.CrossColor.Length == 0)
            {
                message.CrossColor = Text(style, "close_button_icon_color");
            }
            if (message.CrossColor.Length == 0)
            {
                message.CrossColor = "#FFFFFF";
            }
            message.CrossBgColor = Text(style, "cross_bg_color");
            if (message.CrossBgColor.Length == 0)
            {
                message.CrossBgColor = Text(style, "close_button_background_color");
            }
            if (message.CrossBgColor.Length == 0)
            {
                message.CrossBgColor = "rgba(0,0,0,.55)";
            }
            message.CrossBorderColor = Text(style, "cross_border_color");
            // Tooltip always uses SDK chrome (padding + bottom arrow), even when admin HTML exists.
            if (message.Kind == "tooltip")
            {
                var tip = TooltipHtml(style);
                if (tip.Length > 0)
                {
                    message.Html = tip;
                }
                else if (message.Html.Length > 0)
                {
                    message.Html = WithTooltipChrome(message.Html, style);
                }
            }
            else if (message.Html.Length == 0)
            {
                message.Html = BuildHtml(message.Kind, style, code);
            }
            // Always apply: image as CSS/layer background when present, else bg_color.
            message.Html = WithCampaignBackground(message.Html, style, message.Kind);
            if (message.Kind == "roadblock")
            {
                // Fullscreen bg (image or color) + centered inset video/media + close top-right.
                message.Html = WithRoadblockLayout(message.Html);
            }
            var bgImage = BackgroundUrl(style);
            UnityEngine.Debug.Log("[MeheryPush] in-app code=" + code
                + " kind=" + message.Kind
                + " html=" + (message.Html == null ? 0 : message.Html.Length)
                + " bgImage=" + (bgImage.Length > 0 ? bgImage : "no")
                + " bgColor=" + (Text(style, "bg_color").Length > 0 ? Text(style, "bg_color") : "no")
                + " keys=" + Keys(style));
            if (message.Html.Length == 0)
            {
                return null;
            }
            FillFromHtml(message, message.Html);
            FillButtonsFromStyle(message, style);
            if (message.Title.Length == 0)
            {
                message.Title = KindTitle(message.Kind);
            }
            return message;
        }

        static string BuildHtml(string kind, Dictionary<string, object> style, string code)
        {
            if (kind == "tooltip" || kind == "floater")
            {
                return TooltipHtml(style);
            }
            if (kind == "banner")
            {
                return BannerHtml(style);
            }
            if (kind == "pip")
            {
                var pipImage = PipImageUrl(style);
                if (pipImage.Length == 0)
                {
                    pipImage = BackgroundUrl(style);
                }
                if (pipImage.Length == 0)
                {
                    pipImage = ImageUrl(style, "");
                }
                return PipHtml(pipImage, HttpUrl(Text(style, "video_url")), Text(style, "richline_1"), Text(style, "line_2"));
            }
            if (kind == "roadblock")
            {
                var bgImage = BackgroundUrl(style);
                var line1 = Text(style, "richline_1");
                if (line1.Length == 0)
                {
                    line1 = Text(style, "line_1");
                }
                var line2 = Text(style, "line_2");
                var line3 = Text(style, "line_3");
                var width = Dimension(style, "width");
                var height = Dimension(style, "height");
                var imageCreative = (code ?? "").ToLowerInvariant().Contains("image") || (width >= 90 && height >= 90);
                // Image-only roadblock: full-bleed photo. Otherwise text sheet with image/color background.
                if (bgImage.Length > 0 && imageCreative && line1.Length == 0 && line2.Length == 0 && line3.Length == 0)
                {
                    return FullBleedHtml(bgImage, style);
                }
                return RoadblockHtml(style);
            }
            return LayoutHtml(kind, style);
        }

        static string BackgroundUrl(Dictionary<string, object> style)
        {
            string[] preferred = {
                "bg_image_url", "background_image_url", "background_image", "bg_image",
                "backgroundImage", "backgroundImageUrl"
            };
            for (var i = 0; i < preferred.Length; i++)
            {
                var url = HttpUrl(Text(style, preferred[i]));
                if (url.Length > 0)
                {
                    return url;
                }
            }
            if (style == null)
            {
                return "";
            }
            foreach (var pair in style)
            {
                var key = (pair.Key ?? "").ToLowerInvariant();
                if (key.IndexOf("background") < 0 && key.IndexOf("bg_image") < 0 && key.IndexOf("bgimage") < 0)
                {
                    continue;
                }
                var url = HttpUrl(pair.Value == null ? "" : pair.Value.ToString());
                if (url.Length > 0)
                {
                    return url;
                }
            }
            return "";
        }

        static string ImageUrl(Dictionary<string, object> style, string html)
        {
            string[] preferred = {
                "bg_image_url", "background_image_url", "background_image", "bg_image",
                "image_url", "image", "creative_url", "media_url"
            };
            for (var i = 0; i < preferred.Length; i++)
            {
                var url = HttpUrl(Text(style, preferred[i]));
                if (url.Length > 0)
                {
                    return url;
                }
            }
            if (style != null)
            {
                foreach (var pair in style)
                {
                    var key = (pair.Key ?? "").ToLowerInvariant();
                    if (key.IndexOf("image") < 0 && key.IndexOf("creative") < 0)
                    {
                        continue;
                    }
                    var url = HttpUrl(pair.Value == null ? "" : pair.Value.ToString());
                    if (url.Length > 0)
                    {
                        return url;
                    }
                }
            }
            return HttpUrl(html);
        }

        static int Dimension(Dictionary<string, object> style, string axis)
        {
            if (style == null)
            {
                return -1;
            }
            var found = -1;
            foreach (var pair in style)
            {
                var key = (pair.Key ?? "").ToLowerInvariant();
                if (key != axis && key.IndexOf(axis) < 0)
                {
                    continue;
                }
                var number = ParsePercent(pair.Value == null ? "" : pair.Value.ToString());
                if (number >= 0)
                {
                    found = number;
                }
            }
            return found;
        }

        static int DimensionExact(Dictionary<string, object> style, string axis)
        {
            if (style == null || string.IsNullOrEmpty(axis))
            {
                return -1;
            }
            foreach (var pair in style)
            {
                var key = (pair.Key ?? "").ToLowerInvariant();
                if (key != axis)
                {
                    continue;
                }
                return ParsePercent(pair.Value == null ? "" : pair.Value.ToString());
            }
            return -1;
        }

        static int ClampPct(int value)
        {
            if (value <= 0)
            {
                return 0;
            }
            if (value > 100)
            {
                return 100;
            }
            return value;
        }

        static int ParsePercent(string value)
        {
            var text = (value ?? "").Trim().TrimEnd('%').Trim();
            double number;
            if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number))
            {
                return (int)number;
            }
            return -1;
        }

        static string HttpUrl(string value)
        {
            var text = Unescape(value ?? "");
            var start = text.IndexOf("https://", System.StringComparison.OrdinalIgnoreCase);
            var http = text.IndexOf("http://", System.StringComparison.OrdinalIgnoreCase);
            if (start < 0 || (http >= 0 && http < start))
            {
                start = http;
            }
            if (start < 0)
            {
                return "";
            }
            var end = text.IndexOfAny(new[] { '"', '\'', ')', ' ', '<', '>' }, start);
            var url = end > start ? text.Substring(start, end - start) : text.Substring(start);
            return url.Trim();
        }

        static string Keys(Dictionary<string, object> style)
        {
            if (style == null || style.Count == 0)
            {
                return "";
            }
            var names = new List<string>();
            foreach (var pair in style)
            {
                names.Add(pair.Key);
            }
            return string.Join(",", names.ToArray());
        }

        static string CampaignBackgroundColor(Dictionary<string, object> style, string fallback)
        {
            var color = ToCssColor(Text(style, "bg_color"), "");
            return color.Length > 0 ? color : fallback;
        }

        static string CampaignBackground(Dictionary<string, object> style)
        {
            return CampaignBackground(style, "#1B1B1B");
        }

        static string CampaignBackground(Dictionary<string, object> style, string fallback)
        {
            var image = BackgroundUrl(style);
            var color = CampaignBackgroundColor(style, fallback);
            var gradient = ToCssColor(Text(style, "bg_color_gradient"), "");
            var underlay = color;
            if (gradient.Length > 0)
            {
                var direction = Text(style, "bg_color_gradient_dir").ToLowerInvariant();
                var angle = "180deg";
                if (direction.Contains("right") || direction.Contains("horizontal") || direction == "90" || direction == "90deg")
                {
                    angle = "90deg";
                }
                else if (direction.Contains("left"))
                {
                    angle = "270deg";
                }
                else if (direction.Contains("top") || direction.Contains("up"))
                {
                    angle = "0deg";
                }
                else if (direction.Contains("deg"))
                {
                    angle = direction.Replace(" ", "");
                }
                underlay = "linear-gradient(" + angle + "," + color + "," + gradient + ")";
            }
            if (image.Length > 0)
            {
                var safe = image.Replace("\\", "/").Replace("\"", "").Replace("'", "").Replace("(", "%28").Replace(")", "%29");
                return "url(\"" + safe + "\") center / cover no-repeat, " + underlay;
            }
            return underlay;
        }

        static string WithCampaignBackground(string html, Dictionary<string, object> style, string kind)
        {
            if (string.IsNullOrEmpty(html) || style == null)
            {
                return html ?? "";
            }
            var image = BackgroundUrl(style);
            var hasColor = Text(style, "bg_color").Length > 0 || Text(style, "bg_color_gradient").Length > 0;
            if (image.Length == 0 && !hasColor)
            {
                return html;
            }
            var fallback = kind == "tooltip" || kind == "floater" ? "#FFFFFF" : kind == "banner" ? "#111111" : "#1B1B1B";
            var color = CampaignBackgroundColor(style, fallback);
            var gradient = ToCssColor(Text(style, "bg_color_gradient"), "");
            var safeImage = image.Length == 0
                ? ""
                : image.Replace("\\", "/").Replace("\"", "").Replace("'", "").Replace("(", "%28").Replace(")", "%29");
            string selectors;
            if (kind == "banner")
            {
                // Keep html/body transparent; only the banner surface gets the campaign fill.
                selectors = ".banner-wrapper,.banner-text";
            }
            else if (kind == "tooltip")
            {
                // Card only — keep page transparent so the bottom arrow stays visible.
                selectors = ".mehery-tip,.tooltip-wrapper,.tip-card,.tip-wrapper,.pop-up-dimensions,.preview-wrapper";
            }
            else if (kind == "floater")
            {
                // Floater media fills the 140×220 rounded card; keep chrome transparent.
                selectors = ".preview-wrapper,.pop-up-dimensions,.sheet,.floater-wrapper";
            }
            else if (kind == "inline")
            {
                // Strip only — never paint html/body (keeps phone chrome transparent).
                selectors = ".preview-wrapper,.pop-up-dimensions,.banner-wrapper,.inline-wrapper,.sheet,.inline-card";
            }
            else if (kind == "pip")
            {
                selectors = "html,body";
            }
            else
            {
                // roadblock + bottomsheet + anything else: paint every common surface.
                selectors = "html,body,.sheet,.pop-up-dimensions,.preview-wrapper,.roadblock-wrapper,.bottomsheet-wrapper,.bottom-sheet,.bottomsheet";
            }
            var css = new StringBuilder();
            css.Append("<style id=\"mehery-campaign-bg\">");
            if (kind == "inline" || kind == "banner" || kind == "floater" || kind == "tooltip")
            {
                css.Append("html,body{width:100% !important;height:100% !important;margin:0 !important;padding:0 !important;");
                css.Append("background:transparent !important;background-color:transparent !important;background-image:none !important;}");
            }
            else
            {
                css.Append("html,body{width:100% !important;min-height:100% !important;height:100% !important;margin:0 !important;padding:0 !important;}");
            }
            if (kind == "floater")
            {
                // Fit media to the native 140×220 rounded rectangle.
                css.Append("html,body{overflow:hidden !important;border-radius:16px !important;}");
                css.Append("img,video,.hero-video{position:absolute !important;left:0 !important;top:0 !important;right:0 !important;bottom:0 !important;");
                css.Append("width:100% !important;height:100% !important;max-width:none !important;max-height:none !important;");
                css.Append("object-fit:cover !important;object-position:center center !important;margin:0 !important;padding:0 !important;");
                css.Append("display:block !important;background:transparent !important;border-radius:16px !important;}");
                css.Append("#mehery-campaign-bg-layer{display:none !important;}");
            }
            css.Append(selectors).Append("{");
            // With a remote image, skip solid color until the image is ready (avoids 1s color flash).
            if (safeImage.Length == 0)
            {
                css.Append("background-color:").Append(color).Append(" !important;");
            }
            else
            {
                css.Append("background-color:transparent !important;");
            }
            if (safeImage.Length > 0)
            {
                css.Append("background-image:url(\"").Append(safeImage).Append("\") !important;");
                css.Append("background-size:cover !important;");
                css.Append("background-position:center center !important;");
                css.Append("background-repeat:no-repeat !important;");
                css.Append("background-attachment:scroll !important;");
            }
            else if (gradient.Length > 0)
            {
                css.Append("background-image:").Append(CampaignBackground(style, fallback)).Append(" !important;");
            }
            else
            {
                css.Append("background-image:none !important;");
            }
            css.Append("}");
            if (safeImage.Length > 0)
            {
                css.Append(".mehery-bg-ready ").Append(selectors).Append("{background-color:").Append(color).Append(" !important;}");
            }
            // Full-bleed layer for fullscreen kinds only (not banner / inline / floater).
            if (safeImage.Length > 0 && kind != "banner" && kind != "inline" && kind != "floater")
            {
                css.Append("#mehery-campaign-bg-layer{position:fixed !important;left:0 !important;top:0 !important;right:0 !important;bottom:0 !important;");
                css.Append("width:100% !important;height:100% !important;z-index:0 !important;pointer-events:none !important;");
                css.Append("background-color:transparent !important;");
                css.Append("background-image:url(\"").Append(safeImage).Append("\") !important;");
                css.Append("background-size:cover !important;background-position:center center !important;background-repeat:no-repeat !important;}");
                css.Append(".mehery-bg-ready #mehery-campaign-bg-layer{background-color:").Append(color).Append(" !important;}");
                css.Append("body>*:not(#mehery-campaign-bg-layer){position:relative !important;z-index:1 !important;}");
            }
            css.Append("</style>");
            var page = InjectHead(html, css.ToString());
            if (safeImage.Length > 0 && kind != "banner" && kind != "inline" && kind != "floater")
            {
                var layer = "<div id=\"mehery-campaign-bg-layer\" aria-hidden=\"true\"></div>";
                page = InjectAfterBody(page, layer);
            }
            UnityEngine.Debug.Log("[MeheryPush] campaign-bg kind=" + kind
                + " image=" + (safeImage.Length > 0 ? "yes" : "no")
                + " color=" + color);
            return page;
        }

        static string InjectAfterBody(string html, string chunk)
        {
            if (string.IsNullOrEmpty(chunk))
            {
                return html ?? "";
            }
            var page = html ?? "";
            var bodyAt = page.IndexOf("<body", System.StringComparison.OrdinalIgnoreCase);
            if (bodyAt >= 0)
            {
                var end = page.IndexOf('>', bodyAt);
                if (end >= 0)
                {
                    return page.Insert(end + 1, chunk);
                }
            }
            return chunk + page;
        }

        static string InjectHead(string html, string headChunk)
        {
            if (string.IsNullOrEmpty(headChunk))
            {
                return html ?? "";
            }
            var page = html ?? "";
            var headAt = page.IndexOf("<head", System.StringComparison.OrdinalIgnoreCase);
            if (headAt >= 0)
            {
                var end = page.IndexOf('>', headAt);
                if (end >= 0)
                {
                    return page.Insert(end + 1, headChunk);
                }
            }
            var htmlAt = page.IndexOf("<html", System.StringComparison.OrdinalIgnoreCase);
            if (htmlAt >= 0)
            {
                var end = page.IndexOf('>', htmlAt);
                if (end >= 0)
                {
                    return page.Insert(end + 1, "<head>" + headChunk + "</head>");
                }
            }
            return "<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
                + headChunk + "</head><body>" + page + "</body></html>";
        }

        static string RoadblockHtml(Dictionary<string, object> style)
        {
            var line1 = Text(style, "richline_1");
            if (line1.Length == 0)
            {
                line1 = Encode(Text(style, "line_1"));
            }
            var line2 = Text(style, "line_2");
            var line3 = Text(style, "line_3");
            var message = Text(style, "message");
            if (line1.Length == 0 && message.Length > 0 && message != line2)
            {
                line1 = message.IndexOf('<') >= 0 ? message : Encode(message);
            }
            var background = CampaignBackground(style);
            var titleColor = Text(style, "line1_font_color");
            if (titleColor.Length == 0)
            {
                titleColor = "#FFFFFF";
            }
            var bodyColor = Text(style, "line2_font_color");
            if (bodyColor.Length == 0)
            {
                bodyColor = "#FFFFFF";
            }
            var line1Size = FontPx(style, "line1_font_size", 22);
            var line2Size = FontPx(style, "line2_font_size", 16);
            var line3Size = FontPx(style, "line3_font_size", 16);
            var line3Color = Text(style, "line3_font_color");
            if (line3Color.Length == 0)
            {
                line3Color = bodyColor;
            }
            var buttonSize = FontPx(style, "button1_font_size", 16);
            var button2Size = FontPx(style, "button2_font_size", 16);
            var cross = Text(style, "cross_color");
            if (cross.Length == 0)
            {
                cross = "#FFFFFF";
            }
            var crossBg = Text(style, "cross_bg_color");
            if (crossBg.Length == 0)
            {
                crossBg = "rgba(0,0,0,.55)";
            }
            var crossBorder = Text(style, "cross_border_color");
            var body = new StringBuilder();
            body.Append("<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\"><style>");
            body.Append("html,body{margin:0;padding:0;width:100%;height:100%;}");
            body.Append(".sheet{box-sizing:border-box;min-height:100%;display:flex;flex-direction:column;justify-content:center;align-items:center;text-align:center;padding:64px 24px 32px;background:").Append(background).Append(";color:").Append(titleColor).Append(";font-family:-apple-system,sans-serif;}");
            body.Append(".l1{font-size:").Append(line1Size).Append("px;font-weight:700;line-height:1.35;margin:0 0 12px;}");
            var buttonBg = Text(style, "btn_bg_color");
            if (buttonBg.Length == 0)
            {
                buttonBg = "#F15A24";
            }
            var buttonFg = Text(style, "btn_font_color");
            if (buttonFg.Length == 0)
            {
                buttonFg = "#FFFFFF";
            }
            body.Append(".l2{font-size:").Append(line2Size).Append("px;line-height:1.45;color:").Append(bodyColor).Append(";}");
            body.Append(".l3{font-size:").Append(line3Size).Append("px;line-height:1.45;color:").Append(line3Color).Append(";}");
            body.Append(".actions{display:flex;flex-direction:row;justify-content:center;align-items:center;flex-wrap:wrap;gap:12px;margin-top:16px;}");
            body.Append(".cta{display:inline-block;margin:0;-webkit-appearance:none;appearance:none;border:0;border-radius:8px;padding:12px 28px;font-size:").Append(buttonSize).Append("px;font-weight:700;text-decoration:none;background:").Append(ToCssColor(buttonBg, "#F15A24")).Append(";background-color:").Append(ToCssColor(buttonBg, "#F15A24")).Append(";color:").Append(ToCssColor(buttonFg, "#FFFFFF")).Append(";}");
            body.Append(".cta+.cta{font-size:").Append(button2Size).Append("px;}");
            body.Append(".close{position:fixed;top:16px;right:16px;z-index:5;width:28px;height:28px;border-radius:14px;font-size:18px;line-height:26px;padding:0;");
            if (crossBorder.Length > 0)
            {
                body.Append("border:1px solid ").Append(crossBorder).Append(";");
            }
            else
            {
                body.Append("border:0;");
            }
            body.Append("background:").Append(crossBg).Append(";color:").Append(cross).Append(";}");
            body.Append("</style></head><body><button class=\"close mehery-roadblock-x\" type=\"button\">×</button><div class=\"sheet\">");
            if (line1.Length > 0)
            {
                body.Append("<div class=\"l1\">").Append(line1).Append("</div>");
            }
            if (line2.Length > 0)
            {
                body.Append("<div class=\"l2\">").Append(line2.IndexOf('<') >= 0 ? line2 : Encode(line2)).Append("</div>");
            }
            if (line3.Length > 0)
            {
                body.Append("<div class=\"l3\">").Append(line3.IndexOf('<') >= 0 ? line3 : Encode(line3)).Append("</div>");
            }
            body.Append("<div class=\"actions\">");
            AppendRoadblockButtons(body, style);
            body.Append("</div></div></body></html>");
            return body.ToString();
        }

        static string FullBleedHtml(string imageUrl, Dictionary<string, object> style)
        {
            var background = Text(style, "bg_color");
            if (background.Length == 0)
            {
                background = "#000000";
            }
            var safeImage = (imageUrl ?? "").Replace("\"", "").Replace("<", "");
            var safeBackground = CssColor(background, "#000000");
            var buttonBg = Text(style, "btn_bg_color");
            if (buttonBg.Length == 0)
            {
                buttonBg = "#F15A24";
            }
            var buttonFg = Text(style, "btn_font_color");
            if (buttonFg.Length == 0)
            {
                buttonFg = "#FFFFFF";
            }
            var buttonSize = FontPx(style, "button1_font_size", 16);
            var button2Size = FontPx(style, "button2_font_size", 16);
            var body = new StringBuilder();
            body.Append("<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\"><style>");
            body.Append("html,body{margin:0;padding:0;width:100%;height:100%;background:").Append(safeBackground).Append(";}");
            body.Append("img.mehery-full-image{position:fixed;left:0;top:0;width:100%;height:100%;object-fit:contain;object-position:center center;}");
            body.Append(".actions{position:fixed;left:0;right:0;bottom:28px;z-index:3;display:flex;flex-direction:row;justify-content:center;align-items:center;flex-wrap:wrap;gap:12px;}");
            body.Append(".cta{display:inline-block;margin:0;-webkit-appearance:none;appearance:none;border:0;border-radius:8px;padding:12px 28px;font-size:").Append(buttonSize).Append("px;font-weight:700;text-decoration:none;background:").Append(ToCssColor(buttonBg, "#F15A24")).Append(";background-color:").Append(ToCssColor(buttonBg, "#F15A24")).Append(";color:").Append(ToCssColor(buttonFg, "#FFFFFF")).Append(";}");
            body.Append(".cta+.cta{font-size:").Append(button2Size).Append("px;}");
            body.Append(CloseRule(style));
            body.Append("</style></head><body><img class=\"mehery-full-image\" src=\"").Append(safeImage).Append("\">");
            body.Append("<button class=\"close mehery-roadblock-x\" type=\"button\">×</button><div class=\"actions\">");
            AppendRoadblockButtons(body, style);
            body.Append("</div></body></html>");
            return body.ToString();
        }

        /// <summary>
        /// Roadblock layout for image and video creatives:
        /// background image (or bg color when no image) stays full-screen;
        /// foreground video is centered with top/left/right insets so it clears the close control;
        /// close X stays fixed top-right.
        /// </summary>
        static string WithRoadblockLayout(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return html ?? "";
            }
            if (html.IndexOf("mehery-roadblock-layout", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return html;
            }
            var videoCount = CountHtmlVideos(html);
            var hasVideo = videoCount > 0;
            var isCarousel = videoCount > 1;
            var css = new StringBuilder();
            css.Append("<style id=\"mehery-roadblock-layout\">");
            // All roadblock types: fullscreen bg stays edge-to-edge; content starts below the close chip.
            // Keep template in normal flow (title → media → dots → CTA). Do not cover admin text.
            css.Append("html,body{width:100% !important;height:100% !important;min-height:100% !important;margin:0 !important;");
            css.Append("padding:0 !important;overflow:auto !important;box-sizing:border-box !important;}");
            css.Append("#mehery-campaign-bg-layer{position:fixed !important;inset:0 !important;width:100% !important;height:100% !important;");
            css.Append("z-index:0 !important;pointer-events:none !important;background-size:cover !important;");
            css.Append("background-position:center center !important;background-repeat:no-repeat !important;}");
            css.Append(".mehery-roadblock-x,.close.mehery-roadblock-x{display:block !important;position:fixed !important;");
            css.Append("top:max(2px,calc(env(safe-area-inset-top) + 2px)) !important;right:12px !important;");
            css.Append("left:auto !important;bottom:auto !important;z-index:2147483647 !important;");
            css.Append("width:24px !important;height:24px !important;border-radius:12px !important;");
            css.Append("box-sizing:border-box !important;margin:0 !important;padding:0 !important;}");
            css.Append("img.mehery-full-image{top:0 !important;left:0 !important;width:100% !important;height:100% !important;");
            css.Append("object-fit:contain !important;object-position:center center !important;padding:0 !important;}");
            css.Append("img:not(.mehery-full-image){object-fit:contain !important;max-height:100% !important;width:100% !important;height:auto !important;}");
            // Admin copy / CTA must stay visible above media layers.
            css.Append(".sheet,.preview-wrapper,.pop-up-dimensions,.roadblock-wrapper,.l1,.l2,.l3,.title,.lines,");
            css.Append("h1,h2,p,a,button.cta,a.cta,.cta,.actions{position:relative !important;z-index:3 !important;");
            css.Append("visibility:visible !important;opacity:1 !important;}");
            css.Append(".sheet,.preview-wrapper,.pop-up-dimensions,.roadblock-wrapper,.banner-wrapper,");
            css.Append("body>:not(#mehery-campaign-bg-layer):not(.mehery-roadblock-x):not(#mehery-video-carousel):not(style):not(script){");
            css.Append("padding-top:calc(env(safe-area-inset-top, 0px) + 36px) !important;box-sizing:border-box !important;}");
            if (hasVideo)
            {
                // Edge-to-edge video: strip sheet side padding; keep copy/CTA inset.
                css.Append(".sheet,.preview-wrapper,.pop-up-dimensions,.roadblock-wrapper{padding-left:0 !important;padding-right:0 !important;}");
                css.Append(".l1,.l2,.l3,.title,.lines,.actions,a.cta,button.cta,.cta,h1,h2,p{padding-left:16px !important;padding-right:16px !important;}");
                css.Append("video,.hero-video{position:relative !important;left:0 !important;right:0 !important;");
                css.Append("top:auto !important;bottom:auto !important;width:100% !important;max-width:100% !important;");
                css.Append("max-height:58vh !important;height:auto !important;margin:8px 0 !important;padding:0 !important;");
                css.Append("object-fit:contain !important;object-position:center center !important;");
                css.Append("display:block !important;box-sizing:border-box !important;z-index:2 !important;background:transparent !important;}");
            }
            if (isCarousel)
            {
                css.Append("video.hero-video~video,video.hero-video~ .hero-video,video~video.hero-video,");
                css.Append("#mehery-video-carousel video:not(:first-of-type){display:none !important;}");
                css.Append("#mehery-video-carousel{position:relative !important;width:100% !important;max-width:100% !important;");
                css.Append("margin:0 !important;padding:0 !important;display:flex !important;flex-direction:column !important;");
                css.Append("align-items:stretch !important;justify-content:flex-start !important;z-index:2 !important;");
                css.Append("touch-action:pan-y !important;box-sizing:border-box !important;}");
                css.Append("#mehery-carousel-dots{display:flex !important;visibility:visible !important;opacity:1 !important;");
                css.Append("gap:8px !important;justify-content:center !important;align-items:center !important;");
                css.Append("margin:10px auto 4px !important;z-index:5 !important;flex:0 0 auto !important;");
                css.Append("min-height:12px !important;position:relative !important;}");
                css.Append("#mehery-carousel-dots span{width:8px !important;height:8px !important;border-radius:50% !important;");
                css.Append("display:inline-block !important;background:rgba(0,0,0,.28) !important;}");
                css.Append("#mehery-carousel-dots span.active{background:#222 !important;}");
                css.Append(".carousel-dots,.swiper-pagination,.slider-dots,.slick-dots,.dots{display:none !important;}");
            }
            css.Append("</style>");
            var styleBlock = css.ToString();
            var withStyle = html;
            var headClose = withStyle.IndexOf("</head>", System.StringComparison.OrdinalIgnoreCase);
            if (headClose >= 0)
            {
                withStyle = withStyle.Insert(headClose, styleBlock);
            }
            else
            {
                var bodyAt = withStyle.IndexOf("<body", System.StringComparison.OrdinalIgnoreCase);
                if (bodyAt >= 0)
                {
                    var end = withStyle.IndexOf('>', bodyAt);
                    if (end >= 0)
                    {
                        withStyle = withStyle.Insert(end + 1, styleBlock);
                    }
                    else
                    {
                        withStyle = styleBlock + withStyle;
                    }
                }
                else
                {
                    withStyle = styleBlock + withStyle;
                }
            }
            if (!isCarousel)
            {
                return withStyle;
            }
            // Carousel script after videos exist in the DOM.
            var carouselScript = "<script id=\"mehery-roadblock-video-carousel\">" + RoadblockVideoCarouselScript() + "</script>";
            var bodyClose = withStyle.LastIndexOf("</body>", System.StringComparison.OrdinalIgnoreCase);
            if (bodyClose >= 0)
            {
                return withStyle.Insert(bodyClose, carouselScript);
            }
            return withStyle + carouselScript;
        }

        static int CountHtmlVideos(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return 0;
            }
            var count = 0;
            var index = 0;
            while (true)
            {
                var at = html.IndexOf("<video", index, System.StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                {
                    break;
                }
                count++;
                index = at + 6;
            }
            return count;
        }

        /// <summary>
        /// Roadblock-only: multi-video carousel with dots under the player and auto-advance on end.
        /// </summary>
        static string RoadblockVideoCarouselScript()
        {
            // 4s auto-advance, swipe, and one owned dots row that tracks the active slide.
            return "(function(){function boot(){try{"
                + "if(window.__meheryVidCarouselV4)return;window.__meheryVidCarouselV4=1;"
                + "var videos=Array.prototype.slice.call(document.querySelectorAll('video,.hero-video'));"
                + "if(videos.length<2)return;"
                + "var wrap=document.getElementById('mehery-video-carousel');"
                + "if(!wrap){wrap=document.createElement('div');wrap.id='mehery-video-carousel';"
                + "wrap.style.cssText='position:relative;width:100%;max-width:100%;margin:0;padding:0;display:flex;flex-direction:column;align-items:stretch;touch-action:pan-y;box-sizing:border-box;';"
                + "var host=videos[0].parentNode;if(host){host.insertBefore(wrap,videos[0]);}else{document.body.appendChild(wrap);}"
                + "for(var i=0;i<videos.length;i++){wrap.appendChild(videos[i]);}}"
                + "var hideDots=document.querySelectorAll('.carousel-dots,.swiper-pagination,.slider-dots,.slick-dots,.dots');"
                + "for(var h=0;h<hideDots.length;h++){if(hideDots[h].id!=='mehery-carousel-dots'){hideDots[h].style.setProperty('display','none','important');}}"
                + "var dots=document.getElementById('mehery-carousel-dots');"
                + "if(!dots){dots=document.createElement('div');dots.id='mehery-carousel-dots';wrap.appendChild(dots);}"
                + "else if(dots.parentNode!==wrap){wrap.appendChild(dots);}"
                + "dots.style.cssText='display:flex !important;gap:8px;justify-content:center;align-items:center;margin:10px auto 4px;z-index:5;min-height:12px;position:relative;visibility:visible;opacity:1;';"
                + "var idx=0,busy=false,watchdog=null,startX=0;"
                + "function clearWatch(){if(watchdog){clearTimeout(watchdog);watchdog=null;}}"
                + "function goTo(n){if(busy)return;busy=true;clearWatch();idx=((n%videos.length)+videos.length)%videos.length;paint();setTimeout(function(){busy=false;},350);}"
                + "function goNext(){goTo(idx+1);}function goPrev(){goTo(idx-1);}"
                + "function armWatch(){clearWatch();watchdog=setTimeout(function(){goNext();},4000);}"
                + "function syncDots(){dots.innerHTML='';for(var d=0;d<videos.length;d++){var s=document.createElement('span');"
                + "s.className=(d===idx)?'active':'';"
                + "s.style.cssText='width:8px;height:8px;border-radius:50%;display:inline-block;background:'+(d===idx?'#222':'rgba(0,0,0,.28)')+';';"
                + "(function(di){s.onclick=function(ev){if(ev)ev.stopPropagation();goTo(di);};})(d);dots.appendChild(s);}}"
                + "function paint(){"
                + "for(var i=0;i<videos.length;i++){var on=(i===idx);var v=videos[i];"
                + "v.style.setProperty('display',on?'block':'none','important');"
                + "v.style.setProperty('position','relative','important');"
                + "v.style.setProperty('width','100%','important');v.style.setProperty('max-width','100%','important');"
                + "v.style.setProperty('margin','8px 0','important');v.style.setProperty('padding','0','important');"
                + "v.style.setProperty('max-height','58vh','important');"
                + "v.style.setProperty('height','auto','important');v.style.setProperty('object-fit','contain','important');"
                + "v.removeAttribute('loop');v.loop=false;v.muted=true;v.playsInline=true;v.setAttribute('playsinline','');v.controls=false;"
                + "if(on){try{v.currentTime=0;}catch(e){}var p=v.play();if(p&&p.catch)p.catch(function(){});}"
                + "else{try{v.pause();}catch(e){}}}"
                + "syncDots();armWatch();"
                + "}"
                + "wrap.addEventListener('touchstart',function(e){if(!e.changedTouches||!e.changedTouches.length)return;startX=e.changedTouches[0].clientX;},{passive:true});"
                + "wrap.addEventListener('touchend',function(e){if(!e.changedTouches||!e.changedTouches.length)return;"
                + "var dx=e.changedTouches[0].clientX-startX;if(Math.abs(dx)<40)return;if(dx<0)goNext();else goPrev();},{passive:true});"
                + "paint();"
                + "}catch(e){}}"
                + "if(document.readyState==='loading'){document.addEventListener('DOMContentLoaded',boot);}else{boot();}"
                + "})();";
        }

        static string WithRoadblockClose(string html, Dictionary<string, object> style)
        {
            var extra = "<style id=\"mehery-roadblock-close\">" + CloseRule(style) + "</style><button class=\"close mehery-roadblock-x\" type=\"button\">×</button>";
            var bodyAt = html.IndexOf("<body", System.StringComparison.OrdinalIgnoreCase);
            if (bodyAt >= 0)
            {
                var end = html.IndexOf('>', bodyAt);
                if (end >= 0)
                {
                    return html.Insert(end + 1, extra);
                }
            }
            return extra + html;
        }

        static string CloseRule(Dictionary<string, object> style)
        {
            var cross = CssColor(Text(style, "cross_color"), "#FFFFFF");
            var crossBg = CssColor(Text(style, "cross_bg_color"), "rgba(0,0,0,.55)");
            var crossBorder = Text(style, "cross_border_color");
            var rule = new StringBuilder();
            rule.Append(".close,.close-btn,.btn-close,.banner-close,.cross,[data-close],[data-dismiss]{display:none !important;}");
            rule.Append(".mehery-roadblock-x{display:block !important;position:fixed !important;");
            rule.Append("top:max(2px,calc(env(safe-area-inset-top) + 2px)) !important;right:12px !important;left:auto !important;bottom:auto !important;");
            rule.Append("z-index:10000 !important;width:24px !important;height:24px !important;border-radius:12px !important;");
            rule.Append("font-size:12px !important;line-height:22px !important;padding:0 !important;margin:0 !important;box-sizing:border-box !important;");
            rule.Append("background:").Append(crossBg).Append(" !important;color:").Append(cross).Append(" !important;");
            if (crossBorder.Length > 0)
            {
                rule.Append("border:1px solid ").Append(CssColor(crossBorder, "transparent")).Append(" !important;");
            }
            else
            {
                rule.Append("border:0 !important;");
            }
            rule.Append("}");
            return rule.ToString();
        }

        static string CssColor(string value, string fallback)
        {
            if (value == null || value.Length == 0 || value.Length > 40)
            {
                return fallback;
            }
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                var ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '#' || c == ',' || c == '.' || c == '%' || c == '(' || c == ')' || c == ' ';
                if (!ok)
                {
                    return fallback;
                }
            }
            return value;
        }

        static string AlignFrom(Dictionary<string, object> style, string kind = "")
        {
            var vertical = style == null ? "" : Text(style, "vertical_align");
            var horizontal = style == null ? "" : Text(style, "horizontal_align");
            // Tooltip defaults to screen center; other kinds keep bottom-right.
            var verticalPart = kind == "tooltip" ? "center" : "bottom";
            if (vertical == "flex-start") verticalPart = "top";
            else if (vertical == "center") verticalPart = "center";
            else if (vertical == "flex-end") verticalPart = "bottom";
            var horizontalPart = kind == "tooltip" ? "center" : "right";
            if (horizontal == "flex-start") horizontalPart = "left";
            else if (horizontal == "center") horizontalPart = "center";
            else if (horizontal == "flex-end") horizontalPart = "right";
            return verticalPart + "-" + horizontalPart;
        }

        static string CompareOf(Dictionary<string, object> item)
        {
            var ev = Child(item, "event");
            var data = ev == null ? null : Child(ev, "event_data");
            return data == null ? "" : Text(data, "compare");
        }

        static string ButtonOverrideCss(Dictionary<string, object> style)
        {
            var bg = ToCssColor(Text(style, "btn_bg_color"), "");
            var fg = ToCssColor(Text(style, "btn_font_color"), "");
            var size = Text(style, "button1_font_size");
            if (bg.Length == 0 && fg.Length == 0 && size.Length == 0)
            {
                return "";
            }
            var rule = new StringBuilder();
            rule.Append("button:not(.mehery-roadblock-x),.cta,.cta-btn,a.btn,.btn{-webkit-appearance:none !important;appearance:none !important;");
            if (bg.Length > 0)
            {
                rule.Append("background:").Append(bg).Append(" !important;background-color:").Append(bg).Append(" !important;");
            }
            if (fg.Length > 0)
            {
                rule.Append("color:").Append(fg).Append(" !important;");
            }
            if (size.Length > 0)
            {
                rule.Append("font-size:").Append(FontPx(style, "button1_font_size", 16)).Append("px !important;");
            }
            rule.Append("}");
            return rule.ToString();
        }

        static string ToCssColor(string value, string fallback)
        {
            if (value == null)
            {
                return fallback;
            }
            var text = value.Trim();
            if (text.Length == 0)
            {
                return fallback;
            }
            if (text.StartsWith("rgb", System.StringComparison.OrdinalIgnoreCase) && CssColor(text, "") == text)
            {
                return text;
            }
            var hex = text;
            if (hex.StartsWith("0x", System.StringComparison.OrdinalIgnoreCase))
            {
                hex = hex.Substring(2);
            }
            else if (hex.StartsWith("#"))
            {
                hex = hex.Substring(1);
            }
            if (IsHex(hex) && (hex.Length == 3 || hex.Length == 6))
            {
                return "#" + hex;
            }
            if (IsHex(hex) && hex.Length == 8)
            {
                return "#" + hex.Substring(2, 6);
            }
            if (CssColor(text, "") == text)
            {
                return text;
            }
            return fallback;
        }

        static bool IsHex(string value)
        {
            if (value == null || value.Length == 0)
            {
                return false;
            }
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                var ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok)
                {
                    return false;
                }
            }
            return true;
        }

        static string BannerHtml(Dictionary<string, object> style)
        {
            var line1 = Text(style, "richline_1");
            if (line1.Length == 0)
            {
                line1 = Encode(Text(style, "line_1"));
            }
            var line2 = Text(style, "line_2");
            var logo = HttpUrl(Text(style, "logo_url"));
            if (logo.Length == 0)
            {
                logo = ImageUrl(style, "");
            }
            var titleColor = ToCssColor(Text(style, "line1_font_color"), "#FFFFFF");
            var bodyColor = ToCssColor(Text(style, "line2_font_color"), "#FFFFFF");
            var titleSize = FontPx(style, "line1_font_size", 16);
            var bodySize = FontPx(style, "line2_font_size", 13);
            var body = new StringBuilder();
            body.Append("<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\"><style>");
            body.Append("html,body{margin:0;padding:0;width:100%;height:100%;background:transparent;}");
            body.Append(".banner-wrapper{box-sizing:border-box;width:100%;height:100%;display:flex;flex-direction:row;align-items:center;padding:8px 40px 8px 16px;background:").Append(CampaignBackground(style, "#111111")).Append(";font-family:-apple-system,sans-serif;}");
            body.Append(".banner-image{flex:0 0 auto;height:72px;width:auto;max-width:96px;object-fit:contain;margin-right:12px;}");
            body.Append(".banner-text{display:flex;flex-direction:column;justify-content:center;min-width:0;}");
            body.Append(".l1{font-size:").Append(titleSize).Append("px;font-weight:700;line-height:1.2;color:").Append(titleColor).Append(";}");
            body.Append(".l2{font-size:").Append(bodySize).Append("px;line-height:1.2;color:").Append(bodyColor).Append(";margin-top:2px;}");
            body.Append("</style></head><body><div class=\"banner-wrapper\">");
            if (logo.Length > 0)
            {
                body.Append("<img class=\"banner-image\" src=\"").Append(logo.Replace("\"", "")).Append("\">");
            }
            body.Append("<div class=\"banner-text\">");
            if (line1.Length > 0)
            {
                body.Append("<div class=\"l1\">").Append(line1).Append("</div>");
            }
            if (line2.Length > 0)
            {
                body.Append("<div class=\"l2\">").Append(line2.IndexOf('<') >= 0 ? line2 : Encode(line2)).Append("</div>");
            }
            body.Append("</div></div></body></html>");
            return body.ToString();
        }

        static string LayoutHtml(string kind, Dictionary<string, object> style)
        {
            if (style == null)
            {
                return "";
            }
            var title = Text(style, "richline_1");
            if (title.Length == 0)
            {
                title = Encode(Text(style, "line_1"));
            }
            var message = Text(style, "message");
            if (message == Text(style, "line_1") || message == Text(style, "line_2"))
            {
                message = "";
            }
            var line2 = Text(style, "line_2");
            var line3 = Text(style, "line_3");
            var image = kind == "pip" ? PipImageUrl(style) : HttpUrl(Text(style, "image_url"));
            if (image.Length == 0 && kind != "bottomsheet")
            {
                image = ImageUrl(style, Text(style, "html"));
            }
            if (image.Length == 0 && BackgroundUrl(style).Length == 0)
            {
                image = ImageUrl(style, Text(style, "html"));
            }
            var buttonUrl = "";
            var button = ButtonLabel(style, out buttonUrl);
            if (buttonUrl.Length == 0)
            {
                buttonUrl = Text(style, "button1_url");
            }
            var video = HttpUrl(Text(style, "video_url"));
            if (kind == "pip")
            {
                return PipHtml(image, video, title, line2);
            }
            if (title.Length == 0 && message.Length == 0 && line2.Length == 0 && image.Length == 0 && button.Length == 0 && video.Length == 0 && BackgroundUrl(style).Length == 0)
            {
                return "";
            }
            var colorFallback = kind == "banner" ? "#111111" : "#000000";
            var colorOnly = CampaignBackgroundColor(style, colorFallback);
            var background = CampaignBackground(style, colorFallback);
            var titleColor = ReadableColor(colorOnly, Text(style, "line1_font_color"));
            var bodyColor = ReadableColor(colorOnly, Text(style, "line2_font_color"));
            var buttonBg = Text(style, "btn_bg_color");
            if (buttonBg.Length == 0)
            {
                buttonBg = "#F15A24";
            }
            var buttonFg = Text(style, "btn_font_color");
            if (buttonFg.Length == 0)
            {
                buttonFg = "#FFFFFF";
            }
            var cross = CssColor(Text(style, "cross_color"), "#FFFFFF");
            if (cross == "#FFFFFF" && Text(style, "close_button_icon_color").Length > 0)
            {
                cross = CssColor(Text(style, "close_button_icon_color"), "#FFFFFF");
            }
            var crossBg = CssColor(Text(style, "cross_bg_color"), "rgba(0,0,0,.55)");
            if (Text(style, "cross_bg_color").Length == 0 && Text(style, "close_button_background_color").Length > 0)
            {
                crossBg = CssColor(Text(style, "close_button_background_color"), "rgba(0,0,0,.55)");
            }
            var sheet = kind == "bottomsheet";
            var body = new StringBuilder();
            body.Append("<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\"><style>");
            body.Append("html,body{margin:0;padding:0;width:100%;height:100%;background:transparent;font-family:-apple-system,sans-serif;}");
            body.Append(".sheet{box-sizing:border-box;height:100%;display:flex;flex-direction:column;background:").Append(background).Append(";color:").Append(titleColor).Append(";overflow:hidden;");
            if (sheet)
            {
                body.Append("border-radius:18px 18px 0 0;");
            }
            body.Append("}");
            body.Append(".head{flex:0 0 auto;display:flex;align-items:flex-start;gap:8px;padding:16px 12px 8px 16px;}");
            body.Append(".title{flex:1;margin:0;font-size:16px;line-height:1.35;font-weight:700;}");
            body.Append(".body{flex:1 1 auto;overflow:auto;padding:0 16px 8px;font-size:13px;line-height:1.45;color:").Append(bodyColor).Append(";-webkit-overflow-scrolling:touch;}");
            body.Append(".body *{position:static !important;max-width:100%;}");
            body.Append(".body img,.hero{width:100% !important;height:auto !important;max-height:none !important;object-fit:contain !important;display:block;}");
            body.Append(".body video,.hero-video{width:100% !important;height:auto !important;max-height:70% !important;display:block;background:#000;}");
            body.Append(".lines{flex:0 0 auto;text-align:center;padding:4px 16px 0;font-size:14px;}");
            body.Append(".cta{flex:0 0 auto;display:block;margin:12px 16px 16px;border:0;border-radius:8px;padding:12px;font-size:15px;font-weight:700;text-align:center;text-decoration:none;background:").Append(buttonBg).Append(";color:").Append(buttonFg).Append(";}");
            body.Append(".x{flex:0 0 auto;width:28px;height:28px;border-radius:14px;border:0;background:").Append(crossBg).Append(";color:").Append(cross).Append(";font-size:18px;line-height:28px;}");
            body.Append("</style></head><body><div class=\"sheet\">");
            body.Append("<div class=\"head\">");
            if (title.Length > 0)
            {
                body.Append("<h1 class=\"title\">").Append(title).Append("</h1>");
            }
            else
            {
                body.Append("<div class=\"title\"></div>");
            }
            body.Append("<button class=\"close x\" type=\"button\">×</button></div>");
            body.Append("<div class=\"body\">");
            var messageHtml = message.IndexOf('<') >= 0 ? Fragment(message) : Encode(message);
            var messageHasImage = messageHtml.IndexOf("<img", System.StringComparison.OrdinalIgnoreCase) >= 0;
            var messageHasVideo = messageHtml.IndexOf("<video", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (video.Length > 0 && !messageHasVideo)
            {
                body.Append("<video class=\"hero-video\" src=\"").Append(video.Replace("\"", "")).Append("\" autoplay muted playsinline loop controls></video>");
            }
            else if (image.Length > 0 && kind != "banner" && !messageHasImage)
            {
                body.Append("<img class=\"hero\" src=\"").Append(image.Replace("\"", "")).Append("\">");
            }
            if (messageHtml.Length > 0)
            {
                body.Append(messageHtml);
            }
            body.Append("</div>");
            if (line2.Length > 0 || line3.Length > 0)
            {
                body.Append("<div class=\"lines\">");
                if (line2.Length > 0)
                {
                    body.Append("<div>").Append(line2.IndexOf('<') >= 0 ? line2 : Encode(line2)).Append("</div>");
                }
                if (line3.Length > 0)
                {
                    body.Append("<div>").Append(line3.IndexOf('<') >= 0 ? line3 : Encode(line3)).Append("</div>");
                }
                body.Append("</div>");
            }
            if (button.Length > 0)
            {
                if (buttonUrl.StartsWith("http://") || buttonUrl.StartsWith("https://"))
                {
                    body.Append("<a class=\"cta\" href=\"").Append(buttonUrl.Replace("\"", "")).Append("\">").Append(Encode(button)).Append("</a>");
                }
                else
                {
                    body.Append("<button class=\"close cta\" type=\"button\">").Append(Encode(button)).Append("</button>");
                }
            }
            body.Append("</div></body></html>");
            return body.ToString();
        }

        static string PipHtml(string image, string video, string title, string line2)
        {
            var body = new StringBuilder();
            body.Append("<!DOCTYPE html><html><head><meta name=\"viewport\" content=\"width=device-width, initial-scale=1, maximum-scale=1\"><style>");
            body.Append("html,body{margin:0;padding:0;width:100%;height:100%;background:transparent;overflow:hidden;}");
            body.Append("img,video{position:absolute;left:0;top:0;width:100%;height:100%;object-fit:cover;object-position:center center;}");
            body.Append("</style></head><body>");
            if (video.Length > 0)
            {
                body.Append("<video src=\"").Append(video.Replace("\"", "")).Append("\" autoplay muted playsinline loop");
                if (image.Length > 0)
                {
                    body.Append(" poster=\"").Append(image.Replace("\"", "")).Append("\"");
                }
                body.Append("></video>");
            }
            else if (image.Length > 0)
            {
                body.Append("<img src=\"").Append(image.Replace("\"", "")).Append("\">");
            }
            else
            {
                body.Append("<div style=\"color:#fff;font:14px sans-serif;padding:12px;\">").Append(title);
                if (line2.Length > 0)
                {
                    body.Append("<div style=\"margin-top:6px;font-weight:400;\">").Append(Encode(line2)).Append("</div>");
                }
                body.Append("</div>");
            }
            body.Append("</body></html>");
            return body.ToString();
        }

        static string PipImageUrl(Dictionary<string, object> style)
        {
            string[] preferred = { "image_url", "image", "creative_url", "media_url", "thumbnail_url" };
            for (var i = 0; i < preferred.Length; i++)
            {
                var url = HttpUrl(Text(style, preferred[i]));
                if (url.Length > 0)
                {
                    return url;
                }
            }
            return "";
        }

        static string Fragment(string html)
        {
            var text = html ?? "";
            var pictures = new StringBuilder();
            foreach (Match match in Regex.Matches(text, "url\\([\"']?(https?://[^\"')]+)", RegexOptions.IgnoreCase))
            {
                pictures.Append("<img src=\"").Append(match.Groups[1].Value).Append("\">");
            }
            text = Regex.Replace(text, "<script\\b[^>]*>.*?</script>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, "<style\\b[^>]*>.*?</style>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var inner = Regex.Match(text, "<body\\b[^>]*>(.*)</body>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (inner.Success)
            {
                text = inner.Groups[1].Value;
            }
            if (text.IndexOf("<img", System.StringComparison.OrdinalIgnoreCase) < 0)
            {
                text = pictures.ToString() + text;
            }
            return text;
        }

        static string ButtonLabel(Dictionary<string, object> style, out string url)
        {
            url = "";
            if (style == null)
            {
                return "";
            }
            string[] keys = { "btn", "buttons", "button", "cta", "button1", "button_1" };
            for (var i = 0; i < keys.Length; i++)
            {
                object value;
                if (!style.TryGetValue(keys[i], out value) || value == null)
                {
                    continue;
                }
                var label = ButtonText(value, ref url);
                if (label.Length > 0)
                {
                    return label;
                }
            }
            var plain = Text(style, "btn_text");
            if (plain.Length == 0)
            {
                plain = Text(style, "button_text");
            }
            if (plain.Length == 0)
            {
                plain = Text(style, "button1_text");
            }
            return plain;
        }

        static string ButtonText(object value, ref string url)
        {
            var text = value as string;
            if (text != null)
            {
                return text.Trim();
            }
            var list = value as List<object>;
            if (list != null)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    var label = ButtonText(list[i], ref url);
                    if (label.Length > 0)
                    {
                        return label;
                    }
                }
                return "";
            }
            var map = value as Dictionary<string, object>;
            if (map == null)
            {
                return "";
            }
            if (url.Length == 0)
            {
                url = Text(map, "url");
                if (url.Length == 0)
                {
                    url = Text(map, "link");
                }
                if (url.Length == 0)
                {
                    url = Text(map, "href");
                }
            }
            string[] names = { "text", "label", "title", "name", "value", "btn_text" };
            for (var i = 0; i < names.Length; i++)
            {
                var label = Text(map, names[i]);
                if (label.Length > 0 && label.IndexOf("System.Collections") < 0)
                {
                    return label;
                }
            }
            return "";
        }

        static void AppendRoadblockButtons(StringBuilder body, Dictionary<string, object> style)
        {
            if (style == null)
            {
                return;
            }
            object value;
            if (style.TryGetValue("btn", out value) || style.TryGetValue("buttons", out value) || style.TryGetValue("button", out value))
            {
                var index = 0;
                AppendButtonNodes(body, value, style, ref index);
                return;
            }
            var url = "";
            var label = ButtonLabel(style, out url);
            if (label.Length > 0)
            {
                AppendOneButton(body, label, url.Length > 0 ? url : Text(style, "button1_url"), Text(style, "btn_bg_color"), Text(style, "btn_font_color"), FontPx(style, "button1_font_size", 16));
            }
        }

        static void AppendButtonNodes(StringBuilder body, object value, Dictionary<string, object> style, ref int index)
        {
            var list = value as List<object>;
            if (list != null)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    AppendButtonNodes(body, list[i], style, ref index);
                }
                return;
            }
            var url = "";
            var label = ButtonText(value, ref url);
            if (label.Length == 0)
            {
                return;
            }
            var map = value as Dictionary<string, object>;
            var bg = map == null ? "" : FirstText(map, "bg_color", "background_color", "backgroundColor", "btn_bg_color", "button_background_color");
            var fg = map == null ? "" : FirstText(map, "font_color", "text_color", "color", "btn_font_color", "button_font_color");
            var size = map == null ? "" : FirstText(map, "font_size", "btn_font_size", "button_font_size");
            if (bg.Length == 0)
            {
                bg = Text(style, "btn_bg_color");
            }
            if (fg.Length == 0)
            {
                fg = Text(style, "btn_font_color");
            }
            var sizeKey = index == 0 ? "button1_font_size" : "button2_font_size";
            index++;
            if (size.Length == 0)
            {
                size = FontPx(style, sizeKey, 16);
            }
            else
            {
                double number;
                var raw = size.Trim().ToLowerInvariant();
                if (raw.EndsWith("px"))
                {
                    raw = raw.Substring(0, raw.Length - 2).Trim();
                }
                if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number) && number >= 8 && number <= 64)
                {
                    size = ((int)number).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                else
                {
                    size = FontPx(style, sizeKey, 16);
                }
            }
            AppendOneButton(body, label, url, bg, fg, size);
        }

        static string FirstText(Dictionary<string, object> map, params string[] keys)
        {
            for (var i = 0; i < keys.Length; i++)
            {
                var text = Text(map, keys[i]);
                if (text.Length > 0)
                {
                    return text;
                }
            }
            return "";
        }

        static void AppendOneButton(StringBuilder body, string label, string url, string bg, string fg, string size)
        {
            var background = ToCssColor(bg, "#F15A24");
            var foreground = ToCssColor(fg, "#FFFFFF");
            var css = "-webkit-appearance:none;appearance:none;border:0;border-radius:8px;padding:12px 28px;font-weight:700;text-decoration:none;background:"
                + background + ";background-color:" + background + ";color:" + foreground + ";font-size:" + size + "px;";
            if (url != null && (url.StartsWith("http://") || url.StartsWith("https://")))
            {
                body.Append("<a class=\"cta\" style=\"").Append(css).Append("\" href=\"").Append(url.Replace("\"", "")).Append("\">").Append(Encode(label)).Append("</a>");
            }
            else
            {
                body.Append("<button class=\"cta\" type=\"button\" style=\"").Append(css).Append("\">").Append(Encode(label)).Append("</button>");
            }
        }

        static string TooltipHtml(Dictionary<string, object> style)
        {
            if (style == null)
            {
                return "";
            }
            var rich = Text(style, "richline_1");
            var line1 = Text(style, "line_1");
            var line2 = Text(style, "line_2");
            var icon = Text(style, "line1_icon");
            if (rich.Length == 0 && line1.Length == 0 && line2.Length == 0 && icon.Length == 0)
            {
                return "";
            }
            var colorOnly = CampaignBackgroundColor(style, "#FFFFFF");
            var background = CampaignBackground(style, "#FFFFFF");
            var titleColor = ReadableColor(colorOnly, Text(style, "line1_font_color"));
            var bodyColor = ReadableColor(colorOnly, Text(style, "line2_font_color"));
            var titleSize = FontPx(style, "line1_font_size", 15);
            var bodySize = FontPx(style, "line2_font_size", 13);
            var cross = CssColor(FirstText(style, "cross_color", "close_button_icon_color"), "#FFFFFF");
            var crossBg = CssColor(FirstText(style, "cross_bg_color", "close_button_background_color"), "rgba(0,0,0,.55)");
            var title = rich.Length > 0 ? rich : Encode(line1);
            if (icon.Length > 0)
            {
                title = Encode(icon) + (title.Length > 0 ? " " + title : "");
            }
            var inner = new StringBuilder();
            if (title.Length > 0)
            {
                inner.Append("<div style=\"font-size:").Append(titleSize).Append("px;font-weight:700;line-height:1.3\">");
                inner.Append(title).Append("</div>");
            }
            if (line2.Length > 0)
            {
                inner.Append("<div style=\"color:").Append(bodyColor).Append(" !important;font-size:");
                inner.Append(bodySize).Append("px;font-weight:400;line-height:1.35;margin-top:4px\">");
                inner.Append(Encode(line2)).Append("</div>");
            }
            inner.Append("<button class=\"close\" type=\"button\" style=\"position:absolute;top:8px;right:8px;width:22px;height:22px;border:0;border-radius:11px;background:");
            inner.Append(crossBg).Append(";color:").Append(cross).Append(";font-size:14px;line-height:22px;\">×</button>");
            return WrapTooltipChrome(inner.ToString(), background, colorOnly, titleColor);
        }

        // Wraps admin HTML so tooltip always has left padding and a bottom arrow.
        static string WithTooltipChrome(string html, Dictionary<string, object> style)
        {
            var colorOnly = CampaignBackgroundColor(style, "#FFFFFF");
            var background = CampaignBackground(style, "#FFFFFF");
            var titleColor = ReadableColor(colorOnly, Text(style, "line1_font_color"));
            return WrapTooltipChrome(html ?? "", background, colorOnly, titleColor);
        }

        static string WrapTooltipChrome(string innerHtml, string background, string arrowColor, string titleColor)
        {
            var body = new StringBuilder();
            body.Append("<style>");
            body.Append("html,body{margin:0 !important;padding:0 !important;background:transparent !important;}");
            body.Append(".mehery-tip-wrap{display:flex;flex-direction:column;align-items:center;justify-content:center;");
            body.Append("width:100%;height:100%;box-sizing:border-box;padding:8px;}");
            body.Append(".mehery-tip{position:relative;width:100%;box-sizing:border-box;border-radius:12px;");
            body.Append("padding:16px 20px 16px 24px !important;font-family:-apple-system,sans-serif;");
            body.Append("background:").Append(background).Append(";background-size:cover;background-position:center;");
            body.Append("color:").Append(titleColor).Append(";}");
            body.Append(".mehery-tip,.mehery-tip *{box-sizing:border-box;}");
            body.Append(".mehery-tip-arrow{width:0;height:0;margin:0 auto;border-left:10px solid transparent;");
            body.Append("border-right:10px solid transparent;border-top:12px solid ").Append(arrowColor).Append(";}");
            body.Append("</style>");
            body.Append("<div class=\"mehery-tip-wrap\"><div class=\"mehery-tip\">").Append(innerHtml);
            body.Append("</div><div class=\"mehery-tip-arrow\"></div></div>");
            return body.ToString();
        }

        static string ReadableColor(string background, string requested)
        {
            var lightBackground = IsLight(background);
            if (requested == null || requested.Length == 0)
            {
                return lightBackground ? "#111111" : "#FFFFFF";
            }
            if (lightBackground && IsLight(requested))
            {
                return "#111111";
            }
            if (!lightBackground && !IsLight(requested))
            {
                return "#FFFFFF";
            }
            return requested;
        }

        static bool IsLight(string color)
        {
            var hex = (color ?? "").Trim();
            if (hex.StartsWith("#"))
            {
                hex = hex.Substring(1);
            }
            if (hex.Length == 3)
            {
                hex = "" + hex[0] + hex[0] + hex[1] + hex[1] + hex[2] + hex[2];
            }
            if (hex.Length < 6)
            {
                return true;
            }
            int red;
            int green;
            int blue;
            if (!int.TryParse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out red)
                || !int.TryParse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out green)
                || !int.TryParse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out blue))
            {
                return true;
            }
            return (red * 299 + green * 587 + blue * 114) / 1000 >= 170;
        }

        static string FontPx(Dictionary<string, object> style, string key, int fallback)
        {
            double number;
            var raw = Text(style, key).Trim().ToLowerInvariant();
            if (raw.EndsWith("px"))
            {
                raw = raw.Substring(0, raw.Length - 2).Trim();
            }
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number) && number >= 8 && number <= 64)
            {
                return ((int)number).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return fallback.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Encode(string value)
        {
            return (value ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        static string KindFrom(string code)
        {
            var value = (code ?? "").ToLowerInvariant();
            if (value.Contains("tooltip")) return "tooltip";
            if (value.Contains("inline")) return "inline";
            if (value.Contains("bottomsheet") || value.Contains("bottom-sheet") || value.Contains("bottom_sheet")) return "bottomsheet";
            if (value.Contains("pip") || value.Contains("picture")) return "pip";
            if (value.Contains("banner")) return "banner";
            if (value.Contains("floater")) return "floater";
            return "roadblock";
        }

        static string KindTitle(string kind)
        {
            if (kind == "banner") return "Banner";
            if (kind == "bottomsheet") return "Bottom sheet";
            if (kind == "tooltip") return "Tooltip";
            if (kind == "inline") return "Inline";
            if (kind == "pip") return "Video";
            if (kind == "floater") return "Floater";
            return "Roadblock";
        }

        static void FillButtonsFromStyle(MeheryInAppMessage message, Dictionary<string, object> style)
        {
            if (message == null || message.ButtonLabels.Count > 0 || style == null)
            {
                return;
            }
            for (var i = 1; i <= 2 && message.ButtonLabels.Count < 3; i++)
            {
                var label = Text(style, "button" + i + "_text");
                if (label.Length == 0 && i == 1)
                {
                    label = Text(style, "btn_text");
                }
                if (label.Length == 0)
                {
                    continue;
                }
                var url = HttpUrl(Text(style, "button" + i + "_url"));
                if (url.Length == 0 && i == 1)
                {
                    url = HttpUrl(Text(style, "btn_url"));
                }
                message.ButtonLabels.Add(label);
                message.ButtonValues.Add(url);
            }
        }

        static void FillFromHtml(MeheryInAppMessage message, string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return;
            }
            var links = Regex.Matches(html, "<a[^>]*href\\s*=\\s*['\"]([^'\"]+)['\"][^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            for (var i = 0; i < links.Count && message.ButtonLabels.Count < 3; i++)
            {
                var label = Strip(links[i].Groups[2].Value);
                var value = links[i].Groups[1].Value.Trim();
                if (label.Length == 0)
                {
                    label = "Open";
                }
                message.ButtonLabels.Add(label);
                message.ButtonValues.Add(value);
            }
            // CTA may be a <button class="cta"> without href — still capture the visible name.
            if (message.ButtonLabels.Count == 0)
            {
                var buttons = Regex.Matches(html, "<button[^>]*>(.*?)</button>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                for (var i = 0; i < buttons.Count && message.ButtonLabels.Count < 3; i++)
                {
                    var label = Strip(buttons[i].Groups[1].Value);
                    if (label.Length == 0 || label == "×" || label == "x" || label == "X")
                    {
                        continue;
                    }
                    message.ButtonLabels.Add(label);
                    message.ButtonValues.Add("");
                }
            }
            var heading = Regex.Match(html, "<h[1-3][^>]*>(.*?)</h[1-3]>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (heading.Success)
            {
                message.Title = Strip(heading.Groups[1].Value);
            }
            var plain = Strip(html);
            if (message.Title.Length > 0 && plain.StartsWith(message.Title))
            {
                plain = plain.Substring(message.Title.Length).Trim();
            }
            message.Body = plain;
        }

        static string Unescape(string html)
        {
            var text = html ?? "";
            for (var i = 0; i < 2; i++)
            {
                var next = text.Replace("&nbsp;", " ")
                    .Replace("&amp;", "&")
                    .Replace("&quot;", "\"")
                    .Replace("&#39;", "'")
                    .Replace("&lt;", "<")
                    .Replace("&gt;", ">");
                if (next == text)
                {
                    break;
                }
                text = next;
            }
            return text;
        }

        static string Strip(string html)
        {
            var text = Unescape(html);
            text = Regex.Replace(text, "<\\s*br\\s*/?>", "\n", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, "</\\s*p\\s*>", "\n", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, "<[^>]+>", " ");
            text = text.Replace("&nbsp;", " ").Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"");
            text = Regex.Replace(text, "[ \\t]+", " ");
            text = Regex.Replace(text, "\\n\\s+", "\n");
            return text.Trim();
        }

        static Dictionary<string, object> Child(Dictionary<string, object> map, string key)
        {
            object value;
            if (map != null && map.TryGetValue(key, out value))
            {
                return MeheryJson.AsMap(value);
            }
            return null;
        }

        static string Text(Dictionary<string, object> map, string key)
        {
            object value;
            if (map != null && map.TryGetValue(key, out value) && value != null)
            {
                return value.ToString().Trim();
            }
            return "";
        }

        static bool BoolFlag(Dictionary<string, object> map, string key, bool defaultValue)
        {
            if (map == null)
            {
                return defaultValue;
            }
            object value;
            if (!map.TryGetValue(key, out value) || value == null)
            {
                return defaultValue;
            }
            if (value is bool)
            {
                return (bool)value;
            }
            var text = value.ToString().Trim().ToLowerInvariant();
            if (text.Length == 0)
            {
                return defaultValue;
            }
            if (text == "true" || text == "1" || text == "yes")
            {
                return true;
            }
            if (text == "false" || text == "0" || text == "no")
            {
                return false;
            }
            return defaultValue;
        }
    }
}
