namespace Mehery.Push
{
    /// <summary>
    /// Same credentials the Flutter SDK takes in its constructor.
    /// Identifier example: demo_1751694691225. Tenant is the text before the first _.
    /// </summary>
    public sealed class MeheryConfig
    {
        public const string SdkVersion = "0.1.0";
        public const string SdkFramework = "unity";

        public string Identifier;
        public string AppId = "";
        public string AppSecret = "";
        public bool Sandbox;
        public bool DevelopmentHost;
        public string ServerUrlOverride = "";

        public string Tenant { get; private set; }
        public string ChannelId { get; private set; }
        public string ServerUrl { get; private set; }

        public void Validate()
        {
            var identifier = (Identifier ?? "").Trim();
            if (identifier.Length == 0)
            {
                throw new System.ArgumentException("MeheryConfig.Identifier is required.");
            }

            if (identifier.Contains("$"))
            {
                var parts = identifier.Split(new[] { '$' }, 2);
                Tenant = parts[0].Trim();
                ChannelId = parts.Length > 1 ? parts[1].Trim() : "";
                if (Tenant.Length == 0 || ChannelId.Length == 0)
                {
                    throw new System.ArgumentException(
                        "Invalid identifier. Use the full app id (demo_1751694691225) or legacy tenant$channel.");
                }
            }
            else
            {
                ChannelId = identifier;
                var split = identifier.IndexOf('_');
                Tenant = split >= 0 ? identifier.Substring(0, split) : identifier;
            }

            var host = DevelopmentHost ? "co.in" : (Sandbox ? "net" : "ai");
            var overrideUrl = (ServerUrlOverride ?? "").Trim();
            if (overrideUrl.Length > 0)
            {
                while (overrideUrl.EndsWith("/"))
                {
                    overrideUrl = overrideUrl.Substring(0, overrideUrl.Length - 1);
                }
                const string suffix = "/pushapp";
                if (overrideUrl.EndsWith(suffix))
                {
                    overrideUrl = overrideUrl.Substring(0, overrideUrl.Length - suffix.Length);
                }
                ServerUrl = overrideUrl;
            }
            else
            {
                ServerUrl = "https://" + Tenant + ".pushapp." + host;
            }
        }
    }
}
