using UnityEngine;

namespace Mehery.Push
{
    /// <summary>
    /// Remembers this install the same way the Flutter SDK remembers it in SharedPreferences.
    /// The id is created once and reused so Mehery sees one device.
    /// </summary>
    public sealed class MeherySession
    {
        const string DeviceIdKey = "mehery_device_id";
        const string RegisteredKey = "mehery_device_registered";
        const string TokenKey = "mehery_device_token";
        const string FcmTokenKey = "mehery_fcm_token";
        const string UserIdKey = "mehery_user_id";
        const string GuestIdKey = "mehery_guest_id";
        const string ProfileIdKey = "mehery_p_id";
        const string SessionIdKey = "mehery_session_id";
        const string InstallTrackedKey = "mehery_app_install_tracked";

        public string DeviceId
        {
            get
            {
                var stored = PlayerPrefs.GetString(DeviceIdKey, "");
                if (stored.Length > 0)
                {
                    return stored;
                }
                stored = System.Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(DeviceIdKey, stored);
                PlayerPrefs.Save();
                return stored;
            }
        }

        public bool IsRegistered
        {
            get { return PlayerPrefs.GetInt(RegisteredKey, 0) == 1; }
            set
            {
                PlayerPrefs.SetInt(RegisteredKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public string DeviceToken
        {
            get { return PlayerPrefs.GetString(TokenKey, ""); }
            set { Set(TokenKey, value); }
        }

        public string FcmToken
        {
            get { return PlayerPrefs.GetString(FcmTokenKey, ""); }
            set { Set(FcmTokenKey, value); }
        }

        public string UserId
        {
            get { return PlayerPrefs.GetString(UserIdKey, ""); }
            set { Set(UserIdKey, value); }
        }

        public string GuestId
        {
            get { return PlayerPrefs.GetString(GuestIdKey, ""); }
            set { Set(GuestIdKey, value); }
        }

        public string ProfileId
        {
            get { return PlayerPrefs.GetString(ProfileIdKey, ""); }
            set { Set(ProfileIdKey, value); }
        }

        public bool InstallTracked
        {
            get { return PlayerPrefs.GetInt(InstallTrackedKey, 0) == 1; }
            set
            {
                PlayerPrefs.SetInt(InstallTrackedKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public string SessionId
        {
            get { return PlayerPrefs.GetString(SessionIdKey, ""); }
            set { Set(SessionIdKey, value); }
        }

        public string Identity
        {
            get
            {
                if (UserId.Length > 0) return UserId;
                return GuestId;
            }
        }

        public void ClearUser()
        {
            UserId = "";
            SessionId = "";
            ProfileId = "";
        }

        /// <summary>
        /// Drops the saved device id so the next register creates a new one.
        /// Used when the restored device cannot be linked.
        /// </summary>
        public void ResetDevice()
        {
            PlayerPrefs.DeleteKey(DeviceIdKey);
            IsRegistered = false;
            DeviceToken = "";
            GuestId = "";
            ClearUser();
        }

        public void AbsorbRegister(object json)
        {
            var map = MeheryJson.AsMap(json);
            if (map == null)
            {
                return;
            }
            object device;
            if (map.TryGetValue("device", out device))
            {
                var deviceMap = MeheryJson.AsMap(device);
                if (deviceMap != null)
                {
                    object userId;
                    if (deviceMap.TryGetValue("user_id", out userId) && userId != null)
                    {
                        var guest = userId.ToString().Trim();
                        if (guest.Length > 0)
                        {
                            GuestId = guest;
                        }
                    }
                }
            }
            AbsorbProfile(json);
        }

        public void AbsorbLink(object json)
        {
            var sessionId = MeheryJson.FindString(json, "session_id");
            if (sessionId.Length == 0)
            {
                sessionId = MeheryJson.FindString(json, "sessionId");
            }
            if (sessionId.Length > 0)
            {
                SessionId = sessionId;
            }
            AbsorbProfile(json);
        }

        void AbsorbProfile(object json)
        {
            var profileId = MeheryJson.FindString(json, "p_id");
            if (profileId.Length > 0)
            {
                ProfileId = profileId;
            }
        }

        static void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                PlayerPrefs.DeleteKey(key);
            }
            else
            {
                PlayerPrefs.SetString(key, value);
            }
            PlayerPrefs.Save();
        }
    }
}
