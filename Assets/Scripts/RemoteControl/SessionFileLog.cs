using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Formosa.MR.RemoteControl
{
    /// <summary>
    /// Writes one JSONL file per subject session under &lt;persistentDataPath&gt;/sessions/ :
    ///   20261214-153000_S001.jsonl  — first line {"event":"subject",...}, then timestamped events.
    /// Files can be pulled over Wi-Fi from the control web (/sessions) or with adb.
    /// </summary>
    public sealed class SessionFileLog : ISessionLog
    {
        public readonly string Directory;
        string current;
        readonly object gate = new object();

        public SessionFileLog(string dir) { Directory = dir; System.IO.Directory.CreateDirectory(dir); }

        public string CurrentFile { get { lock (gate) return current; } }

        public void Begin(SubjectInfo s)
        {
            lock (gate)
            {
                current = Path.Combine(Directory, $"{DateTime.Now:yyyyMMdd-HHmmss}_{SafeName(s.subjectId)}.jsonl");
            }
            Write("subject", JsonUtility.ToJson(s));
        }

        public void Write(string evt, string json)
        {
            lock (gate)
            {
                if (current == null) return;   // nothing is recorded before a subject is entered
                var inner = string.IsNullOrEmpty(json) || json == "{}" ? "" : "," + json.Trim().TrimStart('{').TrimEnd('}');
                var line = $"{{\"t\":\"{DateTime.Now:yyyy-MM-ddTHH:mm:ss.fffzzz}\",\"event\":\"{evt}\"{inner}}}\n";
                File.AppendAllText(current, line, Encoding.UTF8);
            }
        }

        public static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (var c in s ?? "") sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Length == 0 ? "unknown" : sb.ToString();
        }
    }
}
