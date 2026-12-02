using System.Collections;
using UnityEngine;

namespace Mehery.Push
{
    /// <summary>
    /// Hidden object that runs network calls. Android and iOS also send the push
    /// token to this object by name, so the name must stay "MeheryPush".
    /// </summary>
    public sealed class MeheryRunner : MonoBehaviour
    {
        public const string ObjectName = "MeheryPush";

        static MeheryRunner _instance;

        public static MeheryRunner Instance
        {
            get
            {
                if (_instance != null)
                {
                    return _instance;
                }
                var existing = GameObject.Find(ObjectName);
                if (existing != null)
                {
                    _instance = existing.GetComponent<MeheryRunner>();
                    if (_instance != null)
                    {
                        return _instance;
                    }
                }
                var go = new GameObject(ObjectName);
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<MeheryRunner>();
                return _instance;
            }
        }

        public static void Run(IEnumerator routine)
        {
            Instance.StartCoroutine(routine);
        }

        public void OnNativeToken(string token)
        {
            MeheryPushNative.RaiseToken(token);
        }

        public void OnNativeTokenFailed(string message)
        {
            MeheryPushNative.RaiseTokenFailed(message);
        }

        public void OnInAppClosed(string unused)
        {
            MeheryPushNative.RaiseInAppClosed();
        }

        public void OnInAppLink(string url)
        {
            MeheryPushNative.RaiseInAppLink(url);
        }

        public void OnNotificationOpen(string destination)
        {
            MeheryPushNative.RaiseNotificationOpened(destination);
        }
    }
}
