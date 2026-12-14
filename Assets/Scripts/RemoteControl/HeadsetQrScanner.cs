using System;
using UnityEngine;
using UnityEngine.Android;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Scans the pairing QR on the therapist page with the Quest 3 passthrough camera
    /// (Java QrScanner + ZXing). Status: idle | permission | scanning | found | no_camera | error | unsupported.
    /// </summary>
    public static class HeadsetQrScanner
    {
        public const string HeadsetCameraPermission = "horizonos.permission.HEADSET_CAMERA";
        public static bool Supported => Application.platform == RuntimePlatform.Android;
        static bool askedPermission;

        public static string Status
        {
            get
            {
                if (!Supported) return "unsupported";
                if (askedPermission && !Permission.HasUserAuthorizedPermission(HeadsetCameraPermission)) return "permission";
                switch (Plugin.CallStatic<int>("status")) { case 1: return "scanning"; case 2: return "found"; case 3: return "no_camera"; case 4: return "error"; default: return "idle"; }
            }
        }

        public static string Result => Supported ? Plugin.CallStatic<string>("result") : "";
        public static string Error => Supported ? Plugin.CallStatic<string>("error") : "";

        public static void Start()
        {
            if (!Supported) return;
            if (!Permission.HasUserAuthorizedPermission(HeadsetCameraPermission))
            {
                askedPermission = true;
                var cb = new PermissionCallbacks();
                cb.PermissionGranted += _ => Plugin.CallStatic("start", Activity);
                Permission.RequestUserPermission(HeadsetCameraPermission, cb);
                return;
            }
            Plugin.CallStatic("start", Activity);
        }

        public static void Stop() { if (Supported) Plugin.CallStatic("stop"); }

        /// <summary>
        /// Pairing QR from the therapist page: a URL with k (6-digit code) and, when the page is on the cloud relay,
        /// r (room). room = null means a page on the headset's own LAN server.
        /// </summary>
        public static bool TryParsePairing(string text, out string baseUrl, out string room, out string code)
        {
            baseUrl = room = code = null;
            if (string.IsNullOrEmpty(text) || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != "https" && uri.Scheme != "http") return false;
            foreach (var part in uri.Query.TrimStart('?').Split('&'))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                var v = Uri.UnescapeDataString(kv[1]);
                if (kv[0] == "r") room = v; else if (kv[0] == "k") code = v;
            }
            if (code == null) return false;
            if (room != null && (room.Length < 10 || room.Length > 32 || !IsAlnum(room))) return false;
            if (code.Length != 6 || !IsDigits(code)) return false;
            baseUrl = $"{uri.Scheme}://{uri.Authority}";
            return true;
        }

        static bool IsAlnum(string s) { foreach (var c in s) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9')) return false; return true; }
        static bool IsDigits(string s) { foreach (var c in s) if (c < '0' || c > '9') return false; return true; }

        static AndroidJavaClass plugin;
        static AndroidJavaClass Plugin => plugin ??= new AndroidJavaClass("com.formosa.vr.capture.QrScanner");
        static AndroidJavaObject Activity => new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
    }
}
