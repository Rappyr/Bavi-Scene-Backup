using System;
using System.IO;

namespace BaviSceneBackup
{
    /// <summary>
    /// Tells a damaged scene or prefab file from a good one, by the damage a power cut or a bad write leaves: an empty
    /// file, or a file of zero bytes. A damaged file is never backed up (it would take the place of a good backup),
    /// and the window says so.
    ///
    /// | Sign | Counts as damaged | Why it is certain |
    /// |---|---|---|
    /// | No bytes | Yes | A scene or prefab is never empty |
    /// | The first 64 bytes are all zero | Yes | Unity's text starts "%YAML"; its binary header has its version number in the first 12 bytes |
    /// | A text file ("%YAML") whose last 16 bytes are all zero | Yes | Unity's text has no zero byte |
    /// | Not text, in a project that stores text | No | A scene from an old package can still be binary, and is good |
    /// | Zero bytes in the middle, a missing last line break | No | Could be wrong about a good file, and calling a good file damaged would stop its backups |
    /// </summary>
    internal static class ContentCheck
    {
        const int Head = 64, Tail = 16;
        static readonly byte[] TextHeader = { (byte)'%', (byte)'Y', (byte)'A', (byte)'M', (byte)'L' };

        public static ContentState Inspect(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return ContentState.Empty;
            int tail = Math.Min(Tail, bytes.Length);
            var last = new byte[tail];
            Array.Copy(bytes, bytes.Length - tail, last, 0, tail);
            return Inspect(bytes, Math.Min(Head, bytes.Length), last);
        }

        /// <summary>The same check on a file, reading only its first and last bytes.</summary>
        public static ContentState InspectFile(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = file.Length;
                if (length == 0) return ContentState.Empty;
                var head = new byte[(int)Math.Min(Head, length)];
                ReadAll(file, head);
                var tail = new byte[(int)Math.Min(Tail, length)];
                file.Seek(length - tail.Length, SeekOrigin.Begin);
                ReadAll(file, tail);
                return Inspect(head, head.Length, tail);
            }
        }

        static ContentState Inspect(byte[] head, int headLength, byte[] tail)
        {
            if (AllZero(head, headLength)) return ContentState.ZeroFilled;
            if (IsText(head, headLength) && AllZero(tail, tail.Length)) return ContentState.ZeroFilled;
            return ContentState.Good;
        }

        /// <summary>The file starts as Unity's text files do ("%YAML", after a byte order mark if there is one).</summary>
        static bool IsText(byte[] head, int headLength)
        {
            int start = headLength >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF ? 3 : 0;
            if (headLength - start < TextHeader.Length) return false;
            for (int i = 0; i < TextHeader.Length; i++)
                if (head[start + i] != TextHeader[i]) return false;
            return true;
        }

        static bool AllZero(byte[] bytes, int count)
        {
            for (int i = 0; i < count; i++)
                if (bytes[i] != 0) return false;
            return true;
        }

        static void ReadAll(Stream stream, byte[] buffer)
        {
            int done = 0;
            while (done < buffer.Length)
            {
                int n = stream.Read(buffer, done, buffer.Length - done);
                if (n <= 0) throw new EndOfStreamException();
                done += n;
            }
        }

        /// <summary>The state in a few words, for a sentence: "Main.unity is damaged (filled with zeros)".</summary>
        public static string Words(ContentState state)
        {
            switch (state)
            {
                case ContentState.Empty: return "an empty file";
                case ContentState.ZeroFilled: return "filled with zeros";
                default: return "good";
            }
        }
    }
}
