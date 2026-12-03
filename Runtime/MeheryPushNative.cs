using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Mehery.Push
{
    /// <summary>
    /// Asks the phone for a push token. C# cannot read FCM or APNs by itself.
    /// The game can also ignore this and pass a token it already has.
    /// </summary>
    public static class MeheryPushNative
    {
        public static event Action<string> TokenReceived;
        public static event Action<string> TokenFailed;
        public static event Action InAppClosed;
        public static event Action<string> InAppLink;
        public static event Action<string> NotificationOpened;

        public static void ShowInApp(string kind, string html, string align)
        {
            ShowInApp(kind, html, align, "", "", "", false, 0, 0);
        }

        public static void ShowInApp(string kind, string html, string align, string crossColor, string crossBgColor, string crossBorderColor)
        {
            ShowInApp(kind, html, align, crossColor, crossBgColor, crossBorderColor, false, 0, 0);
        }

        public static void ShowInApp(string kind, string html, string align, string crossColor, string crossBgColor, string crossBorderColor, bool draggable)
        {
            ShowInApp(kind, html, align, crossColor, crossBgColor, crossBorderColor, draggable, 0, 0);
        }

        public static void ShowInApp(string kind, string html, string align, string crossColor, string crossBgColor, string crossBorderColor, bool draggable, int widthPct, int heightPct)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var plugin = new AndroidJavaClass("com.mehery.push.MeheryPushPlugin"))
                {
                    plugin.CallStatic("showInApp", kind ?? "", html ?? "", align ?? "", crossColor ?? "", crossBgColor ?? "", crossBorderColor ?? "", draggable, widthPct, heightPct);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[MeheryPush] in-app view failed. " + error.Message);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            MeheryShowInApp(kind ?? "", html ?? "", align ?? "", crossColor ?? "", crossBgColor ?? "", crossBorderColor ?? "", draggable ? 1 : 0, widthPct, heightPct);
#else
            Debug.Log("[MeheryPush] in-app html view is shown on a device.");
#endif
        }

        public static void HideInApp()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var plugin = new AndroidJavaClass("com.mehery.push.MeheryPushPlugin"))
                {
                    plugin.CallStatic("hideInApp");
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[MeheryPush] in-app hide failed. " + error.Message);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            MeheryHideInApp();
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        static extern void MeheryRequestPushPermission();

        [DllImport("__Internal")]
        static extern void MeherySetTrackContext(string server, string deviceId, string userId, string profileId, string sessionId, string channelId);

        [DllImport("__Internal")]
        static extern void MeheryClearPendingOpen();

        [DllImport("__Internal")]
        static extern void MeheryShowInApp(string kind, string html, string align, string crossColor, string crossBgColor, string crossBorderColor, int draggable, int widthPct, int heightPct);

        [DllImport("__Internal")]
        static extern void MeheryHideInApp();
#endif

        public static void SetTrackContext(string server, string deviceId, string userId, string profileId, string sessionId, string channelId)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var plugin = new AndroidJavaClass("com.mehery.push.MeheryPushPlugin"))
                {
                    plugin.CallStatic("setTrackContext", server ?? "", deviceId ?? "", userId ?? "", profileId ?? "", sessionId ?? "", channelId ?? "");
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("[MeheryPush] could not store track identity. " + error.Message);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            MeherySetTrackContext(server ?? "", deviceId ?? "", userId ?? "", profileId ?? "", sessionId ?? "", channelId ?? "");
#endif
        }

        public static void ClearPendingOpen()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var plugin = new AndroidJavaClass("com.mehery.push.MeheryPushPlugin"))
                {
                    plugin.CallStatic("clearPendingOpen");
                }
            }
            catch (Exception)
            {
            }
#elif UNITY_IOS && !UNITY_EDITOR
            MeheryClearPendingOpen();
#endif
        }

        public static void RequestToken()
        {
            var runner = MeheryRunner.Instance;
            if (runner == null)
            {
                return;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var plugin = new AndroidJavaClass("com.mehery.push.MeheryPushPlugin"))
                {
                    plugin.CallStatic("requestToken");
                }
            }
            catch (Exception error)
            {
                RaiseTokenFailed(error.Message);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            MeheryRequestPushPermission();
#else
            Debug.Log("[MeheryPush] Push token is only available on an Android or iOS device. Pass a token into InitializeAndSendToken while testing in the editor.");
#endif
        }

        internal static void RaiseToken(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                RaiseTokenFailed("Empty push token.");
                return;
            }
            var handler = TokenReceived;
            if (handler != null)
            {
                handler(token);
            }
        }

        internal static void RaiseInAppClosed()
        {
            var handler = InAppClosed;
            if (handler != null)
            {
                handler();
            }
        }

        internal static void RaiseNotificationOpened(string destination)
        {
            var handler = NotificationOpened;
            if (handler != null)
            {
                handler(destination ?? "");
            }
        }

        internal static void RaiseInAppLink(string url)
        {
            var handler = InAppLink;
            if (handler != null)
            {
                handler(url ?? "");
            }
        }

        internal static void RaiseTokenFailed(string message)
        {
            Debug.LogWarning("[MeheryPush] " + message);
            var handler = TokenFailed;
            if (handler != null)
            {
                handler(message);
            }
        }
    }
}
