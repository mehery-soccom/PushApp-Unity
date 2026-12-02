using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Mehery.Push
{
    /// <summary>
    /// What a Unity game calls. The method names follow the Flutter PushApp SDK:
    /// register the device, log the player in, then send events.
    /// </summary>
    public sealed class MeheryClient
    {
        struct PendingEvent
        {
            public string Name;
            public Dictionary<string, object> Data;
            public Action<bool> Done;
        }

        readonly MeheryConfig _config;
        readonly MeherySession _session;
        readonly MeheryApi _api;
        readonly List<PendingEvent> _pendingEvents = new List<PendingEvent>();

        string _pendingLoginId;
        Action<bool> _pendingLoginDone;
        bool _appOpenSent;
        string _pushToken = "";

        public MeheryClient(MeheryConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }
            config.Validate();
            _config = config;
            _session = new MeherySession();
            _api = new MeheryApi(config, _session);
            RememberServerUrl();
        }

        public bool IsDeviceRegistered
        {
            get { return _session.IsRegistered; }
        }

        public string UserId
        {
            get { return _session.UserId; }
        }

        public string GuestId
        {
            get { return _session.GuestId; }
        }

        /// <summary>
        /// Android uses fcmToken. iOS uses apnsToken, and can also send fcmToken.
        /// Calls made before this succeeds are kept and sent afterwards.
        /// </summary>
        public void InitializeAndSendToken(string fcmToken, string apnsToken, Action<bool> onComplete)
        {
            MeheryRunner.Run(InitializeRoutine(fcmToken, apnsToken, onComplete));
        }

        public void Login(string userId, Action<bool> onComplete = null)
        {
            MeheryRunner.Run(LoginRoutine(userId, onComplete));
        }

        public void Logout(string userId, Action<bool> onComplete = null)
        {
            MeheryRunner.Run(LogoutRoutine(userId, onComplete));
        }

        public void SendEvent(string eventName, Dictionary<string, object> eventData, Action<bool> onComplete = null)
        {
            MeheryRunner.Run(EventRoutine(eventName, eventData, onComplete));
        }

        /// <summary>
        /// Same as Flutter initPage: sends a page_open event.
        /// </summary>
        public void InitPage(string pageName)
        {
            SendEvent("page_open", new Dictionary<string, object> { { "page", pageName ?? "" } });
        }

        public void PollInApp(Action<MeheryInAppMessage[]> onComplete)
        {
            if (!_session.IsRegistered || _session.Identity.Length == 0)
            {
                if (onComplete != null) onComplete(new MeheryInAppMessage[0]);
                return;
            }
            MeheryRunner.Run(PollRoutine(onComplete));
        }

        public void AckInApp(MeheryInAppMessage message, Action<bool> onComplete = null)
        {
            if (message == null || message.MessageId.Length == 0)
            {
                if (onComplete != null) onComplete(false);
                return;
            }
            MeheryRunner.Run(_api.AckInApp(message.MessageId, onComplete ?? delegate { }));
        }

        public void TrackInApp(MeheryInAppMessage message, string eventName, string ctaId, Action<bool> onComplete = null)
        {
            TrackInApp(message, eventName, ctaId, "", onComplete);
        }

        public void TrackInApp(MeheryInAppMessage message, string eventName, string ctaId, string buttonId, Action<bool> onComplete = null)
        {
            if (message == null || message.MessageId.Length == 0)
            {
                if (onComplete != null) onComplete(false);
                return;
            }
            MeheryRunner.Run(_api.TrackInApp(message.MessageId, eventName, message.FilterId, message.JournlId, ctaId, buttonId, onComplete ?? delegate { }));
        }

        public void Ping(Action<bool> onComplete = null)
        {
            if (!_session.IsRegistered)
            {
                Debug.Log("[MeheryPush] ping skipped until the device is registered.");
                if (onComplete != null) onComplete(false);
                return;
            }
            MeheryRunner.Run(_api.Ping(onComplete ?? delegate { }));
        }

        /// <summary>
        /// Tells Mehery that a notification was opened or a button was tapped.
        /// eventName is "opened" or "cta". An open has no data object. A button sends data.ctaId as the label and data.button_id as the action id.
        /// </summary>
        public void TrackNotification(string clickToken, string eventName, string ctaId, string buttonId, Action<bool> onComplete = null)
        {
            if (!_session.IsRegistered || string.IsNullOrEmpty(clickToken))
            {
                if (onComplete != null) onComplete(false);
                return;
            }
            MeheryRunner.Run(_api.Track(clickToken.Trim(), (eventName ?? "").Trim(), ctaId, buttonId, onComplete ?? delegate { }));
        }

        IEnumerator InitializeRoutine(string fcmToken, string apnsToken, Action<bool> onComplete)
        {
            var ios = Application.platform == RuntimePlatform.IPhonePlayer;
            var token = ios ? (apnsToken ?? "").Trim() : (fcmToken ?? "").Trim();
            var fcm = (fcmToken ?? "").Trim();
            if (token.Length == 0)
            {
                Debug.LogWarning(ios
                    ? "[MeheryPush] apnsToken is required on iOS."
                    : "[MeheryPush] fcmToken is required on Android.");
                if (onComplete != null) onComplete(false);
                yield break;
            }

            var platform = ios ? "ios" : "android";
            var extraFcm = fcm.Length > 0 ? fcm : null;
            _pushToken = token;
            var ok = false;
            if (_session.IsRegistered)
            {
                yield return _api.UpdateToken(token, extraFcm, delegate (bool success) { ok = success; });
            }
            else
            {
                yield return _api.Register(platform, token, extraFcm, delegate (bool success) { ok = success; });
            }

            RememberNativeContext();
            if (ok)
            {
                yield return FlushPending();
                if (!_appOpenSent)
                {
                    _appOpenSent = true;
                    var referrer = new Dictionary<string, object>
                    {
                        { "sourceCategory", null },
                        { "sourceType", null },
                        { "sourceChannel", "APP" },
                        { "sourceChannelId", _config.ChannelId },
                        { "campaignId", null },
                        { "messageId", null },
                    };
                    yield return SendNow("app_open", new Dictionary<string, object>
                    {
                        { "event_referrer", referrer },
                        { "app_version", Application.version },
                        { "launch_type", "cold" },
                        { "platform", platform },
                    }, delegate { });
                    yield return SendNow("App launch", new Dictionary<string, object>
                    {
                        { "platform", platform },
                    }, delegate { });
                    if (!_session.InstallTracked)
                    {
                        var installed = false;
                        yield return SendNow("App install", new Dictionary<string, object>
                        {
                            { "platform", platform },
                        }, delegate (bool success) { installed = success; });
                        if (installed)
                        {
                            _session.InstallTracked = true;
                        }
                    }
                }
            }
            if (onComplete != null) onComplete(ok);
        }

        IEnumerator LoginRoutine(string userId, Action<bool> onComplete)
        {
            userId = (userId ?? "").Trim();
            if (userId.Length == 0)
            {
                if (onComplete != null) onComplete(false);
                yield break;
            }
            if (!_session.IsRegistered)
            {
                _pendingLoginId = userId;
                _pendingLoginDone = onComplete;
                Debug.Log("[MeheryPush] login queued until device registration completes.");
                yield break;
            }

            var previous = _session.UserId;
            if (previous.Length > 0 && previous != userId)
            {
                yield return _api.Delink(previous, delegate { });
                _session.ClearUser();
            }

            var ok = false;
            yield return _api.Link(userId, delegate (bool success) { ok = success; });
            if (!ok)
            {
                ok = false;
                yield return RelinkOnNewDevice(userId, delegate (bool success) { ok = success; });
            }
            if (ok)
            {
                RememberNativeContext();
            }
            if (onComplete != null) onComplete(ok);
        }

        IEnumerator RelinkOnNewDevice(string userId, Action<bool> done)
        {
            var push = _pushToken;
            if (string.IsNullOrEmpty(push))
            {
                push = _session.FcmToken;
            }
            if (string.IsNullOrEmpty(push))
            {
                push = _session.DeviceToken;
            }
            if (string.IsNullOrEmpty(push))
            {
                done(false);
                yield break;
            }

            Debug.Log("[MeheryPush] link failed on the saved device, registering a new device id");
            _session.ResetDevice();
            var platform = Application.platform == RuntimePlatform.IPhonePlayer ? "ios" : "android";
            var registered = false;
            yield return _api.Register(platform, push, push, delegate (bool success) { registered = success; });
            if (!registered)
            {
                done(false);
                yield break;
            }
            _pushToken = push;
            yield return _api.Link(userId, done);
        }

        IEnumerator LogoutRoutine(string userId, Action<bool> onComplete)
        {
            userId = (userId ?? "").Trim();
            if (userId.Length == 0 || !_session.IsRegistered)
            {
                if (onComplete != null) onComplete(false);
                yield break;
            }
            var ok = false;
            yield return _api.Delink(userId, delegate (bool success) { ok = success; });
            _session.ClearUser();
            var token = _session.DeviceToken;
            if (token.Length > 0)
            {
                var platform = Application.platform == RuntimePlatform.IPhonePlayer ? "ios" : "android";
                yield return _api.Register(platform, token, _session.FcmToken, delegate { });
            }
            RememberNativeContext();
            if (onComplete != null) onComplete(ok);
        }

        IEnumerator EventRoutine(string eventName, Dictionary<string, object> eventData, Action<bool> onComplete)
        {
            eventName = (eventName ?? "").Trim();
            if (eventName.Length == 0)
            {
                if (onComplete != null) onComplete(false);
                yield break;
            }
            if (!_session.IsRegistered)
            {
                _pendingEvents.Add(new PendingEvent { Name = eventName, Data = eventData, Done = onComplete });
                Debug.Log("[MeheryPush] sendEvent(" + eventName + ") queued until device registration completes.");
                yield break;
            }
            yield return SendNow(eventName, eventData, onComplete);
        }

        IEnumerator FlushPending()
        {
            var events = _pendingEvents.ToArray();
            _pendingEvents.Clear();
            for (var i = 0; i < events.Length; i++)
            {
                yield return SendNow(events[i].Name, events[i].Data, events[i].Done);
            }
            var loginId = _pendingLoginId;
            var loginDone = _pendingLoginDone;
            _pendingLoginId = null;
            _pendingLoginDone = null;
            if (!string.IsNullOrEmpty(loginId))
            {
                yield return LoginRoutine(loginId, loginDone);
            }
        }

        IEnumerator SendNow(string eventName, Dictionary<string, object> eventData, Action<bool> onComplete)
        {
            var userId = _session.Identity;
            if (userId.Length == 0)
            {
                Debug.LogWarning("[MeheryPush] skipped event " + eventName + " because there is no user id yet.");
                if (onComplete != null) onComplete(false);
                yield break;
            }
            yield return _api.SendEvent(userId, eventName, eventData, onComplete ?? delegate { });
        }

        IEnumerator PollRoutine(Action<MeheryInAppMessage[]> onComplete)
        {
            var ok = false;
            var text = "";
            yield return _api.PollInApp(delegate (bool success, string body)
            {
                ok = success;
                text = body;
            });
            var messages = ok ? MeheryInAppMessage.FromPoll(text) : new MeheryInAppMessage[0];
            Debug.Log("[MeheryPush] in-app poll count=" + messages.Length);
            if (onComplete != null) onComplete(messages);
        }

        void RememberServerUrl()
        {
            RememberNativeContext();
        }

        void RememberNativeContext()
        {
            MeheryPushNative.SetTrackContext(
                _config.ServerUrl,
                _session.DeviceId,
                _session.Identity,
                _session.ProfileId,
                _session.SessionId,
                _config.ChannelId);
        }
    }
}
