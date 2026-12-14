namespace Formosa.MR.RemoteControl
{
    /// <summary>Cloud relay for control from outside the headset's Wi-Fi (relay/, deployed with scripts/relay-deploy.sh).</summary>
    public static class RelayConfig
    {
        public const string BaseUrl = "https://formosa-mr-relay.formosa-signaling-cloudflare.workers.dev";
    }
}
