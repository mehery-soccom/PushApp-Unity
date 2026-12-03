using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Mehery.Push
{
    /// <summary>
    /// PushApp HTTP calls used by the Unity SDK.
    /// </summary>
    public sealed class MeheryApi
    {
        readonly MeheryConfig _config;
        readonly MeherySession _session;

        public MeheryApi(MeheryConfig config, MeherySession session)
        {
            _config = config;
            _session = session;
        }

        public IEnumerator Register(string platform, string token, string fcmToken, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "platform", platform },
                { "token", token },
                { "device_id", _session.DeviceId },
                { "channel_id", _config.ChannelId },
            };
            if (!string.IsNullOrEmpty(fcmToken))
            {
                body["fcm_token"] = fcmToken;
            }
            yield return Post("/pushapp/api/device/register", body, true, delegate (int code, string text)
            {
                if (code == 200 || code == 201)
                {
                    _session.AbsorbRegister(MeheryJson.Parse(text));
                    _session.DeviceToken = token;
                    if (!string.IsNullOrEmpty(fcmToken))
                    {
                        _session.FcmToken = fcmToken;
                    }
                    _session.IsRegistered = true;
                    done(true);
                    return;
                }
                Debug.LogWarning("[MeheryPush] device/register failed " + code + " " + text);
                done(false);
            });
        }

        public IEnumerator UpdateToken(string token, string fcmToken, System.Action<bool> done)
        {
            var identity = _session.Identity;
            var body = new Dictionary<string, object>
            {
                { "contact_id", identity + "_" + _session.DeviceId },
                { "token", token },
                { "channel_id", _config.ChannelId },
            };
            if (!string.IsNullOrEmpty(fcmToken))
            {
                body["fcm_token"] = fcmToken;
            }
            yield return Post("/pushapp/api/update/token", body, false, delegate (int code, string text)
            {
                if (code == 200)
                {
                    _session.DeviceToken = token;
                    if (!string.IsNullOrEmpty(fcmToken))
                    {
                        _session.FcmToken = fcmToken;
                    }
                    done(true);
                    return;
                }
                Debug.LogWarning("[MeheryPush] update/token failed " + code + " " + text);
                done(false);
            });
        }

        public IEnumerator Link(string userId, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "user_id", userId },
                { "device_id", _session.DeviceId },
                { "channel_id", _config.ChannelId },
            };
            yield return Post("/pushapp/api/device/link", body, true, delegate (int code, string text)
            {
                if (code == 200 || code == 201)
                {
                    _session.UserId = userId;
                    _session.AbsorbLink(MeheryJson.Parse(text));
                    done(true);
                    return;
                }
                Debug.LogWarning("[MeheryPush] device/link failed " + code + " " + Brief(text));
                done(false);
            });
        }

        public IEnumerator Delink(string userId, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "user_id", userId },
                { "device_id", _session.DeviceId },
                { "channel_id", _config.ChannelId },
            };
            if (_session.SessionId.Length > 0)
            {
                body["session_id"] = _session.SessionId;
            }
            yield return Post("/pushapp/api/device/delink", body, true, delegate (int code, string text)
            {
                if (code != 200)
                {
                    Debug.LogWarning("[MeheryPush] device/delink failed " + code + " " + Brief(text));
                }
                done(code == 200);
            });
        }

        public IEnumerator SendEvent(string userId, string eventName, Dictionary<string, object> eventData, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "user_id", userId },
                { "channel_id", _config.ChannelId },
                { "event_name", eventName },
                { "event_data", eventData ?? new Dictionary<string, object>() },
            };
            if (_session.ProfileId.Length > 0)
            {
                body["p_id"] = _session.ProfileId;
            }
            yield return Post("/pushapp/api/v1/event", body, true, delegate (int code, string text)
            {
                if (code != 200)
                {
                    Debug.LogWarning("[MeheryPush] event failed " + code + " " + text);
                }
                done(code == 200);
            });
        }

        public IEnumerator Track(string token, string eventName, string ctaId, string buttonId, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "t", token },
                { "event", eventName },
            };
            AddTrackIdentity(body);
            if (eventName == "dismissed")
            {
                body["data"] = new Dictionary<string, object>();
            }
            else if (eventName == "opened")
            {
                if (!string.IsNullOrEmpty(ctaId))
                {
                    body["data"] = new Dictionary<string, object> { { "ctaId", ctaId } };
                }
            }
            else if (eventName == "cta")
            {
                body["data"] = new Dictionary<string, object>
                {
                    { "ctaId", ctaId ?? "" },
                    { "button_id", buttonId ?? "" },
                };
            }
            yield return Post("/pushapp/api/v1/notification/push/track", body, false, delegate (int code, string text)
            {
                if (code != 200)
                {
                    Debug.LogWarning("[MeheryPush] push track failed " + code + " " + text);
                }
                done(code == 200);
            });
        }

        public IEnumerator PollInApp(System.Action<bool, string> done)
        {
            var body = new Dictionary<string, object>
            {
                { "contact_id", _session.Identity + "_" + _session.DeviceId },
            };
            yield return Post("/pushapp/api/v1/notification/in-app/poll", body, true, delegate (int code, string text)
            {
                if (code != 200)
                {
                    Debug.LogWarning("[MeheryPush] in-app poll failed " + code + " " + text);
                }
                done(code == 200, text ?? "");
            });
        }

        public IEnumerator AckInApp(string messageId, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "contact_id", _session.Identity + "_" + _session.DeviceId },
                { "messageId", messageId ?? "" },
            };
            yield return Post("/pushapp/api/v1/notification/in-app/ack", body, false, delegate (int code, string text)
            {
                if (code != 200)
                {
                    Debug.LogWarning("[MeheryPush] in-app ack failed " + code + " " + text);
                }
                done(code == 200);
            });
        }

        public IEnumerator TrackInApp(string messageId, string eventName, string filterId, string journlId, string ctaId, string buttonId, System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "event", eventName ?? "" },
            };
            if (!string.IsNullOrEmpty(messageId))
            {
                body["messageId"] = messageId;
            }
            if (!string.IsNullOrEmpty(filterId))
            {
                body["filterId"] = filterId;
            }
            if (!string.IsNullOrEmpty(journlId))
            {
                body["journlId"] = journlId;
            }
            AddTrackIdentity(body);
            if (eventName == "dismissed")
            {
                body["data"] = new Dictionary<string, object>();
            }
            else if (eventName == "opened" || eventName == "open")
            {
                // Engagement image tap uses event "open"; keep "opened" as alias.
                body["event"] = "open";
                if (!string.IsNullOrEmpty(ctaId))
                {
                    body["data"] = new Dictionary<string, object> { { "ctaId", ctaId } };
                }
            }
            else if (eventName == "cta")
            {
                // Like push CTA: data.ctaId = button name; data.button_id = URL/action value.
                var ctaData = new Dictionary<string, object> { { "ctaId", ctaId ?? "" } };
                if (!string.IsNullOrEmpty(buttonId))
                {
                    ctaData["button_id"] = buttonId;
                }
                body["data"] = ctaData;
            }
            yield return Post("/pushapp/api/v1/notification/in-app/track", body, true, delegate (int code, string text)
            {
                if (code < 200 || code >= 300)
                {
                    Debug.LogWarning("[MeheryPush] in-app track failed " + code + " " + text);
                }
                done(code >= 200 && code < 300);
            });
        }

        public IEnumerator Ping(System.Action<bool> done)
        {
            var body = new Dictionary<string, object>
            {
                { "channel_id", _config.ChannelId },
                { "contact_id", _session.Identity + "_" + _session.DeviceId },
            };
            yield return Post("/pushapp/api/ping", body, true, delegate (int code, string text)
            {
                done(code >= 200 && code < 300);
            });
        }

        void AddTrackIdentity(Dictionary<string, object> body)
        {
            var userId = _session.Identity;
            var deviceId = _session.DeviceId;
            if (userId.Length > 0)
            {
                body["user_id"] = userId;
            }
            if (deviceId.Length > 0)
            {
                body["device_id"] = deviceId;
            }
            if (userId.Length > 0 && deviceId.Length > 0)
            {
                body["contact_id"] = userId + "_" + deviceId;
            }
            if (_session.ProfileId.Length > 0)
            {
                body["p_id"] = _session.ProfileId;
            }
            if (_session.SessionId.Length > 0)
            {
                body["session_id"] = _session.SessionId;
            }
        }

        IEnumerator Post(string path, Dictionary<string, object> body, bool deviceHeaders, System.Action<int, string> done)
        {
            var request = new UnityWebRequest(_config.ServerUrl + path, UnityWebRequest.kHttpVerbPOST);
            var payload = Encoding.UTF8.GetBytes(MeheryJson.Encode(body));
            request.uploadHandler = new UploadHandlerRaw(payload);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 20;
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("X-OS-Name", Application.platform == RuntimePlatform.IPhonePlayer ? "iOS" : "Android");
            if (deviceHeaders)
            {
                foreach (var header in BuildHeaders())
                {
                    request.SetRequestHeader(header.Key, header.Value);
                }
            }
            yield return request.SendWebRequest();
            var code = (int)request.responseCode;
            var text = request.downloadHandler != null ? request.downloadHandler.text : "";
            if (request.result != UnityWebRequest.Result.Success && code == 0)
            {
                Debug.LogWarning("[MeheryPush] " + path + " " + request.error);
            }
            request.Dispose();
            done(code, text);
        }

        static string Brief(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            var start = text.IndexOf("<pre>", System.StringComparison.OrdinalIgnoreCase);
            if (start >= 0)
            {
                start += 5;
                var end = text.IndexOf("</pre>", start, System.StringComparison.OrdinalIgnoreCase);
                text = end > start ? text.Substring(start, end - start) : text.Substring(start);
            }
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length > 180)
            {
                text = text.Substring(0, 180);
            }
            return text;
        }

        Dictionary<string, string> BuildHeaders()
        {
            var resolution = Screen.width + "x" + Screen.height;
            var orientation = Screen.width > Screen.height ? "Landscape" : "Portrait";
            var headers = new Dictionary<string, string>
            {
                { "X-App-Version", Application.version },
                { "X-SDK-Version", MeheryConfig.SdkVersion },
                { "sdk_framework", MeheryConfig.SdkFramework },
                { "sdk_version", MeheryConfig.SdkVersion },
                { "X-Screen-Resolution", resolution },
                { "X-Device-Orientation", orientation },
                { "X-Bundle-ID", Application.identifier },
                { "X-Timezone", System.TimeZoneInfo.Local.Id },
                { "X-Locale", Application.systemLanguage.ToString() },
                { "X-Device-ID", _session.DeviceId },
                { "X-Device-Model", SystemInfo.deviceModel },
                { "X-OS-Version", SystemInfo.operatingSystem },
            };
            if (Application.platform == RuntimePlatform.IPhonePlayer)
            {
                headers["X-OS-Name"] = "iOS";
                headers["X-System-Name"] = "iOS";
            }
            else
            {
                headers["X-OS-Name"] = "Android";
            }
            var appId = (_config.AppId ?? "").Trim();
            if (appId.Length > 0)
            {
                headers["X-App-Id"] = appId;
            }
            var appSecret = (_config.AppSecret ?? "").Trim();
            if (appSecret.Length > 0)
            {
                headers["X-App-Key"] = appSecret;
            }
            return headers;
        }
    }
}
