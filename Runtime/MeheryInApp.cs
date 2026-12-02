using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Mehery.Push
{
    /// <summary>
    /// One in-app message from the Flutter poll endpoint.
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
        public string CrossColor = "";
        public string CrossBgColor = "";
        public string CrossBorderColor = "";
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
            message.Align = AlignFrom(style);
            var html = style == null ? "" : Text(style, "html");
            message.Html = Unescape(html);
            message.CrossColor = Text(style, "cross_color");
            if (message.CrossColor.Length == 0)
            {
                message.CrossColor = Text(style, "close_button_icon_color");
            }
            message.CrossBgColor = Text(style, "cross_bg_color");
            if (message.CrossBgColor.Length == 0)
            {
                message.CrossBgColor = Text(style, "close_button_background_color");
            }
            message.CrossBorderColor = Text(style, "cross_border_color");
            UnityEngine.Debug.Log("[MeheryPush] in-app code=" + code
                + " kind=" + message.Kind
                + " html=" + (message.Html == null ? 0 : message.Html.Length)
                + " keys=" + Keys(style));
            if (message.Html.Length == 0)
            {
                return null;
            }
            FillFromHtml(message, message.Html);
            if (message.Title.Length == 0)
            {
                message.Title = KindTitle(message.Kind);
            }
            return message;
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

        static string CampaignBackground(Dictionary<string, object> style)
        {
            var color = ToCssColor(Text(style, "bg_color"), "");
            var gradient = ToCssColor(Text(style, "bg_color_gradient"), "");
            if (gradient.Length == 0)
            {
                return color.Length > 0 ? color : "#1B1B1B";
            }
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
            var start = color.Length > 0 ? color : "#1B1B1B";
            return "linear-gradient(" + angle + "," + start + "," + gradient + ")";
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
            body.Append("img.mehery-full-image{position:fixed;left:0;top:0;width:100%;height:100%;object-fit:cover;}");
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
            rule.Append(".mehery-roadblock-x{display:block !important;position:fixed !important;top:16px !important;right:16px !important;left:auto !important;bottom:auto !important;z-index:5 !important;width:28px !important;height:28px !important;border-radius:14px !important;font-size:18px !important;line-height:26px !important;padding:0 !important;margin:0 !important;background:").Append(crossBg).Append(" !important;color:").Append(cross).Append(" !important;");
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

        static string AlignFrom(Dictionary<string, object> style)
        {
            var vertical = style == null ? "" : Text(style, "vertical_align");
            var horizontal = style == null ? "" : Text(style, "horizontal_align");
            var verticalPart = "bottom";
            if (vertical == "flex-start") verticalPart = "top";
            else if (vertical == "center") verticalPart = "center";
            var horizontalPart = "right";
            if (horizontal == "flex-start") horizontalPart = "left";
            else if (horizontal == "center") horizontalPart = "center";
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
            body.Append(".banner-wrapper{box-sizing:border-box;width:100%;height:100%;display:flex;flex-direction:row;align-items:center;padding:8px 40px 8px 16px;background:").Append(CampaignBackground(style)).Append(";font-family:-apple-system,sans-serif;}");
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
            var image = kind == "pip" ? PipImageUrl(style) : BackgroundUrl(style);
            if (image.Length == 0)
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
            if (title.Length == 0 && message.Length == 0 && line2.Length == 0 && image.Length == 0 && button.Length == 0)
            {
                return "";
            }
            var background = Text(style, "bg_color");
            if (background.Length == 0)
            {
                background = kind == "banner" ? "#111111" : "#000000";
            }
            var titleColor = ReadableColor(background, Text(style, "line1_font_color"));
            var bodyColor = ReadableColor(background, Text(style, "line2_font_color"));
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
            body.Append(".lines{flex:0 0 auto;text-align:center;padding:4px 16px 0;font-size:14px;}");
            body.Append(".cta{flex:0 0 auto;display:block;margin:12px 16px 16px;border:0;border-radius:8px;padding:12px;font-size:15px;font-weight:700;text-align:center;text-decoration:none;background:").Append(buttonBg).Append(";color:").Append(buttonFg).Append(";}");
            body.Append(".x{flex:0 0 auto;width:28px;height:28px;border-radius:14px;border:0;background:rgba(255,255,255,.16);color:#fff;font-size:18px;line-height:28px;}");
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
            if (image.Length > 0 && kind != "banner" && !messageHasImage)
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
            body.Append("html,body{margin:0;padding:0;width:100%;height:100%;background:#111;overflow:hidden;}");
            body.Append("img,video{position:absolute;left:0;top:0;width:100%;height:100%;object-fit:contain;}");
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
            var background = Text(style, "bg_color");
            if (background.Length == 0)
            {
                background = "#FFFFFF";
            }
            var titleColor = ReadableColor(background, Text(style, "line1_font_color"));
            var bodyColor = ReadableColor(background, Text(style, "line2_font_color"));
            var titleSize = FontPx(style, "line1_font_size", 15);
            var bodySize = FontPx(style, "line2_font_size", 13);
            var title = rich.Length > 0 ? rich : Encode(line1);
            if (icon.Length > 0)
            {
                title = Encode(icon) + (title.Length > 0 ? " " + title : "");
            }
            var body = new StringBuilder();
            body.Append("<style>.mehery-tip,.mehery-tip *{color:").Append(titleColor).Append(" !important;}</style>");
            body.Append("<div class=\"mehery-tip\" style=\"position:relative;background:").Append(background);
            body.Append(";color:").Append(titleColor);
            body.Append(";border-radius:12px;padding:12px 14px;font-family:sans-serif;box-sizing:border-box\">");
            if (title.Length > 0)
            {
                body.Append("<div style=\"font-size:").Append(titleSize).Append("px;font-weight:700;line-height:1.3\">");
                body.Append(title).Append("</div>");
            }
            if (line2.Length > 0)
            {
                body.Append("<div style=\"color:").Append(bodyColor).Append(" !important;font-size:");
                body.Append(bodySize).Append("px;font-weight:400;line-height:1.35;margin-top:4px\">");
                body.Append(Encode(line2)).Append("</div>");
            }
            body.Append("<button class=\"close\" type=\"button\" style=\"position:absolute;top:6px;right:6px;width:22px;height:22px;border:0;border-radius:11px;background:rgba(0,0,0,.25);color:#fff;font-size:14px;line-height:22px;\">×</button>");
            body.Append("</div>");
            body.Append("<div style=\"width:0;height:0;margin:0 auto;border-left:10px solid transparent;border-right:10px solid transparent;border-top:12px solid ");
            body.Append(background).Append("\"></div>");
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
    }
}
