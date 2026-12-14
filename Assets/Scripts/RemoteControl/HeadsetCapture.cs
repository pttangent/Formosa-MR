using UnityEngine;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// C# side of the MediaProjection plugin (Assets/Plugins/Android/FormosaCapture.androidlib): the composited headset
    /// view — passthrough and virtual objects, what the patient actually sees — as JPEG frames.
    /// Starting shows a system consent dialog inside the headset that someone wearing it must accept.
    /// </summary>
    public static class HeadsetCapture
    {
        public static bool Supported => Application.platform == RuntimePlatform.Android;

        /// <summary>idle | requesting | running | denied | stopped | unsupported</summary>
        public static string Status
        {
            get
            {
                if (!Supported) return "unsupported";
                switch (Plugin.CallStatic<int>("status")) { case 1: return "requesting"; case 2: return "running"; case 3: return "denied"; case 4: return "stopped"; default: return "idle"; }
            }
        }

        public static string Error => Supported ? Plugin.CallStatic<string>("error") : "";

        public static void Start(int width = 1280, int height = 720, int fps = 10, int quality = 60)
        {
            if (Supported) Plugin.CallStatic("start", Activity, width, height, fps, quality);
        }

        public static void Stop() { if (Supported) Plugin.CallStatic("stop", Activity); }

        static long lastId;

        /// <summary>The newest JPEG if it changed since the last call, else null.</summary>
        public static byte[] TakeNewFrame()
        {
            if (!Supported) return null;
            long id = Plugin.CallStatic<long>("frameId");
            if (id == lastId) return null;
            lastId = id;
            return Plugin.CallStatic<byte[]>("frame");
        }

        static AndroidJavaClass plugin;
        static AndroidJavaClass Plugin => plugin ??= new AndroidJavaClass("com.formosa.vr.capture.HeadsetCapture");
        static AndroidJavaObject Activity => new AndroidJavaClass("com.unity3d.player.UnityPlayer").GetStatic<AndroidJavaObject>("currentActivity");
    }
}
